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
    private bool isRunning = false;

    private readonly ConcurrentQueue<string> bridgeEventQueue = new ConcurrentQueue<string>();
    private readonly Queue<string> recentEventIds = new Queue<string>();
    private readonly HashSet<string> recentEventIdSet = new HashSet<string>();
    private int queuedBridgeEventCount = 0;
    private const int MaxRecentEventIds = 512;
    private const int MaxBridgeRequestChars = 8192;

    void Start()
    {
        if (aiManager == null)
        {
            aiManager = GetComponent<AIManager>();
        }

        listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/status/");
        listener.Prefixes.Add($"http://localhost:{port}/tiktok/");

        try
        {
            listener.Start();
            isRunning = true;
            listenerThread = new Thread(Listen) { IsBackground = true };
            listenerThread.Start();
            Debug.Log($"🌐 UI連携サーバーが起動しました: http://localhost:{port}/status/ / POST http://localhost:{port}/tiktok/");
            if (string.IsNullOrWhiteSpace(bridgeSharedSecret))
            {
                Debug.LogWarning("⚠️ TikTokブリッジの共有トークンが未設定です。ローカル利用でも本番配信前に設定してください。");
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"⚠️ UI連携サーバーの起動に失敗しました: {e.Message}");
        }
    }

    void Update()
    {
        DrainBridgeEvents();
    }

    private void Listen()
    {
        while (isRunning && listener.IsListening)
        {
            try
            {
                HttpListenerContext context = listener.GetContext();
                HandleRequest(context);
            }
            catch (Exception)
            {
                // スレッド終了時の例外をスキップ
            }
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
                Debug.Log($"💬 TikTokチャット受信: {userName}");
                aiManager.EnqueueChat(userName, comment, userId);
            }
            return;
        }

        if (eventType == "gift")
        {
            Debug.Log($"🎁 TikTokギフト受信: {LimitText(inbound.giftName, 80, "(名前なし)")} x{Mathf.Clamp(inbound.repeatCount, 1, 100)} / {userName}");
            string action = NormalizeAction(inbound.action);
            if (string.IsNullOrEmpty(action))
            {
                // 固定ギフト以外も、設定漏れを含めて常に2人ダンスにする。
                action = "Both_Gift";
                Debug.Log($"🎁 未マッピングのTikTokギフトを2人ダンスとして処理します: {LimitText(inbound.giftName, 80, "(名前なし)")}");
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
        StatusData data = new StatusData();
        if (aiManager != null)
        {
            data.kuroeCoins = aiManager.kuroeCoinCount;
            data.ruruCoins = aiManager.ruruCoinCount;
        }

        return JsonUtility.ToJson(data);
    }

    void OnDestroy()
    {
        isRunning = false;
        if (listener != null)
        {
            listener.Stop();
            listener.Close();
        }
        if (listenerThread != null && listenerThread.IsAlive)
        {
            listenerThread.Join(500);
        }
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
        public int kuroeCoins;
        public int ruruCoins;
    }
}
