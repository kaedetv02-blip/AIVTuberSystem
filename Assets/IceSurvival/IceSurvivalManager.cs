using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public enum IceRoundState { Idle, Countdown, Playing, Result }

[DisallowMultipleComponent]
public sealed class IceSurvivalManager : MonoBehaviour
{
    [Header("20-Layer Circular Hex Arena")]
    [SerializeField] private int layerCount = 20;
    [SerializeField] private float layerHeight = 3.2f;
    [SerializeField] private float hexRadius = 0.85f;
    [SerializeField] private float arenaRadius = 7.0f;
    [SerializeField] private float destroyBelowY = -15f;

    [Header("Magma (world-space height)")]
    [SerializeField] private float magmaY = -4.0f;
    [SerializeField] private Material magmaMaterial;

    [Header("Match Settings (3-Minute Single Match)")]
    [SerializeField, Min(30f)] private float roundTimeLimit = 180f;
    [SerializeField] private float countdownSeconds = 3f;
    [SerializeField] private float resultSeconds = 6f;
    [SerializeField] private Material tileMaterial;
    [SerializeField] private bool playRounds = false;
    [SerializeField] private float collapseInterval = 1.8f;
    [SerializeField] private float warningDuration = 1.5f;
    [SerializeField] private Color warningEmission = new Color(3.5f, 0.12f, 0.03f);

    [Header("Audio")]
    [SerializeField] private AudioClip explosionSound;
    [SerializeField, Range(0f, 1f)] private float explosionVolume = 0.85f;
    [SerializeField] private AudioClip tileStepSound;
    [SerializeField, Range(0f, 1f)] private float tileStepVolume = 0.55f;

    [Header("Players")]
    [SerializeField] private Transform character1;
    [SerializeField] private Transform character2;

    public IceRoundState State { get; private set; } = IceRoundState.Idle;
    public float StateSeconds { get; private set; }
    public float RoundElapsed { get; private set; }
    public float ElapsedTime => RoundElapsed;
    public int RoundNumber { get; private set; } = 1;
    public int Winner { get; private set; } = -1; // 0: Kuroe, 1: Ruru, -1: Draw
    private static int persistentKuroeWins = 0;
    private static int persistentRuruWins = 0;

    public int KuroeWins { get; private set; }
    public int RuruWins { get; private set; }
    public int KuroeScore
    {
        get => KuroeWins;
        set
        {
            KuroeWins = value;
            persistentKuroeWins = value;
        }
    }
    public int RuruScore
    {
        get => RuruWins;
        set
        {
            RuruWins = value;
            persistentRuruWins = value;
        }
    }

    public void ResetWins()
    {
        KuroeScore = 0;
        RuruScore = 0;
    }
    public int RemainingTileCount => allTiles.Count;
    public int TotalTileCount => allTiles.Count;
    public bool IsRunning { get; private set; }
    public int LayerCount => layerCount;
    public float LayerHeight => layerHeight;
    public float ArenaRadius => arenaRadius;
    public float CollapseInterval => collapseInterval;
    public float RoundTimeLimit => roundTimeLimit;
    public float RoundTimeRemaining => Mathf.Max(0f, roundTimeLimit - RoundElapsed);
    public float DefeatHeight => magmaY + 1.2f;

    public int GridSize => 8;
    public Transform MagmaSurface => magmaObj != null ? magmaObj.transform : null;
    public event Action<string> OnInterferenceTriggered;
    public event Action<int, string> OnBombTriggered; // (targetPlayerIndex, senderName)
    public event Action<int, float> OnExplosionTriggered; // (targetPlayerIndex, trauma)
    public event Action<int> RoundFinished;
    public event Action<int> CharacterDefeated;
    public event Action MatchEnded;

    public Vector3 GetTileSpawnPosition(int x, int z)
    {
        float topY = (layerCount - 1) * layerHeight + 0.45f;
        float center = 3.5f;
        return transform.TransformPoint(new Vector3((x - center) * 0.9f, topY, (z - center) * 0.9f));
    }

    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int RimColorId = Shader.PropertyToID("_RimColor");
    private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

    private sealed class HexTile
    {
        public GameObject Instance;
        public Rigidbody Body;
        public Renderer Renderer;
        public Collider Collider;
        public Vector3 LocalPosition;
        public int Layer;
        public bool Warning;
        public bool Falling;
        public float FallStartTime;
        public float SteppedTime;
        public MaterialPropertyBlock PropBlock;
        public Color BaseColor;
        public Color RimColor;
    }

    private readonly List<HexTile> allTiles = new List<HexTile>();
    private readonly Dictionary<Collider, HexTile> colliderToTile = new Dictionary<Collider, HexTile>();
    private readonly Player[] players = new Player[2];
    private Mesh sharedHexMesh;
    private GameObject magmaObj;
    private Coroutine gameRoutine;
    private AudioSource effectsAudio;

    private sealed class Player
    {
        public Transform Transform;
        public Rigidbody Body;
        public Vector3 SpawnPos;
    }

    private void Awake()
    {
        if (layerHeight < 3.0f) layerHeight = 3.2f;
        if (hexRadius < 0.75f) hexRadius = 0.85f;
        if (arenaRadius < 6.0f) arenaRadius = 7.0f;
        // A stream round must always resolve inside three minutes. Keep old
        // scene/prefab serialised values from silently restoring the 10 minute rule.
        roundTimeLimit = Mathf.Clamp(roundTimeLimit, 30f, 180f);
        countdownSeconds = 3f;
        resultSeconds = 4.5f;
        sharedHexMesh = CreateRoundedHexPrismMesh(hexRadius, 0.28f, 0.22f);
        KuroeWins = persistentKuroeWins;
        RuruWins = persistentRuruWins;
        effectsAudio = gameObject.GetComponent<AudioSource>();
        if (effectsAudio == null) effectsAudio = gameObject.AddComponent<AudioSource>();
        effectsAudio.playOnAwake = false;
        effectsAudio.loop = false;
        effectsAudio.spatialBlend = 0f;
    }

    public Transform GetCharacter(int index) => index == 0 ? character1 : character2;

    /// <summary>
    /// キャラクターの現在の実座標を取得します。ラグドール中であればHipsのワールド座標を返します。
    /// </summary>
    public Vector3 GetPlayerPosition(int index)
    {
        Transform ch = GetCharacter(index);
        if (ch == null) return Vector3.zero;
        var ragdoll = ch.GetComponent<HumanoidRagdoll>();
        if (ragdoll != null && ragdoll.IsRagdolled && ragdoll.HipsTransform != null)
        {
            return ragdoll.HipsTransform.position;
        }
        return ch.position;
    }

    public int GetPlayerLayer(int index)
    {
        Transform ch = GetCharacter(index);
        if (ch == null) return 1;
        Vector3 pos = GetPlayerPosition(index);
        float relY = pos.y - transform.position.y;
        return Mathf.Clamp(Mathf.FloorToInt((relY + 0.6f) / layerHeight) + 1, 1, layerCount);
    }

