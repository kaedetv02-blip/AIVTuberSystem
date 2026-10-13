using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UnityのGame画面上にリアルタイム現在時刻（JST HH:mm:ss）と赤く点滅する「● LIVE」バッジを常時表示するHUD。
/// TikTok LIVEの録画判定（ループ動画検出）および放置判定（AFK）を回避するための動的証明として機能します。
/// トピック枠や字幕と被らないよう、画面上部中央（TopCenter）にコンパクトに配置されます。
/// </summary>
[DisallowMultipleComponent]
public sealed class LiveStatusHud : MonoBehaviour
{
    private const string ObjectName = "Live Status HUD";
    private static LiveStatusHud instance;
    public static LiveStatusHud Instance => instance;

    public enum HudPosition
    {
        TopCenter,
        TopLeft,
        TopRight,
        BottomLeft,
        BottomRight
    }

    [Header("表示設定")]
    [Tooltip("HUDバッジの表示/非表示。現在時刻は右下のギフト案内上部へ集約しています。")]
    public bool isVisible = false;

    [Tooltip("画面上の配置位置（TopCenter推奨: トピックや字幕に被りません）")]
    public HudPosition position = HudPosition.TopCenter;

    [Tooltip("配置位置からのオフセット（ピクセル）。TopCenter時はXが左右微調整、Yが上端からの距離になります。")]
    public Vector2 offset = new Vector2(0f, 14f);

    [Tooltip("バッジ全体のスケール")]
    [Range(0.6f, 2.0f)]
    public float scale = 1.0f;

    [Header("構成要素")]
    [Tooltip("赤く点滅するLIVEドットを表示")]
    public bool showLiveDot = true;

    [Tooltip("LIVEテキストを表示")]
    public bool showLiveText = true;

    [Tooltip("リアルタイムJST時計を表示")]
    public bool showClock = true;

    [Tooltip("タイムゾーン名（JST）を表示")]
    public bool showTimezone = true;

    [Tooltip("LIVEドットの点滅速度")]
    [Range(0.5f, 5f)]
    public float blinkSpeed = 2.0f;

    // UIオブジェクト参照
    private Canvas hudCanvas;
    private RectTransform rootRect;
    private RectTransform panelRect;
    private Image panelBackground;
    private Image liveDotImage;
    private Text liveLabel;
    private GameObject dividerObject;
    private Text clockLabel;
    private Text timezoneLabel;

    private static Sprite cachedPillSprite;
    private static Sprite cachedCircleSprite;
    private string lastClockString = string.Empty;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoCreate()
    {
        if (instance != null) return;
        var existing = FindFirstObjectByType<LiveStatusHud>();
        if (existing != null)
        {
            instance = existing;
            return;
        }

        GameObject host = new GameObject(ObjectName);
        DontDestroyOnLoad(host);
        instance = host.AddComponent<LiveStatusHud>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        // 時計は右下のギフト案内へ移設済みのため、旧・画面上部HUDは表示しない。
        isVisible = false;
        BuildUi();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (panelRect == null) return;

        // 表示/非表示の反映
        if (panelRect.gameObject.activeSelf != isVisible)
        {
            panelRect.gameObject.SetActive(isVisible);
        }
        if (!isVisible) return;

        // リアルタイムJST時計（秒単位で更新）
        DateTime jstNow = DateTime.UtcNow.AddHours(9);
        string currentClock = jstNow.ToString("HH:mm:ss");
        if (currentClock != lastClockString)
        {
            lastClockString = currentClock;
            if (clockLabel != null) clockLabel.text = currentClock;
        }

        // 赤いLIVEドットの滑らかな点滅（サイン波によるパルス）
        if (liveDotImage != null && showLiveDot)
        {
            float t = (Mathf.Sin(Time.unscaledTime * Mathf.PI * blinkSpeed) + 1f) * 0.5f;
            float alpha = Mathf.Lerp(0.25f, 1.0f, t);
            liveDotImage.color = new Color(1f, 0.23f, 0.36f, alpha); // TikTok Live Red (#FF3B5C)
        }

        // 位置とスケールの更新
        UpdateLayout();
    }

