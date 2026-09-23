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
/// Editor Play時に、雑学ネタ帳（記念日）由来の待機雑談生成をバックグラウンド開始します。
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
    private static double nextConsoleCleanupAt = EditorApplication.timeSinceStartup + 1800d;

    private static void CleanupNormalConsoleEntries()
    {
        if (EditorApplication.timeSinceStartup < nextConsoleCleanupAt) return;
        nextConsoleCleanupAt = EditorApplication.timeSinceStartup + 1800d;
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        // Unity exposes no public Console clear API. Fail closed if internals change.
        // Never clear a Console containing warnings or errors.
        try
        {
            var type = typeof(EditorApplication).Assembly.GetType("UnityEditor.LogEntries");
            var flags = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var counts = type?.GetMethod("GetCountsByType", flags);
            var clear = type?.GetMethod("Clear", flags);
            if (counts == null || clear == null) return;
            object[] values = { 0, 0, 0 };
            counts.Invoke(null, values);
            if ((int)values[0] == 0 && (int)values[1] == 0 && (int)values[2] >= 200)
                clear.Invoke(null, null);
        }
        catch (Exception) { /* Keep all logs if the Console API is unavailable. */ }
    }

    static TrendIdleScriptGeneratorLauncher()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.update += CheckForDateChange;
        EditorApplication.update += CleanupNormalConsoleEntries;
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

    [MenuItem("AIVTuber/記念日雑談/設定ファイルを作成")]
    private static void CreateConfig()
    {
        string directory = GetGeneratorDirectory();
        string configPath = Path.Combine(directory, "config.json");
        string examplePath = Path.Combine(directory, "config.example.json");
        if (File.Exists(configPath))
        {
            Debug.Log("記念日雑談の config.json はすでにあります: " + configPath);
            EditorUtility.RevealInFinder(configPath);
            return;
        }

        if (!File.Exists(examplePath))
        {
            Debug.LogError("記念日雑談の設定テンプレートがありません: " + examplePath);
            return;
        }

        File.Copy(examplePath, configPath);
        Debug.Log("記念日雑談の config.json を作成しました。雑学ネタ帳から取得し、Gemini無料枠で台本化します: " + configPath);
        EditorUtility.RevealInFinder(configPath);
    }

    [MenuItem("AIVTuber/記念日雑談/今すぐ生成")]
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
        bool hasCompleteCurrentCache = TrendIdleScriptCacheUtility.IsGenerationSettledForCurrentJstDate(cachePath);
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

        // Gemini無料枠の一時的な混雑や設定不足では、一定間隔で再試行する。
        nextGeneratorRetryAt = EditorApplication.timeSinceStartup + GeneratorRetryIntervalSeconds;

        string generatorDirectory = GetGeneratorDirectory();
        string scriptPath = Path.Combine(generatorDirectory, "trend_idle_script_generator.py");
        string configPath = Path.Combine(generatorDirectory, "config.json");
        string pythonPath = Path.Combine(
            Path.GetFullPath(Path.Combine(Application.dataPath, "..")),
            "Tools", "TikTokLiveBridge", ".venv", "Scripts", "python.exe");
        if (!File.Exists(pythonPath) || !File.Exists(scriptPath) || !File.Exists(configPath))
        {
Debug.LogWarning("日常雑談雑談は未設定のため、既存台本を使用します。AIVTuber > 日常雑談雑談 > 設定ファイルを作成 を実行してください。");
            return;
        }

        string cachePath = Path.Combine(Application.persistentDataPath, CacheFileName);
        string statusPath = Path.Combine(Application.persistentDataPath, StatusFileName);
        if (TrendIdleScriptCacheUtility.IsGenerationSettledForCurrentJstDate(cachePath))
        {
            generatorTargetJstDate = targetJstDate;
            nextGeneratorRetryAt = double.PositiveInfinity;
            Debug.Log("当日の日常雑談台本キャッシュを再利用します。");
            return;
        }

        if (!TryGetGeminiSettings(configPath, out string geminiApiKey, out string geminiModel))
        {
            Debug.LogWarning("日常雑談はGemini無料枠のAPIキーを取得できないため、既存台本を使用します。AIManager または config.json の Gemini API Key を確認してください。");
            return;
        }

        try
        {
            // 日付が変わっても前回の生成台本キャッシュは削除せず維持する。
            // 新しい台本が生成完了した時点でPython側がアトミックに差し替える。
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
            // 日次台本専用のGeminiキーだけをPythonへ渡す。通常チャット、
            // ギフト、視聴者履歴、RAG情報はこのプロセスへ渡さない。
            startInfo.EnvironmentVariables["GEMINI_IDLE_TREND_API_KEY"] = geminiApiKey;
            startInfo.EnvironmentVariables["GEMINI_IDLE_TREND_MODEL"] = geminiModel;
            generatorProcess = Process.Start(startInfo);
            Debug.Log("📰 日常雑談雑談の生成を開始しました。生成完了までは既存台本を使用します。");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("日常雑談雑談を開始できませんでした。既存台本を使用します: " + exception.Message);
        }
    }

    private static string GetGeneratorDirectory()
    {
        return Path.GetFullPath(Path.Combine(Application.dataPath, "..", GeneratorRelativePath));
    }

    [Serializable]
    private sealed class GeneratorConfig
    {
        public string geminiApiKey;
        public string geminiModel;
    }

    private static bool TryGetGeminiSettings(string configPath, out string apiKey, out string model)
    {
        apiKey = (Environment.GetEnvironmentVariable("GEMINI_API_KEY") ??
                  Environment.GetEnvironmentVariable("GOOGLE_API_KEY") ?? string.Empty).Trim();
        model = "gemini-3.8-flash";
        AIManager manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager != null)
        {
            string managerKey = (manager.geminiApiKey ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(managerKey)) apiKey = managerKey;
            model = manager.GeminiOfflineModel;
        }

        try
        {
            GeneratorConfig config = JsonUtility.FromJson<GeneratorConfig>(File.ReadAllText(configPath));
            if (config != null)
            {
                if (string.IsNullOrEmpty(apiKey)) apiKey = (config.geminiApiKey ?? string.Empty).Trim();
                if (manager == null && !string.IsNullOrWhiteSpace(config.geminiModel)) model = config.geminiModel.Trim();
            }
        }
        catch (Exception) { /* The Python process reports malformed config details. */ }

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
            Debug.LogError("日常雑談雑談ジェネレーターをパッケージできませんでした。");
            return;
        }

        try
        {
            CopyDirectory(sourceDirectory, Path.Combine(playerDirectory, GeneratorRelativePath));
            Debug.Log("日常雑談雑談ジェネレーターをプレイヤー横へ配置しました。");
        }
        catch (Exception exception)
        {
            Debug.LogError("日常雑談雑談ジェネレーターのパッケージに失敗しました: " + exception.Message);
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);
        foreach (string sourceFile in Directory.GetFiles(sourceDirectory))
        {
            string fileName = Path.GetFileName(sourceFile);
            if (fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase) ||
                fileName.IndexOf(".log.", StringComparison.OrdinalIgnoreCase) >= 0 ||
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
