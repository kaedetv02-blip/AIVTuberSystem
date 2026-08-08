using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Downloads に渡された台本集を、ビルドにも含まれる Resources の台本として取り込む。
// 一度取り込まれた後は Assets 側のファイルが使われるため、実行時に Downloads は不要。
[InitializeOnLoad]
public static class IdleConversationScriptImporter
{
    private const string SourcePath = @"C:\Users\kaede\Downloads\b.txt";
    private const string TargetPath = "Assets/Resources/IdleConversations/16_additional_scripts.txt";

    static IdleConversationScriptImporter()
    {
        EditorApplication.delayCall += ImportFromSourceIfAvailable;
    }

    [MenuItem("AIVTuber/雑談台本/b.txt を追加・更新")]
    public static void ImportFromSourceIfAvailable()
    {
        if (!File.Exists(SourcePath))
        {
            Debug.LogWarning($"追加台本 b.txt が見つかりません: {SourcePath}");
            return;
        }

        string sourceText = File.ReadAllText(SourcePath, Encoding.UTF8);
        string targetDirectory = Path.GetDirectoryName(TargetPath);
        if (!Directory.Exists(targetDirectory)) Directory.CreateDirectory(targetDirectory);

        string currentText = File.Exists(TargetPath) ? File.ReadAllText(TargetPath, Encoding.UTF8) : string.Empty;
        if (currentText == sourceText)
        {
            IdleConversationLibrary.ResetCache();
            return;
        }

        File.WriteAllText(TargetPath, sourceText, new UTF8Encoding(false));
        AssetDatabase.ImportAsset(TargetPath, ImportAssetOptions.ForceUpdate);
        IdleConversationLibrary.ResetCache();
        Debug.Log("💬 b.txt の追加台本を取り込みました: 15種類");
    }
}
