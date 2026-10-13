using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// クロエの髪メッシュ（Head.001）のうち、顔の表面に近い頂点のウェイトを頭（Head）側へ寄せ、
/// 髪が揺れたときに顔の上へ入り込んだり、顔まわりが引きずられたりするのを抑える。
/// 顔の表面から dFull 以内は 100% 頭に固定し、dFade までなめらかに元のウェイトへ戻す。
/// 元の .vrm は変更せず、シーンのメッシュを複製して差し替える。元に戻すメニューもある。
/// </summary>
public static class HairFaceWeightFix
{
    private const string KuroeObjectName = "Kuroe";
    private const string HairMeshName = "Head.001";
    private const string FaceMeshName = "Face";
    private const string FixedMeshPath = "Assets/Kuroe_Head001_FaceWeightFix.asset";
    private const string OriginalMeshPathKey = "HairFaceWeightFix.OriginalPath";

    // 顔の表面からの距離（m）。dFull 以内は 100% 頭、dFade 以上は元のウェイト。
    private const float DistanceFull = 0.004f;
    private const float DistanceFade = 0.012f;

    [MenuItem("AIVTuber/揺れ/髪の顔まわりのウェイトを頭へ寄せる（クロエ）")]
    public static void Apply()
    {
        if (!TryFind(out GameObject root, out SkinnedMeshRenderer hair, out SkinnedMeshRenderer face, out int headIndex)) return;

        Mesh original = hair.sharedMesh;
        if (original.name.EndsWith("_FaceWeightFix"))
        {
            Debug.LogWarning("すでに適用済みです。いったん「元に戻す」を実行してください。");
            return;
        }

        Vector3[] hairWorld = BakeWorld(hair);
        Vector3[] faceWorld = BakeWorld(face);
        const float cell = 0.005f;
        var grid = new Dictionary<Vector3Int, List<Vector3>>();
        foreach (Vector3 v in faceWorld)
        {
            var key = Cell(v, cell);
            if (!grid.TryGetValue(key, out List<Vector3> list)) grid[key] = list = new List<Vector3>();
            list.Add(v);
        }

        int radiusCells = Mathf.CeilToInt(DistanceFade / cell);
        BoneWeight[] weights = original.boneWeights;
        int changed = 0;
        for (int i = 0; i < weights.Length && i < hairWorld.Length; i++)
        {
            float nearest = Nearest(grid, hairWorld[i], cell, radiusCells);
            if (nearest >= DistanceFade) continue;
            float head = nearest <= DistanceFull ? 1f : 1f - (nearest - DistanceFull) / (DistanceFade - DistanceFull);
            weights[i] = BlendToHead(weights[i], headIndex, head);
            changed++;
        }

        Mesh fixedMesh = Object.Instantiate(original);
        fixedMesh.name = original.name + "_FaceWeightFix";
        fixedMesh.boneWeights = weights;
        AssetDatabase.DeleteAsset(FixedMeshPath);
        AssetDatabase.CreateAsset(fixedMesh, FixedMeshPath);

        EditorPrefs.SetString(OriginalMeshPathKey, AssetDatabase.GetAssetPath(original));
        Undo.RecordObject(hair, "Face weight fix");
        hair.sharedMesh = fixedMesh;
        EditorUtility.SetDirty(hair);
        EditorSceneManager.MarkSceneDirty(root.scene);
        AssetDatabase.SaveAssets();
        Debug.Log($"顔まわりの髪頂点 {changed} 件のウェイトを頭へ寄せました（{DistanceFull * 1000f:F0}mm 以内は100%、{DistanceFade * 1000f:F0}mm でなめらかに戻す）。");
    }

