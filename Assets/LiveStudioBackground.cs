using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 明るい昼の「猫カフェ」背景。ソファだけ残して、まわりをプログラムで組み立てる。
/// ・ヘリンボーン張りの明るいオーク床、パステルの小花柄の壁紙、セージグリーンの腰板、白い見切りと廻り縁
/// ・白い枠のアーチ窓（外はいつも晴れ：パステルの街並み・花・ピケットフェンス・歩く猫・ちょうちょ・花びら）、
///   くすみピンクのカーテン、窓辺のフラワーボックスと外を眺める猫
/// ・窓の上の肉球フラッグのガーランド、猫耳つきのドーム型ペンダントライト、吊るしたグリーン
/// ・猫のポスターを飾ったギャラリーウォール、パステルのキャットタワー、白い浮き棚、かごで眠る猫、黒板の看板
/// ・猫の顔の形のラグ、窓から差しこむやわらかな光の筋
/// 色やテクスチャの繰り返しは CafeTint が覚えていて、シーンを開き直しても消えない。
/// このオブジェクトの位置が床の中心（ソファの真下）、向き（+Z）がカメラから見て奥の方向。位置と向きはインストーラーが自動で決める。
/// （クラス名は以前のライブスタジオ版と同じ。シーンに置いたものをそのまま作り直せるように残している）
/// </summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(10000)] // AIManager のキャラ用ライト（StreamingVisualEnhancer）より後に明るさを調整する
public sealed class LiveStudioBackground : MonoBehaviour
{
    [Header("寸法（m）。z は奥行き方向（+z が奥、0 がソファの位置）")]
    [Tooltip("ソファから奥の壁（窓のある壁）までの距離")]
    public float wallDistance = 2.4f;
    public float roomHalfWidth = 6f;
    public float roomHeight = 3.3f;
    public float roomFront = -8f;
    public float windowWidth = 3f;
    public float windowHeight = 2f;
    public float windowBottom = 1.05f;
    [Range(0f, 0.5f)] public float windowArch = 0.3f;
    public float wainscotHeight = 0.95f;

    [Header("マテリアル（インストーラーが設定）")]
    public Material screenMaterial;
    public Material litMaterial;
    public Material floorMaterial;
    public Material wallMaterial;
    public Material wainscotMaterial;
    public Material woodMaterial;
    public Material glowMaterial;
    public Material rugMaterial;
    public Material sunbeamMaterial;
    public Material[] posterMaterials = new Material[0];

    [Header("明るさ（眩しいときは下げる。変更はプレイ中でもすぐ反映）")]
    [Tooltip("すべてのライトにまとめて掛ける倍率。眩しければ 0.5 など、暗ければ 1.5 など")]
    [Range(0f, 3f)] public float lightingScale = 1f;
    [Tooltip("画面全体の明るさ（露出）。キャラや壁が白く飛ぶときは下げる（-1 で約半分の明るさ）")]
    [Range(-3f, 2f)] public float exposure = -0.42f;
    [Tooltip("配信システム（AIManager）がキャラに当てる強いライトの倍率。明るいカフェでは小さめに")]
    [Range(0f, 1f)] public float characterLightScale = 1f;
    [Tooltip("部屋全体の環境光。白っぽく飛ぶときは暗めに")]
    public Color ambientColor = new Color(0.38f, 0.38f, 0.33f);
    [Tooltip("ペンダントライト1灯あたりの明るさ")]
    public float pendantIntensity = 1.0f;
    [Tooltip("窓から差しこむ光の明るさ")]
    public float windowLightIntensity = 2.2f;
    [Tooltip("キャラを正面から照らすやわらかい光の明るさ")]
    public float keyLightIntensity = 1f;
    [Tooltip("電球の光り方（2 を超えるとブルームで光がにじむ）")]
    public float bulbGlow = 1.6f;
    [Tooltip("窓ぎわに落ちる光の筋の濃さ。0 で非表示（キャラの前には伸びない）")]
    public float sunbeamIntensity = 0.04f;
    public Color bulbColor = new Color(1f, 0.74f, 0.48f);

    // インストーラーが隠したもの。撤去時に元へ戻す。
    [HideInInspector] public List<GameObject> deactivatedObjects = new List<GameObject>();
    [HideInInspector] public List<Renderer> disabledRenderers = new List<Renderer>();
    [HideInInspector] public List<Light> disabledLights = new List<Light>();
    [HideInInspector] public List<Behaviour> disabledBehaviours = new List<Behaviour>();

    /// <summary>インストーラーが付けるカフェ用ポストエフェクトの名前（作り直しても消さない）</summary>
    public const string PostProcessingName = "Cafe Post Processing";

    // 森の隠れ家の配色（木・苔・土の、くすんだ落ち着いた色）
    private static readonly Color White = new Color(0.66f, 0.53f, 0.39f);      // 白木ではなく、ナチュラルな木の枠・棚
    private static readonly Color Blush = new Color(0.66f, 0.5f, 0.44f);       // くすんだローズブラウン
    private static readonly Color DustyPink = new Color(0.62f, 0.48f, 0.44f);
    private static readonly Color Mint = new Color(0.55f, 0.64f, 0.5f);        // 苔色
    private static readonly Color Butter = new Color(0.8f, 0.66f, 0.4f);       // 黄土色
    private static readonly Color Lilac = new Color(0.56f, 0.52f, 0.58f);      // 夕暮れのくすみ紫
    private static readonly Color Sky = new Color(0.48f, 0.58f, 0.58f);        // 青みの灰緑
    private static readonly Color Leaf = new Color(0.3f, 0.46f, 0.27f);
    private static readonly Color LeafLight = new Color(0.42f, 0.58f, 0.33f);
    private static readonly Color Terracotta = new Color(0.62f, 0.4f, 0.3f);
    private static readonly Color Bark = new Color(0.36f, 0.27f, 0.2f);
    private static readonly Color Moss = new Color(0.36f, 0.48f, 0.26f);
    // 猫の毛色
    private static readonly Color Ginger = new Color(0.98f, 0.68f, 0.38f);
    private static readonly Color Gray = new Color(0.66f, 0.67f, 0.72f);
    private static readonly Color Snow = new Color(0.98f, 0.97f, 0.95f);
    private static readonly Color Charcoal = new Color(0.22f, 0.21f, 0.24f);
    private static readonly Color Cream = new Color(0.98f, 0.9f, 0.78f);

    private readonly List<Transform> catBodies = new List<Transform>();
    private readonly List<Transform> catTails = new List<Transform>();
    private readonly List<Transform> catHeads = new List<Transform>();
    private readonly List<Transform> swayers = new List<Transform>();
    private int ambientFramesLeft;
    private Mesh earMesh;

    private void OnEnable()
    {
        CollectRuntimeObjects();
        ambientFramesLeft = 3;
        ApplyExposure();
    }

    // Inspector で明るさを変えたら、作り直さなくてもすぐ反映する
    private void OnValidate()
    {
        ApplyLighting();
    }

