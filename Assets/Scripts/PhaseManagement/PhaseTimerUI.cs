using System;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// 16:9横画面（1920x1080）の上部中央タイマーUIコントローラー。
/// PhaseManagerの状態（残り時間・フェーズ進行度）を購読し、
/// 円形ゲージのFill Amountおよびテキストを毎秒（またはフレーム単位で滑らかに）更新します。
/// </summary>
[DisallowMultipleComponent]
public sealed class PhaseTimerUI : MonoBehaviour
{
    [Header("PhaseManager参照")]
    [Tooltip("未割り当ての場合はPhaseManager.Instanceを自動検索します")]
    [SerializeField] private PhaseManager phaseManager;

    [Header("UIコンポーネント参照")]
    [Tooltip("Image Type: Filled, Fill Method: Radial 360 の円形ゲージImage")]
    [SerializeField] private Image fillGaugeImage;

    [Tooltip("残り時間を '03:00' 形式で表示するTextMeshPro")]
    [SerializeField] private TextMeshProUGUI timerText;

    [Tooltip("現在のフェーズ名 ('GAME PHASE', 'REST TIME') を表示するTextMeshPro")]
    [SerializeField] private TextMeshProUGUI phaseLabelText;

    [Header("ゲージ更新挙動")]
    [Tooltip("trueの場合、Fill AmountをUpdateで滑らかに補間。falseの場合は毎秒単位でステップ更新")]
    [SerializeField] private bool smoothFill = true;

    [Tooltip("ゲージの進捗方向。true: 時間経過とともに減少(1 -> 0), false: 増加(0 -> 1)")]
    [SerializeField] private bool depleteClockwise = true;

    [Header("ビジュアルカラーテーマ")]
    [SerializeField] private Color gamePhaseColor = new Color(0.15f, 0.75f, 1f, 1f);   // 爽快なシアンブルー
    [SerializeField] private Color restPhaseColor = new Color(1f, 0.45f, 0.75f, 1f);   // 華やかなピンク
    [SerializeField] private Color warningColor = new Color(1f, 0.25f, 0.25f, 1f);     // 緊迫のレッド
    [SerializeField] private float warningThresholdSeconds = 15f;                     // 警告色に切り替える秒数

    [Header("テキスト表記設定")]
    [SerializeField] private string gamePhaseTitle = "SURVIVAL GAME";
    [SerializeField] private string restPhaseTitle = "REST & DANCE";
    private CanvasGroup visibility;
    private static Sprite browserBadgeSprite;

    private void Awake()
    {
        visibility = GetComponent<CanvasGroup>();
        if (visibility == null)
        {
            visibility = gameObject.AddComponent<CanvasGroup>();
        }
        visibility.blocksRaycasts = false;
        ConfigureBrowserStatusCard();
    }

    // The phase status uses the same compact glass-card language as the
    // browser overlay. It is deliberately narrow for a 9:16 live frame.
    private void ConfigureBrowserStatusCard()
    {
        RectTransform root = transform as RectTransform;
        if (root != null)
        {
            root.anchorMin = root.anchorMax = new Vector2(0.5f, 1f);
            root.pivot = new Vector2(0.5f, 1f);
            root.anchoredPosition = new Vector2(0f, -78f);
            root.sizeDelta = new Vector2(330f, 86f);
        }

        Image background = GetComponent<Image>();
        if (background != null)
        {
            background.sprite = GetBrowserBadgeSprite();
            background.type = Image.Type.Sliced;
            background.color = new Color(0.035f, 0.055f, 0.09f, 0.94f);
            background.raycastTarget = false;
        }

        Outline outline = GetComponent<Outline>();
        if (outline == null) outline = gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(1f, 1f, 1f, 0.16f);
        outline.effectDistance = new Vector2(1f, -1f);

        if (fillGaugeImage != null) fillGaugeImage.gameObject.SetActive(false);
        ConfigureLabel(phaseLabelText, new Vector2(0f, -12f), new Vector2(290f, 24f), 16f);
        ConfigureLabel(timerText, new Vector2(0f, -51f), new Vector2(290f, 38f), 27f);
    }

    private static void ConfigureLabel(TextMeshProUGUI label, Vector2 position, Vector2 size, float fontSize)
    {
        if (label == null) return;
        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = fontSize;
        label.raycastTarget = false;
    }

