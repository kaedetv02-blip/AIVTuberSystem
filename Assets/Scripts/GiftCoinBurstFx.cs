using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ギフト受信時のコイン演出。チャリン音（約2.5秒）に合わせて
///   1) 金色の光とリングがパッと広がる
///   2) 肉球マークの金貨が回転しながら噴き上がり、一度跳ねて消える
///   3) 周りでキラキラが瞬く
///   4) 「+コイン数」がポンと弾んで浮かび、ふわっと消える
/// 画像ファイルは使わず、スプライトは実行時に生成する。
/// </summary>
[DefaultExecutionOrder(270)]
public sealed class GiftCoinBurstFx : MonoBehaviour
{
    private const float Gravity = 3000f;
    private const float BurstLife = 2.7f;
    private const int MaxConcurrentBursts = 6;
    private static readonly Color CoinEdgeTint = new Color(0.78f, 0.6f, 0.32f, 1f);
    private static readonly Color LabelGold = new Color(1f, 0.88f, 0.32f, 1f);

    private static GiftCoinBurstFx instance;
    private static Sprite coinSprite, glowSprite, ringSprite;

    private RectTransform root;
    private readonly List<Burst> bursts = new List<Burst>();

    /// <summary>キャラクターの胸元（ワールド座標）からコイン演出を出す。</summary>
    public static void Play(Camera viewCamera, Vector3 worldPosition, long coins, bool kuroe)
    {
        if (viewCamera == null) viewCamera = Camera.main;
        Vector2 screen = new Vector2(Screen.width * 0.5f, Screen.height * 0.55f);
        if (viewCamera != null)
        {
            Vector3 projected = viewCamera.WorldToScreenPoint(worldPosition);
            if (projected.z > 0f) screen = new Vector2(projected.x, projected.y);
        }
        Ensure().Spawn(screen, coins, kuroe);
    }

    private static GiftCoinBurstFx Ensure()
    {
        if (instance != null) return instance;
        GameObject go = new GameObject("Gift Coin FX");
        DontDestroyOnLoad(go);
        instance = go.AddComponent<GiftCoinBurstFx>();
        return instance;
    }

