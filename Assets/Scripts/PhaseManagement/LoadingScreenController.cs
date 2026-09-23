using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class LoadingScreenController : MonoBehaviour
{
    private static LoadingScreenController instance;
    private Canvas canvas;
    private Image fadeImage;
    private RectTransform bannerRoot;
    private Image bannerBg;
    private Image topBar;
    private Image bottomBar;
    private TextMeshProUGUI mainTitleText;
    private TextMeshProUGUI subTitleText;
    private AudioSource audioSource;
    private AudioClip swooshInSound;
    private AudioClip swooshOutSound;

    public static LoadingScreenController Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("LoadingScreenController");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<LoadingScreenController>();
                instance.InitializeUI();
                instance.InitializeSound();
            }
            return instance;
        }
    }

    private void InitializeSound()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;

        // シネマティックなスウッシュ・トランジション音の自動合成
        const int rate = 22050;
        float[] inSamples = new float[ rate / 2 ]; // 0.5s
        for (int i = 0; i < inSamples.Length; i++)
        {
            float t = (float)i / inSamples.Length;
            float freq = Mathf.Lerp(120f, 480f, t);
            float env = Mathf.Sin(t * Mathf.PI);
            inSamples[i] = Mathf.Sin(i * freq * 2f * Mathf.PI / rate) * env * 0.22f;
        }
        swooshInSound = AudioClip.Create("SwooshIn", inSamples.Length, 1, rate, false);
        swooshInSound.SetData(inSamples, 0);

        float[] outSamples = new float[ rate / 2 ];
        for (int i = 0; i < outSamples.Length; i++)
        {
            float t = (float)i / outSamples.Length;
            float freq = Mathf.Lerp(380f, 90f, t);
            float env = Mathf.Sin(t * Mathf.PI);
            outSamples[i] = Mathf.Sin(i * freq * 2f * Mathf.PI / rate) * env * 0.18f;
        }
        swooshOutSound = AudioClip.Create("SwooshOut", outSamples.Length, 1, rate, false);
        swooshOutSound.SetData(outSamples, 0);
    }

    private void InitializeUI()
    {
        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 999;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        scaler.matchWidthOrHeight = 0f;
        gameObject.AddComponent<GraphicRaycaster>();

        GameObject bg = new GameObject("FadeBackground");
        bg.transform.SetParent(transform, false);
        fadeImage = bg.AddComponent<Image>();
        fadeImage.color = new Color(0.015f, 0.02f, 0.035f, 0);
        RectTransform rt = bg.GetComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.sizeDelta = Vector2.zero;

        // 中央のシネマティックバナー
        GameObject banner = new GameObject("TransitionBanner");
        banner.transform.SetParent(bg.transform, false);
        bannerRoot = banner.AddComponent<RectTransform>();
        bannerRoot.anchorMin = new Vector2(0f, 0.5f);
        bannerRoot.anchorMax = new Vector2(1f, 0.5f);
        bannerRoot.pivot = new Vector2(0.5f, 0.5f);
        bannerRoot.sizeDelta = new Vector2(0, 320);

        bannerBg = banner.AddComponent<Image>();
        bannerBg.color = new Color(0.01f, 0.015f, 0.025f, 0.96f);

        // ネオンライン（上）
        GameObject tBar = new GameObject("TopBar");
        tBar.transform.SetParent(banner.transform, false);
        topBar = tBar.AddComponent<Image>();
        RectTransform tRt = tBar.GetComponent<RectTransform>();
        tRt.anchorMin = new Vector2(0, 1);
        tRt.anchorMax = new Vector2(1, 1);
        tRt.sizeDelta = new Vector2(0, 6);
        tRt.anchoredPosition = new Vector2(0, -3);

        // ネオンライン（下）
        GameObject bBar = new GameObject("BottomBar");
        bBar.transform.SetParent(banner.transform, false);
        bottomBar = bBar.AddComponent<Image>();
        RectTransform bRt = bBar.GetComponent<RectTransform>();
        bRt.anchorMin = new Vector2(0, 0);
        bRt.anchorMax = new Vector2(1, 0);
        bRt.sizeDelta = new Vector2(0, 6);
        bRt.anchoredPosition = new Vector2(0, 3);

        // メインタイトル
        GameObject txt = new GameObject("MainTitle");
        txt.transform.SetParent(banner.transform, false);
        mainTitleText = txt.AddComponent<TextMeshProUGUI>();
        mainTitleText.fontSize = 84;
        mainTitleText.alignment = TextAlignmentOptions.Center;
        mainTitleText.fontStyle = FontStyles.Bold;
        mainTitleText.characterSpacing = 8f;
        RectTransform txtRt = txt.GetComponent<RectTransform>();
        txtRt.anchorMin = new Vector2(0, 0.5f);
        txtRt.anchorMax = new Vector2(1, 0.5f);
        txtRt.anchoredPosition = new Vector2(0, 25);
        txtRt.sizeDelta = new Vector2(0, 110);

        // サブタイトル
        GameObject sub = new GameObject("SubTitle");
        sub.transform.SetParent(banner.transform, false);
        subTitleText = sub.AddComponent<TextMeshProUGUI>();
        subTitleText.fontSize = 28;
        subTitleText.alignment = TextAlignmentOptions.Center;
        subTitleText.characterSpacing = 12f;
        subTitleText.color = new Color(0.7f, 0.8f, 0.9f, 0.85f);
        RectTransform subRt = sub.GetComponent<RectTransform>();
        subRt.anchorMin = new Vector2(0, 0.5f);
        subRt.anchorMax = new Vector2(1, 0.5f);
        subRt.anchoredPosition = new Vector2(0, -55);
        subRt.sizeDelta = new Vector2(0, 50);

        canvas.enabled = false;
    }

    public void TransitionToPhase(string phaseName, Action onDarkScreen)
    {
        StartCoroutine(TransitionRoutine(phaseName, onDarkScreen));
    }

    private IEnumerator TransitionRoutine(string phaseName, Action onDarkScreen)
    {
        canvas.enabled = true;
        bool isGame = phaseName == "GamePhase";

        Color themeColor = isGame ? new Color(0.2f, 0.85f, 1f) : new Color(1f, 0.45f, 0.75f);
        topBar.color = bottomBar.color = themeColor;
        mainTitleText.color = themeColor;
        mainTitleText.text = isGame ? "SURVIVAL BATTLE" : "REST & TALK";
        subTitleText.text = isGame ? "DODGE THE RED ICE  /  LAST ONE STANDING" : "STUDIO CHAT  /  AFTER MATCH TALK";

        if (audioSource != null && swooshInSound != null) audioSource.PlayOneShot(swooshInSound, 0.6f);

        float duration = 0.45f;
        float elapsed = 0f;

        // フェードイン＆バナースライドイン（拡大オーバーシュート）
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = 1f - Mathf.Pow(1f - t, 3f); // EaseOutCubic
            fadeImage.color = new Color(0.012f, 0.016f, 0.03f, t * 0.98f);
            bannerRoot.localScale = new Vector3(1f, Mathf.Lerp(0f, 1f, ease), 1f);
            yield return null;
        }

        fadeImage.color = new Color(0.012f, 0.016f, 0.03f, 1f);
        bannerRoot.localScale = Vector3.one;

        // フェーズ変更コールバック実行
        onDarkScreen?.Invoke();

        // 画面切り替えの保持（1.2秒じっくり見せる）
        yield return new WaitForSeconds(1.2f);

        if (audioSource != null && swooshOutSound != null) audioSource.PlayOneShot(swooshOutSound, 0.5f);

        // フェードアウト＆バナースライドアウト
        elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = t * t; // EaseInQuad
            fadeImage.color = new Color(0.012f, 0.016f, 0.03f, (1f - t));
            bannerRoot.localScale = new Vector3(1f, Mathf.Lerp(1f, 0f, ease), 1f);
            yield return null;
        }

        fadeImage.color = new Color(0, 0, 0, 0);
        bannerRoot.localScale = Vector3.zero;
        canvas.enabled = false;
    }
}
