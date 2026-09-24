using System;
using System.Collections;
using System.Reflection;
using UnityEngine;

/// <summary>
/// PhaseManager のフェーズ進行（GamePhase / RestPhase）に完全連動する環境コントローラー。
/// 1. 空間（ChatEnvironment / GameEnvironment）のロードなし瞬時スワップ
/// 2. 雑談BGMとゲームBGMの滑らかなクロスフェード (0.5〜1秒)
/// 3. Directional Light の色調（暖色系 ⇄ 緊迫の寒色/赤系）の滑らかなLerp遷移
/// 4. Cinemachine Virtual Camera の Priority 制御によるスムーズなカメラスワップ
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(-100)]
public sealed class EnvironmentController : MonoBehaviour
{
    public static EnvironmentController Instance { get; private set; }

    [Header("フェーズ管理連携")]
    [Tooltip("未割り当ての場合は PhaseManager.Instance を自動参照します")]
    [SerializeField] private PhaseManager phaseManager;

    [Header("1. 空間（Environment）スワップ設定")]
    [Tooltip("雑談・休憩フェーズ用空間（部屋・家具・スタジオ等）の親GameObject")]
    [SerializeField] private GameObject chatEnvironment;

    [Tooltip("ゲームフェーズ用空間（氷板サバイバル盤面・背景・奈落等）の親GameObject")]
    [SerializeField] private GameObject gameEnvironment;

    [Header("2. BGM クロスフェード設定")]
    [Tooltip("雑談フェーズ用BGM AudioSource")]
    [SerializeField] private AudioSource chatBgmAudioSource;

    [Tooltip("ゲームフェーズ用BGM AudioSource")]
    [SerializeField] private AudioSource gameBgmAudioSource;

    [Tooltip("BGMクロスフェード時間（秒）")]
    [SerializeField, Range(0.2f, 3.0f)] private float bgmCrossfadeDuration = 0.8f;

    [Tooltip("雑談BGMの通常再生音量 (0.0〜1.0)")]
    [SerializeField, Range(0.0f, 1.0f)] private float chatBgmTargetVolume = 0.28f;

    [Tooltip("クロエまたはルルの発話中に雑談BGMを下げる音量です。")]
    [SerializeField, Range(0.0f, 1.0f)] private float chatBgmVoiceDuckVolume = 0.12f;

    [Tooltip("発話開始・終了時に雑談BGM音量を滑らかに切り替える速さです。")]
    [SerializeField, Min(0.1f)] private float chatBgmVoiceDuckSpeed = 4.5f;

    [Tooltip("ゲームBGMの通常再生音量 (0.0〜1.0)")]
    [SerializeField, Range(0.0f, 1.0f)] private float gameBgmTargetVolume = 0.55f;

    [Tooltip("キャラクター発話中のゲームBGM音量。声を聞き取りやすくするため一時的に下げます。")]
    [SerializeField, Range(0.0f, 1.0f)] private float gameBgmVoiceDuckVolume = 0.22f;

    [Tooltip("発話開始・終了時にゲームBGM音量を切り替える速さです。")]
    [SerializeField, Min(0.1f)] private float gameBgmVoiceDuckSpeed = 3.5f;

    [Header("3. ライティング設定")]
    [Tooltip("色調を制御するメインDirectional Light")]
    [SerializeField] private Light mainDirectionalLight;

    [Tooltip("雑談フェーズ時のライト色（温かみのあるスタジオ暖色系）")]
    [SerializeField] private Color chatLightColor = new Color(1.0f, 0.95f, 0.88f);

    [Tooltip("ゲームフェーズ時のライト色（明るい寒色/サバイバル用）")]
    [SerializeField] private Color gameLightColor = new Color(1.2f, 1.25f, 1.4f);

    [Tooltip("ライティングの色調変化時間（秒）")]
    [SerializeField, Range(0.2f, 3.0f)] private float lightTransitionDuration = 0.8f;

    [Header("4. Cinemachine / カメラトランジション設定")]
    [Tooltip("雑談用Virtual Camera（または通常カメラの参照Transform）")]
    [SerializeField] private GameObject chatVirtualCamera;