    private void UpdateLayout()
    {
        if (panelRect == null) return;

        panelRect.localScale = Vector3.one * scale;

        Vector2 anchor;
        Vector2 pivot;
        Vector2 pos;

        switch (position)
        {
            case HudPosition.TopCenter:
                anchor = new Vector2(0.5f, 1f);
                pivot = new Vector2(0.5f, 1f);
                pos = new Vector2(offset.x, -offset.y);
                break;
            case HudPosition.TopRight:
                anchor = new Vector2(1f, 1f);
                pivot = new Vector2(1f, 1f);
                pos = new Vector2(-offset.x, -offset.y);
                break;
            case HudPosition.BottomLeft:
                anchor = new Vector2(0f, 0f);
                pivot = new Vector2(0f, 0f);
                pos = new Vector2(offset.x, offset.y);
                break;
            case HudPosition.BottomRight:
                anchor = new Vector2(1f, 0f);
                pivot = new Vector2(1f, 0f);
                pos = new Vector2(-offset.x, offset.y);
                break;
            case HudPosition.TopLeft:
            default:
                anchor = new Vector2(0f, 1f);
                pivot = new Vector2(0f, 1f);
                pos = new Vector2(offset.x, -offset.y);
                break;
        }

        if (panelRect.anchorMin != anchor) panelRect.anchorMin = anchor;
        if (panelRect.anchorMax != anchor) panelRect.anchorMax = anchor;
        if (panelRect.pivot != pivot) panelRect.pivot = pivot;
        if (panelRect.anchoredPosition != pos) panelRect.anchoredPosition = pos;

        if (liveDotImage != null) liveDotImage.gameObject.SetActive(showLiveDot);
        if (liveLabel != null) liveLabel.gameObject.SetActive(showLiveText);
        if (dividerObject != null) dividerObject.SetActive(showClock && (showLiveDot || showLiveText));
        if (clockLabel != null) clockLabel.gameObject.SetActive(showClock);
        if (timezoneLabel != null) timezoneLabel.gameObject.SetActive(showClock && showTimezone);
    }

