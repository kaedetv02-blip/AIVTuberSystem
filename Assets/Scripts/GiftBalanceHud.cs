using UnityEngine;
using UnityEngine.UI;

[DefaultExecutionOrder(260)]
public sealed class GiftBalanceHud : MonoBehaviour
{
    private const float Width = 760f;
    private RectTransform kuroeFill, ruruFill;
    private Text kuroeText, ruruText, totalText;
    private Canvas hudCanvas;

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
        CafeUi.Mark(gameObject);
        hudCanvas = gameObject.AddComponent<Canvas>();
        hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        hudCanvas.overrideSorting = true;
        hudCanvas.sortingOrder = 900;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f); // 9:16縦長配信
        scaler.matchWidthOrHeight = 0.5f;

        // クリーム色の紙にキャラメル色の縁。コードで描いた板を使う
        RectTransform panel = ImageRect("Gift Totals", transform, Color.white);
        // 9:16 縦長：ダンス中だけ表示し、そのとき TOPIC 札は隠れるので、TOPIC と同じ左上の位置・同じ幅（600）に置く。
        // 上端 0〜140 付近は TikTok の配信者名・視聴者数の表示と重なるので空けている。
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0f, 1f);
        panel.anchoredPosition = new Vector2(40f, -150f);
        panel.localScale = Vector3.one * (600f / Width);
        panel.sizeDelta = new Vector2(Width, 116f);
        panel.GetComponent<Image>().sprite = CafeUi.Panel(CafeUi.WithAlpha(CafeUi.Cream, 0.97f), CafeUi.Caramel, 22, 4f);
        panel.GetComponent<Image>().type = Image.Type.Sliced;
        Shadow panelShadow = panel.gameObject.AddComponent<Shadow>();
        panelShadow.effectColor = new Color(0.1f, 0.06f, 0.03f, 0.3f);
        panelShadow.effectDistance = new Vector2(0f, -6f);

        totalText = Label("Total", panel, 18, TextAnchor.MiddleCenter);
        totalText.color = CafeUi.Mocha;
        Place(totalText.rectTransform, new Vector2(210f, -1f), new Vector2(340f, 24f));

        CreatePortrait("Ruru Icon", panel, CafeUi.FromTexture(Resources.Load<Texture2D>("SubtitleIcons/KuroeSubtitleIcon")) ?? CafeUi.CharacterIcon(false), new Vector2(29f, -29f), CafeUi.Ruru);
        CreatePortrait("Kuroe Icon", panel, CafeUi.FromTexture(Resources.Load<Texture2D>("SubtitleIcons/RuruSubtitleIcon")) ?? CafeUi.CharacterIcon(true), new Vector2(673f, -29f), CafeUi.Kuroe);

        RectTransform track = ImageRect("Balance Bar", panel, CafeUi.Espresso);
        Place(track, new Vector2(110f, -43f), new Vector2(Width - 220f, 34f));
        track.GetComponent<Image>().sprite = RoundedSprite();
        track.GetComponent<Image>().type = Image.Type.Sliced;
        Outline trackOutline = track.gameObject.AddComponent<Outline>();
        trackOutline.effectColor = CafeUi.WithAlpha(CafeUi.Caramel, 0.6f);
        trackOutline.effectDistance = new Vector2(1f, -1f);
        Mask roundedMask = track.gameObject.AddComponent<Mask>();
        roundedMask.showMaskGraphic = true;

        ruruFill = ImageRect("Ruru Share", track, Color.white);
        Stretch(ruruFill);
        ruruFill.anchorMax = new Vector2(0.5f, 1f);
        ruruFill.gameObject.AddComponent<HorizontalUiGradient>().SetColors(
            new Color(0.52f, 0.38f, 0.82f), CafeUi.Ruru);
        kuroeFill = ImageRect("Kuroe Share", track, Color.white);
        Stretch(kuroeFill);
        kuroeFill.anchorMin = new Vector2(0.5f, 0f);
        kuroeFill.gameObject.AddComponent<HorizontalUiGradient>().SetColors(
            CafeUi.Kuroe, new Color(0.3f, 0.6f, 0.36f));

        Text versus = Label("Versus", panel, 17, TextAnchor.MiddleCenter);
        versus.text = "VS";
        versus.color = CafeUi.Honey;
        CafeSway versusSway = versus.gameObject.AddComponent<CafeSway>();
        versusSway.angle = 8f;
        versusSway.scale = 0.08f;
        versusSway.period = 1.6f;
        Place(versus.rectTransform, new Vector2(355f, -40f), new Vector2(50f, 38f));

        ruruText = Label("Ruru Total", panel, 20, TextAnchor.MiddleRight);
        ruruText.color = CafeUi.Cream;
        Place(ruruText.rectTransform, new Vector2(116f, -46f), new Vector2(245f, 27f));
        kuroeText = Label("Kuroe Total", panel, 20, TextAnchor.MiddleLeft);
        kuroeText.color = CafeUi.Cream;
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
        text.font = CafeUi.UiFont();
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.color = Color.white;
        text.raycastTarget = false;
        text.GetComponent<Outline>().effectColor = CafeUi.WithAlpha(CafeUi.EspressoDeep, 0.6f);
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

    private static void CreatePortrait(string name, Transform parent, Sprite icon, Vector2 position, Color borderColor)
    {
        RectTransform frame = ImageRect(name + " Frame", parent, borderColor);
        Place(frame, position, new Vector2(58f, 58f));
        CafeSway sway = frame.gameObject.AddComponent<CafeSway>();
        sway.angle = 5f;
        sway.period = 2.8f;
        sway.phase = name.StartsWith("Kuroe") ? 0.5f : 0f;
        frame.GetComponent<Image>().sprite = CircleSprite();

        RectTransform maskRect = ImageRect(name + " Mask", frame, Color.white);
        Stretch(maskRect);
        maskRect.offsetMin = new Vector2(4f, 4f);
        maskRect.offsetMax = new Vector2(-4f, -4f);
        maskRect.GetComponent<Image>().sprite = CircleSprite();
        Mask mask = maskRect.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = true;

        if (icon == null) return;
        Image portrait = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        portrait.transform.SetParent(maskRect, false);
        portrait.sprite = icon;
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

    private static Sprite RoundedSprite() => CafeUi.Rounded(16);

    private static Sprite CircleSprite() => CafeUi.Circle();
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
