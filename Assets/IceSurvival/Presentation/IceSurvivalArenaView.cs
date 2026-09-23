using System;
using System.Collections.Generic;
using System.Reflection;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class IceSurvivalArenaView : MonoBehaviour
{
    [SerializeField] private IceSurvivalManager board;
    [SerializeField] private Material accentMaterial;
    [SerializeField] private TMP_FontAsset hudFont;
    [SerializeField] private bool useColorfulSpace = true;

    private Canvas canvas;
    private TMP_Text clockText;
    private TMP_Text kuroeInfoText;
    private TMP_Text ruruInfoText;
    private TMP_Text urgencyText;
    private Image timeBadgeImage;
    private Image kuroeWarningEdge;
    private Image ruruWarningEdge;
    private ScoreCard kuroeScoreCard, ruruScoreCard;
    private float nextScorePoll;
    private sealed class ScoreCard
    {
        public TMP_Text number, status, gain;
        public RectTransform root;
        public Image border, share;
        public Color accent;
        public int value = -1;
        public double displayed, from;
        public float changedAt, gainUntil;
    }
    private TMP_Text announcement;
    private TMP_Text hint;
    private TMP_Text resultTitle;
    private Image resultBorder;
    private AudioSource victoryAudio;
    private AudioClip victoryClip;
    private GameObject banner;
    private GameObject interferenceBanner;
    private TMP_Text interferenceText;
    private float interferenceUntil;

    private Color ambient;
    private AmbientMode ambientMode;
    private bool fog, active;
    private Camera camera;
    private CameraClearFlags clearFlags;
    private Color background;
    private Material previousSkybox;
    private Material gameSkybox;
    private GameObject colorfulSpaceDome;
    private GameObject colorfulSpaceBands;
    private Material colorfulSpaceMaterial;
    private Texture2D colorfulSpaceTexture;
    private readonly List<Material> colorfulSpaceBandMaterials = new List<Material>();
    private UniversalAdditionalCameraData cameraData;
    private bool postProcessing;
    private Volume arenaVolume;

    private float animTimer;
    private int lastCountdownNumber = -1;
    private IceRoundState lastState;

    private static readonly Color Cyan = new Color(0.25f, 0.85f, 1f);
    private static readonly Color Pink = new Color(1f, 0.45f, 0.7f);
    private static Sprite browserCardSprite;

    public void Configure(IceSurvivalManager owner) => board = owner;

    private void Awake()
    {
        if (board == null) board = GetComponent<IceSurvivalManager>();
        CreateHud();
        CreateStage();
        victoryClip = Resources.Load<AudioClip>("IceVictory");
        GameObject audioObject = new GameObject("Victory Audio");
        audioObject.transform.SetParent(transform, false);
        victoryAudio = audioObject.AddComponent<AudioSource>();
        victoryAudio.playOnAwake = false;
        victoryAudio.loop = false;
        victoryAudio.spatialBlend = 0f;
        // BGMより前に抜ける勝利ジングル。PlayOneShot側で減衰しないよう最大音量にする。
        victoryAudio.volume = 1f;
    }

    private void OnEnable()
    {
        if (board != null)
        {
            board.OnInterferenceTriggered += HandleInterference;
        }
    }

    private void OnDisable()
    {
        if (board != null)
        {
            board.OnInterferenceTriggered -= HandleInterference;
        }
        if (canvas != null) canvas.enabled = false;
        if (victoryAudio != null) victoryAudio.Stop();
        lastState = IceRoundState.Idle;
        RestoreCamera();
    }

    private void HandleInterference(string message)
    {
        if (interferenceText != null) interferenceText.text = message;
        interferenceUntil = Time.time + 2.8f;
    }

    public void Present(Camera target)
    {
        if (target == null) return;
        if (active)
        {
            ConfigureGameCamera(target);
            return;
        }
        camera = target;
        active = true;
        ambient = RenderSettings.ambientLight; ambientMode = RenderSettings.ambientMode; fog = RenderSettings.fog;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.24f, 0.28f, 0.36f);
        RenderSettings.fog = false;
        CreateColorfulSpace();
        clearFlags = camera.clearFlags; background = camera.backgroundColor;
        ConfigureGameCamera(camera);
        cameraData = camera.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData != null) { postProcessing = cameraData.renderPostProcessing; cameraData.renderPostProcessing = true; }
        if (arenaVolume != null) arenaVolume.weight = 1f;
    }

    /// <summary>分割画面を含むゲーム用カメラに、背景を描画するための共通設定を適用する。</summary>
    public void ConfigureGameCamera(Camera target)
    {
        if (target == null) return;
        // 既存シーンのカリング設定に依存すると、動的に生成した背景が描画されず黒一色になる。
        target.cullingMask = ~0;
        target.farClipPlane = Mathf.Max(target.farClipPlane, 180f);
        target.clearFlags = gameSkybox != null ? CameraClearFlags.Skybox : CameraClearFlags.SolidColor;
        // 万一ドームが描画対象外でも、配信画面が黒にならない予備色。
        target.backgroundColor = new Color(0.11f, 0.05f, 0.32f, 1f);
    }

    public void RestoreCamera()
    {
        if (!active) return;
        active = false;
        RenderSettings.ambientLight = ambient; RenderSettings.ambientMode = ambientMode; RenderSettings.fog = fog;
        RestoreSkybox();
        if (camera != null) { camera.clearFlags = clearFlags; camera.backgroundColor = background; }
        if (cameraData != null) cameraData.renderPostProcessing = postProcessing;
        if (arenaVolume != null) arenaVolume.weight = 0f;
    }

    private void CreateColorfulSpace()
    {
        previousSkybox = RenderSettings.skybox;
        if (gameSkybox != null) Destroy(gameSkybox);
        Material galaxy = Resources.Load<Material>("GalaxySky");
        if (galaxy != null && galaxy.shader != null && galaxy.shader.isSupported)
        {
            DestroyColorfulSpaceDome();
            gameSkybox = new Material(galaxy) { name = "Ice Survival Galaxy Panorama" };
            RenderSettings.skybox = gameSkybox;
            DynamicGI.UpdateEnvironment();
            return;
        }
        Shader skyboxShader = Shader.Find("Skybox/Procedural");
        if (skyboxShader != null)
        {
            gameSkybox = new Material(skyboxShader) { name = "Ice Survival Dark Space Skybox" };
            if (gameSkybox.HasProperty("_SkyTint")) gameSkybox.SetColor("_SkyTint", new Color(0.18f, 0.05f, 0.52f));
            if (gameSkybox.HasProperty("_GroundColor")) gameSkybox.SetColor("_GroundColor", new Color(0.03f, 0.16f, 0.35f));
            if (gameSkybox.HasProperty("_Exposure")) gameSkybox.SetFloat("_Exposure", 1.15f);
            RenderSettings.skybox = gameSkybox;
        }
        if (useColorfulSpace) CreateColorfulSpaceDome();
        DynamicGI.UpdateEnvironment();
    }

    private void CreateColorfulSpaceDome()
    {
        DestroyColorfulSpaceDome();
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        if (shader == null) return;

        colorfulSpaceDome = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        colorfulSpaceDome.name = "Ice Survival Colorful Space";
        colorfulSpaceDome.transform.SetParent(transform, false);
        colorfulSpaceDome.transform.localPosition = Vector3.zero;
        colorfulSpaceDome.transform.localScale = Vector3.one * 140f;
        Collider sphereCollider = colorfulSpaceDome.GetComponent<Collider>();
        if (sphereCollider != null) Destroy(sphereCollider);

        colorfulSpaceMaterial = new Material(shader) { name = "Ice Survival Colorful Space Material" };
        // テクスチャを使った球体の内側にする。単色マテリアルやHDRI設定に依存しない。
        colorfulSpaceTexture = CreateColorfulSpaceTexture();
        if (colorfulSpaceMaterial.HasProperty("_BaseMap")) colorfulSpaceMaterial.SetTexture("_BaseMap", colorfulSpaceTexture);
        if (colorfulSpaceMaterial.HasProperty("_MainTex")) colorfulSpaceMaterial.SetTexture("_MainTex", colorfulSpaceTexture);
        SetUnlitColor(colorfulSpaceMaterial, Color.white);
        if (colorfulSpaceMaterial.HasProperty("_Cull")) colorfulSpaceMaterial.SetFloat("_Cull", 1f);
        if (colorfulSpaceMaterial.HasProperty("_ZWrite")) colorfulSpaceMaterial.SetFloat("_ZWrite", 0f);
        Renderer sphereRenderer = colorfulSpaceDome.GetComponent<Renderer>();
        sphereRenderer.sharedMaterial = colorfulSpaceMaterial;
        sphereRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        sphereRenderer.receiveShadows = false;

        CreateColorfulSpaceBands(shader);
    }

    private static Texture2D CreateColorfulSpaceTexture()
    {
        const int width = 512;
        const int height = 256;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
        {
            name = "Ice Survival Colorful Space Gradient",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        {
            float latitude = y / (float)(height - 1);
            for (int x = 0; x < width; x++)
            {
                float longitude = x / (float)(width - 1);
                float hue = Mathf.Repeat(longitude + latitude * 0.22f + Mathf.Sin(longitude * Mathf.PI * 6f) * 0.035f, 1f);
                float value = Mathf.Lerp(0.62f, 1f, Mathf.Sin((latitude * 2.4f + longitude * 1.3f) * Mathf.PI) * 0.5f + 0.5f);
                pixels[y * width + x] = Color.HSVToRGB(hue, 0.7f, value);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }

    private void CreateColorfulSpaceBands(Shader shader)
    {
        colorfulSpaceBands = new GameObject("Ice Survival Aurora Space");
        colorfulSpaceBands.transform.SetParent(transform, false);
        Color[] colors =
        {
            new Color(1.0f, 0.08f, 0.35f), new Color(1.0f, 0.38f, 0.03f),
            new Color(1.0f, 0.88f, 0.05f), new Color(0.18f, 1.0f, 0.38f),
            new Color(0.05f, 0.72f, 1.0f), new Color(0.44f, 0.16f, 1.0f)
        };
        const float panelWidth = 12f;
        for (int i = 0; i < colors.Length; i++)
        {
            GameObject panel = GameObject.CreatePrimitive(PrimitiveType.Quad);
            panel.name = $"Aurora Panel {i + 1}";
            panel.transform.SetParent(colorfulSpaceBands.transform, false);
            panel.transform.localPosition = new Vector3((i - 2.5f) * panelWidth, 0f, 38f);
            panel.transform.localRotation = Quaternion.Euler(0f, 180f, 0f);
            panel.transform.localScale = new Vector3(panelWidth + 0.1f, 80f, 1f);
            Collider panelCollider = panel.GetComponent<Collider>();
            if (panelCollider != null) Destroy(panelCollider);

            Material panelMaterial = new Material(shader) { name = $"Ice Survival Aurora {i + 1}" };
            SetUnlitColor(panelMaterial, colors[i]);
            colorfulSpaceBandMaterials.Add(panelMaterial);
            Renderer panelRenderer = panel.GetComponent<Renderer>();
            panelRenderer.sharedMaterial = panelMaterial;
            panelRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            panelRenderer.receiveShadows = false;
        }
    }

    private static void SetUnlitColor(Material material, Color color)
    {
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
    }

    private void RestoreSkybox()
    {
        if (RenderSettings.skybox == gameSkybox)
            RenderSettings.skybox = previousSkybox;
        if (gameSkybox != null)
        {
            Destroy(gameSkybox);
            gameSkybox = null;
        }
        previousSkybox = null;
        DestroyColorfulSpaceDome();
        DynamicGI.UpdateEnvironment();
    }

    private void DestroyColorfulSpaceDome()
    {
        if (colorfulSpaceDome != null) Destroy(colorfulSpaceDome);
        colorfulSpaceDome = null;
        if (colorfulSpaceBands != null) Destroy(colorfulSpaceBands);
        colorfulSpaceBands = null;
        if (colorfulSpaceMaterial != null) Destroy(colorfulSpaceMaterial);
        colorfulSpaceMaterial = null;
        if (colorfulSpaceTexture != null) Destroy(colorfulSpaceTexture);
        colorfulSpaceTexture = null;
        foreach (Material material in colorfulSpaceBandMaterials)
            if (material != null) Destroy(material);
        colorfulSpaceBandMaterials.Clear();
    }

    private static float SpringEaseOut(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - Mathf.Exp(-6.5f * t) * Mathf.Cos(14f * t);
    }

    private void Update()
    {
        if (board == null || canvas == null) return;
        canvas.enabled = board.IsRunning;
        if (!board.IsRunning)
        {
            if (victoryAudio != null) victoryAudio.Stop();
            lastState = IceRoundState.Idle;
            return;
        }

        float remaining = board.RoundTimeRemaining;
        int totalSeconds = Mathf.CeilToInt(remaining);
        int mins = totalSeconds / 60;
        int secs = totalSeconds % 60;
        clockText.text = $"{mins:00}:{secs:00}";

        bool finalMinute = board.State == IceRoundState.Playing && remaining <= 60f;
        urgencyText.text = finalMinute ? "FINAL 60 SECONDS!" : "TIME LEFT";
        float timerPulse = finalMinute ? 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f) : 0f;
        Color timerDanger = Color.Lerp(new Color(0.07f, 0.12f, 0.2f, 1f), new Color(0.72f, 0.03f, 0.04f, 1f), timerPulse);
        timeBadgeImage.color = timerDanger;
        clockText.color = finalMinute ? Color.Lerp(Color.white, new Color(1f, 0.82f, 0.15f), timerPulse) : Color.white;
        clockText.rectTransform.localScale = Vector3.one * (finalMinute ? Mathf.Lerp(1f, 1.09f, timerPulse) : 1f);

        // 各プレイヤーの現在層表示
        int kuroeLayer = board.GetPlayerLayer(0);
        int ruruLayer = board.GetPlayerLayer(1);
        kuroeInfoText.text = $"KUROE  ·  LAYER {kuroeLayer:00} / {board.LayerCount:00}";
        ruruInfoText.text = $"RURU  ·  LAYER {ruruLayer:00} / {board.LayerCount:00}";
        UpdateDangerState(kuroeLayer, ruruLayer);
        UpdateScoreCards();

        if (lastState != board.State)
        {
            lastState = board.State;
            animTimer = 0f;
            lastCountdownNumber = -1;
            if (board.State == IceRoundState.Result && board.Winner >= 0 && victoryClip != null)
                victoryAudio.PlayOneShot(victoryClip);
            else if (board.State != IceRoundState.Result) victoryAudio.Stop();
        }

        banner.SetActive(board.State != IceRoundState.Playing);
        if (banner.activeSelf)
        {
            if (board.State == IceRoundState.Countdown)
            {
                int currentSec = Mathf.CeilToInt(board.StateSeconds);
                if (currentSec != lastCountdownNumber)
                {
                    lastCountdownNumber = currentSec;
                    animTimer = 0f;
                }
                announcement.text = currentSec.ToString();
                resultTitle.text = "GET READY";
                resultBorder.color = Cyan;
                announcement.color = Color.white;
                hint.text = "ICE SURVIVAL  ·  STAY ON THE PLATFORM";
            }
            else if (board.State == IceRoundState.Result)
            {
                announcement.text = board.Winner < 0 ? "DRAW" : board.Winner == 0 ? "KUROE" : "RURU";
                announcement.color = board.Winner < 0 ? Color.white : board.Winner == 0 ? Cyan : Pink;
                resultTitle.text = board.Winner < 0 ? "ROUND COMPLETE" : "VICTORY!";
                resultBorder.color = announcement.color;
                hint.text = board.Winner < 0 ? "EVEN MATCH" : $"ROUND WINNER   /   TOTAL WINS  {(board.Winner == 0 ? board.KuroeWins : board.RuruWins):N0}";
            }

            animTimer += Time.unscaledDeltaTime;
            float springScale = SpringEaseOut(animTimer / 0.75f);
            if (board.State == IceRoundState.Result && animTimer > 0.75f)
                springScale = 1f + 0.025f * Mathf.Sin((animTimer - 0.75f) * Mathf.PI * 2f);
            banner.transform.localScale = Vector3.one * springScale;
        }
        else
        {
            banner.transform.localScale = Vector3.zero;
        }

        // 妨害テロップ
        if (interferenceBanner != null && interferenceText != null)
        {
            if (Time.time < interferenceUntil)
            {
                interferenceBanner.SetActive(true);
                float t = Mathf.Clamp01((Time.time - (interferenceUntil - 2.8f)) / 0.4f);
                interferenceBanner.transform.localScale = Vector3.one * SpringEaseOut(t);
            }
            else
            {
                interferenceBanner.SetActive(false);
            }
        }

        // 【テスト用キー入力: 妨害は爆弾のみ！】
        // [1]: クロエに爆弾投下 / [2]: ルルに爆弾投下
        if (board.IsRunning && board.State == IceRoundState.Playing)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1)) board.TriggerBombInterference(0, "Viewer_A");
            if (Input.GetKeyDown(KeyCode.Alpha2)) board.TriggerBombInterference(1, "Viewer_B");
        }
    }

    private void CreateHud()
    {
        GameObject root = new GameObject("Portrait Browser Game HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
        root.transform.SetParent(transform, false);
        canvas = root.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 180;

        CanvasScaler scaler = root.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920);
        // The stream is composed for a 9:16 phone frame. Width-based scaling
        // keeps cards inside the safe horizontal area even in an editor preview.
        scaler.matchWidthOrHeight = 0f;

        // Unity-only mini-game HUD. It sits on the middle-right so the lower
        // left remains clear for the live chat panel.
        // 分割境界へ情報を集約し、各カメラの中央を空ける。
        RectTransform statusStack = Panel(root.transform, "GameStatusStack", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1024, 104), new Color(0.008f, 0.018f, 0.04f, 0.97f));
        kuroeInfoText = Label(statusStack, "KuroeInfo", new Vector2(-325f, 0), new Vector2(330, 58), 26, Cyan);
        kuroeInfoText.fontStyle = FontStyles.Bold;

        RectTransform timeBadge = Panel(statusStack, "TimeBadge", new Vector2(0.5f, 0.5f), new Vector2(0, 7), new Vector2(230, 90), new Color(0.07f, 0.12f, 0.2f, 1f));
        timeBadgeImage = timeBadge.GetComponent<Image>();
        urgencyText = Label(timeBadge, "Urgency", new Vector2(0, 28), new Vector2(210, 22), 15, new Color(1f, 0.84f, 0.35f));
        urgencyText.text = "TIME LEFT";
        urgencyText.fontStyle = FontStyles.Bold;
        clockText = Label(timeBadge, "Clock", new Vector2(0, -8), new Vector2(216, 58), 49, Color.white);
        clockText.fontStyle = FontStyles.Bold;

        ruruInfoText = Label(statusStack, "RuruInfo", new Vector2(325f, 0), new Vector2(330, 58), 26, Pink);
        ruruInfoText.fontStyle = FontStyles.Bold;

        CreateParticipationCallToAction(root.transform);
        CreateWarningEdges(root.transform);

        // 配信バッジと字幕の中央領域を空け、左右上端に累計スコアを常設する。
        // 英語字幕は上端105pxから始まるので、影も含めて100px以内に収める。
        kuroeScoreCard = CreateScoreCard(root.transform, "KUROE", new Vector2(0f, 1f), new Vector2(210f, -50f), Cyan);
        ruruScoreCard = CreateScoreCard(root.transform, "RURU", new Vector2(1f, 1f), new Vector2(-210f, -50f), Pink);

        RectTransform notice = Panel(root.transform, "Announcement", new Vector2(0.5f, 0.5f), new Vector2(0, 190f), new Vector2(780, 248), Cyan);
        resultBorder = notice.GetComponent<Image>();
        Panel(notice, "Result Background", Vector2.one * 0.5f, Vector2.zero, new Vector2(772, 240), new Color(0.008f, 0.018f, 0.04f, 0.98f));
        notice.pivot = new Vector2(0.5f, 0.5f);
        banner = notice.gameObject;
        resultTitle = Label(notice, "Victory Title", new Vector2(0, 80), new Vector2(700, 38), 30, new Color(1f, 0.83f, 0.4f));
        resultTitle.fontStyle = FontStyles.Bold;
        announcement = Label(notice, "Result", new Vector2(0, 7), new Vector2(700, 104), 84, Color.white);
        announcement.fontStyle = FontStyles.Bold;
        hint = Label(notice, "Hint", new Vector2(0, -80), new Vector2(716, 36), 23, Color.white);

        RectTransform interPanel = Panel(root.transform, "InterferenceNotice", new Vector2(0.5f, 0.5f), new Vector2(0, -65f), new Vector2(760, 48), new Color(0.25f, 0.035f, 0.03f, 0.97f));
        interPanel.pivot = new Vector2(0.5f, 0.5f);
        interferenceBanner = interPanel.gameObject;
        interferenceText = Label(interPanel, "InterText", Vector2.zero, new Vector2(716, 42), 23, new Color(1f, 0.84f, 0.6f));
        interferenceText.enableAutoSizing = true;
        interferenceText.fontSizeMin = 16;
        interferenceText.fontSizeMax = 23;
        interferenceText.fontStyle = FontStyles.Bold;
        interferenceBanner.SetActive(false);
    }

    private void CreateParticipationCallToAction(Transform parent)
    {
        RectTransform cta = Panel(parent, "Gift Bomb Call To Action", new Vector2(0.5f, 0f), new Vector2(0, 178f), new Vector2(900, 126), new Color(0.01f, 0.02f, 0.06f, 0.96f));
        Panel(cta, "CTA Accent", new Vector2(0.5f, 1f), Vector2.zero, new Vector2(860, 5), new Color(1f, 0.22f, 0.35f, 1f));
        TMP_Text heading = Label(cta, "CTA Heading", new Vector2(0, 36), new Vector2(850, 38), 30, new Color(1f, 0.86f, 0.25f));
        heading.text = "SEND A GIFT  •  DROP A BOMB!";
        heading.fontStyle = FontStyles.Bold;
        TMP_Text actions = Label(cta, "CTA Actions", new Vector2(0, -18), new Vector2(850, 60), 24, Color.white);
        actions.text = "SEND A ROSE → BOMB RURU'S FLOOR!\nSEND A TIKTOK GIFT → BOMB KUROE'S FLOOR!";
        actions.fontStyle = FontStyles.Bold;
        actions.enableAutoSizing = true;
        actions.fontSizeMin = 19;
        actions.fontSizeMax = 24;
    }

    private void CreateWarningEdges(Transform parent)
    {
        kuroeWarningEdge = Panel(parent, "Kuroe Danger Edge", new Vector2(0f, 0.5f), new Vector2(8, 0), new Vector2(16, 1880), Color.clear).GetComponent<Image>();
        ruruWarningEdge = Panel(parent, "Ruru Danger Edge", new Vector2(1f, 0.5f), new Vector2(-8, 0), new Vector2(16, 1880), Color.clear).GetComponent<Image>();
    }

    private void UpdateDangerState(int kuroeLayer, int ruruLayer)
    {
        float kuroeDanger = 1f - Mathf.InverseLerp(1f, board.LayerCount, kuroeLayer);
        float ruruDanger = 1f - Mathf.InverseLerp(1f, board.LayerCount, ruruLayer);
        Color safeLayerColor = new Color(0.45f, 0.9f, 1f, 1f);
        Color dangerRed = new Color(1f, 0.08f, 0.04f, 1f);
        // Layer colour represents danger only, so equal layers always have
        // exactly the same colour regardless of the character accent colour.
        kuroeInfoText.color = Color.Lerp(safeLayerColor, dangerRed, Mathf.SmoothStep(0f, 1f, kuroeDanger));
        ruruInfoText.color = Color.Lerp(safeLayerColor, dangerRed, Mathf.SmoothStep(0f, 1f, ruruDanger));

        bool kuroeInDanger = kuroeLayer <= Mathf.CeilToInt(board.LayerCount * 0.35f) && kuroeLayer <= ruruLayer;
        bool ruruInDanger = ruruLayer <= Mathf.CeilToInt(board.LayerCount * 0.35f) && ruruLayer <= kuroeLayer;
        float pulse = 0.35f + 0.65f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 9f));
        kuroeWarningEdge.color = kuroeInDanger ? new Color(1f, 0.03f, 0.02f, pulse) : Color.clear;
        ruruWarningEdge.color = ruruInDanger ? new Color(1f, 0.03f, 0.02f, pulse) : Color.clear;
    }

    private void UpdateScoreCards()
    {
        if (kuroeScoreCard == null || ruruScoreCard == null) return;
        if (Time.unscaledTime >= nextScorePoll)
        {
            nextScorePoll = Time.unscaledTime + 0.2f;
            int kuroe = board != null ? Mathf.Max(0, board.KuroeWins) : 0;
            int ruru = board != null ? Mathf.Max(0, board.RuruWins) : 0;
            RefreshScoreCard(kuroeScoreCard, kuroe, ruru);
            RefreshScoreCard(ruruScoreCard, ruru, kuroe);
        }
        AnimateScoreCard(kuroeScoreCard);
        AnimateScoreCard(ruruScoreCard);
    }

    private ScoreCard CreateScoreCard(Transform parent, string name, Vector2 anchor, Vector2 position, Color accent)
    {
        Panel(parent, name + " Score Shadow", anchor, position + new Vector2(0, -3), new Vector2(366, 94), new Color(0, 0, 0, 0.32f));
        RectTransform root = Panel(parent, name + " Total Score", anchor, position, new Vector2(360, 90), accent * new Color(1, 1, 1, 0.6f));
        Panel(root, "Glass", Vector2.one * 0.5f, Vector2.zero, new Vector2(356, 86), new Color(0.008f, 0.018f, 0.04f, 0.98f));
        Panel(root, "Top Highlight", Vector2.one * 0.5f, new Vector2(0, 41), new Vector2(260, 2), new Color(accent.r, accent.g, accent.b, 0.7f));
        TMP_Text nameText = Label(root, "Name", new Vector2(-87, 27), new Vector2(146, 24), 21, accent);
        nameText.text = name;
        nameText.fontStyle = FontStyles.Bold;
        nameText.alignment = TextAlignmentOptions.Left;
        TMP_Text caption = Label(root, "Caption", new Vector2(86, 27), new Vector2(148, 22), 16, new Color(0.8f, 0.85f, 0.94f));
        caption.text = "TOTAL WINS";
        var card = new ScoreCard { root = root, accent = accent, border = root.GetComponent<Image>() };
        card.number = Label(root, "Total", new Vector2(-55, 0), new Vector2(210, 36), 34, Color.white);
        card.number.fontStyle = FontStyles.Bold;
        card.number.alignment = TextAlignmentOptions.Left;
        card.number.enableAutoSizing = true;
        card.number.fontSizeMin = 20;
        card.number.fontSizeMax = 34;
        card.number.textWrappingMode = TextWrappingModes.NoWrap;
        card.number.text = "0";
        card.gain = Label(root, "Added", new Vector2(104, 0), new Vector2(68, 30), 16, accent);
        card.gain.enableAutoSizing = true;
        card.gain.fontSizeMin = 9;
        card.gain.fontSizeMax = 16;
        card.status = Label(root, "Lead", new Vector2(0, -25), new Vector2(320, 20), 16, accent);
        card.status.enableAutoSizing = true;
        card.status.fontSizeMin = 10;
        card.status.fontSizeMax = 16;
        card.status.textWrappingMode = TextWrappingModes.NoWrap;
        card.status.alignment = TextAlignmentOptions.Left;
        RectTransform rail = Panel(root, "Share Track", Vector2.one * 0.5f, new Vector2(0, -38), new Vector2(266, 3), new Color(0.12f, 0.18f, 0.25f));
        card.share = Panel(rail, "Share", Vector2.one * 0.5f, Vector2.zero, new Vector2(266, 3), accent).GetComponent<Image>();
        card.share.type = Image.Type.Filled;
        card.share.fillMethod = Image.FillMethod.Horizontal;
        card.share.fillAmount = 0.5f;
        return card;
    }

    private static void RefreshScoreCard(ScoreCard card, int value, int opponent)
    {
        if (value != card.value)
        {
            bool first = card.value < 0;
            if (!first && value > card.value)
            {
                card.gain.text = $"+{value - card.value:N0}";
                card.gainUntil = Time.unscaledTime + 1.6f;
            }
            else card.gainUntil = 0f;
            card.from = first ? value : card.displayed;
            card.value = value;
            card.changedAt = Time.unscaledTime;
        }
        long gap = (long)value - opponent;
        card.status.text = gap == 0 ? "EVEN MATCH" : gap > 0 ? $"LEADING  +{gap:N0}" : $"TO LEAD  {(-gap + 1):N0}";
        card.status.color = gap > 0 ? new Color(1f, 0.82f, 0.4f) : card.accent;
        card.border.color = new Color(card.accent.r, card.accent.g, card.accent.b, gap > 0 ? 0.95f : 0.4f);
        double total = (double)value + opponent;
        card.share.fillAmount = total > 0 ? (float)(value / total) : 0.5f;
    }

    private static void AnimateScoreCard(ScoreCard card)
    {
        float t = Mathf.Clamp01((Time.unscaledTime - card.changedAt) / 0.65f);
        card.displayed = card.from + (card.value - card.from) * (1f - Mathf.Pow(1f - t, 3f));
        card.number.SetText(Math.Round(card.displayed).ToString("N0"));
        bool gaining = Time.unscaledTime < card.gainUntil;
        card.gain.gameObject.SetActive(gaining);
        if (gaining)
        {
            card.gain.alpha = Mathf.Clamp01((card.gainUntil - Time.unscaledTime) / 0.5f);
            card.number.rectTransform.localScale = Vector3.one * (1f + Mathf.Sin(t * Mathf.PI) * 0.045f);
        }
        else card.number.rectTransform.localScale = Vector3.one;
    }

    private TMP_Text Label(Transform parent, string name, Vector2 pos, Vector2 size, int fontSize, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        RectTransform rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        var text = go.GetComponent<TextMeshProUGUI>();
        if (hudFont != null) text.font = hudFont;
        text.fontSize = fontSize;
        text.alignment = TextAlignmentOptions.Center;
        text.color = color;
        text.raycastTarget = false;
        return text;
    }

    private static RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = rt.anchorMax = anchor;
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = pos;
        rt.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.sprite = GetBrowserCardSprite();
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return rt;
    }

    private static Sprite GetBrowserCardSprite()
    {
        if (browserCardSprite != null) return browserCardSprite;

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
                float alpha = Mathf.Clamp01(radius - distance + 0.5f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }
        }
        texture.SetPixels(pixels);
        texture.Apply();
        browserCardSprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
        return browserCardSprite;
    }

    private void CreateStage()
    {
        var lightRoot = new GameObject("Ice Arena Key");
        lightRoot.transform.SetParent(transform, false);
        Light light = lightRoot.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 0.88f;
        light.color = new Color(0.92f, 0.95f, 1f);
        light.shadows = LightShadows.Soft;
        lightRoot.transform.rotation = Quaternion.Euler(48, -30, 0);

        arenaVolume = lightRoot.AddComponent<Volume>();
        arenaVolume.isGlobal = true;
        arenaVolume.weight = 0f;
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Ice Arena Profile";

        Bloom bloom = profile.Add<Bloom>();
        bloom.intensity.Override(0.35f);
        bloom.threshold.Override(1.35f);
        bloom.scatter.Override(0.60f);
        bloom.tint.Override(new Color(0.9f, 0.95f, 1f));

        Vignette vignette = profile.Add<Vignette>();
        vignette.intensity.Override(0.20f);
        vignette.smoothness.Override(0.8f);
        vignette.color.Override(new Color(0.01f, 0.05f, 0.15f));

        Tonemapping tonemap = profile.Add<Tonemapping>();
        tonemap.mode.Override(TonemappingMode.ACES);

        arenaVolume.sharedProfile = profile;
    }

    private void OnDestroy()
    {
        RestoreCamera();
        if (arenaVolume != null && arenaVolume.sharedProfile != null) Destroy(arenaVolume.sharedProfile);
    }
}