    private void Awake()
    {
        CafeUi.Mark(gameObject);
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.overrideSorting = true;
        canvas.sortingOrder = 950; // ギフト累計HUD(900)より手前
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080f, 1920f);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)transform;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // ---------------------------------------------------------------- 生成

    private void Spawn(Vector2 screenPoint, long coins, bool kuroe)
    {
        while (bursts.Count >= MaxConcurrentBursts)
        {
            if (bursts[0].container != null) Destroy(bursts[0].container.gameObject);
            bursts.RemoveAt(0);
        }

        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screenPoint, null, out Vector2 local);
        Rect area = root.rect;
        // 横は画面端から、縦は上端（配信者名）と下部（TikTokチャット欄）から離す
        local.x = Mathf.Clamp(local.x, area.xMin + 210f, area.xMax - 210f);
        local.y = Mathf.Clamp(local.y, area.yMin + area.height * 0.32f, area.yMax - 420f);

        Burst burst = new Burst();
        burst.container = NewRect("Gift Coin Burst", root);
        burst.container.anchoredPosition = local;
        burst.container.sizeDelta = Vector2.zero;

        Color characterLight = CafeUi.CharacterLight(kuroe);
        burst.glow = NewImage("Glow", burst.container, GlowSprite(), new Color(1f, 0.85f, 0.4f, 0f));
        burst.ring = NewImage("Ring", burst.container, RingSprite(), CafeUi.WithAlpha(Color.Lerp(new Color(1f, 0.92f, 0.6f), characterLight, 0.35f), 0f));

        int coinCount = Mathf.Clamp(Mathf.RoundToInt(7f + 4f * Mathf.Log10(Mathf.Max(1f, coins) + 1f)), 8, 24);
        for (int i = 0; i < coinCount; i++)
        {
            // 顔に被らないよう、真上ではなく左右へ扇状に噴き出す
            float side = i % 2 == 0 ? 1f : -1f;
            float angle = side * Random.Range(38f, 68f) * Mathf.Deg2Rad;
            float speed = Random.Range(900f, 1300f);
            Coin coin = new Coin
            {
                image = NewImage("Coin", burst.container, CoinSprite(), Color.white),
                position = new Vector2(Random.Range(-30f, 30f), Random.Range(-12f, 12f)),
                velocity = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * speed,
                delay = Mathf.Pow((float)i / coinCount, 1.4f) * 0.6f,
                phase = Random.Range(0f, Mathf.PI),
                spin = Random.Range(9f, 16f) * (Random.value < 0.5f ? -1f : 1f),
                ground = Random.Range(-260f, -180f),
            };
            coin.image.rectTransform.sizeDelta = Vector2.one * Random.Range(62f, 84f);
            coin.image.enabled = false;
            burst.coins.Add(coin);
        }

        for (int i = 0; i < 9; i++)
        {
            Vector2 offset = Random.insideUnitCircle.normalized * Random.Range(120f, 320f);
            offset.y = offset.y * 0.9f + 110f;
            Spark spark = new Spark
            {
                image = NewImage("Sparkle", burst.container, CafeUi.SparkleIcon(), Color.white),
                position = offset,
                delay = Random.Range(0.08f, 1.5f),
                size = Random.Range(40f, 82f),
            };
            spark.image.enabled = false;
            burst.sparks.Add(spark);
        }

        if (coins > 0) CreateLabel(burst, coins);
        bursts.Add(burst);
    }

    private void CreateLabel(Burst burst, long coins)
    {
        RectTransform label = NewRect("Coin Label", burst.container);
        label.sizeDelta = new Vector2(10f, 10f);
        burst.labelBase = new Vector2(0f, -30f);
        label.anchoredPosition = burst.labelBase;
        burst.label = label;
        burst.labelGroup = label.gameObject.AddComponent<CanvasGroup>();
        burst.labelGroup.alpha = 0f;

        Text text = new GameObject("Amount", typeof(RectTransform), typeof(Text)).GetComponent<Text>();
        text.transform.SetParent(label, false);
        text.font = CafeUi.UiFont();
        text.fontSize = 72;
        text.fontStyle = FontStyle.Bold;
        text.alignment = TextAnchor.MiddleCenter;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.color = LabelGold;
        text.raycastTarget = false;
        text.text = "+" + coins.ToString("N0");
        Outline outline = text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.35f, 0.2f, 0.05f, 0.95f);
        outline.effectDistance = new Vector2(3f, -3f);
        Shadow shadow = text.gameObject.AddComponent<Shadow>();
        shadow.effectColor = new Color(0.1f, 0.06f, 0.03f, 0.45f);
        shadow.effectDistance = new Vector2(0f, -7f);

        float textWidth = Mathf.Max(60f, text.preferredWidth);
        const float iconSize = 74f, gap = 10f;
        float total = iconSize + gap + textWidth;
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = textRect.anchorMax = new Vector2(0.5f, 0.5f);
        textRect.sizeDelta = new Vector2(textWidth + 20f, 96f);
        textRect.anchoredPosition = new Vector2(-total * 0.5f + iconSize + gap + textWidth * 0.5f, 0f);

        Image icon = NewImage("Coin Icon", label, CoinSprite(), Color.white);
        icon.rectTransform.sizeDelta = Vector2.one * iconSize;
        icon.rectTransform.anchoredPosition = new Vector2(-total * 0.5f + iconSize * 0.5f, 2f);
        burst.labelIcon = icon.rectTransform;
    }

    // ---------------------------------------------------------------- 更新

    private void Update()
    {
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f); // 重い時も効果音から遅れないように
        for (int i = bursts.Count - 1; i >= 0; i--)
        {
            Burst burst = bursts[i];
            burst.age += dt;
            if (burst.container == null || burst.age >= BurstLife)
            {
                if (burst.container != null) Destroy(burst.container.gameObject);
                bursts.RemoveAt(i);
                continue;
            }
            StepFlash(burst);
            StepCoins(burst, dt);
            StepSparks(burst);
            StepLabel(burst);
        }
    }

    private static void StepFlash(Burst burst)
    {
        float g = burst.age / 0.45f;
        if (g < 1f)
        {
            burst.glow.rectTransform.sizeDelta = Vector2.one * (80f + 520f * EaseOutCubic(g));
            burst.glow.color = new Color(1f, 0.85f, 0.4f, 0.85f * (1f - g));
        }
        else if (burst.glow.enabled) burst.glow.enabled = false;

        float r = burst.age / 0.55f;
        if (r < 1f)
        {
            burst.ring.rectTransform.sizeDelta = Vector2.one * (120f + 560f * EaseOutCubic(r));
            Color c = burst.ring.color;
            c.a = Mathf.Pow(1f - r, 1.5f);
            burst.ring.color = c;
        }
        else if (burst.ring.enabled) burst.ring.enabled = false;
    }

    private static void StepCoins(Burst burst, float dt)
    {
        foreach (Coin coin in burst.coins)
        {
            if (coin.done || burst.age < coin.delay) continue;
            if (!coin.image.enabled) coin.image.enabled = true;
            coin.age += dt;

            coin.velocity.y -= Gravity * dt;
            coin.position += coin.velocity * dt;
            if (coin.bounces == 0 && coin.velocity.y < 0f && coin.position.y < coin.ground)
            {
                // 床で一度だけチャリンと跳ねる
                coin.position.y = coin.ground;
                coin.velocity.y = -coin.velocity.y * 0.35f;
                coin.velocity.x *= 0.55f;
                coin.bounces = 1;
                coin.fadeStart = coin.age + 0.18f;
            }
            if (coin.fadeStart < 0f && coin.age > 1.5f) coin.fadeStart = coin.age;

            float alpha = coin.fadeStart < 0f ? 1f : 1f - Mathf.Clamp01((coin.age - coin.fadeStart) / 0.3f);
            if (alpha <= 0f)
            {
                coin.image.enabled = false;
                coin.done = true;
                continue;
            }

            float pop = EaseOutBack(Mathf.Clamp01(coin.age / 0.14f), 2.2f);
            coin.phase += coin.spin * dt;
            float face = Mathf.Abs(Mathf.Cos(coin.phase)); // 縦軸回転を横幅の伸び縮みで表現
            RectTransform rect = coin.image.rectTransform;
            rect.anchoredPosition = coin.position;
            rect.localScale = new Vector3(Mathf.Max(0.12f, face) * pop, pop, 1f);
            rect.localRotation = Quaternion.Euler(0f, 0f, Mathf.Clamp(-coin.velocity.x * 0.02f, -25f, 25f));
            Color tint = Color.Lerp(CoinEdgeTint, Color.white, face);
            tint.a = alpha;
            coin.image.color = tint;
        }
    }

    private static void StepSparks(Burst burst)
    {
        const float life = 0.5f;
        foreach (Spark spark in burst.sparks)
        {
            float t = (burst.age - spark.delay) / life;
            bool visible = t >= 0f && t < 1f;
            if (spark.image.enabled != visible) spark.image.enabled = visible;
            if (!visible) continue;
            float s = Mathf.Sin(Mathf.PI * t);
            RectTransform rect = spark.image.rectTransform;
            rect.anchoredPosition = spark.position + new Vector2(0f, 30f * t);
            rect.sizeDelta = Vector2.one * spark.size * s;
            rect.localRotation = Quaternion.Euler(0f, 0f, 90f * t);
            Color c = Color.Lerp(Color.white, CafeUi.Honey, 0.35f);
            c.a = s;
            spark.image.color = c;
        }
    }

    private static void StepLabel(Burst burst)
    {
        if (burst.label == null) return;
        float t = burst.age - 0.1f;
        if (t < 0f)
        {
            burst.labelGroup.alpha = 0f;
            return;
        }
        float scale = t < 0.24f ? EaseOutBack(t / 0.24f, 2.6f) : 1f;
        float rise = 50f * EaseOutCubic(Mathf.Clamp01(t / 1.8f)) + Mathf.Max(0f, t - 1.8f) * 120f;
        float alpha = t < 0.08f ? t / 0.08f : 1f - Mathf.Clamp01((t - 1.9f) / 0.5f);
        burst.label.anchoredPosition = burst.labelBase + new Vector2(0f, rise);
        burst.label.localScale = Vector3.one * scale;
        burst.labelGroup.alpha = alpha;
        if (burst.labelIcon != null)
        {
            // 横のコインもくるくる回す
            float face = Mathf.Abs(Mathf.Cos(t * 7f));
            burst.labelIcon.localScale = new Vector3(Mathf.Max(0.15f, face), 1f, 1f);
        }
    }

    private static float EaseOutCubic(float t)
    {
        t = 1f - Mathf.Clamp01(t);
        return 1f - t * t * t;
    }

    private static float EaseOutBack(float t, float overshoot)
    {
        t = Mathf.Clamp01(t) - 1f;
        return 1f + (overshoot + 1f) * t * t * t + overshoot * t * t;
    }

    // ---------------------------------------------------------------- 部品

    private static RectTransform NewRect(string name, Transform parent)
    {
        RectTransform rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        return rect;
    }

    private static Image NewImage(string name, Transform parent, Sprite sprite, Color color)
    {
        Image image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        image.transform.SetParent(parent, false);
        image.sprite = sprite;
        image.color = color;
        image.raycastTarget = false;
        RectTransform rect = image.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = Vector2.zero;
        return image;
    }

    /// <summary>肉球マーク入りの金貨</summary>
    private static Sprite CoinSprite()
    {
        if (coinSprite != null) return coinSprite;
        const int size = 128;
        const float radius = 61f;
        Color rim = new Color(0.86f, 0.6f, 0.14f);
        Color rimDark = new Color(0.66f, 0.42f, 0.08f);
        Color faceTop = new Color(1f, 0.9f, 0.42f);
        Color faceBottom = new Color(0.95f, 0.68f, 0.18f);
        Color groove = new Color(0.82f, 0.56f, 0.14f);
        Color emboss = new Color(0.86f, 0.6f, 0.16f);
        Color outlineColor = new Color(0.42f, 0.25f, 0.05f);
        Vector2[] toes = { new Vector2(-0.3f, 0.12f), new Vector2(-0.11f, 0.3f), new Vector2(0.11f, 0.3f), new Vector2(0.3f, 0.12f) };

        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float u = (x + 0.5f - size * 0.5f) / radius;
            float v = (y + 0.5f - size * 0.5f) / radius;
            float r = Mathf.Sqrt(u * u + v * v);
            float coverage = Mathf.Clamp01((1f - r) * radius + 0.5f);
            if (coverage <= 0f) continue;

            float light = Mathf.Clamp01(0.5f + 0.5f * v);
            Color c;
            if (r > 0.95f) c = outlineColor;
            else if (r > 0.82f) c = Color.Lerp(rimDark, rim, light);
            else
            {
                c = Color.Lerp(faceBottom, faceTop, Mathf.Clamp01(0.5f + 0.6f * v));
                if (r > 0.66f && r < 0.72f) c = groove;
                bool paw = Ellipse(u, v, 0f, -0.14f, 0.27f, 0.21f);
                foreach (Vector2 toe in toes) paw |= Ellipse(u, v, toe.x, toe.y, 0.1f, 0.12f);
                if (paw)
                {
                    // 下側に少し影を付けて浮き彫りに見せる
                    bool shadowSide = !Ellipse(u, v + 0.03f, 0f, -0.14f, 0.27f, 0.21f);
                    foreach (Vector2 toe in toes) shadowSide &= !Ellipse(u, v + 0.03f, toe.x, toe.y, 0.1f, 0.12f);
                    c = shadowSide ? new Color(1f, 0.93f, 0.6f) : emboss;
                }
                float sheen = Mathf.Clamp01(1f - Mathf.Abs(u + v - 0.55f) / 0.16f) * 0.45f;
                c = Color.Lerp(c, Color.white, sheen);
            }
            float spot = Mathf.Clamp01(1f - (new Vector2(u + 0.38f, v - 0.42f)).magnitude / 0.13f);
            c = Color.Lerp(c, Color.white, spot * 0.85f);
            c.a = coverage;
            pixels[y * size + x] = c;
        }
        coinSprite = ToSprite(pixels, size);
        return coinSprite;
    }

    private static bool Ellipse(float u, float v, float cx, float cy, float rx, float ry)
    {
        float dx = (u - cx) / rx, dy = (v - cy) / ry;
        return dx * dx + dy * dy <= 1f;
    }

    private static Sprite GlowSprite()
    {
        if (glowSprite != null) return glowSprite;
        const int size = 64;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude / (size * 0.5f);
            float a = Mathf.Clamp01(1f - r);
            pixels[y * size + x] = new Color(1f, 1f, 1f, a * a);
        }
        glowSprite = ToSprite(pixels, size);
        return glowSprite;
    }

    private static Sprite RingSprite()
    {
        if (ringSprite != null) return ringSprite;
        const int size = 128;
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float r = new Vector2(x + 0.5f - size * 0.5f, y + 0.5f - size * 0.5f).magnitude / (size * 0.5f);
            float a = Mathf.Clamp01(1f - Mathf.Abs(r - 0.9f) / 0.07f);
            pixels[y * size + x] = new Color(1f, 1f, 1f, a);
        }
        ringSprite = ToSprite(pixels, size);
        return ringSprite;
    }

    private static Sprite ToSprite(Color[] pixels, int size)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
    }

    // ---------------------------------------------------------------- データ

    private sealed class Burst
    {
        public RectTransform container;
        public float age;
        public Image glow, ring;
        public RectTransform label, labelIcon;
        public CanvasGroup labelGroup;
        public Vector2 labelBase;
        public readonly List<Coin> coins = new List<Coin>();
        public readonly List<Spark> sparks = new List<Spark>();
    }

    private sealed class Coin
    {
        public Image image;
        public Vector2 position, velocity;
        public float delay, phase, spin, age, ground;
        public float fadeStart = -1f;
        public int bounces;
        public bool done;
    }

    private sealed class Spark
    {
        public Image image;
        public Vector2 position;
        public float delay, size;
    }
}
