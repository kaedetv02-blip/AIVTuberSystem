using UnityEngine;

/// <summary>
/// 黒い部屋・大型LEDウォール・動くスポットライトで作る「ライブスタジオ」背景。
/// このオブジェクトの位置が床の中心、向き（+Z）がカメラから見て奥の方向。
/// Build() で床・壁・天井・LEDウォール・トラスとライトを子として作り、Update で動くライトを動かす。
/// LEDウォールの映像は、シェーダー AIVTuber/LiveStudioScreen が自動で流し続ける。
/// </summary>
[DisallowMultipleComponent]
public sealed class LiveStudioBackground : MonoBehaviour
{
    [Header("寸法（m）。z は奥行き方向（+z が奥）")]
    public float wallDistance = 4.5f;
    public float wallWidth = 11f;
    public float wallHeight = 4.2f;
    public float wallBottom = 0.35f;
    public float roomHalfWidth = 7.5f;
    public float roomHeight = 5.8f;
    public float roomFront = -9f;

    [Header("マテリアル（インストーラーが設定）")]
    public Material screenMaterial;
    public Material blackMaterial;
    public Material floorMaterial;

    [Header("動くライト")]
    [Range(0, 6)] public int moverCount = 4;
    [Tooltip("動くスポットライトの明るさ。既存のライト（Room 2 Lighting Rig）より弱めから調整してください。")]
    public float moverIntensity = 150f;
    public float moverRange = 14f;
    public float moverSpotAngle = 38f;
    public float moverSpeed = 1f;

    private readonly System.Collections.Generic.List<Light> movers = new System.Collections.Generic.List<Light>();

    private void Start()
    {
        CollectMovers();
        Camera streamCamera = Camera.main;
        if (streamCamera != null)
        {
            streamCamera.clearFlags = CameraClearFlags.SolidColor;
            streamCamera.backgroundColor = Color.black;
        }
    }

    private void CollectMovers()
    {
        movers.Clear();
        Transform truss = transform.Find("Studio Truss");
        if (truss == null) return;
        foreach (Light light in truss.GetComponentsInChildren<Light>(true)) movers.Add(light);
    }

    private void Update()
    {
        if (movers.Count == 0) return;

        float t = Time.time * moverSpeed;
        for (int i = 0; i < movers.Count; i++)
        {
            Light light = movers[i];
            if (light == null) continue;

            // 奥のLEDウォールの前を左右にゆっくり振り、ときどき床にも向ける。
            float side = Mathf.Sin(t * (0.35f + 0.11f * i) + i * 1.7f);
            float tilt = Mathf.Sin(t * (0.23f + 0.07f * i) + i * 0.9f);
            Vector3 targetLocal = new Vector3(side * wallWidth * 0.42f,
                Mathf.Lerp(0.2f, wallBottom + wallHeight * 0.7f, 0.5f + 0.5f * tilt),
                wallDistance - 1.5f);
            light.transform.LookAt(transform.TransformPoint(targetLocal));
            light.color = Color.HSVToRGB(Mathf.Repeat(t * 0.04f + i * 0.25f, 1f), 0.75f, 1f);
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

        float center = (roomFront + wallDistance) * 0.5f;
        float length = wallDistance - roomFront;

        // 床・天井・壁。Quad は -Z 側が表なので、見せたい側に -Z が向くよう回す。
        CreateQuad("Studio Floor", floorMaterial, new Vector3(0, 0, center), Quaternion.Euler(90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1));
        CreateQuad("Studio Ceiling", blackMaterial, new Vector3(0, roomHeight, center), Quaternion.Euler(-90, 0, 0), new Vector3(roomHalfWidth * 2f, length, 1));
        CreateQuad("Studio Back Wall", blackMaterial, new Vector3(0, roomHeight * 0.5f, wallDistance + 0.1f), Quaternion.identity, new Vector3(roomHalfWidth * 2f, roomHeight, 1));
        CreateQuad("Studio Left Wall", blackMaterial, new Vector3(-roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, -90, 0), new Vector3(length, roomHeight, 1));
        CreateQuad("Studio Right Wall", blackMaterial, new Vector3(roomHalfWidth, roomHeight * 0.5f, center), Quaternion.Euler(0, 90, 0), new Vector3(length, roomHeight, 1));
        CreateQuad("Studio Front Wall", blackMaterial, new Vector3(0, roomHeight * 0.5f, roomFront), Quaternion.Euler(0, 180, 0), new Vector3(roomHalfWidth * 2f, roomHeight, 1));

        // 大型LEDウォール
        CreateQuad("Studio LED Wall", screenMaterial, new Vector3(0, wallBottom + wallHeight * 0.5f, wallDistance), Quaternion.identity, new Vector3(wallWidth, wallHeight, 1));

        // トラスと動くライト
        GameObject truss = new GameObject("Studio Truss");
        truss.transform.SetParent(transform, false);
        float trussY = roomHeight - 0.7f;
        for (int row = 0; row < 2; row++)
        {
            GameObject bar = GameObject.CreatePrimitive(PrimitiveType.Cube);
            bar.name = "Truss Bar " + row;
            SafeDestroy(bar.GetComponent<Collider>());
            bar.transform.SetParent(truss.transform, false);
            bar.transform.localPosition = new Vector3(0, trussY, wallDistance - 1.2f - row * 3.5f);
            bar.transform.localScale = new Vector3(wallWidth, 0.12f, 0.12f);
            Renderer renderer = bar.GetComponent<Renderer>();
            renderer.sharedMaterial = blackMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        for (int i = 0; i < moverCount; i++)
        {
            GameObject lightObject = new GameObject("Mover Light " + i);
            lightObject.transform.SetParent(truss.transform, false);
            float x = Mathf.Lerp(-wallWidth * 0.4f, wallWidth * 0.4f, moverCount > 1 ? i / (float)(moverCount - 1) : 0.5f);
            lightObject.transform.localPosition = new Vector3(x, trussY - 0.1f, wallDistance - 1.2f - (i % 2) * 3.5f);
            Light light = lightObject.AddComponent<Light>();
            light.type = LightType.Spot;
            light.intensity = moverIntensity;
            light.range = moverRange;
            light.spotAngle = moverSpotAngle;
            light.innerSpotAngle = moverSpotAngle * 0.6f;
            light.shadows = LightShadows.None;
            light.color = Color.HSVToRGB(i / (float)Mathf.Max(1, moverCount), 0.75f, 1f);
        }

        CollectMovers();
    }

    private void CreateQuad(string objectName, Material material, Vector3 localPosition, Quaternion localRotation, Vector3 localScale)
    {
        GameObject quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = objectName;
        SafeDestroy(quad.GetComponent<Collider>());
        quad.transform.SetParent(transform, false);
        quad.transform.localPosition = localPosition;
        quad.transform.localRotation = localRotation;
        quad.transform.localScale = localScale;
        Renderer renderer = quad.GetComponent<Renderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
    }

    private static void SafeDestroy(Object target)
    {
        if (target == null) return;
        if (Application.isPlaying) Destroy(target);
        else DestroyImmediate(target);
    }
}
