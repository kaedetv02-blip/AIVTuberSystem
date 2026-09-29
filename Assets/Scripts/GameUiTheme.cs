using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DefaultExecutionOrder(9000)]
public sealed class GameUiTheme : MonoBehaviour
{
    private static readonly Color Blurple = new Color(0.345f, 0.396f, 0.949f, 1f);
    private static readonly Color Lavender = new Color(0.68f, 0.7f, 1f, 1f);
    private static readonly Color Ink = new Color(0.118f, 0.122f, 0.133f, 0.96f);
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
            if (RetroGameFontRuntime.TmpFont != null) text.font = RetroGameFontRuntime.TmpFont;
            text.fontStyle |= FontStyles.Bold;
            text.outlineColor = new Color32(12, 13, 16, 230);
            text.outlineWidth = Mathf.Max(text.outlineWidth, 0.13f);
            text.enableWordWrapping = true;
        }

        foreach (Text text in canvas.GetComponentsInChildren<Text>(true))
        {
            if (!styled.Add(text.GetInstanceID())) continue;
            if (RetroGameFontRuntime.LegacyFont != null) text.font = RetroGameFontRuntime.LegacyFont;
            text.fontStyle = FontStyle.Bold;
            Shadow shadow = text.GetComponent<Shadow>();
            if (shadow == null) shadow = text.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0.03f, 0.03f, 0.04f, 0.92f);
            shadow.effectDistance = new Vector2(2f, -2f);
        }
    }

    private void StyleControls(Canvas canvas)
    {
        foreach (Selectable selectable in canvas.GetComponentsInChildren<Selectable>(true))
        {
            if (!styled.Add(selectable.GetInstanceID())) continue;
            ColorBlock colors = selectable.colors;
            colors.normalColor = new Color(0.17f, 0.18f, 0.2f, 0.97f);
            colors.highlightedColor = new Color(0.345f, 0.396f, 0.949f, 1f);
            colors.pressedColor = new Color(0.27f, 0.31f, 0.78f, 1f);
            colors.selectedColor = colors.highlightedColor;
            colors.fadeDuration = 0.08f;
            selectable.colors = colors;
            Graphic graphic = selectable.targetGraphic;
            if (graphic != null)
            {
                Outline outline = graphic.GetComponent<Outline>();
                if (outline == null) outline = graphic.gameObject.AddComponent<Outline>();
                outline.effectColor = new Color(Blurple.r, Blurple.g, Blurple.b, 0.72f);
                outline.effectDistance = new Vector2(2f, -2f);
            }
        }
    }

    private void StylePanels(Canvas canvas)
    {
        foreach (Image image in canvas.GetComponentsInChildren<Image>(true))
        {
            if (!IsPanel(image.name) || !styled.Add(image.GetInstanceID())) continue;
            if (image.sprite == null && image.color.a > 0.25f)
            {
                image.color = new Color(Ink.r, Ink.g, Ink.b, image.color.a);
                image.sprite = GetRoundedPanelSprite();
                image.type = Image.Type.Sliced;
            }
            Outline outline = image.GetComponent<Outline>();
            if (outline == null) outline = image.gameObject.AddComponent<Outline>();
            bool soft = image.name.ToLowerInvariant().Contains("ruru") || image.name.ToLowerInvariant().Contains("pink");
            Color accent = soft ? Lavender : Blurple;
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
