using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(260)]
public sealed class GiftBalanceHud : MonoBehaviour
{
    private const float Width = 760f;
    private RectTransform kuroeFill, ruruFill;
    private Text kuroeText, ruruText, totalText;
    private Canvas hudCanvas;
    private static Sprite roundedSprite, circleSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<GiftBalanceHud>() != null) return;
        DontDestroyOnLoad(new GameObject("Gift Balance HUD").AddComponent<GiftBalanceHud>());
    }

    private void OnEnable() => AIManager.OnGiftTotalsChanged += OnTotalsChanged;
    private void OnDisable() => AIManager.OnGiftTotalsChanged -= OnTotalsChanged;

    private void Awake()
    {
        hudCanvas = gameObject.AddComponent<Canvas>();
        hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        hudCanvas.overrideSorting = true;
        hudCanvas.sortingOrder = 900;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);

        RectTransform panel = ImageRect("Gift Totals", transform, new Color(0.035f, 0.045f, 0.075f, 0.96f));
        panel.anchorMin = panel.anchorMax = new Vector2(0.5f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        // 右側のチャット欄を除いた、キャラクター表示領域の中央に合わせる。
        panel.anchoredPosition = new Vector2(-320f, -20f);
        panel.sizeDelta = new Vector2(Width, 116f);
        panel.GetComponent<Image>().sprite = RoundedSprite();
        panel.GetComponent<Image>().type = Image.Type.Sliced;
        Outline panelOutline = panel.gameObject.AddComponent<Outline>();
        panelOutline.effectColor = new Color(0.48f, 0.55f, 0.95f, 0.72f);
        panelOutline.effectDistance = new Vector2(2f, -2f);

        totalText = Label("Total", panel, 18, TextAnchor.MiddleCenter);
        totalText.color = new Color(0.86f, 0.89f, 1f);
        Place(totalText.rectTransform, new Vector2(210f, -1f), new Vector2(340f, 24f));

        CreatePortrait("Ruru Icon", panel, Resources.Load<Texture2D>("SubtitleIcons/KuroeSubtitleIcon"), new Vector2(29f, -29f), new Color(1f, 0.25f, 0.65f));
        CreatePortrait("Kuroe Icon", panel, Resources.Load<Texture2D>("SubtitleIcons/RuruSubtitleIcon"), new Vector2(673f, -29f), new Color(0.12f, 0.78f, 1f));

        RectTransform track = ImageRect("Balance Bar", panel, new Color(0.015f, 0.02f, 0.035f, 1f));
        Place(track, new Vector2(110f, -43f), new Vector2(Width - 220f, 34f));
        track.GetComponent<Image>().sprite = RoundedSprite();
        track.GetComponent<Image>().type = Image.Type.Sliced;
        Outline trackOutline = track.gameObject.AddComponent<Outline>();
        trackOutline.effectColor = new Color(0.7f, 0.75f, 1f, 0.38f);
        trackOutline.effectDistance = new Vector2(1f, -1f);
        Mask roundedMask = track.gameObject.AddComponent<Mask>();
        roundedMask.showMaskGraphic = true;

        ruruFill = ImageRect("Ruru Share", track, Color.white);
        Stretch(ruruFill);
        ruruFill.anchorMax = new Vector2(0.5f, 1f);
        ruruFill.gameObject.AddComponent<HorizontalUiGradient>().SetColors(
            new Color(0.72f, 0.08f, 0.48f), new Color(1f, 0.42f, 0.76f));
        kuroeFill = ImageRect("Kuroe Share", track, Color.white);
        Stretch(kuroeFill);
        kuroeFill.anchorMin = new Vector2(0.5f, 0f);
        kuroeFill.gameObject.AddComponent<HorizontalUiGradient>().SetColors(
            new Color(0.34f, 0.9f, 1f), new Color(0.05f, 0.38f, 0.94f));

        Text versus = Label("Versus", panel, 17, TextAnchor.MiddleCenter);
        versus.text = "VS";
        versus.color = new Color(1f, 0.91f, 0.48f);
        Place(versus.rectTransform, new Vector2(355f, -40f), new Vector2(50f, 38f));

        ruruText = Label("Ruru Total", panel, 20, TextAnchor.MiddleRight);
        ruruText.color = new Color(1f, 0.52f, 0.78f);
        Place(ruruText.rectTransform, new Vector2(116f, -46f), new Vector2(245f, 27f));
        kuroeText = Label("Kuroe Total", panel, 20, TextAnchor.MiddleLeft);
        kuroeText.color = new Color(0.42f, 0.87f, 1f);
        Place(kuroeText.rectTransform, new Vector2(399f, -46f), new Vector2(245f, 27f));

        AIManager manager = AIManager.Instance ?? FindFirstObjectByType<AIManager>();
        SetTotals(manager != null ? manager.kuroeCoinCount : 0, manager != null ? manager.ruruCoinCount : 0);
        hudCanvas.enabled = false;
    }

    private void Update()
    {
        AIManager manager = AIManager.Instance;
        bool dancing = manager != null &&
            ((manager.kuroeAnim != null && manager.kuroeAnim.GetBool("IsDancing")) ||
             (manager.ruruAnim != null && manager.ruruAnim.GetBool("IsDancing")));
        if (hudCanvas.enabled != dancing) hudCanvas.enabled = dancing;
    }

    private void OnTotalsChanged(int kuroe, int ruru, bool kuroeTarget, bool ruruTarget)
    {
        SetTotals(kuroe, ruru);
    }

    private float displayedRuruShare = 0.5f;
    private float targetRuruShare = 0.5f;

    // 割合バーを瞬間移動させず、なめらかに伸び縮みさせる。
    private void LateUpdate()
    {
        if (ruruFill == null || kuroeFill == null || Mathf.Approximately(displayedRuruShare, targetRuruShare)) return;
        displayedRuruShare = Mathf.MoveTowards(
            Mathf.Lerp(displayedRuruShare, targetRuruShare, 1f - Mathf.Exp(-6f * Time.unscaledDeltaTime)),
            targetRuruShare, 0.002f);
        ruruFill.anchorMax = new Vector2(displayedRuruShare, 1f);
        kuroeFill.anchorMin = new Vector2(displayedRuruShare, 0f);
    }

    private void SetTotals(int kuroe, int ruru)
    {
        long total = (long)Mathf.Max(0, kuroe) + Mathf.Max(0, ruru);
        float ruruShare = total > 0 ? (float)ruru / total : 0.5f;
        targetRuruShare = ruruShare;
        int ruruPercent = Mathf.RoundToInt(ruruShare * 100f);
        ruruText.text = $"ルル  {ruru:N0}  ({ruruPercent}%)";
        kuroeText.text = $"クロエ  {kuroe:N0}  ({100 - ruruPercent}%)";
        totalText.text = $"ギフト累計  {total:N0} コイン";
    }

    private static Text Label(string name, Transform parent, int size, TextAnchor alignment)
    {
        Text text = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = RetroGameFontRuntime.LegacyFont ??
            Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic", "Meiryo", "Arial" }, size);
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.color = Color.white;
        text.raycastTarget = false;
        text.GetComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
        return text;
    }

    private static RectTransform ImageRect(string name, Transform parent, Color color)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
    }

    private static void CreatePortrait(string name, Transform parent, Texture2D texture, Vector2 position, Color borderColor)
    {
        RectTransform frame = ImageRect(name + " Frame", parent, borderColor);
        Place(frame, position, new Vector2(58f, 58f));
        frame.GetComponent<Image>().sprite = CircleSprite();

        RectTransform maskRect = ImageRect(name + " Mask", frame, Color.white);
        Stretch(maskRect);
        maskRect.offsetMin = new Vector2(4f, 4f);
        maskRect.offsetMax = new Vector2(-4f, -4f);
        maskRect.GetComponent<Image>().sprite = CircleSprite();
        Mask mask = maskRect.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = true;

        if (texture == null) return;
        Image portrait = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        portrait.transform.SetParent(maskRect, false);
        portrait.sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), Vector2.one * 0.5f, 100f);
        portrait.preserveAspect = false;
        portrait.raycastTarget = false;
        Stretch(portrait.rectTransform);
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static Sprite RoundedSprite()
    {
        if (roundedSprite != null) return roundedSprite;
        const int size = 64;
        const float radius = 16f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(0f, Mathf.Abs(x - 31.5f) - (31.5f - radius));
            float dy = Mathf.Max(0f, Mathf.Abs(y - 31.5f) - (31.5f - radius));
            float alpha = Mathf.Clamp01(radius - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
            pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
        }
        texture.SetPixels(pixels);
        texture.Apply();
        roundedSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, 100f, 0, SpriteMeshType.FullRect, Vector4.one * radius);
        return roundedSprite;
    }

    private static Sprite CircleSprite()
    {
        if (circleSprite != null) return circleSprite;
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++)
        {
            float distance = Vector2.Distance(new Vector2(x, y), new Vector2(31.5f, 31.5f));
            pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(32f - distance));
        }
        texture.SetPixels(pixels);
        texture.Apply();
        circleSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), Vector2.one * 0.5f, 100f);
        return circleSprite;
    }

}

internal sealed class HorizontalUiGradient : BaseMeshEffect
{
    private Color left = Color.white;
    private Color right = Color.white;

    public void SetColors(Color leftColor, Color rightColor)
    {
        left = leftColor;
        right = rightColor;
        if (graphic != null) graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper helper)
    {
        if (!IsActive() || helper.currentVertCount == 0) return;
        UIVertex vertex = default;
        float minX = float.MaxValue, maxX = float.MinValue;
        for (int i = 0; i < helper.currentVertCount; i++)
        {
            helper.PopulateUIVertex(ref vertex, i);
            minX = Mathf.Min(minX, vertex.position.x);
            maxX = Mathf.Max(maxX, vertex.position.x);
        }
        float width = Mathf.Max(0.001f, maxX - minX);
        for (int i = 0; i < helper.currentVertCount; i++)
        {
            helper.PopulateUIVertex(ref vertex, i);
            vertex.color = Color.Lerp(left, right, (vertex.position.x - minX) / width);
            helper.SetUIVertex(vertex, i);
        }
    }
}