    [Tooltip("ゲーム全体俯瞰用Virtual Camera（または通常カメラの参照Transform）")]
    [SerializeField] private GameObject gameVirtualCamera;

    [Tooltip("アクティブ（表示中）カメラのPriority")]
    [SerializeField] private int activePriority = 20;

    [Tooltip("非アクティブカメラのPriority")]
    [SerializeField] private int inactivePriority = 10;

    [Tooltip("メインカメラ（Cinemachine未導入時のスムーズ補間対象）")]
    [SerializeField] private Camera mainCamera;

    [Tooltip("Cinemachine未導入時のカメラ移動補間時間（秒）")]
    [SerializeField, Range(0.2f, 3.0f)] private float cameraTransitionDuration = 1.0f;

    [Tooltip("通常のカメラアンカーを盤面サイズとGameビューの縦横比に合わせます。Cinemachine使用時は無効。")]
    [SerializeField] private bool autoFrameGameBoard = true;

    [Tooltip("雑談フェーズ専用の追加GameObject（スタジオ照明Rigなど）")]
    [SerializeField] private GameObject[] additionalChatObjects = Array.Empty<GameObject>();

    [Header("キャラクターアニメーション連携")]
    [Tooltip("クロエのAnimator")]
    [SerializeField] private Animator kuroeAnim;

    [Tooltip("ルルのAnimator")]
    [SerializeField] private Animator ruruAnim;

    public bool ControlsMainCamera => gameCameraActive || cameraMoveCoroutine != null;
    public bool OwnsPhaseMusic => chatBgmAudioSource != null || gameBgmAudioSource != null;
    private bool gameCameraActive;
    private float framedAspect;

    // --- コルーチン参照 ---
    private Coroutine bgmFadeCoroutine;
    private Coroutine lightFadeCoroutine;
    private Coroutine cameraMoveCoroutine;

