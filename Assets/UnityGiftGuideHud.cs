using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Browser source without a browser source: displays the gift dance guide in
/// the Unity game view. The game HUD takes this space while Ice Survival runs.
/// </summary>
[DefaultExecutionOrder(200)]
public sealed class UnityGiftGuideHud : MonoBehaviour
{
    private static UnityGiftGuideHud instance;
    private GameObject guideRoot;
    private Font font;
    private static Sprite cardSprite;
    private static Sprite circleSprite;
    private Sprite kuroeIcon;
    private Sprite ruruIcon;
    private Sprite roseGiftIcon;
    private Sprite tiktokGiftIcon;
    private Text ruruActionLabel;
    private Text kuroeActionLabel;
    private Text clockLabel;
    private Image liveClockDot;
    private string lastClockText;

    private static readonly Color KuroeAccent = StreamPalette.Kuroe; // 鮮やかなシアン
    private static readonly Color RuruAccent = StreamPalette.Ruru;  // 鮮やかなネオンピンク

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateForStream()
    {
        if (instance != null) return;
        GameObject host = new GameObject("Unity Gift Guide HUD");
        DontDestroyOnLoad(host);
        host.AddComponent<UnityGiftGuideHud>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        InitHud();
    }

    private void OnEnable()
    {
        // Play Mode 中のリロード時にも確実に反映されるよう再初期化
        InitHud();
    }

    private void InitHud()
    {
        // 既存の古いキャンバスがあれば破棄して作り直す
        Transform oldCanvas = transform.Find("GiftGuideCanvas");
        if (oldCanvas != null)
        {
            Destroy(oldCanvas.gameObject);
        }

        font = GetBestAvailableFont();
        LoadIcons();
        CreateHud();
    }

