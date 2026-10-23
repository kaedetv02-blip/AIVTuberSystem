using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using UnityEngine;

public class UnityHttpServer : MonoBehaviour
{
    [Header("参照設定")]
    public AIManager aiManager;

    [Header("サーバー設定")]
    public int port = 8080;

    [Header("TikTok Live ブリッジ受信設定")]
    [Tooltip("Pythonブリッジが POST する共有トークン。空欄でもローカル接続は許可されますが、本番では必ず設定してください。")]
    public string bridgeSharedSecret = "";
    [Range(1, 64)] public int maxBridgeEventsPerFrame = 8;
    [Range(16, 2048)] public int maxQueuedBridgeEvents = 256;

    private HttpListener listener;
    private Thread listenerThread;
    private volatile bool isRunning = false;
    private volatile bool managerReady;
    private volatile int cachedKuroeCoins;
    private volatile int cachedRuruCoins;
    private static readonly Dictionary<int, UnityHttpServer> Owners = new Dictionary<int, UnityHttpServer>();
    private int ownedPort;
    private float nextStartAttempt;

    private readonly ConcurrentQueue<string> bridgeEventQueue = new ConcurrentQueue<string>();
    private readonly Queue<string> recentEventIds = new Queue<string>();
    private readonly HashSet<string> recentEventIdSet = new HashSet<string>();
    private int queuedBridgeEventCount = 0;
    private const int MaxRecentEventIds = 512;
    private const int MaxBridgeRequestChars = 8192;

    void OnEnable()
    {
        nextStartAttempt = 0;
#if UNITY_EDITOR
        // スクリプトの再コンパイルやPlay終了で listener を閉じずにドメインが破棄されると、
        // エディタを再起動するまで 8080 番ポートが掴まれたままになり、TikTokブリッジが繋がらなくなる。
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload += StopServer;
        UnityEditor.EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
#endif
    }

#if UNITY_EDITOR
    private void OnPlayModeStateChanged(UnityEditor.PlayModeStateChange change)
    {
        if (change == UnityEditor.PlayModeStateChange.ExitingPlayMode) StopServer();
    }
#endif

    private void StartServer()
    {
        if (Owners.TryGetValue(port, out UnityHttpServer owner) && owner != null && owner != this)
            return;
        if (aiManager == null)
        {
            aiManager = GetComponent<AIManager>();
        }
        Owners[port] = this;
        ownedPort = port;
        listener = new HttpListener();
        // One explicit loopback endpoint avoids localhost resolving differently
        // during Mono HttpListener registration and removal. Routes are checked below.
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");

        try
        {
            listener.Start();
            isRunning = true;
            HttpListener activeListener = listener;
            listenerThread = new Thread(() => Listen(activeListener)) { IsBackground = true };
            listenerThread.Start();
            if (string.IsNullOrWhiteSpace(bridgeSharedSecret))
            {
                Debug.LogWarning("⚠️ TikTokブリッジの共有トークンが未設定です。ローカル利用でも本番配信前に設定してください。");
            }
        }
        catch (Exception e)
        {
            StopServer();
            if (e is System.Net.Sockets.SocketException || e.Message.Contains("ソケット アドレス") || e.Message.Contains("socket address"))
            {
                Debug.LogWarning($"⚠️ UI連携サーバーのポート待機中 ({port}): {e.Message}");
            }
            else
            {
                Debug.LogError($"⚠️ UI連携サーバーの起動に失敗しました: {e.Message}");
            }
        }
    }

    void Update()
    {
        // Recover when the accept thread exits unexpectedly, not just on bind failure.
        if (isRunning && listenerThread != null && !listenerThread.IsAlive)
        {
            Debug.LogWarning("HTTP受信スレッドが終了したためサーバーを再起動します。");
            StopServer();
        }
        managerReady = aiManager != null;
        if (aiManager != null)
        {
            cachedKuroeCoins = aiManager.kuroeCoinCount;
            cachedRuruCoins = aiManager.ruruCoinCount;
        }
        if (!isRunning && Time.realtimeSinceStartup >= nextStartAttempt)
        {
            nextStartAttempt = Time.realtimeSinceStartup + 5f;
            StartServer();
        }
        DrainBridgeEvents();
    }

    private void Listen(HttpListener activeListener)
    {
        while (isRunning && ReferenceEquals(listener, activeListener))
        {
            HttpListenerContext context;
            try
            {
                context = activeListener.GetContext();
            }
            catch (Exception)
            {
                break;
            }
            try
            {
                HandleRequest(context);
            }
            catch (Exception)
            {
                // Client disconnects must not leave a response open.
            }
            finally { try { context.Response.Close(); } catch (Exception) { } }
        }
    }

