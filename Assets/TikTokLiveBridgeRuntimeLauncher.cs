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
    private float nextRestartTime;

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
        StartBridge();
    }

    private void Update()
    {
        if (bridgeProcess != null && !bridgeProcess.HasExited) return;
        if (Time.unscaledTime < nextRestartTime) return;
        nextRestartTime = Time.unscaledTime + 5f;
        StartBridge();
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
        }
    }
}
#endif
