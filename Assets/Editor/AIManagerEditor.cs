using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(AIManager))]
public class AIManagerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        AIManager manager = (AIManager)target;
        string[] danceNames = manager.kuroeDanceStateNames;
        if (danceNames == null || danceNames.Length == 0) return;

        manager.timingTestDanceIndex = Mathf.Clamp(manager.timingTestDanceIndex, 0, danceNames.Length - 1);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("ダンス同期の手動プレビュー", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "テストモードをONにすると、待機中の自動ダンスは停止します。Play中はF9（変更可）でも選択曲を再生できます。\n" +
            "正の値はモーションを早め、負の値はモーション開始を遅らせます。", MessageType.Info);

        int characterIndex = manager.timingTestKuroe ? 0 : 1;
        characterIndex = EditorGUILayout.Popup("キャラクター", characterIndex, new[] { "クロエ", "ルル" });
        manager.timingTestKuroe = characterIndex == 0;
        manager.timingTestDanceIndex = EditorGUILayout.Popup("ダンス", manager.timingTestDanceIndex, danceNames);

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("選択したダンスとBGMを先頭から再生"))
            {
                manager.PreviewDanceSynchronization(manager.timingTestDanceIndex, manager.timingTestKuroe);
            }
        }

        if (!Application.isPlaying)
            EditorGUILayout.HelpBox("再生中だけプレビューできます。値の恒久保存は、停止後にInspectorで同じ値を入力して保存してください。", MessageType.None);
    }
}
