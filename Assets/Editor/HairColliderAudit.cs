using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// クロエの髪まわりの問題を切り分けるための書き出しツール。
/// 1) コライダーグループと各コライダーの設定、どのスプリングがどのグループを参照しているか
/// 2) 髪メッシュ（Head.001）のうち、顔の表面に重なっている頂点が髪ボーンのウェイトを持っていないか
/// を書き出す。UniVRM のクラスには依存せず SerializedObject で読む。
/// </summary>
public static class HairColliderAudit
{
    private const string KuroeObjectName = "Kuroe";

    [MenuItem("AIVTuber/揺れ/コライダー設定を書き出す（クロエ）")]
    public static void DumpColliders()
    {
        GameObject root = GameObject.Find(KuroeObjectName);
        MonoBehaviour instance = FindInstance(root);
        if (instance == null)
        {
            Debug.LogError("Kuroe の Vrm10Instance が見つかりません。");
            return;
        }

        var so = new SerializedObject(instance);
        var text = new StringBuilder();

        SerializedProperty groups = so.FindProperty("SpringBone.ColliderGroups");
        text.AppendLine("# ColliderGroups");
        if (groups != null && groups.isArray)
        {
            for (int i = 0; i < groups.arraySize; i++)
            {
                Component group = groups.GetArrayElementAtIndex(i).objectReferenceValue as Component;
                if (group == null) continue;
                var groupObject = new SerializedObject(group);
                SerializedProperty nameProperty = groupObject.FindProperty("Name");
                text.AppendLine($"[{(nameProperty != null ? nameProperty.stringValue : group.name)}] on {Path(group.transform, root.transform)}");
                SerializedProperty colliders = groupObject.FindProperty("Colliders");
                if (colliders == null || !colliders.isArray) continue;
                for (int c = 0; c < colliders.arraySize; c++)
                {
                    Component collider = colliders.GetArrayElementAtIndex(c).objectReferenceValue as Component;
                    if (collider == null) continue;
                    text.AppendLine("  - " + Path(collider.transform, root.transform) + " " + DescribeFields(collider) +
                                    " worldPos=" + collider.transform.position.ToString("F3"));
                }
            }
        }

        text.AppendLine();
        text.AppendLine("# Springs -> ColliderGroups（同じ組み合わせごとにまとめる）");
        SerializedProperty springs = so.FindProperty("SpringBone.Springs");
        var byCombination = new Dictionary<string, List<string>>();
        if (springs != null && springs.isArray)
        {
            for (int i = 0; i < springs.arraySize; i++)
            {
                SerializedProperty spring = springs.GetArrayElementAtIndex(i);
                string springName = spring.FindPropertyRelative("Name").stringValue;
                SerializedProperty refs = spring.FindPropertyRelative("ColliderGroups");
                var names = new List<string>();
                for (int k = 0; k < refs.arraySize; k++)
                {
                    Component group = refs.GetArrayElementAtIndex(k).objectReferenceValue as Component;
                    if (group == null) { names.Add("(null)"); continue; }
                    SerializedProperty groupName = new SerializedObject(group).FindProperty("Name");
                    names.Add(groupName != null ? groupName.stringValue : group.name);
                }
                string key = names.Count == 0 ? "(なし)" : string.Join(", ", names);
                if (!byCombination.TryGetValue(key, out List<string> list)) byCombination[key] = list = new List<string>();
                list.Add(springName);
            }
        }
        foreach (KeyValuePair<string, List<string>> pair in byCombination)
            text.AppendLine($"{pair.Key}: {pair.Value.Count} 本 [{string.Join(" ", pair.Value)}]");

        WriteReport("ColliderDump_Kuroe.txt", text.ToString());
    }

    [MenuItem("AIVTuber/揺れ/顔の表面にある髪メッシュ頂点のウェイトを確認（クロエ）")]
    public static void AuditFaceShellWeights()
    {
        GameObject root = GameObject.Find(KuroeObjectName);
        if (root == null)
        {
            Debug.LogError("Kuroe が見つかりません。");
            return;
        }

        SkinnedMeshRenderer hair = null, face = null;
        foreach (SkinnedMeshRenderer renderer in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.sharedMesh == null) continue;
            if (renderer.sharedMesh.name == "Head.001") hair = renderer;
            if (renderer.sharedMesh.name == "Face") face = renderer;
        }
        if (hair == null || face == null)
        {
            Debug.LogError("Head.001 または Face の SkinnedMeshRenderer が見つかりません。");
            return;
        }

        Vector3[] faceVertices = BakeWorldVertices(face);
        Vector3[] hairVertices = BakeWorldVertices(hair);

        // 顔の頂点を 5mm のセルへ入れて、近い頂点を探せるようにする。
        const float cell = 0.005f;
        var grid = new Dictionary<Vector3Int, List<Vector3>>();
        foreach (Vector3 v in faceVertices)
        {
            var key = new Vector3Int(Mathf.FloorToInt(v.x / cell), Mathf.FloorToInt(v.y / cell), Mathf.FloorToInt(v.z / cell));
            if (!grid.TryGetValue(key, out List<Vector3> list)) grid[key] = list = new List<Vector3>();
            list.Add(v);
        }

