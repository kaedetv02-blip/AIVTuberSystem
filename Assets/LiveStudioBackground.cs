using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 昼下がりの「猫カフェ」背景。ソファだけ残して、まわりをプログラムで組み立てる。
/// 木の床・クリーム色の漆喰壁と腰板・外の景色が流れる大きな窓（カーテン・窓辺の猫）・キャットタワー・
/// 壁の棚とキャットステップ・黒板の看板・ペンダントライト・電球のガーランド・観葉植物・くつろぐ猫たち。
/// 猫は呼吸し、しっぽを揺らし、ときどき首をかしげる。窓から差しこむ光は、窓の外の時間帯（昼→夕焼け→夕暮れ）に合わせて変わる。
/// このオブジェクトの位置が床の中心（ソファの真下）、向き（+Z）がカメラから見て奥の方向。位置と向きはインストーラーが自動で決める。
/// （クラス名は以前のライブスタジオ版と同じ。シーンに置いたものをそのまま作り直せるように残している）
/// </summary>
[DisallowMultipleComponent]
public sealed class LiveStudioBackground : MonoBehaviour
{
    [Header("寸法（m）。z は奥行き方向（+z が奥、0 がソファの位置）")]
    [Tooltip("ソファから奥の壁（窓のある壁）までの距離")]
    public float wallDistance = 2.4f;
    public float roomHalfWidth = 6f;
    public float roomHeight = 3.4f;
    public float roomFront = -8f;
    public float windowWidth = 4.2f;
    public float windowHeight = 1.7f;
    public float windowBottom = 1.05f;
    public float wainscotHeight = 0.95f;

    [Header("マテリアル（インストーラーが設定）")]
    public Material screenMaterial;
    public Material litMaterial;
    public Material floorMaterial;
    public Material wallMaterial;
    public Material woodMaterial;
    public Material glowMaterial;

    [Header("明るさ")]
    [Tooltip("部屋全体の環境光。暗い場合は明るくしてください。")]
    public Color ambientColor = new Color(0.42f, 0.36f, 0.3f);
    [Tooltip("ペンダントライト1灯あたりの明るさ")]
    public float pendantIntensity = 20f;
    [Tooltip("窓から差しこむ光の明るさ（昼の値。夕方は自動で弱く・赤くなる）")]
    public float windowLightIntensity = 40f;
    public Color bulbColor = new Color(1f, 0.74f, 0.45f);

    // インストーラーが隠したもの。撤去時に元へ戻す。
    [HideInInspector] public List<GameObject> deactivatedObjects = new List<GameObject>();
    [HideInInspector] public List<Renderer> disabledRenderers = new List<Renderer>();
    [HideInInspector] public List<Light> disabledLights = new List<Light>();

    private static readonly Color Orange = new Color(0.95f, 0.6f, 0.3f);
    private static readonly Color Gray = new Color(0.55f, 0.56f, 0.6f);
    private static readonly Color White = new Color(0.93f, 0.92f, 0.9f);
    private static readonly Color Black = new Color(0.12f, 0.11f, 0.12f);
    private static readonly Color Cream = new Color(0.96f, 0.9f, 0.8f);

    private readonly List<Transform> catBodies = new List<Transform>();
    private readonly List<Transform> catTails = new List<Transform>();
    private readonly List<Transform> catHeads = new List<Transform>();
    private readonly List<Transform> swayers = new List<Transform>();
    private Light windowLight;
    private int ambientFramesLeft;
    private Mesh earMesh;

    private void OnEnable()
    {
        CollectRuntimeObjects();
        ambientFramesLeft = 3;
    }

    private void Start()
    {
        Camera streamCamera = Camera.main;
        if (streamCamera != null)
        {
            streamCamera.clearFlags = CameraClearFlags.SolidColor;
            streamCamera.backgroundColor = new Color(0.2f, 0.17f, 0.14f);
        }
    }

    [ContextMenu("背景を作り直す")]
    public void Rebuild()
    {
        Build();
    }

