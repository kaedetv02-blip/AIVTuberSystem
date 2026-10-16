#if UNITY_EDITOR
using System;
using System.Diagnostics;
using System.IO;
using UnityEditor;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>Starts the local Irodori-TTS server for Editor Play mode.</summary>
[InitializeOnLoad]
public static class IrodoriTtsAutoLauncher
{
    private const string RelativeDirectory = "Tools/IrodoriTTS";
    // サーバーはモデルの先読みと声のウォームアップを終えてから /health に応答する
    private const double StartupTimeoutSeconds = 300d;
    private const string OwnsServerSessionKey = "AIVTuber.IrodoriTts.OwnsServer";
    private static Process serverProcess;
    private static bool waitingForServer;
    private static bool resumePlayWhenReady;
    private static double startupDeadline;
    private static double nextHealthCheck;
    private static double nextRuntimeHealthCheck;
    private static int runtimeHealthFailures;

    static IrodoriTtsAutoLauncher()
    {
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorApplication.quitting += StopServer;
        EditorApplication.update += MonitorServerWhilePlaying;
        EditorApplication.delayCall += StartServer;
    }

    private static void MonitorServerWhilePlaying()
    {
        if (!EditorApplication.isPlaying || waitingForServer) return;
        if (EditorApplication.timeSinceStartup < nextRuntimeHealthCheck) return;
        nextRuntimeHealthCheck = EditorApplication.timeSinceStartup + 5d;
        if (IsServerHealthy())
        {
            runtimeHealthFailures = 0;
            return;
        }

        runtimeHealthFailures++;
        if (runtimeHealthFailures < 3) return;
        runtimeHealthFailures = 0;
        if (IsOwnedServerProcessRunning())
            StopOwnedServerProcess();
        if (!IsOwnedServerProcessRunning())
        {
            Debug.LogWarning("Irodori-TTSが停止したため自動再起動します。");
            StartServer();
        }
    }

