#if !UNITY_EDITOR && UNITY_STANDALONE_WIN
using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Starts the current-X-trend idle script generator for a Windows player.
/// The generator writes only a validated JSON cache; AIManager keeps using
/// built-in scripts until that cache becomes available.
/// </summary>
public sealed class TrendIdleScriptGeneratorRuntimeLauncher : MonoBehaviour
{
    private const string ObjectName = "Trend Idle Script Generator Runtime Launcher";
    private const string CacheFileName = "aivtuber-trend-idle-scripts.json";
    private const string StatusFileName = "aivtuber-trend-idle-scripts.status.json";
    private const float DateCheckIntervalSeconds = 5f;
    private const float GeneratorRetryIntervalSeconds = 120f;
    private Process generatorProcess;
    private string activeJstDate = string.Empty;
    private string generatorTargetJstDate = string.Empty;
    private float nextDateCheckTime;
    private float nextGeneratorRetryTime;
    private bool hasFinishedInitialSetup;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<TrendIdleScriptGeneratorRuntimeLauncher>() != null) return;

        GameObject host = new GameObject(ObjectName);
        DontDestroyOnLoad(host);
        host.AddComponent<TrendIdleScriptGeneratorRuntimeLauncher>();
    }

    private System.Collections.IEnumerator Start()
    {
        // This component is created before the scene. Wait one frame so the
        // scene's AIManager has restored its serialized OpenAI settings.
        yield return null;
        activeJstDate = TrendIdleScriptCacheUtility.CurrentJstDate;
        hasFinishedInitialSetup = true;
        nextGeneratorRetryTime = Time.unscaledTime;
        StartGeneratorForDate(activeJstDate);
        nextDateCheckTime = Time.unscaledTime + DateCheckIntervalSeconds;
    }

    private void Update()
    {
        if (!hasFinishedInitialSetup) return;
        if (Time.unscaledTime < nextDateCheckTime) return;

        nextDateCheckTime = Time.unscaledTime + DateCheckIntervalSeconds;
        string currentJstDate = TrendIdleScriptCacheUtility.CurrentJstDate;
        if (string.Equals(activeJstDate, currentJstDate, StringComparison.Ordinal)) return;

        activeJstDate = currentJstDate;
        nextGeneratorRetryTime = Time.unscaledTime;
        StartGeneratorForDate(currentJstDate);

        return;
    }

    private void LateUpdate()
    {
        if (!hasFinishedInitialSetup) return;
        if (Time.unscaledTime < nextGeneratorRetryTime) return;

        string cachePath = Path.Combine(Application.persistentDataPath, CacheFileName);
        bool hasCompleteCurrentCache = TrendIdleScriptCacheUtility.IsCacheForCurrentJstDate(cachePath);
        bool generatorRunning = generatorProcess != null && !generatorProcess.HasExited;
        if (!hasCompleteCurrentCache && !generatorRunning)
            StartGeneratorForDate(activeJstDate);
    }

    private void StartGeneratorForDate(string targetJstDate)
    {
        if (generatorProcess != null && !generatorProcess.HasExited)
        {
            if (string.Equals(generatorTargetJstDate, targetJstDate, StringComparison.Ordinal)) return;
            StopGenerator();
        }

        // 設定不足や外部APIの一時失敗でも、毎フレームではなく一定間隔で再試行する。
        nextGeneratorRetryTime = Time.unscaledTime + GeneratorRetryIntervalSeconds;

        string playerDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string generatorDirectory = Path.Combine(playerDirectory, "Tools", "TrendIdleScriptGenerator");
        string scriptPath = Path.Combine(generatorDirectory, "trend_idle_script_generator.py");
        string configPath = Path.Combine(generatorDirectory, "config.json");
        // The project's TikTok bridge already owns the Python 3.10 venv and is
        // packaged with the player. The generator itself uses only stdlib.
        string pythonPath = Path.Combine(playerDirectory, "Tools", "TikTokLiveBridge", ".venv", "Scripts", "python.exe");

        if (!File.Exists(pythonPath) || !File.Exists(scriptPath) || !File.Exists(configPath))
        {
            Debug.LogWarning(
                "Xトレンド雑談ジェネレーターを起動しません。Tools/TrendIdleScriptGenerator/config.json と " +
                "Tools/TikTokLiveBridge/.venv/Scripts/python.exe を確認してください。既存台本を使用します。");
            return;
        }

        string cachePath = Path.Combine(Application.persistentDataPath, CacheFileName);
        string statusPath = Path.Combine(Application.persistentDataPath, StatusFileName);
        if (TrendIdleScriptCacheUtility.IsCacheForCurrentJstDate(cachePath))
        {
            generatorTargetJstDate = targetJstDate;
            nextGeneratorRetryTime = float.PositiveInfinity;
            Debug.Log("当日のXトレンド台本キャッシュを再利用します。");
            return;
        }

        if (!TryGetOpenAiSettings(out string openAiApiKey, out string openAiModel))
        {
            Debug.LogWarning("Xトレンド雑談はOpenAI設定を取得できないため、既存台本を使用します。AIManager の Open AI Api Key を確認してください。");
            return;
        }

        // キャッシュが当日分でない場合だけ、旧台本と進捗ファイルを消して再生成する。
        ClearOldGeneratedFiles(cachePath, statusPath);

        try
        {
            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                FileName = pythonPath,
                Arguments = $"\"{scriptPath}\" --config \"{configPath}\" --output \"{cachePath}\" --status \"{statusPath}\"",
                WorkingDirectory = generatorDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            // GPTのキーはビルド横のconfig.jsonへ複製せず、通常チャットと同じ
            // AIManager設定から、この生成プロセスだけに一時的に渡す。
            startInfo.EnvironmentVariables["OPENAI_API_KEY"] = openAiApiKey;
            startInfo.EnvironmentVariables["OPENAI_IDLE_TREND_MODEL"] = openAiModel;
            generatorProcess = Process.Start(startInfo);

            if (generatorProcess == null)
            {
                Debug.LogWarning("Xトレンド雑談ジェネレーターを開始できませんでした。既存台本を使用します。");
                return;
            }

            generatorTargetJstDate = targetJstDate;

            Debug.Log("📰 Xトレンド雑談ジェネレーターを開始しました。生成完了までは既存台本を使用します。");
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Xトレンド雑談ジェネレーターを開始できませんでした。既存台本を使用します: " + exception.Message);
        }
    }

    private static void ClearOldGeneratedFiles(string cachePath, string statusPath)
    {
        try
        {
            if (File.Exists(cachePath)) File.Delete(cachePath);
            if (File.Exists(statusPath)) File.Delete(statusPath);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("前回のXトレンド台本キャッシュを消去できませんでした: " + exception.Message);
        }
    }

    private static bool TryGetOpenAiSettings(out string apiKey, out string model)
    {
        apiKey = string.Empty;
        model = AIManager.DefaultOpenAiChatModel;
        AIManager manager = FindFirstObjectByType<AIManager>();
        if (manager == null) return false;

        apiKey = (manager.openAiApiKey ?? string.Empty).Trim();
        model = manager.OpenAiChatModel;
        return !string.IsNullOrEmpty(apiKey) && !string.IsNullOrEmpty(model);
    }

    private void OnApplicationQuit() => StopGenerator();
    private void OnDestroy() => StopGenerator();

    private void StopGenerator()
    {
        if (generatorProcess == null) return;
        try
        {
            if (!generatorProcess.HasExited) generatorProcess.Kill();
        }
        catch (InvalidOperationException)
        {
            // The generator has already terminated.
        }
        finally
        {
            generatorProcess.Dispose();
            generatorProcess = null;
        }
    }
}
#endif
