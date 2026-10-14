using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 黒い部屋・大型LEDウォール・ネオン・動くスポットライト（光の筋つき）で作る「ライブスタジオ」背景。
/// このオブジェクトの位置が床の中心（ソファの真下）、向き（+Z）がカメラから見て奥の方向。
/// 位置と向きはインストーラーがカメラとソファから自動で決める。手で動かした後は「背景を作り直す」は不要（子ごと動く）。
/// Build() で床・壁・天井・LEDウォール・ネオン・トラスとライトを子として作り、Update でライトを動かす。
/// </summary>
[DisallowMultipleComponent]
public sealed class LiveStudioBackground : MonoBehaviour
{
    [Header("寸法（m）。z は奥行き方向（+z が奥、0 がソファの位置）")]
    public float wallDistance = 3.2f;
    public float wallWidth = 12f;
    public float wallHeight = 5f;
    public float wallBottom = 0.3f;
    public float roomHalfWidth = 9f;
    public float roomHeight = 7f;
    public float roomFront = -10f;

    [Header("サイドの縦長LEDパネル")]
    public bool sidePanels = true;
    public float sidePanelWidth = 1.6f;
    public float sidePanelGap = 0.6f;
    public float sidePanelAngle = 22f;

    [Header("マテリアル（インストーラーが設定）")]
    public Material screenMaterial;
    public Material sidePanelMaterial;
    public Material blackMaterial;
    public Material floorMaterial;
    public Material neonMaterial;
    public Material beamMaterial;

    [Header("配色（ネオン・ライト）")]
    public Color colorA = new Color(1f, 0.18f, 0.58f);
    public Color colorB = new Color(0.13f, 0.83f, 1f);
    public Color colorC = new Color(0.48f, 0.17f, 1f);

    [Header("動くライト")]
    [Range(0, 8)] public int moverCount = 6;
    [Tooltip("動くスポットライトの明るさ。キャラが照らされすぎる場合は下げてください。")]
    public float moverIntensity = 120f;
    public float moverRange = 16f;
    public float moverSpotAngle = 16f;
    public float moverSpeed = 1f;
    [Tooltip("スモークに当たった光の筋の明るさ。0 で非表示。")]
    public float beamIntensity = 0.3f;

    [Header("LEDウォールの照り返し（床やソファを画面の色で照らす）")]
    public float washIntensity = 60f;

    // インストーラーが隠したもの。撤去時に元へ戻す。
    [HideInInspector] public List<GameObject> deactivatedObjects = new List<GameObject>();
    [HideInInspector] public List<Renderer> disabledRenderers = new List<Renderer>();
    [HideInInspector] public List<Light> disabledLights = new List<Light>();

    private readonly List<Light> movers = new List<Light>();
    private readonly List<Renderer> beams = new List<Renderer>();
    private Light wash;
    private MaterialPropertyBlock block;

    private void OnEnable()
    {
        CollectRuntimeObjects();
    }

