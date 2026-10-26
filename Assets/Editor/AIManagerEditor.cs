using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(AIManager))]
public class AIManagerEditor : Editor
{
    // 自由入力のテストチャット（入力内容は Unity を閉じるまで残る）
    private const string TestUserNameKey = "AIManagerEditor.TestUserName";
    private const string TestMessageKey = "AIManagerEditor.TestMessage";
    private static readonly string[][] LanguagePresets =
    {
        new[] { "日本語", "テスト視聴者", "二人とも今日もかわいいね！" },
        new[] { "英語", "mike_92", "Hi! What are you two talking about?" },
        new[] { "韓国語", "민지", "안녕하세요! 둘 다 너무 귀여워요" },
        new[] { "中国語", "小雨", "你们好！今天在聊什么呀？" },
        new[] { "スペイン語", "carlos_mx", "¡Hola! ¿De qué están hablando?" },
        new[] { "タイ語", "น้องมิว", "สวัสดีค่ะ น่ารักมากเลย" },
    };

    private void DrawCustomChatSender(AIManager manager)
    {
        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("テストチャット（自由入力）", EditorStyles.miniBoldLabel);
        string userName = SessionState.GetString(TestUserNameKey, "テスト視聴者");
        string message = SessionState.GetString(TestMessageKey, "");

        userName = EditorGUILayout.TextField("ユーザー名", userName);
        EditorGUILayout.LabelField("コメント");
        message = EditorGUILayout.TextArea(message, GUILayout.MinHeight(40));

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("例文", GUILayout.Width(40));
        foreach (string[] preset in LanguagePresets)
        {
            if (GUILayout.Button(preset[0], EditorStyles.miniButton))
            {
                userName = preset[1];
                message = preset[2];
                GUI.FocusControl(null);
            }
        }
        EditorGUILayout.EndHorizontal();

        SessionState.SetString(TestUserNameKey, userName);
        SessionState.SetString(TestMessageKey, message);

        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(message)))
        {
            if (GUILayout.Button("このコメントを送る"))
                manager.EnqueueChat(userName, message, "inspector-test:" + userName);
        }
        if (GUILayout.Button("この名前でクロエにギフト"))
            manager.EnqueueAction("Kuroe_Gift", userName, "", 1, 1);
        if (GUILayout.Button("この名前でルルにギフト"))
            manager.EnqueueAction("Ruru_Gift", userName, "", 1, 1);
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.Space(4);
    }

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        AIManager manager = (AIManager)target;
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("配信機能テスト", EditorStyles.boldLabel);

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("機能紹介を再生"))
                manager.PreviewFeatureIntroduction();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("クロエ ギフト"))
                manager.EnqueueAction("Kuroe_Gift", "テスト視聴者");
            if (GUILayout.Button("ルル ギフト"))
                manager.EnqueueAction("Ruru_Gift", "テスト視聴者");
            if (GUILayout.Button("二人 ギフト"))
                manager.EnqueueAction("Both_Gift", "テスト視聴者");
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("通常チャット"))
                manager.EnqueueChat("テスト視聴者", "今日の配信について教えて！");
            if (GUILayout.Button("ルル宛チャット"))
                manager.EnqueueChat("テスト視聴者", "ルルちゃん、今日の調子はどう？");
            if (GUILayout.Button("否定的チャット"))
                manager.EnqueueChat("テスト視聴者", "今日の配信はあまり面白くないよ");
            EditorGUILayout.EndHorizontal();

            DrawCustomChatSender(manager);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("喜び表情")) manager.PreviewFaceExpression("Joy");
            if (GUILayout.Button("楽しい表情")) manager.PreviewFaceExpression("Fun");
            if (GUILayout.Button("悲しい表情")) manager.PreviewFaceExpression("Sorrow");
            EditorGUILayout.EndHorizontal();
        }

        if (!Application.isPlaying)
            EditorGUILayout.HelpBox("Play中にテストボタンを使用できます。", MessageType.None);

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
