using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 猫カフェ背景に合わせた配信UIの共通デザイン（色・フォント・コードで描く画像）。
/// 画像ファイルは一切使わず、すべて実行時にピクセルを計算して Sprite を作る（作った物はキャッシュして使い回す）。
/// 色の考え方：
///   ・文字の多い場所（字幕・チャット・時計）… エスプレッソ色の濃い板に、クリーム色の文字
///   ・小さな札（TOPIC・ギフト案内・頭上の名札）… クリーム色の紙に、こげ茶の文字
///   ・キャラクター色 … クロエ＝抹茶グリーン（黒猫）、ルル＝ラベンダー（白猫）
/// </summary>
public static class CafeUi
{
    // ---- 色 ----
    public static readonly Color Cream = new Color(1f, 0.97f, 0.91f, 1f);
    public static readonly Color Latte = new Color(0.91f, 0.81f, 0.68f, 1f);
    public static readonly Color Caramel = new Color(0.8f, 0.55f, 0.33f, 1f);
    public static readonly Color Mocha = new Color(0.45f, 0.31f, 0.22f, 1f);
    public static readonly Color Espresso = new Color(0.22f, 0.15f, 0.11f, 1f);
    public static readonly Color EspressoDeep = new Color(0.15f, 0.1f, 0.075f, 1f);
    public static readonly Color Honey = new Color(1f, 0.8f, 0.42f, 1f);
    public static readonly Color Strawberry = new Color(0.95f, 0.45f, 0.5f, 1f);
    public static readonly Color EarPink = new Color(1f, 0.72f, 0.74f, 1f);
    public static readonly Color Kuroe = new Color(0.47f, 0.78f, 0.52f, 1f);   // 抹茶
    public static readonly Color Ruru = new Color(0.72f, 0.58f, 0.95f, 1f);    // ラベンダー

    public static Color Character(bool kuroe) => kuroe ? Kuroe : Ruru;
    /// <summary>クリーム色の上に置いても読める、キャラクター色の濃いめ版</summary>
    public static Color CharacterInk(bool kuroe) => kuroe ? new Color(0.22f, 0.5f, 0.3f, 1f) : new Color(0.45f, 0.3f, 0.72f, 1f);
    /// <summary>濃い板の上に置く、キャラクター色の明るめ版</summary>
    public static Color CharacterLight(bool kuroe) => kuroe ? new Color(0.7f, 0.93f, 0.72f, 1f) : new Color(0.86f, 0.78f, 1f, 1f);
    public static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

    // ---- フォント ----
    private static Font cachedFont;

    public static Font UiFont()
    {
        if (RetroGameFontRuntime.LegacyFont != null) return RetroGameFontRuntime.LegacyFont;
        if (cachedFont != null) return cachedFont;
        cachedFont = Resources.Load<Font>("Fonts/Keifont");
        if (cachedFont == null)
        {
            try { cachedFont = UnityEngine.Font.CreateDynamicFontFromOSFont(new[] { "Yu Gothic UI", "Meiryo UI", "Meiryo", "Arial" }, 20); }
            catch { cachedFont = null; }
        }
        if (cachedFont == null) cachedFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        return cachedFont;
    }

    /// <summary>このUIは CafeUi で仕上げ済み。GameUiTheme が上から色や影を付け直さないための目印。</summary>
    public static void Mark(GameObject root)
    {
        if (root != null && root.GetComponent<CafeUiTag>() == null) root.AddComponent<CafeUiTag>();
    }

    // ---- コードで描く画像 ----
    private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();