    private void Start()
    {
        Camera streamCamera = Camera.main;
        if (streamCamera != null)
        {
            streamCamera.clearFlags = CameraClearFlags.SolidColor;
            streamCamera.backgroundColor = Color.black;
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

        float center = (roomFront + wallDistance + 1f) * 0.5f;
        float length = wallDistance + 1f - roomFront;
        float backZ = wallDistance + 1f;

        // 床・天井・壁。マテリアルは両面描画なので、裏から見ても抜けない。
        Transform shell = CreateGroup("Studio Shell");
        CreateQuad(shell, "Floor", floorMaterial, new Vector3(0, 0, center), Quaternion.Euler(90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1));
        CreateQuad(shell, "Ceiling", blackMaterial, new Vector3(0, roomHeight, center), Quaternion.Euler(-90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1));
        CreateQuad(shell, "Back Wall", blackMaterial, new Vector3(0, roomHeight * 0.5f, backZ), Quaternion.identity, new Vector3(roomHalfWidth * 2f, roomHeight, 1));
        CreateQuad(shell, "Left Wall", blackMaterial, new Vector3(-roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, -90, 0), new Vector3(length, roomHeight, 1));
        CreateQuad(shell, "Right Wall", blackMaterial, new Vector3(roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, 90, 0), new Vector3(length, roomHeight, 1));
        CreateQuad(shell, "Front Wall", blackMaterial, new Vector3(0, roomHeight * 0.5f, roomFront), Quaternion.Euler(0, 180, 0), new Vector3(roomHalfWidth * 2f, roomHeight, 1));

        // 大型LEDウォールと、細く光る枠
        Transform screen = CreateGroup("LED Wall");
        float wallCenterY = wallBottom + wallHeight * 0.5f;
        CreateQuad(screen, "Main Screen", screenMaterial, new Vector3(0, wallCenterY, wallDistance), Quaternion.identity, new Vector3(wallWidth, wallHeight, 1));
        const float frame = 0.035f;
        Color frameColor = Color.Lerp(colorC, Color.white, 0.55f);
        CreateBar(screen, "Frame Top", new Vector3(0, wallBottom + wallHeight + frame, wallDistance - 0.01f), new Vector3(wallWidth + frame * 4f, frame, frame), frameColor, 0.5f, 0.15f);
        CreateBar(screen, "Frame Bottom", new Vector3(0, wallBottom - frame, wallDistance - 0.01f), new Vector3(wallWidth + frame * 4f, frame, frame), frameColor, 0.5f, 0.15f);
        CreateBar(screen, "Frame Left", new Vector3(-wallWidth * 0.5f - frame, wallCenterY, wallDistance - 0.01f), new Vector3(frame, wallHeight, frame), frameColor, 0.5f, 0.15f);
        CreateBar(screen, "Frame Right", new Vector3(wallWidth * 0.5f + frame, wallCenterY, wallDistance - 0.01f), new Vector3(frame, wallHeight, frame), frameColor, 0.5f, 0.15f);

        // 左右に少し内向きの縦長LEDパネル
        if (sidePanels)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                float x = side * (wallWidth * 0.5f + sidePanelGap + sidePanelWidth * 0.5f);
                float z = wallDistance - Mathf.Sin(sidePanelAngle * Mathf.Deg2Rad) * sidePanelWidth * 0.5f;
                CreateQuad(screen, side < 0 ? "Side Panel L" : "Side Panel R", sidePanelMaterial != null ? sidePanelMaterial : screenMaterial,
                    new Vector3(x, wallCenterY, z), Quaternion.Euler(0, side * sidePanelAngle, 0), new Vector3(sidePanelWidth, wallHeight, 1));
            }
        }

        // ネオン：壁の足元のライン、床の奥行き方向のライン、天井のバー、側壁の縦スリット
        Transform neon = CreateGroup("Neon");
        CreateBar(neon, "Floor Line Back", new Vector3(0, 0.012f, wallDistance - 0.25f), new Vector3(wallWidth + 2f, 0.02f, 0.04f), colorA, 3f, 0.5f);
        for (int side = -1; side <= 1; side += 2)
        {
            float x = side * (wallWidth * 0.5f + 0.4f);
            float runLength = wallDistance - 0.25f - (roomFront + 1.5f);
            CreateBar(neon, side < 0 ? "Floor Line L" : "Floor Line R",
                new Vector3(x, 0.012f, roomFront + 1.5f + runLength * 0.5f), new Vector3(0.04f, 0.02f, runLength), colorB, 2f, 0.6f);
        }

        for (int row = 0; row < 3; row++)
        {
            float z = wallDistance - 1.2f - row * 2.4f;
            CreateBar(neon, "Ceiling Bar " + row, new Vector3(0, roomHeight - 0.35f, z), new Vector3(roomHalfWidth * 1.6f, 0.05f, 0.05f), row % 2 == 0 ? colorC : colorA, 2.5f, 0.5f);
        }

