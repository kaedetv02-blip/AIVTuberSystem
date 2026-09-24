using System;
using UnityEngine;

/// <summary>
/// TikTok Live配信におけるフェーズ定義
/// </summary>
public enum StreamPhase
{
    /// <summary>ゲームプレイ中フェーズ（例: 氷上サバイバル対決）</summary>
    GamePhase,
    /// <summary>休憩・雑談・ダンスフェーズ</summary>
    RestPhase
}

/// <summary>
/// 配信のフェーズ進行（GamePhase / RestPhase）を時間ベースで自動ループ管理するコアマネージャー。
/// 外部システム（IceSurvivalManagerなど）へActionイベントを通知します。
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(100)]
public sealed class PhaseManager : MonoBehaviour
{
    public static PhaseManager Instance { get; private set; }

    [Header("フェーズ時間設定 (秒)")]
    [Tooltip("GamePhaseの継続時間（秒）。1試合は最大3分。")]
    [SerializeField, Min(1f)] private float gamePhaseDuration = 180f;

    [Tooltip("RestPhaseの継続時間（秒）。デフォルト: 180秒 (3分)")]
    [SerializeField, Min(1f)] private float restPhaseDuration = 180f;

    [Header("外部システム連携")]
    [Tooltip("制御対象のIceSurvivalManager。設定されている場合、フェーズに合わせてStart/Stopを自動制御できます。")]
    [SerializeField] private IceSurvivalManager iceSurvivalManager;
    [Tooltip("GamePhase開始時にIceSurvivalManager.StartGame()、終了時にStopAndResetGame()を呼ぶか")]
    [SerializeField] private bool autoControlIceSurvival = true;

    [SerializeField] private IceSurvivalParticipant[] gameParticipants = Array.Empty<IceSurvivalParticipant>();

    [Header("開始・デバッグ設定")]
    [SerializeField] private bool autoStartOnPlay = true;
    [Tooltip("配信開始時の初期フェーズ。デフォルト: RestPhase (1.5分の休憩・雑談から開始)")]
    [SerializeField] private StreamPhase initialPhase = StreamPhase.RestPhase;

    // --- 公開プロパティ ---
    /// <summary>現在のフェーズ</summary>
    public StreamPhase CurrentPhase { get; private set; } = StreamPhase.RestPhase;

    /// <summary>現在のフェーズの残り時間（秒）</summary>
    public float RemainingSeconds { get; private set; }

    /// <summary>現在のフェーズの経過時間（秒）</summary>
    public float ElapsedSeconds { get; private set; }

    /// <summary>現在のフェーズの総時間（秒）</summary>
    public float CurrentPhaseDuration => CurrentPhase == StreamPhase.GamePhase ? gamePhaseDuration : restPhaseDuration;

    /// <summary>現在のフェーズの進行度 (0.0f ～ 1.0f)</summary>
    public float PhaseProgress => Mathf.Clamp01(ElapsedSeconds / Mathf.Max(0.001f, CurrentPhaseDuration));

    /// <summary>タイマーの一時停止中フラグ</summary>
    public bool IsPaused { get; private set; }

    /// <summary>タイマー稼働中フラグ</summary>
    public bool IsRunning { get; private set; }

    // --- イベント ---
    /// <summary>フェーズ切り替え時に発行されるイベント (変更前, 変更後)</summary>
    public event Action<StreamPhase, StreamPhase> OnPhaseChanged;

    /// <summary>Prepare environments before starting the game; on exit the game is already stopped.</summary>
    public event Action<StreamPhase, StreamPhase> OnPhasePreparing;

    /// <summary>GamePhaseが開始された時に発行</summary>
    public event Action OnGamePhaseStarted;

    /// <summary>RestPhaseが開始された時に発行</summary>
    public event Action OnRestPhaseStarted;

    /// <summary>タイマー更新通知 (残り秒数, フェーズ総秒数)</summary>
    public event Action<float, float> OnTimerTick;

