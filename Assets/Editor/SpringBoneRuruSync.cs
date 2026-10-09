using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// VRM 1.0 のスプリングボーン設定を、クロエとルルで比較・同期するためのエディター拡張です。
/// UniVRM10 のアセンブリへ直接依存せず、SerializedObject 経由で読み書きするため、
/// UniVRM のバージョンが違ってもコンパイルできます（項目名が変わった場合は警告を出して中断します）。
/// </summary>
public static class SpringBoneRuruSync
{
    private const string KuroeObjectName = "Kuroe";
    private const string RuruObjectName = "Ruru";

    [MenuItem("AIVTuber/揺れ/スプリング設定を書き出す（クロエ・ルル）")]
    public static void DumpBoth()
    {
        DumpCharacter(KuroeObjectName);
        DumpCharacter(RuruObjectName);
        EditorUtility.DisplayDialog("書き出し完了",
            "プロジェクト直下に SpringDump_Kuroe.txt と SpringDump_Ruru.txt を書き出しました。", "OK");
    }

    [MenuItem("AIVTuber/揺れ/ルルのスプリング設定をクロエへコピー（同名のスプリングのみ）")]
    public static void CopyRuruToKuroe()
    {
        GameObject kuroe = GameObject.Find(KuroeObjectName);
        GameObject ruru = GameObject.Find(RuruObjectName);
        if (kuroe == null || ruru == null)
        {
            Debug.LogError("シーン内に Kuroe / Ruru が見つかりません。");
            return;
        }

        if (!TryGetSprings(kuroe, out SerializedObject kuroeObject, out SerializedProperty kuroeSprings) ||
            !TryGetSprings(ruru, out SerializedObject ruruObject, out SerializedProperty ruruSprings))
        {
            Debug.LogError("Vrm10Instance の Springs を読み取れませんでした。");
            return;
        }

        if (!EditorUtility.DisplayDialog("確認",
                "ルルと同じ名前のスプリング（耳・尻尾など）の Stiffness / Drag / Gravity / 半径 と Center を、\n" +
                "クロエへコピーします。Undo（Ctrl+Z）で戻せます。実行しますか？", "実行", "キャンセル"))
            return;

        Dictionary<string, SerializedProperty> ruruByName = new Dictionary<string, SerializedProperty>();
        for (int index = 0; index < ruruSprings.arraySize; index++)
        {
            SerializedProperty spring = ruruSprings.GetArrayElementAtIndex(index);
            ruruByName[Normalize(GetString(spring, "Name"))] = spring;
        }

        int copiedSprings = 0;
        List<string> unmatched = new List<string>();
        Undo.IncrementCurrentGroup();
        for (int index = 0; index < kuroeSprings.arraySize; index++)
        {
            SerializedProperty kuroeSpring = kuroeSprings.GetArrayElementAtIndex(index);
            string name = GetString(kuroeSpring, "Name");
            if (!ruruByName.TryGetValue(Normalize(name), out SerializedProperty ruruSpring))
            {
                unmatched.Add(name);
                continue;
            }

            CopyCenter(kuroe, kuroeSpring, ruruSpring);
            if (CopyJoints(kuroeSpring, ruruSpring)) copiedSprings++;
        }

        kuroeObject.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(kuroe.scene);
        Debug.Log($"スプリングをコピーしました: {copiedSprings} 件。ルルに同名がなく未変更: {unmatched.Count} 件 [{string.Join(", ", unmatched)}]");
        if (unmatched.Count > 0)
            Debug.Log("未変更のスプリングは、書き出し（メニュー: スプリング設定を書き出す）の結果を見て、対応を決めてください。");
    }

    private static void DumpCharacter(string objectName)
    {
        GameObject root = GameObject.Find(objectName);
        if (root == null)
        {
            Debug.LogError($"シーン内に {objectName} が見つかりません。");
            return;
        }

        if (!TryGetSprings(root, out _, out SerializedProperty springs))
        {
            Debug.LogError($"{objectName}: Vrm10Instance の Springs を読み取れませんでした。");
            return;
        }

        StringBuilder text = new StringBuilder();
        text.AppendLine($"# {objectName} springs={springs.arraySize}");
        for (int index = 0; index < springs.arraySize; index++)
        {
            SerializedProperty spring = springs.GetArrayElementAtIndex(index);
            SerializedProperty center = Child(spring, "Center");
            string centerName = center != null && center.objectReferenceValue != null
                ? center.objectReferenceValue.name
                : "(none)";
            SerializedProperty colliders = Child(spring, "ColliderGroups");
            int colliderCount = colliders != null && colliders.isArray ? colliders.arraySize : 0;
            text.AppendLine($"[{GetString(spring, "Name")}] center={centerName} colliderGroups={colliderCount}");

            SerializedProperty joints = Child(spring, "Joints");
            if (joints == null || !joints.isArray) continue;
            for (int jointIndex = 0; jointIndex < joints.arraySize; jointIndex++)
            {
                Component joint = joints.GetArrayElementAtIndex(jointIndex).objectReferenceValue as Component;
                if (joint == null) continue;
                SerializedObject jointObject = new SerializedObject(joint);
                text.AppendLine(
                    $"  {joint.name}: stiffness={Float(jointObject, "stiffnessforce")} " +
                    $"drag={Float(jointObject, "dragforce")} gravity={Float(jointObject, "gravitypower")} " +
                    $"radius={Float(jointObject, "jointradius")}");
            }
        }

        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", $"SpringDump_{objectName}.txt"));
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
        Debug.Log($"{objectName} のスプリング設定を書き出しました: {path}");
    }

