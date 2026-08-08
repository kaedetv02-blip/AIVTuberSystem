#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Editor Play時に、Xトレンド由来の待機雑談生成をバックグラウンド開始します。
/// コマンド画面やメモ帳を自動では開きません。
/// </summary>
[InitializeOnLoad]
public static class TrendIdleScriptGeneratorLauncher
{
    private const string GeneratorRelativePath = "Tools/TrendIdleScriptGenerator";
    private const string CacheFileName = "aivtuber-trend-idle-scripts.json";
    private const string StatusFileName = "aivtuber-trend-idle-scripts.status.json";
    private const double DateCheckIntervalSeconds = 5d;
    private const double GeneratorRetryIntervalSeconds = 120d;
    private static Process generatorProcess;
    private static bool isInPlayMode;
    private static string activeJstDate = string.Empty;
    private static string generatorTargetJstDate = string.Empty;
    private static double nextDateCheckAt;
    private static double nextGeneratorRetryAt;

    static TrendIdleScriptGeneratorLauncher()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update += CheckForDateChange;
        EditorApplication.quitting += StopGenerator;
        AssemblyReloadEvents.beforeAssemblyReload += StopGenerator;
        // Play中のスクリプト再コンパイルでは beforeAssemblyReload が生成中の
        // Pythonを停止する。リロード後にEnteredPlayModeは再通知されないため、
        // 現在のPlay状態を明示的に復元して生成を再開する。
        EditorApplication.delayCall += ResumeAfterAssemblyReload;
    }

    private static void ResumeAfterAssemblyReload()
    {
        if (!EditorApplication.isPlaying) return;

        isInPlayMode = true;
        activeJstDate = TrendIdleScriptCacheUtility.CurrentJstDate;
        nextDateCheckAt = EditorApplication.timeSinceStartup + DateCheckIntervalSeconds;
        nextGeneratorRetryAt = EditorApplication.timeSinceStartup;
        StartGeneratorForDate(activeJstDate);
    }

    [MenuItem("AIVTuber/Xトレンド雑談/設定ファイルを作成")]
    private static void CreateConfig()
    {
        string directory = GetGeneratorDirectory();
        string configPath = Path.Combine(directory, "config.json");
        string examplePath = Path.Combine(directory, "config.example.json");
        if (File.Exists(configPath))
        {
            Debug.Log("Xトレンド雑談の config.json はすでにあります: " + configPath);
            EditorUtility.RevealInFinder(configPath);
            return;
        }

        if (!File.Exists(examplePath))
        {
            Debug.LogError("Xトレンド雑談の設定テンプレートがありません: " + examplePath);
            return;
        }

        File.Copy(examplePath, configPath);
        Debug.Log("Xトレンド雑談の config.json を作成しました。Gemini のAPIキーを入力してください。GPTのキーとモデルはAIManagerの設定を使用します: " + configPath);
        EditorUtility.RevealInFinder(configPath);
    }

    [MenuItem("AIVTuber/Xトレンド雑談/今すぐ生成")]
    private static void GenerateNow()
    {
        StartGeneratorForDate(TrendIdleScriptCacheUtility.CurrentJstDate);
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode)
        {
            isInPlayMode = true;
            activeJstDate = TrendIdleScriptCacheUtility.CurrentJstDate;
            nextDateCheckAt = EditorApplication.timeSinceStartup + DateCheckIntervalSeconds;
            nextGeneratorRetryAt = EditorApplication.timeSinceStartup;
            StartGeneratorForDate(activeJstDate);
        }
        else if (state == PlayModeStateChange.ExitingPlayMode)
        {
            isInPlayMode = false;
            StopGenerator();
        }
    }

    private static void CheckForDateChange()
    {
        if (!isInPlayMode || EditorApplication.timeSinceStartup < nextDateCheckAt) return;

        nextDateCheckAt = EditorApplication.timeSinceStartup + DateCheckIntervalSeconds;
        string currentJstDate = TrendIdleScriptCacheUtility.CurrentJstDate;
        if (!string.Equals(activeJstDate, currentJstDate, StringComparison.Ordinal))
        {
            activeJstDate = currentJstDate;
            nextGeneratorRetryAt = EditorApplication.timeSinceStartup;
            StartGeneratorForDate(currentJstDate);
            return;
        }

        if (EditorApplication.timeSinceStartup < nextGeneratorRetryAt) return;

        string cachePath = Path.Combine(Application.persistentDataPath, CacheFileName);
        bool hasCompleteCurrentCache = TrendIdleScriptCacheUtility.IsCacheForCurrentJstDate(cachePath);
        bool generatorRunning = generatorProcess != null && !generatorProcess.HasExited;
        if (!hasCompleteCurrentCache && !generatorRunning)
            StartGeneratorForDate(activeJstDate);
    }

    private static void StartGeneratorForDate(string targetJstDate)
    {
        if (generatorProcess != null && !generatorProcess.HasExited)
        {
            if (string.Equals(generatorTargetJstDate, targetJstDate, StringComparison.Ordinal)) return;
            StopGenerator();
        }

        // Gemini/OpenAIの一時的な混雑や設定不足では、一定間隔で再試行する。
        nextGeneratorRetryAt = EditorApplication.timeSinceStartup + GeneratorRetryIntervalSeconds;

        string generatorDirectory = GetGeneratorDirectory();
        string scriptPath = Path.Combine(generatorDirectory, "trend_idle_script_generator.py");
        string configPath = Path.Combine(generatorDirectory, "config.json");
        string pythonPath = Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
            "Tools", "TikTokLiveBridge", ".venv", "Scripts", "python.exe");
        if (!File.Exists(pythonPath) || !File.Exists(scriptPath) || !File.Exists(configPath))
        {
            Debug.LogWarning("Xトレンド雑談は未設定のため、既存台本を使用します。AIVTuber > Xトレンド雑談 > 設定ファイルを作成 を実行してください。");
            return;
        }

        string cachePath = Path.Combine(Application.persistentDataPath, CacheFileName);
        string statusPath = Path.Combine(Application.persistentDataPath, StatusFileName);
        if (TrendIdleScriptCacheUtility.IsCacheForCurrentJstDate(cachePath))
        {
            generatorTargetJstDate = targetJstDate;
            nextGeneratorRetryAt = double.PositiveInfinity;
            Debug.Log("当日のXトレンド台本キャッシュを再利用します。");
            return;
        }

        if (!TryGetOpenAiSettings(out string openAiApiKey, out string openAiModel))
        {
            Debug.LogWarning("Xトレンド雑談はOpenAI設定を取得できないため、既存台本を使用します。AIManager の Open AI Api Key を確認してください。");
            return;
        }

        try
        {
            // 古い日付・壊れたキャッシュだけを消す。正常な当日キャッシュは上で再利用する。
            if (File.Exists(cachePath)) File.Delete(cachePath);
            if (File.Exists(statusPath)) File.Delete(statusPath);
            generatorTargetJstDate = targetJstDate;
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = pythonPath,
                Arguments = $"\"{scriptPath}\" --config \"{configPath}\" --output \"{cachePath}\" --status \"{statusPath}\"",
                WorkingDirectory = generatorDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            // config.json にOpenAIキーを保存せず、通常チャットと同じ設定を
            // この一度だけ起動するPythonプロセスへ渡す。
            startInfo.EnvironmentVariables["OPENAI_API_KEY"] = openAiApiKey;
            startInfo.EnvironmentVariables["OPENAI_IDLE_TREND_MODEL"] = openAiModel;
            generatorProcess = Process.Start(startInfo);
            Debug.Log("📰 Xトレンド雑談の生成を開始しました。生成完了までは既存台本を使用します。");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Xトレンド雑談を開始できませんでした。既存台本を使用します: " + exception.Message);
        }
    }

    private static string GetGeneratorDirectory()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", GeneratorRelativePath));
    }

    private static bool TryGetOpenAiSettings(out string apiKey, out string model)
    {
        apiKey = string.Empty;
        model = AIManager.DefaultOpenAiChatModel;
        AIManager manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager == null) return false;

        apiKey = (manager.openAiApiKey ?? string.Empty).Trim();
        model = manager.OpenAiChatModel;
        return !string.IsNullOrEmpty(apiKey) && !string.IsNullOrEmpty(model);
    }

    private static void StopGenerator()
    {
        if (generatorProcess == null) return;
        try
        {
            if (!generatorProcess.HasExited) generatorProcess.Kill();
        }
        catch (InvalidOperationException)
        {
            // Already stopped.
        }
        finally
        {
            generatorProcess.Dispose();
            generatorProcess = null;
        }
    }
}

