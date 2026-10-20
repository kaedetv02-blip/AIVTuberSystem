using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

[DefaultExecutionOrder(250)]
public sealed class StreamChatHud : MonoBehaviour
{
    private const int MaxMessages = 30;
    private readonly Queue<GameObject> rows = new Queue<GameObject>();
    private readonly Dictionary<string, Sprite> avatarCache = new Dictionary<string, Sprite>();
    private RectTransform content;
    private ScrollRect scrollRect;
    private Coroutine scrollAnimation;
    private AudioSource swipeAudioSource;
    private AudioClip swipeClip;
    private int activeAvatarRequests;
    private const int MaxConcurrentAvatarRequests = 4;
    private Image statusDot;
    // 9:16 縦長：左下、字幕カードのすぐ上に置く（右下はギフト案内カード）。
    private const float PanelWidth = 540f;
    private const float PanelHeight = 360f;
    private const float PanelX = 28f;
    private const float PanelY = 424f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<StreamChatHud>() != null) return;
        // 9:16 縦長配信では、画面下に TikTok アプリ自身のコメント欄が重なるため、この HUD は出さない。
        if (Screen.height > Screen.width) return;
        DontDestroyOnLoad(new GameObject("TikTok Live Chat HUD").AddComponent<StreamChatHud>());
    }

    private void OnEnable() => AIManager.OnViewerChatReceived += AddMessage;
    private void OnDisable() => AIManager.OnViewerChatReceived -= AddMessage;

    private void Awake()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 160;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f); // 9:16縦長配信
        scaler.matchWidthOrHeight = 0.5f;
        swipeClip = Resources.Load<AudioClip>("Audio/chat-swipe");
        swipeAudioSource = gameObject.AddComponent<AudioSource>();
        swipeAudioSource.playOnAwake = false;
        swipeAudioSource.spatialBlend = 0f;
        swipeAudioSource.volume = 0.7f;

        CafeUi.Mark(gameObject);
        RectTransform panel = CreateImage("Live Chat Panel", transform, new Color(0.07f, 0.075f, 0.1f, 0.98f));
        // 左下基準・下端を字幕カードの上に固定し、縦方向には動かさない（はみ出し防止）。
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 0f);
        panel.pivot = new Vector2(0f, 0f);
        panel.anchoredPosition = new Vector2(PanelX, PanelY);
        panel.sizeDelta = new Vector2(PanelWidth, PanelHeight);
        panel.GetComponent<Image>().sprite = GetRoundedSprite();
        panel.GetComponent<Image>().type = Image.Type.Sliced;
        panel.GetComponent<Image>().enabled = false;
        Shadow panelShadow = panel.gameObject.AddComponent<Shadow>();
        panelShadow.effectColor = new Color(0f, 0f, 0f, 0.62f);
        panelShadow.effectDistance = new Vector2(-10f, -12f);
        panelShadow.enabled = false;

        // 猫耳つきのエスプレッソ色の板（コードで描画。画像ファイルは使わない）。耳は角に入っているので縦に伸ばしても崩れない。
        Image art = new GameObject("Cat Frame", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        art.transform.SetParent(panel, false);
        art.sprite = CafeUi.CatEarPanel(CafeUi.WithAlpha(CafeUi.Espresso, 0.95f), CafeUi.Caramel, CafeUi.EarPink, CafeUi.WithAlpha(CafeUi.Latte, 0.35f));
        art.type = Image.Type.Sliced;
        art.pixelsPerUnitMultiplier = 1f;
        art.color = Color.white;
        art.raycastTarget = false;
        Stretch(art.rectTransform, 0f);
        Shadow artShadow = art.gameObject.AddComponent<Shadow>();
        artShadow.effectColor = new Color(0.1f, 0.06f, 0.03f, 0.35f);
        artShadow.effectDistance = new Vector2(-6f, -8f);

        // 見出し：コーヒーカップのアイコン＋「配信チャット」
        Image cup = CreateImage("Title Icon", panel, CafeUi.Honey).GetComponent<Image>();
        cup.sprite = CafeUi.CupIcon();
        cup.raycastTarget = false;
        // カップから湯気が立ちのぼり、カップ自体もゆらゆら
        cup.gameObject.AddComponent<CafeSteam>();
        CafeSway cupSway = cup.gameObject.AddComponent<CafeSway>();
        cupSway.angle = 6f;
        cupSway.period = 2.4f;
        SetRect(cup.rectTransform, new Vector2(118f, -66f), new Vector2(40f, 40f));
        Text title = CreateText("Title", panel, 32, FontStyle.Bold, TextAnchor.MiddleLeft);
        SetRect(title.rectTransform, new Vector2(166f, -60f), new Vector2(280f, 52f));
        title.text = "配信チャット";
        title.color = CafeUi.Cream;

        Text status = CreateText("Status", panel, 18, FontStyle.Bold, TextAnchor.MiddleCenter);
        SetRect(status.rectTransform, new Vector2(62f, -112f), new Vector2(376f, 34f));
        status.text = "コメント受付中　・　AIが返信";
        status.color = CafeUi.Latte;
        RectTransform dot = CreateImage("Status Dot", panel, CafeUi.Strawberry);
        dot.GetComponent<Image>().sprite = GetCircleSprite();
        float dotX = 62f + (376f - status.preferredWidth) * 0.5f - 24f;
        SetRect(dot, new Vector2(dotX, -122f), new Vector2(14f, 14f));
        statusDot = dot.GetComponent<Image>();

        // 見出しとコメント欄の間の、点線風の仕切り
        for (int i = 0; i < 18; i++)
        {
            RectTransform dash = CreateImage("Divider Dot", panel, CafeUi.WithAlpha(CafeUi.Caramel, 0.55f));
            dash.GetComponent<Image>().sprite = GetCircleSprite();
            dash.GetComponent<Image>().raycastTarget = false;
            SetRect(dash, new Vector2(64f + i * 21.5f, -152f), new Vector2(6f, 6f));
        }

        RectTransform viewport = CreateImage("Chat Viewport", panel, Color.clear);
        SetRect(viewport, new Vector2(48f, -168f), new Vector2(404f, PanelHeight - 228f));
        viewport.gameObject.AddComponent<RectMask2D>();

        content = new GameObject("Messages", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(ContentSizeFitter)).GetComponent<RectTransform>();
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(1f, 1f);
        content.pivot = new Vector2(0.5f, 1f);
        content.sizeDelta = Vector2.zero;
        VerticalLayoutGroup layout = content.GetComponent<VerticalLayoutGroup>();
        layout.spacing = 10f;
        layout.padding = new RectOffset(8, 8, 8, 16);
        layout.childControlHeight = true;
        layout.childControlWidth = true;
        layout.childForceExpandHeight = false;
        layout.childForceExpandWidth = true;
        content.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        scrollRect = panel.gameObject.AddComponent<ScrollRect>();
        scrollRect.viewport = viewport;
        scrollRect.content = content;
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 28f;

        // 上下に浮遊させず、左からの登場だけを行う。縦位置は常に PanelY で固定。
        StartCoroutine(SlideIn(panel, PanelX - 90f, PanelX, 0.45f));
    }

    private static IEnumerator SlideIn(RectTransform rect, float fromX, float toX, float duration)
    {
        float elapsed = 0f;
        while (elapsed < duration && rect != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
            rect.anchoredPosition = new Vector2(Mathf.Lerp(fromX, toX, t), PanelY);
            yield return null;
        }
        if (rect != null) rect.anchoredPosition = new Vector2(toX, PanelY);
    }

    private void Update()
    {
        if (statusDot == null) return;
        float pulse = (Mathf.Sin(Time.unscaledTime * Mathf.PI * 1.4f) + 1f) * 0.5f;
        statusDot.color = CafeUi.WithAlpha(CafeUi.Strawberry, Mathf.Lerp(0.3f, 1f, pulse));
    }

    private void AddMessage(string userName, string message, string avatarUrl)
    {
        GameObject row = new GameObject("Chat Message", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(CanvasGroup));
        row.transform.SetParent(content, false);
        Image background = row.GetComponent<Image>();
        background.color = new Color(0.34f, 0.24f, 0.18f, 0.9f);
        background.sprite = GetRoundedSprite();
        background.type = Image.Type.Sliced;
        LayoutElement rowLayout = row.GetComponent<LayoutElement>();
        rowLayout.minHeight = 86f;

        RectTransform avatarMask = CreateImage("Viewer Icon Mask", row.transform, Color.white);
        SetRect(avatarMask, new Vector2(12f, -14f), new Vector2(54f, 54f));
        avatarMask.GetComponent<Image>().sprite = GetCircleSprite();
        avatarMask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        avatarMask.GetComponent<Image>().color = CafeUi.Latte;
        Image avatar = CreateImage("Viewer Icon", avatarMask, CafeUi.Latte).GetComponent<Image>();
        // 画像が届くまでは肉球を表示する
        avatar.sprite = CafeUi.PawIcon();
        avatar.color = CafeUi.Mocha;
        Stretch(avatar.rectTransform, 0f);
        avatar.preserveAspect = false;

        Text name = CreateText("Viewer Name", row.transform, 21, FontStyle.Bold, TextAnchor.UpperLeft);
        SetRect(name.rectTransform, new Vector2(78f, -10f), new Vector2(290f, 28f));
        name.text = Escape(userName);
        name.color = CafeUi.Honey;

        Text body = CreateText("Message", row.transform, 22, FontStyle.Normal, TextAnchor.UpperLeft);
        SetRect(body.rectTransform, new Vector2(78f, -39f), new Vector2(292f, 40f));
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        body.verticalOverflow = VerticalWrapMode.Overflow;
        body.text = Escape(message);
        body.color = CafeUi.Cream;
        float lines = Mathf.Max(1f, Mathf.Ceil(body.preferredWidth / 292f));
        rowLayout.minHeight = Mathf.Max(86f, 62f + lines * 25f);

        // 新着コメントの右上に、肉球のスタンプがポンッと押される
        Image stamp = CreateImage("Paw Stamp", row.transform, CafeUi.WithAlpha(CafeUi.Caramel, 0.85f)).GetComponent<Image>();
        stamp.sprite = CafeUi.PawIcon();
        stamp.raycastTarget = false;
        RectTransform stampRect = stamp.rectTransform;
        stampRect.anchorMin = stampRect.anchorMax = new Vector2(1f, 1f);
        stampRect.pivot = new Vector2(0.5f, 0.5f);
        stampRect.anchoredPosition = new Vector2(-18f, -18f);
        stampRect.sizeDelta = new Vector2(22f, 22f);
        CafePop stampPop = stamp.gameObject.AddComponent<CafePop>();
        stampPop.delay = 0.25f;
        stampPop.spin = -35f;

        rows.Enqueue(row);
        while (rows.Count > MaxMessages)
        {
            GameObject expired = rows.Dequeue();
            if (expired != null) expired.SetActive(false);
            Destroy(expired);
        }
        if (!string.IsNullOrWhiteSpace(avatarUrl))
        {
            if (avatarCache.TryGetValue(avatarUrl, out Sprite cachedAvatar))
            {
                avatar.sprite = cachedAvatar;
                avatar.color = Color.white;
            }
            else if (activeAvatarRequests < MaxConcurrentAvatarRequests)
                StartCoroutine(LoadAvatar(avatarUrl, avatar));
        }
        StartCoroutine(AnimateMessageIn(row.GetComponent<RectTransform>(), row.GetComponent<CanvasGroup>(), background));
        if (scrollAnimation != null) StopCoroutine(scrollAnimation);
        scrollAnimation = StartCoroutine(ScrollToBottom());
    }

    private IEnumerator LoadAvatar(string url, Image target)
    {
        if (avatarCache.TryGetValue(url, out Sprite cached)) { if (target != null) { target.sprite = cached; target.color = Color.white; } yield break; }
        activeAvatarRequests++;
        try
        {
            using UnityWebRequest request = UnityWebRequestTexture.GetTexture(url);
            request.timeout = 8;
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success || target == null) yield break;
            Texture2D texture = DownloadHandlerTexture.GetContent(request);
            Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), Vector2.one * 0.5f, 100f);
            avatarCache[url] = sprite;
            target.sprite = sprite;
            target.color = Color.white;
        }
        finally
        {
            activeAvatarRequests = Mathf.Max(0, activeAvatarRequests - 1);
        }
    }

    private IEnumerator ScrollToBottom()
    {
        yield return null;
        Canvas.ForceUpdateCanvases();
        if (content.rect.height > scrollRect.viewport.rect.height + 1f && swipeClip != null)
            swipeAudioSource.PlayOneShot(swipeClip);
        float start = scrollRect.verticalNormalizedPosition;
        const float duration = 0.32f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
            scrollRect.verticalNormalizedPosition = Mathf.Lerp(start, 0f, t);
            yield return null;
        }
        scrollRect.verticalNormalizedPosition = 0f;
        scrollAnimation = null;
    }

    // 新着コメント：ぽよんと拡大しながらフェードイン → 枠がキャラメル色に光ってから通常色へ戻る。
    private static IEnumerator AnimateMessageIn(RectTransform row, CanvasGroup group, Image background)
    {
        Color normal = background != null ? background.color : Color.clear;
        Color flash = CafeUi.WithAlpha(CafeUi.Caramel, 0.95f);
        group.alpha = 0f;
        const float duration = 0.9f;
        float elapsed = 0f;
        while (elapsed < duration && row != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float enter = Mathf.Clamp01(t / 0.3f);
            float u = enter - 1f;
            float back = 1f + 2.4f * u * u * u + 1.4f * u * u;
            float scale = Mathf.Lerp(0.9f, 1f, back);
            row.localScale = new Vector3(scale, scale, 1f);
            group.alpha = Mathf.Clamp01(enter * 1.5f);
            if (background != null) background.color = Color.Lerp(flash, normal, t * t);
            yield return null;
        }
        if (row == null) yield break;
        row.localScale = Vector3.one;
        group.alpha = 1f;
        if (background != null) background.color = normal;
    }

    private static string Escape(string value) => (value ?? "").Replace("<", "＜").Replace(">", "＞");
    private static Text CreateText(string name, Transform parent, int size, FontStyle style, TextAnchor alignment)
    {
        Text text = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = CafeUi.UiFont();
        text.fontSize = size; text.fontStyle = style; text.alignment = alignment;
        text.color = Color.white; text.supportRichText = true;
        text.GetComponent<Outline>().effectColor = CafeUi.WithAlpha(CafeUi.EspressoDeep, 0.75f);
        return text;
    }
    private static RectTransform CreateImage(string name, Transform parent, Color color)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false); image.color = color; return image.rectTransform;
    }
    private static void SetRect(RectTransform rect, Vector2 topLeft, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f); rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = topLeft; rect.sizeDelta = size;
    }
    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset; rect.offsetMax = Vector2.one * -inset;
    }
    private static Sprite GetRoundedSprite() => CafeUi.Rounded(15);

    private static Sprite GetCircleSprite() => CafeUi.Circle();
}
