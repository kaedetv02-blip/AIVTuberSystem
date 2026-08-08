using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Packages the local TikTok bridge next to each Windows player build so the
/// runtime launcher can start it without depending on the Unity Editor.
/// </summary>
public sealed class TikTokLiveBridgeBuildPackager : IPostprocessBuildWithReport
{
    private const string BridgeRelativePath = "Tools/TikTokLiveBridge";

    public int callbackOrder => 1000;

    public void OnPostprocessBuild(BuildReport report)
    {
        if (report.summary.platform != BuildTarget.StandaloneWindows &&
            report.summary.platform != BuildTarget.StandaloneWindows64)
        {
            return;
        }

        string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
        string sourceDirectory = Path.Combine(projectRoot, BridgeRelativePath);
        string playerDirectory = Path.GetDirectoryName(report.summary.outputPath);
        if (string.IsNullOrEmpty(playerDirectory) || !Directory.Exists(sourceDirectory))
        {
            Debug.LogError("TikTok LIVE bridge was not packaged: source or player directory was not found.");
            return;
        }

        string destinationDirectory = Path.Combine(playerDirectory, BridgeRelativePath);
        if (string.Equals(Path.GetFullPath(sourceDirectory).TrimEnd(Path.DirectorySeparatorChar),
            Path.GetFullPath(destinationDirectory).TrimEnd(Path.DirectorySeparatorChar),
            StringComparison.OrdinalIgnoreCase))
        {
            Debug.Log("TikTok LIVE bridge is already beside this standalone player.");
            return;
        }

        try
        {
            CopyDirectory(sourceDirectory, destinationDirectory);
            Debug.Log("TikTok LIVE bridge was packaged beside the standalone player: " + destinationDirectory);
        }
        catch (Exception exception)
        {
            Debug.LogError("TikTok LIVE bridge packaging failed: " + exception.Message);
        }
    }

    private static void CopyDirectory(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (string sourceFile in Directory.GetFiles(sourceDirectory))
        {
            string fileName = Path.GetFileName(sourceFile);
            if (fileName.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            CopyFileIfChanged(sourceFile, Path.Combine(destinationDirectory, fileName));
        }

        foreach (string sourceSubdirectory in Directory.GetDirectories(sourceDirectory))
        {
            string directoryName = Path.GetFileName(sourceSubdirectory);
            if (directoryName.Equals("__pycache__", StringComparison.OrdinalIgnoreCase) ||
                directoryName.Equals(".git", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            CopyDirectory(sourceSubdirectory, Path.Combine(destinationDirectory, directoryName));
        }
    }

    private static void CopyFileIfChanged(string sourceFile, string destinationFile)
    {
        FileInfo sourceInfo = new FileInfo(sourceFile);
        if (File.Exists(destinationFile))
        {
            FileInfo destinationInfo = new FileInfo(destinationFile);
            if (destinationInfo.Length == sourceInfo.Length &&
                destinationInfo.LastWriteTimeUtc >= sourceInfo.LastWriteTimeUtc)
            {
                return;
            }
        }

        File.Copy(sourceFile, destinationFile, true);
        File.SetLastWriteTimeUtc(destinationFile, sourceInfo.LastWriteTimeUtc);
    }
}