        BoneWeight[] weights = hair.sharedMesh.boneWeights;
        Transform[] bones = hair.bones;
        var hairBone = new Regex("^(lk|st|bg)\\d+", RegexOptions.CultureInvariant);
        int nearCount = 0, nearOnHair = 0;
        float maxHairWeight = 0f;
        var countByBone = new Dictionary<string, int>();

        for (int i = 0; i < hairVertices.Length && i < weights.Length; i++)
        {
            Vector3 p = hairVertices[i];
            var center = new Vector3Int(Mathf.FloorToInt(p.x / cell), Mathf.FloorToInt(p.y / cell), Mathf.FloorToInt(p.z / cell));
            float nearest = float.MaxValue;
            for (int dx = -1; dx <= 1; dx++)
                for (int dy = -1; dy <= 1; dy++)
                    for (int dz = -1; dz <= 1; dz++)
                        if (grid.TryGetValue(center + new Vector3Int(dx, dy, dz), out List<Vector3> list))
                            foreach (Vector3 f in list) nearest = Mathf.Min(nearest, (f - p).magnitude);
            if (nearest > 0.003f) continue;

            nearCount++;
            float hairWeight = 0f;
            BoneWeight w = weights[i];
            AddIfHair(bones, w.boneIndex0, w.weight0, hairBone, ref hairWeight, countByBone);
            AddIfHair(bones, w.boneIndex1, w.weight1, hairBone, ref hairWeight, countByBone);
            AddIfHair(bones, w.boneIndex2, w.weight2, hairBone, ref hairWeight, countByBone);
            AddIfHair(bones, w.boneIndex3, w.weight3, hairBone, ref hairWeight, countByBone);
            if (hairWeight > 0.02f) nearOnHair++;
            maxHairWeight = Mathf.Max(maxHairWeight, hairWeight);
        }

        var text = new StringBuilder();
        text.AppendLine($"Head.001 頂点数={hairVertices.Length} / 顔の表面から3mm以内の頂点={nearCount}");
        text.AppendLine($"そのうち髪ボーン(lk/st/bg)のウェイト合計が 0.02 超: {nearOnHair} 頂点（最大ウェイト {maxHairWeight:F3}）");
        text.AppendLine("影響している髪ボーン（頂点数の多い順、上位20）:");
        var sorted = new List<KeyValuePair<string, int>>(countByBone);
        sorted.Sort((a, b) => b.Value.CompareTo(a.Value));
        for (int i = 0; i < sorted.Count && i < 20; i++) text.AppendLine($"  {sorted[i].Key}: {sorted[i].Value}");
        WriteReport("HairShellAudit_Kuroe.txt", text.ToString());
    }

    private static void AddIfHair(Transform[] bones, int index, float weight, Regex hairBone, ref float total, Dictionary<string, int> countByBone)
    {
        if (weight <= 0f || index < 0 || index >= bones.Length || bones[index] == null) return;
        string boneName = bones[index].name;
        if (!hairBone.IsMatch(boneName)) return;
        total += weight;
        countByBone.TryGetValue(boneName, out int count);
        countByBone[boneName] = count + 1;
    }

    private static Vector3[] BakeWorldVertices(SkinnedMeshRenderer renderer)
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

    private static MonoBehaviour FindInstance(GameObject root)
    {
        if (root == null) return null;
        foreach (MonoBehaviour behaviour in root.GetComponents<MonoBehaviour>())
            if (behaviour != null && behaviour.GetType().Name == "Vrm10Instance") return behaviour;
        return null;
    }

    private static string DescribeFields(Component component)
    {
        var so = new SerializedObject(component);
        var text = new StringBuilder();
        SerializedProperty p = so.GetIterator();
        bool enter = true;
        while (p.NextVisible(enter))
        {
            enter = false;
            if (p.name == "m_Script") continue;
            string value;
            switch (p.propertyType)
            {
                case SerializedPropertyType.Float: value = p.floatValue.ToString("0.####"); break;
                case SerializedPropertyType.Integer: value = p.intValue.ToString(); break;
                case SerializedPropertyType.Boolean: value = p.boolValue.ToString(); break;
                case SerializedPropertyType.Vector3: value = p.vector3Value.ToString("F4"); break;
                case SerializedPropertyType.Enum: value = p.enumNames.Length > p.enumValueIndex && p.enumValueIndex >= 0 ? p.enumNames[p.enumValueIndex] : p.enumValueIndex.ToString(); break;
                case SerializedPropertyType.String: value = p.stringValue; break;
                case SerializedPropertyType.ObjectReference: value = p.objectReferenceValue != null ? p.objectReferenceValue.name : "(none)"; break;
                default: continue;
            }
            text.Append(p.name).Append('=').Append(value).Append(' ');
        }
        return text.ToString().TrimEnd();
    }

    private static string Path(Transform transform, Transform root)
    {
        var names = new List<string>();
        for (Transform t = transform; t != null && t != root; t = t.parent) names.Insert(0, t.name);
        return string.Join("/", names);
    }

    private static void WriteReport(string fileName, string content)
    {
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(Application.dataPath, "..", fileName));
        File.WriteAllText(path, content, new UTF8Encoding(false));
        Debug.Log("書き出しました: " + path);
    }
}
