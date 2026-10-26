#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Voice Box (VOICEVOX) の接続状態を監視・確認するエディタ拡張。
/// </summary>
[InitializeOnLoad]
public static class VoicevoxConnectionChecker
{
    private const string VoicevoxVersionUrl = "http://127.0.0.1:50021/version";

    static VoicevoxConnectionChecker()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            CheckVoicevoxConnectionAsync();
        }
    }

    private static void CheckVoicevoxConnectionAsync()
    {
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(VoicevoxVersionUrl);
                request.Timeout = 1500;
                request.Method = "GET";
                using (var response = (System.Net.HttpWebResponse)request.GetResponse())
                {
                    if (response.StatusCode == System.Net.HttpStatusCode.OK)
                    {
                        // 接続成功
                        return;
                    }
                }
            }
            catch (Exception)
            {
                // 接続失敗
                EditorApplication.delayCall += () =>
                {
                    if (EditorApplication.isPlaying)
                    {
                        Debug.LogWarning("[Voice Box] VOICEVOX (http://127.0.0.1:50021) に接続できませんでした。音声合成を行うには VOICEVOX を起動してください。");
                    }
                };
            }
        });
    }

    [MenuItem("AIVTuber/音声/Voice Box 接続テスト")]
    private static void TestConnection()
    {
        System.Threading.Tasks.Task.Run(() =>
        {
            try
            {
                var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create(VoicevoxVersionUrl);
                request.Timeout = 2000;
                request.Method = "GET";
                using (var response = (System.Net.HttpWebResponse)request.GetResponse())
                using (var reader = new System.IO.StreamReader(response.GetResponseStream()))
                {
                    string version = reader.ReadToEnd().Trim();
                    EditorApplication.delayCall += () =>
                    {
                        EditorUtility.DisplayDialog("Voice Box 接続テスト",
                            $"VOICEVOX への接続に成功しました！\nバージョン: {version}\nURL: {VoicevoxVersionUrl}", "OK");
                    };
                }
            }
            catch (Exception ex)
            {
                EditorApplication.delayCall += () =>
                {
                    EditorUtility.DisplayDialog("Voice Box 接続テスト",
                        $"VOICEVOX に接続できませんでした。\nURL: {VoicevoxVersionUrl}\n\nエラー: {ex.Message}\nVOICEVOX が起動しているか確認してください。", "OK");
                };
            }
        });
    }
}
#endif