    private int lastReportedSecond = -1;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        if (iceSurvivalManager == null)
        {
            iceSurvivalManager = FindFirstObjectByType<IceSurvivalManager>(FindObjectsInactive.Include);
        }

        if (gameParticipants == null || gameParticipants.Length == 0)
        {
            gameParticipants = UnityEngine.Object.FindObjectsByType<IceSurvivalParticipant>(UnityEngine.FindObjectsSortMode.None);
        }

        gamePhaseDuration = Mathf.Clamp(gamePhaseDuration, 30f, 180f);
        if (restPhaseDuration < 120f) restPhaseDuration = 180f;
    }

    private void Start()
    {
        if (iceSurvivalManager != null)
        {
            iceSurvivalManager.RoundFinished += OnRoundFinished;
            iceSurvivalManager.MatchEnded += OnMatchEnded;
        }

        if (autoStartOnPlay)
        {
            StartPhaseLoop(initialPhase);
        }
    }

    private void OnRoundFinished(int winner)
    {
        if (CurrentPhase != StreamPhase.GamePhase || isTransitioning) return;

        string result = winner < 0 ? "引き分け" : winner == 0 ? "クロエの勝利" : "ルルの勝利";
        Debug.Log($"<color=yellow>[PhaseManager]</color> ラウンド決着：{result}");
        StartCoroutine(TransitionAfterMatchRoutine());
    }

    private void OnMatchEnded()
    {
        if (CurrentPhase == StreamPhase.GamePhase && !isTransitioning)
        {
            TransitionToNextPhase();
        }
    }

    private System.Collections.IEnumerator TransitionAfterMatchRoutine()
    {
        // 勝者発表演出（約4.5秒）をしっかり見せて余韻を残してからフェーズ遷移
        yield return new WaitForSeconds(4.5f);
        if (CurrentPhase == StreamPhase.GamePhase && !isTransitioning)
        {
            // 結果セリフの再生完了待ちを含む通常の遷移経路を使う。
            yield return StartCoroutine(AttemptTransitionRoutine());
        }
    }

    private bool isTransitioning = false;
    private int transitionVersion;

    private void CancelPendingTransition()
    {
        transitionVersion++;
        StopAllCoroutines();
        isTransitioning = false;
    }

    private void Update()
    {
        if (!IsRunning || IsPaused || isTransitioning)
            return;

        // 規定本数の雑談が終わったら、休憩タイマーの余りを無音で消化しない。
        // AIManager 側で最後の音声後の短い余韻まで確認してから遷移する。
        if (CurrentPhase == StreamPhase.RestPhase)
        {
            AIManager ai = UnityEngine.Object.FindFirstObjectByType<AIManager>();
            if (ai != null && ai.IsRestConversationProgramComplete)
            {
                StartCoroutine(AttemptTransitionRoutine());
                return;
            }
        }

        ElapsedSeconds += Time.deltaTime;
        RemainingSeconds = Mathf.Max(0f, CurrentPhaseDuration - ElapsedSeconds);

        // 毎秒単位のイベント通知
        int currentSec = Mathf.CeilToInt(RemainingSeconds);
        if (currentSec != lastReportedSecond)
        {
            lastReportedSecond = currentSec;
            OnTimerTick?.Invoke(RemainingSeconds, CurrentPhaseDuration);
        }

        // 時間切れによる次フェーズへの自動切り替え
        if (RemainingSeconds <= 0f)
        {
            // 休憩フェーズ中：一つ目の台本と二つ目の台本の間には、AIManagerが
            // 完了処理を終えて次を開始するまで一時的にIsBusy=falseになるフレームがある。
            // 単なるBusy状態ではなく、予定した雑談プログラム全体の完了を待つ。
            if (CurrentPhase == StreamPhase.RestPhase)
            {
                AIManager ai = UnityEngine.Object.FindFirstObjectByType<AIManager>();
                if (ai != null && !ai.IsRestConversationProgramComplete)
                {
                    RemainingSeconds = 5.0f;
                    return;
                }
            }

            StartCoroutine(AttemptTransitionRoutine());
        }
    }

    private System.Collections.IEnumerator AttemptTransitionRoutine()
    {
        isTransitioning = true;
        int version = ++transitionVersion;
        
        // 休憩フェーズからミニゲームへの移行時：
        // 視聴者ギフト・チャット返信・2人の雑談が完全に終了するまで待機。
        // 長い固定無音は作らず、音声状態の切り替わりを確認できる短い猶予だけ取る。
        if (CurrentPhase == StreamPhase.RestPhase)
        {
            AIManager ai = UnityEngine.Object.FindFirstObjectByType<AIManager>();
            if (ai != null)
            {
                float quietDuration = 0f;
                while (quietDuration < 0.35f)
                {
                    if (ai.IsBusy)
                    {
                        quietDuration = 0f;
                    }
                    else
                    {
                        quietDuration += Time.unscaledDeltaTime;
                    }
                    yield return null;
                }
            }
        }
        else
        {
            // ゲームフェーズから休憩への移行時：
            // 結果発表の定型セリフは、フェーズを閉じる前に最後まで再生する。
            // 停止・破棄は待機後に行い、休憩へは持ち越さない。
        }

        StreamPhase nextPhase = (CurrentPhase == StreamPhase.GamePhase)
            ? StreamPhase.RestPhase
            : StreamPhase.GamePhase;

        // ミニゲーム終了時：試合結果・余韻を味わうためのインターバル（3.5秒）を設ける
        if (CurrentPhase == StreamPhase.GamePhase)
        {
            yield return new WaitForSeconds(3.5f);

            AIManager ai = UnityEngine.Object.FindFirstObjectByType<AIManager>();
            float speechDeadline = Time.unscaledTime + 20f;
            while (ai != null && ai.IsMinigameSpeechBusy && Time.unscaledTime < speechDeadline)
                yield return null;

            ai?.StopMinigameSpeechAndClearQueues();
        }

        // ロード画面アニメーションを挟んで遷移
        bool darkScreenReached = false;
        LoadingScreenController.Instance.TransitionToPhase(nextPhase.ToString(), () => {
            if (version != transitionVersion) return;
            SetPhaseInternal(nextPhase, isForced: false);
            darkScreenReached = true;
        });

        while (!darkScreenReached)
        {
            yield return null;
        }

        isTransitioning = false;
    }

    /// <summary>
    /// 指定したフェーズから自動ループタイマーを開始します。
    /// </summary>
    public void StartPhaseLoop(StreamPhase startPhase = StreamPhase.GamePhase)
    {
        CancelPendingTransition();
        IsRunning = true;
        IsPaused = false;
        SetPhaseInternal(startPhase, isForced: true);
    }

    /// <summary>
    /// タイマーを一時停止します。
    /// </summary>
    public void Pause()
    {
        IsPaused = true;
    }

    /// <summary>
    /// 一時停止を解除して再開します。
    /// </summary>
    public void Resume()
    {
        IsPaused = false;
    }

    /// <summary>
    /// 現在のフェーズを終了し、強制的に次のフェーズへスキップします。
    /// </summary>
    public void SkipCurrentPhase()
    {
        TransitionToNextPhase();
    }

    /// <summary>
    /// 任意のフェーズへ強制移行します。
    /// </summary>
    public void SwitchPhase(StreamPhase targetPhase)
    {
        CancelPendingTransition();
        if (CurrentPhase == targetPhase)
        {
            // 同じフェーズの場合はタイマーのみリセット
            ResetPhaseTimer();
            return;
        }

        SetPhaseInternal(targetPhase, isForced: false);
    }

    /// <summary>
    /// 各フェーズの長さを動的に再設定します。
    /// </summary>
    public void SetDurations(float gameDuration, float restDuration)
    {
        gamePhaseDuration = Mathf.Clamp(gameDuration, 30f, 180f);
        restPhaseDuration = Mathf.Max(1f, restDuration);
    }

    private void TransitionToNextPhase()
    {
        if (isTransitioning) return;
        isTransitioning = true;
        int version = ++transitionVersion;
        StreamPhase nextPhase = (CurrentPhase == StreamPhase.GamePhase)
            ? StreamPhase.RestPhase
            : StreamPhase.GamePhase;

        if (Application.isPlaying && LoadingScreenController.Instance != null)
        {
            LoadingScreenController.Instance.TransitionToPhase(nextPhase.ToString(), () => {
                if (version != transitionVersion) return;
                SetPhaseInternal(nextPhase, isForced: false);
                isTransitioning = false;
            });
        }
        else
        {
            SetPhaseInternal(nextPhase, isForced: false);
            isTransitioning = false;
        }
    }

    private void SetPhaseInternal(StreamPhase nextPhase, bool isForced)
    {
        StreamPhase prevPhase = CurrentPhase;
        CurrentPhase = nextPhase;
        ResetPhaseTimer();

        Debug.Log($"<color=#00FFAA>[PhaseManager]</color> フェーズ移行: {prevPhase} ➔ {nextPhase} (制限時間: {CurrentPhaseDuration}秒)");

        // Stop physics before hiding the board, then let the environment activate
        // the next space before StartGame checks isActiveAndEnabled.
        if (nextPhase == StreamPhase.RestPhase)
        {
            HandleIceSurvivalIntegration(prevPhase, nextPhase);
            AIManager.Instance?.StopMinigameSpeechAndClearQueues();
        }

        OnPhasePreparing?.Invoke(prevPhase, nextPhase);
        foreach (IceSurvivalParticipant participant in gameParticipants)
        {
            if (participant == null) continue;
            if (nextPhase == StreamPhase.GamePhase) participant.EnterGame();
            else participant.ExitGame();
        }

        if (nextPhase == StreamPhase.GamePhase)
            HandleIceSurvivalIntegration(prevPhase, nextPhase);

        // イベント発行
        OnPhaseChanged?.Invoke(prevPhase, nextPhase);
        if (nextPhase == StreamPhase.GamePhase)
        {
            OnGamePhaseStarted?.Invoke();
        }
        else
        {
            OnRestPhaseStarted?.Invoke();
        }
    }

    private void ResetPhaseTimer()
    {
        ElapsedSeconds = 0f;
        RemainingSeconds = CurrentPhaseDuration;
        lastReportedSecond = Mathf.CeilToInt(RemainingSeconds);
        OnTimerTick?.Invoke(RemainingSeconds, CurrentPhaseDuration);
    }

    private void HandleIceSurvivalIntegration(StreamPhase prevPhase, StreamPhase nextPhase)
    {
        if (!autoControlIceSurvival || iceSurvivalManager == null)
            return;

        if (nextPhase == StreamPhase.GamePhase)
        {
            // ゲームフェーズ開始: アイスサバイバルの盤面初期化＆落下開始
            iceSurvivalManager.gameObject.SetActive(true);
            iceSurvivalManager.StartGame();
            if (!iceSurvivalManager.IsRunning)
                Debug.LogError("[PhaseManager] IceSurvival did not start. Check the board's parent, component and player/prefab references.", iceSurvivalManager);
        }
        else if (nextPhase == StreamPhase.RestPhase)
        {
            // 休憩フェーズ開始: 盤面リセット＆プレイヤー位置復帰
            iceSurvivalManager.StopAndResetGame();
        }
    }

    private void OnDestroy()
    {
        if (iceSurvivalManager != null)
        {
            iceSurvivalManager.RoundFinished -= OnRoundFinished;
            iceSurvivalManager.MatchEnded -= OnMatchEnded;
        }

        if (Instance == this)
        {
            Instance = null;
        }
    }
}
