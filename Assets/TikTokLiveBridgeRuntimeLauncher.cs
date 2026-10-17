#if !UNITY_EDITOR && UNITY_STANDALONE_WIN
using System;
using System.Diagnostics;
using System.IO;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Starts the packaged TikTok bridge from a Windows standalone player.
/// Editor play mode has its own launcher under Assets/Editor.
/// </summary>
public sealed class TikTokLiveBridgeRuntimeLauncher : MonoBehaviour
{
    private const string ObjectName = "TikTok Live Bridge Runtime Launcher";
    private Process bridgeProcess;
    private Process ttsStartupProcess;
    private float nextRestartTime;
    private float nextTtsHealthCheck;
    // 生存確認は別スレッドで行い、3回続けて応答が無いときだけ起動し直す。
    // 合成中のサーバーは応答が遅れることがあり、0.5秒・1回の失敗で起動すると
    // 2台目のサーバーがモデルを読み込んで GPU を奪い合い、音声が止まってしまう。
    private System.Threading.Tasks.Task<bool> ttsHealthTask;
    private int ttsHealthFailures;
    private const int TtsHealthTimeoutMilliseconds = 2000;
    private const int TtsHealthFailuresBeforeRestart = 3;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Create()
    {
        if (FindFirstObjectByType<TikTokLiveBridgeRuntimeLauncher>() != null)
        {
            return;
        }

        GameObject host = new GameObject(ObjectName);
        DontDestroyOnLoad(host);
        host.AddComponent<TikTokLiveBridgeRuntimeLauncher>();
    }

    private void Start()
    {
        EnsureIrodoriTtsRunning();
        StartBridge();
    }

    private void Update()
    {
        if (bridgeProcess != null && !bridgeProcess.HasExited) return;
        if (Time.unscaledTime < nextRestartTime) return;
        nextRestartTime = Time.unscaledTime + 5f;
        StartBridge();
    }

    private void LateUpdate()
    {
        if (ttsHealthTask != null)
        {
            if (!ttsHealthTask.IsCompleted) return;
            bool healthy = !ttsHealthTask.IsFaulted && ttsHealthTask.Result;
            ttsHealthTask = null;
            if (healthy)
            {
                ttsHealthFailures = 0;
            }
            else if (++ttsHealthFailures >= TtsHealthFailuresBeforeRestart)
            {
                ttsHealthFailures = 0;
                StartIrodoriTts();
            }
            return;
        }

        if (Time.unscaledTime < nextTtsHealthCheck) return;
        nextTtsHealthCheck = Time.unscaledTime + 5f;
        ttsHealthTask = System.Threading.Tasks.Task.Run(() => IsIrodoriHealthy());
    }

    private void EnsureIrodoriTtsRunning()
    {
        if (IsIrodoriHealthy()) return;
        StartIrodoriTts();
    }

    private void StartIrodoriTts()
    {
        if (ttsStartupProcess != null && !ttsStartupProcess.HasExited) return;

        string directory = FindToolDirectory("IrodoriTTS");
        string script = string.IsNullOrEmpty(directory)
            ? string.Empty
            : Path.Combine(directory, "Start-IrodoriTTS-Background.ps1");
        if (!File.Exists(script))
        {
            Debug.LogError("Irodori-TTS was not found. Keep Tools/IrodoriTTS inside the project or beside the Windows player.");
            return;
        }

        string powerShell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            "WindowsPowerShell\\v1.0\\powershell.exe");
        if (!File.Exists(powerShell)) powerShell = "powershell.exe";
        try
        {
            if (ttsStartupProcess != null) ttsStartupProcess.Dispose();
            ttsStartupProcess = Process.Start(new ProcessStartInfo
            {
                FileName = powerShell,
                Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"",
                WorkingDirectory = directory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });
        }
        catch (Exception exception)
        {
            Debug.LogError("Irodori-TTS could not be started: " + exception.Message);
        }
    }

    private static bool IsIrodoriHealthy()
    {
        try
        {
            var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:8088/health");
            request.Timeout = TtsHealthTimeoutMilliseconds;
            using (request.GetResponse()) return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string FindToolDirectory(string toolName)
    {
        DirectoryInfo directory = new DirectoryInfo(Path.GetFullPath(Path.Combine(Application.dataPath, "..")));
        for (int depth = 0; directory != null && depth < 4; depth++, directory = directory.Parent)
        {
            string candidate = Path.Combine(directory.FullName, "Tools", toolName);
            if (Directory.Exists(candidate)) return candidate;
        }
        return string.Empty;
    }

    private void StartBridge()
    {
        string playerDirectory = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string bridgeDirectory = Path.Combine(playerDirectory, "Tools", "TikTokLiveBridge");
        string pythonPath = Path.Combine(bridgeDirectory, ".venv", "Scripts", "python.exe");
        string scriptPath = Path.Combine(bridgeDirectory, "tiktok_live_bridge.py");
        string configPath = Path.Combine(bridgeDirectory, "config.json");

        if (!File.Exists(pythonPath) || !File.Exists(scriptPath) || !File.Exists(configPath))
        {
            Debug.LogError(
                "TikTok LIVE bridge files are missing beside this player. " +
                "Build the player again from this project so Tools/TikTokLiveBridge is packaged.");
            return;
        }

        try
        {
            if (bridgeProcess != null)
            {
                bridgeProcess.Dispose();
                bridgeProcess = null;
            }
            bridgeProcess = Process.Start(new ProcessStartInfo
            {
                FileName = pythonPath,
                Arguments = $"\"{scriptPath}\" --config \"{configPath}\"",
                WorkingDirectory = bridgeDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden
            });

            if (bridgeProcess == null)
            {
                Debug.LogError("TikTok LIVE bridge process could not be started.");
                return;
            }

        }
        catch (Exception exception)
        {
            Debug.LogError("TikTok LIVE bridge could not be started: " + exception.Message);
        }
    }

    private void OnApplicationQuit()
    {
        StopBridge();
    }

    private void OnDestroy()
    {
        StopBridge();
    }

    private void StopBridge()
    {
        if (bridgeProcess == null)
        {
            return;
        }

        try
        {
            if (!bridgeProcess.HasExited)
            {
                bridgeProcess.Kill();
            }
        }
        catch (InvalidOperationException)
        {
            // The bridge has already terminated.
        }
        finally
        {
            bridgeProcess.Dispose();
            bridgeProcess = null;
            if (ttsStartupProcess != null)
            {
                ttsStartupProcess.Dispose();
                ttsStartupProcess = null;
            }
        }
    }
}
#endif
