using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// 同じお客様（視聴者）が続けてギフトを送ったとき、左下（チャット欄の上）に「×N COMBO!」の札を出す。
/// 届くたびに数字が弾み、10・30・50・100… の節目で色と演出が派手になる。
/// しばらく途切れると「FINISH!」を見せて引っ込む。複数人のコンボは縦に並べる（最大3枚）。
/// </summary>
[DefaultExecutionOrder(270)]
public sealed class GiftComboHud : MonoBehaviour
{
    private const int MaxCards = 3;
    private const float CardWidth = 540f;
    private const float CardHeight = 136f;
    // 下端から。左下のチャット欄（424〜784）のすぐ上に置き、上へ積む。
    // 上のほうはキャラの頭上の吹き出し（字幕）が出るので避けている。
    private const float FirstCardBottom = 830f;
    private const float CardGap = 14f;

    private static readonly int[] Tiers = { 10, 30, 50, 100, 300, 1000 };

    private RectTransform root;
    private readonly List<ComboCard> cards = new List<ComboCard>();
    private readonly Dictionary<string, Sprite> avatarCache = new Dictionary<string, Sprite>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<GiftComboHud>() != null) return;
        DontDestroyOnLoad(new GameObject("Gift Combo HUD").AddComponent<GiftComboHud>());
    }

    private void OnEnable() => AIManager.OnGiftComboUpdated += OnCombo;
    private void OnDisable() => AIManager.OnGiftComboUpdated -= OnCombo;

    private void Awake()
    {
        CafeUi.Mark(gameObject);
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 910;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f); // 9:16縦長配信
        scaler.matchWidthOrHeight = 0.5f;

        root = new GameObject("Combo Cards", typeof(RectTransform)).GetComponent<RectTransform>();
        root.SetParent(transform, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
    }

    private void OnCombo(string userName, string iconUrl, string target, int gifts, int hits, long coins, float window)
    {
        ComboCard card = cards.Find(c => c.userName == userName && !c.finishing);
        if (card == null)
        {
            if (cards.Count >= MaxCards)
            {
                // いちばん古い札を押し出す
                ComboCard oldest = cards[0];
                foreach (ComboCard c in cards) if (c.lastUpdate < oldest.lastUpdate) oldest = c;
                RemoveCard(oldest, true);
            }
            card = CreateCard(userName, iconUrl);
            cards.Add(card);
        }
        card.Update(target, gifts, coins, window);
    }

    private void Update()
    {
        float now = Time.unscaledTime;
        for (int i = cards.Count - 1; i >= 0; i--)
        {
            ComboCard card = cards[i];
            card.Tick(now);
            if (card.dead)
            {
                if (card.rect != null) Destroy(card.rect.gameObject);
                cards.RemoveAt(i);
            }
        }
        // 生きている札を上から順に並べ、位置はなめらかに詰める
        int slot = 0;
        foreach (ComboCard card in cards)
        {
            float targetY = FirstCardBottom + CardHeight * 0.5f + slot * (CardHeight + CardGap);
            card.slotY = Mathf.Lerp(card.slotY, targetY, 1f - Mathf.Exp(-12f * Time.unscaledDeltaTime));
            slot++;
        }
    }

    private void RemoveCard(ComboCard card, bool immediate)
    {
        if (immediate)
        {
            if (card.rect != null) Destroy(card.rect.gameObject);
            cards.Remove(card);
        }
        else card.BeginFinish();
    }

    // ---- 札の組み立て ----

    private ComboCard CreateCard(string userName, string iconUrl)
    {
        var card = new ComboCard { userName = userName, owner = this };
        RectTransform rect = MakeImage("Combo Card", root, Color.white);
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 0f);
        rect.pivot = new Vector2(0f, 0.5f);
        rect.sizeDelta = new Vector2(CardWidth, CardHeight);
        card.rect = rect;
        card.slotY = FirstCardBottom + CardHeight * 0.5f + cards.Count * (CardHeight + CardGap);
        card.group = rect.gameObject.AddComponent<CanvasGroup>();
        card.group.blocksRaycasts = false;
        card.background = rect.GetComponent<Image>();
        card.background.sprite = CafeUi.Panel(CafeUi.WithAlpha(CafeUi.Cream, 0.97f), Color.white, 26, 6f);
        card.background.type = Image.Type.Sliced;
        Shadow shadow = rect.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0.1f, 0.06f, 0.03f, 0.35f);
        shadow.effectDistance = new Vector2(0f, -7f);

        // 節目で後ろに広がる光
        card.aura = MakeImage("Aura", rect, new Color(1f, 1f, 1f, 0f));
        card.aura.anchorMin = Vector2.zero;
        card.aura.anchorMax = Vector2.one;
        card.aura.offsetMin = new Vector2(-30f, -30f);
        card.aura.offsetMax = new Vector2(30f, 30f);
        card.aura.GetComponent<Image>().sprite = CafeUi.Rounded(40);
        card.aura.GetComponent<Image>().type = Image.Type.Sliced;
        card.aura.SetAsFirstSibling();

        // 左：お客様のアイコン
        RectTransform frame = MakeImage("Avatar Frame", rect, CafeUi.Latte);
        Place(frame, new Vector2(18f, -18f), new Vector2(100f, 100f));
        frame.GetComponent<Image>().sprite = CafeUi.Circle();
        card.avatarFrame = frame.GetComponent<Image>();
        RectTransform mask = MakeImage("Avatar Mask", frame, Color.white);
        Stretch(mask);
        mask.offsetMin = new Vector2(5f, 5f);
        mask.offsetMax = new Vector2(-5f, -5f);
        mask.GetComponent<Image>().sprite = CafeUi.Circle();
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = true;
        Image avatar = MakeImage("Avatar", mask, CafeUi.Mocha).GetComponent<Image>();
        Stretch(avatar.rectTransform);
        avatar.sprite = CafeUi.PawIcon();
        if (!string.IsNullOrWhiteSpace(iconUrl))
        {
            if (avatarCache.TryGetValue(iconUrl, out Sprite cached)) { avatar.sprite = cached; avatar.color = Color.white; }
            else StartCoroutine(LoadAvatar(iconUrl, avatar));
        }

        // 中央：お客様の名前と指名先
        card.nameText = Label("Name", rect, 28, TextAnchor.MiddleLeft, CafeUi.Espresso);
        Place(card.nameText.rectTransform, new Vector2(132f, -20f), new Vector2(220f, 40f));
        card.nameText.horizontalOverflow = HorizontalWrapMode.Wrap;
        card.nameText.verticalOverflow = VerticalWrapMode.Truncate;
        card.nameText.resizeTextForBestFit = true;
        card.nameText.resizeTextMinSize = 18;
        card.nameText.resizeTextMaxSize = 28;
        card.nameText.text = userName;
        card.targetText = Label("Target", rect, 22, TextAnchor.MiddleLeft, CafeUi.Mocha);
        Place(card.targetText.rectTransform, new Vector2(132f, -62f), new Vector2(220f, 32f));

        // 右：大きな「×N」と「COMBO!」
        card.countText = Label("Count", rect, 66, TextAnchor.MiddleRight, CafeUi.Honey);
        card.countText.GetComponent<Outline>().effectColor = CafeUi.Espresso;
        card.countText.GetComponent<Outline>().effectDistance = new Vector2(3f, -3f);
        Shadow countShadow = card.countText.gameObject.AddComponent<Shadow>();
        countShadow.effectColor = new Color(0f, 0f, 0f, 0.35f);
        countShadow.effectDistance = new Vector2(0f, -5f);
        Place(card.countText.rectTransform, new Vector2(330f, -8f), new Vector2(190f, 78f));
        CenterPivot(card.countText.rectTransform);
        card.comboText = Label("Combo", rect, 26, TextAnchor.MiddleRight, CafeUi.Strawberry);
        card.comboText.text = "COMBO!";
        Place(card.comboText.rectTransform, new Vector2(330f, -80f), new Vector2(190f, 34f));
        CenterPivot(card.comboText.rectTransform);

        // 下：残り時間のバー
        RectTransform timerTrack = MakeImage("Timer Track", rect, CafeUi.WithAlpha(CafeUi.Latte, 0.8f));
        Place(timerTrack, new Vector2(132f, -110f), new Vector2(CardWidth - 152f, 10f));
        timerTrack.GetComponent<Image>().sprite = CafeUi.Rounded(5);
        timerTrack.GetComponent<Image>().type = Image.Type.Sliced;
        card.timerFill = MakeImage("Timer Fill", timerTrack, Color.white);
        Stretch(card.timerFill);
        card.timerFill.GetComponent<Image>().sprite = CafeUi.Rounded(5);
        card.timerFill.GetComponent<Image>().type = Image.Type.Sliced;

        // 終わりの「FINISH!」スタンプ
        card.finishText = Label("Finish", rect, 44, TextAnchor.MiddleCenter, Color.white);
        card.finishText.text = "FINISH!";
        card.finishText.GetComponent<Outline>().effectColor = CafeUi.Espresso;
        card.finishText.GetComponent<Outline>().effectDistance = new Vector2(3f, -3f);
        Place(card.finishText.rectTransform, new Vector2(140f, -30f), new Vector2(260f, 70f));
        CenterPivot(card.finishText.rectTransform);
        card.finishText.gameObject.SetActive(false);

        card.createdAt = Time.unscaledTime;
        return card;
    }

    private IEnumerator LoadAvatar(string url, Image target)
    {
        yield return ViewerAvatarLoader.Load(url, sprite =>
        {
            avatarCache[url] = sprite;
            if (target == null) return;
            target.sprite = sprite;
            target.color = Color.white;
        });
    }

    private static int TierOf(int gifts)
    {
        int tier = 0;
        foreach (int t in Tiers) if (gifts >= t) tier++;
        return tier;
    }

    private static Color TierColor(int tier, float time)
    {
        switch (tier)
        {
            case 0: return CafeUi.Honey;
            case 1: return new Color(1f, 0.62f, 0.3f);           // オレンジ
            case 2: return CafeUi.Strawberry;                     // いちご色
            case 3: return new Color(0.98f, 0.36f, 0.62f);        // ローズ
            default: return Color.HSVToRGB(Mathf.Repeat(time * 0.35f, 1f), 0.55f, 1f); // 虹色に流れる
        }
    }

    private static Color TargetColor(string target) =>
        target == "Kuroe" ? CafeUi.Kuroe : target == "Ruru" ? CafeUi.Ruru : CafeUi.Honey;

    private static string TargetLabel(string target) =>
        target == "Kuroe" ? "クロエへ差し入れ" : target == "Ruru" ? "ルルへ差し入れ" : "二人へ差し入れ";

    // ---- 1枚の札の状態と動き ----

    private sealed class ComboCard
    {
        public GiftComboHud owner;
        public string userName;
        public RectTransform rect, aura, timerFill;
        public CanvasGroup group;
        public Image background, avatarFrame;
        public Text nameText, targetText, countText, comboText, finishText;
        public float slotY, createdAt, lastUpdate, window = 8f;
        public float punch, tierFlash, finishedAt;
        public bool finishing, dead;
        public int gifts, shownGifts, tier;
        public string target = "Ruru";

        public void Update(string newTarget, int newGifts, long coins, float newWindow)
        {
            int added = Mathf.Max(0, newGifts - gifts);
            gifts = newGifts;
            target = newTarget;
            window = Mathf.Max(2f, newWindow);
            lastUpdate = Time.unscaledTime;
            punch = 1f;

            Color color = TargetColor(target);
            background.sprite = CafeUi.Panel(CafeUi.WithAlpha(CafeUi.Cream, 0.97f), color, 26, 6f);
            avatarFrame.color = color;
            timerFill.GetComponent<Image>().color = color;
            targetText.text = TargetLabel(target);

            int newTier = TierOf(gifts);
            if (newTier > tier)
            {
                tier = newTier;
                tierFlash = 1f;
                CafeUi.Burst(countText.rectTransform, CafeUi.SparkleIcon(), TierColor(tier, Time.unscaledTime), 10 + tier * 3, 34f, 220f);
                CafeUi.Burst(countText.rectTransform, CafeUi.HeartIcon(), color, 4 + tier, 26f, 170f);
            }
            else if (added > 0)
            {
                CafeUi.Burst(countText.rectTransform, CafeUi.SparkleIcon(), CafeUi.WithAlpha(Color.white, 0.95f), Mathf.Clamp(2 + added / 5, 2, 8), 24f, 130f);
            }
        }

        public void BeginFinish()
        {
            if (finishing) return;
            finishing = true;
            finishedAt = Time.unscaledTime;
            finishText.gameObject.SetActive(true);
            finishText.color = TierColor(tier, Time.unscaledTime);
            CafeUi.Burst(finishText.rectTransform, CafeUi.SparkleIcon(), CafeUi.Honey, 8 + tier * 2, 30f, 200f);
        }

        public void Tick(float now)
        {
            float dt = Time.unscaledDeltaTime;

            // 登場：左から勢いよく滑り込む
            float enter = Mathf.Clamp01((now - createdAt) / 0.4f);
            float enterEase = BackOut(enter);
            float x = Mathf.LerpUnclamped(-CardWidth - 40f, 24f, enterEase);

            // 数字はすばやくカウントアップする
            if (shownGifts < gifts)
                shownGifts = Mathf.Min(gifts, shownGifts + Mathf.Max(1, Mathf.CeilToInt((gifts - shownGifts) * Mathf.Min(1f, dt * 14f))));
            countText.text = $"×{shownGifts:N0}";

            punch = Mathf.MoveTowards(punch, 0f, dt * 3f);
            tierFlash = Mathf.MoveTowards(tierFlash, 0f, dt * 1.2f);
            float pop = 1f + 0.45f * punch * punch + 0.35f * tierFlash * Mathf.Abs(Mathf.Sin(tierFlash * 12f));
            countText.rectTransform.localScale = Vector3.one * pop;
            countText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 20f) * 8f * punch);
            Color tierColor = TierColor(tier, now);
            countText.color = tierColor;
            comboText.color = tier >= 2 ? Color.Lerp(CafeUi.Strawberry, tierColor, 0.5f) : CafeUi.Strawberry;
            comboText.rectTransform.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(now * 9f) + 0.2f * punch);

            // 節目では札全体がぷるっと震え、後ろが光る
            float shake = tierFlash * 9f;
            Vector2 jitter = shake > 0.01f ? new Vector2(Mathf.Sin(now * 71f), Mathf.Cos(now * 63f)) * shake : Vector2.zero;
            float glow = Mathf.Max(tierFlash, tier >= 3 ? 0.25f + 0.15f * Mathf.Sin(now * 5f) : 0f);
            aura.GetComponent<Image>().color = CafeUi.WithAlpha(tierColor, 0.55f * glow);

            // 残り時間のバー
            float remaining = Mathf.Clamp01(1f - (now - lastUpdate) / window);
            timerFill.anchorMax = new Vector2(remaining, 1f);

            if (!finishing && now - lastUpdate > window) BeginFinish();

            float alpha = 1f;
            if (finishing)
            {
                float f = now - finishedAt;
                float stamp = Mathf.Clamp01(f / 0.3f);
                finishText.rectTransform.localScale = Vector3.one * Mathf.Lerp(2.2f, 1f, BackOut(stamp));
                finishText.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -10f);
                finishText.color = CafeUi.WithAlpha(TierColor(tier, now), stamp);
                if (f > 1.3f)
                {
                    float leave = Mathf.Clamp01((f - 1.3f) / 0.35f);
                    x = Mathf.Lerp(24f, -CardWidth - 40f, leave * leave);
                    alpha = 1f - leave;
                    if (leave >= 1f) dead = true;
                }
            }

            group.alpha = Mathf.Min(alpha, Mathf.Clamp01(enter * 2f));
            rect.anchoredPosition = new Vector2(x, slotY) + jitter;
        }
    }

    // ---- 小物 ----

    private static float BackOut(float t)
    {
        float u = t - 1f;
        return 1f + 2.7f * u * u * u + 1.7f * u * u;
    }

    private static Text Label(string name, Transform parent, int size, TextAnchor alignment, Color color)
    {
        Text text = new GameObject(name, typeof(RectTransform), typeof(Text), typeof(Outline)).GetComponent<Text>();
        text.transform.SetParent(parent, false);
        text.font = CafeUi.UiFont();
        text.fontSize = size;
        text.fontStyle = FontStyle.Bold;
        text.alignment = alignment;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.color = color;
        text.raycastTarget = false;
        Outline outline = text.GetComponent<Outline>();
        outline.effectColor = CafeUi.WithAlpha(Color.white, 0.7f);
        outline.effectDistance = new Vector2(1.5f, -1.5f);
        return text;
    }

    private static RectTransform MakeImage(string name, Transform parent, Color color)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.color = color;
        image.raycastTarget = false;
        return image.rectTransform;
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
}
