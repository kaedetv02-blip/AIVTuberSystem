using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// ライブスタジオ背景をシーンへ設置・撤去するエディター拡張。
/// ・ソファ（名前に "sofa" を含む、カメラに一番近い表示中のオブジェクト）の真下に床の中心を置き、
///   カメラ → ソファ の向きを「奥」として、LEDウォールがソファの後ろに来るように自動で配置します。
/// ・既存の背景（Room 2 / Campsite Day / room_studio_01）は隠すだけで削除しません。
///   ソファがそれらの中にある場合は、ソファ以外の見た目とライトだけをオフにします。
/// ・撤去メニューで、隠したものを元に戻します。
/// </summary>
public static class LiveStudioBackgroundInstaller
{
    private const string RootName = "Live Studio Background";
    private const string MaterialFolder = "Assets/LiveStudio";
    private static readonly string[] EnvironmentNames = { "Room 2 Environment", "Campsite Day Environment", "room_studio_01" };

    [MenuItem("AIVTuber/背景/ライブスタジオ背景を設置")]
    public static void Install()
    {
        Shader screenShader = Shader.Find("AIVTuber/LiveStudioScreen");
        Shader neonShader = Shader.Find("AIVTuber/LiveStudioNeon");
        Shader beamShader = Shader.Find("AIVTuber/LiveStudioBeam");
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
        if (screenShader == null || neonShader == null || beamShader == null || litShader == null)
        {
            Debug.LogError("ライブスタジオ用シェーダーが見つかりません。Assets/Shaders/LiveStudioScreen / LiveStudioNeon / LiveStudioBeam.shader を確認してください。");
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
        // スクリーン：前回の設置で保存された値が残らないよう、毎回ここで設定し直す
        Material screen = GetMaterial("LED Screen.mat", screenShader);
        SetupScreen(screen, new Vector4(360, 150, 0, 0), 0f);
        Material side = GetMaterial("LED Side Panel.mat", screenShader);
        SetupScreen(side, new Vector4(48, 150, 0, 0), 1f);
        // 壁・天井：夜の部屋らしい、ほんのり紫がかった濃紺。床：あたたかい濃い木目色の、少しだけ艶のある床
        Material black = GetMaterial("Studio Black.mat", litShader);
        SetupLit(black, new Color(0.035f, 0.03f, 0.06f), 0.25f, 0f);
        Material floor = GetMaterial("Studio Floor.mat", litShader);
        SetupLit(floor, new Color(0.09f, 0.055f, 0.04f), 0.55f, 0f);
        Material neon = GetMaterial("Studio Neon.mat", neonShader);
        Material beam = GetMaterial("Studio Beam.mat", beamShader);

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Install Live Studio");

        // 配置：床の中心 = ソファの真下、+Z = カメラから見た奥
        Vector3 cameraPosition = camera.transform.position;
        Vector3 anchor = sofa != null
            ? new Vector3(sofaBounds.center.x, sofaBounds.min.y, sofaBounds.center.z)
            : cameraPosition + Flat(camera.transform.forward) * 2.5f + Vector3.down * 1.2f;
        Vector3 forward = Flat(anchor - cameraPosition);
        if (forward.sqrMagnitude < 0.0001f) forward = Flat(camera.transform.forward);
        root.transform.SetPositionAndRotation(anchor, Quaternion.LookRotation(forward, Vector3.up));

        LiveStudioBackground studio = root.AddComponent<LiveStudioBackground>();
        float cameraDistance = Vector3.Distance(Flat(cameraPosition), Flat(anchor));
        float sofaDepth = sofa != null ? Mathf.Max(sofaBounds.extents.x, sofaBounds.extents.z) : 0.6f;
        studio.wallDistance = sofaDepth + 2.4f;
        studio.roomFront = -(cameraDistance + 5f);
        studio.screenMaterial = screen;
        studio.sidePanelMaterial = side;
        studio.blackMaterial = black;
        studio.floorMaterial = floor;
        studio.neonMaterial = neon;
        studio.beamMaterial = beam;
        studio.Build();

        HideEnvironments(studio, sofa);

        Undo.RecordObject(camera, "Live Studio camera background");
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = Color.black;

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        AssetDatabase.SaveAssets();
        Debug.Log($"ライブスタジオ背景を設置しました。基準のソファ: {(sofa != null ? sofa.name : "なし")} / " +
                  $"カメラ→ソファ {cameraDistance:0.00}m / LEDウォールはソファの {studio.wallDistance:0.0}m 奥");
    }

    [MenuItem("AIVTuber/背景/ライブスタジオ背景を撤去して元の背景を戻す")]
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

    private static void SetupScreen(Material material, Vector4 cells, float variant)
    {
        material.SetFloat("_Speed", 1f);
        material.SetFloat("_Intensity", 1.1f);
        material.SetVector("_Cells", cells);
        material.SetFloat("_Gap", 0.08f);
        material.SetFloat("_LedVisibility", 0.35f);
        material.SetFloat("_SceneSeconds", 24f);
        material.SetFloat("_Variant", variant);
        EditorUtility.SetDirty(material);
    }

    private static void SetupLit(Material material, Color color, float smoothness, float metallic)
    {
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", metallic);
        // 両面描画（裏から見ても抜けない）
        material.SetFloat("_Cull", (float)CullMode.Off);
        // 反射プローブ（古い背景が写り込んでいる）を使わない。ライトのハイライトだけが映る。
        material.SetFloat("_EnvironmentReflections", 0f);
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(material);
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
