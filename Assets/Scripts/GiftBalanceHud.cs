using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ダンス中に左上へ出す「ギフト累計」バー。
/// ルル（左）とクロエ（右）の累計コインを割合バーで見せ、ギフトが届くたびに
/// 数字のカウントアップ・アイコンの弾み・「+N」の浮き上がり・キラキラなどで知らせる。
/// </summary>
[DefaultExecutionOrder(260)]
public sealed class GiftBalanceHud : MonoBehaviour
{
    // 9:16（1080x1920）基準の大きさ。右上の時計・ギフト案内（x≒820〜）と重ならない幅にしている。
    private const float Width = 750f;
    private const float Height = 196f;
    private const float PortraitSize = 92f;
    private const float TrackX = 112f;
    private const float TrackY = -78f;
    private const float TrackHeight = 46f;
    private static float TrackWidth => Width - TrackX * 2f;

    private Canvas hudCanvas;
    private CanvasGroup group;
    private RectTransform panel;
    private RectTransform track, kuroeFill, ruruFill, kuroeFlash, ruruFlash, shine, versusBadge;
    private RectTransform kuroePortrait, ruruPortrait, kuroeGlow, ruruGlow, leadBadge;
    private Text kuroeValue, ruruValue, totalText;
    private Image kuroeFlashImage, ruruFlashImage, kuroeGlowImage, ruruGlowImage;

    private float displayedRuruShare = 0.5f, targetRuruShare = 0.5f;
    private float shownKuroe, shownRuru, shownTotal;
    private int targetKuroe, targetRuru;
    private float kuroePunch, ruruPunch, totalPunch, kuroeFlashT, ruruFlashT;
    private int leader; // -1 ルル, 0 同点, 1 クロエ
    private float leadChangedAt = -10f;
    private float visibility; // 0〜1（出入りのアニメーション）
    private bool wantVisible;
    private float shownSince;
    private float nextShine;
    private bool initialized;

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

        // ダンス中だけ表示し、そのとき TOPIC 札は隠れるので左上に置く。
        // 上端 0〜140 付近は TikTok の配信者名・視聴者数の表示と重なるので空けている。
        panel = ImageRect("Gift Totals", transform, Color.white);
        panel.anchorMin = panel.anchorMax = new Vector2(0f, 1f);
        panel.pivot = new Vector2(0.5f, 1f);
        panel.anchoredPosition = new Vector2(40f + Width * 0.5f, -150f);
        panel.sizeDelta = new Vector2(Width, Height);
        Image panelImage = panel.GetComponent<Image>();
        panelImage.sprite = CafeUi.Panel(CafeUi.WithAlpha(CafeUi.Cream, 0.97f), CafeUi.Caramel, 26, 5f);
        panelImage.type = Image.Type.Sliced;
        Shadow panelShadow = panel.gameObject.AddComponent<Shadow>();
        panelShadow.effectColor = new Color(0.1f, 0.06f, 0.03f, 0.35f);
        panelShadow.effectDistance = new Vector2(0f, -8f);
        group = panel.gameObject.AddComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        // 見出し：ギフト箱アイコン ＋ 「ギフト累計 ○○ コイン」
        RectTransform header = ImageRect("Header", panel, CafeUi.WithAlpha(CafeUi.Latte, 0.55f));
        Place(header, new Vector2(Width * 0.5f - 230f, -10f), new Vector2(460f, 46f));
        header.GetComponent<Image>().sprite = CafeUi.Rounded(20);
        header.GetComponent<Image>().type = Image.Type.Sliced;
        Image giftIcon = ImageRect("Gift Icon", header, Color.white).GetComponent<Image>();
        giftIcon.sprite = CafeUi.GiftBoxIcon();
        giftIcon.preserveAspect = true;
        Place(giftIcon.rectTransform, new Vector2(14f, -5f), new Vector2(36f, 36f));
        CafeSway giftSway = giftIcon.gameObject.AddComponent<CafeSway>();
        giftSway.angle = 10f;
        giftSway.scale = 0.06f;
        giftSway.period = 2.2f;
        totalText = Label("Total", header, 28, TextAnchor.MiddleCenter);
        totalText.color = CafeUi.Mocha;
        totalText.GetComponent<Outline>().effectColor = CafeUi.WithAlpha(Color.white, 0.6f);
        Place(totalText.rectTransform, new Vector2(40f, -1f), new Vector2(410f, 46f));
        CenterPivot(totalText.rectTransform);