    private static Sprite GetBrowserBadgeSprite()
    {
        if (browserBadgeSprite != null) return browserBadgeSprite;

        const int size = 64;
        const float radius = 18f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0f, Mathf.Abs(x - 31.5f) - (31.5f - radius));
                float dy = Mathf.Max(0f, Mathf.Abs(y - 31.5f) - (31.5f - radius));
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - distance + 0.5f));
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        browserBadgeSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return browserBadgeSprite;
    }

    private void Start()
    {
        if (phaseManager == null)
        {
            phaseManager = PhaseManager.Instance != null ? PhaseManager.Instance : FindFirstObjectByType<PhaseManager>();
        }

        if (phaseManager != null)
        {
            // イベントリスナーの登録
            phaseManager.OnPhaseChanged += HandlePhaseChanged;
            phaseManager.OnTimerTick += HandleTimerTick;

            // 初期UIの適用
            ApplyPhaseTheme(phaseManager.CurrentPhase);
            UpdateTimerDisplay(phaseManager.RemainingSeconds, phaseManager.CurrentPhaseDuration);
        }
        else
        {
            Debug.LogWarning("[PhaseTimerUI] PhaseManagerが見つかりません。インスペクターで割り当ててください。", this);
        }
    }

    private void OnDestroy()
    {
        if (phaseManager != null)
        {
            phaseManager.OnPhaseChanged -= HandlePhaseChanged;
            phaseManager.OnTimerTick -= HandleTimerTick;
        }
    }

    private void Update()
    {
        visibility.alpha = phaseManager != null && phaseManager.CurrentPhase == StreamPhase.GamePhase ? 0f : 1f;
        if (phaseManager == null || !phaseManager.IsRunning)
            return;

        if (smoothFill && fillGaugeImage != null)
        {
            float targetFill = depleteClockwise
                ? (phaseManager.RemainingSeconds / Mathf.Max(0.001f, phaseManager.CurrentPhaseDuration))
                : phaseManager.PhaseProgress;

            fillGaugeImage.fillAmount = Mathf.Lerp(fillGaugeImage.fillAmount, targetFill, Time.deltaTime * 10f);
        }
    }

    /// <summary>
    /// PhaseManagerからの毎秒Tick通知を受け取り、テキストおよびゲージ（非スムーズ時）を更新
    /// </summary>
    private void HandleTimerTick(float remainingSeconds, float totalDuration)
    {
        UpdateTimerDisplay(remainingSeconds, totalDuration);
    }

    /// <summary>
    /// フェーズ切り替え時のビジュアル更新
    /// </summary>
    private void HandlePhaseChanged(StreamPhase prevPhase, StreamPhase newPhase)
    {
        ApplyPhaseTheme(newPhase);
        if (phaseManager != null)
        {
            UpdateTimerDisplay(phaseManager.RemainingSeconds, phaseManager.CurrentPhaseDuration);
        }
    }

    private void UpdateTimerDisplay(float remainingSeconds, float totalDuration)
    {
        // 1. テキスト表記（分:秒 mm:ss 形式）
        if (timerText != null)
        {
            int totalSec = Mathf.CeilToInt(remainingSeconds);
            int minutes = totalSec / 60;
            int seconds = totalSec % 60;
            timerText.text = $"{minutes:00}:{seconds:00}";

            // 残り時間が閾値を下回った場合、警告色で強調
            bool isWarning = phaseManager != null
                             && phaseManager.CurrentPhase == StreamPhase.GamePhase
                             && remainingSeconds <= warningThresholdSeconds;

            timerText.color = isWarning ? warningColor : Color.white;
        }

        // 2. ゲージ更新（スムーズ更新が無効の場合）
        if (!smoothFill && fillGaugeImage != null)
        {
            float fill = depleteClockwise
                ? (remainingSeconds / Mathf.Max(0.001f, totalDuration))
                : (1f - (remainingSeconds / Mathf.Max(0.001f, totalDuration)));
            fillGaugeImage.fillAmount = Mathf.Clamp01(fill);
        }

        // 3. ゲージカラーの警告対応
        if (fillGaugeImage != null && phaseManager != null)
        {
            if (phaseManager.CurrentPhase == StreamPhase.GamePhase && remainingSeconds <= warningThresholdSeconds)
            {
                // 残り時間わずかの点滅演出
                float pingPong = Mathf.PingPong(Time.time * 4f, 1f);
                fillGaugeImage.color = Color.Lerp(warningColor, Color.white, pingPong * 0.4f);
            }
        }
    }

    private void ApplyPhaseTheme(StreamPhase phase)
    {
        if (phaseLabelText != null)
        {
            phaseLabelText.text = (phase == StreamPhase.GamePhase) ? gamePhaseTitle : restPhaseTitle;
            phaseLabelText.color = (phase == StreamPhase.GamePhase) ? gamePhaseColor : restPhaseColor;
        }

        if (fillGaugeImage != null)
        {
            fillGaugeImage.color = (phase == StreamPhase.GamePhase) ? gamePhaseColor : restPhaseColor;
            fillGaugeImage.fillAmount = depleteClockwise ? 1f : 0f;
        }
    }
}
