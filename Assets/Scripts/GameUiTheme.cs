using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(9000)]
public sealed class GameUiTheme : MonoBehaviour
{
    // 猫カフェ背景に合わせた配色（CafeUi と共通）。CafeUi で仕上げたUI（CafeUiTag の下）には手を付けない。
    private static readonly Color Accent = CafeUi.Caramel;
    private static readonly Color SoftAccent = CafeUi.Ruru;
    private static readonly Color Ink = new Color(CafeUi.Espresso.r, CafeUi.Espresso.g, CafeUi.Espresso.b, 0.96f);
    private readonly HashSet<int> styled = new HashSet<int>();
    private float nextRefresh;
    private static Sprite roundedPanelSprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<GameUiTheme>() != null) return;
        GameObject host = new GameObject("Game UI Theme");
        DontDestroyOnLoad(host);
        host.AddComponent<GameUiTheme>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
        Apply();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        styled.Clear();
        Apply();
    }

    private void Update()
    {
        if (Time.unscaledTime < nextRefresh) return;
        nextRefresh = Time.unscaledTime + 1.5f;
        Apply();
    }

    private void Apply()
    {
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (canvas.GetComponentInParent<CafeUiTag>(true) != null) continue;
            StyleTexts(canvas);
            StyleControls(canvas);
            StylePanels(canvas);
        }
    }

    private void StyleTexts(Canvas canvas)
    {
        foreach (TMP_Text text in canvas.GetComponentsInChildren<TMP_Text>(true))
        {
            if (!styled.Add(text.GetInstanceID())) continue;
            if (text.GetComponentInParent<CafeUiTag>(true) != null) continue;
            if (RetroGameFontRuntime.TmpFont != null) text.font = RetroGameFontRuntime.TmpFont;
            text.fontStyle |= FontStyles.Bold;
            // ドット絵フォント（Bitmap シェーダー）には縁取りが無く、outlineWidth を読むだけでエラーになる
            Material material = text.fontSharedMaterial;
            if (material != null && material.HasProperty(ShaderUtilities.ID_OutlineWidth))
            {
                text.outlineColor = new Color32(38, 26, 19, 230);
                text.outlineWidth = Mathf.Max(text.outlineWidth, 0.13f);
            }
            text.enableWordWrapping = true;
        }

        foreach (Text text in canvas.GetComponentsInChildren<Text>(true))
        {
            if (!styled.Add(text.GetInstanceID())) continue;
            if (text.GetComponentInParent<CafeUiTag>(true) != null) continue;
            if (RetroGameFontRuntime.LegacyFont != null) text.font = RetroGameFontRuntime.LegacyFont;
            text.fontStyle = FontStyle.Bold;
            Shadow shadow = text.GetComponent<Shadow>();
            if (shadow == null) shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.1f, 0.06f, 0.04f, 0.85f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }
    }

    private void StyleControls(Canvas canvas)
    {
        foreach (Selectable selectable in canvas.GetComponentsInChildren<Selectable>(true))
        {
            if (!styled.Add(selectable.GetInstanceID())) continue;
            if (selectable.GetComponentInParent<CafeUiTag>(true) != null) continue;
            ColorBlock colors = selectable.colors;
            colors.normalColor = new Color(CafeUi.Mocha.r, CafeUi.Mocha.g, CafeUi.Mocha.b, 0.97f);
            colors.highlightedColor = CafeUi.Caramel;
            colors.pressedColor = Color.Lerp(CafeUi.Caramel, CafeUi.Espresso, 0.35f);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = 0.08f;
            selectable.colors = colors;
            Graphic graphic = selectable.targetGraphic;
            if (graphic != null)
            {
                Outline outline = graphic.GetComponent<Outline>();
                if (outline == null) outline = graphic.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(Accent.r, Accent.g, Accent.b, 0.72f);
                outline.effectDistance = new Vector2(2f, -2f);
            }
        }
    }

    private void StylePanels(Canvas canvas)
    {
        foreach (Image image in canvas.GetComponentsInChildren<Image>(true))
        {
            if (!IsPanel(image.name) || !styled.Add(image.GetInstanceID())) continue;
            if (image.GetComponentInParent<CafeUiTag>(true) != null) continue;
            if (image.sprite == null && image.color.a > 0.25f)
            {
                image.color = new Color(Ink.r, Ink.g, Ink.b, image.color.a);
                image.sprite = GetRoundedPanelSprite();
                image.type = Image.Type.Sliced;
            }
            Outline outline = image.GetComponent<Outline>();
            if (outline == null) outline = image.gameObject.AddComponent<Outline>();
            bool soft = image.name.ToLowerInvariant().Contains("ruru") || image.name.ToLowerInvariant().Contains("pink");
            Color accent = soft ? SoftAccent : Accent;
            outline.effectColor = new Color(accent.r, accent.g, accent.b, 0.38f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }
    }

    private static bool IsPanel(string name)
    {
        string value = name.ToLowerInvariant();
        return value.Contains("panel") || value.Contains("card") || value.Contains("window") ||
               value.Contains("hud") || value.Contains("frame") || value.Contains("background");
    }

    private static Sprite GetRoundedPanelSprite()
    {
        if (roundedPanelSprite != null) return roundedPanelSprite;
        const int size = 64;
        const float radius = 14f;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        texture.filterMode = FilterMode.Bilinear;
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
        roundedPanelSprite = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return roundedPanelSprite;
    }
}
