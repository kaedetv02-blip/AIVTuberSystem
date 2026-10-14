using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// のんびりした夜の「ねこ部屋」背景。濃紺の部屋・猫テーマの映像が流れる大型スクリーン・
/// スクリーン上の電球ガーランド・眠り猫と肉球のネオンサイン・床の肉球の足あと・ゆっくり動くやわらかいライトで構成する。
/// このオブジェクトの位置が床の中心（ソファの真下）、向き（+Z）がカメラから見て奥の方向。
/// 位置と向きはインストーラーがカメラとソファから自動で決める。手で動かすと子ごと動く。
/// （クラス名は以前のライブスタジオ版と同じ。シーンに置いたものをそのまま作り直せるように残している）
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

    [Header("スクリーン左右")]
    public float sideGap = 0.6f;
    public float sideWidth = 1.6f;
    [Tooltip("右側に縦長スクリーンを置く（左側は眠り猫のネオンサイン）")]
    public bool rightSidePanel = true;

    [Header("マテリアル（インストーラーが設定）")]
    public Material screenMaterial;
    public Material sidePanelMaterial;
    public Material blackMaterial;
    public Material floorMaterial;
    public Material neonMaterial;
    public Material beamMaterial;

    [Header("配色")]
    public Color bulbColor = new Color(1f, 0.72f, 0.42f);
    public Color catSignColor = new Color(1f, 0.55f, 0.85f);
    public Color accentColor = new Color(0.55f, 0.85f, 1f);
    public Color pawColor = new Color(1f, 0.6f, 0.72f);
    public Color[] softLightColors =
    {
        new Color(1f, 0.7f, 0.5f),
        new Color(0.75f, 0.6f, 1f),
        new Color(0.55f, 0.95f, 0.85f),
    };

    [Header("電球ガーランド")]
    [Range(0, 60)] public int bulbCount = 34;
    public float garlandSag = 0.45f;

    [Header("床の足あと")]
    [Range(0, 12)] public int pawPrintCount = 7;

    [Header("やわらかいライト（ゆっくり動く）")]
    [Range(0, 6)] public int softLightCount = 3;
    [Tooltip("キャラが照らされすぎる場合は下げてください。")]
    public float softLightIntensity = 45f;
    public float softLightRange = 14f;
    public float softLightSpotAngle = 34f;
    public float softLightSpeed = 0.18f;
    [Tooltip("光の筋の明るさ。0 で非表示。")]
    public float beamIntensity = 0.06f;

    [Header("スクリーンの照り返し（床やソファを映像の色で照らす）")]
    public float washIntensity = 35f;

    // インストーラーが隠したもの。撤去時に元へ戻す。
    [HideInInspector] public List<GameObject> deactivatedObjects = new List<GameObject>();
    [HideInInspector] public List<Renderer> disabledRenderers = new List<Renderer>();
    [HideInInspector] public List<Light> disabledLights = new List<Light>();

    private readonly List<Light> softLights = new List<Light>();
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
        float wallCenterY = wallBottom + wallHeight * 0.5f;
        float sideX = wallWidth * 0.5f + sideGap + sideWidth * 0.5f;

        // 部屋（両面描画のマテリアルなので、裏から見ても抜けない）
        Transform shell = CreateGroup("Room Shell");
        CreateQuad(shell, "Floor", floorMaterial, new Vector3(0, 0, center), Quaternion.Euler(90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1));
        CreateQuad(shell, "Ceiling", blackMaterial, new Vector3(0, roomHeight, center), Quaternion.Euler(-90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1));
        CreateQuad(shell, "Back Wall", blackMaterial, new Vector3(0, roomHeight * 0.5f, backZ), Quaternion.identity, new Vector3(roomHalfWidth * 2f, roomHeight, 1));
        CreateQuad(shell, "Left Wall", blackMaterial, new Vector3(-roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, -90, 0), new Vector3(length, roomHeight, 1));
        CreateQuad(shell, "Right Wall", blackMaterial, new Vector3(roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, 90, 0), new Vector3(length, roomHeight, 1));
        CreateQuad(shell, "Front Wall", blackMaterial, new Vector3(0, roomHeight * 0.5f, roomFront), Quaternion.Euler(0, 180, 0), new Vector3(roomHalfWidth * 2f, roomHeight, 1));

        // 大型スクリーンと、あたたかい色の細い枠
        Transform screen = CreateGroup("Cat Screen");
        CreateQuad(screen, "Main Screen", screenMaterial, new Vector3(0, wallCenterY, wallDistance), Quaternion.identity, new Vector3(wallWidth, wallHeight, 1));
        const float frame = 0.03f;
        Color frameColor = new Color(1f, 0.85f, 0.7f);
        float frameZ = wallDistance - 0.01f;
        CreateBar(screen, "Frame Top", new Vector3(0, wallBottom + wallHeight + frame, frameZ), new Vector3(wallWidth + frame * 4f, frame, frame), frameColor, 0.7f);
        CreateBar(screen, "Frame Bottom", new Vector3(0, wallBottom - frame, frameZ), new Vector3(wallWidth + frame * 4f, frame, frame), frameColor, 0.7f);
        CreateBar(screen, "Frame Left", new Vector3(-wallWidth * 0.5f - frame, wallCenterY, frameZ), new Vector3(frame, wallHeight, frame), frameColor, 0.7f);
        CreateBar(screen, "Frame Right", new Vector3(wallWidth * 0.5f + frame, wallCenterY, frameZ), new Vector3(frame, wallHeight, frame), frameColor, 0.7f);

        if (rightSidePanel)
        {
            CreateQuad(screen, "Side Screen R", sidePanelMaterial != null ? sidePanelMaterial : screenMaterial,
                new Vector3(sideX, wallCenterY, wallDistance - 0.2f), Quaternion.Euler(0, 15f, 0), new Vector3(sideWidth, wallHeight, 1));
        }
        else
        {
            BuildPawSign(screen, new Vector3(sideX, wallCenterY + 0.4f, wallDistance - 0.05f));
        }

        // 左：眠り猫のネオンサイン（Zzz が順番に灯る）
        BuildSleepingCatSign(screen, new Vector3(-sideX, wallCenterY + 0.5f, wallDistance - 0.05f));

        // スクリーンの上にたるませて渡した電球ガーランド（2本）
        Transform garland = CreateGroup("Bulb Garland");
        for (int strand = 0; strand < 2; strand++)
        {
            int count = strand == 0 ? bulbCount : bulbCount * 2 / 3;
            float half = wallWidth * 0.5f + (strand == 0 ? 0.9f : 0.3f);
            float topY = wallBottom + wallHeight + (strand == 0 ? 0.25f : 0.05f);
            float sag = strand == 0 ? garlandSag : garlandSag * 0.6f;
            for (int i = 0; i < count; i++)
            {
                float u = count > 1 ? i / (float)(count - 1) : 0.5f;
                float x = Mathf.Lerp(-half, half, u);
                float w = u * 2f - 1f;
                float y = topY - sag * (1f - w * w);
                Renderer bulb = CreateSphere(garland, $"Bulb {strand}-{i}", new Vector3(x, y, wallDistance - 0.25f - strand * 0.1f), 0.055f);
                SetNeon(bulb, bulbColor, 2.2f, 0f, 0.45f, 0.6f + Hash(i * 7 + strand) * 0.5f, Hash(i * 13 + strand * 3) * 6.28f);
            }
        }

        // 床：カメラ手前からスクリーンへ向かう肉球の足あと（手前から順番にふわっと灯る）
        Transform paws = CreateGroup("Paw Trail");
        for (int i = 0; i < pawPrintCount; i++)
        {
            float u = pawPrintCount > 1 ? i / (float)(pawPrintCount - 1) : 0f;
            float z = Mathf.Lerp(roomFront * 0.25f, wallDistance - 0.8f, u);
            float x = -wallWidth * 0.3f + Mathf.Sin(u * 2.4f) * 0.6f + (i % 2 == 0 ? -0.14f : 0.14f);
            BuildFloorPaw(paws, new Vector3(x, 0.006f, z), 0.22f, -i * 0.9f);
        }

        // ゆっくり動くやわらかいライト（天井から、光の筋はごく淡く）
        Transform lights = CreateGroup("Soft Lights");
        Mesh beamMesh = CreateConeMesh(softLightRange * 0.6f, softLightSpotAngle);
        for (int i = 0; i < softLightCount; i++)
        {
            GameObject lightObject = new GameObject("Soft Light " + i);
            lightObject.transform.SetParent(lights, false);
            float x = Mathf.Lerp(-wallWidth * 0.35f, wallWidth * 0.35f, softLightCount > 1 ? i / (float)(softLightCount - 1) : 0.5f);
            lightObject.transform.localPosition = new Vector3(x, roomHeight - 0.4f, wallDistance - 1.5f);
            lightObject.transform.localRotation = Quaternion.Euler(70, 0, 0);

            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.intensity = softLightIntensity;
            light.range = softLightRange;
            light.spotAngle = softLightSpotAngle;
            light.innerSpotAngle = softLightSpotAngle * 0.3f;
            light.shadows = LightShadows.None;
            light.color = SoftLightColor(i);

            if (beamMaterial != null && beamIntensity > 0f)
            {
                GameObject beam = new GameObject("Beam");
                beam.transform.SetParent(lightObject.transform, false);
                beam.AddComponent<MeshFilter>().sharedMesh = beamMesh;
                SetupRenderer(beam.AddComponent<MeshRenderer>(), beamMaterial);
            }
        }

        // スクリーンの照り返し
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
        washLight.color = new Color(0.7f, 0.6f, 0.95f);

        CollectRuntimeObjects();
    }

    private void CollectRuntimeObjects()
    {
        softLights.Clear();
        beams.Clear();
        wash = null;

        Transform lights = transform.Find("Soft Lights");
        if (lights != null)
        {
            foreach (Light light in lights.GetComponentsInChildren<Light>(true))
            {
                softLights.Add(light);
                Transform beam = light.transform.Find("Beam");
                beams.Add(beam != null ? beam.GetComponent<Renderer>() : null);
                MeshFilter beamFilter = beam != null ? beam.GetComponent<MeshFilter>() : null;
                if (beamFilter != null && beamFilter.sharedMesh == null)
                    beamFilter.sharedMesh = CreateConeMesh(softLightRange * 0.6f, softLightSpotAngle);
            }
        }

        Transform washTransform = transform.Find("Screen Wash");
        if (washTransform != null) wash = washTransform.GetComponent<Light>();
    }

    private void Update()
    {
        if (block == null) block = new MaterialPropertyBlock();
        float t = Time.time * softLightSpeed;

        for (int i = 0; i < softLights.Count; i++)
        {
            Light light = softLights[i];
            if (light == null) continue;

            // スクリーン下のあたりを、ゆっくり小さく漂うように照らす
            Vector3 home = new Vector3(Mathf.Lerp(-wallWidth * 0.3f, wallWidth * 0.3f, softLights.Count > 1 ? i / (float)(softLights.Count - 1) : 0.5f), 0.6f, wallDistance - 0.6f);
            Vector3 drift = new Vector3(Mathf.Sin(t * (1f + 0.23f * i) + i * 2.1f) * 1.4f, Mathf.Sin(t * (0.7f + 0.17f * i) + i) * 0.5f, Mathf.Cos(t * (0.8f + 0.11f * i) + i * 1.3f) * 0.6f);
            light.transform.LookAt(transform.TransformPoint(home + drift));

            // 色は隣の色へゆっくり移り変わる
            Color color = Color.Lerp(SoftLightColor(i), SoftLightColor(i + 1), 0.5f + 0.5f * Mathf.Sin(t * 0.6f + i * 1.7f));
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
            float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 0.05f);
            wash.color = Color.Lerp(new Color(0.7f, 0.6f, 0.95f), new Color(1f, 0.72f, 0.6f), k);
        }
    }

    private Color SoftLightColor(int index)
    {
        if (softLightColors == null || softLightColors.Length == 0) return Color.white;
        return softLightColors[((index % softLightColors.Length) + softLightColors.Length) % softLightColors.Length];
    }

    // ---- ネオンサイン ----

    private void BuildSleepingCatSign(Transform parent, Vector3 localPosition)
    {
        Transform sign = CreateGroup("Sleeping Cat Sign", parent);
        sign.localPosition = localPosition;
        const float r = 0.5f;
        const float tube = 0.022f;

        // 顔の輪郭と耳
        List<Vector2> outline = new List<Vector2>();
        for (int i = 0; i <= 26; i++)
        {
            float a = Mathf.Lerp(140f, 400f, i / 26f) * Mathf.Deg2Rad;
            outline.Add(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r);
        }
        outline.Add(new Vector2(0.78f, 1.38f) * r);
        outline.Add(new Vector2(0.3f, 0.98f) * r);
        outline.Add(new Vector2(-0.3f, 0.98f) * r);
        outline.Add(new Vector2(-0.78f, 1.38f) * r);
        outline.Add(outline[0]);
        CreateNeonPolyline(sign, "Outline", outline, tube, catSignColor, 2.4f, 0f, 0f);

        // 閉じた目（∪）、ω の口、ひげ
        Color face = new Color(1f, 0.9f, 0.8f);
        CreateNeonPolyline(sign, "Eye L", Arc(new Vector2(-0.38f, 0.12f) * r, 0.16f * r, 200f, 340f, 8), tube * 0.8f, face, 2f, 0f, 0f);
        CreateNeonPolyline(sign, "Eye R", Arc(new Vector2(0.38f, 0.12f) * r, 0.16f * r, 200f, 340f, 8), tube * 0.8f, face, 2f, 0f, 0f);
        CreateNeonPolyline(sign, "Mouth L", Arc(new Vector2(-0.08f, -0.2f) * r, 0.08f * r, 180f, 360f, 6), tube * 0.7f, face, 1.8f, 0f, 0f);
        CreateNeonPolyline(sign, "Mouth R", Arc(new Vector2(0.08f, -0.2f) * r, 0.08f * r, 180f, 360f, 6), tube * 0.7f, face, 1.8f, 0f, 0f);
        for (int side = -1; side <= 1; side += 2)
        {
            CreateNeonPolyline(sign, "Whisker A", new List<Vector2> { new Vector2(side * 0.55f, -0.12f) * r, new Vector2(side * 1.1f, -0.02f) * r }, tube * 0.6f, face, 1.5f, 0f, 0f);
            CreateNeonPolyline(sign, "Whisker B", new List<Vector2> { new Vector2(side * 0.55f, -0.24f) * r, new Vector2(side * 1.1f, -0.32f) * r }, tube * 0.6f, face, 1.5f, 0f, 0f);
        }

        // Zzz：小さい順に、少しずつ遅れてふわっと灯る
        for (int i = 0; i < 3; i++)
        {
            float size = (0.16f + i * 0.07f) * r;
            Vector2 origin = new Vector2(0.95f + i * 0.32f, 1.25f + i * 0.38f) * r;
            List<Vector2> z = new List<Vector2>
            {
                origin, origin + new Vector2(size, 0f), origin + new Vector2(0f, -size), origin + new Vector2(size, -size),
            };
            CreateNeonPolyline(sign, "Z" + i, z, tube * 0.75f, accentColor, 2.2f, 0.9f, -i * 1.1f);
        }
    }

    private void BuildPawSign(Transform parent, Vector3 localPosition)
    {
        Transform sign = CreateGroup("Paw Sign", parent);
        sign.localPosition = localPosition;
        const float tube = 0.022f;
        CreateNeonPolyline(sign, "Pad", Arc(new Vector2(0f, -0.06f), 0.2f, 0f, 360f, 24, new Vector2(1f, 0.8f)), tube, pawColor, 2.2f, 0f, 0f);
        Vector2[] toes = { new Vector2(-0.2f, 0.18f), new Vector2(-0.07f, 0.28f), new Vector2(0.07f, 0.28f), new Vector2(0.2f, 0.18f) };
        for (int i = 0; i < toes.Length; i++)
            CreateNeonPolyline(sign, "Toe " + i, Arc(toes[i], 0.075f, 0f, 360f, 14), tube, pawColor, 2.2f, 0.5f, i * 0.8f);
    }

    private void BuildFloorPaw(Transform parent, Vector3 localPosition, float size, float phase)
    {
        Transform paw = CreateGroup("Paw", parent);
        paw.localPosition = localPosition;
        // つま先が奥（+Z）を向くように置く。size は足あと全体の幅（m）
        float s = size / 0.5f;
        CreateDisc(paw, new Vector3(0, 0, -0.05f) * s, new Vector2(0.4f, 0.32f) * s, phase);
        Vector2[] toes = { new Vector2(-0.19f, 0.17f), new Vector2(-0.07f, 0.26f), new Vector2(0.07f, 0.26f), new Vector2(0.19f, 0.17f) };
        foreach (Vector2 toe in toes)
            CreateDisc(paw, new Vector3(toe.x, 0, toe.y) * s, new Vector2(0.15f, 0.15f) * s, phase);
    }

    private void CreateDisc(Transform parent, Vector3 localPosition, Vector2 diameter, float phase)
    {
        GameObject disc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        disc.name = "Pad";
        SafeDestroy(disc.GetComponent<Collider>());
        disc.transform.SetParent(parent, false);
        disc.transform.localPosition = localPosition;
        disc.transform.localScale = new Vector3(diameter.x, 0.003f, diameter.y);
        Renderer renderer = disc.GetComponent<Renderer>();
        SetupRenderer(renderer, neonMaterial);
        SetNeon(renderer, pawColor, 1.3f, 0f, 0.85f, 0.7f, phase);
    }

    private void CreateNeonPolyline(Transform parent, string objectName, List<Vector2> points, float thickness, Color color, float intensity, float twinkle, float phase)
    {
        Transform group = CreateGroup(objectName, parent);
        for (int i = 0; i + 1 < points.Count; i++)
        {
            Vector2 a = points[i];
            Vector2 b = points[i + 1];
            Vector2 delta = b - a;
            float segmentLength = delta.magnitude;
            if (segmentLength < 0.0001f) continue;

            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = "Tube";
            SafeDestroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(group, false);
            bar.transform.localPosition = (Vector3)((a + b) * 0.5f);
            bar.transform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg);
            bar.transform.localScale = new Vector3(segmentLength + thickness, thickness, thickness);
            Renderer renderer = bar.GetComponent<Renderer>();
            SetupRenderer(renderer, neonMaterial);
            SetNeon(renderer, color, intensity, 0f, twinkle, 0.9f, phase);
        }
    }

    private static List<Vector2> Arc(Vector2 center, float radius, float fromDegrees, float toDegrees, int segments, Vector2? scale = null)
    {
        Vector2 s = scale ?? Vector2.one;
        List<Vector2> points = new List<Vector2>();
        for (int i = 0; i <= segments; i++)
        {
            float a = Mathf.Lerp(fromDegrees, toDegrees, i / (float)segments) * Mathf.Deg2Rad;
            points.Add(center + Vector2.Scale(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, s));
        }

        return points;
    }

    // ---- 部品づくり ----

    private Transform CreateGroup(string groupName, Transform parent = null)
    {
        GameObject group = new GameObject(groupName);
        group.transform.SetParent(parent != null ? parent : transform, false);
        return group.transform;
    }

    private static void CreateQuad(Transform parent, string objectName, Material material, Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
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

    private void CreateBar(Transform parent, string objectName, Vector3 localPosition, Vector3 localScale, Color color, float intensity)
    {
        GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
        bar.name = objectName;
        SafeDestroy(bar.GetComponent<Collider>());
        bar.transform.SetParent(parent, false);
        bar.transform.localPosition = localPosition;
        bar.transform.localScale = localScale;
        Renderer renderer = bar.GetComponent<Renderer>();
        SetupRenderer(renderer, neonMaterial);
        SetNeon(renderer, color, intensity, 0f, 0f, 1f, 0f);
    }

    private Renderer CreateSphere(Transform parent, string objectName, Vector3 localPosition, float diameter)
    {
        GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.name = objectName;
        SafeDestroy(sphere.GetComponent<Collider>());
        sphere.transform.SetParent(parent, false);
        sphere.transform.localPosition = localPosition;
        sphere.transform.localScale = Vector3.one * diameter;
        Renderer renderer = sphere.GetComponent<Renderer>();
        SetupRenderer(renderer, neonMaterial);
        return renderer;
    }

    private static void SetNeon(Renderer renderer, Color color, float intensity, float chaseDepth, float twinkle, float twinkleSpeed, float phase)
    {
        MaterialPropertyBlock properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", color);
        properties.SetFloat("_Intensity", intensity);
        properties.SetFloat("_ChaseDepth", chaseDepth);
        properties.SetFloat("_Twinkle", twinkle);
        properties.SetFloat("_TwinkleSpeed", twinkleSpeed);
        properties.SetFloat("_Phase", phase);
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

    private static float Hash(int n)
    {
        return Mathf.Repeat(Mathf.Sin(n * 127.1f) * 43758.5453f, 1f);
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

        Mesh mesh = new Mesh { name = "Soft Light Beam Cone" };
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