    public void Build()
    {
        for (int i = transform.childCount - 1; i >= 0; i--) SafeDestroy(transform.GetChild(i).gameObject);

        float W = wallDistance;
        float center = (roomFront + W) * 0.5f;
        float length = W - roomFront;
        float halfWindow = windowWidth * 0.5f;
        float windowTop = windowBottom + windowHeight;

        // ---- 部屋 ----
        Transform shell = Group("Room");
        Quad(shell, "Floor", floorMaterial, new Vector3(0, 0, center), Quaternion.Euler(90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1), new Vector2(roomHalfWidth, length * 0.5f));
        Quad(shell, "Ceiling", wallMaterial, new Vector3(0, roomHeight, center), Quaternion.Euler(-90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1), new Vector2(roomHalfWidth, length * 0.5f));
        Quad(shell, "Back Wall", wallMaterial, new Vector3(0, roomHeight * 0.5f, W), Quaternion.identity, new Vector3(roomHalfWidth * 2f, roomHeight, 1), new Vector2(roomHalfWidth, roomHeight * 0.5f));
        Quad(shell, "Left Wall", wallMaterial, new Vector3(-roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, -90, 0), new Vector3(length, roomHeight, 1), new Vector2(length * 0.5f, roomHeight * 0.5f));
        Quad(shell, "Right Wall", wallMaterial, new Vector3(roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, 90, 0), new Vector3(length, roomHeight, 1), new Vector2(length * 0.5f, roomHeight * 0.5f));
        Quad(shell, "Front Wall", wallMaterial, new Vector3(0, roomHeight * 0.5f, roomFront), Quaternion.Euler(0, 180, 0), new Vector3(roomHalfWidth * 2f, roomHeight, 1), new Vector2(roomHalfWidth, roomHeight * 0.5f));

        // 腰板と見切り、天井の梁
        Box(shell, "Wainscot", woodMaterial, new Vector3(0, wainscotHeight * 0.5f, W - 0.015f), new Vector3(roomHalfWidth * 2f, wainscotHeight, 0.03f));
        Box(shell, "Chair Rail", woodMaterial, new Vector3(0, wainscotHeight, W - 0.035f), new Vector3(roomHalfWidth * 2f, 0.05f, 0.05f));
        Box(shell, "Baseboard", woodMaterial, new Vector3(0, 0.05f, W - 0.04f), new Vector3(roomHalfWidth * 2f, 0.1f, 0.03f));
        for (int i = 0; i < 4; i++)
            Box(shell, "Beam " + i, woodMaterial, new Vector3(0, roomHeight - 0.09f, W - 0.6f - i * 2.2f), new Vector3(roomHalfWidth * 2f, 0.18f, 0.16f));

        // ---- 窓 ----
        Transform window = Group("Window");
        float windowCenterY = windowBottom + windowHeight * 0.5f;
        GameObject view = Quad(window, "Window View", screenMaterial, new Vector3(0, windowCenterY, W - 0.02f), Quaternion.identity, new Vector3(windowWidth, windowHeight, 1), Vector2.zero);
        SetFloat(view.GetComponent<Renderer>(), "_Aspect", windowWidth / windowHeight);

        const float frame = 0.08f;
        Box(window, "Frame Top", woodMaterial, new Vector3(0, windowTop + frame * 0.5f, W - 0.06f), new Vector3(windowWidth + frame * 2f, frame, 0.1f));
        Box(window, "Frame Bottom", woodMaterial, new Vector3(0, windowBottom - frame * 0.5f, W - 0.06f), new Vector3(windowWidth + frame * 2f, frame, 0.1f));
        Box(window, "Frame Left", woodMaterial, new Vector3(-halfWindow - frame * 0.5f, windowCenterY, W - 0.06f), new Vector3(frame, windowHeight, 0.1f));
        Box(window, "Frame Right", woodMaterial, new Vector3(halfWindow + frame * 0.5f, windowCenterY, W - 0.06f), new Vector3(frame, windowHeight, 0.1f));
        for (int i = 1; i <= 2; i++)
            Box(window, "Mullion " + i, woodMaterial, new Vector3(-halfWindow + windowWidth * i / 3f, windowCenterY, W - 0.05f), new Vector3(0.045f, windowHeight, 0.06f));
        Box(window, "Transom", woodMaterial, new Vector3(0, windowBottom + windowHeight * 0.72f, W - 0.05f), new Vector3(windowWidth, 0.045f, 0.06f));
        Box(window, "Sill", woodMaterial, new Vector3(0, windowBottom - frame - 0.025f, W - 0.16f), new Vector3(windowWidth + 0.4f, 0.05f, 0.3f));

        // カーテンとカーテンレール
        Box(window, "Curtain Rod", litMaterial, new Vector3(0, windowTop + 0.22f, W - 0.18f), new Vector3(windowWidth + 1.4f, 0.03f, 0.03f), new Color(0.3f, 0.22f, 0.15f));
        for (int side = -1; side <= 1; side += 2)
        {
            Transform curtain = Group(side < 0 ? "Curtain L" : "Curtain R", window);
            curtain.localPosition = new Vector3(side * (halfWindow + 0.35f), windowTop + 0.2f, W - 0.18f);
            for (int fold = 0; fold < 4; fold++)
            {
                Box(curtain, "Fold " + fold, litMaterial, new Vector3((fold - 1.5f) * 0.11f, -(windowTop + 0.2f - 0.35f) * 0.5f, (fold % 2) * 0.03f),
                    new Vector3(0.12f, windowTop + 0.2f - 0.35f, 0.025f), new Color(0.93f, 0.86f, 0.72f));
            }
            swayers.Add(curtain);
        }

        // 窓の上の電球ガーランド
        Transform garland = Group("Bulb Garland", window);
        int bulbs = 26;
        for (int i = 0; i < bulbs; i++)
        {
            float u = i / (float)(bulbs - 1);
            float w = u * 2f - 1f;
            Renderer bulb = Sphere(garland, "Bulb " + i, glowMaterial, new Vector3(Mathf.Lerp(-halfWindow - 0.5f, halfWindow + 0.5f, u), windowTop + 0.12f - 0.22f * (1f - w * w), W - 0.24f), 0.05f);
            SetGlow(bulb, bulbColor, 2.2f, 0.35f, 0.7f + Hash(i) * 0.5f, Hash(i + 50) * 6.28f);
        }

        // 窓辺：植木鉢・眠る猫・マグカップ
        float sillTop = windowBottom - frame;
        Plant(window, new Vector3(-halfWindow + 0.3f, sillTop, W - 0.16f), 0.5f);
        Cat(window, "Sill Cat", new Vector3(0.35f, sillTop, W - 0.16f), -80f, 0.9f, Orange, CatPose.Sleep);
        Mug(window, new Vector3(halfWindow - 0.35f, sillTop, W - 0.18f), new Color(0.95f, 0.95f, 0.92f));

        // ---- 左：キャットタワーとキャットステップ ----
        Transform tower = Group("Cat Tower");
        tower.localPosition = new Vector3(-halfWindow - 1.05f, 0, W - 0.55f);
        Box(tower, "Base", woodMaterial, new Vector3(0, 0.03f, 0), new Vector3(0.75f, 0.06f, 0.6f));
        Color sisal = new Color(0.78f, 0.68f, 0.5f);
        Cylinder(tower, "Post A", litMaterial, new Vector3(-0.18f, 0.75f, -0.1f), new Vector3(0.12f, 0.72f, 0.12f), sisal);
        Cylinder(tower, "Post B", litMaterial, new Vector3(0.2f, 0.55f, 0.12f), new Vector3(0.12f, 0.52f, 0.12f), sisal);
        Cylinder(tower, "Post C", litMaterial, new Vector3(0.05f, 1.6f, 0.05f), new Vector3(0.12f, 0.4f, 0.12f), sisal);
        Color cushion = new Color(0.86f, 0.74f, 0.62f);
        Cylinder(tower, "Platform 1", litMaterial, new Vector3(0.2f, 1.08f, 0.12f), new Vector3(0.5f, 0.025f, 0.5f), cushion);
        Cylinder(tower, "Platform 2", litMaterial, new Vector3(-0.18f, 1.48f, -0.1f), new Vector3(0.48f, 0.025f, 0.48f), cushion);
        Box(tower, "Top House", woodMaterial, new Vector3(0.05f, 2.15f, 0.05f), new Vector3(0.5f, 0.42f, 0.5f));
        Cylinder(tower, "House Hole", litMaterial, new Vector3(0.05f, 2.13f, -0.205f), new Vector3(0.24f, 0.01f, 0.24f), new Color(0.08f, 0.06f, 0.05f), Quaternion.Euler(90, 0, 0));
        Cat(tower, "Tower Cat Loaf", new Vector3(0.2f, 1.105f, 0.12f), 200f, 0.85f, Gray, CatPose.Loaf);
        Cat(tower, "Tower Cat Sit", new Vector3(0.05f, 2.36f, 0.0f), 190f, 0.85f, White, CatPose.Sit);
        Cat(tower, "Floor Cat", new Vector3(0.6f, 0.0f, -0.4f), 150f, 0.95f, Black, CatPose.Loaf);

        Transform steps = Group("Cat Steps");
        for (int i = 0; i < 3; i++)
        {
            Box(steps, "Step " + i, woodMaterial, new Vector3(-halfWindow - 2.1f + i * 0.45f, 1.3f + i * 0.45f, W - 0.13f), new Vector3(0.36f, 0.04f, 0.24f));
        }

        // ---- 右：壁の棚と黒板の看板 ----
        Transform shelves = Group("Shelves");
        float shelfX = halfWindow + 1.05f;
        for (int i = 0; i < 3; i++)
        {
            float y = 1.25f + i * 0.45f;
            Box(shelves, "Shelf " + i, woodMaterial, new Vector3(shelfX, y, W - 0.13f), new Vector3(1.0f, 0.04f, 0.24f));
            Box(shelves, "Bracket L" + i, litMaterial, new Vector3(shelfX - 0.38f, y - 0.07f, W - 0.06f), new Vector3(0.025f, 0.12f, 0.1f), new Color(0.2f, 0.18f, 0.17f));
            Box(shelves, "Bracket R" + i, litMaterial, new Vector3(shelfX + 0.38f, y - 0.07f, W - 0.06f), new Vector3(0.025f, 0.12f, 0.1f), new Color(0.2f, 0.18f, 0.17f));
        }
        Plant(shelves, new Vector3(shelfX - 0.3f, 1.27f, W - 0.13f), 0.32f);
        Mug(shelves, new Vector3(shelfX + 0.05f, 1.27f, W - 0.13f), new Color(0.55f, 0.75f, 0.85f));
        Mug(shelves, new Vector3(shelfX + 0.2f, 1.27f, W - 0.13f), new Color(0.95f, 0.75f, 0.7f));
        Color[] bookColors = { new Color(0.7f, 0.35f, 0.3f), new Color(0.35f, 0.5f, 0.45f), new Color(0.85f, 0.75f, 0.5f), new Color(0.4f, 0.4f, 0.6f) };
        for (int i = 0; i < bookColors.Length; i++)
            Box(shelves, "Book " + i, litMaterial, new Vector3(shelfX - 0.35f + i * 0.055f, 1.72f + 0.1f, W - 0.13f), new Vector3(0.045f, 0.2f + (i % 2) * 0.03f, 0.16f), bookColors[i]);
        Cat(shelves, "Shelf Cat", new Vector3(shelfX + 0.2f, 1.72f, W - 0.13f), 180f, 0.6f, Orange, CatPose.Sit);
        Plant(shelves, new Vector3(shelfX + 0.25f, 2.17f, W - 0.13f), 0.3f, true);

        Chalkboard(Group("Chalkboard"), new Vector3(shelfX + 0.05f, 0, W - 0.75f));
        Plant(Group("Floor Plant L"), new Vector3(-halfWindow - 2.2f, 0, W - 0.5f), 1.3f);
        Plant(Group("Floor Plant R"), new Vector3(halfWindow + 2.1f, 0, W - 0.45f), 1.1f);

        // 丸いラグ（ソファの手前）
        Cylinder(Group("Rug"), "Rug", litMaterial, new Vector3(0, 0.004f, -0.9f), new Vector3(2.6f, 0.004f, 1.9f), new Color(0.88f, 0.8f, 0.68f));

        // ---- 照明 ----
        Transform lamps = Group("Pendant Lamps");
        for (int i = 0; i < 3; i++)
        {
            Transform pendant = Group("Pendant " + i, lamps);
            pendant.localPosition = new Vector3((i - 1) * 1.7f, roomHeight, W - 1.1f);
            float drop = 0.85f + (i % 2) * 0.15f;
            Cylinder(pendant, "Cord", litMaterial, new Vector3(0, -drop * 0.5f, 0), new Vector3(0.012f, drop * 0.5f, 0.012f), new Color(0.1f, 0.09f, 0.08f));
            GameObject shade = new GameObject("Shade");
            shade.transform.SetParent(pendant, false);
            shade.transform.localPosition = new Vector3(0, -drop, 0);
            shade.transform.localRotation = Quaternion.Euler(90, 0, 0);
            shade.AddComponent<MeshFilter>().sharedMesh = CreateConeMesh(0.26f, 80f, 0.04f);
            Renderer shadeRenderer = shade.AddComponent<MeshRenderer>();
            Setup(shadeRenderer, litMaterial);
            SetColor(shadeRenderer, new Color(0.85f, 0.78f, 0.62f));
            Renderer bulb = Sphere(pendant, "Bulb", glowMaterial, new Vector3(0, -drop - 0.14f, 0), 0.09f);
            SetGlow(bulb, bulbColor, 3f, 0f, 1f, 0f);

            GameObject lightObject = new GameObject("Light");
            lightObject.transform.SetParent(pendant, false);
            lightObject.transform.localPosition = new Vector3(0, -drop - 0.18f, 0);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = bulbColor;
            light.intensity = pendantIntensity;
            light.range = 5f;
            light.shadows = LightShadows.None;
            swayers.Add(pendant);
        }

        // 窓から差しこむ光
        GameObject windowLightObject = new GameObject("Window Light");
        windowLightObject.transform.SetParent(transform, false);
        windowLightObject.transform.localPosition = new Vector3(0, windowTop, W - 0.1f);
        windowLightObject.transform.localRotation = Quaternion.Euler(28f, 180f, 0f);
        Light sun = windowLightObject.AddComponent<Light>();
        sun.type = LightType.Spot;
        sun.spotAngle = 110f;
        sun.innerSpotAngle = 50f;
        sun.range = length;
        sun.intensity = windowLightIntensity;
        sun.shadows = LightShadows.None;
        sun.color = new Color(1f, 0.95f, 0.85f);

        CollectRuntimeObjects();
    }

