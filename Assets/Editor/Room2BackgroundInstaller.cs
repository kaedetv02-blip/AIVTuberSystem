using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

/// <summary>
/// Places the visual portion of the purchased Room 2 scene into SampleScene.
/// Its VRChat-only roots and source camera are intentionally excluded because
/// this project already owns its camera, UI and input pipeline.
/// </summary>
// Setup/repair is intentionally manual.  Re-running the installer calculates
// the room root from the camera and would overwrite a placement saved by the
// scene author.
public static class Room2BackgroundInstaller
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string SourceRoomScenePath = "Assets/Room.unity";
    private const string CompleteRoomModelPath = "Assets/Room2/Room 2.fbx";
    private const string EnvironmentRootName = "Room 2 Environment";
    private const string SourceVisualRootName = "untitled";
    private const string CompleteRoomModelName = "Room 2 Complete Model";
    private const string GeneratedMaterialsFolder = "Assets/Room2/GeneratedURPMaterials";
    private const string VolumeProfilePath = "Assets/Room2/GeneratedURPMaterials/Room2NeonBloom.asset";

    [MenuItem("AIVTuber/背景/Room 2 をSampleSceneへ配置")]
    private static void InstallFromMenu()
    {
        InstallIfNeeded();
    }

    // Manual recovery command for a scene that was opened while an earlier
    // version of the installer had positioned the room from its outer bounds.
    // This command intentionally resets the Room 2 placement to the camera.
    [MenuItem("AIVTuber/Room 2/Reposition Room 2 Around Stream Camera")]
    private static void RepositionRoomFromMenu()
    {
        InstallIfNeeded();
    }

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

        GameObject existing = FindRootObject(sampleScene, EnvironmentRootName);
        if (existing != null)
        {
            EnsureCompleteRoomModel(sampleScene, existing);
            ConfigureRoomTextures();
            GameObject existingArchitecturalRoom = GetArchitecturalRoom(existing);
            ConfigureRoomMaterials(existingArchitecturalRoom);
            ConfigureRoomLighting(existingArchitecturalRoom);
            ConfigureRoomEnvironment(sampleScene);
            ConfigureNeonBloom(sampleScene, existing.transform);
            AlignRoomToStreamingCamera(sampleScene, existing);
            DisablePreviousBackground(sampleScene);
            SaveSampleScene(sampleScene);
            return;
        }

        Scene sourceScene = EditorSceneManager.OpenScene(SourceRoomScenePath, OpenSceneMode.Additive);
        GameObject streamCameraObject = FindRootObject(sampleScene, "Main Camera");
        GameObject sourceCameraObject = FindRootObject(sourceScene, "Main Camera");
        GameObject sourceVisualRoot = FindRootObject(sourceScene, SourceVisualRootName);
        if (!sourceScene.IsValid() || streamCameraObject == null || sourceCameraObject == null || sourceVisualRoot == null)
        {
            Debug.LogError("Room 2 の配置に必要なシーン、Main Camera、または visual root が見つかりません。");
            if (sourceScene.IsValid())
            {
                EditorSceneManager.CloseScene(sourceScene, true);
            }

            return;
        }

        Transform streamCamera = streamCameraObject.transform;
        Transform sourceCamera = sourceCameraObject.transform;
        float yawOffset = Mathf.DeltaAngle(sourceCamera.eulerAngles.y, streamCamera.eulerAngles.y);
        Quaternion roomRotation = Quaternion.Euler(0f, yawOffset, 0f);
        Vector3 roomPosition = streamCamera.position - roomRotation * sourceCamera.position;

        var roomRoot = new GameObject(EnvironmentRootName);
        SceneManager.MoveGameObjectToScene(roomRoot, sampleScene);
        roomRoot.transform.SetPositionAndRotation(roomPosition, roomRotation);

        // This root contains the actual room geometry, furniture and coloured point lights.
        SceneManager.MoveGameObjectToScene(sourceVisualRoot, sampleScene);
        sourceVisualRoot.transform.SetParent(roomRoot.transform, false);

        // Use the actual Room 2 model from the Room2 folder.  The source scene
        // is retained only as a reference for the original in-room spawn and
        // transform, while the model itself is the authoritative room geometry.
        EnsureCompleteRoomModel(sampleScene, roomRoot);

        // Move only the visual reflection probe.  VRCWorld, EventSystem and the
        // source camera remain in the source scene and are discarded below.
        GameObject sourceReflectionProbe = FindRootObject(sourceScene, "Reflection Probe");
        if (sourceReflectionProbe != null)
        {
            SceneManager.MoveGameObjectToScene(sourceReflectionProbe, sampleScene);
            sourceReflectionProbe.transform.SetParent(roomRoot.transform, false);
        }

        GameObject architecturalRoom = GetArchitecturalRoom(roomRoot);
        ConfigureRoomMaterials(architecturalRoom);
        ConfigureRoomTextures();
        ConfigureRoomLighting(architecturalRoom);
        ConfigureRoomEnvironment(sampleScene);
        ConfigureNeonBloom(sampleScene, roomRoot.transform);
        AlignRoomToStreamingCamera(sampleScene, roomRoot);
        DisablePreviousBackground(sampleScene);

        EditorSceneManager.CloseScene(sourceScene, true);
        SaveSampleScene(sampleScene);
        Debug.Log("Room 2 をSampleSceneへ配置し、URP用の照明・マテリアル設定を適用しました。");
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

    private static void EnsureCompleteRoomModel(Scene sampleScene, GameObject roomRoot)
    {
        if (roomRoot == null || roomRoot.transform.Find(CompleteRoomModelName) != null)
        {
            return;
        }

        GameObject roomModelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CompleteRoomModelPath);
        if (roomModelPrefab == null)
        {
            Debug.LogError("Room 2 model was not found at " + CompleteRoomModelPath);
            return;
        }

        Transform legacyVisualRoot = roomRoot.transform.Find(SourceVisualRootName);
        Vector3 localPosition = legacyVisualRoot != null ? legacyVisualRoot.localPosition : Vector3.zero;
        Quaternion localRotation = legacyVisualRoot != null ? legacyVisualRoot.localRotation : Quaternion.identity;
        Vector3 localScale = legacyVisualRoot != null ? legacyVisualRoot.localScale : Vector3.one;

        GameObject completeRoom = PrefabUtility.InstantiatePrefab(roomModelPrefab, sampleScene) as GameObject;
        if (completeRoom == null)
        {
            Debug.LogError("Failed to instantiate Room 2 model.");
            return;
        }

        completeRoom.name = CompleteRoomModelName;
        completeRoom.transform.SetParent(roomRoot.transform, false);
        completeRoom.transform.SetLocalPositionAndRotation(localPosition, localRotation);
        completeRoom.transform.localScale = localScale;

        // untitled hierarchy already contains the room walls, floor, furniture and decorations.
        // Keep CompleteRoomModel deactivated by default to avoid duplicate geometry and Z-fighting.
        if (roomRoot.transform.Find(SourceVisualRootName) != null)
        {
            completeRoom.SetActive(false);
        }
    }

    private static void ConfigureRoomTextures()
    {
        string[] textureGuids = AssetDatabase.FindAssets("t:Texture2D", new[] { "Assets/Room2" });
        foreach (string textureGuid in textureGuids)
        {
            string texturePath = AssetDatabase.GUIDToAssetPath(textureGuid);
            TextureImporter importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
            if (importer == null)
            {
                continue;
            }

            bool changed = false;
            if (importer.maxTextureSize < 2048)
            {
                importer.maxTextureSize = 2048;
                changed = true;
            }

            if (!importer.mipmapEnabled)
            {
                importer.mipmapEnabled = true;
                changed = true;
            }

            if (importer.anisoLevel < 8)
            {
                importer.anisoLevel = 8;
                changed = true;
            }

            if (importer.textureCompression != TextureImporterCompression.CompressedHQ)
            {
                importer.textureCompression = TextureImporterCompression.CompressedHQ;
                changed = true;
            }

            if (changed)
            {
                importer.SaveAndReimport();
            }
        }
    }

    private static GameObject GetArchitecturalRoom(GameObject roomRoot)
    {
        if (roomRoot == null)
        {
            return null;
        }

        Transform completeModel = roomRoot.transform.Find(CompleteRoomModelName);
        return completeModel != null ? completeModel.gameObject : roomRoot;
    }

    private static void DisablePreviousBackground(Scene sampleScene)
    {
        SetActiveIfFound(sampleScene, "Campsite Day Environment", false);
        SetActiveIfFound(sampleScene, "room_studio_01", false);
    }

    private static void AlignRoomToStreamingCamera(Scene sampleScene, GameObject roomRoot)
    {
        GameObject streamCameraObject = FindRootObject(sampleScene, "Main Camera");
        if (streamCameraObject == null || roomRoot == null)
        {
            return;
        }

        bool closeSourceScene = false;
        Scene sourceScene = SceneManager.GetSceneByPath(SourceRoomScenePath);
        if (!sourceScene.isLoaded)
        {
            sourceScene = EditorSceneManager.OpenScene(SourceRoomScenePath, OpenSceneMode.Additive);
            closeSourceScene = true;
        }

        GameObject sourceSpawn = FindRootObject(sourceScene, "VRCWorld");
        if (sourceSpawn == null)
        {
            Debug.LogWarning("Room 2 の室内基準点 VRCWorld が見つからないため、配置を変更しません。");
            if (closeSourceScene)
            {
                EditorSceneManager.CloseScene(sourceScene, true);
            }

            return;
        }

        Transform streamCamera = streamCameraObject.transform;
        Transform sourceAnchor = sourceSpawn.transform;

        // VRCWorld is the original room's in-room player spawn.  Matching its
        // horizontal position and facing to our stream camera preserves the
        // original interior layout instead of centring the exterior bounds.
        float yawOffset = Mathf.DeltaAngle(sourceAnchor.eulerAngles.y, streamCamera.eulerAngles.y);
        Quaternion roomRotation = Quaternion.Euler(0f, yawOffset, 0f);
        Vector3 rotatedAnchor = roomRotation * sourceAnchor.position;
        roomRoot.transform.SetPositionAndRotation(
            new Vector3(streamCamera.position.x - rotatedAnchor.x, 0f, streamCamera.position.z - rotatedAnchor.z),
            roomRotation);

        bool hasBounds = false;
        Bounds bounds = default;
        foreach (Renderer renderer in roomRoot.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer == null || renderer.bounds.size.sqrMagnitude < 0.000001f)
            {
                continue;
            }

            if (!hasBounds)
            {
                bounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(renderer.bounds);
            }
        }

        if (hasBounds)
        {
            roomRoot.transform.position += Vector3.up * -bounds.min.y;
        }

        if (closeSourceScene)
        {
            EditorSceneManager.CloseScene(sourceScene, true);
        }
    }

    private static void SetActiveIfFound(Scene scene, string objectName, bool active)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == objectName)
            {
                root.SetActive(active);
                return;
            }
        }
    }

    private static void ConfigureRoomMaterials(GameObject roomRoot)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogWarning("URP/Lit が見つからないため、Room 2のマテリアルを変換できませんでした。");
            return;
        }

        EnsureFolder(GeneratedMaterialsFolder);
        var converted = new Dictionary<Material, Material>();
        foreach (Renderer renderer in roomRoot.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;
            for (int index = 0; index < materials.Length; index++)
            {
                Material source = materials[index];
                if (source == null || source.shader == null ||
                    source.shader.name.StartsWith("Universal Render Pipeline/", System.StringComparison.Ordinal) ||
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
        string sourcePath = AssetDatabase.GetAssetPath(source);
        string sourceGuid = AssetDatabase.AssetPathToGUID(sourcePath);
        if (string.IsNullOrEmpty(sourceGuid))
        {
            sourceGuid = Mathf.Abs(source.GetInstanceID()).ToString();
        }
        string targetPath = GeneratedMaterialsFolder + "/" + source.name + "_" + sourceGuid + ".mat";
        Material replacement = AssetDatabase.LoadAssetAtPath<Material>(targetPath);
        if (replacement == null)
        {
            replacement = new Material(urpLit) { name = source.name + " (Room 2 URP)" };
            AssetDatabase.CreateAsset(replacement, targetPath);
        }

        replacement.shader = urpLit;
        CopyTexture(source, replacement, "_BaseMap", "_BaseMap", "_AlbedoTex", "_MainTex");
        CopyTexture(source, replacement, "_BumpMap", "_BumpMap", "_NormalMap", "_SABumpMap");
        CopyTexture(source, replacement, "_EmissionMap", "_EmissionMap");

        if (source.HasProperty("_Color"))
        {
            replacement.SetColor("_BaseColor", source.GetColor("_Color"));
        }
        else if (source.HasProperty("_BaseColor"))
        {
            replacement.SetColor("_BaseColor", source.GetColor("_BaseColor"));
        }

        if (source.HasProperty("_Metallic"))
        {
            replacement.SetFloat("_Metallic", source.GetFloat("_Metallic"));
        }

        float smoothness = source.HasProperty("_Smoothness") ? source.GetFloat("_Smoothness") :
            source.HasProperty("_Glossiness") ? source.GetFloat("_Glossiness") : 0.35f;
        replacement.SetFloat("_Smoothness", smoothness);

        if (replacement.GetTexture("_BumpMap") != null)
        {
            replacement.EnableKeyword("_NORMALMAP");
        }

        Color emission = source.HasProperty("_EmissionColor") ? source.GetColor("_EmissionColor") : Color.black;
        if (replacement.GetTexture("_EmissionMap") != null || emission.maxColorComponent > 0.001f)
        {
            replacement.SetColor("_EmissionColor", emission);
            replacement.EnableKeyword("_EMISSION");
        }

        if (sourcePath.Replace('\\', '/').IndexOf("/Room2/Bloom/", System.StringComparison.OrdinalIgnoreCase) >= 0)
        {
            replacement.SetColor("_EmissionColor", replacement.GetColor("_BaseColor") * 1.6f);
            replacement.EnableKeyword("_EMISSION");
        }

        if (source.renderQueue >= (int)RenderQueue.Transparent)
        {
            replacement.SetFloat("_Surface", 1f);
            replacement.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            replacement.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            replacement.SetFloat("_ZWrite", 0f);
            replacement.renderQueue = (int)RenderQueue.Transparent;
        }

        EditorUtility.SetDirty(replacement);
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

    private static void ConfigureRoomLighting(GameObject roomRoot)
    {
        QualitySettings.shadows = UnityEngine.ShadowQuality.All;
        QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 35f);
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

        foreach (Renderer renderer in roomRoot.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
        }

        foreach (Light light in roomRoot.GetComponentsInChildren<Light>(true))
        {
            // The imported neon room has many decorative lights.  Let those
            // illuminate without consuming the limited URP shadow atlas; the
            // dedicated key light below provides the characters' soft shadow.
            light.shadows = LightShadows.None;
        }

        Scene sampleScene = roomRoot.scene;
        GameObject lightingRig = FindRootObject(sampleScene, "Room 2 Lighting Rig");
        if (lightingRig == null)
        {
            lightingRig = new GameObject("Room 2 Lighting Rig");
            SceneManager.MoveGameObjectToScene(lightingRig, sampleScene);
            CreateStageSpot(lightingRig.transform, "Key Softbox", new Vector3(1.5f, 3.8f, 3.4f),
                new Color(0.68f, 0.78f, 1f), 1150f, true);
            CreateStageSpot(lightingRig.transform, "Pink Fill", new Vector3(-1.4f, 2.6f, 2.1f),
                new Color(1f, 0.22f, 0.68f), 420f, false);
            CreateStageSpot(lightingRig.transform, "Cyan Rim", new Vector3(4.2f, 2.9f, 1.1f),
                new Color(0.15f, 0.85f, 1f), 500f, false);
        }
    }

    private static void CreateStageSpot(Transform parent, string lightName, Vector3 position,
        Color color, float intensity, bool castsShadows)
    {
        GameObject lightObject = new GameObject(lightName);
        lightObject.transform.SetParent(parent, false);
        lightObject.transform.position = position;
        lightObject.transform.LookAt(new Vector3(1.5f, 0.95f, 1.5f));

        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = color;
        light.intensity = intensity;
        light.range = 10f;
        light.spotAngle = 58f;
        light.innerSpotAngle = 38f;
        light.shadows = castsShadows ? LightShadows.Soft : LightShadows.None;
        light.shadowStrength = 0.62f;
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.35f;
    }

    private static void ConfigureRoomEnvironment(Scene sampleScene)
    {
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.035f, 0.025f, 0.075f);
        RenderSettings.fog = false;

        GameObject streamCameraObject = FindRootObject(sampleScene, "Main Camera");
        Camera streamCamera = streamCameraObject != null ? streamCameraObject.GetComponent<Camera>() : null;
        if (streamCamera != null)
        {
            streamCamera.clearFlags = CameraClearFlags.SolidColor;
            streamCamera.backgroundColor = new Color(0.004f, 0.003f, 0.012f);
        }
    }

    private static void ConfigureNeonBloom(Scene sampleScene, Transform parent)
    {
        EnsureFolder(GeneratedMaterialsFolder);
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);
        }

        if (!profile.TryGet(out Bloom bloom))
        {
            bloom = profile.Add<Bloom>(true);
        }

        bloom.active = true;
        bloom.threshold.Override(0.9f);
        bloom.intensity.Override(0.8f);
        bloom.scatter.Override(0.75f);
        bloom.tint.Override(new Color(0.9f, 0.82f, 1f));
        EditorUtility.SetDirty(profile);

        Transform existingVolume = parent != null ? parent.Find("Room 2 Neon Bloom") : null;
        GameObject volumeObject = existingVolume != null ? existingVolume.gameObject : FindRootObject(sampleScene, "Room 2 Neon Bloom");
        if (volumeObject == null)
        {
            volumeObject = new GameObject("Room 2 Neon Bloom");
            SceneManager.MoveGameObjectToScene(volumeObject, sampleScene);
            if (parent != null) volumeObject.transform.SetParent(parent, false);
        }

        Volume volume = volumeObject.GetComponent<Volume>();
        if (volume == null)
        {
            volume = volumeObject.AddComponent<Volume>();
        }

        volume.isGlobal = true;
        volume.priority = 20f;
        volume.sharedProfile = profile;
        EditorUtility.SetDirty(volumeObject);
    }

    private static void SaveSampleScene(Scene sampleScene)
    {
        EditorSceneManager.MarkSceneDirty(sampleScene);
        EditorSceneManager.SaveScene(sampleScene);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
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
