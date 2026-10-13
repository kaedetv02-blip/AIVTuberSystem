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

    // 調整用の値。Unity で見た目を確認しながら、ここを書き換えて再実行してください（何度実行しても同じ結果になります）。
    // ルルの値は 耳: 1.35/0.55/0（3ジョイント）、尻尾: 0.5/0.35/0.2（6ジョイント）、髪: 0.4〜0.55/0.35〜0.4/0.12〜0.25。
    // ただしクロエは尻尾が13ジョイント（1本あたりの長さがルルの約半分）で、耳は実質1区間のため、
    // ルルの値をそのまま使うと尻尾は揺れすぎ、耳は揺れ不足になる。そのため長さと本数に合わせて補正している。
    private const float EarStiffness = 0.5f, EarDrag = 0.4f, EarGravity = 0.05f;
    // 尻尾は根元から先端へ向けて直線的に stiffness を下げる。0.5 だと揺れすぎ、1.4→0.8 だと揺れないため、その中間。
    private const float TailStiffnessRoot = 0.95f, TailStiffnessTip = 0.65f, TailDrag = 0.375f, TailGravity = 0.15f;
    private const float BangStiffnessRoot = 0.3f, BangStiffnessTip = 0.2f, BangDrag = 0.3f; // 2026-10-13 16:55: 前髪（24本）。2.5/1.8 では頂点が中央値 3mm しか動かず揺れが見えなかったため下げた（中央値 15mm）
    private const float HairStiffnessRoot = 3.0f, HairStiffnessTip = 2.0f, HairDrag = 0.7f, HairGravity = 0.05f; // 2026-10-13 15:50: ジョイントを髪の長さに均等配置したうえで、揺れすぎ対策（先端のずれ 平均 92mm → 21mm）。旧 0.08/0.12/0.12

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
                "クロエの耳・尻尾・髪（lk* / st*）のスプリングを調整します。\n" +
                "・Center を未設定（ルルと同じ）にする\n" +
                "・耳・尻尾・髪の Stiffness / Drag / Gravity を、スクリプト冒頭の値にする\n" +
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

            SerializedProperty joints = Child(spring, "Joints");
            if (joints == null || !joints.isArray) continue;
            int count = joints.arraySize;
            for (int jointIndex = 0; jointIndex < count; jointIndex++)
            {
                Component joint = joints.GetArrayElementAtIndex(jointIndex).objectReferenceValue as Component;
                if (joint == null) continue;

                float stiffness, drag, gravity;
                if (isEar) { stiffness = EarStiffness; drag = EarDrag; gravity = EarGravity; }
                else if (isTail)
                {
                    float t = count > 1 ? jointIndex / (float)(count - 1) : 0f;
                    stiffness = Mathf.Lerp(TailStiffnessRoot, TailStiffnessTip, t);
                    drag = TailDrag;
                    gravity = TailGravity;
                }
                else
                {
                    float t = count > 2 ? Mathf.Min(1f, jointIndex / (float)(count - 2)) : 0f;
                    bool isBang = System.Text.RegularExpressions.Regex.IsMatch(lower, @"^(lk(00|12|14|16|19|29|32|35|40|49)|st(01|04|05|06|07|08|12|14|15|18|22|26|27|29))$");
                    stiffness = isBang ? Mathf.Lerp(BangStiffnessRoot, BangStiffnessTip, t) : Mathf.Lerp(HairStiffnessRoot, HairStiffnessTip, t);
                    drag = isBang ? BangDrag : HairDrag;
                    gravity = HairGravity;
                }

                Undo.RecordObject(joint, "Apply Ruru-style spring settings");
                SerializedObject jointObject = new SerializedObject(joint);
                SetFloat(jointObject, "stiffnessforce", stiffness);
                SetFloat(jointObject, "dragforce", drag);
                SetFloat(jointObject, "gravitypower", gravity);
                jointObject.ApplyModifiedProperties();
                EditorUtility.SetDirty(joint);
            }

            if (isEar) ears++; else if (isTail) tails++; else hairs++;
        }

        kuroeObject.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(kuroe.scene);
        Debug.Log($"クロエのスプリングを調整しました: 耳 {ears} / 尻尾 {tails} / 髪 {hairs}");
    }

    [MenuItem("AIVTuber/揺れ/【実験】クロエの髪のコライダーグループを外す")]
    public static void ClearHairColliderGroups()
    {
        GameObject kuroe = GameObject.Find(KuroeObjectName);
        if (kuroe == null || !TryGetSprings(kuroe, out SerializedObject kuroeObject, out SerializedProperty springs))
        {
            Debug.LogError("クロエのスプリングを読み取れませんでした。");
            return;
        }

        if (!EditorUtility.DisplayDialog("確認",
                "髪（lk* / st*）のコライダーグループを外します。髪が体や頭に当たって止まっていないかの確認用です。\n" +
                "Undo（Ctrl+Z）で戻せます。実行しますか？", "実行", "キャンセル"))
            return;

        Undo.RecordObject(kuroeObject.targetObject, "Clear hair collider groups");
        int cleared = 0;
        for (int index = 0; index < springs.arraySize; index++)
        {
            SerializedProperty spring = springs.GetArrayElementAtIndex(index);
            if (!System.Text.RegularExpressions.Regex.IsMatch(GetString(spring, "Name").ToLowerInvariant(), @"^(lk|st)\d+$"))
                continue;
            SerializedProperty colliders = Child(spring, "ColliderGroups");
            if (colliders == null || !colliders.isArray) continue;
            colliders.arraySize = 0;
            cleared++;
        }

        kuroeObject.ApplyModifiedProperties();
        EditorSceneManager.MarkSceneDirty(kuroe.scene);
        Debug.Log($"髪のコライダーグループを外しました: {cleared} 件");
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