    private void BuildUi()
    {
        // 1. Canvas作成 (ScreenSpaceOverlay, 最前面に表示)
        GameObject canvasObj = new GameObject("LiveStatus_Canvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasObj.transform.SetParent(transform, false);

        hudCanvas = canvasObj.GetComponent<Canvas>();
        hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        hudCanvas.overrideSorting = true;
        hudCanvas.sortingOrder = 32000; // 最前面

        CanvasScaler scaler = canvasObj.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); // 16:9配信に統一
        scaler.matchWidthOrHeight = 0.5f;

        GraphicRaycaster raycaster = canvasObj.GetComponent<GraphicRaycaster>();
        raycaster.enabled = false;

        rootRect = canvasObj.GetComponent<RectTransform>();

        // 2. バッジパネル (コンパクトなカプセル型背景: トピック枠の上に収まるスリム設計)
        GameObject panelObj = new GameObject("StatusBadge_Panel", typeof(RectTransform), typeof(Image), typeof(HorizontalLayoutGroup), typeof(ContentSizeFitter), typeof(Outline));
        panelObj.transform.SetParent(rootRect, false);
        panelRect = panelObj.GetComponent<RectTransform>();

        panelBackground = panelObj.GetComponent<Image>();
        panelBackground.type = Image.Type.Sliced;
        panelBackground.sprite = GetOrCreatePillSprite();
        panelBackground.color = new Color(0.06f, 0.08f, 0.12f, 0.82f); // ダークスレート半透明

        Outline outline = panelObj.GetComponent<Outline>();
        outline.effectColor = new Color(1f, 1f, 1f, 0.15f);
        outline.effectDistance = new Vector2(1f, -1f);

        HorizontalLayoutGroup layout = panelObj.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 8;
        layout.padding = new RectOffset(14, 14, 6, 6);
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        ContentSizeFitter fitter = panelObj.GetComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        Font uiFont = ResolveFont();

        // 3. 赤いLIVEドット
        GameObject dotObj = new GameObject("LiveDot", typeof(RectTransform), typeof(Image));
        dotObj.transform.SetParent(panelRect, false);
        RectTransform dotRect = dotObj.GetComponent<RectTransform>();
        dotRect.sizeDelta = new Vector2(11f, 11f);
        liveDotImage = dotObj.GetComponent<Image>();
        liveDotImage.sprite = GetOrCreateCircleSprite();
        liveDotImage.color = StreamPalette.LiveRed;
        liveDotImage.raycastTarget = false;

        // 4. "LIVE" ラベル
        GameObject liveTextObj = new GameObject("LiveLabel", typeof(RectTransform), typeof(Text));
        liveTextObj.transform.SetParent(panelRect, false);
        liveLabel = liveTextObj.GetComponent<Text>();
        liveLabel.font = uiFont;
        liveLabel.fontSize = 17;
        liveLabel.fontStyle = FontStyle.Bold;
        liveLabel.text = "LIVE";
        liveLabel.alignment = TextAnchor.MiddleCenter;
        liveLabel.color = Color.white;
        liveLabel.raycastTarget = false;
        SetTextSize(liveTextObj.GetComponent<RectTransform>(), 40f, 22f);

        // 5. 縦の区切り線
        dividerObject = new GameObject("Divider", typeof(RectTransform), typeof(Image));
        dividerObject.transform.SetParent(panelRect, false);
        RectTransform divRect = dividerObject.GetComponent<RectTransform>();
        divRect.sizeDelta = new Vector2(1.5f, 15f);
        Image divImage = dividerObject.GetComponent<Image>();
        divImage.color = new Color(1f, 1f, 1f, 0.25f);
        divImage.raycastTarget = false;

        // 6. リアルタイム時計
        GameObject clockObj = new GameObject("ClockLabel", typeof(RectTransform), typeof(Text));
        clockObj.transform.SetParent(panelRect, false);
        clockLabel = clockObj.GetComponent<Text>();
        clockLabel.font = uiFont;
        clockLabel.fontSize = 19;
        clockLabel.fontStyle = FontStyle.Bold;
        clockLabel.text = DateTime.UtcNow.AddHours(9).ToString("HH:mm:ss");
        clockLabel.alignment = TextAnchor.MiddleCenter;
        clockLabel.color = new Color(0.95f, 0.98f, 1f);
        clockLabel.raycastTarget = false;
        SetTextSize(clockObj.GetComponent<RectTransform>(), 90f, 22f);

        // 7. "JST" タイムゾーン
        GameObject tzObj = new GameObject("TzLabel", typeof(RectTransform), typeof(Text));
        tzObj.transform.SetParent(panelRect, false);
        timezoneLabel = tzObj.GetComponent<Text>();
        timezoneLabel.font = uiFont;
        timezoneLabel.fontSize = 12;
        timezoneLabel.fontStyle = FontStyle.Bold;
        timezoneLabel.text = "JST";
        timezoneLabel.alignment = TextAnchor.MiddleCenter;
        timezoneLabel.color = new Color(0.62f, 0.72f, 0.88f);
        timezoneLabel.raycastTarget = false;
        SetTextSize(tzObj.GetComponent<RectTransform>(), 28f, 22f);

        UpdateLayout();
    }

    private static void SetTextSize(RectTransform rect, float width, float height)
    {
        rect.sizeDelta = new Vector2(width, height);
    }

    private static Font ResolveFont()
    {
        Font retroFont = RetroGameFontRuntime.LegacyFont;
        if (retroFont != null) return retroFont;

        Font font = Resources.Load<Font>("Fonts/Keifont");
        if (font != null) return font;

        string[] osFonts = { "Yu Gothic UI", "Segoe UI", "Meiryo UI", "Arial" };
        foreach (string fontName in osFonts)
        {
            try
            {
                var f = Font.CreateDynamicFontFromOSFont(fontName, 20);
                if (f != null) return f;
            }
            catch { }
        }
        return Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
    }

    private static Sprite GetOrCreatePillSprite()
    {
        if (cachedPillSprite != null) return cachedPillSprite;

        int size = 64;
        int radius = 28;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = Mathf.Max(0, Mathf.Abs(x - 31.5f) - 3.5f);
                float dy = Mathf.Max(0, Mathf.Abs(y - 31.5f) - 3.5f);
                float dist = Mathf.Sqrt(dx * dx + dy * dy);
                float alpha = Mathf.Clamp01(28f - dist + 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        cachedPillSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return cachedPillSprite;
    }

    private static Sprite GetOrCreateCircleSprite()
    {
        if (cachedCircleSprite != null) return cachedCircleSprite;

        int size = 64;
        float radius = size * 0.5f;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        Color[] pixels = new Color[size * size];

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius));
                float alpha = Mathf.Clamp01(radius - dist + 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }

        tex.SetPixels(pixels);
        tex.Apply();
        cachedCircleSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        return cachedCircleSprite;
    }
}