    public void StartGame()
    {
        if (IsRunning) return;
        if (character1 == null || character2 == null)
        {
            var anims = FindObjectsByType<Animator>(FindObjectsSortMode.None);
            foreach (var anim in anims)
            {
                if (anim.name.Contains("Kuroe")) character1 = anim.transform;
                if (anim.name.Contains("Ruru")) character2 = anim.transform;
            }
        }
        if (character1 != null && character1.GetComponent<HumanoidRagdoll>() == null)
            character1.gameObject.AddComponent<HumanoidRagdoll>();
        if (character2 != null && character2.GetComponent<HumanoidRagdoll>() == null)
            character2.gameObject.AddComponent<HumanoidRagdoll>();

        players[0] = new Player { Transform = character1, Body = character1 != null ? character1.GetComponent<Rigidbody>() : null };
        players[1] = new Player { Transform = character2, Body = character2 != null ? character2.GetComponent<Rigidbody>() : null };

        BuildArena();
        SpawnPlayersTopLayer();

        IsRunning = true;
        Winner = -1;
        RoundElapsed = 0f;
        State = IceRoundState.Countdown;
        StateSeconds = countdownSeconds;

        if (gameRoutine != null) StopCoroutine(gameRoutine);
        gameRoutine = StartCoroutine(MatchRoutine());
    }

    public void StopAndResetGame()
    {
        IsRunning = false;
        State = IceRoundState.Idle;
        if (gameRoutine != null) { StopCoroutine(gameRoutine); gameRoutine = null; }
        players[0]?.Transform?.GetComponent<HumanoidRagdoll>()?.ResetRagdoll();
        players[1]?.Transform?.GetComponent<HumanoidRagdoll>()?.ResetRagdoll();
        ClearArena();
    }

    private void SpawnPlayersTopLayer()
    {
        float topY = (layerCount - 1) * layerHeight;
        
        // 最上層（topLayer）のタイルから、左右それぞれで安定した足場となるタイルを検索
        HexTile leftTile = null;
        HexTile rightTile = null;
        float bestLeftDist = float.MaxValue;
        float bestRightDist = float.MaxValue;

        int topLayer = layerCount - 1;
        Vector2 targetLeft = new Vector2(-3.8f, 0f);
        Vector2 targetRight = new Vector2(3.8f, 0f);

        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile tile = allTiles[i];
            if (tile.Layer != topLayer || tile.Instance == null) continue;
            Vector2 pos2D = new Vector2(tile.LocalPosition.x, tile.LocalPosition.z);
            if (pos2D.x < -0.4f)
            {
                float d = Vector2.Distance(pos2D, targetLeft);
                if (d < bestLeftDist) { bestLeftDist = d; leftTile = tile; }
            }
            else if (pos2D.x > 0.4f)
            {
                float d = Vector2.Distance(pos2D, targetRight);
                if (d < bestRightDist) { bestRightDist = d; rightTile = tile; }
            }
        }

        Vector3 pos0 = leftTile != null ? leftTile.Instance.transform.position + Vector3.up * 0.35f
                                        : transform.TransformPoint(new Vector3(-3.8f, topY + 0.35f, 0f));
        Vector3 pos1 = rightTile != null ? rightTile.Instance.transform.position + Vector3.up * 0.35f
                                         : transform.TransformPoint(new Vector3(3.8f, topY + 0.35f, 0f));