    private void Update()
    {
        if (phaseManager != null && phaseManager.CurrentPhase == StreamPhase.GamePhase)
        {
            if (gameBgmAudioSource != null && bgmFadeCoroutine == null)
            {
                bool voicePlaying = AIManager.Instance != null && AIManager.Instance.IsCharacterVoicePlaying;
                float targetVolume = voicePlaying
                    ? Mathf.Min(gameBgmTargetVolume, gameBgmVoiceDuckVolume)
                    : gameBgmTargetVolume;
                gameBgmAudioSource.volume = Mathf.MoveTowards(
                    gameBgmAudioSource.volume,
                    targetVolume,
                    Mathf.Max(0.1f, gameBgmVoiceDuckSpeed) * Time.unscaledDeltaTime);
            }
            return;
        }

        // 雑談中は声がBGMに埋もれないよう、クロエかルルが話している間だけ
        // BGMを滑らかに下げる。発話終了後は通常音量へ自動で戻す。
        if (chatBgmAudioSource != null && chatBgmAudioSource.isPlaying && bgmFadeCoroutine == null)
        {
            bool voicePlaying = AIManager.Instance != null && AIManager.Instance.IsCharacterVoicePlaying;
            float targetVolume = voicePlaying
                ? Mathf.Min(chatBgmTargetVolume, chatBgmVoiceDuckVolume)
                : chatBgmTargetVolume;
            chatBgmAudioSource.volume = Mathf.MoveTowards(
                chatBgmAudioSource.volume,
                targetVolume,
                Mathf.Max(0.1f, chatBgmVoiceDuckSpeed) * Time.unscaledDeltaTime);
        }

        // Keep the lobby track through the walk to the dance position. Switch
        // only when AIManager actually starts its dedicated dance track.
        if (phaseManager == null || phaseManager.CurrentPhase != StreamPhase.RestPhase || bgmFadeCoroutine != null)
            return;

        bool danceTrackPlaying = AIManager.Instance != null &&
                                 AIManager.Instance.bgmAudioSource != null &&
                                 AIManager.Instance.bgmAudioSource.isPlaying;
        if (danceTrackPlaying)
        {
            if (chatBgmAudioSource != null && chatBgmAudioSource.isPlaying)
                chatBgmAudioSource.Pause();
            return;
        }

        if (chatBgmAudioSource != null && !chatBgmAudioSource.isPlaying)
        {
            chatBgmAudioSource.volume = chatBgmTargetVolume;
            chatBgmAudioSource.UnPause();
            if (!chatBgmAudioSource.isPlaying) chatBgmAudioSource.Play();
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
    }

    private void OnEnable()
    {
        if (phaseManager == null)
        {
            phaseManager = PhaseManager.Instance != null ? PhaseManager.Instance : FindFirstObjectByType<PhaseManager>();
        }

        if (mainDirectionalLight == null)
        {
            mainDirectionalLight = FindDirectionalLight();
        }

        if (mainCamera == null)
        {
            mainCamera = Camera.main;
        }

        // PhaseManager のイベント購読
        if (phaseManager != null)
        {
            phaseManager.OnPhasePreparing += HandlePhaseChanged;
        }
        else
        {
            Debug.LogWarning("[EnvironmentController] PhaseManager が見つかりません。インスペクターで割り当ててください。", this);
            ApplyEnvironmentInstant(StreamPhase.RestPhase);
        }
    }

    private void Start()
    {
        if (phaseManager == null || !phaseManager.IsRunning)
            ApplyEnvironmentInstant(phaseManager != null ? phaseManager.CurrentPhase : StreamPhase.RestPhase);
    }

    private void OnDisable()
    {
        if (phaseManager != null)
        {
            phaseManager.OnPhasePreparing -= HandlePhaseChanged;
        }
        if (subscribedBoard != null)
        {
            subscribedBoard.OnExplosionTriggered -= TriggerExplosionCameraShake;
            subscribedBoard = null;
        }
        StopAllCoroutines();
        bgmFadeCoroutine = lightFadeCoroutine = cameraMoveCoroutine = null;
        gameCameraActive = false;
        if (arenaView != null) arenaView.RestoreCamera();
        if (mainCamera != null && cameraSnapshot) { mainCamera.rect = restCameraRect; mainCamera.orthographicSize = restOrthoSize; }
        RestoreCameraDrivers();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    // =========================================================================
    // フェーズ切り替えイベントハンドラ
    // =========================================================================

    private void HandlePhaseChanged(StreamPhase prevPhase, StreamPhase newPhase)
    {
        Debug.Log($"<color=#FF8800>[EnvironmentController]</color> フェーズ連動環境移行開始: {prevPhase} ➔ {newPhase}");
        TransitionToEnvironment(newPhase);
    }

    /// <summary>
    /// 指定フェーズに応じた空間スワップ・BGMクロスフェード・ライト遷移・カメラ切り替えを実行
    /// </summary>
    public void TransitionToEnvironment(StreamPhase targetPhase)
    {
        bool isGame = (targetPhase == StreamPhase.GamePhase);

        // 1. 空間（Environment）の完全スワップ（同一シーン内瞬時切り替え、ロード画面なし）
        SwapEnvironmentGameObjects(isGame);

        // 2. キャラクターのアニメーション切り替え（立ち上がり ⇄ 座り）
        // IceSurvivalParticipant owns avatar animation for this phase.

        // 3. BGM のクロスフェード
        CrossfadeBgm(isGame);

        // 4. ライティングの滑らかなLerp遷移
        TransitionLighting(isGame);

        // 5. Cinemachine カメラのトランジション
        TransitionCamera(isGame);

        Debug.Log($"<color=#00FFAA>[EnvironmentController]</color> 空間・BGM・ライト・カメラ・モーションの切り替えを適用しました (GameMode: {isGame})");
    }

    // =========================================================================
    // 1. 空間（Environment）スワップ
    // =========================================================================

    private void SwapEnvironmentGameObjects(bool isGame)
    {
        if (chatEnvironment != null)
        {
            chatEnvironment.SetActive(!isGame);
        }

        if (additionalChatObjects != null)
        {
            foreach (GameObject obj in additionalChatObjects)
            {
                if (obj != null) obj.SetActive(!isGame);
            }
        }

        if (gameEnvironment != null)
        {
            gameEnvironment.SetActive(isGame);
        }
    }

    private void TransitionCharacterAnimations(bool isGame)
    {
        if (isGame)
        {
            PlayAnimationSafe(kuroeAnim, "Stand Up");
            PlayAnimationSafe(ruruAnim, "Stand Up");
        }
        else
        {
            PlayAnimationSafe(kuroeAnim, "Sitting Idle");
            PlayAnimationSafe(ruruAnim, "Sitting Idle");
        }
    }

    private static void PlayAnimationSafe(Animator anim, string stateName)
    {
        if (anim == null || !anim.gameObject.activeInHierarchy) return;
        int hash = Animator.StringToHash(stateName);
        if (anim.HasState(0, hash))
        {
            anim.CrossFadeInFixedTime(stateName, 0.25f, 0);
        }
    }

    // =========================================================================
    // 2. BGM クロスフェード
    // =========================================================================

    private void CrossfadeBgm(bool isGame)
    {
        if (bgmFadeCoroutine != null)
        {
            StopCoroutine(bgmFadeCoroutine);
        }

        bgmFadeCoroutine = StartCoroutine(BgmCrossfadeRoutine(isGame));
    }

    private IEnumerator BgmCrossfadeRoutine(bool isGame)
    {
        AudioSource fadeInSource = isGame ? gameBgmAudioSource : chatBgmAudioSource;
        AudioSource fadeOutSource = isGame ? chatBgmAudioSource : gameBgmAudioSource;
        float targetFadeInVol = isGame ? gameBgmTargetVolume : chatBgmTargetVolume;

        if (fadeInSource != null && !fadeInSource.isPlaying)
        {
            fadeInSource.volume = 0f;
            fadeInSource.Play();
        }

        float startFadeInVol = (fadeInSource != null) ? fadeInSource.volume : 0f;
        float startFadeOutVol = (fadeOutSource != null) ? fadeOutSource.volume : 0f;
        float duration = Mathf.Max(0.1f, bgmCrossfadeDuration);
        float elapsed = 0f;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            // 滑らかなS字イージング (SmoothStep)
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            if (fadeInSource != null)
            {
                fadeInSource.volume = Mathf.Lerp(startFadeInVol, targetFadeInVol, smoothT);
            }

            if (fadeOutSource != null)
            {
                fadeOutSource.volume = Mathf.Lerp(startFadeOutVol, 0f, smoothT);
            }

            yield return null;
        }

        if (fadeInSource != null) fadeInSource.volume = targetFadeInVol;
        if (fadeOutSource != null)
        {
            fadeOutSource.volume = 0f;
            fadeOutSource.Pause();
        }

        bgmFadeCoroutine = null;
    }

    // =========================================================================
    // 3. ライティング遷移
    // =========================================================================

    private void TransitionLighting(bool isGame)
    {
        if (mainDirectionalLight == null) return;

        if (lightFadeCoroutine != null)
        {
            StopCoroutine(lightFadeCoroutine);
        }

        Color targetColor = isGame ? gameLightColor : chatLightColor;
        lightFadeCoroutine = StartCoroutine(LightColorTransitionRoutine(targetColor, lightTransitionDuration));
    }

    private IEnumerator LightColorTransitionRoutine(Color targetColor, float duration)
    {
        if (mainDirectionalLight == null) yield break;

        Color startColor = mainDirectionalLight.color;
        float elapsed = 0f;
        duration = Mathf.Max(0.1f, duration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            mainDirectionalLight.color = Color.Lerp(startColor, targetColor, Mathf.SmoothStep(0f, 1f, t));
            yield return null;
        }

        mainDirectionalLight.color = targetColor;
        lightFadeCoroutine = null;
    }

    // =========================================================================
    // 4. Cinemachine / カメラトランジション
    // =========================================================================

    private Rect restCameraRect;
    private float restOrthoSize;
    private bool cameraSnapshot;
    private float restFov = 60f;
    private int restCullingMask;
    private float restFarClipPlane;
    private CameraClearFlags restClearFlags;
    private Color restBackgroundColor;
    private Animator cameraAnimator;
    private bool cameraAnimatorEnabled;
    private Behaviour cameraBrain;
    private bool cameraBrainEnabled;
    private IceSurvivalArenaView arenaView;
    private IceSurvivalManager subscribedBoard;
    private Camera splitSecondCamera;

    private void EnsureSplitSecondCamera()
    {
        if (splitSecondCamera != null) return;
        GameObject camGo = GameObject.Find("SplitSecondCamera");
        if (camGo == null)
        {
            camGo = new GameObject("SplitSecondCamera");
            splitSecondCamera = camGo.AddComponent<Camera>();
        }
        else
        {
            splitSecondCamera = camGo.GetComponent<Camera>();
        }
        splitSecondCamera.CopyFrom(mainCamera);
        AudioListener al = splitSecondCamera.GetComponent<AudioListener>();
        if (al != null) Destroy(al);
        var urpData = splitSecondCamera.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        if (urpData == null) urpData = splitSecondCamera.gameObject.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
        urpData.renderPostProcessing = true;
        splitSecondCamera.fieldOfView = 58f;
    }

    private void TransitionCamera(bool isGame)
    {
        if (mainCamera == null) return;
        if (cameraMoveCoroutine != null) StopCoroutine(cameraMoveCoroutine);
        cameraMoveCoroutine = null;
        gameCameraActive = isGame;
        
        // Hide standard phase timer UI during the game
        GameObject phaseCanvas = GameObject.Find("StreamPhaseCanvas");
        if (phaseCanvas != null)
        {
            Canvas canvas = phaseCanvas.GetComponent<Canvas>();
            if (canvas != null) canvas.enabled = !isGame;
        }

        if (isGame)
        {
            if (!cameraSnapshot)
            {
                restCameraRect = mainCamera.rect;
                restOrthoSize = mainCamera.orthographicSize;
                restFov = mainCamera.fieldOfView;
                restCullingMask = mainCamera.cullingMask;
                restFarClipPlane = mainCamera.farClipPlane;
                restClearFlags = mainCamera.clearFlags;
                restBackgroundColor = mainCamera.backgroundColor;
                cameraAnimator = mainCamera.GetComponent<Animator>();
                cameraAnimatorEnabled = cameraAnimator != null && cameraAnimator.enabled;
                foreach (Behaviour behaviour in mainCamera.GetComponents<Behaviour>())
                    if (behaviour.GetType().Name == "CinemachineBrain") cameraBrain = behaviour;
                cameraBrainEnabled = cameraBrain != null && cameraBrain.enabled;
                cameraSnapshot = true;
            }
            if (cameraAnimator != null) cameraAnimator.enabled = false;
            if (cameraBrain != null) cameraBrain.enabled = false;

            // 上下二分割（スプリットスクリーン）の設定
            // 上画面: クロエ視点 (Rect: 0, 0.5, 1, 0.5)
            mainCamera.rect = new Rect(0f, 0.5f, 1f, 0.5f);
            mainCamera.fieldOfView = 58f;

            // 下画面: ルル視点 (Rect: 0, 0, 1, 0.5)
            EnsureSplitSecondCamera();
            if (splitSecondCamera != null)
            {
                splitSecondCamera.rect = new Rect(0f, 0f, 1f, 0.5f);
                splitSecondCamera.fieldOfView = 58f;
                splitSecondCamera.gameObject.SetActive(true);
            }

            IceSurvivalManager board = gameEnvironment != null ? gameEnvironment.GetComponentInChildren<IceSurvivalManager>(true) : null;
            if (board != null)
            {
                if (subscribedBoard != board)
                {
                    if (subscribedBoard != null) subscribedBoard.OnExplosionTriggered -= TriggerExplosionCameraShake;
                    subscribedBoard = board;
                    subscribedBoard.OnExplosionTriggered += TriggerExplosionCameraShake;
                }
                arenaView = board.GetComponent<IceSurvivalArenaView>();
                if (arenaView != null)
                {
                    arenaView.Present(mainCamera);
                    arenaView.ConfigureGameCamera(splitSecondCamera);
                }
            }
        }
        else
        {
            if (splitSecondCamera != null) splitSecondCamera.gameObject.SetActive(false);
            if (arenaView != null) arenaView.RestoreCamera();
            if (cameraSnapshot)
            {
                mainCamera.rect = restCameraRect;
                mainCamera.orthographicSize = restOrthoSize;
                mainCamera.fieldOfView = restFov;
                mainCamera.cullingMask = restCullingMask;
                mainCamera.farClipPlane = restFarClipPlane;
                mainCamera.clearFlags = restClearFlags;
                mainCamera.backgroundColor = restBackgroundColor;
            }
            if (chatVirtualCamera != null)
                cameraMoveCoroutine = StartCoroutine(ReturnToChatCamera());
            else RestoreCameraDrivers();
        }
    }

    private IEnumerator ReturnToChatCamera()
    {
        yield return CameraSmoothMoveRoutine(chatVirtualCamera.transform, cameraTransitionDuration);
        RestoreCameraDrivers();
        cameraMoveCoroutine = null;
    }

    private void RestoreCameraDrivers()
    {
        if (cameraAnimator != null) cameraAnimator.enabled = cameraAnimatorEnabled;
        if (cameraBrain != null) cameraBrain.enabled = cameraBrainEnabled;
        cameraSnapshot = false;
    }

    private void LateUpdate()
    {
        if (!gameCameraActive || mainCamera == null) return;

        IceSurvivalManager board = gameEnvironment != null ? gameEnvironment.GetComponentInChildren<IceSurvivalManager>() : null;
        if (board == null) return;

        // 上画面: クロエを後方からスムーズ追従 + カメラシェイク＆FOVパンチ
        UpdateFollowCamera(mainCamera, GetCameraFollowPosition(board, 0), ref kuroeShakeTrauma, 58f);

        // 下画面: ルルを後方からスムーズ追従 + カメラシェイク＆FOVパンチ
        if (splitSecondCamera != null && splitSecondCamera.gameObject.activeSelf)
        {
            UpdateFollowCamera(splitSecondCamera, GetCameraFollowPosition(board, 1), ref ruruShakeTrauma, 58f);
        }
    }

    private float kuroeShakeTrauma = 0f;
    private float ruruShakeTrauma = 0f;
    private Vector3 kuroeExplosionCameraAnchor;
    private Vector3 ruruExplosionCameraAnchor;
    private float kuroeExplosionCameraHoldUntil;
    private float ruruExplosionCameraHoldUntil;
    private const float ExplosionCameraHoldSeconds = 3.25f;

    private Vector3 GetCameraFollowPosition(IceSurvivalManager board, int playerIndex)
    {
        if (board == null) return Vector3.zero;
        if (playerIndex == 0 && Time.unscaledTime < kuroeExplosionCameraHoldUntil)
            return kuroeExplosionCameraAnchor;
        if (playerIndex == 1 && Time.unscaledTime < ruruExplosionCameraHoldUntil)
            return ruruExplosionCameraAnchor;
        return board.GetPlayerPosition(playerIndex);
    }

    /// <summary>
    /// 爆発時のカメラ演出（画面シェイク ＋ FOVパンチ）。
    /// ターゲット側のカメラに強烈な揺れ、もう一方のカメラにも衝撃波の減衰揺れを発生させる。
    /// </summary>
    public void TriggerExplosionCameraShake(int targetPlayerIndex, float trauma = 0.95f)
    {
        // The target becomes a ragdoll immediately after this event and may
        // fall through the arena. Keep the gameplay camera at the impact point
        // until the ragdoll recovery has returned the character to the board.
        if (subscribedBoard != null && targetPlayerIndex >= 0 && targetPlayerIndex <= 1)
        {
            Vector3 impactPosition = subscribedBoard.GetPlayerPosition(targetPlayerIndex);
            if (targetPlayerIndex == 0)
            {
                kuroeExplosionCameraAnchor = impactPosition;
                kuroeExplosionCameraHoldUntil = Time.unscaledTime + ExplosionCameraHoldSeconds;
            }
            else
            {
                ruruExplosionCameraAnchor = impactPosition;
                ruruExplosionCameraHoldUntil = Time.unscaledTime + ExplosionCameraHoldSeconds;
            }
        }

        if (targetPlayerIndex == 0)
        {
            kuroeShakeTrauma = Mathf.Clamp01(kuroeShakeTrauma + trauma);
            ruruShakeTrauma = Mathf.Clamp01(ruruShakeTrauma + trauma * 0.45f);
        }
        else if (targetPlayerIndex == 1)
        {
            ruruShakeTrauma = Mathf.Clamp01(ruruShakeTrauma + trauma);
            kuroeShakeTrauma = Mathf.Clamp01(kuroeShakeTrauma + trauma * 0.45f);
        }
        else
        {
            kuroeShakeTrauma = Mathf.Clamp01(kuroeShakeTrauma + trauma);
            ruruShakeTrauma = Mathf.Clamp01(ruruShakeTrauma + trauma);
        }
    }

    private void UpdateFollowCamera(Camera cam, Vector3 targetPosition, ref float trauma, float baseFov)
    {
        if (cam == null) return;
        
        // ターゲットの中心（胸〜頭の高さ）
        Vector3 targetCenter = targetPosition + Vector3.up * 0.75f;
        
        // 安定した見下ろしアングル（キャラ後方・上方からのスタジアム追従）
        // レイヤー間隔（3.2m）に対し高さ2.2mで追従するため、上層の天井（+3.2m）に遮られず視界を広く確保
        Vector3 desiredPos = targetPosition + new Vector3(0f, 2.2f, -3.4f);
        Quaternion desiredRot = Quaternion.LookRotation(targetCenter - desiredPos);

        cam.transform.position = Vector3.Lerp(cam.transform.position, desiredPos, Time.deltaTime * 7.5f);
        cam.transform.rotation = Quaternion.Slerp(cam.transform.rotation, desiredRot, Time.deltaTime * 7.5f);

        // 爆発カメラ演出（シェイク ＋ FOV衝撃パンチ）
        if (trauma > 0.001f)
        {
            float shakePower = trauma * trauma; // 二乗カーブでメリハリのある衝撃
            float timeFactor = Time.time * 42f;
            Vector3 shakeOffset = new Vector3(
                (Mathf.PerlinNoise(timeFactor, 0f) - 0.5f) * 0.55f * shakePower,
                (Mathf.PerlinNoise(0f, timeFactor) - 0.5f) * 0.45f * shakePower,
                (Mathf.PerlinNoise(timeFactor * 0.7f, timeFactor * 0.7f) - 0.5f) * 0.25f * shakePower
            );
            cam.transform.position += shakeOffset;

            // FOVパンチ（爆発瞬間に一瞬ズームインし、衝撃とともに元に戻る）
            cam.fieldOfView = baseFov - 6.5f * shakePower;

            // 時間経過で滑らかに減衰
            trauma = Mathf.MoveTowards(trauma, 0f, Time.deltaTime * 2.2f);
        }
        else
        {
            cam.fieldOfView = baseFov;
            trauma = 0f;
        }
    }

    /// <summary>
    /// Cinemachine v2 / v3 の両対応でリフレクションを用いて Priority プロパティを安全に設定
    /// </summary>
    private bool TrySetVirtualCameraPriority(GameObject camObject, int priority)
    {
        if (camObject == null) return false;

        // 対象GameObjectの全コンポーネントを走査
        Component[] components = camObject.GetComponents<Component>();
        foreach (Component comp in components)
        {
            if (comp == null) continue;
            Type type = comp.GetType();
            string typeName = type.Name;

            // CinemachineVirtualCamera (v2) または CinemachineCamera (v3)
            if (typeName.Contains("CinemachineVirtualCamera") || typeName.Contains("CinemachineCamera"))
            {
                // v2: Priority プロパティ (int)
                PropertyInfo prop = type.GetProperty("Priority", BindingFlags.Public | BindingFlags.Instance);
                if (prop != null && prop.CanWrite)
                {
                    if (prop.PropertyType == typeof(int))
                    {
                        prop.SetValue(comp, priority, null);
                        return true;
                    }
                    // v3: Priority は構造体またはオブジェクトの場合がある
                    else
                    {
                        try
                        {
                            object val = Convert.ChangeType(priority, prop.PropertyType);
                            prop.SetValue(comp, val, null);
                            return true;
                        }
                        catch { }
                    }
                }

                // v3 の Priority.Value フィールド/プロパティ対応
                FieldInfo field = type.GetField("Priority", BindingFlags.Public | BindingFlags.Instance);
                if (field != null)
                {
                    field.SetValue(comp, priority);
                    return true;
                }
            }
        }

        return false;
    }

    private IEnumerator CameraSmoothMoveRoutine(Transform targetTransform, float duration)
    {
        if (mainCamera == null || targetTransform == null) yield break;

        Vector3 startPos = mainCamera.transform.position;
        Quaternion startRot = mainCamera.transform.rotation;
        Vector3 targetPos = targetTransform.position;
        Quaternion targetRot = targetTransform.rotation;

        float elapsed = 0f;
        duration = Mathf.Max(0.1f, duration);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float smoothT = Mathf.SmoothStep(0f, 1f, t);

            mainCamera.transform.position = Vector3.Lerp(startPos, targetPos, smoothT);
            mainCamera.transform.rotation = Quaternion.Slerp(startRot, targetRot, smoothT);
            yield return null;
        }

        mainCamera.transform.position = targetPos;
        mainCamera.transform.rotation = targetRot;
        cameraMoveCoroutine = null;
    }