        // 両端の顔アイコン（リードしている方は後ろが光る）
        ruruGlow = GlowRing("Ruru Glow", panel, CafeUi.Ruru, new Vector2(TrackX * 0.5f, TrackY - TrackHeight * 0.5f), out ruruGlowImage);
        kuroeGlow = GlowRing("Kuroe Glow", panel, CafeUi.Kuroe, new Vector2(Width - TrackX * 0.5f, TrackY - TrackHeight * 0.5f), out kuroeGlowImage);
        ruruPortrait = CreatePortrait("Ruru Icon", panel, CafeUi.FromTexture(Resources.Load<Texture2D>("SubtitleIcons/KuroeSubtitleIcon")) ?? CafeUi.CharacterIcon(false),
            new Vector2(TrackX * 0.5f, TrackY - TrackHeight * 0.5f), CafeUi.Ruru);
        kuroePortrait = CreatePortrait("Kuroe Icon", panel, CafeUi.FromTexture(Resources.Load<Texture2D>("SubtitleIcons/RuruSubtitleIcon")) ?? CafeUi.CharacterIcon(true),
            new Vector2(Width - TrackX * 0.5f, TrackY - TrackHeight * 0.5f), CafeUi.Kuroe);

        // 割合バー
        track = ImageRect("Balance Bar", panel, CafeUi.Espresso);
        Place(track, new Vector2(TrackX, TrackY), new Vector2(TrackWidth, TrackHeight));
        track.GetComponent<Image>().sprite = CafeUi.Rounded(22);
        track.GetComponent<Image>().type = Image.Type.Sliced;
        Outline trackOutline = track.gameObject.AddComponent<Outline>();
        trackOutline.effectColor = CafeUi.WithAlpha(CafeUi.Caramel, 0.7f);
        trackOutline.effectDistance = new Vector2(2f, -2f);
        Mask roundedMask = track.gameObject.AddComponent<Mask>();
        roundedMask.showMaskGraphic = true;

        ruruFill = ImageRect("Ruru Share", track, Color.white);
        Stretch(ruruFill);
        ruruFill.anchorMax = new Vector2(0.5f, 1f);
        ruruFill.gameObject.AddComponent<HorizontalUiGradient>().SetColors(new Color(0.52f, 0.38f, 0.82f), CafeUi.Ruru);
        kuroeFill = ImageRect("Kuroe Share", track, Color.white);
        Stretch(kuroeFill);
        kuroeFill.anchorMin = new Vector2(0.5f, 0f);
        kuroeFill.gameObject.AddComponent<HorizontalUiGradient>().SetColors(CafeUi.Kuroe, new Color(0.3f, 0.6f, 0.36f));

        // 上半分のつや（バーをぷっくり見せる）
        RectTransform gloss = ImageRect("Gloss", track, new Color(1f, 1f, 1f, 0.18f));
        Stretch(gloss);
        gloss.anchorMin = new Vector2(0f, 0.55f);
        gloss.offsetMin = new Vector2(10f, 0f);
        gloss.offsetMax = new Vector2(-10f, -4f);
        gloss.GetComponent<Image>().sprite = CafeUi.Rounded(10);
        gloss.GetComponent<Image>().type = Image.Type.Sliced;

        // ギフトが届いた側だけ白く光らせる
        ruruFlash = ImageRect("Ruru Flash", ruruFill, new Color(1f, 1f, 1f, 0f));
        Stretch(ruruFlash);
        ruruFlashImage = ruruFlash.GetComponent<Image>();
        kuroeFlash = ImageRect("Kuroe Flash", kuroeFill, new Color(1f, 1f, 1f, 0f));
        Stretch(kuroeFlash);
        kuroeFlashImage = kuroeFlash.GetComponent<Image>();

        // ときどきバーの上をすべる光
        shine = ImageRect("Shine", track, Color.white);
        shine.GetComponent<Image>().sprite = ShineSprite();
        shine.anchorMin = shine.anchorMax = new Vector2(0f, 0.5f);
        shine.pivot = new Vector2(0.5f, 0.5f);
        shine.sizeDelta = new Vector2(70f, TrackHeight * 2.2f);
        shine.localRotation = Quaternion.Euler(0f, 0f, -22f);
        shine.anchoredPosition = new Vector2(-200f, 0f);

