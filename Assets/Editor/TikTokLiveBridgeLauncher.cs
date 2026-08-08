#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

public sealed class TikTokLiveBridgeLauncher : EditorWindow
{
    private const string BridgeRelativePath = "Tools/TikTokLiveBridge";

    [MenuItem("AIVTuber/TikTok LIVE ブリッジ")]
    private static void Open()
    {
        GetWindow<TikTokLiveBridgeLauncher>("TikTok LIVE ブリッジ");
    }

    private void OnGUI()
    {
        string bridgeDirectory = GetBridgeDirectory();
        string configPath = Path.Combine(bridgeDirectory, "config.json");
        string pythonPath = Path.Combine(bridgeDirectory, ".venv", "Scripts", "python.exe");
        string launcherPath = Path.Combine(bridgeDirectory, "setup_and_start_bridge.bat");

        EditorGUILayout.LabelField("TikTok LIVE → Unity ブリッジ", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "このウィンドウから Python 仮想環境の作成、TikTokLive の導入、ブリッジ起動を行えます。Unity は再生状態にしてから配信を開始してください。",
            MessageType.Info);

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("ブリッジ", bridgeDirectory, EditorStyles.wordWrappedLabel);
        EditorGUILayout.LabelField("設定ファイル", File.Exists(configPath) ? "設定済み" : "未作成");
        EditorGUILayout.LabelField("Python 環境", File.Exists(pythonPath) ? "準備済み" : "未作成");

        EditorGUILayout.Space();
        if (!File.Exists(configPath))
        {
            if (GUILayout.Button("1. config.json を作成して開く"))
            {
                CreateAndOpenConfig(bridgeDirectory, configPath);
            }
        }

        using (new EditorGUI.DisabledScope(!File.Exists(configPath) || !File.Exists(launcherPath)))
        {
            if (GUILayout.Button("2. Python をセットアップしてブリッジを起動"))
            {
                StartBridge(bridgeDirectory, launcherPath);
            }
        }

        if (GUILayout.Button("ブリッジのフォルダーを開く"))
        {
            EditorUtility.RevealInFinder(bridgeDirectory);
        }

        EditorGUILayout.Space();
        EditorGUILayout.HelpBox(
            "初回は Python 3.10 (64-bit) が必要です。起動後に開くコンソールを閉じるか Ctrl+C を押すとブリッジを停止できます。",
            MessageType.None);
    }

    private static string GetBridgeDirectory()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", BridgeRelativePath));
    }

    private static void CreateAndOpenConfig(string bridgeDirectory, string configPath)
    {
        string templatePath = Path.Combine(bridgeDirectory, "config.example.json");
        if (!File.Exists(templatePath))
        {
            Debug.LogError($"TikTok LIVE ブリッジのテンプレートが見つかりません: {templatePath}");
            return;
        }

        File.Copy(templatePath, configPath, false);
        Process.Start(new ProcessStartInfo
        {
            FileName = "notepad.exe",
            Arguments = $"\"{configPath}\"",
            UseShellExecute = true
        });
    }

    private static void StartBridge(string bridgeDirectory, string launcherPath)
    {
        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/k \"\"{launcherPath}\"\"",
            WorkingDirectory = bridgeDirectory,
            UseShellExecute = true
        });
    }
}

[InitializeOnLoad]
public static class TikTokLiveBridgeAutoLauncher
{
    private static Process bridgeProcess;

    static TikTokLiveBridgeAutoLauncher()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.quitting += StopBridge;
        AssemblyReloadEvents.beforeAssemblyReload += StopBridge;
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            StartBridge();
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            StopBridge();
        }
    }

    private static void StartBridge()
    {
        if (bridgeProcess != null && !bridgeProcess.HasExited) return;

        string bridgeDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Tools/TikTokLiveBridge"));
        string configPath = Path.Combine(bridgeDirectory, "config.json");
        string launcherPath = Path.Combine(bridgeDirectory, "setup_and_start_bridge.bat");

        if (!File.Exists(configPath))
        {
            Debug.LogWarning("TikTok LIVE ブリッジを自動起動できません。Tools/TikTokLiveBridge/config.json を作成・設定してください。");
            return;
        }

        if (!File.Exists(launcherPath))
        {
            Debug.LogError($"TikTok LIVE ブリッジの起動ファイルが見つかりません: {launcherPath}");
            return;
        }

        ProcessStartInfo startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            // 仮想環境を準備してから tiktok_live_bridge.py を実行する。
            // /k と可視ウィンドウにより、Python未導入・TikTok接続エラーも確認できる。
            Arguments = $"/d /k call \"{launcherPath}\"",
            WorkingDirectory = bridgeDirectory,
            UseShellExecute = false,
            CreateNoWindow = false
        };

        bridgeProcess = Process.Start(startInfo);
        Debug.Log("TikTok LIVE ブリッジを自動起動しました。開いたコマンド画面で tiktok_live_bridge.py の接続状況を確認できます。");
    }

    private static void StopBridge()
    {
        if (bridgeProcess == null) return;

        try
        {
            if (!bridgeProcess.HasExited)
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "taskkill.exe",
                    Arguments = $"/PID {bridgeProcess.Id} /T /F",
                    UseShellExecute = false,
                    CreateNoWindow = true
                })?.WaitForExit(5000);
                Debug.Log("TikTok LIVE ブリッジを停止しました。");
            }
        }
        finally
        {
            bridgeProcess.Dispose();
            bridgeProcess = null;
        }
    }
}
#endif