        for (int side = -1; side <= 1; side += 2)
        {
            for (int slit = 0; slit < 5; slit++)
            {
                float z = wallDistance - 0.8f - slit * 2.2f;
                if (z < roomFront + 1f) break;
                CreateBar(neon, $"Wall Slit {(side < 0 ? "L" : "R")}{slit}",
                    new Vector3(side * (roomHalfWidth - 0.05f), roomHeight * 0.45f, z), new Vector3(0.04f, roomHeight * 0.55f, 0.04f), colorC, 1.4f, 0.3f);
            }
        }

        // トラスと動くライト（光の筋つき）
        Transform truss = CreateGroup("Studio Truss");
        float trussY = roomHeight - 0.8f;
        for (int row = 0; row < 2; row++)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = "Truss Bar " + row;
            SafeDestroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(truss, false);
            bar.transform.localPosition = new Vector3(0, trussY + 0.12f, wallDistance - 0.9f - row * 3f);
            bar.transform.localScale = new Vector3(wallWidth, 0.1f, 0.1f);
            SetupRenderer(bar.GetComponent<Renderer>(), blackMaterial);
        }

        Mesh beamMesh = CreateConeMesh(moverRange * 0.75f, moverSpotAngle);
        for (int i = 0; i < moverCount; i++)
        {
            GameObject lightObject = new GameObject("Mover Light " + i);
            lightObject.transform.SetParent(truss, false);
            float x = Mathf.Lerp(-wallWidth * 0.42f, wallWidth * 0.42f, moverCount > 1 ? i / (float)(moverCount - 1) : 0.5f);
            lightObject.transform.localPosition = new Vector3(x, trussY, wallDistance - 0.9f - (i % 2) * 3f);
            lightObject.transform.localRotation = Quaternion.Euler(90, 0, 0);

            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.intensity = moverIntensity;
            light.range = moverRange;
            light.spotAngle = moverSpotAngle;
            light.innerSpotAngle = moverSpotAngle * 0.5f;
            light.shadows = LightShadows.None;
            light.color = MoverColor(i, 0f);

            // 灯体（小さな黒い箱と光る前面）
            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Cube);
            head.name = "Head";
            SafeDestroy(head.GetComponent<Collider>());
            head.transform.SetParent(lightObject.transform, false);
            head.transform.localPosition = new Vector3(0, 0, -0.12f);
            head.transform.localScale = new Vector3(0.2f, 0.2f, 0.26f);
            SetupRenderer(head.GetComponent<Renderer>(), blackMaterial);

            if (beamMaterial != null && beamIntensity > 0f)
            {
                GameObject beam = new GameObject("Beam");
                beam.transform.SetParent(lightObject.transform, false);
                beam.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                SetupRenderer(beam.AddComponent<MeshRenderer>(), beamMaterial);
            }
        }

        // LEDウォールの照り返し：壁から手前へ広く当てる柔らかい光
        GameObject washObject = new GameObject("Screen Wash");
        washObject.transform.SetParent(transform, false);
        washObject.transform.localPosition = new Vector3(0, wallCenterY, wallDistance - 0.3f);
        washObject.transform.localRotation = Quaternion.Euler(12f, 180f, 0f);
        Light washLight = washObject.AddComponent<Light>();
        washLight.type = LightType.Spot;
        washLight.spotAngle = 120f;
        washLight.innerSpotAngle = 60f;
        washLight.range = wallDistance - roomFront;
        washLight.intensity = washIntensity;
        washLight.shadows = LightShadows.None;
        washLight.color = colorC;

        CollectRuntimeObjects();
    }

    private void CollectRuntimeObjects()
    {
        movers.Clear();
        beams.Clear();
        wash = null;

        Transform truss = transform.Find("Studio Truss");
        if (truss != null)
        {
            foreach (Light light in truss.GetComponentsInChildren<Light>(true))
            {
                movers.Add(light);
                Transform beam = light.transform.Find("Beam");
                beams.Add(beam != null ? beam.GetComponent<Renderer>() : null);
                MeshFilter beamFilter = beam != null ? beam.GetComponent<MeshFilter>() : null;
                if (beamFilter != null && beamFilter.sharedMesh == null)
                    beamFilter.sharedMesh = CreateConeMesh(moverRange * 0.75f, moverSpotAngle);
            }
        }

        Transform washTransform = transform.Find("Screen Wash");
        if (washTransform != null) wash = washTransform.GetComponent<Light>();
    }

    private void Update()
    {
        if (block == null) block = new MaterialPropertyBlock();
        float t = Time.time * moverSpeed;

        for (int i = 0; i < movers.Count; i++)
        {
            Light light = movers[i];
            if (light == null) continue;

            // 基本は床とLEDウォールの手前をゆっくり左右に振り、ときどき客席側（カメラ側）へ倒す。
            float side = Mathf.Sin(t * (0.31f + 0.07f * i) + i * 1.9f);
            float depth = Mathf.Sin(t * (0.19f + 0.05f * i) + i * 0.7f);
            Vector3 targetLocal = new Vector3(side * wallWidth * 0.5f, 0f, Mathf.Lerp(wallDistance - 0.5f, roomFront * 0.35f, 0.5f + 0.5f * depth));
            light.transform.LookAt(transform.TransformPoint(targetLocal));

            Color color = MoverColor(i, t);
            light.color = color;

            Renderer beam = i < beams.Count ? beams[i] : null;
            if (beam != null)
            {
                beam.GetPropertyBlock(block);
                block.SetColor("_BaseColor", color);
                block.SetFloat("_Intensity", beamIntensity);
                beam.SetPropertyBlock(block);
            }
        }

        if (wash != null)
        {
            float k = Mathf.Repeat(t * 0.05f, 1f) * 3f;
            Color washColor = k < 1f ? Color.Lerp(colorA, colorC, k) : k < 2f ? Color.Lerp(colorC, colorB, k - 1f) : Color.Lerp(colorB, colorA, k - 2f);
            wash.color = washColor;
        }
    }

    private Color MoverColor(int index, float t)
    {
        // 3色をライトごとにずらして、ゆっくり入れ替える
        float k = Mathf.Repeat(t * 0.06f + index / 3f, 1f) * 3f;
        if (k < 1f) return Color.Lerp(colorA, colorB, Mathf.SmoothStep(0f, 1f, k));
        if (k < 2f) return Color.Lerp(colorB, colorC, Mathf.SmoothStep(0f, 1f, k - 1f));
        return Color.Lerp(colorC, colorA, Mathf.SmoothStep(0f, 1f, k - 2f));
    }

    private Transform CreateGroup(string groupName)
    {
        GameObject group = new GameObject(groupName);
        group.transform.SetParent(transform, false);
        return group.transform;
    }

    private void CreateQuad(Transform parent, string objectName, Material material, Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = objectName;
        SafeDestroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(parent, false);
        quad.transform.localPosition = localPosition;
        // Quad の表は -Z 向き。ここで指定する向きは「カメラ側（-Z）を向いた状態」が基準。
        quad.transform.localRotation = localRotation;
        quad.transform.localScale = localScale;
        SetupRenderer(quad.GetComponent<Renderer>(), material);
    }

    private void CreateBar(Transform parent, string objectName, Vector3 localPosition, Vector3 localScale, Color color, float intensity, float chaseDepth)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = objectName;
        SafeDestroy(bar.GetComponent<Collider>());
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = localPosition;
        bar.transform.localScale = localScale;
        Renderer renderer = bar.GetComponent<Renderer>();
        SetupRenderer(renderer, neonMaterial);

        MaterialPropertyBlock properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", color);
        properties.SetFloat("_Intensity", intensity);
        properties.SetFloat("_ChaseDepth", chaseDepth);
        renderer.SetPropertyBlock(properties);
    }

    private static void SetupRenderer(Renderer renderer, Material material)
    {
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
    }

    // 根元が原点、+Z 方向へ広がる、ふたの無い円すい。uv.y は根元 0 → 先端 1。
    private static Mesh CreateConeMesh(float length, float spotAngle)
    {
        const int segments = 24;
        float tipRadius = 0.06f;
        float endRadius = Mathf.Tan(spotAngle * 0.5f * Mathf.Deg2Rad) * length + tipRadius;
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

        Mesh mesh = new Mesh { name = "Live Studio Beam Cone" };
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