        // 境目に乗る VS バッジ（割合に合わせて左右へ動く）
        versusBadge = ImageRect("Versus Badge", panel, CafeUi.Honey);
        Place(versusBadge, Vector2.zero, new Vector2(66f, 66f));
        versusBadge.pivot = new Vector2(0.5f, 0.5f);
        versusBadge.GetComponent<Image>().sprite = CafeUi.Circle();
        Outline badgeOutline = versusBadge.gameObject.AddComponent<Outline>();
        badgeOutline.effectColor = CafeUi.Espresso;
        badgeOutline.effectDistance = new Vector2(3f, -3f);
        Text versus = Label("Versus", versusBadge, 26, TextAnchor.MiddleCenter);
        versus.text = "VS";
        versus.color = CafeUi.Espresso;
        versus.GetComponent<Outline>().effectColor = CafeUi.WithAlpha(Color.white, 0.5f);
        Stretch(versus.rectTransform);
        CafeSway versusSway = versus.gameObject.AddComponent<CafeSway>();
        versusSway.angle = 8f;
        versusSway.scale = 0.08f;
        versusSway.period = 1.6f;

        // バーの下：名前・コイン数・割合（1 行にまとめて読みやすく）
        ruruValue = Label("Ruru Total", panel, 36, TextAnchor.MiddleLeft);
        ruruValue.supportRichText = true;
        ruruValue.color = CafeUi.CharacterInk(false);
        ruruValue.GetComponent<Outline>().effectColor = CafeUi.WithAlpha(Color.white, 0.75f);
        Place(ruruValue.rectTransform, new Vector2(TrackX - 6f, -128f), new Vector2(270f, 52f));
        ruruValue.rectTransform.pivot = new Vector2(0f, 0.5f);
        ruruValue.rectTransform.anchoredPosition += new Vector2(0f, -26f);

        kuroeValue = Label("Kuroe Total", panel, 36, TextAnchor.MiddleRight);
        kuroeValue.supportRichText = true;
        kuroeValue.color = CafeUi.CharacterInk(true);
        kuroeValue.GetComponent<Outline>().effectColor = CafeUi.WithAlpha(Color.white, 0.75f);
        Place(kuroeValue.rectTransform, new Vector2(Width - TrackX - 264f, -128f), new Vector2(270f, 52f));
        kuroeValue.rectTransform.pivot = new Vector2(1f, 0.5f);
        kuroeValue.rectTransform.anchoredPosition += new Vector2(270f, -26f);

        // リードしている側のアイコンの上に乗る札
        leadBadge = ImageRect("Lead Badge", panel, CafeUi.Strawberry);
        leadBadge.anchorMin = leadBadge.anchorMax = new Vector2(0f, 1f);
        leadBadge.pivot = new Vector2(0.5f, 0.5f);
        leadBadge.sizeDelta = new Vector2(92f, 32f);
        leadBadge.GetComponent<Image>().sprite = CafeUi.Rounded(14);
        leadBadge.GetComponent<Image>().type = Image.Type.Sliced;
        Text leadText = Label("Lead Text", leadBadge, 20, TextAnchor.MiddleCenter);
        leadText.text = "リード!";
        leadText.color = Color.white;
        Stretch(leadText.rectTransform);
        leadBadge.gameObject.SetActive(false);