/// <summary>
/// Packages the generator beside a Windows player. config.json is also copied
/// when present so the local player can run autonomously; do not distribute a
/// build that contains API keys.
/// </summary>
public sealed class TrendIdleScriptGeneratorBuildPackager : IPostprocessBuildWithReport
{
    private const string GeneratorRelativePath = "Tools/TrendIdleScriptGenerator";

    public int callbackOrder => 1001;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows &&
            report.summary.platform != BuildTarget.StandaloneWindows64)
        {
            return;
        }

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string sourceDirectory = Path.Combine(projectRoot, GeneratorRelativePath);
        string playerDirectory = Path.GetDirectoryName(report.summary.outputPath);
        if (string.IsNullOrEmpty(playerDirectory) || !Directory.Exists(sourceDirectory))
        {
            Debug.LogError("Xトレンド雑談ジェネレーターをパッケージできませんでした。");
            return;
        }

        try
        {
            CopyDirectory(sourceDirectory, Path.Combine(playerDirectory, GeneratorRelativePath));
            Debug.Log("Xトレンド雑談ジェネレーターをプレイヤー横へ配置しました。");
        }
        catch (Exception exception)
        {
            Debug.LogError("Xトレンド雑談ジェネレーターのパッケージに失敗しました: " + exception.Message);
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (string sourceFile in Directory.GetFiles(sourceDirectory))
        {
            string fileName = Path.GetFileName(sourceFile);
            if (fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ||
                fileName.EndsWith(".pyc", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            File.Copy(sourceFile, Path.Combine(destinationDirectory, fileName), true);
        }

        foreach (string sourceSubdirectory in Directory.GetDirectories(sourceDirectory))
        {
            if (Path.GetFileName(sourceSubdirectory).Equals("__pycache__", StringComparison.OrdinalIgnoreCase)) continue;
            CopyDirectory(sourceSubdirectory, Path.Combine(destinationDirectory, Path.GetFileName(sourceSubdirectory)));
        }
    }
}
#endif