    private void ApplyLighting()
    {
        foreach (Light light in GetComponentsInChildren<Light>(true))
        {
            switch (light.name)
            {
                case "Pendant Light": light.intensity = pendantIntensity * lightingScale; break;
                case "Window Light": light.intensity = windowLightIntensity * lightingScale; break;
                case "Cafe Key Light": light.intensity = keyLightIntensity * lightingScale; break;
            }
        }

        foreach (CafeTint tint in GetComponentsInChildren<CafeTint>(true))
        {
            if (tint.floatNames == null) continue;
            for (int i = 0; i < tint.floatNames.Length && i < tint.floatValues.Length; i++)
            {
                if (tint.floatNames[i] != "_Intensity") continue;
                if (tint.name == "Bulb") tint.floatValues[i] = bulbGlow;
                else if (tint.name == "Sunbeam") tint.floatValues[i] = sunbeamIntensity;
            }
            tint.Apply();
        }

        ApplyExposure();
        if (Application.isPlaying)
        {
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = ambientColor;
        }
    }

    // カフェ用ポストエフェクト（インストーラーが付ける）の露出を合わせる
    private void ApplyExposure()
    {
        Transform host = transform.Find(PostProcessingName);
        Volume volume = host != null ? host.GetComponent<Volume>() : null;
        if (volume == null || volume.sharedProfile == null) return;
        if (volume.sharedProfile.TryGet(out ColorAdjustments color))
        {
            color.postExposure.overrideState = true;
            color.postExposure.value = exposure;
        }
    }

    private void LateUpdate()
    {
        // AIManager が毎フレーム設定するキャラ用ライト（暗い部屋向けの強さ）を、明るいカフェ向けに弱める
        foreach (Light light in characterLights)
        {
            if (light == null) continue;
            // AIManager がこのフレームで値を入れ直したときだけ掛ける（掛け算が積み重ならないように）
            if (lastCharacterIntensity.TryGetValue(light, out float last) && Mathf.Approximately(light.intensity, last)) continue;
            light.intensity *= characterLightScale;
            lastCharacterIntensity[light] = light.intensity;
        }
    }

    private readonly List<Light> characterLights = new List<Light>();
    private readonly Dictionary<Light, float> lastCharacterIntensity = new Dictionary<Light, float>();
    private float nextCharacterLightSearch;