    private void LoadIcons()
    {
        // 字幕システム（AIManager）と同一のテクスチャ・設定でアバター画像を読み込み
        Texture2D kTex = Resources.Load<Texture2D>("SubtitleIcons/RuruSubtitleIcon");
        if (kTex != null)
        {
            kuroeIcon = Sprite.Create(kTex, new Rect(0, 0, kTex.width, kTex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        Texture2D rTex = Resources.Load<Texture2D>("SubtitleIcons/KuroeSubtitleIcon");
        if (rTex != null)
        {
            ruruIcon = Sprite.Create(rTex, new Rect(0, 0, rTex.width, rTex.height), new Vector2(0.5f, 0.5f), 100f);
        }

        // TikTok・バラのギフトアイコンを読み込み
        roseGiftIcon = LoadStreamingAssetSprite("TikTokOverlay/images/gift-rose.png");
        tiktokGiftIcon = LoadStreamingAssetSprite("TikTokOverlay/images/gift-tiktok.png");
    }

    private Sprite LoadStreamingAssetSprite(string relativePath)
    {
        try
        {
            string fullPath = System.IO.Path.Combine(Application.streamingAssetsPath, relativePath);
            if (System.IO.File.Exists(fullPath))
            {
                byte[] bytes = System.IO.File.ReadAllBytes(fullPath);
                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (tex.LoadImage(bytes))
                {
                    return Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning($"[UnityGiftGuideHud] Failed to load image from StreamingAssets: {relativePath} - {ex.Message}");
        }
        return null;
    }

    private static Font GetBestAvailableFont()
    {
        Font retroFont = RetroGameFontRuntime.LegacyFont;
        if (retroFont != null) return retroFont;

        string[] candidates = { "Meiryo", "Yu Gothic", "MS Gothic", "Arial" };
        foreach (string name in candidates)
        {
            try
            {
                Font f = Font.CreateDynamicFontFromOSFont(name, 20);
                if (f != null) return f;
            }
            catch { }
        }

        try
        {
            Font legacy = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (legacy != null) return legacy;
        }
        catch { }

        return Font.CreateDynamicFontFromOSFont("Arial", 20);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Update()
    {
        UpdateClock();
        UpdateLiveClockDot();

        if (guideRoot != null && !guideRoot.activeSelf)
            guideRoot.SetActive(true);
        if (ruruActionLabel != null) ruruActionLabel.text = "ダンス";
        if (kuroeActionLabel != null) kuroeActionLabel.text = "ダンス";
    }

    private void UpdateClock()
    {
        if (clockLabel == null) return;

        string current = System.DateTime.UtcNow.AddHours(9).ToString("HH:mm:ss") + " JST";
        if (current == lastClockText) return;
        lastClockText = current;
        clockLabel.text = current;
    }

    private void UpdateLiveClockDot()
    {
        if (liveClockDot == null) return;

        // 放置対策として時刻だけでなく、LIVE状態も目で追えるように点滅させる。
        float pulse = (Mathf.Sin(Time.unscaledTime * Mathf.PI * 1.6f) + 1f) * 0.5f;
        liveClockDot.color = StreamPalette.WithAlpha(StreamPalette.LiveRed, Mathf.Lerp(0.28f, 1f, pulse));
    }

    private void CreateHud()
    {
        GameObject canvasRoot = new GameObject("GiftGuideCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasRoot.transform.SetParent(transform, false);
        Canvas canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 170;

        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        guideRoot = new GameObject("GiftGuide", typeof(RectTransform));
        guideRoot.transform.SetParent(canvasRoot.transform, false);
        RectTransform guideRect = (RectTransform)guideRoot.transform;
        // 画面右端基準（画面端にぴったりくっつける）
        guideRect.anchorMin = guideRect.anchorMax = new Vector2(1f, 0.5f);
        guideRect.pivot = new Vector2(1f, 0.5f);
        guideRect.anchoredPosition = Vector2.zero;
        guideRect.sizeDelta = Vector2.zero;

        // 画面右端にくっつけた位置（X = 0f で右端にピッタリ吸着）。
        // ギフト案内を大きくし、その直上へ放置対策用のリアルタイム時計を置く。
        clockLabel = CreateClockCard(guideRoot.transform, new Vector2(-28f, -270f));

        // 上カード: RURU (バラ)
        ruruActionLabel = CreateGiftCard(guideRoot.transform, "RuruCard", new Vector2(-28f, -358f), RuruAccent, ruruIcon, roseGiftIcon, "RURU");

        // 下カード: KUROE (TikTok)
        kuroeActionLabel = CreateGiftCard(guideRoot.transform, "KuroeCard", new Vector2(-28f, -462f), KuroeAccent, kuroeIcon, tiktokGiftIcon, "KUROE");
        AddMotion();
        UpdateClock();
    }

    /// <summary>
    /// 右下HUDの動き。縦方向には動かさず、右からの登場と、ギフトアイコンの小さな首振りだけを行う。
    /// カードの位置が揺れないため、上下の隣接カードと重ならない。
    /// </summary>
    private void AddMotion()
    {
        string[] names = { "LiveClock", "RuruCard", "KuroeCard" };
        for (int i = 0; i < names.Length; i++)
        {
            Transform card = guideRoot.transform.Find(names[i]);
            if (card == null) continue;
            StartCoroutine(SlideIn((RectTransform)card, 80f + i * 40f, i * 0.18f));

            if (i == 0) continue;
            Transform background = card.Find("BlackBackground");
            if (background != null) StartCoroutine(Shimmer((RectTransform)background, 6f, i * 1.4f, 0.16f));
            Transform gift = card.Find("BlackBackground/GiftImage");
            if (gift != null) StartCoroutine(WiggleRotation((RectTransform)gift, 3.6f, i * 1.8f));
        }
    }

    private static IEnumerator SlideIn(RectTransform rect, float slideDistance, float delay)
    {
        Vector2 target = rect.anchoredPosition;
        rect.anchoredPosition = target + new Vector2(slideDistance, 0f);
        yield return new WaitForSecondsRealtime(delay);
        const float duration = 0.5f;
        float elapsed = 0f;
        while (elapsed < duration && rect != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
            rect.anchoredPosition = Vector2.Lerp(target + new Vector2(slideDistance, 0f), target, t);
            yield return null;
        }
        if (rect != null) rect.anchoredPosition = target;
    }

    // 背景の中を斜めに白い光が一度流れる演出。背景の Mask で角丸の外にはみ出さない。
    // 位置は背景の中だけで動き、カード自体は動かない。
    private static IEnumerator Shimmer(RectTransform background, float period, float delay, float alpha)
    {
        GameObject bandObject = new GameObject("ShimmerBand", typeof(RectTransform), typeof(Image));
        bandObject.transform.SetParent(background, false);
        RectTransform band = (RectTransform)bandObject.transform;
        band.anchorMin = band.anchorMax = new Vector2(0.5f, 0.5f);
        band.pivot = new Vector2(0.5f, 0.5f);
        band.sizeDelta = new Vector2(44f, 200f);
        band.localRotation = Quaternion.Euler(0f, 0f, 22f);
        Image bandImage = bandObject.GetComponent<Image>();
        bandImage.raycastTarget = false;
        bandImage.color = new Color(1f, 1f, 1f, 0f);

        yield return new WaitForSecondsRealtime(delay);
        const float sweepDuration = 1.2f;
        while (background != null && band != null)
        {
            float elapsed = 0f;
            while (elapsed < sweepDuration && band != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / sweepDuration);
                band.anchoredPosition = new Vector2(Mathf.Lerp(-200f, 200f, t), 0f);
                // 両端ではほぼ透明、中央で最も明るくなる。
                bandImage.color = new Color(1f, 1f, 1f, alpha * Mathf.Sin(t * Mathf.PI));
                yield return null;
            }
            if (band == null) yield break;
            bandImage.color = new Color(1f, 1f, 1f, 0f);
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, period - sweepDuration));
        }
    }

    // 一往復の首振りを短時間だけ行い、残りは静止させる。回転のみで位置は変えない。
    private static IEnumerator WiggleRotation(RectTransform rect, float interval, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        const float duration = 0.6f;
        while (rect != null)
        {
            float elapsed = 0f;
            while (elapsed < duration && rect != null)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                rect.localRotation = Quaternion.Euler(0f, 0f, 7f * Mathf.Sin(t * Mathf.PI * 4f) * (1f - t));
                yield return null;
            }
            if (rect == null) yield break;
            rect.localRotation = Quaternion.identity;
            yield return new WaitForSecondsRealtime(Mathf.Max(0.1f, interval - duration));
        }
    }

    private Text CreateClockCard(Transform parent, Vector2 position)
    {
        // 下のギフトカードと横幅を揃え、ひとつの情報グループとして見せる。
        RectTransform clockCard = Card(parent, "LiveClock", position, new Vector2(300f, 62f),
            Color.black, new Color(1f, 1f, 1f, 0.28f),
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));

        GameObject dotObject = new GameObject("LiveDot", typeof(RectTransform), typeof(Image));
        dotObject.transform.SetParent(clockCard, false);
        RectTransform dotRect = dotObject.GetComponent<RectTransform>();
        dotRect.anchorMin = dotRect.anchorMax = new Vector2(0.5f, 0.5f);
        dotRect.anchoredPosition = new Vector2(-129f, 0f);
        dotRect.sizeDelta = new Vector2(15f, 15f);
        Image dotImage = dotObject.GetComponent<Image>();
        dotImage.sprite = GetCircleSprite();
        dotImage.color = StreamPalette.LiveRed;
        dotImage.raycastTarget = false;
        liveClockDot = dotImage;

        Text heading = Label(clockCard, "ClockHeading", new Vector2(-70f, 0f), new Vector2(112f, 32f),
            15, Color.white, TextAnchor.MiddleCenter);
        heading.text = "配信中";
        heading.fontStyle = FontStyle.Bold;

        Text time = Label(clockCard, "ClockTime", new Vector2(52f, 0f), new Vector2(154f, 42f),
            26, Color.white, TextAnchor.MiddleCenter);
        time.fontStyle = FontStyle.Bold;
        return time;
    }

    private Text CreateGiftCard(
        Transform parent,
        string name,
        Vector2 position,
        Color accent,
        Sprite avatarSprite,
        Sprite giftSprite,
        string characterName)
    {
        // 1. 外枠オブジェクト（アクセント色の角丸枠線、画面右端に吸着）
        GameObject borderObj = new GameObject(name, typeof(RectTransform), typeof(Image));
        borderObj.transform.SetParent(parent, false);
        RectTransform borderRect = (RectTransform)borderObj.transform;
        borderRect.anchorMin = borderRect.anchorMax = new Vector2(1f, 0.5f);
        borderRect.pivot = new Vector2(1f, 0.5f);
        borderRect.anchoredPosition = position;
        borderRect.sizeDelta = new Vector2(300f, 94f);
        Image borderImg = borderObj.GetComponent<Image>();
        borderImg.sprite = GetCardSprite();
        borderImg.type = Image.Type.Sliced;
        borderImg.color = accent; // 縁の色そのもの
        borderImg.raycastTarget = false;

        // 2. 内側オブジェクト（正真正銘の「黒」背景、四方2pxの余白で枠線を露出）
        GameObject bgObj = new GameObject("BlackBackground", typeof(RectTransform), typeof(Image));
        bgObj.transform.SetParent(borderObj.transform, false);
        RectTransform bgRect = (RectTransform)bgObj.transform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(2f, 2f);   // 左・下 2px
        bgRect.offsetMax = new Vector2(-2f, -2f); // 右・上 2px
        Image bgImg = bgObj.GetComponent<Image>();
        bgImg.sprite = GetCardSprite();
        bgImg.type = Image.Type.Sliced;
        bgImg.color = Color.black; // 完全な黒背景！
        bgImg.raycastTarget = false;
        // 光の帯が角丸の外へ出ないよう、背景の形でマスクする（子要素は背景の中に収まる）。
        Mask bgMask = bgObj.AddComponent<Mask>();
        bgMask.showMaskGraphic = true;

        // 3. 左側：角丸四角形アバターアイコン
        GameObject iconFrameObj = new GameObject("AvatarFrame", typeof(RectTransform), typeof(Image));
        iconFrameObj.transform.SetParent(bgObj.transform, false);
        RectTransform frameRect = iconFrameObj.GetComponent<RectTransform>();
        frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 0.5f);
        frameRect.pivot = new Vector2(0.5f, 0.5f);
        frameRect.anchoredPosition = new Vector2(-103f, 0f);
        frameRect.sizeDelta = new Vector2(64f, 64f);

        Image frameImg = iconFrameObj.GetComponent<Image>();
        frameImg.sprite = GetCardSprite();
        frameImg.type = Image.Type.Sliced;
        frameImg.color = accent; // アバター枠線
        frameImg.raycastTarget = false;

        // アバターマスク & 画像 (40x40, 四方1pxでアクセント枠線)
        GameObject maskObj = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
        maskObj.transform.SetParent(iconFrameObj.transform, false);
        RectTransform maskRect = maskObj.GetComponent<RectTransform>();
        maskRect.anchorMin = Vector2.zero;
        maskRect.anchorMax = Vector2.one;
        maskRect.offsetMin = new Vector2(1.5f, 1.5f);
        maskRect.offsetMax = new Vector2(-1.5f, -1.5f);
        Image maskImg = maskObj.GetComponent<Image>();
        maskImg.sprite = GetCardSprite();
        maskImg.type = Image.Type.Sliced;
        maskImg.color = Color.white;
        maskImg.raycastTarget = false;
        Mask maskComp = maskObj.GetComponent<Mask>();
        maskComp.showMaskGraphic = false;

        GameObject avatarObj = new GameObject("AvatarImage", typeof(RectTransform), typeof(Image));
        avatarObj.transform.SetParent(maskObj.transform, false);
        RectTransform avatarRect = avatarObj.GetComponent<RectTransform>();
        avatarRect.anchorMin = Vector2.zero;
        avatarRect.anchorMax = Vector2.one;
        avatarRect.sizeDelta = Vector2.zero;
        Image avatarImg = avatarObj.GetComponent<Image>();
        avatarImg.sprite = avatarSprite;
        avatarImg.preserveAspect = true;
        avatarImg.raycastTarget = false;

        // 4. 中央：テキスト情報（名前 & DANCE）
        Text nameLabel = Label(bgObj.transform, "CharacterName", new Vector2(0f, 16f), new Vector2(118f, 27f), 22, accent, TextAnchor.MiddleLeft);
        nameLabel.text = characterName;
        nameLabel.fontStyle = FontStyle.Bold;

        Text actionLabel = Label(bgObj.transform, "ActionText", new Vector2(0f, -16f), new Vector2(118f, 24f), 17, Color.white, TextAnchor.MiddleLeft);
        actionLabel.text = "ダンス";
        actionLabel.fontStyle = FontStyle.Bold;

        // 5. 右側：ギフトアイコン画像
        if (giftSprite != null)
        {
            GameObject giftObj = new GameObject("GiftImage", typeof(RectTransform), typeof(Image));
            giftObj.transform.SetParent(bgObj.transform, false);
            RectTransform giftRect = giftObj.GetComponent<RectTransform>();
            giftRect.anchorMin = giftRect.anchorMax = new Vector2(0.5f, 0.5f);
            giftRect.pivot = new Vector2(0.5f, 0.5f);
            giftRect.anchoredPosition = new Vector2(103f, 0f);
            giftRect.sizeDelta = new Vector2(60f, 60f);
            Image giftImg = giftObj.GetComponent<Image>();
            giftImg.sprite = giftSprite;
            giftImg.preserveAspect = true;
            giftImg.raycastTarget = false;
        }

        return actionLabel;
    }

    private RectTransform Card(Transform parent, string name, Vector2 position, Vector2 size, Color fill, Color outline, Vector2? anchor = null, Vector2? pivot = null)
    {
        GameObject card = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Outline));
        card.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)card.transform;
        rect.anchorMin = rect.anchorMax = anchor ?? new Vector2(0.5f, 0.5f);
        rect.pivot = pivot ?? new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Image image = card.GetComponent<Image>();
        image.sprite = GetCardSprite();
        image.type = Image.Type.Sliced;
        image.color = fill;
        image.raycastTarget = false;
        Outline border = card.GetComponent<Outline>();
        border.effectColor = new Color(outline.r, outline.g, outline.b, 0.90f);
        border.effectDistance = new Vector2(1.5f, -1.5f);
        return rect;
    }

    private Text Label(Transform parent, string name, Vector2 position, Vector2 size, int fontSize, Color color, TextAnchor alignment)
    {
        GameObject textObject = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Shadow));
        textObject.transform.SetParent(parent, false);
        RectTransform rect = (RectTransform)textObject.transform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        Text text = textObject.GetComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.alignment = alignment;
        text.color = color;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        Shadow shadow = textObject.GetComponent<Shadow>();
        shadow.effectColor = new Color(0f, 0f, 0f, 0.7f);
        shadow.effectDistance = new Vector2(1f, -1f);
        return text;
    }

    private static Sprite GetCardSprite()
    {
        if (cardSprite != null) return cardSprite;
        const int size = 64;
        const float radius = 16f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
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
        cardSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return cardSprite;
    }

    private static Sprite GetCircleSprite()
    {
        if (circleSprite != null) return circleSprite;
        const int size = 128;
        const float radius = 62f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        Vector2 center = new Vector2(63.5f, 63.5f);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - dist + 0.5f));
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        circleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        return circleSprite;
    }
}