    /// <summary>角丸の板（9スライス）。fill と border の2色を焼き込む。tint したいときは fill/border を白系にして Image.color で色付けする。</summary>
    public static Sprite Panel(Color fill, Color border, int radius = 22, float borderWidth = 3f)
    {
        string key = $"panel{fill}{border}{radius}{borderWidth}";
        if (cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        int size = radius * 2 + 8;
        var canvas = new PixelCanvas(size, size);
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        Vector2 half = new Vector2(size * 0.5f - 1f, size * 0.5f - 1f);
        canvas.Paint(p => Sdf.RoundBox(p, center, half, radius), border);
        canvas.Paint(p => Sdf.RoundBox(p, center, half, radius) + borderWidth, fill);
        float slice = radius + 2f;
        return Store(key, canvas.ToSprite(new Vector4(slice, slice, slice, slice)));
    }

    /// <summary>白い角丸（Image.color で自由に色付けできる）</summary>
    public static Sprite Rounded(int radius = 16) => Panel(Color.white, Color.white, radius, 0f);

    /// <summary>猫耳つきの板（9スライス）。耳は左右上の角に入っているので、どんな大きさに伸ばしても形が崩れない。右下に小さな肉球。</summary>
    public static Sprite CatEarPanel(Color fill, Color border, Color innerEar, Color pawMark)
    {
        string key = $"earpanel{fill}{border}{innerEar}{pawMark}";
        if (cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        const int w = 256, h = 256;
        const float bodyTop = 200f, radius = 30f, bw = 4f;
        var canvas = new PixelCanvas(w, h);
        Vector2 bodyCenter = new Vector2(w * 0.5f, bodyTop * 0.5f);
        Vector2 bodyHalf = new Vector2(w * 0.5f - 2f, bodyTop * 0.5f - 2f);
        Vector2 la = new Vector2(30f, 186f), lb = new Vector2(104f, 192f), lt = new Vector2(52f, 250f);
        Vector2 ra = new Vector2(w - 30f, 186f), rb = new Vector2(w - 104f, 192f), rt = new Vector2(w - 52f, 250f);
        Func<Vector2, float> shape = p => Mathf.Min(
            Sdf.RoundBox(p, bodyCenter, bodyHalf, radius),
            Mathf.Min(Sdf.Triangle(p, la, lb, lt) - 5f, Sdf.Triangle(p, ra, rb, rt) - 5f));
        canvas.Paint(shape, border);
        canvas.Paint(p => shape(p) + bw, fill);
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(46f, 198f), new Vector2(88f, 201f), new Vector2(57f, 236f)) - 3f, innerEar);
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(w - 46f, 198f), new Vector2(w - 88f, 201f), new Vector2(w - 57f, 236f)) - 3f, innerEar);
        if (pawMark.a > 0f) DrawPaw(canvas, new Vector2(w - 40f, 22f), 0.5f, pawMark);
        return Store(key, canvas.ToSprite(new Vector4(112f, 44f, 112f, 92f)));
    }

    public static Sprite Circle()
    {
        if (cache.TryGetValue("circle", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(128, 128);
        canvas.Paint(p => Sdf.Circle(p, new Vector2(64f, 64f), 63f), Color.white);
        return Store("circle", canvas.ToSprite(Vector4.zero));
    }

    /// <summary>キャラクターのアイコン。クロエ＝抹茶色のリボンの黒猫、ルル＝ラベンダー色のリボンの白猫。</summary>
    public static Sprite CharacterIcon(bool kuroe)
    {
        string key = kuroe ? "icon-kuroe" : "icon-ruru";
        if (cache.TryGetValue(key, out Sprite cached) && cached != null) return cached;
        const int s = 256;
        var canvas = new PixelCanvas(s, s);
        Color accent = Character(kuroe);
        Color fur = kuroe ? new Color(0.17f, 0.15f, 0.17f) : new Color(0.99f, 0.96f, 0.92f);
        Color furShade = kuroe ? new Color(0.1f, 0.09f, 0.1f) : new Color(0.9f, 0.85f, 0.8f);
        Color line = kuroe ? new Color(0.78f, 0.76f, 0.78f) : Mocha;
        Color iris = kuroe ? new Color(0.5f, 0.88f, 0.48f) : new Color(0.66f, 0.5f, 0.95f);
        Vector2 c = new Vector2(128f, 128f);

        // 背景：キャラクター色をクリームで薄めた丸
        Color bgInner = Color.Lerp(accent, Cream, 0.72f), bgOuter = Color.Lerp(accent, Cream, 0.35f);
        canvas.PaintGradient(p => Sdf.Circle(p, c, 127f), p => Color.Lerp(bgInner, bgOuter, Mathf.Clamp01(Vector2.Distance(p, c + new Vector2(0f, 20f)) / 140f)));

        // 耳 → 頭
        Vector2 la = new Vector2(52f, 140f), lb = new Vector2(112f, 176f), lt = new Vector2(66f, 226f);
        Vector2 ra = new Vector2(204f, 140f), rb = new Vector2(144f, 176f), rt = new Vector2(190f, 226f);
        canvas.Paint(p => Sdf.Triangle(p, la, lb, lt) - 8f, fur);
        canvas.Paint(p => Sdf.Triangle(p, ra, rb, rt) - 8f, fur);
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(66f, 156f), new Vector2(102f, 176f), new Vector2(72f, 208f)) - 4f, EarPink);
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(190f, 156f), new Vector2(154f, 176f), new Vector2(184f, 208f)) - 4f, EarPink);
        canvas.PaintGradient(p => Sdf.Ellipse(p, new Vector2(128f, 112f), new Vector2(84f, 70f)),
            p => Color.Lerp(furShade, fur, Mathf.Clamp01((p.y - 50f) / 70f)));
        // ほっぺと口元（白っぽい毛）
        Color muzzle = kuroe ? new Color(0.3f, 0.28f, 0.3f) : Color.white;
        canvas.Paint(p => Sdf.Ellipse(p, new Vector2(128f, 86f), new Vector2(34f, 22f)), muzzle);

        // 目：大きめの丸い目、縦長の瞳、ハイライト
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 eye = new Vector2(128f + side * 32f, 120f);
            canvas.Paint(p => Sdf.Ellipse(p, eye, new Vector2(17f, 20f)), new Color(0.12f, 0.1f, 0.1f));
            canvas.Paint(p => Sdf.Ellipse(p, eye, new Vector2(14.5f, 17.5f)), iris);
            canvas.Paint(p => Sdf.Ellipse(p, eye + new Vector2(0f, -1f), new Vector2(5f, 13f)), new Color(0.1f, 0.08f, 0.08f));
            canvas.Paint(p => Sdf.Circle(p, eye + new Vector2(-5f, 7f), 5f), Color.white);
            canvas.Paint(p => Sdf.Circle(p, eye + new Vector2(5f, -8f), 2.2f), new Color(1f, 1f, 1f, 0.8f));
        }

        // 鼻・口（ω）・ひげ
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(120f, 98f), new Vector2(136f, 98f), new Vector2(128f, 89f)) - 2.5f, Strawberry);
        canvas.Paint(p => p.y < 86f ? Mathf.Abs(Vector2.Distance(p, new Vector2(120f, 87f)) - 8f) - 1.6f : 99f, line);
        canvas.Paint(p => p.y < 86f ? Mathf.Abs(Vector2.Distance(p, new Vector2(136f, 87f)) - 8f) - 1.6f : 99f, line);
        for (int side = -1; side <= 1; side += 2)
        {
            int sd = side;
            canvas.Paint(p => Sdf.Segment(p, new Vector2(128f + sd * 44f, 96f), new Vector2(128f + sd * 92f, 104f)) - 1.4f, line);
            canvas.Paint(p => Sdf.Segment(p, new Vector2(128f + sd * 44f, 88f), new Vector2(128f + sd * 90f, 82f)) - 1.4f, line);
        }
        // ほっぺの赤み
        canvas.Paint(p => Sdf.Ellipse(p, new Vector2(84f, 96f), new Vector2(12f, 7f)), WithAlpha(Strawberry, kuroe ? 0.35f : 0.45f));
        canvas.Paint(p => Sdf.Ellipse(p, new Vector2(172f, 96f), new Vector2(12f, 7f)), WithAlpha(Strawberry, kuroe ? 0.35f : 0.45f));

        // リボン（クロエ＝左耳、ルル＝右耳）
        Vector2 bow = kuroe ? new Vector2(86f, 178f) : new Vector2(170f, 178f);
        Color bowDark = Color.Lerp(accent, Espresso, 0.3f);
        canvas.Paint(p => Sdf.Triangle(p, bow, bow + new Vector2(-26f, 14f), bow + new Vector2(-24f, -14f)) - 4f, accent);
        canvas.Paint(p => Sdf.Triangle(p, bow, bow + new Vector2(26f, 14f), bow + new Vector2(24f, -14f)) - 4f, accent);
        canvas.Paint(p => Sdf.Circle(p, bow, 7f), bowDark);

        return Store(key, canvas.ToSprite(Vector4.zero));
    }

    /// <summary>バラのギフト（ルルのダンス）</summary>
    public static Sprite RoseIcon()
    {
        if (cache.TryGetValue("rose", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(128, 128);
        Color leaf = new Color(0.36f, 0.62f, 0.34f), petal = new Color(0.92f, 0.32f, 0.42f), petalDark = new Color(0.7f, 0.16f, 0.27f);
        canvas.Paint(p => Sdf.Segment(p, new Vector2(64f, 8f), new Vector2(66f, 66f)) - 3f, leaf);
        canvas.Paint(p => Sdf.Ellipse(Rotate(p - new Vector2(46f, 32f), -0.6f), Vector2.zero, new Vector2(16f, 7f)), leaf);
        canvas.Paint(p => Sdf.Ellipse(Rotate(p - new Vector2(84f, 42f), 0.6f), Vector2.zero, new Vector2(16f, 7f)), leaf);
        Vector2 bloom = new Vector2(64f, 82f);
        canvas.Paint(p => Sdf.Ellipse(p, bloom, new Vector2(34f, 30f)), petal);
        canvas.Paint(p => Mathf.Abs(Vector2.Distance(p, bloom + new Vector2(-8f, -4f)) - 22f) - 1.6f + Mathf.Max(0f, p.y - bloom.y - 6f) * 0.4f, petalDark);
        canvas.Paint(p => Mathf.Abs(Vector2.Distance(p, bloom + new Vector2(6f, 2f)) - 14f) - 1.6f, petalDark);
        canvas.Paint(p => Mathf.Abs(Vector2.Distance(p, bloom + new Vector2(-2f, 4f)) - 6f) - 1.5f, petalDark);
        canvas.Paint(p => Sdf.Ellipse(p, bloom + new Vector2(-14f, 14f), new Vector2(7f, 4f)), new Color(1f, 1f, 1f, 0.45f));
        return Store("rose", canvas.ToSprite(Vector4.zero));
    }

    /// <summary>ギフトボックス（クロエのダンス。TikTok ギフト用の汎用アイコン）</summary>
    public static Sprite GiftBoxIcon()
    {
        if (cache.TryGetValue("giftbox", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(128, 128);
        Color box = Kuroe, boxDark = Color.Lerp(Kuroe, Espresso, 0.25f), ribbon = Honey, ribbonDark = Color.Lerp(Honey, Caramel, 0.5f);
        canvas.Paint(p => Sdf.RoundBox(p, new Vector2(64f, 44f), new Vector2(38f, 30f), 6f), box);
        canvas.Paint(p => Sdf.RoundBox(p, new Vector2(64f, 80f), new Vector2(46f, 10f), 5f), boxDark);
        canvas.Paint(p => Sdf.RoundBox(p, new Vector2(64f, 56f), new Vector2(8f, 36f), 2f), ribbon);
        canvas.Paint(p => Sdf.RoundBox(p, new Vector2(64f, 80f), new Vector2(46f, 5f), 2f), ribbon);
        canvas.Paint(p => Sdf.Ellipse(Rotate(p - new Vector2(48f, 100f), 0.5f), Vector2.zero, new Vector2(16f, 10f)), ribbon);
        canvas.Paint(p => Sdf.Ellipse(Rotate(p - new Vector2(80f, 100f), -0.5f), Vector2.zero, new Vector2(16f, 10f)), ribbon);
        canvas.Paint(p => Mathf.Abs(Sdf.Ellipse(Rotate(p - new Vector2(48f, 100f), 0.5f), Vector2.zero, new Vector2(16f, 10f))) - 1.2f, ribbonDark);
        canvas.Paint(p => Mathf.Abs(Sdf.Ellipse(Rotate(p - new Vector2(80f, 100f), -0.5f), Vector2.zero, new Vector2(16f, 10f))) - 1.2f, ribbonDark);
        canvas.Paint(p => Sdf.Circle(p, new Vector2(64f, 94f), 8f), ribbonDark);
        // 箱に描いた小さな肉球
        DrawPaw(canvas, new Vector2(40f, 30f), 0.38f, WithAlpha(Cream, 0.75f));
        return Store("giftbox", canvas.ToSprite(Vector4.zero));
    }

    public static Sprite PawIcon()
    {
        if (cache.TryGetValue("paw", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(64, 64);
        DrawPaw(canvas, new Vector2(32f, 28f), 0.9f, Color.white);
        return Store("paw", canvas.ToSprite(Vector4.zero));
    }

    /// <summary>湯気の立つコーヒーカップ（白一色。Image.color で色付け）</summary>
    public static Sprite CupIcon()
    {
        if (cache.TryGetValue("cup", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(64, 64);
        canvas.Paint(p => Sdf.RoundBox(p, new Vector2(28f, 24f), new Vector2(16f, 13f), 5f), Color.white);
        canvas.Paint(p => Mathf.Abs(Vector2.Distance(p, new Vector2(46f, 26f)) - 6f) - 2.4f, Color.white);
        canvas.Paint(p => Sdf.RoundBox(p, new Vector2(30f, 8f), new Vector2(24f, 2.5f), 2f), Color.white);
        for (int i = 0; i < 2; i++)
        {
            float x0 = 22f + i * 12f;
            canvas.Paint(p => p.y > 41f && p.y < 60f ? Mathf.Abs(p.x - (x0 + 3f * Mathf.Sin((p.y - 41f) * 0.35f))) - 1.8f : 99f, Color.white);
        }
        return Store("cup", canvas.ToSprite(Vector4.zero));
    }

    public static Sprite ClockIcon()
    {
        if (cache.TryGetValue("clock", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(64, 64);
        Vector2 c = new Vector2(32f, 30f);
        canvas.Paint(p => Mathf.Abs(Vector2.Distance(p, c) - 22f) - 3f, Color.white);
        canvas.Paint(p => Sdf.Segment(p, c, c + new Vector2(0f, 14f)) - 2.5f, Color.white);
        canvas.Paint(p => Sdf.Segment(p, c, c + new Vector2(10f, -4f)) - 2.5f, Color.white);
        // 時計にも猫耳
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(12f, 44f), new Vector2(24f, 52f), new Vector2(12f, 60f)) - 1.5f, Color.white);
        canvas.Paint(p => Sdf.Triangle(p, new Vector2(52f, 44f), new Vector2(40f, 52f), new Vector2(52f, 60f)) - 1.5f, Color.white);
        return Store("clock", canvas.ToSprite(Vector4.zero));
    }

    /// <summary>ハート（白一色。Image.color で色付け）</summary>
    public static Sprite HeartIcon()
    {
        if (cache.TryGetValue("heart", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(64, 64);
        canvas.Paint(p => Mathf.Min(
            Mathf.Min(Sdf.Circle(p, new Vector2(22f, 40f), 14f), Sdf.Circle(p, new Vector2(42f, 40f), 14f)),
            Sdf.Triangle(p, new Vector2(9.5f, 34f), new Vector2(54.5f, 34f), new Vector2(32f, 8f)) - 1f), Color.white);
        return Store("heart", canvas.ToSprite(Vector4.zero));
    }

    /// <summary>キラッと光る四方向の星（白一色）</summary>
    public static Sprite SparkleIcon()
    {
        if (cache.TryGetValue("sparkle", out Sprite cached) && cached != null) return cached;
        var canvas = new PixelCanvas(64, 64);
        Vector2 c = new Vector2(32f, 32f);
        canvas.Paint(p =>
        {
            Vector2 d = p - c;
            float ax = Mathf.Abs(d.x), ay = Mathf.Abs(d.y);
            // 縦長と横長のひし形を重ねた、四方向に尖った星
            return (Mathf.Min(ax / 6f + ay / 28f, ax / 28f + ay / 6f) - 1f) * 5f;
        }, Color.white);
        return Store("sparkle", canvas.ToSprite(Vector4.zero));
    }

    /// <summary>Texture2D を Sprite にする（読み込めなければ null）</summary>
    public static Sprite FromTexture(Texture2D texture)
    {
        if (texture == null) return null;
        return Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
    }

    /// <summary>StreamingAssets の画像を Sprite にする（無ければ null）</summary>
    public static Sprite FromStreamingAssets(string relativePath)
    {
        try
        {
            string fullPath = System.IO.Path.Combine(Application.streamingAssetsPath, relativePath);
            if (!System.IO.File.Exists(fullPath)) return null;
            Texture2D texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            return texture.LoadImage(System.IO.File.ReadAllBytes(fullPath)) ? FromTexture(texture) : null;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[CafeUi] 画像を読み込めませんでした: {relativePath} - {ex.Message}");
            return null;
        }
    }

    // ---- アニメーション用の小物 ----

    /// <summary>小さな画像をパッと出して、ふわっと飛ばして消す（ギフト到着時のハートなど）</summary>
    public static void Burst(RectTransform origin, Sprite sprite, Color color, int count, float size = 26f, float spread = 120f)
    {
        if (origin == null || sprite == null) return;
        for (int i = 0; i < count; i++)
        {
            Image particle = new GameObject("Cafe Burst", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            particle.transform.SetParent(origin, false);
            particle.sprite = sprite;
            particle.color = color;
            particle.raycastTarget = false;
            RectTransform rect = particle.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = Vector2.one * size * UnityEngine.Random.Range(0.75f, 1.2f);
            float angle = UnityEngine.Random.Range(100f, 260f) * Mathf.Deg2Rad;
            Vector2 velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.6f + 0.9f) * spread * UnityEngine.Random.Range(0.7f, 1.2f);
            particle.gameObject.AddComponent<CafeBurstParticle>().Launch(velocity, UnityEngine.Random.Range(1.1f, 1.6f), i * 0.04f);
        }
    }

    private static void DrawPaw(PixelCanvas canvas, Vector2 center, float scale, Color color)
    {
        canvas.Paint(p => Sdf.Ellipse(p, center, new Vector2(20f, 16f) * scale), color);
        Vector2[] toes = { new Vector2(-21f, 18f), new Vector2(-8f, 28f), new Vector2(8f, 28f), new Vector2(21f, 18f) };
        foreach (Vector2 toe in toes)
        {
            Vector2 t = center + toe * scale;
            canvas.Paint(p => Sdf.Ellipse(p, t, new Vector2(7f, 8.5f) * scale), color);
        }
    }

    private static Vector2 Rotate(Vector2 p, float angle)
    {
        float cos = Mathf.Cos(angle), sin = Mathf.Sin(angle);
        return new Vector2(cos * p.x - sin * p.y, sin * p.x + cos * p.y);
    }

    private static Sprite Store(string key, Sprite sprite)
    {
        cache[key] = sprite;
        return sprite;
    }

    // ---- 描画の土台 ----

    private sealed class PixelCanvas
    {
        private readonly int width;
        private readonly int height;
        private readonly Color[] pixels;

        public PixelCanvas(int width, int height)
        {
            this.width = width;
            this.height = height;
            pixels = new Color[width * height];
        }

        /// <summary>符号付き距離（ピクセル単位、内側が負）で形を塗る。縁は 1px でなめらかにする。</summary>
        public void Paint(Func<Vector2, float> sdf, Color color)
        {
            PaintGradient(sdf, _ => color);
        }

        public void PaintGradient(Func<Vector2, float> sdf, Func<Vector2, Color> colorAt)
        {
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                Vector2 p = new Vector2(x + 0.5f, y + 0.5f);
                float coverage = Mathf.Clamp01(0.5f - sdf(p));
                if (coverage <= 0f) continue;
                Color src = colorAt(p);
                float a = src.a * coverage;
                int i = y * width + x;
                Color dst = pixels[i];
                float outA = a + dst.a * (1f - a);
                if (outA <= 0f) continue;
                Color rgb = (src * a + dst * dst.a * (1f - a)) / outA;
                pixels[i] = new Color(rgb.r, rgb.g, rgb.b, outA);
            }
        }

        public Sprite ToSprite(Vector4 border)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            texture.SetPixels(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0f, 0f, width, height), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
        }
    }

    private static class Sdf
    {
        public static float Circle(Vector2 p, Vector2 c, float r) => Vector2.Distance(p, c) - r;

        public static float Ellipse(Vector2 p, Vector2 c, Vector2 r)
        {
            Vector2 q = new Vector2((p.x - c.x) / r.x, (p.y - c.y) / r.y);
            return (q.magnitude - 1f) * Mathf.Min(r.x, r.y);
        }

        public static float RoundBox(Vector2 p, Vector2 c, Vector2 half, float r)
        {
            Vector2 q = new Vector2(Mathf.Abs(p.x - c.x) - half.x + r, Mathf.Abs(p.y - c.y) - half.y + r);
            Vector2 outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
            return outside.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
        }

        public static float Segment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 pa = p - a, ba = b - a;
            float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
            return (pa - ba * h).magnitude;
        }

        public static float Triangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
        {
            Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
            Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
            Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
            Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
            Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
            float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
            Vector2 d = Vector2.Min(Vector2.Min(
                    new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                    new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
                new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
            return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
        }
    }
}

/// <summary>CafeUi で仕上げたUIの目印。GameUiTheme はこの下の要素を作り変えない。</summary>
public sealed class CafeUiTag : MonoBehaviour
{
}

/// <summary>ゆらゆら：位置は動かさず、拡大縮小と傾きだけをゆっくり揺らす（レイアウトと競合しない）</summary>
public sealed class CafeSway : MonoBehaviour
{
    public float angle = 4f;
    public float scale = 0.03f;
    public float period = 3f;
    public float phase;

    private void Update()
    {
        // 回転・拡大の中心を要素の真ん中にする（見た目の位置は変えない）。
        // レイアウト側が軸を左上などに戻しても、次のフレームでまた真ん中へ直す。
        if (transform is RectTransform rect && rect.pivot != new Vector2(0.5f, 0.5f))
        {
            Vector2 size = rect.rect.size;
            Vector2 shift = new Vector2((0.5f - rect.pivot.x) * size.x, (0.5f - rect.pivot.y) * size.y);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition += shift;
        }

        float t = (Time.unscaledTime / Mathf.Max(0.1f, period) + phase) * Mathf.PI * 2f;
        transform.localRotation = Quaternion.Euler(0f, 0f, angle * Mathf.Sin(t));
        float s = 1f + scale * Mathf.Sin(t * 2f);
        transform.localScale = new Vector3(s, s, 1f);
    }
}

/// <summary>カップから湯気が立ちのぼる（小さな丸がゆらぎながら上へ消える）</summary>
public sealed class CafeSteam : MonoBehaviour
{
    public Color color = new Color(1f, 0.97f, 0.91f, 0.55f);
    public float interval = 0.45f;
    public float rise = 34f;
    private float next;

    private void Update()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + interval * UnityEngine.Random.Range(0.8f, 1.3f);
        Image puff = new GameObject("Steam", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        puff.transform.SetParent(transform, false);
        puff.sprite = CafeUi.Circle();
        puff.color = color;
        puff.raycastTarget = false;
        RectTransform rect = puff.rectTransform;
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.anchoredPosition = new Vector2(UnityEngine.Random.Range(-6f, 6f), -4f);
        rect.sizeDelta = Vector2.one * UnityEngine.Random.Range(5f, 8f);
        puff.gameObject.AddComponent<CafeBurstParticle>().Float(rise, UnityEngine.Random.Range(1.4f, 2f));
    }
}

/// <summary>ポンッと出てくる（0 から少し大きくなって元の大きさへ）</summary>
public sealed class CafePop : MonoBehaviour
{
    public float duration = 0.45f;
    public float delay;
    public float spin = 20f;
    private float started = -1f;

    private void OnEnable()
    {
        started = Time.unscaledTime + delay;
        transform.localScale = Vector3.zero;
    }

    private void Update()
    {
        if (started < 0f) return;
        float t = Mathf.Clamp01((Time.unscaledTime - started) / duration);
        if (Time.unscaledTime < started) return;
        float u = t - 1f;
        float back = 1f + 2.6f * u * u * u + 1.6f * u * u;
        transform.localScale = Vector3.one * back;
        transform.localRotation = Quaternion.Euler(0f, 0f, spin * (1f - t));
        if (t >= 1f)
        {
            transform.localScale = Vector3.one;
            transform.localRotation = Quaternion.identity;
            enabled = false;
        }
    }

    public void Replay()
    {
        enabled = true;
        OnEnable();
    }
}

/// <summary>足あとが一つずつ順番に浮かび上がって、また消える（てくてく歩く）</summary>
public sealed class CafePawWalk : MonoBehaviour
{
    public Graphic[] steps;
    public Color color = new Color(0.91f, 0.81f, 0.68f, 0.16f);
    public float stepSeconds = 0.55f;
    public float restSeconds = 2.5f;

    private void Update()
    {
        if (steps == null || steps.Length == 0) return;
        float cycle = steps.Length * stepSeconds + restSeconds;
        float t = Mathf.Repeat(Time.unscaledTime, cycle);
        for (int i = 0; i < steps.Length; i++)
        {
            if (steps[i] == null) continue;
            float local = t - i * stepSeconds;
            float alpha = Mathf.Clamp01(local / 0.25f) * (1f - Mathf.Clamp01((local - steps.Length * stepSeconds) / 0.8f));
            steps[i].color = new Color(color.r, color.g, color.b, color.a * alpha);
        }
    }
}

/// <summary>Burst・湯気の1粒。飛んで（または浮かんで）、回って、薄くなって消える</summary>
public sealed class CafeBurstParticle : MonoBehaviour
{
    private RectTransform rect;
    private Graphic graphic;
    private Vector2 start;
    private Vector2 velocity;
    private float life = 1.2f;
    private float age;
    private float delay;
    private float spin;
    private float baseAlpha = 1f;
    private bool floating;
    private float wobble;

    public void Launch(Vector2 initialVelocity, float lifeSeconds, float startDelay)
    {
        Setup(lifeSeconds);
        velocity = initialVelocity;
        delay = startDelay;
        spin = UnityEngine.Random.Range(-160f, 160f);
        transform.localScale = Vector3.zero;
    }

    public void Float(float riseDistance, float lifeSeconds)
    {
        Setup(lifeSeconds);
        floating = true;
        velocity = new Vector2(0f, riseDistance / lifeSeconds);
        wobble = UnityEngine.Random.Range(0f, 6.28f);
    }

    private void Setup(float lifeSeconds)
    {
        rect = (RectTransform)transform;
        graphic = GetComponent<Graphic>();
        start = rect.anchoredPosition;
        life = lifeSeconds;
        if (graphic != null) baseAlpha = graphic.color.a;
    }

    private void Update()
    {
        if (rect == null) return;
        if (delay > 0f) { delay -= Time.unscaledDeltaTime; return; }
        age += Time.unscaledDeltaTime;
        float t = Mathf.Clamp01(age / life);
        Vector2 offset;
        if (floating)
        {
            offset = new Vector2(Mathf.Sin(age * 3f + wobble) * 4f, velocity.y * age);
            float grow = 1f + t * 1.4f;
            transform.localScale = new Vector3(grow, grow, 1f);
        }
        else
        {
            // 放物線：上に飛んで、ゆっくり落ちる
            offset = velocity * age + new Vector2(0f, -90f * age * age);
            float pop = t < 0.15f ? t / 0.15f : 1f;
            transform.localScale = Vector3.one * pop;
            transform.localRotation = Quaternion.Euler(0f, 0f, spin * age);
        }

        rect.anchoredPosition = start + offset;
        if (graphic != null)
        {
            Color c = graphic.color;
            c.a = baseAlpha * (1f - t * t);
            graphic.color = c;
        }

        if (t >= 1f) Destroy(gameObject);
    }
}