    // =========================================================================
    // 即時適用ヘルパー（初期化用）
    // =========================================================================

    private void ApplyEnvironmentInstant(StreamPhase phase)
    {
        bool isGame = (phase == StreamPhase.GamePhase);
        gameCameraActive = isGame;

        // 空間
        SwapEnvironmentGameObjects(isGame);

        // キャラクターモーション


        // カメラ ClearFlags 保証
        if (mainCamera != null)
        {
            mainCamera.clearFlags = CameraClearFlags.Skybox;
        }

        // BGM
        if (chatBgmAudioSource != null)
        {
            chatBgmAudioSource.volume = isGame ? 0f : chatBgmTargetVolume;
            if (!isGame && !chatBgmAudioSource.isPlaying) chatBgmAudioSource.Play();
            else if (isGame) chatBgmAudioSource.Pause();
        }
        if (gameBgmAudioSource != null)
        {
            gameBgmAudioSource.volume = isGame ? gameBgmTargetVolume : 0f;
            if (isGame && !gameBgmAudioSource.isPlaying) gameBgmAudioSource.Play();
            else if (!isGame) gameBgmAudioSource.Pause();
        }

        // ライティング
        if (mainDirectionalLight != null)
        {
            mainDirectionalLight.color = isGame ? gameLightColor : chatLightColor;
        }

        if (isGame) { TransitionCamera(true); return; }
        // カメラ
        GameObject activeCam = isGame ? gameVirtualCamera : chatVirtualCamera;
        GameObject inactiveCam = isGame ? chatVirtualCamera : gameVirtualCamera;
        bool hasCinemachine = activeCam != null && TrySetVirtualCameraPriority(activeCam, activePriority);
        if (inactiveCam != null) hasCinemachine |= TrySetVirtualCameraPriority(inactiveCam, inactivePriority);
        if (!hasCinemachine && mainCamera != null && activeCam != null)
        {

            mainCamera.transform.position = activeCam.transform.position;
            mainCamera.transform.rotation = activeCam.transform.rotation;
        }
    }

    private Light FindDirectionalLight()
    {
        Light[] lights = FindObjectsByType<Light>(FindObjectsSortMode.None);
        foreach (Light l in lights)
        {
            if (l.type == LightType.Directional)
            {
                return l;
            }
        }
        return null;
    }
}
