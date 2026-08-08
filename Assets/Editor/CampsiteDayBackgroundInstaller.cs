using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Campsite_day の昼背景を SampleScene へ恒久的に配置します。
/// 初回のスクリプト再コンパイル時に自動実行され、以後は同名のルートがある限り何もしません。
/// </summary>
[InitializeOnLoad]
public static class CampsiteDayBackgroundInstaller
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string CampsiteScenePath = "Assets/LMArt-StylizedEnvironmentKit/Campsite/Scenes/Campsite_day.unity";
    private const string BackgroundRootName = "Campsite Day Environment";
    private const string GeneratedMaterialsFolder = "Assets/LMArt-StylizedEnvironmentKit/Campsite/GeneratedURPMaterials";

    static CampsiteDayBackgroundInstaller()
    {
        EditorApplication.delayCall += InstallIfNeeded;
    }

    [MenuItem("AIVTuber/背景/昼のキャンプ場をSampleSceneへ配置")]
    private static void InstallFromMenu()
    {
        InstallIfNeeded();
    }

    // Codex からの Unity バッチ実行用。メニュー操作をしなくても同じ配置処理を行います。
    public static void InstallFromCommandLine()
    {
        InstallIfNeeded();
    }

    private static void InstallIfNeeded()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            return;
        }

        Scene sampleScene = SceneManager.GetSceneByPath(SampleScenePath);
        if (!sampleScene.isLoaded)
        {
            sampleScene = EditorSceneManager.OpenScene(SampleScenePath, OpenSceneMode.Additive);
        }

        if (!sampleScene.IsValid())
        {
            return;
        }

        GameObject existingBackground = FindRootObject(sampleScene, BackgroundRootName);
        if (existingBackground != null)
        {
            // 直接結合済みのシーンを開いた場合も、URP 用マテリアル化と旧スタジオの無効化だけは行います。
            ConvertLegacyMaterials(existingBackground);
            ConfigureSpecialCampsiteMaterials(existingBackground);
            ConfigureCampsiteShadows(existingBackground);
            SetActiveIfFound(sampleScene, "room_studio_01", false);
            EditorSceneManager.MarkSceneDirty(sampleScene);
            EditorSceneManager.SaveScene(sampleScene);
            AssetDatabase.SaveAssets();
            return;
        }

        Scene campsiteScene = EditorSceneManager.OpenScene(CampsiteScenePath, OpenSceneMode.Additive);
        if (!campsiteScene.IsValid())
        {
            Debug.LogError("昼のキャンプ場シーンを開けませんでした: " + CampsiteScenePath);
            return;
        }

        GameObject streamCameraObject = FindRootObject(sampleScene, "Main Camera");
        GameObject campsiteCameraObject = FindRootObject(campsiteScene, "Main Camera");
        if (streamCameraObject == null || campsiteCameraObject == null)
        {
            Debug.LogError("キャンプ場背景の配置に必要な Main Camera が見つかりません。");
            EditorSceneManager.CloseScene(campsiteScene, true);
            return;
        }

        Transform streamCamera = streamCameraObject.transform;
        Transform campsiteCamera = campsiteCameraObject.transform;
        float yawOffset = Mathf.DeltaAngle(campsiteCamera.eulerAngles.y, streamCamera.eulerAngles.y);
        Quaternion backgroundRotation = Quaternion.Euler(0f, yawOffset, 0f);
        Vector3 rotatedCampsiteCameraPosition = backgroundRotation * campsiteCamera.position;

        // 背景は既存の配信カメラに対して水平方向を合わせます。
        // Y=0 を維持するため、二人の足元とキャンプ場の地面がそろいます。
        var backgroundRoot = new GameObject(BackgroundRootName);
        SceneManager.MoveGameObjectToScene(backgroundRoot, sampleScene);
        backgroundRoot.transform.SetPositionAndRotation(
            new Vector3(
                streamCamera.position.x - rotatedCampsiteCameraPosition.x,
                0f,
                streamCamera.position.z - rotatedCampsiteCameraPosition.z),
            backgroundRotation);

        foreach (GameObject root in campsiteScene.GetRootGameObjects())
        {
            if (root.name == "Main Camera")
            {
                // 昼シーンのカメラは持ち込まず、現在の配信カメラだけを使用します。
                continue;
            }

            SceneManager.MoveGameObjectToScene(root, sampleScene);
            root.transform.SetParent(backgroundRoot.transform, false);
        }

        ConvertLegacyMaterials(backgroundRoot);
        ConfigureSpecialCampsiteMaterials(backgroundRoot);
        ConfigureCampsiteShadows(backgroundRoot);
        SetActiveIfFound(sampleScene, "room_studio_01", false);

        EditorSceneManager.CloseScene(campsiteScene, true);
        EditorSceneManager.MarkSceneDirty(sampleScene);
        EditorSceneManager.SaveScene(sampleScene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log("🏕️ 昼のキャンプ場背景を SampleScene に配置しました。");
    }

    private static GameObject FindRootObject(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == objectName)
            {
                return root;
            }
        }

        return null;
    }

    private static void SetActiveIfFound(Scene scene, string objectName, bool active)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            foreach (Transform child in transforms)
            {
                if (child.name == objectName)
                {
                    child.gameObject.SetActive(active);
                    return;
                }
            }
        }
    }

    private static void ConvertLegacyMaterials(GameObject backgroundRoot)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogWarning("URP/Lit が見つからないため、キャンプ場の旧シェーダーを変換できませんでした。");
            return;
        }

        EnsureFolder(GeneratedMaterialsFolder);
        var converted = new Dictionary<Material, Material>();

        foreach (Renderer renderer in backgroundRoot.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;

            for (int index = 0; index < materials.Length; index++)
            {
                Material source = materials[index];
                if (source == null || source.shader == null ||
                    source.shader.name.StartsWith("Universal Render Pipeline/", System.StringComparison.Ordinal) ||
                    source.shader.name.StartsWith("AIVTuber/Campsite/", System.StringComparison.Ordinal) ||
                    source.shader.name.StartsWith("lilToon", System.StringComparison.Ordinal))
                {
                    continue;
                }

                if (!converted.TryGetValue(source, out Material replacement))
                {
                    replacement = CreateUrpMaterial(source, urpLit);
                    converted.Add(source, replacement);
                }

                materials[index] = replacement;
                changed = true;
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
            }
        }
    }

    private static Material CreateUrpMaterial(Material source, Shader urpLit)
    {
        var replacement = new Material(urpLit)
        {
            name = source.name + " (URP)"
        };

        CopyTexture(source, replacement, "_BaseMap", "_AlbedoTex", "_MainTex", "_BaseMap");
        CopyTexture(source, replacement, "_BumpMap", "_SABumpMap", "_NormalMap", "_BumpMap");
        CopyTexture(source, replacement, "_EmissionMap", "_EmissionMap");

        if (replacement.GetTexture("_BumpMap") != null)
        {
            replacement.EnableKeyword("_NORMALMAP");
        }

        if (source.HasProperty("_Color"))
        {
            replacement.SetColor("_BaseColor", source.GetColor("_Color"));
        }
        else if (source.HasProperty("_BaseColor"))
        {
            replacement.SetColor("_BaseColor", source.GetColor("_BaseColor"));
        }

        if (source.HasProperty("_EmissionColor"))
        {
            replacement.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
            if (source.GetTexture("_EmissionMap") != null)
            {
                replacement.EnableKeyword("_EMISSION");
            }
        }

        // 草木だけはアルファクリップと両面描画を維持し、葉の抜けと影を保ちます。
        if (source.shader.name.Contains("NatureLeaves"))
        {
            replacement.SetFloat("_AlphaClip", 1f);
            replacement.SetFloat("_Cutoff", source.HasProperty("_CutOff") ? source.GetFloat("_CutOff") : 0.5f);
            replacement.SetFloat("_Cull", 0f);
            replacement.EnableKeyword("_ALPHATEST_ON");
        }

        string sourcePath = AssetDatabase.GetAssetPath(source);
        string sourceGuid = AssetDatabase.AssetPathToGUID(sourcePath);
        string targetPath = AssetDatabase.GenerateUniqueAssetPath(
            GeneratedMaterialsFolder + "/" + source.name + "_" + sourceGuid + ".mat");
        AssetDatabase.CreateAsset(replacement, targetPath);
        return replacement;
    }

    private static void CopyTexture(Material source, Material destination, string destinationProperty, params string[] sourceProperties)
    {
        foreach (string sourceProperty in sourceProperties)
        {
            if (!source.HasProperty(sourceProperty))
            {
                continue;
            }

            Texture texture = source.GetTexture(sourceProperty);
            if (texture == null)
            {
                continue;
            }

            destination.SetTexture(destinationProperty, texture);
            destination.SetTextureScale(destinationProperty, source.GetTextureScale(sourceProperty));
            destination.SetTextureOffset(destinationProperty, source.GetTextureOffset(sourceProperty));
            return;
        }
    }

    /// <summary>
    /// The original Campsite package relies on a legacy leaf shader (alpha clipping +
    /// vertex wind) and a legacy transparent fire shader.  Those features are lost
    /// when the materials are converted to URP/Lit, so restore them explicitly here.
    /// </summary>
    private static void ConfigureSpecialCampsiteMaterials(GameObject backgroundRoot)
    {
        Shader foliageWind = Shader.Find("AIVTuber/Campsite/Foliage Wind");
        Shader fireTransparent = Shader.Find("AIVTuber/Campsite/Fire Transparent");

        if (foliageWind == null || fireTransparent == null)
        {
            Debug.LogWarning("キャンプ場の炎・葉用URPシェーダーを読み込めませんでした。Assets/Shaders のシェーダーを確認してください。");
            return;
        }

        var updated = new HashSet<Material>();
        foreach (Renderer renderer in backgroundRoot.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null || !updated.Add(material))
                {
                    continue;
                }

                if (IsFireMaterial(material.name))
                {
                    material.shader = fireTransparent;
                    // The source fire sheet already has its intended colour/intensity in _BaseColor.
                    material.SetFloat("_Intensity", 1f);
                    EditorUtility.SetDirty(material);
                }
                else if (IsFoliageMaterial(material.name))
                {
                    material.shader = foliageWind;
                    material.SetFloat("_Cutoff", 0.5f);
                    material.SetFloat("_WindStrength", 0.075f);
                    material.SetFloat("_WindSpeed", 1.2f);
                    EditorUtility.SetDirty(material);
                }
            }
        }
    }

    private static bool IsFireMaterial(string materialName)
    {
        return materialName.IndexOf("FireSheet", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsFoliageMaterial(string materialName)
    {
        return materialName.IndexOf("Leaves", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               materialName.IndexOf("Sakura", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               materialName.IndexOf("ConiferCommon", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               materialName.IndexOf("CampNature", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void ConfigureCampsiteShadows(GameObject backgroundRoot)
    {
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 50f);
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

        foreach (Renderer renderer in backgroundRoot.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        foreach (Light light in backgroundRoot.GetComponentsInChildren<Light>(true))
        {
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 1f;
            light.shadowBias = 0.05f;
            light.shadowNormalBias = 0.4f;
        }
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string[] segments = folderPath.Split('/');
        string current = segments[0];
        for (int index = 1; index < segments.Length; index++)
        {
            string next = current + "/" + segments[index];
            if (!AssetDatabase.IsValidFolder(next))
            {
                AssetDatabase.CreateFolder(current, segments[index]);
            }

            current = next;
        }
    }
}
