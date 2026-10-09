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

    // SpringDump の比較結果に基づく、ルル基準の値。
    // ルル: 全スプリングの Center は未設定（ワールド空間）。耳 stiffness 1.35 / drag 0.55 / gravity 0、
    // 尻尾 stiffness 0.5 / drag 0.35 / gravity 0.2。クロエは尻尾が stiffness 2.6〜1.2 と非常に硬く、
    // 耳・尻尾・髪の Center が head / hips のため、体や頭の動きによる慣性の揺れが打ち消されていた。
    private const float EarStiffness = 1.35f, EarDrag = 0.55f, EarGravity = 0f;
    private const float TailStiffness = 0.5f, TailDrag = 0.35f, TailGravity = 0.2f;

    [MenuItem("AIVTuber/揺れ/クロエの耳・尻尾・髪の揺れをルル基準にする")]
    public static void ApplyRuruStyleToKuroe()
    {
        GameObject kuroe = GameObject.Find(KuroeObjectName);
        if (kuroe == null)
        {
            Debug.LogError("シーン内に Kuroe が見つかりません。");
            return;
        }

        if (!TryGetSprings(kuroe, out SerializedObject kuroeObject, out SerializedProperty springs))
        {
            Debug.LogError("Vrm10Instance の Springs を読み取れませんでした。");
            return;
        }

        if (!EditorUtility.DisplayDialog("確認",
                "クロエの耳・尻尾・髪（lk* / st*）のスプリングを、ルル基準にします。\n" +
                "・Center を未設定（ルルと同じ）にする\n" +
                "・耳と尻尾の Stiffness / Drag / Gravity をルルの値にする\n" +
                "スカート系（cL* / cR*）と vialL は変更しません。Undo（Ctrl+Z）で戻せます。実行しますか？", "実行", "キャンセル"))
            return;

        int ears = 0, tails = 0, hairs = 0;
        Undo.IncrementCurrentGroup();
        for (int index = 0; index < springs.arraySize; index++)
        {
            SerializedProperty spring = springs.GetArrayElementAtIndex(index);
            string name = GetString(spring, "Name");
            string lower = name.ToLowerInvariant();
            bool isEar = lower.StartsWith("ear", StringComparison.Ordinal);
            bool isTail = lower == "tail";
            bool isHair = System.Text.RegularExpressions.Regex.IsMatch(lower, @"^(lk|st)\d+$");
            if (!isEar && !isTail && !isHair) continue;

            SerializedProperty center = Child(spring, "Center");
            if (center != null) center.objectReferenceValue = null;

            if (isHair) { hairs++; continue; }

            float stiffness = isEar ? EarStiffness : TailStiffness;
            float drag = isEar ? EarDrag : TailDrag;
            float gravity = isEar ? EarGravity : TailGravity;
            SerializedProperty joints = Child(spring, "Joints");
            if (joints == null || !joints.isArray) continue;
            for (int jointIndex = 0; jointIndex < joints.arraySize; jointIndex++)
            {
                Component joint = joints.GetArrayElementAtIndex(jointIndex).objectReferenceValue as Component;
                if (joint == null) continue;
                Undo.RecordObject(joint, "Apply Ruru-style spring settings");
                SerializedObject jointObject = new SerializedObject(joint);
                SetFloat(jointObject, "stiffnessforce", stiffness);
                SetFloat(jointObject, "dragforce", drag);
                SetFloat(jointObject, "gravitypower", gravity);
                jointObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(joint);
            }

            if (isEar) ears++; else tails++;
        }

        kuroeObject.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(kuroe.scene);
        Debug.Log($"クロエのスプリングをルル基準にしました: 耳 {ears} / 尻尾 {tails} / 髪（Centerのみ）{hairs}");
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

    private static void SetFloat(SerializedObject target, string normalizedName, float value)
    {
        SerializedProperty property = FindByNormalizedName(target, normalizedName);
        if (property == null)
        {
            Debug.LogWarning($"ジョイントの項目 {normalizedName} が見つかりません。UniVRM のバージョンを確認してください。");
            return;
        }

        property.floatValue = value;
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
}