        AIManager manager = AIManager.Instance ?? FindFirstObjectByType<AIManager>();
        int k = manager != null ? manager.kuroeCoinCount : 0;
        int r = manager != null ? manager.ruruCoinCount : 0;
        SetTargets(k, r);
        shownKuroe = targetKuroe;
        shownRuru = targetRuru;
        shownTotal = targetKuroe + (float)targetRuru;
        displayedRuruShare = targetRuruShare;
        leader = LeaderOf(targetKuroe, targetRuru);
        initialized = true;
        RefreshTexts();
        ApplyShare();
        visibility = 0f;
        group.alpha = 0f;
        hudCanvas.enabled = false;
    }

    private void Update()
    {
        AIManager manager = AIManager.Instance;
        bool dancing = manager != null &&
            ((manager.kuroeAnim != null && manager.kuroeAnim.GetBool("IsDancing")) ||
             (manager.ruruAnim != null && manager.ruruAnim.GetBool("IsDancing")));
        if (dancing && !wantVisible) shownSince = Time.unscaledTime;
        wantVisible = dancing;

        float dt = Time.unscaledDeltaTime;
        // 出るときは少し時間をかけて弾ませ、消えるときは素早く。
        visibility = Mathf.MoveTowards(visibility, wantVisible ? 1f : 0f, dt / (wantVisible ? 0.5f : 0.3f));
        bool shouldRender = visibility > 0.001f;
        if (hudCanvas.enabled != shouldRender) hudCanvas.enabled = shouldRender;
        if (!shouldRender) return;

        AnimateEntrance();
        AnimateNumbers(dt);
        AnimateHits(dt);
        AnimateShine();
        AnimateLeader();
    }

    private void AnimateEntrance()
    {
        float t = visibility;
        float eased = wantVisible ? BackOut(t) : t * t;
        group.alpha = Mathf.Clamp01(t * 1.6f);
        panel.anchoredPosition = new Vector2(40f + Width * 0.5f, -150f + (1f - eased) * 90f);
        float s = Mathf.LerpUnclamped(0.85f, 1f, eased);
        panel.localScale = new Vector3(s, s, 1f);
    }

    private void AnimateNumbers(float dt)
    {
        float k = 1f - Mathf.Exp(-7f * dt);
        shownKuroe = Approach(shownKuroe, targetKuroe, k);
        shownRuru = Approach(shownRuru, targetRuru, k);
        shownTotal = Approach(shownTotal, targetKuroe + (float)targetRuru, k);
        displayedRuruShare = Mathf.MoveTowards(Mathf.Lerp(displayedRuruShare, targetRuruShare, 1f - Mathf.Exp(-5f * dt)), targetRuruShare, 0.002f);
        RefreshTexts();
        ApplyShare();
    }

    private void AnimateHits(float dt)
    {
        ruruPunch = Mathf.MoveTowards(ruruPunch, 0f, dt * 2.2f);
        kuroePunch = Mathf.MoveTowards(kuroePunch, 0f, dt * 2.2f);
        totalPunch = Mathf.MoveTowards(totalPunch, 0f, dt * 2.5f);
        ruruFlashT = Mathf.MoveTowards(ruruFlashT, 0f, dt * 1.8f);
        kuroeFlashT = Mathf.MoveTowards(kuroeFlashT, 0f, dt * 1.8f);

        SetPunch(ruruPortrait, ruruPunch, 0.35f);
        SetPunch(kuroePortrait, kuroePunch, 0.35f);
        SetPunch(ruruValue.rectTransform, ruruPunch, 0.3f);
        SetPunch(kuroeValue.rectTransform, kuroePunch, 0.3f);
        SetPunch(totalText.rectTransform, totalPunch, 0.18f);
        ruruFlashImage.color = new Color(1f, 1f, 1f, 0.6f * ruruFlashT * ruruFlashT);
        kuroeFlashImage.color = new Color(1f, 1f, 1f, 0.6f * kuroeFlashT * kuroeFlashT);
    }

    private void AnimateShine()
    {
        if (Time.unscaledTime >= nextShine)
            nextShine = Time.unscaledTime + 3.2f;
        float phase = 1f - (nextShine - Time.unscaledTime) / 3.2f; // 0→1
        float sweep = Mathf.Clamp01(phase / 0.35f);
        shine.anchoredPosition = new Vector2(Mathf.Lerp(-80f, TrackWidth + 80f, sweep * sweep * (3f - 2f * sweep)), 0f);
        shine.GetComponent<Image>().color = new Color(1f, 1f, 1f, sweep < 1f ? 0.55f : 0f);
    }

    private void AnimateLeader()
    {
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3.4f);
        float ruruLead = leader < 0 ? 1f : 0f;
        float kuroeLead = leader > 0 ? 1f : 0f;
        ruruGlowImage.color = CafeUi.WithAlpha(CafeUi.Ruru, (0.25f + 0.45f * pulse) * ruruLead + 0.6f * ruruPunch);
        kuroeGlowImage.color = CafeUi.WithAlpha(CafeUi.Kuroe, (0.25f + 0.45f * pulse) * kuroeLead + 0.6f * kuroePunch);
        float glowScale = 1.05f + 0.12f * pulse;
        ruruGlow.localScale = Vector3.one * (glowScale + ruruPunch * 0.5f);
        kuroeGlow.localScale = Vector3.one * (glowScale + kuroePunch * 0.5f);

        bool show = leader != 0;
        if (leadBadge.gameObject.activeSelf != show) leadBadge.gameObject.SetActive(show);
        if (!show) return;
        Vector2 basePos = leader < 0 ? ruruPortrait.anchoredPosition : kuroePortrait.anchoredPosition;
        float since = Time.unscaledTime - leadChangedAt;
        float pop = since < 0.5f ? BackOut(Mathf.Clamp01(since / 0.5f)) : 1f;
        float bob = Mathf.Sin(Time.unscaledTime * 4f) * 3f;
        leadBadge.anchoredPosition = basePos + new Vector2(0f, PortraitSize * 0.5f + 6f + bob);
        leadBadge.localScale = Vector3.one * pop;
        leadBadge.localRotation = Quaternion.Euler(0f, 0f, (leader < 0 ? 8f : -8f) + Mathf.Sin(Time.unscaledTime * 2.3f) * 4f);
        leadBadge.GetComponent<Image>().color = leader < 0 ? CafeUi.CharacterInk(false) : CafeUi.CharacterInk(true);
    }

    private void OnTotalsChanged(int kuroe, int ruru, bool kuroeTarget, bool ruruTarget)
    {
        int addedKuroe = Mathf.Max(0, kuroe - targetKuroe);
        int addedRuru = Mathf.Max(0, ruru - targetRuru);
        SetTargets(kuroe, ruru);
        if (!initialized) return;

        if (ruruTarget && addedRuru > 0) Hit(false, addedRuru);
        if (kuroeTarget && addedKuroe > 0) Hit(true, addedKuroe);
        totalPunch = 1f;

        int newLeader = LeaderOf(kuroe, ruru);
        if (newLeader != leader)
        {
            leader = newLeader;
            leadChangedAt = Time.unscaledTime;
            if (newLeader != 0 && hudCanvas.enabled)
                CafeUi.Burst(newLeader < 0 ? ruruPortrait : kuroePortrait, CafeUi.SparkleIcon(), CafeUi.Honey, 10, 30f, 170f);
        }
    }

    private void Hit(bool kuroe, int added)
    {
        if (kuroe) { kuroePunch = 1f; kuroeFlashT = 1f; }
        else { ruruPunch = 1f; ruruFlashT = 1f; }
        if (!hudCanvas.enabled) return;

        RectTransform portrait = kuroe ? kuroePortrait : ruruPortrait;
        Color color = CafeUi.Character(kuroe);
        CafeUi.Burst(portrait, CafeUi.SparkleIcon(), CafeUi.CharacterLight(kuroe), Mathf.Clamp(4 + added / 50, 5, 14), 28f, 150f);
        CafeUi.Burst(portrait, CafeUi.HeartIcon(), color, 4, 24f, 120f);
        SpawnRing(portrait, color);
        SpawnPlus(kuroe, added);
    }

    private void SpawnPlus(bool kuroe, int added)
    {
        Text plus = Label("Plus", panel, 34, kuroe ? TextAnchor.MiddleRight : TextAnchor.MiddleLeft);
        plus.text = $"+{added:N0}";
        plus.color = CafeUi.Honey;
        plus.GetComponent<Outline>().effectColor = CafeUi.Espresso;
        plus.GetComponent<Outline>().effectDistance = new Vector2(2f, -2f);
        RectTransform value = kuroe ? kuroeValue.rectTransform : ruruValue.rectTransform;
        RectTransform rect = plus.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(kuroe ? 1f : 0f, 0.5f);
        rect.sizeDelta = new Vector2(220f, 44f);
        float x = kuroe ? value.anchoredPosition.x + value.sizeDelta.x * (1f - value.pivot.x) - 4f
                        : value.anchoredPosition.x - value.sizeDelta.x * value.pivot.x + 4f;
        rect.anchoredPosition = new Vector2(x + (kuroe ? -60f : 60f), value.anchoredPosition.y + 30f);
        plus.gameObject.AddComponent<GiftHudFloatText>().Play(64f, 1.3f);
    }

    private void SpawnRing(RectTransform portrait, Color color)
    {
        Image ring = new GameObject("Hit Ring", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        ring.transform.SetParent(portrait.parent, false);
        ring.transform.SetSiblingIndex(portrait.GetSiblingIndex());
        ring.sprite = RingSprite();
        ring.color = color;
        ring.raycastTarget = false;
        RectTransform rect = ring.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition = portrait.anchoredPosition;
        rect.sizeDelta = Vector2.one * PortraitSize;
        ring.gameObject.AddComponent<GiftHudRing>().Play(2.1f, 0.6f);
    }

    private void SetTargets(int kuroe, int ruru)
    {
        targetKuroe = Mathf.Max(0, kuroe);
        targetRuru = Mathf.Max(0, ruru);
        long total = (long)targetKuroe + targetRuru;
        targetRuruShare = total > 0 ? (float)targetRuru / total : 0.5f;
    }

    private void RefreshTexts()
    {
        if (ruruValue == null) return;
        long total = (long)Mathf.Round(shownTotal);
        float shareNow = displayedRuruShare;
        int ruruPct = Mathf.RoundToInt(shareNow * 100f);
        ruruValue.text = $"<size=26>ルル</size> {Mathf.RoundToInt(shownRuru):N0} <size=24><color=#8a6a52>{ruruPct}%</color></size>";
        kuroeValue.text = $"<size=24><color=#8a6a52>{100 - ruruPct}%</color></size> {Mathf.RoundToInt(shownKuroe):N0} <size=26>クロエ</size>";
        totalText.text = $"ギフト累計  {total:N0} コイン";
    }

    private void ApplyShare()
    {
        if (ruruFill == null) return;
        ruruFill.anchorMax = new Vector2(displayedRuruShare, 1f);
        kuroeFill.anchorMin = new Vector2(displayedRuruShare, 0f);
        float x = TrackX + Mathf.Clamp(displayedRuruShare * TrackWidth, 34f, TrackWidth - 34f);
        versusBadge.anchoredPosition = new Vector2(x, TrackY - TrackHeight * 0.5f);
    }

    private static int LeaderOf(int kuroe, int ruru) => kuroe == ruru ? 0 : (kuroe > ruru ? 1 : -1);

    private static float Approach(float current, float target, float k)
    {
        float next = Mathf.Lerp(current, target, k);
        // 最後の 1 コインで止まらないように少しずつでも必ず近づける
        return Mathf.MoveTowards(next, target, 0.6f);
    }

    private static float BackOut(float t)
    {
        float u = t - 1f;
        return 1f + 2.7f * u * u * u + 1.7f * u * u;
    }

    private static void SetPunch(RectTransform rect, float punch, float amount)
    {
        if (rect == null) return;
        // ぽよんと膨らんで戻る（減衰しながら 2 回弾む）
        float p = punch;
        float wobble = Mathf.Sin((1f - p) * Mathf.PI * 3f) * p;
        float s = 1f + amount * wobble;
        rect.localScale = new Vector3(s, s, 1f);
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
        Outline outline = text.GetComponent<Outline>();
        outline.effectColor = CafeUi.WithAlpha(CafeUi.EspressoDeep, 0.6f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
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

    private static RectTransform GlowRing(string name, Transform parent, Color color, Vector2 center, out Image image)
    {
        RectTransform glow = ImageRect(name, parent, CafeUi.WithAlpha(color, 0f));
        glow.anchorMin = glow.anchorMax = new Vector2(0f, 1f);
        glow.pivot = new Vector2(0.5f, 0.5f);
        glow.anchoredPosition = center;
        glow.sizeDelta = Vector2.one * (PortraitSize + 18f);
        image = glow.GetComponent<Image>();
        image.sprite = SoftGlowSprite();
        return glow;
    }

    private static RectTransform CreatePortrait(string name, Transform parent, Sprite icon, Vector2 center, Color borderColor)
    {
        RectTransform frame = ImageRect(name + " Frame", parent, borderColor);
        frame.anchorMin = frame.anchorMax = new Vector2(0f, 1f);
        frame.pivot = new Vector2(0.5f, 0.5f);
        frame.anchoredPosition = center;
        frame.sizeDelta = Vector2.one * PortraitSize;
        frame.GetComponent<Image>().sprite = CafeUi.Circle();
        Outline frameOutline = frame.gameObject.AddComponent<Outline>();
        frameOutline.effectColor = CafeUi.WithAlpha(Color.white, 0.9f);
        frameOutline.effectDistance = new Vector2(2f, -2f);

        RectTransform maskRect = ImageRect(name + " Mask", frame, Color.white);
        Stretch(maskRect);
        maskRect.offsetMin = new Vector2(5f, 5f);
        maskRect.offsetMax = new Vector2(-5f, -5f);
        maskRect.GetComponent<Image>().sprite = CafeUi.Circle();
        Mask mask = maskRect.gameObject.AddComponent<Mask>();
        mask.showMaskGraphic = true;

        if (icon != null)
        {
            Image portrait = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            portrait.transform.SetParent(maskRect, false);
            portrait.sprite = icon;
            portrait.preserveAspect = false;
            portrait.raycastTarget = false;
            Stretch(portrait.rectTransform);
            CafeSway sway = portrait.gameObject.AddComponent<CafeSway>();
            sway.angle = 4f;
            sway.scale = 0.04f;
            sway.period = 2.8f;
            sway.phase = name.StartsWith("Kuroe") ? 0.5f : 0f;
        }
        return frame;
    }

    private static void Place(RectTransform rect, Vector2 position, Vector2 size)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
    }

    private static void CenterPivot(RectTransform rect)
    {
        Vector2 size = rect.sizeDelta;
        Vector2 shift = new Vector2((0.5f - rect.pivot.x) * size.x, (0.5f - rect.pivot.y) * size.y);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.anchoredPosition += shift;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    // ---- コードで描く小物 ----
    private static readonly Dictionary<string, Sprite> sprites = new Dictionary<string, Sprite>();

    private static Sprite RingSprite() => Generated("ring", 128, (x, y) =>
    {
        float d = new Vector2(x - 63.5f, y - 63.5f).magnitude;
        return Mathf.Clamp01(1f - Mathf.Abs(d - 56f) / 6f);
    });

    private static Sprite SoftGlowSprite() => Generated("glow", 128, (x, y) =>
    {
        float d = new Vector2(x - 63.5f, y - 63.5f).magnitude / 64f;
        return Mathf.Clamp01(1f - d) * Mathf.Clamp01(1f - d) * 1.4f;
    });

    private static Sprite ShineSprite() => Generated("shine", 64, (x, y) =>
    {
        float u = Mathf.Abs(x - 31.5f) / 32f;
        return Mathf.Clamp01(1f - u) * Mathf.Clamp01(1f - u);
    });

    private static Sprite Generated(string key, int size, System.Func<int, int, float> alpha)
    {
        if (sprites.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha(x, y));
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        Sprite sprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        sprites[key] = sprite;
        return sprite;
    }
}

/// <summary>「+120」などの文字をふわっと浮かべて消す</summary>
internal sealed class GiftHudFloatText : MonoBehaviour
{
    private RectTransform rect;
    private Graphic graphic;
    private Outline outline;
    private Vector2 start;
    private float rise, life, age;

    public void Play(float riseDistance, float lifeSeconds)
    {
        rect = (RectTransform)transform;
        graphic = GetComponent<Graphic>();
        outline = GetComponent<Outline>();
        start = rect.anchoredPosition;
        rise = riseDistance;
        life = lifeSeconds;
        rect.localScale = Vector3.zero;
    }

    private void Update()
    {
        age += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(age / life);
        float pop = Mathf.Clamp01(age / 0.22f);
        float u = pop - 1f;
        float s = 1f + 2.6f * u * u * u + 1.6f * u * u;
        rect.localScale = new Vector3(s, s, 1f);
        rect.anchoredPosition = start + new Vector2(0f, rise * (1f - (1f - t) * (1f - t)));
        float alpha = t < 0.6f ? 1f : 1f - (t - 0.6f) / 0.4f;
        if (graphic != null) { Color c = graphic.color; c.a = alpha; graphic.color = c; }
        if (outline != null) { Color c = outline.effectColor; c.a = alpha; outline.effectColor = c; }
        if (age >= life) Destroy(gameObject);
    }
}

/// <summary>アイコンから広がって消える輪</summary>
internal sealed class GiftHudRing : MonoBehaviour
{
    private RectTransform rect;
    private Graphic graphic;
    private float maxScale, life, age, baseAlpha;

    public void Play(float scaleTo, float lifeSeconds)
    {
        rect = (RectTransform)transform;
        graphic = GetComponent<Graphic>();
        maxScale = scaleTo;
        life = lifeSeconds;
        baseAlpha = graphic != null ? graphic.color.a : 1f;
    }

    private void Update()
    {
        age += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(age / life);
        float e = 1f - (1f - t) * (1f - t);
        rect.localScale = Vector3.one * Mathf.Lerp(0.9f, maxScale, e);
        if (graphic != null) { Color c = graphic.color; c.a = baseAlpha * (1f - t); graphic.color = c; }
        if (age >= life) Destroy(gameObject);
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
