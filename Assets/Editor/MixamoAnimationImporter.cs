using System;
using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>
/// Assets/Animations/Mixamo/ 配下に配置されたMixamoアニメーションFBXを検知し、
/// 自動でHumanoid化およびRoot TransformのBake Into Poseを設定するAssetPostprocessor。
/// </summary>
public sealed class MixamoAnimationImporter : AssetPostprocessor
{
    private const string TargetFolder = "Assets/Animations/Mixamo";

    /// <summary>
    /// モデルインポート前処理: AnimationTypeをHumanoidに自動設定
    /// </summary>
    private void OnPreprocessModel()
    {
        if (!IsTargetAsset(assetPath)) return;

        ModelImporter modelImporter = assetImporter as ModelImporter;
        if (modelImporter == null) return;

        // 1. Rig設定をHumanoid (API内部ではHuman) に変更
        if (modelImporter.animationType != ModelImporterAnimationType.Human)
        {
            modelImporter.animationType = ModelImporterAnimationType.Human;
            modelImporter.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            Debug.Log($"<color=#00FFAA>[MixamoImporter]</color> Rig を Humanoid に設定: {assetPath}");
        }

        // マテリアルやテクスチャの生成を抑制（アニメーションFBXのため軽量化）
        modelImporter.materialImportMode = ModelImporterMaterialImportMode.None;
    }

    /// <summary>
    /// アニメーションインポート前処理: クリップ名のリネーム、Loop Time、およびBake Into Poseの全適用
    /// </summary>
    private void OnPreprocessAnimation()
    {
        if (!IsTargetAsset(assetPath)) return;

        ModelImporter modelImporter = assetImporter as ModelImporter;
        if (modelImporter == null) return;

        // デフォルトクリップ配列を取得（未生成なら初期化）
        ModelImporterClipAnimation[] clips = modelImporter.clipAnimations;
        if (clips == null || clips.Length == 0)
        {
            clips = modelImporter.defaultClipAnimations;
        }

        if (clips == null || clips.Length == 0) return;

        string fileName = Path.GetFileNameWithoutExtension(assetPath);

        foreach (ModelImporterClipAnimation clip in clips)
        {
            // Mixamoデフォルトの "mixamo.com" 等を分かりやすいファイル名に変更
            clip.name = fileName;

            // 単発系（被弾・応援・リアクション等）はループOFF、ダンス・待機等はループONに自動判定
            string lowerName = fileName.ToLowerInvariant();
            bool isOneShot = lowerName.Contains("hit") || lowerName.Contains("reaction") ||
                             lowerName.Contains("cheer") || lowerName.Contains("jump") ||
                             lowerName.Contains("attack") || lowerName.Contains("defeat");

            clip.loopTime = !isOneShot;

            // ==============================================================
            // Root Transform の Bake Into Pose をすべて true に設定
            // これにより、アニメーションのルート移動が原点に固定され、
            // キャラクターが意図せず吹き飛んだり原点から離れるのを防ぐ
            // ==============================================================

            // 1. Root Transform Rotation
            clip.lockRootRotation = true;          // Bake Into Pose
            clip.keepOriginalOrientation = true;  // Based Upon: Original

            // 2. Root Transform Position (Y)
            clip.lockRootHeightY = true;          // Bake Into Pose
            clip.keepOriginalPositionY = true;    // Based Upon: Original

            // 3. Root Transform Position (XZ)
            clip.lockRootPositionXZ = true;        // Bake Into Pose
            clip.keepOriginalPositionXZ = true;    // Based Upon: Original
        }

        // 設定したクリップ配列を適用
        modelImporter.clipAnimations = clips;
        Debug.Log($"<color=#00FFAA>[MixamoImporter]</color> クリップ設定完了 (Humanoid / Bake Into Pose 全適用): {fileName} in {assetPath}");
    }

    private static bool IsTargetAsset(string path)
    {
        if (string.IsNullOrEmpty(path)) return false;

        string normalizedPath = path.Replace('\\', '/');
        bool isInsideTargetFolder = normalizedPath.StartsWith(TargetFolder, StringComparison.OrdinalIgnoreCase);
        bool isFbx = normalizedPath.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase);

        return isInsideTargetFolder && isFbx;
    }

    /// <summary>
    /// メニューコマンド: 既存のアニメーションを一括再適用
    /// </summary>
    [MenuItem("Tools/Mixamo/Reimport All Mixamo Animations")]
    public static void ReimportAllMixamoAssets()
    {
        if (!Directory.Exists(TargetFolder))
        {
            Directory.CreateDirectory(TargetFolder);
            AssetDatabase.Refresh();
        }

        string[] guids = AssetDatabase.FindAssets("t:Model", new[] { TargetFolder });
        int count = 0;
        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
            {
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
                count++;
            }
        }

        Debug.Log($"<color=#00FFAA>[MixamoImporter]</color> 対象フォルダ内の {count} 個のFBXを再インポート・自動設定しました。");
    }
}
