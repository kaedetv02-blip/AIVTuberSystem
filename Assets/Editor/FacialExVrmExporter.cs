using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UniGLTF;
using UnityEditor;
using UnityEngine;
using VRM;

/// <summary>
/// Builds standalone VRM 0.x files with the supplied FacialEx FBX physically
/// parented to the avatar's Head bone. The generated files retain their own
/// binary Joy, Fun and Sorrow BlendShape clips.
/// </summary>
[InitializeOnLoad]
public static class FacialExVrmExporter
{
    private const string RequestPath = "Temp/ExportFacialExVrms.request";
    private const string FacialExPath = "Assets/表情追加パーツ/FacialEx.fbx";

    static FacialExVrmExporter()
    {
        EditorApplication.update += CheckRequest;
    }

    [MenuItem("AIVTuber/FacialEx/Export Kuroe and Ruru VRMs")]
    public static void ExportBoth()
    {
        Export("Kuroe", "Assets/Kuroe_Ex.vrm");
        Export("Ruru", "Assets/Ruru_Ex.vrm");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        Debug.Log("FacialEx VRM export completed: Assets/Kuroe_Ex.vrm and Assets/Ruru_Ex.vrm");
    }

    private static void CheckRequest()
    {
        if (!File.Exists(RequestPath)) return;
        try
        {
            File.Delete(RequestPath);
        }
        catch (IOException)
        {
            // The external request writer can still hold the file for one
            // editor update. Leave it in place and retry silently next frame.
            return;
        }
        try
        {
            ExportBoth();
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
    }

    private static void Export(string avatarName, string outputPath)
    {
        GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/{avatarName}.prefab");
        GameObject facialExPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(FacialExPath);
        if (source == null) throw new InvalidOperationException($"Avatar prefab not found: {avatarName}");
        if (facialExPrefab == null) throw new InvalidOperationException($"FacialEx FBX not found: {FacialExPath}");

        GameObject avatar = PrefabUtility.InstantiatePrefab(source) as GameObject;
        if (avatar == null) throw new InvalidOperationException($"Could not instantiate {avatarName}");

        try
        {
            avatar.name = avatarName + "_Ex";
            Transform head = FindByName(avatar.transform, "J_Bip_C_Head");
            if (head == null) throw new InvalidOperationException($"{avatarName} Head bone was not found.");

            SkinnedMeshRenderer face = FindFaceRenderer(avatar.transform);
            if (face == null) throw new InvalidOperationException($"{avatarName} face renderer was not found.");

            GameObject facialEx = PrefabUtility.InstantiatePrefab(facialExPrefab) as GameObject;
            if (facialEx == null) throw new InvalidOperationException("Could not instantiate FacialEx FBX.");
            facialEx.name = "FacialEx";
            facialEx.transform.SetParent(head, false);
            facialEx.transform.localPosition = Vector3.zero;
            facialEx.transform.localRotation = Quaternion.identity;
            facialEx.transform.localScale = Vector3.one;

            SkinnedMeshRenderer facialRenderer = facialEx.GetComponentInChildren<SkinnedMeshRenderer>(true);
            if (facialRenderer == null || facialRenderer.sharedMesh == null)
                throw new InvalidOperationException("FacialEx SkinnedMeshRenderer was not found.");

            AlignToExistingEyeOverlayOrFace(avatar.transform, facialEx.transform, facialRenderer, face);
            SetAllBlendShapes(facialRenderer, 0f);
            RemoveRuntimeFacialExOverlay(avatar.transform);

            VRMBlendShapeProxy proxy = avatar.GetComponent<VRMBlendShapeProxy>();
            if (proxy == null || proxy.BlendShapeAvatar == null)
                throw new InvalidOperationException($"{avatarName} has no VRM BlendShapeAvatar.");

            proxy.BlendShapeAvatar = CloneAvatar(proxy.BlendShapeAvatar);
            string facePath = RelativePath(avatar.transform, face.transform);
            string facialPath = RelativePath(avatar.transform, facialRenderer.transform);
            // VRoid exports differ: some provide Fcl_EYE_Extra and others only
            // Fcl_ALL_Extra. Use it when present; the FacialEx surface itself
            // still covers the original eyes on models that expose neither.
            int eyeExtra = FindBlendShape(face.sharedMesh, "Fcl_EYE_Extra", "Fcl_ALL_Extra");
            int eyeClose = face.sharedMesh.GetBlendShapeIndex("Fcl_EYE_Close");

            ConfigureExpression(proxy.BlendShapeAvatar, BlendShapePreset.Joy, facePath, eyeExtra, eyeClose, facialPath, FacialExIndex(facialRenderer, 0));
            ConfigureExpression(proxy.BlendShapeAvatar, BlendShapePreset.Fun, facePath, eyeExtra, -1, facialPath, FacialExIndex(facialRenderer, 1));
            ConfigureExpression(proxy.BlendShapeAvatar, BlendShapePreset.Sorrow, facePath, eyeExtra, -1, facialPath, FacialExIndex(facialRenderer, 2));

            // Angry intentionally uses the original VRoid expression only.
            PrepareMetadata(avatar, avatarName + "_Ex");
            // Use UniVRM's editor export path, the same path used by VRM0 > Export.
            // It supports the project's URP/lilToon materials, unlike the runtime exporter.
            byte[] bytes = ExportWithEditorPipeline(avatar);
            if (bytes == null || bytes.Length < 1024) throw new InvalidOperationException($"{avatarName} export produced no VRM data.");

            string absolutePath = Path.GetFullPath(outputPath);
            File.WriteAllBytes(absolutePath, bytes);
            AssetDatabase.ImportAsset(outputPath, ImportAssetOptions.ForceSynchronousImport);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(avatar);
        }
    }

    private static void RemoveRuntimeFacialExOverlay(Transform root)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true).ToArray())
        {
            if (child.name == "FacialExConversationEyes") UnityEngine.Object.DestroyImmediate(child.gameObject);
        }
    }

    private static void AlignToExistingEyeOverlayOrFace(Transform avatarRoot, Transform part, SkinnedMeshRenderer partRenderer, SkinnedMeshRenderer face)
    {
        Transform reference = FindByName(avatarRoot, "FacialExConversationEyes");
        Bounds desired = reference != null && reference.TryGetComponent(out Renderer overlayRenderer)
            ? overlayRenderer.bounds
            : FaceEyeBounds(face);
        Bounds current = partRenderer.bounds;
        if (current.size.x <= 0.00001f) throw new InvalidOperationException("FacialEx has invalid mesh bounds.");

        float factor = desired.size.x / current.size.x;
        part.localScale *= factor;
        current = partRenderer.bounds;
        part.position += desired.center - current.center;

        // Put the part just in front of the existing overlay/eye surface.
        Vector3 forward = reference != null ? reference.forward : face.transform.forward;
        part.position += forward * 0.001f;
    }

    private static Bounds FaceEyeBounds(SkinnedMeshRenderer face)
    {
        Mesh mesh = face.sharedMesh;
        int eyeWhite = Array.FindIndex(mesh.subMeshCount == 0 ? Array.Empty<int>() : Enumerable.Range(0, mesh.subMeshCount).ToArray(),
            index => face.sharedMaterials != null && index < face.sharedMaterials.Length && face.sharedMaterials[index] != null && face.sharedMaterials[index].name.Contains("EyeWhite"));
        if (eyeWhite < 0) return face.bounds;

        int[] triangles = mesh.GetTriangles(eyeWhite);
        Bounds local = new Bounds(mesh.vertices[triangles[0]], Vector3.zero);
        foreach (int vertexIndex in triangles) local.Encapsulate(mesh.vertices[vertexIndex]);
        Vector3 min = face.transform.TransformPoint(local.min);
        Vector3 max = face.transform.TransformPoint(local.max);
        return new Bounds((min + max) * 0.5f, Vector3.Max(max - min, Vector3.one * 0.0001f));
    }

    private static void ConfigureExpression(BlendShapeAvatar avatar, BlendShapePreset preset, string facePath,
        int eyeExtraIndex, int eyeCloseIndex, string facialPath, int facialIndex)
    {
        BlendShapeClip clip = avatar.GetClip(preset);
        if (clip == null)
        {
            clip = ScriptableObject.CreateInstance<BlendShapeClip>();
            clip.Preset = preset;
            clip.BlendShapeName = preset.ToString();
            avatar.SetClip(BlendShapeKey.CreateFromClip(clip), clip);
        }

        var values = clip.Values.ToList();
        if (eyeExtraIndex >= 0) AddOrReplace(values, facePath, eyeExtraIndex, 100f);
        if (eyeCloseIndex >= 0) AddOrReplace(values, facePath, eyeCloseIndex, 100f);
        AddOrReplace(values, facialPath, facialIndex, 100f);
        clip.Values = values.ToArray();
        clip.IsBinary = true;
    }

    private static void AddOrReplace(List<BlendShapeBinding> values, string path, int index, float weight)
    {
        if (index < 0) throw new InvalidOperationException($"Required blendshape is missing on {path}.");
        int existing = values.FindIndex(value => value.RelativePath == path && value.Index == index);
        var binding = new BlendShapeBinding { RelativePath = path, Index = index, Weight = weight };
        if (existing >= 0) values[existing] = binding;
        else values.Add(binding);
    }

    private static int FacialExIndex(SkinnedMeshRenderer renderer, int fallback)
    {
        if (renderer.sharedMesh.blendShapeCount <= fallback)
            throw new InvalidOperationException($"FacialEx blendshape {fallback + 1} is missing.");
        return fallback;
    }

    private static int FindBlendShape(Mesh mesh, params string[] names)
    {
        foreach (string name in names)
        {
            int index = mesh.GetBlendShapeIndex(name);
            if (index >= 0) return index;
        }
        return -1;
    }

    private static BlendShapeAvatar CloneAvatar(BlendShapeAvatar source)
    {
        BlendShapeAvatar result = ScriptableObject.Instantiate(source);
        result.Clips = source.Clips.Where(clip => clip != null)
            .Select(ScriptableObject.Instantiate).ToList();
        return result;
    }

    private static void PrepareMetadata(GameObject avatar, string title)
    {
        VRMMeta metaComponent = avatar.GetComponent<VRMMeta>();
        if (metaComponent == null || metaComponent.Meta == null) throw new InvalidOperationException("VRM metadata is missing.");
        metaComponent.Meta = ScriptableObject.Instantiate(metaComponent.Meta);
        metaComponent.Meta.Title = title;
        metaComponent.Meta.Version = "1.0";
    }

    private static void VerifyOutput(string outputPath, string avatarName)
    {
        if (!File.Exists(outputPath)) throw new InvalidOperationException($"VRM file was not written: {outputPath}");
        var generated = AssetDatabase.LoadAllAssetsAtPath(outputPath).OfType<BlendShapeAvatar>().FirstOrDefault();
        if (generated == null) throw new InvalidOperationException($"{avatarName} VRM did not reimport a BlendShapeAvatar.");
        foreach (BlendShapePreset preset in new[] { BlendShapePreset.Joy, BlendShapePreset.Fun, BlendShapePreset.Sorrow })
        {
            BlendShapeClip clip = generated.GetClip(preset);
            if (clip == null || !clip.IsBinary || !clip.Values.Any(value => value.RelativePath.Contains("FacialEx")))
                throw new InvalidOperationException($"{avatarName} {preset} was not exported with a binary FacialEx binding.");
        }
    }

    private static byte[] ExportWithEditorPipeline(GameObject avatar)
    {
        Type exporterType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("VRM.VRMEditorExporter"))
            .FirstOrDefault(type => type != null);
        Type settingsType = AppDomain.CurrentDomain.GetAssemblies()
            .Select(assembly => assembly.GetType("VRM.VRMExportSettings"))
            .FirstOrDefault(type => type != null);
        if (exporterType == null || settingsType == null)
            throw new InvalidOperationException("UniVRM editor export pipeline is unavailable.");

        ScriptableObject settings = ScriptableObject.CreateInstance(settingsType);
        settingsType.GetField("PoseFreeze")?.SetValue(settings, false);
        settingsType.GetField("ReduceBlendshape")?.SetValue(settings, false);
        settingsType.GetField("ReduceBlendshapeClip")?.SetValue(settings, false);
        var method = exporterType.GetMethod("Export", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
        if (method == null) throw new InvalidOperationException("UniVRM editor Export method was not found.");
        try
        {
            return (byte[])method.Invoke(null, new object[]
            {
                avatar,
                avatar.GetComponent<VRMMeta>().Meta,
                settings,
                // UniVRM 0.131 has no dedicated URP VRM exporter. Its generic
                // URP glTF exporter preserves the source textures and prevents
                // the built-in-only fallback from aborting the export.
                new UrpGltfMaterialExporter(),
            });
        }
        catch (System.Reflection.TargetInvocationException exception)
        {
            throw exception.InnerException ?? exception;
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(settings);
        }
    }

    private static SkinnedMeshRenderer FindFaceRenderer(Transform root)
    {
        return root.GetComponentsInChildren<SkinnedMeshRenderer>(true)
            .FirstOrDefault(renderer => renderer.name == "Face" && renderer.sharedMesh != null);
    }

    private static Transform FindByName(Transform root, string name)
    {
        return root.GetComponentsInChildren<Transform>(true).FirstOrDefault(transform => transform.name == name);
    }

    private static string RelativePath(Transform root, Transform item)
    {
        var names = new List<string>();
        for (Transform current = item; current != null && current != root; current = current.parent) names.Add(current.name);
        names.Reverse();
        return string.Join("/", names);
    }

    private static void SetAllBlendShapes(SkinnedMeshRenderer renderer, float value)
    {
        for (int index = 0; index < renderer.sharedMesh.blendShapeCount; index++) renderer.SetBlendShapeWeight(index, value);
    }
}
