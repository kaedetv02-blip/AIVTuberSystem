using System.Collections;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Browser source without a browser source: displays the gift dance guide in
/// the Unity game view.
/// </summary>
[DefaultExecutionOrder(200)]
public sealed class UnityGiftGuideHud : MonoBehaviour
{
    private static UnityGiftGuideHud instance;
    private GameObject guideRoot;
    private Font font;
    private Sprite kuroeIcon;
    private Sprite ruruIcon;
    private Sprite roseGiftIcon;
    private Sprite tiktokGiftIcon;
    private Text ruruActionLabel;
    private Text kuroeActionLabel;
    private Text clockLabel;
    private Image liveClockDot;
    private string lastClockText;

    private static readonly Color KuroeAccent = CafeUi.Kuroe; // 抹茶グリーン
    private static readonly Color RuruAccent = CafeUi.Ruru;   // ラベンダー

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
        AIManager.OnGiftTotalsChanged -= OnGiftReceived;
        AIManager.OnGiftTotalsChanged += OnGiftReceived;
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
        // いつものキャラクターアイコンとギフト画像を使う（見つからないときだけ、コードで描いた絵で代用）
        kuroeIcon = CafeUi.FromTexture(Resources.Load<Texture2D>("SubtitleIcons/RuruSubtitleIcon")) ?? CafeUi.CharacterIcon(true);
        ruruIcon = CafeUi.FromTexture(Resources.Load<Texture2D>("SubtitleIcons/KuroeSubtitleIcon")) ?? CafeUi.CharacterIcon(false);
        roseGiftIcon = CafeUi.FromStreamingAssets("TikTokOverlay/images/gift-rose.png") ?? CafeUi.RoseIcon();
        tiktokGiftIcon = CafeUi.FromStreamingAssets("TikTokOverlay/images/gift-tiktok.png") ?? CafeUi.GiftBoxIcon();
    }

    private static Font GetBestAvailableFont()
    {
        return CafeUi.UiFont();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
        AIManager.OnGiftTotalsChanged -= OnGiftReceived;
    }

    private void OnDisable()
    {
        AIManager.OnGiftTotalsChanged -= OnGiftReceived;
    }

    // ギフトが届いたら、そのキャラのカードが弾んで、ハート（ルル）や肉球（クロエ）とキラキラが飛び出す
    private void OnGiftReceived(int kuroeTotal, int ruruTotal, bool kuroeTarget, bool ruruTarget)
    {
        if (guideRoot == null) return;
        if (ruruTarget) CelebrateCard("RuruCard", CafeUi.HeartIcon(), CafeUi.Strawberry, CafeUi.Ruru);
        if (kuroeTarget) CelebrateCard("KuroeCard", CafeUi.PawIcon(), CafeUi.Kuroe, CafeUi.Honey);
    }

    private void CelebrateCard(string cardName, Sprite mainShape, Color mainColor, Color sparkleColor)
    {
        RectTransform card = guideRoot.transform.Find(cardName) as RectTransform;
        if (card == null) return;
        CafeUi.Burst(card, mainShape, mainColor, 7, 26f, 130f);
        CafeUi.Burst(card, CafeUi.SparkleIcon(), sparkleColor, 5, 20f, 110f);
        StartCoroutine(Bump(card));
    }

    private static IEnumerator Bump(RectTransform card)
    {
        const float duration = 0.5f;
        float elapsed = 0f;
        while (elapsed < duration && card != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float s = 1f + 0.12f * Mathf.Sin(t * Mathf.PI) * (1f - t * 0.5f);
            card.localScale = new Vector3(s, s, 1f);
            yield return null;
        }
        if (card != null) card.localScale = Vector3.one;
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
        liveClockDot.color = CafeUi.WithAlpha(CafeUi.Strawberry, Mathf.Lerp(0.28f, 1f, pulse));
    }

    private void CreateHud()
    {
        GameObject canvasRoot = new GameObject("GiftGuideCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        canvasRoot.transform.SetParent(transform, false);
        CafeUi.Mark(canvasRoot);
        Canvas canvas = canvasRoot.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 170;

        CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f); // 9:16縦長配信
        scaler.matchWidthOrHeight = 0.5f;

        guideRoot = new GameObject("GiftGuide", typeof(RectTransform));
        guideRoot.transform.SetParent(canvasRoot.transform, false);
        RectTransform guideRect = (RectTransform)guideRoot.transform;
        // 9:16 縦長：右上（TikTok の視聴者数表示の下）に 8 割の大きさで置く。
        // 画面下は TikTok のコメント欄で隠れるため使わない。
        guideRect.anchorMin = guideRect.anchorMax = new Vector2(1f, 1f);
        guideRect.pivot = new Vector2(1f, 1f);
        guideRect.anchoredPosition = Vector2.zero;
        guideRect.sizeDelta = Vector2.zero;
        guideRect.localScale = Vector3.one * 0.8f;

        // 一番上に放置対策用のリアルタイム時計、その下にギフト案内 2 枚（座標は 0.8 倍される前の値）
        clockLabel = CreateClockCard(guideRoot.transform, new Vector2(-28f, -218f));

        // 上カード: RURU (バラ)
        ruruActionLabel = CreateGiftCard(guideRoot.transform, "RuruCard", new Vector2(-28f, -306f), false, ruruIcon, roseGiftIcon, "RURU", "バラ");

        // 下カード: KUROE (TikTok)
        kuroeActionLabel = CreateGiftCard(guideRoot.transform, "KuroeCard", new Vector2(-28f, -410f), true, kuroeIcon, tiktokGiftIcon, "KUROE", "TikTok");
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
                bandImage.color = CafeUi.WithAlpha(CafeUi.Honey, alpha * 2f * Mathf.Sin(t * Mathf.PI));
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
            CafeUi.WithAlpha(CafeUi.Espresso, 0.95f), CafeUi.Caramel,
            new Vector2(1f, 0.5f), new Vector2(1f, 0.5f));

        GameObject dotObject = new GameObject("LiveDot", typeof(RectTransform), typeof(Image));
        dotObject.transform.SetParent(clockCard, false);
        RectTransform dotRect = dotObject.GetComponent<RectTransform>();
        dotRect.anchorMin = dotRect.anchorMax = new Vector2(0.5f, 0.5f);
        dotRect.anchoredPosition = new Vector2(-129f, 0f);
        dotRect.sizeDelta = new Vector2(15f, 15f);
        Image dotImage = dotObject.GetComponent<Image>();
        dotImage.sprite = GetCircleSprite();
        dotImage.color = CafeUi.Strawberry;
        dotImage.raycastTarget = false;
        liveClockDot = dotImage;

        Text heading = Label(clockCard, "ClockHeading", new Vector2(-70f, 0f), new Vector2(112f, 32f),
            15, CafeUi.Latte, TextAnchor.MiddleCenter);
        heading.text = "配信中";
        heading.fontStyle = FontStyle.Bold;

        Text time = Label(clockCard, "ClockTime", new Vector2(52f, 0f), new Vector2(154f, 42f),
            26, CafeUi.Cream, TextAnchor.MiddleCenter);
        time.fontStyle = FontStyle.Bold;
        return time;
    }

    private Text CreateGiftCard(
        Transform parent,
        string name,
        Vector2 position,
        bool isKuroe,
        Sprite avatarSprite,
        Sprite giftSprite,
        string characterName,
        string giftName)
    {
        Color accent = isKuroe ? KuroeAccent : RuruAccent;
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

        // 2. 内側オブジェクト（クリーム色の紙。四方3pxの余白でキャラクター色の枠線を見せる）
        GameObject bgObj = new GameObject("BlackBackground", typeof(RectTransform), typeof(Image));
        bgObj.transform.SetParent(borderObj.transform, false);
        RectTransform bgRect = (RectTransform)bgObj.transform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = new Vector2(3f, 3f);
        bgRect.offsetMax = new Vector2(-3f, -3f);
        Image bgImg = bgObj.GetComponent<Image>();
        bgImg.sprite = GetCardSprite();
        bgImg.type = Image.Type.Sliced;
        bgImg.color = CafeUi.Cream;
        bgImg.raycastTarget = false;
        // 光の帯が角丸の外へ出ないよう、背景の形でマスクする（子要素は背景の中に収まる）。
        Mask bgMask = bgObj.AddComponent<Mask>();
        bgMask.showMaskGraphic = true;

        // 3. 左側：丸いキャラクターアイコン（キャラクター色の縁）
        GameObject iconFrameObj = new GameObject("AvatarFrame", typeof(RectTransform), typeof(Image));
        iconFrameObj.transform.SetParent(bgObj.transform, false);
        RectTransform frameRect = iconFrameObj.GetComponent<RectTransform>();
        frameRect.anchorMin = frameRect.anchorMax = new Vector2(0.5f, 0.5f);
        frameRect.pivot = new Vector2(0.5f, 0.5f);
        frameRect.anchoredPosition = new Vector2(-103f, 0f);
        frameRect.sizeDelta = new Vector2(64f, 64f);

        Image frameImg = iconFrameObj.GetComponent<Image>();
        frameImg.sprite = GetCircleSprite();
        frameImg.type = Image.Type.Simple;
        frameImg.color = accent;
        frameImg.raycastTarget = false;

        // アバターマスク & 画像 (40x40, 四方1pxでアクセント枠線)
        GameObject maskObj = new GameObject("AvatarMask", typeof(RectTransform), typeof(Image), typeof(Mask));
        maskObj.transform.SetParent(iconFrameObj.transform, false);
        RectTransform maskRect = maskObj.GetComponent<RectTransform>();
        maskRect.anchorMin = Vector2.zero;
        maskRect.anchorMax = Vector2.one;
        maskRect.offsetMin = new Vector2(3f, 3f);
        maskRect.offsetMax = new Vector2(-3f, -3f);
        Image maskImg = maskObj.GetComponent<Image>();
        maskImg.sprite = GetCircleSprite();
        maskImg.type = Image.Type.Simple;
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
        // アイコンは丸い枠ごと、ゆっくり首をかしげるように揺れる
        CafeSway avatarSway = iconFrameObj.AddComponent<CafeSway>();
        avatarSway.angle = 4f;
        avatarSway.scale = 0.03f;
        avatarSway.period = 3.2f;
        avatarSway.phase = isKuroe ? 0.5f : 0f;

        // 4. 中央：テキスト情報（名前 & DANCE）
        Text nameLabel = Label(bgObj.transform, "CharacterName", new Vector2(0f, 16f), new Vector2(118f, 27f), 22, CafeUi.CharacterInk(isKuroe), TextAnchor.MiddleLeft);
        nameLabel.text = characterName;
        nameLabel.fontStyle = FontStyle.Bold;

        Text actionLabel = Label(bgObj.transform, "ActionText", new Vector2(0f, -16f), new Vector2(118f, 24f), 17, CafeUi.Mocha, TextAnchor.MiddleLeft);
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
            giftRect.anchoredPosition = new Vector2(103f, 7f);
            giftRect.sizeDelta = new Vector2(54f, 54f);
            Image giftImg = giftObj.GetComponent<Image>();
            giftImg.sprite = giftSprite;
            giftImg.preserveAspect = true;
            giftImg.raycastTarget = false;

            // ギフト名（どのギフトで踊るかが分かるように）
            Text giftLabel = Label(bgObj.transform, "GiftName", new Vector2(103f, -31f), new Vector2(84f, 18f), 13, CafeUi.Caramel, TextAnchor.MiddleCenter);
            giftLabel.text = giftName;
            giftLabel.fontStyle = FontStyle.Bold;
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
        shadow.effectColor = CafeUi.WithAlpha(CafeUi.EspressoDeep, 0.25f);
        shadow.effectDistance = new Vector2(1f, -1f);
        return text;
    }

    private static Sprite GetCardSprite() => CafeUi.Rounded(16);

    private static Sprite GetCircleSprite() => CafeUi.Circle();
}
