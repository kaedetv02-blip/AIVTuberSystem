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
    private static Sprite roundedSprite;
    private static Sprite circleSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<StreamChatHud>() != null) return;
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
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        swipeClip = Resources.Load<AudioClip>("Audio/chat-swipe");
        swipeAudioSource = gameObject.AddComponent<AudioSource>();
        swipeAudioSource.playOnAwake = false;
        swipeAudioSource.spatialBlend = 0f;
        swipeAudioSource.volume = 0.7f;

        RectTransform panel = CreateImage("Live Chat Panel", transform, new Color(0.07f, 0.075f, 0.1f, 0.98f));
        panel.anchorMin = panel.anchorMax = new Vector2(1f, 0.5f);
        panel.pivot = new Vector2(1f, 0.5f);
        panel.anchoredPosition = new Vector2(-28f, 0f);
        panel.sizeDelta = new Vector2(500f, 920f);
        panel.GetComponent<Image>().sprite = GetRoundedSprite();
        panel.GetComponent<Image>().type = Image.Type.Sliced;
        panel.GetComponent<Image>().enabled = false;
        Shadow panelShadow = panel.gameObject.AddComponent<Shadow>();
        panelShadow.effectColor = new Color(0f, 0f, 0f, 0.62f);
        panelShadow.effectDistance = new Vector2(-10f, -12f);
        panelShadow.enabled = false;

        RawImage art = new GameObject("Cat Frame", typeof(RectTransform), typeof(RawImage)).GetComponent<RawImage>();
        art.transform.SetParent(panel, false);
        art.texture = Resources.Load<Texture2D>("StreamUI/CatChatBackdropV2");
        art.color = Color.white;
        Stretch(art.rectTransform, 0f);

        Text title = CreateText("Title", panel, 34, FontStyle.Bold, TextAnchor.MiddleCenter);
        SetRect(title.rectTransform, new Vector2(62f, -42f), new Vector2(376f, 52f));
        title.text = "配信チャット";

        Text status = CreateText("Status", panel, 19, FontStyle.Bold, TextAnchor.MiddleCenter);
        SetRect(status.rectTransform, new Vector2(62f, -104f), new Vector2(376f, 36f));
        status.text = "● コメント受付中　・　AIが返信";
        status.color = new Color(0.55f, 0.58f, 1f);

        RectTransform viewport = CreateImage("Chat Viewport", panel, Color.clear);
        SetRect(viewport, new Vector2(48f, -164f), new Vector2(404f, 680f));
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
    }

    private void AddMessage(string userName, string message, string avatarUrl)
    {
        GameObject row = new GameObject("Chat Message", typeof(RectTransform), typeof(Image), typeof(LayoutElement), typeof(CanvasGroup));
        row.transform.SetParent(content, false);
        Image background = row.GetComponent<Image>();
        background.color = new Color(0.12f, 0.125f, 0.16f, 0.78f);
        background.sprite = GetRoundedSprite();
        background.type = Image.Type.Sliced;
        LayoutElement rowLayout = row.GetComponent<LayoutElement>();
        rowLayout.minHeight = 86f;

        RectTransform avatarMask = CreateImage("Viewer Icon Mask", row.transform, Color.white);
        SetRect(avatarMask, new Vector2(12f, -14f), new Vector2(54f, 54f));
        avatarMask.GetComponent<Image>().sprite = GetCircleSprite();
        avatarMask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        Image avatar = CreateImage("Viewer Icon", avatarMask, new Color(0.345f, 0.396f, 0.949f, 1f)).GetComponent<Image>();
        Stretch(avatar.rectTransform, 0f);
        avatar.preserveAspect = false;

        Text name = CreateText("Viewer Name", row.transform, 21, FontStyle.Bold, TextAnchor.UpperLeft);
        SetRect(name.rectTransform, new Vector2(78f, -10f), new Vector2(290f, 28f));
        name.text = Escape(userName);
        name.color = new Color(0.7f, 0.72f, 1f);

        Text body = CreateText("Message", row.transform, 22, FontStyle.Normal, TextAnchor.UpperLeft);
        SetRect(body.rectTransform, new Vector2(78f, -39f), new Vector2(292f, 40f));
        body.horizontalOverflow = HorizontalWrapMode.Wrap;
        body.verticalOverflow = VerticalWrapMode.Overflow;
        body.text = Escape(message);
        float lines = Mathf.Max(1f, Mathf.Ceil(body.preferredWidth / 292f));
        rowLayout.minHeight = Mathf.Max(86f, 62f + lines * 25f);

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
                avatar.sprite = cachedAvatar;
            else if (activeAvatarRequests < MaxConcurrentAvatarRequests)
                StartCoroutine(LoadAvatar(avatarUrl, avatar));
        }
        StartCoroutine(AnimateMessageIn(row.GetComponent<RectTransform>(), row.GetComponent<CanvasGroup>()));
        if (scrollAnimation != null) StopCoroutine(scrollAnimation);
        scrollAnimation = StartCoroutine(ScrollToBottom());
    }

    private IEnumerator LoadAvatar(string url, Image target)
    {
        if (avatarCache.TryGetValue(url, out Sprite cached)) { if (target != null) target.sprite = cached; yield break; }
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

    private static IEnumerator AnimateMessageIn(RectTransform row, CanvasGroup group)
    {
        group.alpha = 0f;
        const float duration = 0.24f;
        float elapsed = 0f;
        while (elapsed < duration && row != null)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / duration), 3f);
            group.alpha = t;
            yield return null;
        }
        if (row != null) group.alpha = 1f;
    }

    private static string Escape(string value) => (value ?? "").Replace("<", "＜").Replace(">", "＞");
    private static Text CreateText(string name, Transform parent, int size, FontStyle style, TextAnchor alignment)
    {
        Text text = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = RetroGameFontRuntime.LegacyFont ??
            Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Arial" }, size);
        text.fontSize = size; text.fontStyle = style; text.alignment = alignment;
        text.color = Color.white; text.supportRichText = true;
        text.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.7f);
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
    private static Sprite GetRoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;
        const int size = 64; const float radius = 15f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x - 31.5f) - (31.5f - radius));
            float dy = Mathf.Max(0f, Mathf.Abs(y - 31.5f) - (31.5f - radius));
            pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f));
        }
        texture.SetPixels(pixels); texture.Apply();
        roundedSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, Vector4.one * radius);
        return roundedSprite;
    }

    private static Sprite GetCircleSprite()
    {
        if (circleSprite != null) return circleSprite;
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        Vector2 center = new Vector2(31.5f, 31.5f);
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float alpha = Mathf.Clamp01(32f - Vector2.Distance(new Vector2(x, y), center));
            pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
        }
        texture.SetPixels(pixels); texture.Apply();
        circleSprite = Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.one * 0.5f, 100f);
        return circleSprite;
    }
}