    private static void StopOwnedServerProcess()
    {
        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RelativeDirectory));
        string pidFile = Path.Combine(directory, "runtime", "irodori-tts.pid");
        if (!File.Exists(pidFile)) return;
        int serverPid;
        if (!int.TryParse(File.ReadAllText(pidFile).Trim(), out serverPid)) return;
        try
        {
            using (var killer = Process.Start(new ProcessStartInfo
            {
                FileName = "taskkill.exe",
                Arguments = "/PID " + serverPid + " /T /F",
                UseShellExecute = false,
                CreateNoWindow = true,
            }))
            {
                if (killer != null) killer.WaitForExit(5000);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("応答しないIrodori-TTSの停止に失敗しました: " + exception.Message);
        }
        finally
        {
            if (serverProcess != null) serverProcess.Dispose();
            serverProcess = null;
            SessionState.EraseBool(OwnsServerSessionKey);
        }
    }

    private static void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            if (IsServerHealthy()) return;

            resumePlayWhenReady = true;
            EditorApplication.isPlaying = false;
            StartServer();
            BeginWaitingForServer();
        }
    }

    private static bool IsServerHealthy()
    {
        try
        {
            var request = (System.Net.HttpWebRequest)System.Net.WebRequest.Create("http://127.0.0.1:8088/health");
            // 合成中のサーバーは応答が数百ms遅れることがある。300msだと正常なサーバーを停止とみなして
            // 再起動（モデル再読み込みで数十秒無音）してしまうため、余裕を持たせる。
            request.Timeout = 1500;
            using (request.GetResponse()) return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void StartServer()
    {
        if (serverProcess != null && !serverProcess.HasExited) return;

        if (IsServerHealthy()) return;
        if (IsOwnedServerProcessRunning()) return;

        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RelativeDirectory));
        string script = Path.Combine(directory, "Start-IrodoriTTS-Background.ps1");
        if (!File.Exists(script))
        {
            Debug.LogWarning("Irodori-TTS を自動起動できません。Tools/IrodoriTTS/Start-IrodoriTTS-Background.ps1 が見つかりません。");
            return;
        }

        string powerShell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell\\v1.0\\powershell.exe");
        if (!File.Exists(powerShell)) powerShell = "powershell.exe";

        var startInfo = new ProcessStartInfo
        {
            FileName = powerShell,
            Arguments = "-NoProfile -ExecutionPolicy Bypass -File \"" + script + "\"",
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        serverProcess = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
        serverProcess.OutputDataReceived += OnServerOutput;
        serverProcess.ErrorDataReceived += OnServerError;
        try
        {
            if (!serverProcess.Start())
            {
                serverProcess.Dispose();
                serverProcess = null;
                Debug.LogError("Irodori-TTS の起動プロセスを開始できませんでした。");
                return;
            }

            serverProcess.BeginOutputReadLine();
            serverProcess.BeginErrorReadLine();
            SessionState.SetBool(OwnsServerSessionKey, true);
        }
        catch (Exception exception)
        {
            Debug.LogError("Irodori-TTS の起動に失敗しました: " + exception.Message);
            if (serverProcess != null)
            {
                serverProcess.Dispose();
                serverProcess = null;
            }
            SessionState.EraseBool(OwnsServerSessionKey);
        }
    }

    private static bool IsOwnedServerProcessRunning()
    {
        if (!SessionState.GetBool(OwnsServerSessionKey, false)) return false;

        string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RelativeDirectory));
        string pidFile = Path.Combine(directory, "runtime", "irodori-tts.pid");
        if (!File.Exists(pidFile)) return false;

        int serverPid;
        if (!int.TryParse(File.ReadAllText(pidFile).Trim(), out serverPid)) return false;

        try
        {
            using (Process process = Process.GetProcessById(serverPid))
                return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static void BeginWaitingForServer()
    {
        if (waitingForServer) return;
        waitingForServer = true;
        startupDeadline = EditorApplication.timeSinceStartup + StartupTimeoutSeconds;
        nextHealthCheck = 0d;
        EditorApplication.update += WaitForServer;
        Debug.Log("Irodori-TTS の準備完了を待ってからPlayを開始します。");
    }

    private static void WaitForServer()
    {
        if (EditorApplication.timeSinceStartup < nextHealthCheck) return;
        nextHealthCheck = EditorApplication.timeSinceStartup + 0.5d;

        if (IsServerHealthy())
        {
            EndWaitingForServer();
            Debug.Log("Irodori-TTS の準備が完了しました。Playを開始します。");
            if (resumePlayWhenReady)
            {
                resumePlayWhenReady = false;
                EditorApplication.delayCall += EditorApplication.EnterPlaymode;
            }
            return;
        }

        if (EditorApplication.timeSinceStartup >= startupDeadline)
        {
            EndWaitingForServer();
            resumePlayWhenReady = false;
            Debug.LogError("Irodori-TTS の起動に失敗したためPlayを中止しました。Unity Consoleの [Irodori-TTS] ログを確認してください。");
        }
    }

    private static void EndWaitingForServer()
    {
        if (!waitingForServer) return;
        waitingForServer = false;
        EditorApplication.update -= WaitForServer;
    }

    private static void OnServerOutput(object sender, DataReceivedEventArgs args) => ForwardServerLine(args.Data);

    private static void OnServerError(object sender, DataReceivedEventArgs args) => ForwardServerLine(args.Data);

    // サーバーは合成のたびに INFO ログを出すため、Console には警告・エラーとその詳細（Traceback）だけを出す
    private static bool forwardingTraceback;

    private static void ForwardServerLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        if (line.StartsWith("INFO:", StringComparison.Ordinal) || line.StartsWith("DEBUG:", StringComparison.Ordinal))
        {
            forwardingTraceback = false;
            return;
        }
        if (line.StartsWith("Traceback", StringComparison.Ordinal)) forwardingTraceback = true;
        bool isProblem = forwardingTraceback ||
                         line.StartsWith("WARNING", StringComparison.Ordinal) ||
                         line.StartsWith("ERROR", StringComparison.Ordinal) ||
                         line.StartsWith("CRITICAL", StringComparison.Ordinal);
        if (isProblem) Debug.LogWarning("[Irodori-TTS] " + line);
    }

    private static void StopServer()
    {
        EndWaitingForServer();
        resumePlayWhenReady = false;
        if (!SessionState.GetBool(OwnsServerSessionKey, false)) return;
        try
        {
            string directory = Path.GetFullPath(Path.Combine(Application.dataPath, "..", RelativeDirectory));
            string pidFile = Path.Combine(directory, "runtime", "irodori-tts.pid");
            int serverPid;
            if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile).Trim(), out serverPid))
            {
                using (var killer = Process.Start(new ProcessStartInfo
                {
                    FileName = "taskkill.exe",
                    Arguments = "/PID " + serverPid + " /T /F",
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }))
                {
                    if (killer != null) killer.WaitForExit(5000);
                }
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("Irodori-TTS の停止中にエラーが発生しました: " + exception.Message);
        }
        finally
        {
            if (serverProcess != null) serverProcess.Dispose();
            serverProcess = null;
            SessionState.EraseBool(OwnsServerSessionKey);
        }
    }
}
#endif
