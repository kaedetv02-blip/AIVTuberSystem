using UnityEditor;
using UnityEngine;

/// <summary>
/// Live Inspector controls for Ruru's phone-and-drink hand props.
/// Adjustments are written to the pose asset and applied immediately in Play Mode.
/// </summary>
[CustomEditor(typeof(RuruPhoneDrinkAfk))]
public sealed class RuruPhoneDrinkAfkPoseEditor : Editor
{
    private static readonly string[] PoseProperties =
    {
        "phoneRootLocalPosition", "phoneRootLocalEulerAngles", "phoneRootLocalScale",
        "phoneMeshLocalPosition", "phoneMeshLocalEulerAngles", "phoneMeshLocalScale",
        "drinkRootLocalPosition", "drinkRootLocalEulerAngles", "drinkRootLocalScale"
    };

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        RuruPhoneDrinkAfk afk = (RuruPhoneDrinkAfk)target;
        EditorGUILayout.Space(12f);
        EditorGUILayout.LabelField("Hand Prop Position Tuning", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Play Mode中にプレビューを開始すると、AFKポーズでスマホとエナドリを固定表示します。\n" +
            "下の値を変えると、その場で手元の表示へ反映されます。", MessageType.Info);

        if (!Application.isPlaying)
        {
            EditorGUILayout.HelpBox("位置調整はPlay Mode中に行ってください。", MessageType.None);
            return;
        }

        if (afk.persistentPoseSettings == null)
        {
            EditorGUILayout.HelpBox("Pose Settings が未設定です。Ruru AFKのインストールを実行してください。", MessageType.Warning);
            return;
        }

        if (!afk.IsPoseAdjustmentPreview)
        {
            if (GUILayout.Button("Start AFK Pose Preview"))
                afk.BeginPoseAdjustmentPreview();
            return;
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Apply Values")) afk.ApplyPoseSettingsNow();
            if (GUILayout.Button("Finish Preview")) afk.EndPoseAdjustmentPreview();
        }

        SerializedObject settings = new SerializedObject(afk.persistentPoseSettings);
        settings.Update();
        EditorGUI.BeginChangeCheck();

        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Phone (Left Hand)", EditorStyles.boldLabel);
        DrawProperties(settings, 0, 6);
        EditorGUILayout.Space(4f);
        EditorGUILayout.LabelField("Energy Drink (Right Hand)", EditorStyles.boldLabel);
        DrawProperties(settings, 6, 3);

        if (EditorGUI.EndChangeCheck())
        {
            settings.ApplyModifiedProperties();
            EditorUtility.SetDirty(afk.persistentPoseSettings);
            AssetDatabase.SaveAssets();
            afk.ApplyPoseSettingsNow();
        }
    }

    private static void DrawProperties(SerializedObject settings, int start, int count)
    {
        for (int index = start; index < start + count; index++)
        {
            SerializedProperty property = settings.FindProperty(PoseProperties[index]);
            if (property != null) EditorGUILayout.PropertyField(property);
        }
    }
}
