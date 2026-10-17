using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Irodori-TTS の保存音声（雑談の台詞を合成して保存したもの）を扱うメニュー。
/// 配信前に Play して「事前に作成」しておくと、配信中は保存した音声を再生するだけになり GPU を使わない。
/// 当日の記念日台本は、読み込まれたときにエディターの Play 中なら自動で作成される（AIManager の Auto Pregenerate Trend Audio）。
/// 今の台本で使わず 7 日以上使っていない保存音声は自動で削除される（Irodori Disk Cache Keep Days）。
/// 保存先: Application.persistentDataPath/IrodoriVoiceCache（ビルド版と共有）
/// </summary>
public static class IrodoriVoiceCacheMenu
{
    private static string CacheDirectory => Path.Combine(Application.persistentDataPath, "IrodoriVoiceCache");

    [MenuItem("AIVTuber/音声/雑談音声を事前に作成（Play 中に実行）")]
    private static void Pregenerate()
    {
        AIManager manager = AIManager.Instance != null ? AIManager.Instance : Object.FindFirstObjectByType<AIManager>();
        if (!EditorApplication.isPlaying || manager == null)
        {
            EditorUtility.DisplayDialog("雑談音声の事前作成",
                "Play してから実行してください（Irodori-TTS サーバーで合成するため）。\n" +
                "進み具合は Console に表示されます。作成済みの台詞は飛ばすので、途中で止めても続きから再開できます。", "OK");
            return;
        }
        if (manager.IsPregeneratingIdleAudio)
        {
            EditorUtility.DisplayDialog("雑談音声の事前作成",
                "記念日台本の音声を自動で作成中です。終わってから、もう一度実行してください（作成済みの行は飛ばします）。", "OK");
            return;
        }
        manager.StartIdleAudioPregeneration();
    }

    [MenuItem("AIVTuber/音声/雑談音声の事前作成を中断")]
    private static void Stop()
    {
        AIManager manager = AIManager.Instance;
        if (manager != null) manager.StopIdleAudioPregeneration();
    }

    [MenuItem("AIVTuber/音声/保存した音声のフォルダを開く")]
    private static void Open()
    {
        Directory.CreateDirectory(CacheDirectory);
        EditorUtility.RevealInFinder(CacheDirectory);
    }

    [MenuItem("AIVTuber/音声/保存した音声をすべて削除")]
    private static void Clear()
    {
        if (!Directory.Exists(CacheDirectory)) return;
        string[] files = Directory.GetFiles(CacheDirectory, "*.wav");
        long bytes = 0;
        foreach (string file in files) bytes += new FileInfo(file).Length;
        if (!EditorUtility.DisplayDialog("保存した音声を削除",
                $"{files.Length} 個（{bytes / (1024f * 1024f):0} MB）の保存音声を削除します。\n声やモデルを変えたときに使います。",
                "削除する", "やめる"))
            return;
        foreach (string file in files) File.Delete(file);
    }
}