    private static bool CopyJoints(SerializedProperty kuroeSpring, SerializedProperty ruruSpring)
    {
        SerializedProperty kuroeJoints = Child(kuroeSpring, "Joints");
        SerializedProperty ruruJoints = Child(ruruSpring, "Joints");
        if (kuroeJoints == null || ruruJoints == null || kuroeJoints.arraySize == 0 || ruruJoints.arraySize == 0)
            return false;

        int kuroeCount = kuroeJoints.arraySize;
        int ruruCount = ruruJoints.arraySize;
        for (int index = 0; index < kuroeCount; index++)
        {
            // ジョイント数が違う場合は、根元から先端までの相対位置で対応させる。
            int ruruIndex = kuroeCount == 1
                ? 0
                : Mathf.RoundToInt(index * (ruruCount - 1) / (float)(kuroeCount - 1));
            Component kuroeJoint = kuroeJoints.GetArrayElementAtIndex(index).objectReferenceValue as Component;
            Component ruruJoint = ruruJoints.GetArrayElementAtIndex(ruruIndex).objectReferenceValue as Component;
            if (kuroeJoint == null || ruruJoint == null) continue;

            Undo.RecordObject(kuroeJoint, "Copy spring joint settings");
            SerializedObject target = new SerializedObject(kuroeJoint);
            SerializedObject source = new SerializedObject(ruruJoint);
            foreach (string key in new[] { "stiffnessforce", "dragforce", "gravitypower", "jointradius" })
            {
                SerializedProperty from = FindByNormalizedName(source, key);
                SerializedProperty to = FindByNormalizedName(target, key);
                if (from == null || to == null)
                {
                    Debug.LogWarning($"ジョイントの項目 {key} が見つかりません。UniVRM のバージョンを確認してください。");
                    continue;
                }

                to.floatValue = from.floatValue;
            }

            SerializedProperty gravityFrom = FindByNormalizedName(source, "gravitydir");
            SerializedProperty gravityTo = FindByNormalizedName(target, "gravitydir");
            if (gravityFrom != null && gravityTo != null) gravityTo.vector3Value = gravityFrom.vector3Value;

            target.ApplyModifiedProperties();
            EditorUtility.SetDirty(kuroeJoint);
        }

        return true;
    }

    private static void CopyCenter(GameObject kuroeRoot, SerializedProperty kuroeSpring, SerializedProperty ruruSpring)
    {
        SerializedProperty from = Child(ruruSpring, "Center");
        SerializedProperty to = Child(kuroeSpring, "Center");
        if (from == null || to == null) return;

        if (from.objectReferenceValue == null)
        {
            to.objectReferenceValue = null;
            return;
        }

        Transform match = FindRecursive(kuroeRoot.transform, from.objectReferenceValue.name);
        if (match != null) to.objectReferenceValue = match;
    }

    private static bool TryGetSprings(GameObject root, out SerializedObject serializedObject, out SerializedProperty springs)
    {
        serializedObject = null;
        springs = null;
        foreach (MonoBehaviour behaviour in root.GetComponents<MonoBehaviour>())
        {
            if (behaviour == null || behaviour.GetType().Name != "Vrm10Instance") continue;
            serializedObject = new SerializedObject(behaviour);
            SerializedProperty iterator = serializedObject.GetIterator();
            while (iterator.Next(true))
            {
                if (iterator.isArray && Normalize(iterator.name) == "springs")
                {
                    springs = iterator.Copy();
                    return true;
                }
            }
        }

        return false;
    }

    private static SerializedProperty Child(SerializedProperty parent, string name)
    {
        SerializedProperty iterator = parent.Copy();
        SerializedProperty end = parent.GetEndProperty();
        bool enter = true;
        while (iterator.Next(enter) && !SerializedProperty.EqualContents(iterator, end))
        {
            enter = false;
            if (Normalize(iterator.name) == Normalize(name)) return iterator.Copy();
        }

        return null;
    }

    private static SerializedProperty FindByNormalizedName(SerializedObject target, string normalizedName)
    {
        SerializedProperty iterator = target.GetIterator();
        bool enter = true;
        while (iterator.Next(enter))
        {
            enter = false;
            if (Normalize(iterator.name) == normalizedName) return iterator.Copy();
        }

        return null;
    }

    private static string GetString(SerializedProperty parent, string name)
    {
        SerializedProperty child = Child(parent, name);
        return child != null ? child.stringValue : string.Empty;
    }

    private static string Float(SerializedObject target, string normalizedName)
    {
        SerializedProperty property = FindByNormalizedName(target, normalizedName);
        return property != null ? property.floatValue.ToString("0.###") : "?";
    }

    private static string Normalize(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        string lower = value.ToLowerInvariant();
        return lower.StartsWith("m_", StringComparison.Ordinal) ? lower.Substring(2) : lower;
    }

    private static Transform FindRecursive(Transform root, string name)
    {
        if (root.name == name) return root;
        for (int index = 0; index < root.childCount; index++)
        {
            Transform found = FindRecursive(root.GetChild(index), name);
            if (found != null) return found;
        }

        return null;
    }
}