    [MenuItem("AIVTuber/揺れ/髪のウェイト補正を元に戻す（クロエ）")]
    public static void Revert()
    {
        if (!TryFind(out GameObject root, out SkinnedMeshRenderer hair, out _, out _)) return;

        string path = EditorPrefs.GetString(OriginalMeshPathKey, string.Empty);
        if (string.IsNullOrEmpty(path))
        {
            Debug.LogWarning("元のメッシュの場所が記録されていません。シーンを保存せずに閉じるか、Undo（Ctrl+Z）で戻してください。");
            return;
        }

        foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
        {
            if (asset is Mesh mesh && mesh.name == HairMeshName)
            {
                Undo.RecordObject(hair, "Revert face weight fix");
                hair.sharedMesh = mesh;
                EditorUtility.SetDirty(hair);
                EditorSceneManager.MarkSceneDirty(root.scene);
                Debug.Log("髪メッシュを元に戻しました。");
                return;
            }
        }

        Debug.LogWarning("元のメッシュが見つかりません（" + path + "）。");
    }

    private static bool TryFind(out GameObject root, out SkinnedMeshRenderer hair, out SkinnedMeshRenderer face, out int headIndex)
    {
        hair = null; face = null; headIndex = -1;
        root = GameObject.Find(KuroeObjectName);
        if (root == null) { Debug.LogError("Kuroe が見つかりません。"); return false; }

        foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.sharedMesh == null) continue;
            string name = renderer.sharedMesh.name;
            if (name == HairMeshName || name == HairMeshName + "_FaceWeightFix") hair = renderer;
            if (name == FaceMeshName) face = renderer;
        }
        if (hair == null || face == null) { Debug.LogError("Head.001 または Face が見つかりません。"); return false; }

        Animator animator = root.GetComponent<Animator>();
        Transform head = animator != null ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        if (head == null) { Debug.LogError("Head ボーンが見つかりません。"); return false; }

        headIndex = System.Array.IndexOf(hair.bones, head);
        if (headIndex < 0) { Debug.LogError("髪メッシュのボーン一覧に Head がありません。"); return false; }
        return true;
    }

    private static BoneWeight BlendToHead(BoneWeight source, int headIndex, float head)
    {
        int[] index = { source.boneIndex0, source.boneIndex1, source.boneIndex2, source.boneIndex3 };
        float[] weight = { source.weight0, source.weight1, source.weight2, source.weight3 };
        for (int k = 0; k < 4; k++) weight[k] *= 1f - head;

        int slot = System.Array.IndexOf(index, headIndex);
        if (slot < 0 || weight[slot] <= 0f && source.weight0 + source.weight1 + source.weight2 + source.weight3 <= 0f)
        {
            slot = 0;
            for (int k = 1; k < 4; k++) if (weight[k] < weight[slot]) slot = k;
            index[slot] = headIndex;
            weight[slot] = 0f;
        }
        weight[slot] += head;

        float total = weight[0] + weight[1] + weight[2] + weight[3];
        if (total > 0f) for (int k = 0; k < 4; k++) weight[k] /= total;

        return new BoneWeight
        {
            boneIndex0 = index[0], boneIndex1 = index[1], boneIndex2 = index[2], boneIndex3 = index[3],
            weight0 = weight[0], weight1 = weight[1], weight2 = weight[2], weight3 = weight[3]
        };
    }

    private static Vector3Int Cell(Vector3 p, float cell)
    {
        return new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
    }

    private static float Nearest(Dictionary<Vector3Int, List<Vector3>> grid, Vector3 p, float cell, int radiusCells)
    {
        Vector3Int center = Cell(p, cell);
        float nearest = float.MaxValue;
        for (int dx = -radiusCells; dx <= radiusCells; dx++)
            for (int dy = -radiusCells; dy <= radiusCells; dy++)
                for (int dz = -radiusCells; dz <= radiusCells; dz++)
                    if (grid.TryGetValue(center + new Vector3Int(dx, dy, dz), out List<Vector3> list))
                        foreach (Vector3 f in list) nearest = Mathf.Min(nearest, (f - p).magnitude);
        return nearest;
    }

    private static Vector3[] BakeWorld(SkinnedMeshRenderer renderer)
    {
        var mesh = new Mesh();
        renderer.BakeMesh(mesh, true);
        Vector3[] local = mesh.vertices;
        Matrix4x4 matrix = renderer.transform.localToWorldMatrix;
        var world = new Vector3[local.Length];
        for (int i = 0; i < local.Length; i++) world[i] = matrix.MultiplyPoint3x4(local[i]);
        Object.DestroyImmediate(mesh);
        return world;
    }
}
