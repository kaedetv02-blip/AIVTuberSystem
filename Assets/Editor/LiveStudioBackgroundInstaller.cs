using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 猫カフェ背景（LiveStudioBackground）をシーンへ設置・撤去するエディター拡張。
/// ・ソファ（名前に "sofa" を含む、カメラに一番近い表示中のオブジェクト）の真下に床の中心を置き、
///   カメラ → ソファ の向きを「奥」として、窓のある壁がソファの後ろに来るように自動で配置します。
/// ・既存の背景（Room 2 / Campsite Day / room_studio_01）は隠すだけで削除しません。
///   ソファがそれらの中にある場合は、ソファ以外の見た目とライトだけをオフにします。
/// ・撤去メニューで、隠したものを元に戻します。
/// </summary>
public static class LiveStudioBackgroundInstaller
{
    private const string RootName = "Live Studio Background";
    private const string MaterialFolder = "Assets/LiveStudio";
    private static readonly string[] EnvironmentNames = { "Room 2 Environment", "Campsite Day Environment", "room_studio_01" };

    [MenuItem("AIVTuber/背景/猫カフェ背景を設置")]
    public static void Install()
    {
        Shader screenShader = Shader.Find("AIVTuber/LiveStudioScreen");
        Shader glowShader = Shader.Find("AIVTuber/LiveStudioNeon");
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
        if (screenShader == null || glowShader == null || litShader == null)
        {
            Debug.LogError("背景用シェーダーが見つかりません。Assets/Shaders/LiveStudioScreen.shader と LiveStudioNeon.shader を確認してください。");
            return;
        }

        Camera camera = Camera.main;
        if (camera == null)
        {
            Debug.LogError("Main Camera が見つかりません。");
            return;
        }

        // 前回の設置を先に撤去して、隠していた背景を戻しておく（何度設置しても記録が失われないように）
        Uninstall(false);

        GameObject sofa = FindSofa(camera.transform.position);
        Bounds sofaBounds = sofa != null ? GetBounds(sofa) : default;
        if (sofa == null)
            Debug.LogWarning("ソファが見つからなかったため、カメラの前方 2.5m を基準に配置します。");

        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets", "LiveStudio");

        // 窓の外の景色（前回の設置で保存された値が残らないよう、毎回ここで設定し直す）
        Material screen = GetMaterial("Cafe Window View.mat", screenShader);
        screen.SetFloat("_Speed", 1f);
        screen.SetFloat("_Intensity", 1.15f);
        screen.SetFloat("_DayCycleSeconds", 480f);
        screen.SetFloat("_Variant", 0f);
        EditorUtility.SetDirty(screen);

        // 木の床・漆喰の壁・家具の木目は、テクスチャを自動生成して使う
        Material floor = GetMaterial("Cafe Floor.mat", litShader);
        SetupLit(floor, Color.white, 0.35f, CreateTexture("Cafe Floor Planks.png", 512, FloorPlanks));
        Material wall = GetMaterial("Cafe Wall.mat", litShader);
        SetupLit(wall, Color.white, 0.1f, CreateTexture("Cafe Wall Plaster.png", 256, Plaster));
        Material wood = GetMaterial("Cafe Wood.mat", litShader);
        SetupLit(wood, Color.white, 0.3f, CreateTexture("Cafe Wood Grain.png", 256, WoodGrain));
        // 色は部品ごとに MaterialPropertyBlock で付ける、無地のマテリアル
        Material lit = GetMaterial("Cafe Lit.mat", litShader);
        SetupLit(lit, Color.white, 0.2f, null);
        Material glow = GetMaterial("Cafe Glow.mat", glowShader);

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Install Cat Cafe");

        // 配置：床の中心 = ソファの真下、+Z = カメラから見た奥
        Vector3 cameraPosition = camera.transform.position;
        Vector3 anchor = sofa != null
            ? new Vector3(sofaBounds.center.x, sofaBounds.min.y, sofaBounds.center.z)
            : cameraPosition + Flat(camera.transform.forward) * 2.5f + Vector3.down * 1.2f;
        Vector3 forward = Flat(anchor - cameraPosition);
        if (forward.sqrMagnitude < 0.0001f) forward = Flat(camera.transform.forward);
        root.transform.SetPositionAndRotation(anchor, Quaternion.LookRotation(forward, Vector3.up));

        LiveStudioBackground studio = root.AddComponent<LiveStudioBackground>();
        Vector3 toAnchor = anchor - cameraPosition;
        toAnchor.y = 0f;
        float cameraDistance = toAnchor.magnitude;
        // ソファの奥行きの半分（カメラから見た奥行き方向の大きさ）
        float sofaHalfDepth = sofa != null ? Mathf.Abs(sofaBounds.extents.x * forward.x) + Mathf.Abs(sofaBounds.extents.z * forward.z) : 0.5f;
        studio.wallDistance = sofaHalfDepth + 1.6f;
        studio.roomFront = -(cameraDistance + 4f);
        studio.screenMaterial = screen;
        studio.litMaterial = lit;
        studio.floorMaterial = floor;
        studio.wallMaterial = wall;
        studio.woodMaterial = wood;
        studio.glowMaterial = glow;
        studio.Build();

        HideEnvironments(studio, sofa);

        Undo.RecordObject(camera, "Live Studio camera background");
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.2f, 0.17f, 0.14f);

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        AssetDatabase.SaveAssets();
        Debug.Log($"猫カフェ背景を設置しました。基準のソファ: {(sofa != null ? sofa.name : "なし")} / " +
                  $"カメラ→ソファ {cameraDistance:0.00}m / 窓のある壁はソファの {studio.wallDistance:0.0}m 奥");
    }

    [MenuItem("AIVTuber/背景/猫カフェ背景を撤去して元の背景を戻す")]
    public static void UninstallMenu()
    {
        Uninstall(true);
    }

    private static void Uninstall(bool log)
    {
        GameObject root = GameObject.Find(RootName);
        if (root == null) return;

        LiveStudioBackground studio = root.GetComponent<LiveStudioBackground>();
        if (studio != null)
        {
            foreach (GameObject target in studio.deactivatedObjects)
            {
                if (target == null) continue;
                Undo.RecordObject(target, "Restore background");
                target.SetActive(true);
            }

            foreach (Renderer renderer in studio.disabledRenderers)
            {
                if (renderer == null) continue;
                Undo.RecordObject(renderer, "Restore background");
                renderer.enabled = true;
            }

            foreach (Light light in studio.disabledLights)
            {
                if (light == null) continue;
                Undo.RecordObject(light, "Restore background");
                light.enabled = true;
            }
        }

        Undo.DestroyObjectImmediate(root);
        if (log) Debug.Log("ライブスタジオ背景を撤去し、隠していた背景を元に戻しました。");
    }

    private static void HideEnvironments(LiveStudioBackground studio, GameObject sofa)
    {
        foreach (string name in EnvironmentNames)
        {
            GameObject environment = FindInScene(name);
            if (environment == null || !environment.activeSelf) continue;

            bool containsSofa = sofa != null && sofa.transform.IsChildOf(environment.transform);
            if (!containsSofa)
            {
                Undo.RecordObject(environment, "Hide background");
                environment.SetActive(false);
                studio.deactivatedObjects.Add(environment);
                continue;
            }

            // ソファを含む背景は、ソファ以外の見た目とライトだけをオフにする
            foreach (Renderer renderer in environment.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || renderer.transform.IsChildOf(sofa.transform)) continue;
                Undo.RecordObject(renderer, "Hide background");
                renderer.enabled = false;
                studio.disabledRenderers.Add(renderer);
            }

            foreach (Light light in environment.GetComponentsInChildren<Light>(true))
            {
                if (!light.enabled) continue;
                Undo.RecordObject(light, "Hide background");
                light.enabled = false;
                studio.disabledLights.Add(light);
            }
        }

        EditorUtility.SetDirty(studio);
    }

    private static GameObject FindSofa(Vector3 cameraPosition)
    {
        GameObject best = null;
        float bestScore = float.MaxValue;
        foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!renderer.enabled || !IsVisibleIgnoringEnvironments(renderer.transform)) continue;
            Transform candidate = FindSofaAncestor(renderer.transform);
            if (candidate == null || candidate.GetComponentInParent<LiveStudioBackground>(true) != null) continue;

            // 名前が LowSofa のものを優先し、それ以外はカメラに近いものを選ぶ
            float score = Vector3.Distance(cameraPosition, renderer.bounds.center);
            if (candidate.name == "LowSofa") score -= 1000f;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate.gameObject;
            }
        }

        // 旧バージョンの設置で背景ごと非表示にされていた場合は、その背景を表示に戻す（ソファ以外は後で隠す）
        if (best != null && !best.activeInHierarchy)
        {
            for (Transform current = best.transform; current != null; current = current.parent)
            {
                if (current.gameObject.activeSelf) continue;
                Undo.RecordObject(current.gameObject, "Show sofa");
                current.gameObject.SetActive(true);
            }
        }

        return best;
    }

    // 自分と親がすべて表示中か（既存背景のルートだけは非表示でもよい）
    private static bool IsVisibleIgnoringEnvironments(Transform transform)
    {
        for (Transform current = transform; current != null; current = current.parent)
        {
            if (current.gameObject.activeSelf) continue;
            if (System.Array.IndexOf(EnvironmentNames, current.name) >= 0) continue;
            return false;
        }

        return true;
    }

    // 名前に sofa を含む、一番上の親（ソファ全体）を返す
    private static Transform FindSofaAncestor(Transform transform)
    {
        Transform found = null;
        for (Transform current = transform; current != null; current = current.parent)
        {
            if (current.name.ToLowerInvariant().Contains("sofa")) found = current;
        }

        return found;
    }

    private static Bounds GetBounds(GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(target.transform.position, Vector3.one);
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static Vector3 Flat(Vector3 value)
    {
        value.y = 0f;
        return value.sqrMagnitude > 0.000001f ? value.normalized : Vector3.zero;
    }

    private static Material GetMaterial(string fileName, Shader shader)
    {
        string path = MaterialFolder + "/" + fileName;
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        if (material.shader != shader) material.shader = shader;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void SetupLit(Material material, Color color, float smoothness, Texture2D texture)
    {
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", 0f);
        if (texture != null) material.SetTexture("_BaseMap", texture);
        // 両面描画（裏から見ても抜けない）
        material.SetFloat("_Cull", (float)CullMode.Off);
        // 反射プローブ（古い背景が写り込んでいる）を使わない
        material.SetFloat("_EnvironmentReflections", 0f);
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(material);
    }

    // ---- テクスチャの自動生成（PNG として Assets/LiveStudio に保存） ----

    private static Texture2D CreateTexture(string fileName, int size, System.Func<float, float, Color> painter)
    {
        string path = MaterialFolder + "/" + fileName;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true);
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
            pixels[y * size + x] = painter(x / (float)size, y / (float)size);
        texture.SetPixels(pixels);
        texture.Apply();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.dataPath, "..", path), texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = TextureWrapMode.Repeat;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 1 枚 = 2m 四方。幅 20cm の板が 10 枚並ぶ、あたたかい色のフローリング
    private static Color FloorPlanks(float u, float v)
    {
        const int planks = 10;
        int plank = Mathf.FloorToInt(u * planks);
        float inPlank = u * planks - plank;
        // 板ごとに継ぎ目の位置をずらす
        float offset = Hash(plank) * 1f;
        float along = Mathf.Repeat(v + offset, 1f);
        int piece = Mathf.FloorToInt((v + offset) * 2f);
        float tone = 0.85f + 0.3f * Hash(plank * 31 + piece);
        float grain = 0.9f + 0.1f * Mathf.Sin((inPlank * 6f + Mathf.PerlinNoise(plank * 3.1f, along * 4f) * 4f) * 6.2831f)
                    + 0.06f * (Mathf.PerlinNoise(inPlank * 3f + plank * 7f, along * 40f) - 0.5f);
        Color baseColor = new Color(0.62f, 0.42f, 0.27f) * tone * grain;
        float seamX = Mathf.Min(inPlank, 1f - inPlank);
        float seamY = Mathf.Min(Mathf.Repeat(along * 2f, 1f), 1f - Mathf.Repeat(along * 2f, 1f));
        float seam = Mathf.Min(Mathf.SmoothStep(0f, 1f, seamX / 0.03f), Mathf.SmoothStep(0f, 1f, seamY / 0.006f));
        Color color = Color.Lerp(baseColor * 0.45f, baseColor, seam);
        color.a = 1f;
        return color;
    }

    // あたたかいクリーム色の漆喰（ほんのりムラ）
    private static Color Plaster(float u, float v)
    {
        float n = Mathf.PerlinNoise(u * 6f, v * 6f) * 0.6f + Mathf.PerlinNoise(u * 24f + 5f, v * 24f) * 0.4f;
        Color color = Color.Lerp(new Color(0.88f, 0.82f, 0.72f), new Color(0.95f, 0.9f, 0.82f), n);
        color.a = 1f;
        return color;
    }

    // 家具用の木目（縦方向）
    private static Color WoodGrain(float u, float v)
    {
        float rings = Mathf.Sin((u * 14f + Mathf.PerlinNoise(u * 2f, v * 3f) * 3f) * 6.2831f) * 0.5f + 0.5f;
        float fine = Mathf.PerlinNoise(u * 60f, v * 4f);
        Color color = Color.Lerp(new Color(0.5f, 0.33f, 0.2f), new Color(0.66f, 0.47f, 0.3f), rings * 0.6f + fine * 0.4f);
        color.a = 1f;
        return color;
    }

    private static float Hash(int n)
    {
        return Mathf.Repeat(Mathf.Sin(n * 127.1f) * 43758.5453f, 1f);
    }

    private static GameObject FindInScene(string name)
    {
        foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go.name == name && go.scene.IsValid() && !EditorUtility.IsPersistent(go)) return go;
        }

        return null;
    }
}