    // ---- 動き ----

    private void CollectRuntimeObjects()
    {
        catBodies.Clear();
        catTails.Clear();
        catHeads.Clear();
        swayers.Clear();
        windowLight = null;

        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            switch (child.name)
            {
                case "Cat Body": catBodies.Add(child); break;
                case "Cat Tail": catTails.Add(child); break;
                case "Cat Head": catHeads.Add(child); break;
                case "Curtain L":
                case "Curtain R":
                    swayers.Add(child); break;
                case "Window Light": windowLight = child.GetComponent<Light>(); break;
                default:
                    if (child.name.StartsWith("Pendant ")) swayers.Add(child);
                    break;
            }
        }
    }

    private void Update()
    {
        // 他のスクリプト（Room 2 の照明など）が環境光を暗くしても、最初の数フレームでカフェの明るさに戻す
        if (ambientFramesLeft > 0)
        {
            ambientFramesLeft--;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambientColor;
        }

        float t = Time.time;
        for (int i = 0; i < catBodies.Count; i++)
        {
            Transform body = catBodies[i];
            if (body == null) continue;
            // 呼吸：ゆっくりふくらむ
            float breath = 1f + 0.025f * Mathf.Sin(t * (1.1f + 0.13f * i) + i * 1.7f);
            body.localScale = new Vector3(1f, breath, 1f + (breath - 1f) * 0.5f);
        }

        for (int i = 0; i < catTails.Count; i++)
        {
            Transform tail = catTails[i];
            if (tail == null) continue;
            // しっぽ：ときどきパタンと動かす
            float lazy = Mathf.Sin(t * 0.35f + i * 2.3f);
            float flick = Mathf.Pow(Mathf.Max(0f, lazy), 6f) * Mathf.Sin(t * 5f + i);
            tail.localRotation = Quaternion.Euler(0f, 12f * Mathf.Sin(t * 0.6f + i) + 20f * flick, 0f);
        }

        for (int i = 0; i < catHeads.Count; i++)
        {
            Transform head = catHeads[i];
            if (head == null) continue;
            // ときどき首をかしげて、きょろっと見回す
            float tilt = Mathf.SmoothStep(-1f, 1f, 0.5f + 0.5f * Mathf.Sin(t * 0.21f + i * 2.9f));
            float look = Mathf.Sin(t * 0.13f + i * 1.1f);
            head.localRotation = Quaternion.Euler(4f * Mathf.Sin(t * 0.4f + i), 18f * look * look * look, 9f * tilt);
        }

        for (int i = 0; i < swayers.Count; i++)
        {
            Transform sway = swayers[i];
            if (sway == null) continue;
            sway.localRotation = Quaternion.Euler(0.8f * Mathf.Sin(t * 0.7f + i * 1.3f), 0f, 0.6f * Mathf.Sin(t * 0.5f + i * 2.1f));
        }

        UpdateWindowLight();
    }

    // 窓の外のシェーダーと同じ式で時間帯を求め、差しこむ光の色と強さを合わせる
    private void UpdateWindowLight()
    {
        if (windowLight == null || screenMaterial == null) return;
        float speed = screenMaterial.HasProperty("_Speed") ? screenMaterial.GetFloat("_Speed") : 1f;
        float cycle = screenMaterial.HasProperty("_DayCycleSeconds") ? Mathf.Max(screenMaterial.GetFloat("_DayCycleSeconds"), 30f) : 480f;
        float variant = screenMaterial.HasProperty("_Variant") ? screenMaterial.GetFloat("_Variant") : 0f;
        float shaderTime = Application.isPlaying ? Time.timeSinceLevelLoad : Time.realtimeSinceStartup;
        float k = Mathf.Repeat((shaderTime * speed + variant * 71f) / cycle + 0.08f, 1f);

        float sunset = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.56f, k)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 0.76f, k)));
        float dusk = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.66f, 0.76f, k)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.9f, 1f, k)));
        float day = Mathf.Clamp01(1f - sunset - dusk);

        Color color = day * new Color(1f, 0.95f, 0.85f) + sunset * new Color(1f, 0.62f, 0.4f) + dusk * new Color(0.45f, 0.45f, 0.75f);
        color.a = 1f;
        windowLight.color = color;
        windowLight.intensity = windowLightIntensity * (day + sunset * 0.7f + dusk * 0.2f);
    }

    // ---- 猫 ----

    private enum CatPose { Sit, Loaf, Sleep }

    private void Cat(Transform parent, string catName, Vector3 localPosition, float yaw, float scale, Color fur, CatPose pose)
    {
        Transform root = Group(catName, parent);
        root.localPosition = localPosition;
        root.localRotation = Quaternion.Euler(0, yaw, 0);
        root.localScale = Vector3.one * scale;

        Transform body = Group("Cat Body", root);
        // 首を動かすのは座っている猫だけ（寝ている猫は頭を動かさない）
        Transform head = Group(pose == CatPose.Sit ? "Cat Head" : "Cat Head Resting", root);
        Transform tail = Group("Cat Tail", root);
        Color inner = Color.Lerp(fur, new Color(1f, 0.7f, 0.75f), 0.5f);
        Color nose = new Color(0.95f, 0.55f, 0.6f);
        Color eye = new Color(0.08f, 0.07f, 0.06f);
        bool eyesClosed = pose != CatPose.Sit;

        switch (pose)
        {
            case CatPose.Sit:
                Ellipsoid(body, new Vector3(0, 0.15f, 0), new Vector3(0.26f, 0.3f, 0.26f), fur);
                Ellipsoid(body, new Vector3(0, 0.05f, 0.05f), new Vector3(0.3f, 0.12f, 0.3f), fur);
                Ellipsoid(body, new Vector3(-0.06f, 0.03f, 0.12f), new Vector3(0.07f, 0.06f, 0.1f), fur);
                Ellipsoid(body, new Vector3(0.06f, 0.03f, 0.12f), new Vector3(0.07f, 0.06f, 0.1f), fur);
                head.localPosition = new Vector3(0, 0.36f, 0.05f);
                tail.localPosition = new Vector3(0.05f, 0.02f, -0.11f);
                TailChain(tail, fur, new[] { new Vector3(0.08f, 0, -0.02f), new Vector3(0.16f, 0, 0.05f), new Vector3(0.18f, 0, 0.15f) });
                break;

            case CatPose.Loaf:
                Ellipsoid(body, new Vector3(0, 0.09f, 0), new Vector3(0.28f, 0.18f, 0.4f), fur);
                head.localPosition = new Vector3(0, 0.17f, 0.19f);
                tail.localPosition = new Vector3(0.08f, 0.03f, -0.16f);
                TailChain(tail, fur, new[] { new Vector3(0.06f, 0, 0.04f), new Vector3(0.1f, 0, 0.14f), new Vector3(0.1f, 0, 0.25f) });
                break;

            default:
                Ellipsoid(body, new Vector3(0, 0.07f, 0), new Vector3(0.36f, 0.14f, 0.3f), fur);
                head.localPosition = new Vector3(0.1f, 0.08f, 0.12f);
                head.localRotation = Quaternion.Euler(0, 0, 25f);
                tail.localPosition = new Vector3(-0.15f, 0.03f, 0f);
                TailChain(tail, fur, new[] { new Vector3(-0.04f, 0, 0.1f), new Vector3(0.02f, 0, 0.19f), new Vector3(0.12f, 0, 0.22f) });
                break;
        }

        // 頭・耳・顔
        Ellipsoid(head, Vector3.zero, new Vector3(0.19f, 0.16f, 0.17f), fur);
        Ellipsoid(head, new Vector3(0, -0.035f, 0.07f), new Vector3(0.09f, 0.06f, 0.05f), Color.Lerp(fur, White, 0.35f));
        for (int side = -1; side <= 1; side += 2)
        {
            Ear(head, new Vector3(side * 0.055f, 0.065f, -0.005f), side, fur, inner);
            if (eyesClosed)
                Ellipsoid(head, new Vector3(side * 0.042f, 0.01f, 0.083f), new Vector3(0.032f, 0.006f, 0.01f), eye);
            else
                Ellipsoid(head, new Vector3(side * 0.042f, 0.012f, 0.078f), new Vector3(0.026f, 0.03f, 0.014f), eye);
        }

        Ellipsoid(head, new Vector3(0, -0.018f, 0.098f), new Vector3(0.016f, 0.012f, 0.01f), nose);
    }

    private void TailChain(Transform tail, Color fur, Vector3[] points)
    {
        Vector3 previous = Vector3.zero;
        foreach (Vector3 point in points)
        {
            Vector3 delta = point - previous;
            GameObject segment = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            segment.name = "Tail Segment";
            SafeDestroy(segment.GetComponent<Collider>());
            segment.transform.SetParent(tail, false);
            segment.transform.localPosition = (previous + point) * 0.5f;
            segment.transform.localRotation = Quaternion.FromToRotation(Vector3.up, delta.normalized);
            segment.transform.localScale = new Vector3(0.045f, delta.magnitude * 0.5f + 0.02f, 0.045f);
            Renderer renderer = segment.GetComponent<Renderer>();
            Setup(renderer, litMaterial);
            SetColor(renderer, fur);
            previous = point;
        }
    }

    private void Ear(Transform head, Vector3 localPosition, int side, Color fur, Color inner)
    {
        if (earMesh == null) earMesh = CreateEarMesh();
        GameObject ear = new GameObject("Ear");
        ear.transform.SetParent(head, false);
        ear.transform.localPosition = localPosition;
        ear.transform.localRotation = Quaternion.Euler(-10f, 0f, -side * 18f);
        ear.transform.localScale = new Vector3(0.075f, 0.075f, 0.05f);
        ear.AddComponent<MeshFilter>().sharedMesh = earMesh;
        Renderer renderer = ear.AddComponent<MeshRenderer>();
        Setup(renderer, litMaterial);
        SetColor(renderer, fur);

        Transform innerEar = Object.Instantiate(ear, ear.transform).transform;
        innerEar.name = "Inner Ear";
        innerEar.localPosition = new Vector3(0, 0.08f, 0.2f);
        innerEar.localRotation = Quaternion.identity;
        innerEar.localScale = new Vector3(0.6f, 0.65f, 0.6f);
        SetColor(innerEar.GetComponent<Renderer>(), inner);
    }

    // ---- 小物 ----

    private void Plant(Transform parent, Vector3 localPosition, float height, bool hanging = false)
    {
        Transform plant = Group(hanging ? "Trailing Plant" : "Plant", parent);
        plant.localPosition = localPosition;
        float potHeight = height * 0.32f;
        Cylinder(plant, "Pot", litMaterial, new Vector3(0, potHeight * 0.5f, 0), new Vector3(height * 0.32f, potHeight * 0.5f, height * 0.32f), new Color(0.78f, 0.47f, 0.33f));
        Color[] greens = { new Color(0.3f, 0.52f, 0.28f), new Color(0.4f, 0.62f, 0.32f), new Color(0.24f, 0.45f, 0.3f) };
        int leaves = hanging ? 7 : 9;
        for (int i = 0; i < leaves; i++)
        {
            float a = i * 2.4f;
            float r = height * (hanging ? 0.18f : 0.14f) * (0.5f + Hash(i + (int)(height * 100f)) * 0.6f);
            float y = hanging ? potHeight - i * height * 0.06f : potHeight + height * (0.2f + 0.5f * Hash(i + 3));
            float size = height * (hanging ? 0.16f : 0.3f) * (0.7f + 0.4f * Hash(i + 9));
            Ellipsoid(plant, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), new Vector3(size, size * 0.8f, size), greens[i % greens.Length]);
        }
    }

    private void Mug(Transform parent, Vector3 localPosition, Color color)
    {
        Transform mug = Group("Mug", parent);
        mug.localPosition = localPosition;
        Cylinder(mug, "Cup", litMaterial, new Vector3(0, 0.05f, 0), new Vector3(0.08f, 0.05f, 0.08f), color);
        Cylinder(mug, "Coffee", litMaterial, new Vector3(0, 0.1f, 0), new Vector3(0.068f, 0.002f, 0.068f), new Color(0.35f, 0.22f, 0.14f));
        Box(mug, "Handle", litMaterial, new Vector3(0.05f, 0.05f, 0), new Vector3(0.02f, 0.05f, 0.012f), color);
    }

    private void Chalkboard(Transform board, Vector3 localPosition)
    {
        board.localPosition = localPosition;
        // A 型看板らしく、上を少し奥へ倒す
        board.localRotation = Quaternion.Euler(8f, 0f, 0f);
        Box(board, "Leg L", woodMaterial, new Vector3(-0.32f, 0.45f, 0.05f), new Vector3(0.04f, 0.9f, 0.04f));
        Box(board, "Leg R", woodMaterial, new Vector3(0.32f, 0.45f, 0.05f), new Vector3(0.04f, 0.9f, 0.04f));
        Box(board, "Frame", woodMaterial, new Vector3(0, 0.62f, 0.02f), new Vector3(0.7f, 0.52f, 0.03f));
        Box(board, "Board", litMaterial, new Vector3(0, 0.62f, 0f), new Vector3(0.62f, 0.44f, 0.025f), new Color(0.12f, 0.2f, 0.17f));

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null)
        {
            Text(board, "CAT CAFE", new Vector3(0, 0.76f, -0.016f), 0.055f, font, new Color(0.97f, 0.95f, 0.9f));
            Text(board, "nyan time", new Vector3(0, 0.66f, -0.016f), 0.032f, font, new Color(1f, 0.8f, 0.6f));
            Text(board, "coffee . tea . cats", new Vector3(0, 0.58f, -0.016f), 0.025f, font, new Color(0.8f, 0.92f, 0.85f));
        }

        // チョークの肉球
        Color chalk = new Color(0.97f, 0.85f, 0.88f);
        Vector3 pawCenter = new Vector3(0.19f, 0.47f, -0.014f);
        Cylinder(board, "Paw Pad", litMaterial, pawCenter, new Vector3(0.06f, 0.002f, 0.05f), chalk, Quaternion.Euler(90, 0, 0));
        Vector2[] toes = { new Vector2(-0.035f, 0.035f), new Vector2(-0.012f, 0.05f), new Vector2(0.012f, 0.05f), new Vector2(0.035f, 0.035f) };
        foreach (Vector2 toe in toes)
            Cylinder(board, "Paw Toe", litMaterial, pawCenter + new Vector3(toe.x, toe.y, 0), new Vector3(0.02f, 0.002f, 0.02f), chalk, Quaternion.Euler(90, 0, 0));
    }

    private void Text(Transform parent, string content, Vector3 localPosition, float height, Font font, Color color)
    {
        GameObject textObject = new GameObject("Text " + content);
        textObject.transform.SetParent(parent, false);
        textObject.transform.localPosition = localPosition;
        TextMesh text = textObject.AddComponent<TextMesh>();
        text.text = content;
        text.font = font;
        text.fontSize = 64;
        text.characterSize = height / 6.4f;
        text.anchor = TextAnchor.MiddleCenter;
        text.alignment = TextAlignment.Center;
        text.color = color;
        textObject.GetComponent<MeshRenderer>().sharedMaterial = font.material;
    }

    // ---- 部品づくり ----

    private Transform Group(string groupName, Transform parent = null)
    {
        GameObject group = new GameObject(groupName);
        group.transform.SetParent(parent != null ? parent : transform, false);
        return group.transform;
    }

    private static GameObject Quad(Transform parent, string objectName, Material material, Vector3 localPosition, Quaternion localRotation, Vector3 localScale, Vector2 tiling)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = objectName;
        SafeDestroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(parent, false);
        quad.transform.localPosition = localPosition;
        // Quad の表は -Z 向き。ここで指定する向きは「カメラ側（-Z）を向いた状態」が基準。
        quad.transform.localRotation = localRotation;
        quad.transform.localScale = localScale;
        Renderer renderer = quad.GetComponent<Renderer>();
        Setup(renderer, material);
        if (tiling != Vector2.zero)
        {
            // テクスチャを面の大きさに合わせて繰り返す（1 タイル = 2m）
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            properties.SetVector("_BaseMap_ST", new Vector4(tiling.x, tiling.y, 0, 0));
            renderer.SetPropertyBlock(properties);
        }

        return quad;
    }

    private void Box(Transform parent, string objectName, Material material, Vector3 localPosition, Vector3 localScale, Color? color = null)
    {
        Primitive(PrimitiveType.Cube, parent, objectName, material, localPosition, localScale, color, Quaternion.identity);
    }

    private void Cylinder(Transform parent, string objectName, Material material, Vector3 localPosition, Vector3 localScale, Color color, Quaternion? rotation = null)
    {
        Primitive(PrimitiveType.Cylinder, parent, objectName, material, localPosition, localScale, color, rotation ?? Quaternion.identity);
    }

    private void Ellipsoid(Transform parent, Vector3 localPosition, Vector3 size, Color color)
    {
        Primitive(PrimitiveType.Sphere, parent, "Part", litMaterial, localPosition, size, color, Quaternion.identity);
    }

    private Renderer Sphere(Transform parent, string objectName, Material material, Vector3 localPosition, float diameter)
    {
        return Primitive(PrimitiveType.Sphere, parent, objectName, material, localPosition, Vector3.one * diameter, null, Quaternion.identity);
    }

    private static Renderer Primitive(PrimitiveType type, Transform parent, string objectName, Material material, Vector3 localPosition, Vector3 localScale, Color? color, Quaternion localRotation)
    {
        GameObject primitive = GameObject.CreatePrimitive(type);
        primitive.name = objectName;
        SafeDestroy(primitive.GetComponent<Collider>());
        primitive.transform.SetParent(parent, false);
        primitive.transform.localPosition = localPosition;
        primitive.transform.localRotation = localRotation;
        primitive.transform.localScale = localScale;
        Renderer renderer = primitive.GetComponent<Renderer>();
        Setup(renderer, material);
        if (color.HasValue) SetColor(renderer, color.Value);
        return renderer;
    }

    private static void Setup(Renderer renderer, Material material)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    private static void SetColor(Renderer renderer, Color color)
    {
        MaterialPropertyBlock properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        properties.SetColor("_BaseColor", color);
        renderer.SetPropertyBlock(properties);
    }

    private static void SetFloat(Renderer renderer, string property, float value)
    {
        MaterialPropertyBlock properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        properties.SetFloat(property, value);
        renderer.SetPropertyBlock(properties);
    }

    private static void SetGlow(Renderer renderer, Color color, float intensity, float twinkle, float twinkleSpeed, float phase)
    {
        MaterialPropertyBlock properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", color);
        properties.SetFloat("_Intensity", intensity);
        properties.SetFloat("_ChaseDepth", 0f);
        properties.SetFloat("_Twinkle", twinkle);
        properties.SetFloat("_TwinkleSpeed", twinkleSpeed);
        properties.SetFloat("_Phase", phase);
        renderer.SetPropertyBlock(properties);
    }

    private static float Hash(int n)
    {
        return Mathf.Repeat(Mathf.Sin(n * 127.1f) * 43758.5453f, 1f);
    }

    // 底辺が y=0、先が y=1 の小さな三角すい（猫の耳）
    private static Mesh CreateEarMesh()
    {
        Vector3[] vertices =
        {
            new Vector3(-0.5f, 0f, -0.3f), new Vector3(0.5f, 0f, -0.3f), new Vector3(0f, 0f, 0.5f), new Vector3(0f, 1f, 0f),
        };
        int[] triangles = { 0, 3, 1, 1, 3, 2, 2, 3, 0, 0, 1, 2 };
        Mesh mesh = new Mesh { name = "Cat Ear" };
        mesh.vertices = vertices;
        mesh.triangles = triangles;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    // 根元が原点、+Z 方向へ広がるふたの無い円すい（ランプシェード）
    private static Mesh CreateConeMesh(float length, float spreadAngle, float tipRadius)
    {
        const int segments = 28;
        float endRadius = Mathf.Tan(spreadAngle * 0.5f * Mathf.Deg2Rad) * length + tipRadius;
        Vector3[] vertices = new Vector3[(segments + 1) * 2];
        Vector3[] normals = new Vector3[vertices.Length];
        Vector2[] uvs = new Vector2[vertices.Length];
        int[] triangles = new int[segments * 6];
        for (int i = 0; i <= segments; i++)
        {
            float angle = i / (float)segments * Mathf.PI * 2f;
            Vector3 radial = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
            vertices[i * 2] = radial * tipRadius;
            vertices[i * 2 + 1] = radial * endRadius + Vector3.forward * length;
            normals[i * 2] = radial;
            normals[i * 2 + 1] = radial;
            uvs[i * 2] = new Vector2(i / (float)segments, 0f);
            uvs[i * 2 + 1] = new Vector2(i / (float)segments, 1f);
        }

        for (int i = 0; i < segments; i++)
        {
            int a = i * 2, b = i * 2 + 1, c = i * 2 + 2, d = i * 2 + 3;
            int k = i * 6;
            triangles[k] = a; triangles[k + 1] = b; triangles[k + 2] = c;
            triangles[k + 3] = c; triangles[k + 4] = b; triangles[k + 5] = d;
        }

        Mesh mesh = new Mesh { name = "Lamp Shade" };
        mesh.vertices = vertices;
        mesh.normals = normals;
        mesh.uv = uvs;
        mesh.triangles = triangles;
        mesh.RecalculateBounds();
        return mesh;
    }

    private static void SafeDestroy(Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