        if (players[0] != null && players[0].Transform != null)
        {
            players[0].Transform.GetComponent<HumanoidRagdoll>()?.ResetRagdoll();
            players[0].Transform.position = pos0;
            players[0].Transform.rotation = Quaternion.Euler(0, 90, 0);
            if (players[0].Body != null)
            {
                if (!players[0].Body.isKinematic)
                {
                    players[0].Body.linearVelocity = Vector3.zero;
                    players[0].Body.angularVelocity = Vector3.zero;
                }
                players[0].Body.isKinematic = true;
                players[0].Body.position = pos0;
                players[0].Body.rotation = Quaternion.Euler(0, 90, 0);
            }
        }
        if (players[1] != null && players[1].Transform != null)
        {
            players[1].Transform.GetComponent<HumanoidRagdoll>()?.ResetRagdoll();
            players[1].Transform.position = pos1;
            players[1].Transform.rotation = Quaternion.Euler(0, -90, 0);
            if (players[1].Body != null)
            {
                if (!players[1].Body.isKinematic)
                {
                    players[1].Body.linearVelocity = Vector3.zero;
                    players[1].Body.angularVelocity = Vector3.zero;
                }
                players[1].Body.isKinematic = true;
                players[1].Body.position = pos1;
                players[1].Body.rotation = Quaternion.Euler(0, -90, 0);
            }
        }
    }

    private void Update()
    {
        if (!IsRunning) return;

        // 落下タイルのクリーンアップ（落下開始から1.8秒経過、または下限Y到達で消滅）
        for (int i = allTiles.Count - 1; i >= 0; i--)
        {
            HexTile tile = allTiles[i];
            if (tile.Falling && (tile.Instance == null || (Time.time - tile.FallStartTime >= 1.8f) || tile.Instance.transform.position.y <= destroyBelowY))
            {
                if (tile.Collider != null) colliderToTile.Remove(tile.Collider);
                allTiles.RemoveAt(i);
                if (tile.Instance != null) Destroy(tile.Instance);
            }
        }

        if (State == IceRoundState.Countdown)
        {
            StateSeconds -= Time.deltaTime;
            if (StateSeconds <= 0f)
            {
                State = IceRoundState.Playing;
                // カウントダウン終了：物理挙動・AI移動を開始
                if (players[0]?.Body != null) players[0].Body.isKinematic = false;
                if (players[1]?.Body != null) players[1].Body.isKinematic = false;
            }
            return;
        }

        if (State == IceRoundState.Playing)
        {
            RoundElapsed += Time.deltaTime;

            // プレイヤーの足元タイル検知（Hex-A-Gone式 踏んだら1.0秒で崩落）
            CheckSteppedTiles();

            // 溶岩落下判定（先にDefeatHeight以下に落ちた方が負け、ラグドール中もHipsの高さで即座に判定）
            bool kuroeFell = GetCharacter(0) != null && GetPlayerPosition(0).y <= DefeatHeight;
            bool ruruFell = GetCharacter(1) != null && GetPlayerPosition(1).y <= DefeatHeight;

            if (kuroeFell || ruruFell || RoundElapsed >= roundTimeLimit)
            {
                if (kuroeFell) CharacterDefeated?.Invoke(0);
                if (ruruFell) CharacterDefeated?.Invoke(1);

                if (kuroeFell && ruruFell) Winner = -1;
                else if (kuroeFell) Winner = 1; // Ruru Wins
                else if (ruruFell) Winner = 0;  // Kuroe Wins
                else
                {
                    // Time-up: higher layer/height wins. An exact tie is resolved
                    // deterministically so every round has a winner by three minutes.
                    int l0 = GetPlayerLayer(0), l1 = GetPlayerLayer(1);
                    if (l0 != l1) Winner = l0 > l1 ? 0 : 1;
                    else
                    {
                        float y0 = GetPlayerPosition(0).y;
                        float y1 = GetPlayerPosition(1).y;
                        Winner = !Mathf.Approximately(y0, y1) ? (y0 > y1 ? 0 : 1) : (KuroeWins <= RuruWins ? 0 : 1);
                    }
                }

                if (Winner == 0)
                {
                    KuroeScore++;
                    Debug.Log($"<color=cyan>[IceSurvival]</color> クロエ勝利！ 累計勝利数: クロエ {KuroeWins}勝 - ルル {RuruWins}勝");
                }
                else if (Winner == 1)
                {
                    RuruScore++;
                    Debug.Log($"<color=pink>[IceSurvival]</color> ルル勝利！ 累計勝利数: クロエ {KuroeWins}勝 - ルル {RuruWins}勝");
                }
                else
                {
                    Debug.Log($"<color=white>[IceSurvival]</color> 引き分け！ 累計勝利数: クロエ {KuroeWins}勝 - ルル {RuruWins}勝");
                }

                State = IceRoundState.Result;
                StateSeconds = resultSeconds;
                RoundFinished?.Invoke(Winner);
            }
        }
        else if (State == IceRoundState.Result)
        {
            StateSeconds -= Time.deltaTime;
            if (StateSeconds <= 0f)
            {
                IsRunning = false;
                // 勝者発表演出が終了したら、購読側（PhaseManager）に通知
                MatchEnded?.Invoke();
            }
        }
    }

    private readonly Collider[] stepOverlapHits = new Collider[12];

    private void CheckSteppedTiles()
    {
        for (int p = 0; p < 2; p++)
        {
            Transform ch = GetCharacter(p);
            if (ch == null) continue;

            Vector3 chPos = GetPlayerPosition(p);
            int count = Physics.OverlapSphereNonAlloc(chPos + Vector3.up * 0.1f, 0.35f, stepOverlapHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider col = stepOverlapHits[i];
                if (col != null && colliderToTile.TryGetValue(col, out HexTile tile))
                {
                    if (!tile.Warning && !tile.Falling)
                    {
                        StartCoroutine(TileStepCollapseRoutine(tile, true));
                    }
                }
            }
        }
    }

    private IEnumerator TileStepCollapseRoutine(HexTile tile, bool playStepSound)
    {
        tile.Warning = true;
        if (playStepSound && effectsAudio != null && tileStepSound != null)
            effectsAudio.PlayOneShot(tileStepSound, tileStepVolume);
        float elapsed = 0f;
        float duration = Mathf.Max(0.1f, warningDuration); // 踏んでからグラグラ揺れ、崩落するまでの猶予
        Vector3 origLocalPos = tile.LocalPosition;
        Vector3 restingScale = tile.Instance != null ? tile.Instance.transform.localScale : Vector3.one;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(elapsed / duration);

            // グラグラ揺れ（時間経過とともにピッチ・ロール・ヨーの傾きと沈み込みが激しくなる）
            float shakeIntensity = progress * progress;
            float pitch = Mathf.Sin(elapsed * 32f) * (1.5f + 5.5f * shakeIntensity);
            float roll = Mathf.Cos(elapsed * 26f) * (1.5f + 5.5f * shakeIntensity);
            float yaw = Mathf.Sin(elapsed * 20f) * (2f * shakeIntensity);
            float sinkY = -0.12f * shakeIntensity;
            float jitterX = Mathf.Sin(elapsed * 45f) * 0.035f * shakeIntensity;
            float jitterZ = Mathf.Cos(elapsed * 40f) * 0.035f * shakeIntensity;

            if (tile.Instance != null)
            {
                // A damped squash-and-stretch gives the first footstep a soft rebound.
                float squash = playStepSound ? Mathf.Sin(elapsed * 17f) * Mathf.Exp(-elapsed * 4.5f) * 0.24f : 0f;
                float heightScale = 1f - squash;
                float widthScale = 1f / Mathf.Sqrt(heightScale);
                tile.Instance.transform.localScale = Vector3.Scale(restingScale, new Vector3(widthScale, heightScale, widthScale));
                tile.Instance.transform.localPosition = origLocalPos + new Vector3(jitterX, sinkY, jitterZ);
                tile.Instance.transform.localRotation = Quaternion.Euler(pitch, yaw, roll);
            }

            // 警告色の点滅（崩落寸前になると高速点滅）
            float pulseFreq = 14f + 28f * shakeIntensity;
            float pulse = 0.5f + 0.5f * Mathf.Cos(elapsed * pulseFreq);
            if (tile.Renderer != null)
            {
                tile.PropBlock.SetColor(BaseColorId, Color.Lerp(tile.BaseColor, new Color(0.95f, 0.15f, 0.1f), pulse));
                tile.PropBlock.SetColor(EmissionColorId, new Color(1.2f, 0.2f, 0.05f) * pulse);
                tile.Renderer.SetPropertyBlock(tile.PropBlock);
            }
            yield return null;
        }

        tile.Warning = false;
        tile.Falling = true;
        tile.FallStartTime = Time.time;
        if (tile.Collider != null)
        {
            tile.Collider.enabled = false;
            colliderToTile.Remove(tile.Collider);
        }

        // ふわりとゆっくり舞い落ちるスローフォール演出へ移行
        StartCoroutine(SlowFallRoutine(tile));
    }

    private IEnumerator SlowFallRoutine(HexTile tile)
    {
        if (tile == null || tile.Instance == null) yield break;

        // 物理エンジンの急降下を無効化し、カスタムのふわりとした自然な下降制御を行う
        if (tile.Body != null)
        {
            if (!tile.Body.isKinematic)
            {
                tile.Body.linearVelocity = Vector3.zero;
                tile.Body.angularVelocity = Vector3.zero;
            }
            tile.Body.isKinematic = true;
        }

        Transform t = tile.Instance.transform;
        Vector3 rotAxis = new Vector3(UnityEngine.Random.Range(-1f, 1f), UnityEngine.Random.Range(-0.5f, 0.5f), UnityEngine.Random.Range(-1f, 1f)).normalized;
        float rotSpeed = UnityEngine.Random.Range(20f, 45f);
        float fallDuration = 2.4f;
        float elapsed = 0f;
        Vector3 initialScale = t.localScale;

        while (elapsed < fallDuration && tile.Instance != null)
        {
            elapsed += Time.deltaTime;
            float fallProgress = elapsed / fallDuration;

            // 最初はゆっくり沈み込み、最大2.3m/s程度でふわりと落下
            float targetSpeed = Mathf.Lerp(0.6f, 2.3f, Mathf.SmoothStep(0f, 1f, fallProgress * 1.5f));
            t.position += Vector3.down * targetSpeed * Time.deltaTime;

            // 優雅な回転
            t.Rotate(rotAxis, rotSpeed * Time.deltaTime, Space.Self);

            // 落下後半（1.2秒以降）から徐々に小さくなって闇へ溶けるように消滅
            if (fallProgress > 0.5f)
            {
                float shrinkT = (fallProgress - 0.5f) / 0.5f;
                t.localScale = Vector3.Lerp(initialScale, Vector3.zero, shrinkT * shrinkT);
            }

            yield return null;
        }

        if (tile.Collider != null) colliderToTile.Remove(tile.Collider);
        allTiles.Remove(tile);
        if (tile.Instance != null) Destroy(tile.Instance);
    }

    private IEnumerator MatchRoutine()
    {
        // カウントダウン待ち
        while (State == IceRoundState.Countdown) yield return null;

        // 自然崩落ルーチン（各層が少しずつゆっくり崩れていく）
        while (State == IceRoundState.Playing)
        {
            // The last minute accelerates the arena to keep the ending tense.
            float pace = RoundTimeRemaining <= 60f ? collapseInterval * 0.55f : collapseInterval;
            yield return new WaitForSeconds(Mathf.Max(0.25f, pace));

            // 各層からランダムに1〜2枚を警告崩落
            if (allTiles.Count > 0)
            {
                HexTile randomTile = allTiles[UnityEngine.Random.Range(0, allTiles.Count)];
                if (randomTile != null && !randomTile.Warning && !randomTile.Falling)
                {
                    StartCoroutine(TileStepCollapseRoutine(randomTile, false));
                }
            }
        }
    }

    // =========================================================================
    // 妨害システム: 爆弾（Bomb）のみのシンプル仕様
    // =========================================================================

    public void TriggerBombInterference(int targetPlayerIndex, string senderName = "視聴者")
    {
        if (!IsRunning || State != IceRoundState.Playing) return;
        Transform targetChar = GetCharacter(targetPlayerIndex);
        if (targetChar == null) return;

        string targetName = targetPlayerIndex == 0 ? "KUROE" : "RURU";
        OnInterferenceTriggered?.Invoke($"[BOMB ALERT] {senderName} -> TARGET: {targetName}!");
        OnBombTriggered?.Invoke(targetPlayerIndex, senderName);

        StartCoroutine(SpawnBombRoutine(targetChar, targetPlayerIndex));
    }

    private IEnumerator SpawnBombRoutine(Transform targetChar, int targetPlayerIndex)
    {
        if (targetChar == null) yield break;

        Vector3 initPos = GetPlayerPosition(targetPlayerIndex);

        // ターゲットの頭上2.8mに赤い爆弾を生成
        GameObject bomb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        bomb.name = "GiftBomb";
        bomb.transform.position = initPos + Vector3.up * 2.8f;
        bomb.transform.localScale = Vector3.one * 0.68f;

        // コライダーはトリガーにし、キャラやタイルに物理衝突して弾き飛ばされないようにする
        var col = bomb.GetComponent<Collider>();
        if (col != null) col.isTrigger = true;

        var rend = bomb.GetComponent<Renderer>();
        rend.material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
        rend.material.color = Color.black;

        float totalDuration = 1.15f;
        float elapsed = 0f;

        while (elapsed < totalDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / totalDuration);

            // キャラクターが走って逃げても（またはラグドールで倒れていても）、常に頭上を追尾しながら直撃高度（1.55m）へ向かって降下
            Vector3 currentPos = GetPlayerPosition(targetPlayerIndex);
            float currentHeight = Mathf.Lerp(2.8f, 1.55f, t);
            bomb.transform.position = new Vector3(currentPos.x, currentPos.y + currentHeight, currentPos.z);

            // 点滅速度が爆発直前にかけて急激に加速（6Hz -> 22Hz）
            float blinkSpeed = Mathf.Lerp(6f, 22f, t);
            float blink = Mathf.PingPong(Time.time * blinkSpeed, 1f);
            rend.material.color = Color.Lerp(Color.black, Color.red, blink);

            // 爆弾本体が威圧的に微振動
            float scaleJitter = 1f + (Mathf.Sin(Time.time * 30f) * 0.08f * t);
            bomb.transform.localScale = Vector3.one * (0.68f * scaleJitter);

            yield return null;
        }

        // 起爆：キャラクターの身体中心（確実な直撃）で爆発
        Vector3 explodePos = GetPlayerPosition(targetPlayerIndex) + Vector3.up * 0.85f;

        Destroy(bomb);

        // 爆発！
        Explode(explodePos, targetPlayerIndex);
    }

    private void Explode(Vector3 center, int targetPlayerIndex)
    {
        if (effectsAudio != null && explosionSound != null)
            effectsAudio.PlayOneShot(explosionSound, explosionVolume);

        // カメラ演出（画面シェイク ＋ FOV衝撃パンチ）
        OnExplosionTriggered?.Invoke(targetPlayerIndex, 0.95f);

        // 迫力ある爆発エフェクト群を生成
        StartCoroutine(SpawnExplosionVfxRoutine(center));

        // 範囲内のタイルを吹き飛ばす＆ゆっくり崩落（爆心地直下のみ）
        float blastRadius = 2.0f;
        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile tile = allTiles[i];
            if (tile.Instance == null || tile.Falling) continue;
            float dist = Vector3.Distance(center, tile.Instance.transform.position);
            if (dist <= blastRadius)
            {
                tile.Falling = true;
                tile.FallStartTime = Time.time;
                if (tile.Collider != null)
                {
                    tile.Collider.enabled = false;
                    colliderToTile.Remove(tile.Collider);
                }
                StartCoroutine(SlowFallRoutine(tile));
            }
        }

        // 被弾対象のキャラクターのみを即座にラグドール化して吹き飛ばし、2秒間倒伏させる
        Transform targetChar = GetCharacter(targetPlayerIndex);
        if (targetChar != null)
        {
            HumanoidRagdoll ragdoll = targetChar.GetComponent<HumanoidRagdoll>();
            if (ragdoll == null) ragdoll = targetChar.gameObject.AddComponent<HumanoidRagdoll>();
            ragdoll.BlowAway(center, 1.0f);
        }
    }

    public static Vector3 CalculateContainedBlastVelocity(Vector3 playerPosition, Vector3 arenaCenter)
    {
        Vector3 toCenter = arenaCenter - playerPosition;
        toCenter.y = 0f;
        if (toCenter.sqrMagnitude > 0.01f) toCenter.Normalize();
        return toCenter * 1.8f + Vector3.up * 2.4f;
    }

    private IEnumerator SpawnExplosionVfxRoutine(Vector3 center)
    {
        // 1. 瞬間的な強烈閃光ライト
        GameObject lightObj = new GameObject("ExplosionLight");
        lightObj.transform.position = center + Vector3.up * 0.5f;
        Light explLight = lightObj.AddComponent<Light>();
        explLight.type = LightType.Point;
        explLight.range = 14f;
        explLight.intensity = 5.5f;
        explLight.color = new Color(1f, 0.55f, 0.15f);

        // 2. 膨張する火球コア
        GameObject fireball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        fireball.name = "ExplosionFireball";
        fireball.transform.position = center;
        fireball.transform.localScale = Vector3.one * 0.7f;
        fireball.GetComponent<Collider>().enabled = false;
        var fbRend = fireball.GetComponent<Renderer>();
        fbRend.material = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        fbRend.material.color = new Color(1.6f, 1.2f, 0.4f, 1f);

        // 3. 地面を広がる衝撃波リング
        GameObject shockwave = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        shockwave.name = "ExplosionShockwave";
        shockwave.transform.position = center + Vector3.up * 0.05f;
        shockwave.transform.localScale = new Vector3(0.8f, 0.02f, 0.8f);
        shockwave.GetComponent<Collider>().enabled = false;
        var swRend = shockwave.GetComponent<Renderer>();
        swRend.material = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color"));
        swRend.material.color = new Color(1f, 0.45f, 0.1f, 0.75f);

        // 4. 飛び散る火花＆煙のParticleSystem
        GameObject pGo = new GameObject("ExplosionParticles");
        pGo.transform.position = center + Vector3.up * 0.25f;
        ParticleSystem ps = pGo.AddComponent<ParticleSystem>();
        // AddComponent starts a ParticleSystem immediately. Duration and the other
        // structural modules may only be changed after it has fully stopped.
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.duration = 0.5f;
        main.loop = false;
        main.startLifetime = 0.85f;
        main.startSpeed = 8.5f;
        main.startSize = 0.35f;
        main.startColor = new Color(1f, 0.65f, 0.15f);
        main.gravityModifier = 0.9f;

        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new ParticleSystem.Burst[] { new ParticleSystem.Burst(0f, 45) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Sphere;
        shape.radius = 0.4f;

        var col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new GradientColorKey[] { new GradientColorKey(new Color(1f, 0.9f, 0.3f), 0f), new GradientColorKey(new Color(1f, 0.25f, 0.05f), 0.5f), new GradientColorKey(new Color(0.2f, 0.2f, 0.2f), 1f) },
            new GradientAlphaKey[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f) }
        );
        col.color = grad;

        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        AnimationCurve sizeCurve = new AnimationCurve();
        sizeCurve.AddKey(0f, 1f);
        sizeCurve.AddKey(1f, 0.15f);
        sol.size = new ParticleSystem.MinMaxCurve(1f, sizeCurve);

        var pRend = pGo.GetComponent<ParticleSystemRenderer>();
        Shader partShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Mobile/Particles/Additive") ?? Shader.Find("Particles/Standard Unlit");
        if (partShader != null) pRend.material = new Material(partShader);
        ps.Play();
        Destroy(pGo, 1.6f);

        // 5. 飛び散る破片（Debris）
        for (int d = 0; d < 8; d++)
        {
            GameObject deb = GameObject.CreatePrimitive(PrimitiveType.Cube);
            deb.name = "ExplosionDebris";
            deb.transform.position = center + Vector3.up * 0.3f + UnityEngine.Random.insideUnitSphere * 0.25f;
            deb.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.12f, 0.22f);
            deb.GetComponent<Collider>().enabled = false;
            var debRend = deb.GetComponent<Renderer>();
            debRend.material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"));
            debRend.material.color = Color.Lerp(new Color(0.15f, 0.15f, 0.15f), new Color(1f, 0.45f, 0.1f), UnityEngine.Random.value);
            var debRb = deb.AddComponent<Rigidbody>();
            Vector3 launch = (deb.transform.position - center).normalized * UnityEngine.Random.Range(5f, 10f) + Vector3.up * UnityEngine.Random.Range(3f, 7f);
            debRb.linearVelocity = launch;
            debRb.angularVelocity = UnityEngine.Random.insideUnitSphere * 18f;
            Destroy(deb, UnityEngine.Random.Range(0.6f, 0.9f));
        }

        // 膨張アニメーション
        float elapsed = 0f;
        float vfxDuration = 0.35f;
        while (elapsed < vfxDuration)
        {
            elapsed += Time.deltaTime;
            float t = elapsed / vfxDuration;

            // 火球の急速膨張と色変化
            if (fireball != null)
            {
                fireball.transform.localScale = Vector3.one * Mathf.Lerp(0.7f, 4.2f, Mathf.Sqrt(t));
                Color fbCol = Color.Lerp(new Color(1.6f, 1.2f, 0.4f, 1f), new Color(0.8f, 0.2f, 0.05f, 0f), t);
                fbRend.material.color = fbCol;
            }

            // 衝撃波リングの拡大
            if (shockwave != null)
            {
                float swRadius = Mathf.Lerp(0.8f, 6.5f, Mathf.Sqrt(t));
                shockwave.transform.localScale = new Vector3(swRadius, 0.02f, swRadius);
                swRend.material.color = Color.Lerp(new Color(1f, 0.45f, 0.1f, 0.75f), new Color(0.9f, 0.1f, 0.02f, 0f), t);
            }

            // 閃光の減衰
            if (explLight != null)
            {
                explLight.intensity = Mathf.Lerp(5.5f, 0f, t * 1.5f);
            }

            yield return null;
        }

        if (fireball != null) Destroy(fireball);
        if (shockwave != null) Destroy(shockwave);
        if (lightObj != null) Destroy(lightObj);
    }

    // =========================================================================
    // アリーナ生成: 20層の円形六角形タワー
    // =========================================================================

    private void BuildArena()
    {
        ClearArena();

        if (layerHeight < 3.0f) layerHeight = 3.2f;
        if (hexRadius < 0.75f) hexRadius = 0.85f;
        if (arenaRadius < 6.0f) arenaRadius = 7.0f;
        if (sharedHexMesh == null) sharedHexMesh = CreateRoundedHexPrismMesh(hexRadius, 0.28f, 0.22f);

        if (tileMaterial == null)
        {
            tileMaterial = Resources.Load<Material>("Mat_IceTile") ?? 
                AssetMaterial("Mat_IceTile", "IceSurvival/Frosted Ice");
        }

        List<Vector2> hexCoords = GenerateHexRingPositions(hexRadius, arenaRadius);

        for (int layer = 0; layer < layerCount; layer++)
        {
            float layerY = layer * layerHeight;
            Color layerColor = GetLayerColor(layer, layerCount);
            // 視認性の高いはっきりとした明るい色合い（フロストアイス＆層ごとのアクセントカラーを強調）
            Color baseColor = Color.Lerp(new Color(0.40f, 0.50f, 0.62f, 1f), layerColor, 0.65f);
            Color rimColor = Color.Lerp(layerColor, Color.white, 0.25f);
            rimColor.a = 1f;

            foreach (Vector2 coord in hexCoords)
            {
                GameObject tileGo = new GameObject($"HexTile_L{layer}");
                tileGo.transform.SetParent(transform, false);
                tileGo.transform.localPosition = new Vector3(coord.x, layerY, coord.y);

                var mf = tileGo.AddComponent<MeshFilter>();
                mf.sharedMesh = sharedHexMesh;

                var mr = tileGo.AddComponent<MeshRenderer>();
                mr.sharedMaterial = tileMaterial;

                var col = tileGo.AddComponent<MeshCollider>();
                col.sharedMesh = sharedHexMesh;
                col.convex = true;

                var rb = tileGo.AddComponent<Rigidbody>();
                rb.isKinematic = true;
                rb.useGravity = true;

                var mpb = new MaterialPropertyBlock();
                mpb.SetColor(BaseColorId, baseColor);
                mpb.SetColor(RimColorId, rimColor);
                mpb.SetColor(EmissionColorId, Color.black);
                mr.SetPropertyBlock(mpb);

                HexTile tile = new HexTile
                {
                    Instance = tileGo,
                    Body = rb,
                    Renderer = mr,
                    Collider = col,
                    LocalPosition = tileGo.transform.localPosition,
                    Layer = layer,
                    PropBlock = mpb,
                    BaseColor = baseColor,
                    RimColor = rimColor
                };

                allTiles.Add(tile);
                colliderToTile[col] = tile;
            }
        }

        // 溶岩プラットフォームの生成
        CreateMagmaPlane();

        // プレイヤーおよびオブジェクトのフィールド外落下・飛び出しを完全防止する円筒バウンダリ壁
        CreateArenaBoundaryWalls();
    }

    private GameObject boundaryWallObj;

    /// <summary>
    /// アリーナ全周を取り囲む不可視の円筒コライダー壁。
    /// 走法・大ジャンプ・爆風時でもキャラクターがフィールド外へ落ちたり飛び出したりするのを物理的に完全防止する。
    /// </summary>
    private void CreateArenaBoundaryWalls()
    {
        if (boundaryWallObj != null) Destroy(boundaryWallObj);
        boundaryWallObj = new GameObject("ArenaBoundaryWalls");
        boundaryWallObj.transform.SetParent(transform, false);

        int segmentCount = 32;
        float radius = arenaRadius + 0.25f;
        float totalHeight = (layerCount * layerHeight) + 14f;
        float centerY = magmaY + totalHeight * 0.5f;

        // タイル境界と同じ摩擦ゼロの物理マテリアル（引っ掛かりを防止しスムーズに沿って動ける）
        PhysicsMaterial wallMat = new PhysicsMaterial("BoundaryWallMat")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            bounciness = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };

        // セグメントごとの幅（円周を32分割 + オーバーラップ）
        float perimeter = 2f * Mathf.PI * radius;
        float segmentWidth = (perimeter / segmentCount) * 1.18f;

        for (int i = 0; i < segmentCount; i++)
        {
            float angle = (i * 360f / segmentCount) * Mathf.Deg2Rad;
            Vector3 pos = new Vector3(Mathf.Cos(angle) * radius, centerY, Mathf.Sin(angle) * radius);
            Quaternion rot = Quaternion.Euler(0f, -angle * Mathf.Rad2Deg + 90f, 0f);

            GameObject segment = new GameObject($"WallSegment_{i:D2}");
            segment.transform.SetParent(boundaryWallObj.transform, false);
            segment.transform.localPosition = pos;
            segment.transform.localRotation = rot;

            BoxCollider col = segment.AddComponent<BoxCollider>();
            col.size = new Vector3(segmentWidth, totalHeight, 0.45f);
            col.sharedMaterial = wallMat;
        }

        // 天井コライダー（爆風等でプレイヤーが遥か上空へ飛び抜けないようにする）
        GameObject ceiling = new GameObject("ArenaCeiling");
        ceiling.transform.SetParent(boundaryWallObj.transform, false);
        ceiling.transform.localPosition = new Vector3(0f, (layerCount - 1) * layerHeight + 8f, 0f);
        BoxCollider ceilingCol = ceiling.AddComponent<BoxCollider>();
        ceilingCol.size = new Vector3(radius * 2.5f, 1f, radius * 2.5f);
        ceilingCol.sharedMaterial = wallMat;
    }

    private void CreateMagmaPlane()
    {
        if (magmaObj != null) Destroy(magmaObj);
        magmaObj = GameObject.CreatePrimitive(PrimitiveType.Cube);
        magmaObj.name = "ArenaMagma";
        magmaObj.transform.SetParent(transform, false);
        magmaObj.transform.localPosition = new Vector3(0, magmaY, 0);
        magmaObj.transform.localScale = new Vector3(120f, 1f, 120f);

        var boxCol = magmaObj.GetComponent<BoxCollider>();
        if (boxCol != null) boxCol.isTrigger = true;

        var rend = magmaObj.GetComponent<Renderer>();
        if (magmaMaterial != null) rend.material = magmaMaterial;
        else rend.material.color = new Color(0.92f, 0.32f, 0.06f);
    }

    private void ClearArena()
    {
        foreach (var tile in allTiles)
        {
            if (tile.Instance != null) Destroy(tile.Instance);
        }
        allTiles.Clear();
        colliderToTile.Clear();
        if (magmaObj != null) { Destroy(magmaObj); magmaObj = null; }
        if (boundaryWallObj != null) { Destroy(boundaryWallObj); boundaryWallObj = null; }
    }

    public static Color GetLayerColor(int layerIndex, int maxLayers = 20)
    {
        float t = Mathf.Clamp01((float)layerIndex / Mathf.Max(1, maxLayers - 1));
        if (t > 0.75f)
            return Color.Lerp(new Color(0.15f, 0.95f, 0.4f), new Color(0.2f, 0.85f, 1f), (t - 0.75f) / 0.25f);
        else if (t > 0.5f)
            return Color.Lerp(new Color(1.0f, 0.9f, 0.15f), new Color(0.15f, 0.95f, 0.4f), (t - 0.5f) / 0.25f);
        else if (t > 0.25f)
            return Color.Lerp(new Color(1.0f, 0.45f, 0.05f), new Color(1.0f, 0.9f, 0.15f), (t - 0.25f) / 0.25f);
        else
            return Color.Lerp(new Color(1.0f, 0.08f, 0.15f), new Color(1.0f, 0.45f, 0.05f), t / 0.25f);
    }

    private static List<Vector2> GenerateHexRingPositions(float rHex, float rArena)
    {
        List<Vector2> list = new List<Vector2>();
        float w = rHex * Mathf.Sqrt(3f);
        float h = rHex * 1.5f;
        int limit = Mathf.CeilToInt(rArena / (rHex * 0.75f));

        for (int q = -limit; q <= limit; q++)
        {
            for (int r = -limit; r <= limit; r++)
            {
                float x = w * (q + r * 0.5f);
                float z = h * r;
                if (Mathf.Sqrt(x * x + z * z) <= rArena)
                {
                    list.Add(new Vector2(x, z));
                }
            }
        }
        return list;
    }

    private static Mesh CreateHexPrismMesh(float radius, float height) => CreateRoundedHexPrismMesh(radius, height, 0.22f);

    private static Mesh CreateRoundedHexPrismMesh(float radius, float height, float cornerRadius)
    {
        Mesh mesh = new Mesh { name = "RoundedHexPrismMesh" };
        List<Vector3> verts = new List<Vector3>();
        List<Vector3> normals = new List<Vector3>();
        List<Vector2> uvs = new List<Vector2>();
        List<int> tris = new List<int>();

        float halfH = height * 0.5f;
        cornerRadius = Mathf.Clamp(cornerRadius, 0.02f, radius * 0.35f);

        // 各コーナーの円弧中心までの距離（六角形の内角120度、外角60度）
        float dCenter = cornerRadius / Mathf.Sin(60f * Mathf.Deg2Rad);

        // 平面の角に加えて、上面・底面の外周にも面取りを入れる。
        List<Vector2> perimeter = new List<Vector2>();
        const int stepsPerCorner = 5;

        for (int i = 0; i < 6; i++)
        {
            float cornerAngle = (i * 60f + 30f) * Mathf.Deg2Rad;
            Vector2 tip = new Vector2(radius * Mathf.Cos(cornerAngle), radius * Mathf.Sin(cornerAngle));
            Vector2 toCenter = -new Vector2(Mathf.Cos(cornerAngle), Mathf.Sin(cornerAngle));
            Vector2 arcCenter = tip + toCenter * dCenter;

            float startAngle = cornerAngle - 30f * Mathf.Deg2Rad;
            float endAngle = cornerAngle + 30f * Mathf.Deg2Rad;

            for (int s = 0; s < stepsPerCorner; s++)
            {
                float t = (float)s / (stepsPerCorner - 1);
                float a = Mathf.Lerp(startAngle, endAngle, t);
                Vector2 p = arcCenter + new Vector2(cornerRadius * Mathf.Cos(a), cornerRadius * Mathf.Sin(a));
                perimeter.Add(p);
            }
        }

        int polyCount = perimeter.Count;
        float bevelHeight = Mathf.Min(height * 0.28f, 0.075f);
        float bevelInset = Mathf.Min(radius * 0.09f, 0.085f);
        float innerScale = Mathf.Clamp01(1f - bevelInset / Mathf.Max(radius, 0.001f));
        List<Vector2> innerPerimeter = new List<Vector2>(polyCount);
        for (int i = 0; i < polyCount; i++) innerPerimeter.Add(perimeter[i] * innerScale);
        float sideTopY = halfH - bevelHeight;
        float sideBottomY = -halfH + bevelHeight;

        // 上面（中心と、内側へ少し縮めた外周を扇状に結合）
        int topCenter = verts.Count;
        verts.Add(new Vector3(0, halfH, 0));
        normals.Add(Vector3.up);
        uvs.Add(new Vector2(0.5f, 0.5f));

        int topStart = verts.Count;
        for (int i = 0; i < polyCount; i++)
        {
            Vector2 p = innerPerimeter[i];
            verts.Add(new Vector3(p.x, halfH, p.y));
            normals.Add(Vector3.up);
            uvs.Add(new Vector2(p.x / (radius * 2f) + 0.5f, p.y / (radius * 2f) + 0.5f));
        }
        for (int i = 0; i < polyCount; i++)
        {
            tris.Add(topCenter);
            tris.Add(topStart + i);
            tris.Add(topStart + ((i + 1) % polyCount));
        }

        // 底面も面取りし、落下中に見えても鋭い縁にならないようにする。
        int botCenter = verts.Count;
        verts.Add(new Vector3(0, -halfH, 0));
        normals.Add(Vector3.down);
        uvs.Add(new Vector2(0.5f, 0.5f));

        int botStart = verts.Count;
        for (int i = 0; i < polyCount; i++)
        {
            Vector2 p = innerPerimeter[i];
            verts.Add(new Vector3(p.x, -halfH, p.y));
            normals.Add(Vector3.down);
            uvs.Add(new Vector2(p.x / (radius * 2f) + 0.5f, p.y / (radius * 2f) + 0.5f));
        }
        for (int i = 0; i < polyCount; i++)
        {
            tris.Add(botCenter);
            tris.Add(botStart + ((i + 1) % polyCount));
            tris.Add(botStart + i);
        }

        // 上下のベベルと側面（外周セグメントごとに生成）
        for (int i = 0; i < polyCount; i++)
        {
            int next = (i + 1) % polyCount;
            Vector2 outer1 = perimeter[i];
            Vector2 outer2 = perimeter[next];
            Vector2 inner1 = innerPerimeter[i];
            Vector2 inner2 = innerPerimeter[next];
            Vector3 radial = new Vector3((outer1.x + outer2.x) * 0.5f, 0f, (outer1.y + outer2.y) * 0.5f).normalized;

            AddQuadFace(verts, normals, uvs, tris,
                new Vector3(inner1.x, halfH, inner1.y), new Vector3(inner2.x, halfH, inner2.y),
                new Vector3(outer2.x, sideTopY, outer2.y), new Vector3(outer1.x, sideTopY, outer1.y),
                (radial + Vector3.up * 1.35f).normalized);
            AddQuadFace(verts, normals, uvs, tris,
                new Vector3(outer1.x, sideTopY, outer1.y), new Vector3(outer2.x, sideTopY, outer2.y),
                new Vector3(outer2.x, sideBottomY, outer2.y), new Vector3(outer1.x, sideBottomY, outer1.y), radial);
            AddQuadFace(verts, normals, uvs, tris,
                new Vector3(outer1.x, sideBottomY, outer1.y), new Vector3(outer2.x, sideBottomY, outer2.y),
                new Vector3(inner2.x, -halfH, inner2.y), new Vector3(inner1.x, -halfH, inner1.y),
                (radial - Vector3.up * 1.35f).normalized);
        }

        mesh.SetVertices(verts);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void AddQuadFace(List<Vector3> verts, List<Vector3> normals, List<Vector2> uvs, List<int> tris,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
    {
        int start = verts.Count;
        verts.Add(a); verts.Add(b); verts.Add(c); verts.Add(d);
        for (int i = 0; i < 4; i++) normals.Add(normal);
        uvs.Add(new Vector2(0f, 1f)); uvs.Add(new Vector2(1f, 1f));
        uvs.Add(new Vector2(1f, 0f)); uvs.Add(new Vector2(0f, 0f));
        tris.Add(start); tris.Add(start + 1); tris.Add(start + 2);
        tris.Add(start); tris.Add(start + 2); tris.Add(start + 3);
    }

    private static Material AssetMaterial(string name, string shaderName)
    {
#if UNITY_EDITOR
        Material mat = UnityEditor.AssetDatabase.LoadAssetAtPath<Material>($"Assets/IceSurvival/{name}.mat");
        if (mat != null) return mat;
#endif
        return new Material(Shader.Find(shaderName) ?? Shader.Find("Standard"));
    }

    public bool IsSupportedCollider(Collider col)
    {
        return col != null && colliderToTile.TryGetValue(col, out HexTile t) && !t.Falling;
    }

    public Vector3 GetNearestSafeTilePosition(Vector3 fromPos)
    {
        float minDist = float.MaxValue;
        Vector3 bestPos = fromPos;
        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile tile = allTiles[i];
            if (tile.Instance == null || tile.Falling || tile.Warning) continue;
            float d = Vector3.Distance(fromPos, tile.Instance.transform.position);
            // 同じ層付近（±1.4m）のタイルを優先
            if (Mathf.Abs(fromPos.y - tile.Instance.transform.position.y) < 1.4f && d < minDist)
            {
                minDist = d;
                bestPos = tile.Instance.transform.position + Vector3.up * 0.2f;
            }
        }

        // 現在の層に安全な足場が残っていない場合、直下の層で最も近い安全なタイルを探す
        if (minDist == float.MaxValue)
        {
            float bestBelowDist = float.MaxValue;
            for (int i = 0; i < allTiles.Count; i++)
            {
                HexTile tile = allTiles[i];
                if (tile.Instance == null || tile.Falling || tile.Warning) continue;
                float ty = tile.Instance.transform.position.y;
                if (ty < fromPos.y && ty >= fromPos.y - layerHeight * 1.5f)
                {
                    float d = Vector2.Distance(new Vector2(fromPos.x, fromPos.z), new Vector2(tile.Instance.transform.position.x, tile.Instance.transform.position.z));
                    if (d < bestBelowDist)
                    {
                        bestBelowDist = d;
                        bestPos = tile.Instance.transform.position + Vector3.up * 0.2f;
                    }
                }
            }
        }

        return bestPos;
    }

    /// <summary>
    /// 現在地と同じ層で、安全かつ少し離れた（0.6m〜4.8m）隣接タイルを選出する。
    /// 近場に候補がない場合は層全体から安全なタイルを広域探索し、AIが絶対に立ち止まらないようにする。
    /// </summary>
    public Vector3 GetNextMoveTarget(Vector3 currentPos)
    {
        return GetNextMoveTarget(currentPos, Vector3.zero);
    }

    /// <summary>
    /// 安全な次の足場を選ぶ。進行方向を尊重しつつ、外周・警告中の足場・急な折り返しを避ける。
    /// </summary>
    public Vector3 GetNextMoveTarget(Vector3 currentPos, Vector3 preferredDirection)
    {
        return GetNextMoveTarget(currentPos, preferredDirection, 0f);
    }

    /// <summary>
    /// 安全な次の足場を選ぶ。lateralPreference は安全性を保ったまま左右の選好を与え、
    /// 複数のAIが同じ経路へ収束しないようにする。
    /// </summary>
    public Vector3 GetNextMoveTarget(Vector3 currentPos, Vector3 preferredDirection, float lateralPreference)
    {
        return GetNextMoveTarget(currentPos, preferredDirection, lateralPreference, 4.8f);
    }

    /// <summary>
    /// maxTravelDistance より遠いタイルは候補にしない。AIの物理的なジャンプ可能距離を渡すことで、
    /// 到達不能な足場を目標にすることを防ぐ。
    /// </summary>
    public Vector3 GetNextMoveTarget(Vector3 currentPos, Vector3 preferredDirection, float lateralPreference, float maxTravelDistance)
    {
        return GetNextMoveTarget(currentPos, preferredDirection, lateralPreference, maxTravelDistance, -1);
    }

    /// <summary>
    /// AI用の足場選択。足場の逃げ道、崩壊中の近傍、外周、他プレイヤーとの重なりを評価して、
    /// 次の一歩で孤立しない安全な足場を選ぶ。
    /// </summary>
    public Vector3 GetNextMoveTarget(Vector3 currentPos, Vector3 preferredDirection, float lateralPreference,
        float maxTravelDistance, int playerIndex)
    {
        HexTile bestCandidate = null;
        float bestScore = float.NegativeInfinity;
        maxTravelDistance = Mathf.Max(0.6f, maxTravelDistance);
        Vector3 centerPos = transform.position;
        preferredDirection.y = 0f;
        bool hasHeading = preferredDirection.sqrMagnitude > 0.01f;
        if (hasHeading) preferredDirection.Normalize();

        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile t = allTiles[i];
            if (t.Instance == null || t.Falling || t.Warning) continue;

            // 同じ層（高低差1.4m以内）
            float yDiff = Mathf.Abs(currentPos.y - t.Instance.transform.position.y);
            if (yDiff > 1.4f) continue;

            // 水平距離
            float hDist = Vector2.Distance(new Vector2(currentPos.x, currentPos.z), new Vector2(t.Instance.transform.position.x, t.Instance.transform.position.z));
            if (hDist < 0.6f) continue;
            Vector3 direction = t.Instance.transform.position - currentPos;
            direction.y = 0f;
            direction.Normalize();
            float targetRadius = Vector2.Distance(new Vector2(t.Instance.transform.position.x, t.Instance.transform.position.z), new Vector2(centerPos.x, centerPos.z));
            // 次の足場から退避できる候補数。逃げ道のない行き止まりを先回りして避ける。
            int escapeRoutes = 0;
            float nearestDanger = float.MaxValue;
            for (int j = 0; j < allTiles.Count; j++)
            {
                HexTile other = allTiles[j];
                if (other == t || other.Instance == null) continue;
                if (Mathf.Abs(other.Instance.transform.position.y - t.Instance.transform.position.y) > 1.4f) continue;
                float neighbourDistance = Vector2.Distance(
                    new Vector2(t.Instance.transform.position.x, t.Instance.transform.position.z),
                    new Vector2(other.Instance.transform.position.x, other.Instance.transform.position.z));
                if (!other.Falling && !other.Warning && neighbourDistance >= 0.55f && neighbourDistance <= 2.25f)
                    escapeRoutes++;
                if ((other.Falling || other.Warning) && neighbourDistance < nearestDanger)
                    nearestDanger = neighbourDistance;
            }

            // 前進・中心側・無理のない距離に加え、逃げ道と危険との距離を評価する。
            float lateralScore = 0f;
            if (hasHeading && Mathf.Abs(lateralPreference) > 0.01f)
            {
                Vector3 sideDirection = Vector3.Cross(Vector3.up, preferredDirection);
                lateralScore = Vector3.Dot(sideDirection, direction) * lateralPreference * 1.25f;
            }
            float score = (hasHeading ? Vector3.Dot(preferredDirection, direction) * 2.8f : 0f)
                          + lateralScore
                          + Mathf.Clamp01((arenaRadius - targetRadius) / Mathf.Max(0.1f, arenaRadius)) * 1.8f
                          - Mathf.Abs(hDist - 2.2f) * 0.28f
                          + Mathf.Min(escapeRoutes, 6) * 0.48f
                          + (nearestDanger < float.MaxValue ? Mathf.Clamp01(nearestDanger / 2.25f) * 1.3f - 1.3f : 0.75f)
                          + UnityEngine.Random.Range(-0.06f, 0.06f);

            // 同じタイルや同じ出口へ二人が密集するのを避ける。
            if (playerIndex >= 0 && playerIndex <= 1)
            {
                Vector3 opponent = GetPlayerPosition(1 - playerIndex);
                if (opponent != Vector3.zero && Mathf.Abs(opponent.y - t.Instance.transform.position.y) <= 1.4f)
                {
                    float opponentDistance = Vector2.Distance(new Vector2(opponent.x, opponent.z),
                        new Vector2(t.Instance.transform.position.x, t.Instance.transform.position.z));
                    if (opponentDistance < 2.1f) score -= (2.1f - opponentDistance) * 1.45f;
                }
            }
            if (hDist <= maxTravelDistance && score > bestScore)
            {
                bestScore = score;
                bestCandidate = t;
            }
        }

        if (bestCandidate != null) return bestCandidate.Instance.transform.position + Vector3.up * 0.25f;

        Vector3 fallback = GetFallbackSafeTarget(currentPos);
        Vector3 fallbackOffset = fallback - currentPos;
        fallbackOffset.y = 0f;
        // 下層など、ジャンプの高さでは届かない退避先を返さない。
        if (fallbackOffset.magnitude <= maxTravelDistance && Mathf.Abs(fallback.y - currentPos.y) <= 1.4f)
            return fallback;
        return currentPos;
    }

    /// <summary>選択済みの移動目標が、警告・落下・消滅によって危険になっていないか確認する。</summary>
    public bool IsSafeMoveTarget(Vector3 targetPosition)
    {
        float closestDistance = float.MaxValue;
        HexTile closest = null;
        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile tile = allTiles[i];
            if (tile.Instance == null) continue;
            Vector3 offset = tile.Instance.transform.position - targetPosition;
            offset.y = 0f;
            float distance = offset.sqrMagnitude;
            if (distance < closestDistance)
            {
                closestDistance = distance;
                closest = tile;
            }
        }
        return closest != null && closestDistance <= 1.25f * 1.25f && !closest.Warning && !closest.Falling;
    }

    /// <summary>
    /// 現在の層が崩壊している際、直下の層の安全タイルまたはアリーナ中心方向へ退避する。
    /// 現在地と同一の座標を返さず、常に移動ベクトルを生み出す。
    /// </summary>
    public Vector3 GetFallbackSafeTarget(Vector3 currentPos)
    {
        // 直下の層（-layerHeight付近）の安全タイルを探す
        float bestBelowDist = float.MaxValue;
        Vector3 bestBelowPos = Vector3.zero;
        bool foundBelow = false;

        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile tile = allTiles[i];
            if (tile.Instance == null || tile.Falling || tile.Warning) continue;
            float ty = tile.Instance.transform.position.y;
            if (ty < currentPos.y && ty >= currentPos.y - layerHeight * 1.6f)
            {
                float d = Vector2.Distance(new Vector2(currentPos.x, currentPos.z), new Vector2(tile.Instance.transform.position.x, tile.Instance.transform.position.z));
                if (d < bestBelowDist)
                {
                    bestBelowDist = d;
                    bestBelowPos = tile.Instance.transform.position + Vector3.up * 0.25f;
                    foundBelow = true;
                }
            }
        }

        if (foundBelow) return bestBelowPos;

        // 全層で最も現在地に近い安全タイルを探す
        float minAnyDist = float.MaxValue;
        Vector3 anyBest = Vector3.zero;
        bool foundAny = false;
        for (int i = 0; i < allTiles.Count; i++)
        {
            HexTile tile = allTiles[i];
            if (tile.Instance == null || tile.Falling || tile.Warning) continue;
            float d = Vector3.Distance(currentPos, tile.Instance.transform.position);
            if (d < minAnyDist && d > 0.5f)
            {
                minAnyDist = d;
                anyBest = tile.Instance.transform.position + Vector3.up * 0.25f;
                foundAny = true;
            }
        }

        if (foundAny) return anyBest;

        // 万一すべて崩壊中なら、アリーナ中心方向へ向かって走り抜ける
        Vector3 center = transform.position;
        center.y = currentPos.y;
        Vector3 dir = (center - currentPos);
        if (dir.sqrMagnitude < 0.2f) dir = transform.forward;
        return currentPos + dir.normalized * 2.5f;
    }
}