    private void HandleRequest(HttpListenerContext context)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;

        response.AddHeader("Access-Control-Allow-Origin", "*");
        response.AddHeader("Access-Control-Allow-Methods", "GET, POST, OPTIONS");
        response.AddHeader("Access-Control-Allow-Headers", "Content-Type, X-AIVTuber-Token");

        if (request.HttpMethod == "OPTIONS")
        {
            WriteJsonResponse(response, HttpStatusCode.OK, "{\"ok\":true}");
            return;
        }

        string path = request.Url.AbsolutePath;
        if (request.HttpMethod == "GET" && string.Equals(path, "/status/", StringComparison.OrdinalIgnoreCase))
        {
            WriteJsonResponse(response, HttpStatusCode.OK, GetStatusJson());
            return;
        }

        if (request.HttpMethod == "POST" && string.Equals(path, "/tiktok/", StringComparison.OrdinalIgnoreCase))
        {
            HandleBridgePost(request, response);
            return;
        }

        WriteJsonResponse(response, HttpStatusCode.NotFound, "{\"ok\":false,\"error\":\"not_found\"}");
    }

    private void HandleBridgePost(HttpListenerRequest request, HttpListenerResponse response)
    {
        if (!IsBridgeAuthorized(request))
        {
            WriteJsonResponse(response, HttpStatusCode.Unauthorized, "{\"ok\":false,\"error\":\"unauthorized\"}");
            return;
        }

        if (!request.HasEntityBody || request.ContentLength64 <= 0 || request.ContentLength64 > MaxBridgeRequestChars)
        {
            WriteJsonResponse(response, HttpStatusCode.BadRequest, "{\"ok\":false,\"error\":\"invalid_body\"}");
            return;
        }

        string body;
        using (StreamReader reader = new StreamReader(request.InputStream, request.ContentEncoding ?? Encoding.UTF8))
        {
            body = reader.ReadToEnd();
        }

        if (string.IsNullOrWhiteSpace(body) || body.Length > MaxBridgeRequestChars)
        {
            WriteJsonResponse(response, HttpStatusCode.BadRequest, "{\"ok\":false,\"error\":\"invalid_body\"}");
            return;
        }

        int newCount = Interlocked.Increment(ref queuedBridgeEventCount);
        if (newCount > maxQueuedBridgeEvents)
        {
            Interlocked.Decrement(ref queuedBridgeEventCount);
            WriteJsonResponse(response, HttpStatusCode.TooManyRequests, "{\"ok\":false,\"error\":\"queue_full\"}");
            return;
        }

        bridgeEventQueue.Enqueue(body);
        WriteJsonResponse(response, HttpStatusCode.Accepted, "{\"ok\":true,\"queued\":true}");
    }

    private bool IsBridgeAuthorized(HttpListenerRequest request)
    {
        if (string.IsNullOrWhiteSpace(bridgeSharedSecret)) return true;

        string suppliedToken = request.Headers["X-AIVTuber-Token"];
        return !string.IsNullOrEmpty(suppliedToken) && string.Equals(suppliedToken, bridgeSharedSecret, StringComparison.Ordinal);
    }

    private static void WriteJsonResponse(HttpListenerResponse response, HttpStatusCode statusCode, string json)
    {
        byte[] buffer = Encoding.UTF8.GetBytes(json);
        response.StatusCode = (int)statusCode;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = buffer.Length;
        response.OutputStream.Write(buffer, 0, buffer.Length);
        response.Close();
    }

    private void DrainBridgeEvents()
    {
        int processed = 0;
        while (processed < maxBridgeEventsPerFrame && bridgeEventQueue.TryDequeue(out string body))
        {
            Interlocked.Decrement(ref queuedBridgeEventCount);
            processed++;

            try
            {
                LiveInboundData inbound = JsonUtility.FromJson<LiveInboundData>(body);
                if (inbound == null || string.IsNullOrWhiteSpace(inbound.type))
                {
                    Debug.LogWarning("⚠️ TikTokブリッジから無効なイベントを受信しました。");
                    continue;
                }

                DispatchBridgeEvent(inbound);
            }
            catch (Exception exception)
            {
                Debug.LogWarning($"⚠️ TikTokブリッジイベントの解析に失敗しました: {exception.Message}");
            }
        }
    }

    private void DispatchBridgeEvent(LiveInboundData inbound)
    {
        if (!RegisterEventId(inbound.eventId)) return;
        if (aiManager == null)
        {
            Debug.LogWarning("⚠️ AIManager が未設定のため、TikTokイベントを処理できません。");
            return;
        }

        string eventType = inbound.type.Trim().ToLowerInvariant();
        // 外部イベントとして受け付けるのはチャットとギフトだけ。
        if (eventType != "comment" && eventType != "gift") return;

        string userName = LimitText(inbound.userName, 64, "TikTokユーザー");
        // 表示名は呼びかけ用、userId は視聴者ごとの会話履歴を区別する内部キー用。
        string userId = LimitText(inbound.userId, 128, "");

        if (eventType == "comment")
        {
            string comment = LimitText(inbound.comment, 300, "");
            if (!string.IsNullOrWhiteSpace(comment))
            {
                string avatarUrl = LimitText(inbound.avatarUrl, 1024, "");
                aiManager.EnqueueChat(userName, comment, userId, avatarUrl);
            }
            return;
        }

        if (eventType == "gift")
        {
            string action = NormalizeAction(inbound.action);
            if (string.IsNullOrEmpty(action))
            {
                // 固定ギフト以外も、設定漏れを含めて常に2人ダンスにする。
                action = "Both_Gift";
            }

            int quantity = Mathf.Clamp(inbound.repeatCount, 1, 100);
            int unitCoinCount = Mathf.Clamp(inbound.coinCount, 1, 100000);
            string avatarUrl = LimitText(inbound.avatarUrl, 1024, "");
            aiManager.EnqueueAction(action, userName, avatarUrl, quantity, unitCoinCount);
            return;
        }

        Debug.LogWarning($"⚠️ 未対応のTikTokイベント種別を受信しました: {eventType}");
    }

    private bool RegisterEventId(string eventId)
    {
        if (string.IsNullOrWhiteSpace(eventId)) return true;

        string id = eventId.Trim();
        if (recentEventIdSet.Contains(id)) return false;

        recentEventIdSet.Add(id);
        recentEventIds.Enqueue(id);
        if (recentEventIds.Count > MaxRecentEventIds)
        {
            recentEventIdSet.Remove(recentEventIds.Dequeue());
        }
        return true;
    }

    private static string NormalizeAction(string action)
    {
        if (string.IsNullOrWhiteSpace(action)) return "";

        switch (action.Trim().ToLowerInvariant())
        {
            case "kuroe_gift": return "Kuroe_Gift";
            case "ruru_gift": return "Ruru_Gift";
            case "both_gift": return "Both_Gift";
            default: return "";
        }
    }

    private static string LimitText(string value, int maxLength, string fallback)
    {
        if (string.IsNullOrWhiteSpace(value)) return fallback;

        string trimmed = value.Trim().Replace("\r", " ").Replace("\n", " ");
        return trimmed.Length > maxLength ? trimmed.Substring(0, maxLength) : trimmed;
    }

    private string GetStatusJson()
    {
        StatusData data = new StatusData
        {
            ready = managerReady,
            kuroeCoins = cachedKuroeCoins,
            ruruCoins = cachedRuruCoins
        };
        return JsonUtility.ToJson(data);
    }

    void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.AssemblyReloadEvents.beforeAssemblyReload -= StopServer;
        UnityEditor.EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