    private void FindCharacterLights()
    {
        if (Time.unscaledTime < nextCharacterLightSearch) return;
        nextCharacterLightSearch = Time.unscaledTime + 2f;
        characterLights.Clear();
        foreach (Light light in FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.name == "Character Key Softbox" || light.name == "Character Lavender Fill")
                characterLights.Add(light);
        }
    }

    private void Start()
    {
        Camera streamCamera = Camera.main;
        if (streamCamera != null)
        {
            streamCamera.clearFlags = CameraClearFlags.SolidColor;
            streamCamera.backgroundColor = new Color(0.18f, 0.22f, 0.17f);
        }
    }

    [ContextMenu("背景を作り直す")]
    public void Rebuild()
    {
        Build();
    }

    public void Build()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            GameObject child = transform.GetChild(i).gameObject;
            if (child.name != PostProcessingName) SafeDestroy(child);
        }

        float W = wallDistance;
        float center = (roomFront + W) * 0.5f;
        float length = W - roomFront;
        float halfWindow = windowWidth * 0.5f;
        float archHeight = windowHeight * windowArch;
        float springY = windowBottom + windowHeight - archHeight; // アーチが始まる高さ
        float windowTop = windowBottom + windowHeight;

        // ---- 部屋 ----
        Transform room = Group("Room");
        Quad(room, "Floor", floorMaterial, new Vector3(0, 0, center), Quaternion.Euler(90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1), new Vector2(roomHalfWidth * 2f / 1.2f, length / 1.2f));
        Quad(room, "Ceiling", litMaterial, new Vector3(0, roomHeight, center), Quaternion.Euler(-90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1), Vector2.zero, Bark);
        Quad(room, "Back Wall", wallMaterial, new Vector3(0, roomHeight * 0.5f, W), Quaternion.identity, new Vector3(roomHalfWidth * 2f, roomHeight, 1), new Vector2(roomHalfWidth * 2f / 1.5f, roomHeight / 1.5f));
        Quad(room, "Left Wall", wallMaterial, new Vector3(-roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, -90, 0), new Vector3(length, roomHeight, 1), new Vector2(length / 1.5f, roomHeight / 1.5f));
        Quad(room, "Right Wall", wallMaterial, new Vector3(roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, 90, 0), new Vector3(length, roomHeight, 1), new Vector2(length / 1.5f, roomHeight / 1.5f));
        Quad(room, "Front Wall", wallMaterial, new Vector3(0, roomHeight * 0.5f, roomFront), Quaternion.Euler(0, 180, 0), new Vector3(roomHalfWidth * 2f, roomHeight, 1), new Vector2(roomHalfWidth * 2f / 1.5f, roomHeight / 1.5f));

        // 腰板（セージグリーンの羽目板）と白い見切り・幅木・廻り縁
        Quad(room, "Wainscot", wainscotMaterial, new Vector3(0, wainscotHeight * 0.5f, W - 0.012f), Quaternion.identity, new Vector3(roomHalfWidth * 2f, wainscotHeight, 1), new Vector2(roomHalfWidth * 2f / 1.2f, 1f));
        Box(room, "Chair Rail", litMaterial, new Vector3(0, wainscotHeight, W - 0.03f), new Vector3(roomHalfWidth * 2f, 0.05f, 0.05f), White);
        Box(room, "Baseboard", litMaterial, new Vector3(0, 0.06f, W - 0.025f), new Vector3(roomHalfWidth * 2f, 0.12f, 0.03f), White);
        Box(room, "Crown Molding", litMaterial, new Vector3(0, roomHeight - 0.05f, W - 0.04f), new Vector3(roomHalfWidth * 2f, 0.1f, 0.08f), White);

        // ---- アーチ窓 ----
        Transform window = Group("Arched Window");
        float windowCenterY = windowBottom + windowHeight * 0.5f;
        GameObject view = Quad(window, "Window View", screenMaterial, new Vector3(0, windowCenterY, W - 0.02f), Quaternion.identity, new Vector3(windowWidth, windowHeight, 1), Vector2.zero);
        Renderer viewRenderer = view.GetComponent<Renderer>();
        CafeTint.SetFloat(viewRenderer, "_Aspect", windowWidth / windowHeight);
        CafeTint.SetFloat(viewRenderer, "_ArchHeight", windowArch);

        const float frame = 0.09f;
        Box(window, "Frame Left", litMaterial, new Vector3(-halfWindow - frame * 0.5f, (windowBottom + springY) * 0.5f, W - 0.05f), new Vector3(frame, springY - windowBottom, 0.1f), White);
        Box(window, "Frame Right", litMaterial, new Vector3(halfWindow + frame * 0.5f, (windowBottom + springY) * 0.5f, W - 0.05f), new Vector3(frame, springY - windowBottom, 0.1f), White);
        Box(window, "Frame Bottom", litMaterial, new Vector3(0, windowBottom - frame * 0.5f, W - 0.05f), new Vector3(windowWidth + frame * 2f, frame, 0.1f), White);
        ArchFrame(window, "Frame Arch", new Vector3(0, springY, W - 0.05f), halfWindow + frame * 0.5f, archHeight + frame * 0.5f, frame, 0.1f, White);
        // 桟：中央の縦桟（アーチの頂点まで）・アーチの付け根の横桟・アーチの中の放射状の桟
        Box(window, "Mullion", litMaterial, new Vector3(0, (windowBottom + windowTop) * 0.5f, W - 0.04f), new Vector3(0.04f, windowHeight, 0.05f), White);
        Box(window, "Transom", litMaterial, new Vector3(0, springY, W - 0.04f), new Vector3(windowWidth, 0.04f, 0.05f), White);
        for (int i = -1; i <= 1; i += 2)
        {
            float angle = (90f - i * 45f) * Mathf.Deg2Rad;
            Vector3 tip = new Vector3(Mathf.Cos(angle) * halfWindow, springY + Mathf.Sin(angle) * archHeight, W - 0.04f);
            Bar(window, "Arch Spoke", new Vector3(0, springY, W - 0.04f), tip, 0.035f, White);
        }
        Box(window, "Sill", litMaterial, new Vector3(0, windowBottom - frame - 0.025f, W - 0.15f), new Vector3(windowWidth + 0.5f, 0.05f, 0.3f), White);

        // カーテン（くすみピンク、タッセルで留めた形）とカーテンレール
        Cylinder(window, "Curtain Rod", litMaterial, new Vector3(0, windowTop + 0.15f, W - 0.2f), new Vector3(0.03f, halfWindow + 0.9f, 0.03f), new Color(0.82f, 0.7f, 0.5f), Quaternion.Euler(0, 0, 90));
        for (int side = -1; side <= 1; side += 2)
        {
            Transform curtain = Group(side < 0 ? "Curtain L" : "Curtain R", window);
            curtain.localPosition = new Vector3(side * (halfWindow + 0.42f), windowTop + 0.13f, W - 0.2f);
            float drop = windowTop + 0.13f - 0.25f;
            for (int fold = 0; fold < 5; fold++)
            {
                // 上は広く、タッセルの位置でしぼり、裾でまた少し広がる
                float x = (fold - 2f) * 0.085f;
                Box(curtain, "Fold Top " + fold, litMaterial, new Vector3(x, -drop * 0.25f, (fold % 2) * 0.025f), new Vector3(0.1f, drop * 0.5f, 0.025f), Blush);
                Box(curtain, "Fold Bottom " + fold, litMaterial, new Vector3(x * 0.55f + side * 0.06f, -drop * 0.75f, (fold % 2) * 0.025f), new Vector3(0.075f, drop * 0.5f, 0.025f), Blush);
            }
            Cylinder(curtain, "Tieback", litMaterial, new Vector3(side * 0.03f, -drop * 0.5f, 0.03f), new Vector3(0.36f, 0.02f, 0.06f), Butter);
        }

        // 窓辺：フラワーボックス・外を眺める猫・小さなサボテン
        float sillTop = windowBottom - frame;
        FlowerBox(window, new Vector3(-halfWindow * 0.45f, sillTop, W - 0.14f), 1.0f);
        Cat(window, "Window Cat", new Vector3(halfWindow * 0.45f, sillTop, W - 0.14f), 0f, 0.8f, Ginger, CatPose.Sit);
        Plant(window, new Vector3(halfWindow + 0.12f, sillTop, W - 0.14f), 0.25f, Mint);

        // 窓の上：木の葉のガーランド
        Bunting(window, new Vector3(-halfWindow - 1.3f, roomHeight - 0.32f, W - 0.06f), new Vector3(halfWindow + 1.3f, roomHeight - 0.32f, W - 0.06f), 0.32f, 13);

        // ---- 左：猫のポスターのギャラリーウォールとキャットタワー ----
        Transform gallery = Group("Gallery Wall");
        float galleryX = -halfWindow - 1.35f;
        PictureFrame(gallery, new Vector3(galleryX, 2.15f, W - 0.03f), new Vector2(0.62f, 0.78f), 0, Butter);
        PictureFrame(gallery, new Vector3(galleryX - 0.68f, 2.35f, W - 0.03f), new Vector2(0.42f, 0.42f), 1, White);
        PictureFrame(gallery, new Vector3(galleryX - 0.68f, 1.75f, W - 0.03f), new Vector2(0.42f, 0.5f), 2, Blush);
        PictureFrame(gallery, new Vector3(galleryX + 0.62f, 2.45f, W - 0.03f), new Vector2(0.36f, 0.36f), 1, Mint);

        Transform tower = Group("Cat Tower");
        tower.localPosition = new Vector3(-halfWindow - 1.0f, 0, W - 0.55f);
        CatTower(tower);

        // ---- 右：浮き棚・かごで眠る猫・黒板の看板 ----
        Transform shelves = Group("Shelves");
        float shelfX = halfWindow + 1.2f;
        for (int i = 0; i < 3; i++)
        {
            float y = 1.3f + i * 0.46f;
            Box(shelves, "Shelf " + i, litMaterial, new Vector3(shelfX, y, W - 0.13f), new Vector3(1.0f, 0.04f, 0.24f), White);
        }
        Plant(shelves, new Vector3(shelfX - 0.32f, 1.32f, W - 0.13f), 0.32f, Blush);
        Mug(shelves, new Vector3(shelfX + 0.02f, 1.32f, W - 0.13f), Sky);
        Mug(shelves, new Vector3(shelfX + 0.18f, 1.32f, W - 0.13f), Butter);
        Color[] bookColors = { Blush, Mint, Butter, Lilac, Sky };
        for (int i = 0; i < bookColors.Length; i++)
            Box(shelves, "Book " + i, litMaterial, new Vector3(shelfX - 0.38f + i * 0.05f, 1.78f + 0.1f + (i % 2) * 0.015f, W - 0.13f), new Vector3(0.042f, 0.2f + (i % 2) * 0.03f, 0.16f), bookColors[i]);
        Cat(shelves, "Shelf Cat", new Vector3(shelfX + 0.2f, 1.78f, W - 0.13f), 180f, 0.55f, Snow, CatPose.Sit);
        Plant(shelves, new Vector3(shelfX + 0.25f, 2.24f, W - 0.13f), 0.3f, Lilac, true);
        Cylinder(shelves, "Jar", litMaterial, new Vector3(shelfX - 0.2f, 2.24f + 0.08f, W - 0.13f), new Vector3(0.1f, 0.08f, 0.1f), new Color(0.85f, 0.93f, 0.95f));

        Transform basket = Group("Cat Basket");
        basket.localPosition = new Vector3(shelfX - 0.15f, 0, W - 0.5f);
        Cylinder(basket, "Basket", WoodOrLit(), new Vector3(0, 0.08f, 0), new Vector3(0.62f, 0.08f, 0.5f), new Color(0.88f, 0.72f, 0.5f));
        Cylinder(basket, "Cushion", litMaterial, new Vector3(0, 0.15f, 0), new Vector3(0.52f, 0.03f, 0.42f), Blush);
        Cat(basket, "Basket Cat", new Vector3(0, 0.17f, 0), 200f, 0.95f, Gray, CatPose.Sleep);

        Chalkboard(Group("Chalkboard"), new Vector3(shelfX + 0.75f, 0, W - 0.9f));

        // 大きな観葉植物と、天井から吊るしたグリーン
        Plant(Group("Floor Plant L"), new Vector3(-halfWindow - 2.4f, 0, W - 0.45f), 1.4f, White);
        Plant(Group("Floor Plant R"), new Vector3(halfWindow + 2.3f, 0, W - 0.5f), 1.2f, Terracotta);
        HangingPlant(Group("Hanging Plant L"), new Vector3(-halfWindow - 0.45f, roomHeight, W - 0.45f), 0.9f);
        HangingPlant(Group("Hanging Plant R"), new Vector3(halfWindow + 0.45f, roomHeight, W - 0.45f), 0.75f);

        // 森の隠れ家らしさ：天井の梁、切り株のサイドテーブルときのこ、薪の山、窓辺のシダと苔玉、増やしたグリーン
        Transform forest = Group("Forest Decor");
        for (int i = 0; i < 4; i++)
            Box(forest, "Beam " + i, WoodOrLit(), new Vector3(0, roomHeight - 0.09f, W - 0.6f - i * 1.6f), new Vector3(roomHalfWidth * 2f, 0.16f, 0.14f), Bark * 1.1f);
        Transform stump = Group("Stump Table", forest);
        stump.localPosition = new Vector3(-halfWindow - 0.15f, 0, W - 1.25f);
        Cylinder(stump, "Stump", WoodOrLit(), new Vector3(0, 0.22f, 0), new Vector3(0.38f, 0.22f, 0.38f), Bark);
        Cylinder(stump, "Stump Top", litMaterial, new Vector3(0, 0.443f, 0), new Vector3(0.34f, 0.004f, 0.34f), new Color(0.78f, 0.64f, 0.46f));
        Cylinder(stump, "Moss", litMaterial, new Vector3(0.05f, 0.03f, -0.1f), new Vector3(0.3f, 0.03f, 0.22f), Moss);
        Mug(stump, new Vector3(-0.06f, 0.445f, 0.02f), Sky);
        for (int i = 0; i < 3; i++)
        {
            Vector3 m = new Vector3(0.14f + i * 0.06f, 0f, -0.16f + i * 0.04f);
            float h = 0.05f + 0.025f * (i % 2);
            Cylinder(stump, "Mushroom Stem", litMaterial, m + new Vector3(0, h * 0.5f, 0), new Vector3(0.022f, h * 0.5f, 0.022f), new Color(0.9f, 0.85f, 0.74f));
            Ellipsoid(stump, m + new Vector3(0, h, 0), new Vector3(0.07f, 0.035f, 0.07f), i == 1 ? new Color(0.74f, 0.42f, 0.3f) : new Color(0.68f, 0.52f, 0.36f));
        }
        Transform logs = Group("Firewood", forest);
        logs.localPosition = new Vector3(halfWindow + 2.1f, 0, W - 1.25f);
        for (int row = 0; row < 3; row++)
            for (int i = 0; i < 3 - row; i++)
                Cylinder(logs, "Log", WoodOrLit(), new Vector3((i - (2 - row) * 0.5f) * 0.15f, 0.075f + row * 0.13f, 0), new Vector3(0.14f, 0.24f, 0.14f), Bark * (0.9f + 0.1f * i), Quaternion.Euler(90, 0, 0));
        Ellipsoid(window, new Vector3(-halfWindow - 0.05f, sillTop + 0.05f, W - 0.16f), new Vector3(0.12f, 0.1f, 0.12f), Moss);
        Plant(Group("Floor Plant L2"), new Vector3(-halfWindow - 1.85f, 0, W - 0.35f), 0.8f, Bark);
        Plant(Group("Floor Plant R2"), new Vector3(halfWindow + 2.7f, 0, W - 1.1f), 0.9f, Mint);
        Plant(Group("Fern Corner"), new Vector3(-roomHalfWidth + 0.5f, 0, W - 0.5f), 1.1f, Terracotta);

        // 床：猫の顔のラグ、毛糸玉と遊ぶ猫
        if (rugMaterial != null)
            Quad(Group("Rug"), "Cat Rug", rugMaterial, new Vector3(0, 0.004f, -0.95f), Quaternion.Euler(90, 0, 0), new Vector3(2.4f, 2.4f, 1f), Vector2.zero);
        Transform play = Group("Playing Cat");
        play.localPosition = new Vector3(-1.6f, 0, -0.4f);
        Cat(play, "Floor Cat", Vector3.zero, 140f, 0.9f, Charcoal, CatPose.Loaf);
        YarnBall(play, new Vector3(0.35f, 0.07f, -0.25f), Blush);

        // ---- 照明 ----
        Transform lamps = Group("Lamps");
        Color[] shades = { Blush, Mint, Butter };
        for (int i = 0; i < 3; i++)
            CatEarPendant(lamps, new Vector3((i - 1) * 1.6f, roomHeight, W - 1.05f), 0.75f + (i % 2) * 0.18f, shades[i]);

        // 窓から差しこむ光
        GameObject windowLightObject = new GameObject("Window Light");
        windowLightObject.transform.SetParent(transform, false);
        windowLightObject.transform.localPosition = new Vector3(0, springY, W - 0.1f);
        windowLightObject.transform.localRotation = Quaternion.Euler(30f, 180f, 0f);
        Light sun = windowLightObject.AddComponent<Light>();
        sun.type = LightType.Spot;
        sun.spotAngle = 115f;
        sun.innerSpotAngle = 55f;
        sun.range = length;
        sun.intensity = windowLightIntensity * lightingScale;
        sun.shadows = LightShadows.None;
        sun.color = new Color(0.92f, 0.96f, 0.78f);

        // キャラを正面上からやわらかく照らす光（旧 Room 2 の強いライトの代わり）
        GameObject keyObject = new GameObject("Cafe Key Light");
        keyObject.transform.SetParent(transform, false);
        keyObject.transform.localPosition = new Vector3(0.6f, 2.6f, -2.4f);
        keyObject.transform.LookAt(transform.TransformPoint(new Vector3(0f, 0.9f, 0.2f)));
        Light key = keyObject.AddComponent<Light>();
        key.type = LightType.Spot;
        key.spotAngle = 70f;
        key.innerSpotAngle = 35f;
        key.range = 7f;
        key.intensity = keyLightIntensity * lightingScale;
        key.shadows = LightShadows.None;
        key.color = new Color(1f, 0.96f, 0.9f);

        // 光の筋（窓から斜め下へ）
        if (sunbeamMaterial != null && sunbeamIntensity > 0f)
        {
            Transform beams = Group("Sunbeams");
            for (int i = 0; i < 3; i++)
            {
                float x = (i - 1) * windowWidth * 0.3f;
                // 窓から窓ぎわの床へ急角度で落とし、ソファ（キャラ）より手前には伸ばさない
                Vector3 from = new Vector3(x, springY - 0.2f, W - 0.08f);
                Vector3 to = new Vector3(x * 1.1f - 0.2f, 0.02f, W - 0.9f);
                Sunbeam(beams, from, to, 0.45f - Mathf.Abs(i - 1) * 0.08f);
            }
        }

        CollectRuntimeObjects();
    }

    private Material WoodOrLit() => woodMaterial != null ? woodMaterial : litMaterial;

    // ---- 動き ----

    private void CollectRuntimeObjects()
    {
        catBodies.Clear();
        catTails.Clear();
        catHeads.Clear();
        swayers.Clear();

        foreach (Transform child in GetComponentsInChildren<Transform>(true))
        {
            switch (child.name)
            {
                case "Cat Body": catBodies.Add(child); break;
                case "Cat Tail": catTails.Add(child); break;
                case "Cat Head": catHeads.Add(child); break;
                case "Curtain L":
                case "Curtain R":
                case "Bunting":
                case "Hanging Pot":
                case "Yarn":
                    swayers.Add(child); break;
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

        FindCharacterLights();
        float t = Time.time;
        for (int i = 0; i < catBodies.Count; i++)
        {
            Transform body = catBodies[i];
            if (body == null) continue;
            float breath = 1f + 0.025f * Mathf.Sin(t * (1.1f + 0.13f * i) + i * 1.7f);
            body.localScale = new Vector3(1f, breath, 1f + (breath - 1f) * 0.5f);
        }

        for (int i = 0; i < catTails.Count; i++)
        {
            Transform tail = catTails[i];
            if (tail == null) continue;
            float lazy = Mathf.Sin(t * 0.35f + i * 2.3f);
            float flick = Mathf.Pow(Mathf.Max(0f, lazy), 6f) * Mathf.Sin(t * 5f + i);
            tail.localRotation = Quaternion.Euler(0f, 12f * Mathf.Sin(t * 0.6f + i) + 20f * flick, 0f);
        }

        for (int i = 0; i < catHeads.Count; i++)
        {
            Transform head = catHeads[i];
            if (head == null) continue;
            float tilt = Mathf.SmoothStep(-1f, 1f, 0.5f + 0.5f * Mathf.Sin(t * 0.21f + i * 2.9f));
            float look = Mathf.Sin(t * 0.13f + i * 1.1f);
            head.localRotation = Quaternion.Euler(4f * Mathf.Sin(t * 0.4f + i), 18f * look * look * look, 9f * tilt);
        }

        for (int i = 0; i < swayers.Count; i++)
        {
            Transform sway = swayers[i];
            if (sway == null) continue;
            if (sway.name == "Yarn")
            {
                // 毛糸玉：ときどき猫にちょいっと押されて転がる
                float push = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * 0.5f + 1f)), 8f);
                sway.localRotation = Quaternion.Euler(0f, 0f, -push * 40f + Mathf.Sin(t * 0.5f) * 5f);
                continue;
            }
            sway.localRotation = Quaternion.Euler(0.8f * Mathf.Sin(t * 0.7f + i * 1.3f), 0f, 0.7f * Mathf.Sin(t * 0.5f + i * 2.1f));
        }
    }

    // ---- 窓まわり ----

    // アーチ（楕円の上半分）を短い棒でつないで枠にする
    private void ArchFrame(Transform parent, string objectName, Vector3 center, float radiusX, float radiusY, float thickness, float depth, Color color)
    {
        Transform arch = Group(objectName, parent);
        const int segments = 18;
        Vector3 previous = center + new Vector3(radiusX, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float angle = Mathf.PI * i / segments;
            Vector3 point = center + new Vector3(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY, 0f);
            Bar(arch, "Arch Piece", previous, point, thickness, color, depth);
            previous = point;
        }
    }

    private void FlowerBox(Transform parent, Vector3 localPosition, float width)
    {
        Transform box = Group("Flower Box", parent);
        box.localPosition = localPosition;
        Box(box, "Planter", litMaterial, new Vector3(0, 0.08f, 0), new Vector3(width, 0.16f, 0.2f), Mint);
        Box(box, "Planter Rim", litMaterial, new Vector3(0, 0.165f, 0), new Vector3(width + 0.03f, 0.02f, 0.22f), White);
        Color[] petals = { Blush, White, Butter, Lilac, DustyPink };
        int count = Mathf.RoundToInt(width * 11f);
        for (int i = 0; i < count; i++)
        {
            float x = Mathf.Lerp(-width * 0.44f, width * 0.44f, i / (float)Mathf.Max(1, count - 1));
            float y = 0.2f + Hash(i * 3) * 0.08f;
            float z = (Hash(i * 7) - 0.5f) * 0.1f;
            Ellipsoid(box, new Vector3(x, y - 0.04f, z), new Vector3(0.07f, 0.06f, 0.07f), Hash(i) > 0.5f ? Leaf : LeafLight);
            Ellipsoid(box, new Vector3(x + 0.015f, y + 0.02f, z - 0.02f), Vector3.one * 0.055f, petals[i % petals.Length]);
            Ellipsoid(box, new Vector3(x + 0.015f, y + 0.035f, z - 0.045f), Vector3.one * 0.018f, Butter);
        }
    }

    // 肉球フラッグのガーランド：たるんだひもに、パステルの三角旗と白い肉球
    private void Bunting(Transform parent, Vector3 from, Vector3 to, float sag, int flags)
    {
        Transform bunting = Group("Bunting", parent);
        bunting.localPosition = (from + to) * 0.5f;
        Vector3 a = from - bunting.localPosition, b = to - bunting.localPosition;
        Color[] colors = { Leaf, LeafLight, Moss, Butter, Terracotta };
        Vector3 previous = a;
        const int ropeSegments = 20;
        for (int i = 1; i <= ropeSegments; i++)
        {
            float u = i / (float)ropeSegments;
            Vector3 point = Vector3.Lerp(a, b, u) + Vector3.down * sag * 4f * u * (1f - u);
            Bar(bunting, "Rope", previous, point, 0.012f, new Color(0.45f, 0.36f, 0.26f));
            previous = point;
        }

        for (int i = 0; i < flags; i++)
        {
            float u = (i + 0.5f) / flags;
            Vector3 top = Vector3.Lerp(a, b, u) + Vector3.down * sag * 4f * u * (1f - u);
            GameObject flag = new GameObject("Flag " + i);
            flag.transform.SetParent(bunting, false);
            flag.transform.localPosition = top + new Vector3(0f, 0f, -0.01f);
            flag.AddComponent<MeshFilter>().sharedMesh = FlagMesh();
            Renderer renderer = flag.AddComponent<MeshRenderer>();
            Setup(renderer, litMaterial);
            CafeTint.SetColor(renderer, colors[i % colors.Length]);
            // 葉の葉脈
            Bar(bunting, "Vein", top + new Vector3(0f, -0.01f, -0.016f), top + new Vector3(0f, -0.2f, -0.016f), 0.006f, colors[i % colors.Length] * 0.7f);
        }
    }

    // 窓から差しこむ光の筋（十字に組んだ2枚の板。根元が明るく先が消える）
    private void Sunbeam(Transform parent, Vector3 from, Vector3 to, float width)
    {
        GameObject beam = new GameObject("Sunbeam");
        beam.transform.SetParent(parent, false);
        beam.transform.localPosition = from;
        Vector3 direction = to - from;
        beam.transform.localRotation = Quaternion.LookRotation(direction.normalized, Vector3.up);
        beam.AddComponent<MeshFilter>().sharedMesh = ShaftMesh(direction.magnitude, width, width * 1.6f);
        Renderer renderer = beam.AddComponent<MeshRenderer>();
        Setup(renderer, sunbeamMaterial);
        CafeTint.SetColor(renderer, new Color(1f, 0.93f, 0.78f));
        CafeTint.SetFloat(renderer, "_Intensity", sunbeamIntensity);
        CafeTint.SetFloat(renderer, "_EdgeSoftness", 0.6f);
        CafeTint.SetFloat(renderer, "_Falloff", 1.2f);
    }

    // ---- 照明 ----

    // 猫耳つきのドーム型ペンダントライト
    private void CatEarPendant(Transform parent, Vector3 localPosition, float drop, Color shade)
    {
        Transform pendant = Group("Pendant " + parent.childCount, parent);
        pendant.localPosition = localPosition;
        Cylinder(pendant, "Cord", litMaterial, new Vector3(0, -drop * 0.5f, 0), new Vector3(0.012f, drop * 0.5f, 0.012f), White);
        Transform dome = Group("Dome", pendant);
        dome.localPosition = new Vector3(0, -drop - 0.1f, 0);
        // 半球のかさ（球を下半分だけ見せる代わりに、平たい球＋縁取りで表現）
        Ellipsoid(dome, Vector3.zero, new Vector3(0.36f, 0.24f, 0.36f), shade);
        Cylinder(dome, "Rim", litMaterial, new Vector3(0, -0.06f, 0), new Vector3(0.37f, 0.012f, 0.37f), White);
        for (int side = -1; side <= 1; side += 2)
        {
            if (earMesh == null) earMesh = CreateEarMesh();
            GameObject ear = new GameObject("Lamp Ear");
            ear.transform.SetParent(dome, false);
            ear.transform.localPosition = new Vector3(side * 0.09f, 0.08f, 0f);
            ear.transform.localRotation = Quaternion.Euler(0f, 0f, -side * 22f);
            ear.transform.localScale = new Vector3(0.11f, 0.11f, 0.06f);
            ear.AddComponent<MeshFilter>().sharedMesh = earMesh;
            Renderer renderer = ear.AddComponent<MeshRenderer>();
            Setup(renderer, litMaterial);
            CafeTint.SetColor(renderer, shade);
        }

        Renderer bulb = Primitive(PrimitiveType.Sphere, dome, "Bulb", glowMaterial, new Vector3(0, -0.08f, 0), Vector3.one * 0.1f, null, Quaternion.identity);
        SetGlow(bulb, bulbColor, bulbGlow);

        GameObject lightObject = new GameObject("Pendant Light");
        lightObject.transform.SetParent(dome, false);
        lightObject.transform.localPosition = new Vector3(0, -0.14f, 0);
        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = bulbColor;
        light.intensity = pendantIntensity * lightingScale;
        light.range = 4f;
        light.shadows = LightShadows.None;
    }

    // ---- 家具・小物 ----

    private void CatTower(Transform tower)
    {
        Color sisal = new Color(0.9f, 0.82f, 0.66f);
        Box(tower, "Base", litMaterial, new Vector3(0, 0.035f, 0), new Vector3(0.8f, 0.07f, 0.62f), White);
        Cylinder(tower, "Post A", litMaterial, new Vector3(-0.2f, 0.75f, -0.1f), new Vector3(0.12f, 0.72f, 0.12f), sisal);
        Cylinder(tower, "Post B", litMaterial, new Vector3(0.22f, 0.55f, 0.12f), new Vector3(0.12f, 0.52f, 0.12f), sisal);
        Cylinder(tower, "Post C", litMaterial, new Vector3(0.02f, 1.62f, 0.02f), new Vector3(0.12f, 0.4f, 0.12f), sisal);
        Cylinder(tower, "Platform 1", litMaterial, new Vector3(0.22f, 1.08f, 0.12f), new Vector3(0.52f, 0.03f, 0.52f), Mint);
        Cylinder(tower, "Platform 2", litMaterial, new Vector3(-0.2f, 1.48f, -0.1f), new Vector3(0.5f, 0.03f, 0.5f), Blush);
        // てっぺんの丸いベッド（ふち付き）
        Cylinder(tower, "Top Bed", litMaterial, new Vector3(0.02f, 2.04f, 0.02f), new Vector3(0.58f, 0.04f, 0.58f), Butter);
        Torus(tower, "Top Bed Rim", new Vector3(0.02f, 2.1f, 0.02f), 0.27f, 0.05f, Butter);
        // ゆれるポンポンのおもちゃ
        Transform toy = Group("Hanging Pot", tower);
        toy.localPosition = new Vector3(0.45f, 1.06f, 0.12f);
        Cylinder(toy, "Toy String", litMaterial, new Vector3(0, -0.15f, 0), new Vector3(0.006f, 0.15f, 0.006f), White);
        Ellipsoid(toy, new Vector3(0, -0.32f, 0), Vector3.one * 0.08f, Lilac);

        Cat(tower, "Tower Cat Loaf", new Vector3(0.22f, 1.1f, 0.12f), 200f, 0.82f, Cream, CatPose.Loaf);
        Cat(tower, "Tower Cat Sit", new Vector3(0.02f, 2.08f, 0.02f), 190f, 0.82f, Snow, CatPose.Sit);
    }

    private void PictureFrame(Transform parent, Vector3 localPosition, Vector2 size, int posterIndex, Color frameColor)
    {
        Transform picture = Group("Picture", parent);
        picture.localPosition = localPosition;
        const float border = 0.04f;
        Box(picture, "Frame", litMaterial, Vector3.zero, new Vector3(size.x + border * 2f, size.y + border * 2f, 0.03f), frameColor);
        Material poster = posterMaterials != null && posterMaterials.Length > 0 ? posterMaterials[posterIndex % posterMaterials.Length] : null;
        if (poster != null)
            Quad(picture, "Poster", poster, new Vector3(0, 0, -0.017f), Quaternion.identity, new Vector3(size.x, size.y, 1f), Vector2.zero);
        else
            Box(picture, "Poster", litMaterial, new Vector3(0, 0, -0.017f), new Vector3(size.x, size.y, 0.002f), White);
    }

    private void Plant(Transform parent, Vector3 localPosition, float height, Color potColor, bool trailing = false)
    {
        Transform plant = Group(trailing ? "Trailing Plant" : "Plant", parent);
        plant.localPosition = localPosition;
        float potHeight = height * 0.32f;
        Cylinder(plant, "Pot", litMaterial, new Vector3(0, potHeight * 0.5f, 0), new Vector3(height * 0.3f, potHeight * 0.5f, height * 0.3f), potColor);
        Cylinder(plant, "Pot Rim", litMaterial, new Vector3(0, potHeight, 0), new Vector3(height * 0.33f, height * 0.02f, height * 0.33f), potColor * 0.92f);
        int leaves = trailing ? 8 : 11;
        for (int i = 0; i < leaves; i++)
        {
            float a = i * 2.4f;
            float r = height * (trailing ? 0.17f : 0.13f) * (0.4f + Hash(i + (int)(height * 100f)) * 0.7f);
            float y = trailing ? potHeight - i * height * 0.07f : potHeight + height * (0.15f + 0.55f * Hash(i + 3));
            float s = height * (trailing ? 0.14f : 0.26f) * (0.7f + 0.4f * Hash(i + 9));
            Ellipsoid(plant, new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r), new Vector3(s, s * 0.75f, s), i % 2 == 0 ? Leaf : LeafLight);
        }
    }

    // 天井から吊るしたマクラメのプラントハンガー
    private void HangingPlant(Transform holder, Vector3 localPosition, float drop)
    {
        Transform pot = Group("Hanging Pot", holder);
        pot.localPosition = localPosition;
        for (int i = 0; i < 3; i++)
        {
            float a = i * Mathf.PI * 2f / 3f;
            Bar(pot, "Macrame", Vector3.zero, new Vector3(Mathf.Cos(a) * 0.12f, -drop, Mathf.Sin(a) * 0.12f), 0.01f, new Color(0.62f, 0.54f, 0.42f));
        }
        Plant(pot, new Vector3(0, -drop - 0.02f, 0), 0.42f, White, true);
    }

    private void Mug(Transform parent, Vector3 localPosition, Color color)
    {
        Transform mug = Group("Mug", parent);
        mug.localPosition = localPosition;
        Cylinder(mug, "Cup", litMaterial, new Vector3(0, 0.05f, 0), new Vector3(0.08f, 0.05f, 0.08f), color);
        Cylinder(mug, "Latte", litMaterial, new Vector3(0, 0.1f, 0), new Vector3(0.068f, 0.002f, 0.068f), new Color(0.9f, 0.78f, 0.62f));
        Torus(mug, "Handle", new Vector3(0.05f, 0.05f, 0), 0.022f, 0.008f, color, Quaternion.Euler(90, 0, 0));
    }

    private void YarnBall(Transform parent, Vector3 localPosition, Color color)
    {
        Transform yarn = Group("Yarn", parent);
        yarn.localPosition = localPosition;
        Ellipsoid(yarn, Vector3.zero, Vector3.one * 0.14f, color);
        for (int i = 0; i < 3; i++)
            Torus(yarn, "Yarn Line", Vector3.zero, 0.07f, 0.006f, color * 0.85f, Quaternion.Euler(i * 60f, i * 40f, 30f));
        Bar(yarn, "Yarn Tail", new Vector3(0.05f, -0.05f, 0f), new Vector3(0.35f, -0.065f, 0.12f), 0.008f, color * 0.85f);
    }

    private void Chalkboard(Transform board, Vector3 localPosition)
    {
        board.localPosition = localPosition;
        board.localRotation = Quaternion.Euler(8f, -12f, 0f);
        Box(board, "Leg L", litMaterial, new Vector3(-0.32f, 0.45f, 0.05f), new Vector3(0.04f, 0.9f, 0.04f), White);
        Box(board, "Leg R", litMaterial, new Vector3(0.32f, 0.45f, 0.05f), new Vector3(0.04f, 0.9f, 0.04f), White);
        Box(board, "Frame", litMaterial, new Vector3(0, 0.62f, 0.02f), new Vector3(0.7f, 0.56f, 0.03f), White);
        Box(board, "Board", litMaterial, new Vector3(0, 0.62f, 0f), new Vector3(0.62f, 0.48f, 0.025f), new Color(0.2f, 0.26f, 0.22f));

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (font != null)
        {
            Text(board, "MORI NEKO", new Vector3(0, 0.78f, -0.016f), 0.055f, font, new Color(0.98f, 0.96f, 0.92f));
            Text(board, "~ forest cat cafe ~", new Vector3(0, 0.69f, -0.016f), 0.03f, font, new Color(1f, 0.82f, 0.86f));
            Text(board, "herb tea . quiet . cats", new Vector3(0, 0.6f, -0.016f), 0.026f, font, new Color(0.8f, 0.95f, 0.88f));
            Text(board, "please whisper", new Vector3(0, 0.52f, -0.016f), 0.022f, font, new Color(1f, 0.93f, 0.7f));
        }

        Color chalk = new Color(0.86f, 0.92f, 0.78f);
        Vector3 pawCenter = new Vector3(0.21f, 0.44f, -0.014f);
        Disc(board, pawCenter, 0.05f, 0.04f, chalk);
        for (int toe = -1; toe <= 1; toe++)
            Disc(board, pawCenter + new Vector3(toe * 0.027f, 0.04f - Mathf.Abs(toe) * 0.008f, 0f), 0.02f, 0.022f, chalk);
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
        Color inner = new Color(1f, 0.74f, 0.78f);
        Color nose = new Color(0.98f, 0.6f, 0.66f);
        Color eye = new Color(0.12f, 0.1f, 0.1f);
        Color muzzle = Color.Lerp(fur, Color.white, 0.45f);
        bool eyesClosed = pose != CatPose.Sit;

        switch (pose)
        {
            case CatPose.Sit:
                Ellipsoid(body, new Vector3(0, 0.15f, 0), new Vector3(0.26f, 0.3f, 0.26f), fur);
                Ellipsoid(body, new Vector3(0, 0.05f, 0.05f), new Vector3(0.3f, 0.12f, 0.3f), fur);
                Ellipsoid(body, new Vector3(0, 0.2f, 0.09f), new Vector3(0.14f, 0.16f, 0.1f), muzzle);
                Ellipsoid(body, new Vector3(-0.06f, 0.03f, 0.12f), new Vector3(0.07f, 0.06f, 0.1f), muzzle);
                Ellipsoid(body, new Vector3(0.06f, 0.03f, 0.12f), new Vector3(0.07f, 0.06f, 0.1f), muzzle);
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

        // 頭・耳・顔（ほっぺの赤みつき）
        Ellipsoid(head, Vector3.zero, new Vector3(0.2f, 0.17f, 0.18f), fur);
        Ellipsoid(head, new Vector3(0, -0.035f, 0.07f), new Vector3(0.09f, 0.06f, 0.05f), muzzle);
        for (int side = -1; side <= 1; side += 2)
        {
            Ear(head, new Vector3(side * 0.058f, 0.068f, -0.005f), side, fur, inner);
            if (eyesClosed)
                Ellipsoid(head, new Vector3(side * 0.044f, 0.01f, 0.085f), new Vector3(0.034f, 0.006f, 0.01f), eye);
            else
            {
                Ellipsoid(head, new Vector3(side * 0.044f, 0.012f, 0.08f), new Vector3(0.03f, 0.034f, 0.014f), eye);
                Ellipsoid(head, new Vector3(side * 0.044f - 0.006f, 0.02f, 0.087f), Vector3.one * 0.009f, Color.white);
            }
            Ellipsoid(head, new Vector3(side * 0.068f, -0.02f, 0.07f), new Vector3(0.03f, 0.016f, 0.01f), new Color(1f, 0.72f, 0.76f));
        }

        Ellipsoid(head, new Vector3(0, -0.018f, 0.1f), new Vector3(0.018f, 0.012f, 0.01f), nose);
        if (pose == CatPose.Sit)
        {
            // 首元のリボン
            Ellipsoid(body, new Vector3(-0.03f, 0.29f, 0.1f), new Vector3(0.05f, 0.035f, 0.02f), Blush);
            Ellipsoid(body, new Vector3(0.03f, 0.29f, 0.1f), new Vector3(0.05f, 0.035f, 0.02f), Blush);
            Ellipsoid(body, new Vector3(0f, 0.29f, 0.11f), Vector3.one * 0.022f, DustyPink);
        }
    }

    private void TailChain(Transform tail, Color fur, Vector3[] points)
    {
        Vector3 previous = Vector3.zero;
        foreach (Vector3 point in points)
        {
            Vector3 delta = point - previous;
            Primitive(PrimitiveType.Capsule, tail, "Tail Segment", litMaterial, (previous + point) * 0.5f,
                new Vector3(0.045f, delta.magnitude * 0.5f + 0.02f, 0.045f), fur, Quaternion.FromToRotation(Vector3.up, delta.normalized));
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
        ear.transform.localScale = new Vector3(0.078f, 0.078f, 0.05f);
        ear.AddComponent<MeshFilter>().sharedMesh = earMesh;
        Renderer renderer = ear.AddComponent<MeshRenderer>();
        Setup(renderer, litMaterial);
        CafeTint.SetColor(renderer, fur);

        GameObject innerEar = new GameObject("Inner Ear");
        innerEar.transform.SetParent(ear.transform, false);
        innerEar.transform.localPosition = new Vector3(0, 0.08f, 0.2f);
        innerEar.transform.localScale = new Vector3(0.6f, 0.65f, 0.6f);
        innerEar.AddComponent<MeshFilter>().sharedMesh = earMesh;
        Renderer innerRenderer = innerEar.AddComponent<MeshRenderer>();
        Setup(innerRenderer, litMaterial);
        CafeTint.SetColor(innerRenderer, inner);
    }

    // ---- 部品づくり ----

    private Transform Group(string groupName, Transform parent = null)
    {
        GameObject group = new GameObject(groupName);
        group.transform.SetParent(parent != null ? parent : transform, false);
        return group.transform;
    }

    private static GameObject Quad(Transform parent, string objectName, Material material, Vector3 localPosition, Quaternion localRotation, Vector3 localScale, Vector2 tiling, Color? color = null)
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
        if (tiling != Vector2.zero) CafeTint.SetTiling(renderer, tiling);
        if (color.HasValue) CafeTint.SetColor(renderer, color.Value);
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

    // 平たい円盤（壁やガーランドに貼る肉球など。-Z 側を向く）
    private void Disc(Transform parent, Vector3 localPosition, float width, float height, Color color)
    {
        Primitive(PrimitiveType.Cylinder, parent, "Dot", litMaterial, localPosition, new Vector3(width, 0.002f, height), color, Quaternion.Euler(90, 0, 0));
    }

    // 2点を結ぶ細い棒
    private void Bar(Transform parent, string objectName, Vector3 from, Vector3 to, float thickness, Color color, float depth = -1f)
    {
        Vector3 delta = to - from;
        if (delta.sqrMagnitude < 0.000001f) return;
        Primitive(PrimitiveType.Cube, parent, objectName, litMaterial, (from + to) * 0.5f,
            new Vector3(thickness, delta.magnitude + thickness, depth > 0f ? depth : thickness), color,
            Quaternion.FromToRotation(Vector3.up, delta.normalized));
    }

    // ドーナツ形（輪っか）を小さな棒でつないで作る
    private void Torus(Transform parent, string objectName, Vector3 localPosition, float radius, float thickness, Color color, Quaternion? rotation = null)
    {
        Transform ring = Group(objectName, parent);
        ring.localPosition = localPosition;
        ring.localRotation = rotation ?? Quaternion.identity;
        const int segments = 16;
        for (int i = 0; i < segments; i++)
        {
            float a0 = i * Mathf.PI * 2f / segments, a1 = (i + 1) * Mathf.PI * 2f / segments;
            Bar(ring, "Ring Piece", new Vector3(Mathf.Cos(a0) * radius, 0f, Mathf.Sin(a0) * radius), new Vector3(Mathf.Cos(a1) * radius, 0f, Mathf.Sin(a1) * radius), thickness * 2f, color);
        }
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
        if (color.HasValue) CafeTint.SetColor(renderer, color.Value);
        return renderer;
    }

    private static void Setup(Renderer renderer, Material material)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    private static void SetGlow(Renderer renderer, Color color, float intensity)
    {
        CafeTint.SetColor(renderer, color);
        CafeTint.SetFloat(renderer, "_Intensity", intensity);
        CafeTint.SetFloat(renderer, "_ChaseDepth", 0f);
    }

    private static float Hash(int n)
    {
        return Mathf.Repeat(Mathf.Sin(n * 127.1f) * 43758.5453f, 1f);
    }

    // ---- メッシュ ----

    private static Mesh flagMesh;

    // 下向きの三角旗（上辺が y=0、幅 0.2、高さ 0.24）
    private static Mesh FlagMesh()
    {
        if (flagMesh != null) return flagMesh;
        // 表と裏で頂点を分ける（共有すると法線が打ち消し合って黒くなる）
        flagMesh = new Mesh { name = "Bunting Flag" };
        Vector3 a = new Vector3(-0.1f, 0f, 0f), b = new Vector3(0.1f, 0f, 0f), c = new Vector3(0f, -0.24f, 0f);
        flagMesh.vertices = new[] { a, b, c, a, b, c };
        flagMesh.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.forward, Vector3.forward, Vector3.forward };
        flagMesh.triangles = new[] { 0, 1, 2, 3, 5, 4 };
        flagMesh.RecalculateBounds();
        return flagMesh;
    }

    // 光の筋：+Z 方向へ伸びる、十字に組んだ2枚の板。uv.y が根元 0 → 先端 1
    private static Mesh ShaftMesh(float length, float startWidth, float endWidth)
    {
        var mesh = new Mesh { name = "Sunbeam Shaft" };
        var vertices = new List<Vector3>();
        var uvs = new List<Vector2>();
        var normals = new List<Vector3>();
        var triangles = new List<int>();
        for (int plane = 0; plane < 2; plane++)
        {
            Vector3 side = plane == 0 ? Vector3.right : Vector3.up;
            Vector3 normal = plane == 0 ? Vector3.up : Vector3.right;
            int start = vertices.Count;
            vertices.Add(-side * startWidth * 0.5f);
            vertices.Add(side * startWidth * 0.5f);
            vertices.Add(-side * endWidth * 0.5f + Vector3.forward * length);
            vertices.Add(side * endWidth * 0.5f + Vector3.forward * length);
            uvs.Add(new Vector2(0, 0)); uvs.Add(new Vector2(1, 0)); uvs.Add(new Vector2(0, 1)); uvs.Add(new Vector2(1, 1));
            for (int i = 0; i < 4; i++) normals.Add(normal);
            triangles.AddRange(new[] { start, start + 2, start + 1, start + 1, start + 2, start + 3 });
        }
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uvs);
        mesh.SetNormals(normals);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        return mesh;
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

    private static void SafeDestroy(Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