#endif
        StopServer();
    }
    void OnDestroy() => StopServer();
    void OnApplicationQuit() => StopServer();

    private void StopServer()
    {
        isRunning = false;
        managerReady = false;
        HttpListener closing = listener;
        listener = null;
        if (closing != null)
        {
            // Independently attempt every cleanup even when Stop fails in Mono.
            try { closing.Stop(); } catch (Exception e) { Debug.LogWarning($"HTTP Stop: {e.Message}"); }
            try { closing.Close(); } catch (Exception e) { Debug.LogWarning($"HTTP Close: {e.Message}"); }
            try { closing.Abort(); } catch (Exception) { }
        }
        if (listenerThread != null && listenerThread.IsAlive)
        {
            listenerThread.Join(500);
        }
        listenerThread = null;
        if (Owners.TryGetValue(ownedPort, out UnityHttpServer owner) && ReferenceEquals(owner, this))
            Owners.Remove(ownedPort);
    }

    [Serializable]
    public class LiveInboundData
    {
        public string type;
        public string eventId;
        public string userName;
        public string userId;
        public string comment;
        public string giftName;
        public string action;
        public int repeatCount;
        public int coinCount;
        public string avatarUrl;
    }

    [Serializable]
    public class StatusData
    {
        public bool ready;
        public int kuroeCoins;
        public int ruruCoins;
    }
}
