using UnityEditor;
using UnityEngine;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System;
using UnityEngine.Rendering;

public class MToonTolilToon : EditorWindow
{
    // Avatar material conversion and migushop preset application tools.
    public enum MToon10AlphaMode
    {
        Opaque = 0,
        Cutoff = 1,
        Transparent = 2
    }

    private static List<Material> createdMaterials = new List<Material>();
    private static GameObject copiedObject;
    private const string ProjectAvatarConversionSessionKey = "AIVTuber.MToonToLilToon.ProjectAvatarConversionDone";
    private const string MigushopPresetSessionKey = "AIVTuber.Migushop.SeisoPresetAppliedV3";
    private const string MigushopPresetPath = "Assets/migushop/seiso mat/seiso.mat";

    [InitializeOnLoadMethod]
    private static void QueueProjectAvatarConversion()
    {
        if (SessionState.GetBool(ProjectAvatarConversionSessionKey, false)) return;
        EditorApplication.delayCall += ConvertProjectAvatarsWhenEditorIsReady;
    }

    [InitializeOnLoadMethod]
    private static void QueueMigushopPresetApply()
    {
        if (SessionState.GetBool(MigushopPresetSessionKey, false)) return;
        EditorApplication.delayCall += ApplyMigushopPresetWhenEditorIsReady;
    }

    [MenuItem("AIVTuber/クロエ・ルルの既存MToonマテリアルをlilToonへ変換")]
    public static void ConvertProjectAvatarsFromMenu()
    {
        SessionState.EraseString(ProjectAvatarConversionSessionKey);
        ConvertProjectAvatarsWhenEditorIsReady();
    }

    [MenuItem("AIVTuber/Apply migushop seiso mat settings to Kuroe and Ruru")]
    public static void ApplyMigushopPresetFromMenu()
    {
        SessionState.EraseString(MigushopPresetSessionKey);
        ApplyMigushopPresetWhenEditorIsReady();
    }

    private static void ConvertProjectAvatarsWhenEditorIsReady()
    {
        if (EditorApplication.isCompiling)
        {
            EditorApplication.delayCall += ConvertProjectAvatarsWhenEditorIsReady;
            return;
        }

        Shader lilToonShader = Shader.Find("lilToon");
        if (lilToonShader == null)
        {
            Debug.LogWarning("lilToonシェーダーの読み込み待ちです。パッケージの再読み込み後に変換を実行します。");
            return;
        }

        var converter = CreateInstance<MToonTolilToon>();
        var convertedCache = new Dictionary<Material, Material>();
        int convertedCount = 0;
        int avatarCount = 0;
        string[] avatarPrefabPaths = { "Assets/Kuroe.prefab", "Assets/Ruru.prefab" };

        try
        {
            foreach (string prefabPath in avatarPrefabPaths)
            {
                if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) continue;
                avatarCount++;
                GameObject avatar = PrefabUtility.LoadPrefabContents(prefabPath);
                try
                {
                    convertedCount += converter.ConvertAvatarMaterialsInPlace(avatar, lilToonShader, convertedCache);
                    PrefabUtility.SaveAsPrefabAsset(avatar, prefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(avatar);
                }
            }
        }
        finally
        {
            DestroyImmediate(converter);
        }

        if (avatarCount == 0)
        {
            Debug.LogWarning("Kuroe.prefab / Ruru.prefab が見つかりません。");
            return;
        }

        AssetDatabase.SaveAssets();
        SessionState.SetBool(ProjectAvatarConversionSessionKey, true);
        Debug.Log($"クロエ・ルルのMToon→lilToon変換が完了しました。新規マテリアル: {convertedCount} 個");
    }

    private static void ApplyMigushopPresetWhenEditorIsReady()
    {
        if (EditorApplication.isCompiling)
        {
            EditorApplication.delayCall += ApplyMigushopPresetWhenEditorIsReady;
            return;
        }

        Material preset = AssetDatabase.LoadAssetAtPath<Material>(MigushopPresetPath);
        if (preset == null || preset.shader == null || !preset.shader.name.Contains("lilToon"))
        {
            Debug.LogWarning("migushop seiso.mat (lilToon) was not found. The preset was not applied.");
            return;
        }

        int appliedCount = 0;
        int avatarCount = 0;
        string[] avatarPrefabPaths = { "Assets/Kuroe.prefab", "Assets/Ruru.prefab" };

        foreach (string prefabPath in avatarPrefabPaths)
        {
            if (AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath) == null) continue;

            avatarCount++;
            GameObject avatar = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                appliedCount += ApplyMigushopPresetToAvatar(avatar, preset);
                PrefabUtility.SaveAsPrefabAsset(avatar, prefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(avatar);
            }
        }

        if (avatarCount == 0)
        {
            Debug.LogWarning("Kuroe.prefab and Ruru.prefab were not found. The migushop preset was not applied.");
            return;
        }

        AssetDatabase.SaveAssets();
        SessionState.SetBool(MigushopPresetSessionKey, true);
        Debug.Log($"Applied migushop seiso mat lilToon settings to Kuroe and Ruru. Materials updated: {appliedCount}. Character textures were preserved.");
    }

    private static int ApplyMigushopPresetToAvatar(GameObject avatar, Material preset)
    {
        var appliedMaterials = new HashSet<Material>();

        foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null || material.shader == null || !material.shader.name.Contains("lilToon")) continue;
                if (!appliedMaterials.Add(material)) continue;

                ApplyMigushopPresetPreservingCharacterTextures(material, preset);
                EditorUtility.SetDirty(material);
            }
        }

        return appliedMaterials.Count;
    }

    // seiso.mat is a skin preset. Keep all character-specific base textures and alpha settings intact.
    private static void ApplyMigushopPresetPreservingCharacterTextures(Material target, Material preset)
    {
        string[] floatProperties =
        {
            "_AsUnlit", "_LightMinLimit", "_LightMaxLimit", "_MonochromeLighting", "_VertexLightStrength", "_lilDirectionalLightStrength",
            "_UseShadow", "_ShadowStrength", "_ShadowBorder", "_ShadowBlur", "_ShadowBorderRange", "_ShadowMainStrength",
            "_ShadowNormalStrength", "_Shadow2ndBorder", "_Shadow2ndBlur", "_Shadow2ndNormalStrength", "_Shadow3rdBorder",
            "_Shadow3rdBlur", "_Shadow3rdNormalStrength", "_ShadowReceive", "_Shadow2ndReceive", "_Shadow3rdReceive",
            "_UseRimShade", "_RimShadeBorder", "_RimShadeBlur", "_RimShadeFresnelPower", "_RimShadeNormalStrength",
            "_UseRim", "_RimBorder", "_RimBlur", "_RimFresnelPower", "_RimMainStrength", "_RimNormalStrength",
            "_RimEnableLighting", "_RimApplyTransparency", "_RimBackfaceMask", "_UseBacklight", "_BacklightBorder",
            "_BacklightBlur", "_BacklightDirectivity", "_BacklightMainStrength", "_BacklightNormalStrength", "_BacklightReceiveShadow",
            "_UseOutline"
        };

        string[] colorProperties =
        {
            "_ShadowColor", "_Shadow2ndColor", "_Shadow3rdColor", "_ShadowBorderColor", "_RimShadeColor", "_RimColor",
            "_RimIndirColor", "_BacklightColor", "_ReflectionColor", "_MatCapColor"
        };

        foreach (string property in floatProperties)
            CopyFloatIfPresent(preset, target, property);

        foreach (string property in colorProperties)
            CopyColorIfPresent(preset, target, property);

        // seiso.mat の追加ライティングは肌だけに適用する。
        // 服・髪へ入れると白い染みのように見えるため、従来どおり無効のままにする。
        bool isSkinMaterial = target.name.IndexOf("_SKIN", StringComparison.OrdinalIgnoreCase) >= 0;
        if (isSkinMaterial)
        {
            string[] skinOnlyFloatProperties =
            {
                "_UseMatCap", "_UseRim", "_UseRimShade", "_UseBacklight", "_UseReflection"
            };
            string[] skinOnlyTextureProperties =
            {
                "_MatCapTex", "_MatCap2ndTex", "_RimColorTex", "_BacklightColorTex", "_ReflectionColorTex"
            };

            foreach (string property in skinOnlyFloatProperties)
                CopyFloatIfPresent(preset, target, property);
            foreach (string property in skinOnlyTextureProperties)
                CopyTextureIfPresent(preset, target, property);
        }
        else
        {
            SetFloatIfPresent(target, "_UseMatCap", 0.0f);
            SetFloatIfPresent(target, "_UseRim", 0.0f);
            SetFloatIfPresent(target, "_UseRimShade", 0.0f);
            SetFloatIfPresent(target, "_UseBacklight", 0.0f);
            SetFloatIfPresent(target, "_UseReflection", 0.0f);
            if (target.HasProperty("_MatCapTex")) target.SetTexture("_MatCapTex", null);
        }
    }

    private static void CopyFloatIfPresent(Material source, Material target, string property)
    {
        if (source.HasProperty(property) && target.HasProperty(property))
            target.SetFloat(property, source.GetFloat(property));
    }

    private static void CopyColorIfPresent(Material source, Material target, string property)
    {
        if (source.HasProperty(property) && target.HasProperty(property))
            target.SetColor(property, source.GetColor(property));
    }

    private static void SetFloatIfPresent(Material target, string property, float value)
    {
        if (target.HasProperty(property))
            target.SetFloat(property, value);
    }

    private static void CopyTextureIfPresent(Material source, Material target, string property)
    {
        if (!source.HasProperty(property) || !target.HasProperty(property)) return;

        target.SetTexture(property, source.GetTexture(property));
        target.SetTextureScale(property, source.GetTextureScale(property));
        target.SetTextureOffset(property, source.GetTextureOffset(property));
    }

    private int ConvertAvatarMaterialsInPlace(GameObject avatar, Shader lilToonShader, Dictionary<Material, Material> convertedCache)
    {
        int convertedCount = 0;
        foreach (Renderer renderer in avatar.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;

            for (int index = 0; index < materials.Length; index++)
            {
                Material source = materials[index];
                if (!IsConvertibleSourceMaterial(source)) continue;

                if (!convertedCache.TryGetValue(source, out Material converted))
                {
                    converted = CreateLilToonMaterialAsset(source, lilToonShader);
                    convertedCache.Add(source, converted);
                    convertedCount++;
                }

                materials[index] = converted;
                changed = true;
            }

            if (!changed) continue;
            Undo.RecordObject(renderer, "Convert Kuroe/Ruru to lilToon");
            renderer.sharedMaterials = materials;
            PrefabUtility.RecordPrefabInstancePropertyModifications(renderer);
            EditorUtility.SetDirty(renderer);
        }

        return convertedCount;
    }

    private static bool IsConvertibleSourceMaterial(Material material)
    {
        if (material == null || material.shader == null) return false;
        string shaderName = material.shader.name;
        return shaderName.Contains("VRM/MToon") ||
               shaderName.Contains("VRM10/MToon10") ||
               shaderName == "UniGLTF/UniUnlit";
    }

    private Material CreateLilToonMaterialAsset(Material source, Shader lilToonShader)
    {
        Material converted = new Material(source)
        {
            name = source.name + "_lilToon",
            shader = lilToonShader
        };

        ApplyLilToonDefaultSettings(converted);
        if (source.shader.name.Contains("VRM10/MToon10"))
            MapAndCopyPropertiesToLilToonFromMToon10(source, converted);
        else if (source.shader.name.Contains("VRM/MToon"))
            MapAndCopyPropertiesToLilToon(source, converted);
        else
            MapAndCopyPropertiesFromUniUnlit(source, converted);

        string sourcePath = AssetDatabase.GetAssetPath(source);
        string targetFolder = "Assets/Materials/lilToon";
        if (!string.IsNullOrEmpty(sourcePath))
        {
            string parentFolder = Path.GetDirectoryName(sourcePath).Replace("\\", "/");
            targetFolder = parentFolder + "/lilToon";
            if (!AssetDatabase.IsValidFolder(targetFolder))
                AssetDatabase.CreateFolder(parentFolder, "lilToon");
        }
        else
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
                AssetDatabase.CreateFolder("Assets", "Materials");
            if (!AssetDatabase.IsValidFolder(targetFolder))
                AssetDatabase.CreateFolder("Assets/Materials", "lilToon");
        }

        string safeName = converted.name.Replace("/", "_").Replace("\\", "_").Replace(":", "_")
            .Replace("*", "_").Replace("?", "_").Replace("\"", "_").Replace("<", "_").Replace(">", "_").Replace("|", "_");
        string assetPath = AssetDatabase.GenerateUniqueAssetPath(targetFolder + "/" + safeName + ".mat");
        AssetDatabase.CreateAsset(converted, assetPath);
        return converted;
    }

    private static void MapAndCopyPropertiesFromUniUnlit(Material source, Material target)
    {
        if (source.HasProperty("_Color") && target.HasProperty("_BaseColor"))
            target.SetColor("_BaseColor", source.GetColor("_Color"));

        if (source.HasProperty("_MainTex") && target.HasProperty("_BaseMap"))
        {
            target.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            target.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
            target.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
        }

        if (source.HasProperty("_CullMode") && target.HasProperty("_Cull"))
            target.SetFloat("_Cull", source.GetFloat("_CullMode"));

        // UniUnlitからの変換では、lilToonの通常ライティングと影を有効にする。
        if (target.HasProperty("_AsUnlit")) target.SetFloat("_AsUnlit", 0f);
        if (target.HasProperty("_UseShadow")) target.SetFloat("_UseShadow", 1f);
        if (target.HasProperty("_UseOutline")) target.SetFloat("_UseOutline", 0f);
        if (target.HasProperty("_ShadowColor")) target.SetColor("_ShadowColor", new Color(0.72f, 0.72f, 0.76f, 1f));
        if (target.HasProperty("_Shadow2ndColor")) target.SetColor("_Shadow2ndColor", new Color(0.55f, 0.55f, 0.60f, 1f));

        float blendMode = source.HasProperty("_BlendMode") ? source.GetFloat("_BlendMode") : 0f;
        bool isTransparent = blendMode >= 2f;
        bool isCutout = Mathf.Approximately(blendMode, 1f);
        Shader targetShader = isTransparent ? Shader.Find("Hidden/lilToonTransparent") :
                              isCutout ? Shader.Find("Hidden/lilToonCutout") :
                              Shader.Find("lilToon");
        if (targetShader != null) target.shader = targetShader;

        if (target.HasProperty("_Cutoff"))
            target.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f);
        target.renderQueue = isTransparent ? 3000 : isCutout ? 2450 : 2000;
    }

    [MenuItem("Tools/OcutanBot/マテリアル変換「MToon⇔lilToon」")]
    public static void ShowWindow()
    {
        GetWindow<MToonTolilToon>("MToon ⇔ lilToon Converter");
    }

    private void OnGUI()
    {
        // 使い方の説明（日本語）
        GUILayout.Label("マテリアル変換「MToon⇔lilToon」 Ver.0.6", EditorStyles.boldLabel);
        GUILayout.Space(10);
        GUILayout.Label("このツールは、選択したアバターをコピーし、MToonとlilToonのマテリアルを相互に変換します。" +
                        "変換後のマテリアルは、元のマテリアルと同じフォルダ内の「lilToon」または「MToon」サブフォルダに保存します。", EditorStyles.wordWrappedLabel);
        GUILayout.Space(10);
        GUILayout.Label("使い方：", EditorStyles.boldLabel);
        GUILayout.Label("①ヒエラルキー上でアバターのGameObjectを選択します。\n" +
                        "※プロジェクトにMToonおよびlilToonシェーダーを先にインポートしておいてください。\n" +
                        "②下のボタンから変換方向（MToon→lilToonまたはlilToon→MToon）を選択してクリックします。\n" +
                        "※元のアバターとマテリアルは変更されません。", EditorStyles.wordWrappedLabel);
        GUILayout.Space(10);
        GUILayout.Label("※実行前にプロジェクトのバックアップを推奨します。", EditorStyles.wordWrappedMiniLabel);
        GUILayout.Label("※lilToonからMToonへの変換はlilToonのマテリアルのボタンでやる方が正確で高機能です。", EditorStyles.wordWrappedMiniLabel);
        GUILayout.Space(20);

        if (GUILayout.Button("選択したアバターをコピーしてlilToonに変換"))
        {
            ConvertToLilToonMaterials();
        }

        if (GUILayout.Button("選択したアバターをコピーしてMToonに変換"))
        {
            ConvertToMToonMaterials();
        }

        if (GUILayout.Button("取りやめ（変換したマテリアルとアバターを削除）"))
        {
            DeleteConvertedAssets();
        }
    }

    private void ConvertToLilToonMaterials()
    {
        // 以前の記録をクリア
        createdMaterials.Clear();
        copiedObject = null;

        // 選択中のGameObjectを取得
        GameObject selectedObject = Selection.activeGameObject;
        if (selectedObject == null)
        {
            Debug.LogError("GameObjectが選択されていません！");
            return;
        }

        // lilToonシェーダーの確認
        Shader lilToonShader = Shader.Find("lilToon");
        if (lilToonShader == null)
        {
            Debug.LogError("lilToonシェーダーが見つかりません！lilToonをインポートしてください。");
            return;
        }

        // GameObjectをコピー
        copiedObject = UnityEngine.Object.Instantiate(selectedObject);
        copiedObject.name = selectedObject.name + "_lilToon";
        Undo.RegisterCreatedObjectUndo(copiedObject, "Convert to lilToon");

        // コピーしたオブジェクトをX軸に-1メートル移動
        Undo.RecordObject(copiedObject.transform, "Move Copied Object");
        copiedObject.transform.position += new Vector3(-1.0f, 0, 0);

        // コピーしたオブジェクトのすべてのRendererを取得
        Renderer[] renderers = copiedObject.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Debug.LogError("コピーしたGameObjectまたはその子にRendererが見つかりません！");
            UnityEngine.Object.DestroyImmediate(copiedObject);
            return;
        }

        // フォールバック用のフォルダ
        string fallbackFolder = "Assets/Materials/lilToon";
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }
        if (!AssetDatabase.IsValidFolder(fallbackFolder))
        {
            AssetDatabase.CreateFolder("Assets/Materials", "lilToon");
        }

        foreach (Renderer renderer in renderers)
        {
            // 現在のマテリアルを取得
            Material[] materials = renderer.sharedMaterials;
            bool modified = false;

            for (int i = 0; i < materials.Length; i++)
            {
                Material originalMaterial = materials[i];
                if (originalMaterial == null)
                {
                    continue;
                }

                string shaderName = originalMaterial.shader.name;
                if (!shaderName.Contains("VRM/MToon") && !shaderName.Contains("VRM10/MToon10"))
                {
                    continue;
                }

                // マテリアルを複製
                Material newMaterial = new Material(originalMaterial)
                {
                    name = originalMaterial.name + "_lilToon"
                };

                // lilToonシェーダーに変更（後で適切なシェーダーを設定）
                newMaterial.shader = lilToonShader;

                // lilToon特有のデフォルト設定を適用
                ApplyLilToonDefaultSettings(newMaterial);

                // プロパティをマッピングしてコピー
                if (shaderName.Contains("VRM/MToon"))
                {
                    MapAndCopyPropertiesToLilToon(originalMaterial, newMaterial);
                }
                else if (shaderName.Contains("VRM10/MToon10"))
                {
                    MapAndCopyPropertiesToLilToonFromMToon10(originalMaterial, newMaterial);
                }

                // 元のマテリアルのパスを取得
                string originalPath = AssetDatabase.GetAssetPath(originalMaterial);
                string targetFolder = fallbackFolder;
                if (!string.IsNullOrEmpty(originalPath))
                {
                    string parentFolder = Path.GetDirectoryName(originalPath).Replace("\\", "/");
                    targetFolder = $"{parentFolder}/lilToon";
                    if (!AssetDatabase.IsValidFolder(targetFolder))
                    {
                        AssetDatabase.CreateFolder(parentFolder, "lilToon");
                        Debug.Log($"lilToonフォルダを作成しました: {targetFolder}");
                    }
                }
                else
                {
                    Debug.LogWarning($"元のマテリアル {originalMaterial.name} はアセットとして保存されていません。フォールバックフォルダを使用: {fallbackFolder}");
                }

                // マテリアル名をクリーンアップ（無効な文字を除去）
                string cleanMaterialName = newMaterial.name.Replace("/", "_").Replace("\\", "_").Replace(":", "_").Replace("*", "_").Replace("?", "_").Replace("\"", "_").Replace("<", "_").Replace(">", "_").Replace("|", "_");
                string path = $"{targetFolder}/{cleanMaterialName}.mat";
                string uniquePath = AssetDatabase.GenerateUniqueAssetPath(path);
                Debug.Log($"マテリアルを保存: {uniquePath}");

                // マテリアルをアセットとして保存
                AssetDatabase.CreateAsset(newMaterial, uniquePath);
                Undo.RegisterCreatedObjectUndo(newMaterial, "Convert to lilToon");

                // 生成したマテリアルを記録
                createdMaterials.Add(newMaterial);

                // Rendererのマテリアルを更新
                Undo.RecordObject(renderer, "Convert to lilToon");
                materials[i] = newMaterial;
                modified = true;
            }

            if (modified)
            {
                renderer.sharedMaterials = materials;
            }
        }

        // アセットデータベースを更新
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"MToon/MToon10→lilToonマテリアル変換が完了しました！コピーされたGameObject: {copiedObject.name}");
    }

    private void ConvertToMToonMaterials()
    {
        // 以前の記録をクリア
        createdMaterials.Clear();
        copiedObject = null;

        // 選択中のGameObjectを取得
        GameObject selectedObject = Selection.activeGameObject;
        if (selectedObject == null)
        {
            Debug.LogError("GameObjectが選択されていません！");
            return;
        }

        // MToonシェーダーの確認（MToon10を優先）
        Shader mToon10Shader = Shader.Find("VRM10/MToon10");
        Shader mToonShader = Shader.Find("VRM/MToon");
        if (mToon10Shader == null && mToonShader == null)
        {
            Debug.LogError("MToonまたはMToon10シェーダーが見つかりません！必要なシェーダーをインポートしてください。");
            return;
        }
        Shader targetMToonShader = mToon10Shader != null ? mToon10Shader : mToonShader;
        Debug.Log($"使用するシェーダー: {targetMToonShader.name}");

        // GameObjectをコピー
        copiedObject = UnityEngine.Object.Instantiate(selectedObject);
        copiedObject.name = selectedObject.name + "_MToon";
        Undo.RegisterCreatedObjectUndo(copiedObject, "Convert to MToon");

        // コピーしたオブジェクトをX軸に-1メートル移動
        Undo.RecordObject(copiedObject.transform, "Move Copied Object");
        copiedObject.transform.position += new Vector3(-1.0f, 0, 0);

        // コピーしたオブジェクトのすべてのRendererを取得
        Renderer[] renderers = copiedObject.GetComponentsInChildren<Renderer>(true);
        if (renderers.Length == 0)
        {
            Debug.LogError("コピーしたGameObjectまたはその子にRendererが見つかりません！");
            UnityEngine.Object.DestroyImmediate(copiedObject);
            return;
        }

        // フォールバック用のフォルダ
        string fallbackFolder = "Assets/Materials/MToon";
        if (!AssetDatabase.IsValidFolder("Assets/Materials"))
        {
            AssetDatabase.CreateFolder("Assets", "Materials");
        }
        if (!AssetDatabase.IsValidFolder(fallbackFolder))
        {
            AssetDatabase.CreateFolder("Assets/Materials", "MToon");
        }

        foreach (Renderer renderer in renderers)
        {
            // 現在のマテリアルを取得
            Material[] materials = renderer.sharedMaterials;
            bool modified = false;

            for (int i = 0; i < materials.Length; i++)
            {
                Material originalMaterial = materials[i];
                if (originalMaterial == null || !originalMaterial.shader.name.Contains("lilToon"))
                {
                    continue;
                }

                // マテリアルを複製
                Material newMaterial = new Material(originalMaterial)
                {
                    name = originalMaterial.name + "_MToon"
                };

                // MToonシェーダーに変更
                newMaterial.shader = targetMToonShader;

                // プロパティをマッピングしてコピー
                if (targetMToonShader.name == "VRM10/MToon10")
                {
                    MapAndCopyPropertiesToMToon10FromLilToon(originalMaterial, newMaterial);
                }
                else
                {
                    MapAndCopyPropertiesToMToon(originalMaterial, newMaterial);
                }

                // 元のマテリアルのパスを取得
                string originalPath = AssetDatabase.GetAssetPath(originalMaterial);
                string targetFolder = fallbackFolder;
                if (!string.IsNullOrEmpty(originalPath))
                {
                    string parentFolder = Path.GetDirectoryName(originalPath).Replace("\\", "/");
                    targetFolder = $"{parentFolder}/MToon";
                    if (!AssetDatabase.IsValidFolder(targetFolder))
                    {
                        AssetDatabase.CreateFolder(parentFolder, "MToon");
                        Debug.Log($"MToonフォルダを作成しました: {targetFolder}");
                    }
                }
                else
                {
                    Debug.LogWarning($"元のマテリアル {originalMaterial.name} はアセットとして保存されていません。フォールバックフォルダを使用: {fallbackFolder}");
                }

                // マテリアル名をクリーンアップ（無効な文字を除去）
                string cleanMaterialName = newMaterial.name.Replace("/", "_").Replace("\\", "_").Replace(":", "_").Replace("*", "_").Replace("?", "_").Replace("\"", "_").Replace("<", "_").Replace(">", "_").Replace("|", "_");
                string path = $"{targetFolder}/{cleanMaterialName}.mat";
                string uniquePath = AssetDatabase.GenerateUniqueAssetPath(path);
                Debug.Log($"マテリアルを保存: {uniquePath}");

                // マテリアルをアセットとして保存
                AssetDatabase.CreateAsset(newMaterial, uniquePath);
                Undo.RegisterCreatedObjectUndo(newMaterial, "Convert to MToon");

                // 生成したマテリアルを記録
                createdMaterials.Add(newMaterial);

                // Rendererのマテリアルを更新
                Undo.RecordObject(renderer, "Convert to MToon");
                materials[i] = newMaterial;
                modified = true;
            }

            if (modified)
            {
                renderer.sharedMaterials = materials;
            }
        }

        // アセットデータベースを更新
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        Debug.Log($"lilToon→MToon/MToon10マテリアル変換が完了しました！コピーされたGameObject: {copiedObject.name}");
    }

    private void DeleteConvertedAssets()
    {
        if (copiedObject != null)
        {
            UnityEngine.Object.DestroyImmediate(copiedObject);
            Debug.Log($"コピーされたGameObjectを削除しました: {copiedObject.name}");
            copiedObject = null;
        }

        foreach (var material in createdMaterials)
        {
            if (material != null)
            {
                string path = AssetDatabase.GetAssetPath(material);
                if (!string.IsNullOrEmpty(path))
                {
                    AssetDatabase.DeleteAsset(path);
                    Debug.Log($"変換されたマテリアルを削除しました: {path}");
                }
            }
        }
        createdMaterials.Clear();

        // アセットデータベースを更新
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("すべての変換されたアセットを削除しました。");
    }

    // 新規追加: 共通プロパティのコピー
    private void CopyCommonProperties(Material source, Material target)
    {
        // 1. 直接対応するプロパティをコピー
        var propertyCount = ShaderUtil.GetPropertyCount(source.shader);
        for (int i = 0; i < propertyCount; i++)
        {
            string propName = ShaderUtil.GetPropertyName(source.shader, i);
            ShaderUtil.ShaderPropertyType propType = ShaderUtil.GetPropertyType(source.shader, i);

            if (target.HasProperty(propName))
            {
                try
                {
                    switch (propType)
                    {
                        case ShaderUtil.ShaderPropertyType.Color:
                            target.SetColor(propName, source.GetColor(propName));
                            break;
                        case ShaderUtil.ShaderPropertyType.Vector:
                            target.SetVector(propName, source.GetVector(propName));
                            break;
                        case ShaderUtil.ShaderPropertyType.Float:
                        case ShaderUtil.ShaderPropertyType.Range:
                            target.SetFloat(propName, source.GetFloat(propName));
                            break;
                        case ShaderUtil.ShaderPropertyType.TexEnv:
                            target.SetTexture(propName, source.GetTexture(propName));
                            target.SetTextureOffset(propName, source.GetTextureOffset(propName));
                            target.SetTextureScale(propName, source.GetTextureScale(propName));
                            break;
                    }
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"プロパティ {propName} のコピーに失敗: {e.Message}");
                }
            }
        }
    }

    private void MapAndCopyPropertiesToLilToon(Material source, Material target)
    {
        // ノーマルマップ、リムライト、影、マットキャップ、アウトラインの有効/無効フラグ
        bool hasNormalMap = source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap") != null;
        bool hasRimLight = (source.HasProperty("_RimColor") && source.GetColor("_RimColor") != Color.black) ||
                           (source.HasProperty("_RimTexture") && source.GetTexture("_RimTexture") != null);
        bool hasShadow = (source.HasProperty("_ShadeColor") && source.GetColor("_ShadeColor") != Color.black) ||
                         (source.HasProperty("_ShadeTexture") && source.GetTexture("_ShadeTexture") != null);
        bool hasMatCap = source.HasProperty("_SphereAdd") && source.GetTexture("_SphereAdd") != null;
        bool hasOutline = source.HasProperty("_OutlineWidthMode") && source.GetFloat("_OutlineWidthMode") > 0.0f;
        bool hasEmission = source.HasProperty("_EmissionColor") && source.GetColor("_EmissionColor") != Color.black ||
                           source.HasProperty("_EmissionMap") && source.GetTexture("_EmissionMap") != null;

        // 共通プロパティをコピー
        CopyCommonProperties(source, target);

        // 2. MToonとlilToonのプロパティを明示的にマッピング
        // メインカラーとテクスチャ
        if (source.HasProperty("_Color") && target.HasProperty("_BaseColor"))
        {
            target.SetColor("_BaseColor", source.GetColor("_Color"));
        }
        if (source.HasProperty("_MainTex") && target.HasProperty("_BaseMap"))
        {
            target.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            target.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
            target.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
        }

        // シェード（影）
        if (source.HasProperty("_ShadeColor") && target.HasProperty("_Shadow2ndColor"))
        {
            Color shadeColor = source.GetColor("_ShadeColor");
            target.SetColor("_Shadow2ndColor", shadeColor);
            if (target.HasProperty("_ShadowColor"))
            {
                target.SetColor("_ShadowColor", Color.Lerp(Color.white, shadeColor, 0.5f)); // 白色と影色の中間
            }
        }
        if (source.HasProperty("_ShadeTexture") && target.HasProperty("_Shadow1stColorTex"))
        {
            target.SetTexture("_Shadow1stColorTex", source.GetTexture("_ShadeTexture"));
        }
        if (source.HasProperty("_ShadeShift") && target.HasProperty("_ShadowBorder"))
        {
            float shift = source.GetFloat("_ShadeShift");
            target.SetFloat("_ShadowBorder", Mathf.Clamp01(0.5f + shift * 0.5f));
        }
        if (target.HasProperty("_UseShadow"))
        {
            target.SetFloat("_UseShadow", hasShadow ? 1.0f : 0.0f);
        }

        // ノーマルマップ
        if (source.HasProperty("_BumpMap") && target.HasProperty("_BumpMap"))
        {
            target.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
        }
        if (source.HasProperty("_BumpScale") && target.HasProperty("_BumpScale"))
        {
            target.SetFloat("_BumpScale", source.GetFloat("_BumpScale"));
        }
        if (target.HasProperty("_UseBumpMap"))
        {
            target.SetFloat("_UseBumpMap", hasNormalMap ? 1.0f : 0.0f);
        }

        // リムライト
        if (source.HasProperty("_RimColor") && target.HasProperty("_RimColor"))
        {
            target.SetColor("_RimColor", source.GetColor("_RimColor"));
        }
        if (source.HasProperty("_RimTexture") && target.HasProperty("_RimColorTex"))
        {
            target.SetTexture("_RimColorTex", source.GetTexture("_RimTexture"));
        }
        if (source.HasProperty("_RimLightingMix") && target.HasProperty("_RimStrength"))
        {
            target.SetFloat("_RimStrength", source.GetFloat("_RimLightingMix"));
        }
        if (source.HasProperty("_RimFresnelPower") && target.HasProperty("_RimFresnelPower"))
        {
            target.SetFloat("_RimFresnelPower", source.GetFloat("_RimFresnelPower"));
        }
        if (target.HasProperty("_UseRim"))
        {
            target.SetFloat("_UseRim", hasRimLight ? 1.0f : 0.0f);
        }

        // マットキャップ
        if (source.HasProperty("_SphereAdd") && target.HasProperty("_MatCapTex"))
        {
            target.SetTexture("_MatCapTex", source.GetTexture("_SphereAdd"));
        }
        if (source.HasProperty("_MatCapMul") && target.HasProperty("_MatCapBlend"))
        {
            target.SetFloat("_MatCapBlend", source.GetFloat("_MatCapMul"));
        }
        if (target.HasProperty("_UseMatCap"))
        {
            target.SetFloat("_UseMatCap", hasMatCap ? 1.0f : 0.0f);
        }

        // アウトライン
        if (source.HasProperty("_OutlineColor") && target.HasProperty("_OutlineColor"))
        {
            target.SetColor("_OutlineColor", source.GetColor("_OutlineColor"));
        }
        if (source.HasProperty("_OutlineWidth") && target.HasProperty("_OutlineWidth"))
        {
            target.SetFloat("_OutlineWidth", source.GetFloat("_OutlineWidth"));
        }
        if (target.HasProperty("_UseOutline"))
        {
            if (hasOutline)
            {
                target.SetFloat("_UseOutline", 1);
                Shader lilToonMultiOutlineShader = Shader.Find("Hidden/lilToonMultiOutline");
                if (lilToonMultiOutlineShader == null)
                {
                    Debug.LogError("lilToonMultiOutlineシェーダーが見つかりません！ lilToonMultiOutlineをインポートしてください。");
                }
                else
                {
                    target.shader = lilToonMultiOutlineShader;
                }
            }
            else
            {
                target.SetFloat("_UseOutline", 0);
            }
        }

        // エミッション
        if (hasEmission && source.HasProperty("_EmissionColor") && target.HasProperty("_EmissionColor"))
        {
            target.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
        }
        if (hasEmission && source.HasProperty("_EmissionMap") && target.HasProperty("_EmissionMap"))
        {
            target.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap"));
        }
        if (target.HasProperty("_UseEmission"))
        {
            target.SetFloat("_UseEmission", hasEmission ? 1.0f : 0.0f);
        }

        // アルファ設定
        if (source.HasProperty("_Cutoff") && target.HasProperty("_Cutoff"))
        {
            target.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
        }

        // カリング設定
        if (source.HasProperty("_CullMode") && target.HasProperty("_Cull"))
        {
            int cullMode = source.GetInt("_CullMode");
            target.SetInt("_Cull", cullMode);
        }

        // ZWrite設定
        target.SetInt("_ZWrite", 1); // 不透明とカットアウトでは常にZWriteをオン

        // 半透明を考慮
        bool isTransparent = source.HasProperty("_BlendMode") && source.GetFloat("_BlendMode") >= 2;
        bool isCutout = source.HasProperty("_BlendMode") && source.GetFloat("_BlendMode") == 1;
        if (isTransparent)
        {
            Shader lilToonTransparentShader = Shader.Find("Hidden/lilToonTransparent");
            if (hasOutline)
            {
                lilToonTransparentShader = Shader.Find("Hidden/lilToonTransparentOutline");
            }
            if (lilToonTransparentShader == null)
            {
                Debug.LogError("lilToonTransparent系のシェーダーが見つかりません！");
            }
            else
            {
                target.shader = lilToonTransparentShader;
                target.SetFloat("_Cutoff", 0.001f);
                target.SetInt("_ZWrite", 1); // 半透明でもZWriteをオン
            }
        }
        else if (isCutout)
        {
            Shader lilToonCutoutShader = Shader.Find("Hidden/lilToonCutout");
            if (hasOutline)
            {
                lilToonCutoutShader = Shader.Find("Hidden/lilToonCutoutOutline");
            }
            if (lilToonCutoutShader == null)
            {
                Debug.LogError("lilToonCutout系のシェーダーが見つかりません！ lilToonCutoutをインポートしてください。");
            }
            else
            {
                target.shader = lilToonCutoutShader;
                target.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f);
                target.SetInt("_ZWrite", 1);
            }
        }
        else
        {
            // 不透明マテリアルの場合
            Shader targetShader = Shader.Find("lilToon");
            if (hasOutline)
            {
                targetShader = Shader.Find("Hidden/lilToonMultiOutline");
                if (targetShader == null)
                {
                    Debug.LogError("lilToonMultiOutlineシェーダーが見つかりません！ lilToonMultiOutlineをインポートしてください。");
                }
            }
            if (targetShader != null)
            {
                target.shader = targetShader;
            }
        }

        // MToonのライティング調整
        if (source.HasProperty("_LightColorAttenuation") && target.HasProperty("_LightMinLimit"))
        {
            float attenuation = source.GetFloat("_LightColorAttenuation");
            target.SetFloat("_LightMinLimit", Mathf.Lerp(0.0f, 0.1f, attenuation));
        }

        // レンダーキュー設定
        int renderQueueOffset = source.HasProperty("_RenderQueueOffset") ? source.GetInt("_RenderQueueOffset") : 0;
        int baseRenderQueue = isTransparent ? 3000 : isCutout ? 2450 : 2000;
        target.renderQueue = baseRenderQueue + renderQueueOffset;
    }

    private void MapAndCopyPropertiesToMToon(Material source, Material target)
    {
        // ノーマルマップ、リムライト、影、マットキャップ、アウトラインの有効/無効フラグ
        bool hasNormalMap = source.HasProperty("_NormalMap") && source.GetTexture("_NormalMap") != null;
        bool hasRimLight = (source.HasProperty("_RimColor") && source.GetColor("_RimColor") != Color.black) ||
                           (source.HasProperty("_RimColorTex") && source.GetTexture("_RimColorTex") != null);
        bool hasShadow = (source.HasProperty("_Shadow2ndColor") && source.GetColor("_Shadow2ndColor") != Color.black) ||
                         (source.HasProperty("_Shadow1stColorTex") && source.GetTexture("_Shadow1stColorTex") != null);
        bool hasMatCap = source.HasProperty("_MatCapTex") && source.GetTexture("_MatCapTex") != null && source.GetFloat("_UseMatCap") > 0;
        bool hasOutline = source.shader.name.Contains("Outline");
        bool hasEmission = source.HasProperty("_UseEmission") && source.GetFloat("_UseEmission") > 0;

        // 共通プロパティをコピー
        CopyCommonProperties(source, target);

        // 2. lilToonとMToonのプロパティを明示的にマッピング
        // メインカラーとテクスチャ
        if (source.HasProperty("_BaseColor") && target.HasProperty("_Color"))
        {
            target.SetColor("_Color", source.GetColor("_BaseColor"));
        }
        if (source.HasProperty("_BaseMap") && target.HasProperty("_MainTex"))
        {
            target.SetTexture("_MainTex", source.GetTexture("_BaseMap"));
            target.SetTextureOffset("_MainTex", source.GetTextureOffset("_BaseMap"));
            target.SetTextureScale("_MainTex", source.GetTextureScale("_BaseMap"));
        }

        // シェード（影）
        if (source.HasProperty("_Shadow2ndColor") && target.HasProperty("_ShadeColor"))
        {
            target.SetColor("_ShadeColor", source.GetColor("_Shadow2ndColor"));
        }
        if (source.HasProperty("_Shadow1stColorTex") && target.HasProperty("_ShadeTexture"))
        {
            target.SetTexture("_ShadeTexture", source.GetTexture("_Shadow1stColorTex"));
        }
        if (source.HasProperty("_ShadowBorder") && target.HasProperty("_ShadeShift"))
        {
            float border = source.GetFloat("_ShadowBorder");
            target.SetFloat("_ShadeShift", (border - 0.5f) * 2.0f); // 近似逆変換
        }

        // ノーマルマップ
        if (source.HasProperty("_BumpMap") && target.HasProperty("_BumpMap"))
        {
            target.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
        }
        if (source.HasProperty("_BumpScale") && target.HasProperty("_BumpScale"))
        {
            target.SetFloat("_BumpScale", source.GetFloat("_BumpScale"));
        }

        // リムライト
        if (source.HasProperty("_RimColor") && target.HasProperty("_RimColor"))
        {
            target.SetColor("_RimColor", source.GetColor("_RimColor"));
        }
        if (source.HasProperty("_RimColorTex") && target.HasProperty("_RimTexture"))
        {
            target.SetTexture("_RimTexture", source.GetTexture("_RimColorTex"));
        }
        if (source.HasProperty("_RimStrength") && target.HasProperty("_RimLightingMix"))
        {
            target.SetFloat("_RimLightingMix", source.GetFloat("_RimStrength"));
        }
        if (source.HasProperty("_RimFresnelPower") && target.HasProperty("_RimFresnelPower"))
        {
            target.SetFloat("_RimFresnelPower", source.GetFloat("_RimFresnelPower"));
        }

        // マットキャップ
        if (source.HasProperty("_MatCapTex") && target.HasProperty("_SphereAdd"))
        {
            Texture matcapTexture = hasMatCap ? source.GetTexture("_MatCapTex") : null;
            target.SetTexture("_SphereAdd", matcapTexture);
        }
        if (source.HasProperty("_MatCapBlend") && target.HasProperty("_MatCapMul"))
        {
            target.SetFloat("_MatCapMul", source.GetFloat("_MatCapBlend"));
        }

        // アウトライン
        if (source.HasProperty("_OutlineColor") && target.HasProperty("_OutlineColor"))
        {
            target.SetColor("_OutlineColor", source.GetColor("_OutlineColor"));
        }
        if (source.HasProperty("_OutlineWidth") && target.HasProperty("_OutlineWidth"))
        {
            target.SetFloat("_OutlineWidth", source.GetFloat("_OutlineWidth"));
        }
        if (source.HasProperty("_OutlineStrength") && target.HasProperty("_OutlineLightingMix"))
        {
            target.SetFloat("_OutlineLightingMix", source.GetFloat("_OutlineStrength"));
        }
        if (target.HasProperty("_OutlineWidthMode"))
        {
            if (hasOutline)
            {
                target.EnableKeyword("MTOON_OUTLINE_WIDTH_WORLD");
                target.EnableKeyword("MTOON_OUTLINE_COLOR_MIXED");
            }
            else
            {
                target.DisableKeyword("MTOON_OUTLINE_WIDTH_WORLD");
                target.DisableKeyword("MTOON_OUTLINE_WIDTH_SCREEN");
                target.DisableKeyword("MTOON_OUTLINE_COLOR_MIXED");
                target.DisableKeyword("MTOON_OUTLINE_COLOR_FIXED");
            }
            float outlineMode = hasOutline ? 1.0f : 0.0f; // WorldCoordinates (1.0)
            target.SetFloat("_OutlineWidthMode", outlineMode);
        }

        // エミッション
        if (hasEmission && source.HasProperty("_EmissionColor") && target.HasProperty("_EmissionColor"))
        {
            target.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
        }
        else
        {
            target.SetColor("_EmissionColor", Color.black); // エミッション無効時は黒
        }
        if (hasEmission && source.HasProperty("_EmissionMap") && target.HasProperty("_EmissionMap"))
        {
            target.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap"));
        }
        else
        {
            target.SetTexture("_EmissionMap", null); // エミッション無効時はテクスチャをクリア
        }

        // アルファ設定
        bool isTransparent = source.HasProperty("_TransparentMode") && source.GetInt("_TransparentMode") == (int)MToon10AlphaMode.Transparent;
        bool isCutout = (source.HasProperty("_TransparentMode") && source.GetInt("_TransparentMode") == (int)MToon10AlphaMode.Cutoff) || source.shader.name.Contains("Cutout");
        int renderQueueOffset = source.HasProperty("_RenderQueueOffset") ? source.GetInt("_RenderQueueOffset") : 0;

        if (source.HasProperty("_Cutoff") && target.HasProperty("_Cutoff"))
        {
            target.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
        }
        else if (isCutout)
        {
            target.SetFloat("_Cutoff", 0.5f); // デフォルトのカットオフ値
        }

        if (source.HasProperty("_TransparentMode") && target.HasProperty("_BlendMode"))
        {
            target.SetFloat("_BlendMode", source.GetFloat("_TransparentMode"));
        }

        if(isCutout)
        {
            target.SetFloat("_BlendMode", 1.0f);
            target.SetOverrideTag("RenderType", "TransparentCutout");
            target.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            target.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            target.SetFloat("_AlphaToMask", 1.0f);
            target.EnableKeyword("_ALPHATEST_ON");
            target.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else
        {
            target.SetFloat("_BlendMode", 0.0f);
            target.SetOverrideTag("RenderType", "Opaque");
            target.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.One);
            target.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.Zero);
            target.SetFloat("_AlphaToMask", 0.0f);
            target.renderQueue = -1;
        }

        // レンダーキュー設定
        if (isTransparent)
        {
            target.renderQueue = 3000 + renderQueueOffset;
        }
        else if (isCutout)
        {
            target.renderQueue = 2450 + renderQueueOffset;
            target.SetInt("_ZWrite", 1); // カットアウトではZWriteをオン
        }
        else
        {
            target.renderQueue = 2000 + renderQueueOffset;
            target.SetInt("_ZWrite", 1); // 不透明ではZWriteをオン
        }

        // ライティング調整
        if (source.HasProperty("_LightMinLimit") && target.HasProperty("_LightColorAttenuation"))
        {
            float minLimit = source.GetFloat("_LightMinLimit");
            target.SetFloat("_LightColorAttenuation", Mathf.Clamp01(minLimit * 10.0f)); // 近似逆変換
        }
    }

    private void MapAndCopyPropertiesToLilToonFromMToon10(Material source, Material target)
    {
        // ノーマルマップ、リムライト、影、マットキャップ、アウトライン、エミッションの有効/無効フラグ
        bool hasNormalMap = source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap") != null;
        bool hasRimLight = (source.HasProperty("_RimColor") && source.GetColor("_RimColor") != Color.black) ||
                           (source.HasProperty("_RimTex") && source.GetTexture("_RimTex") != null);
        bool hasShadow = (source.HasProperty("_ShadeColor") && source.GetColor("_ShadeColor") != Color.black) ||
                         (source.HasProperty("_ShadeTex") && source.GetTexture("_ShadeTex") != null);
        bool hasMatCap = source.HasProperty("_MatcapTex") && source.GetTexture("_MatcapTex") != null &&
                         source.HasProperty("_MatcapColor") && source.GetColor("_MatcapColor") != Color.black;
        bool hasOutline = source.HasProperty("_OutlineWidthMode") && source.GetInt("_OutlineWidthMode") > 0 &&
                          source.HasProperty("_OutlineWidth") && source.GetFloat("_OutlineWidth") > 0;
        bool hasEmission = source.HasProperty("_EmissionColor") && source.GetColor("_EmissionColor") != Color.black ||
                           source.HasProperty("_EmissionMap") && source.GetTexture("_EmissionMap") != null;

        // 共通プロパティをコピー
        CopyCommonProperties(source, target);

        // 2. MToon10とlilToonのプロパティを明示的にマッピング
        // Rendering
        if (source.HasProperty("_AlphaMode") && target.HasProperty("_TransparentMode"))
        {
            int alphaMode = source.GetInt("_AlphaMode");
            target.SetInt("_TransparentMode", alphaMode);
        }
        if (source.HasProperty("_TransparentWithZWrite") && target.HasProperty("_ZWrite"))
        {
            target.SetInt("_ZWrite", source.GetInt("_TransparentWithZWrite"));
        }
        if (source.HasProperty("_Cutoff") && target.HasProperty("_Cutoff"))
        {
            target.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
        }
        if (source.HasProperty("_DoubleSided") && target.HasProperty("_Cull"))
        {
            int doubleSided = source.GetInt("_DoubleSided");
            target.SetInt("_Cull", doubleSided == 1 ? 0 : 2);
        }

        // メインカラーとテクスチャ
        if (source.HasProperty("_Color") && target.HasProperty("_BaseColor"))
        {
            target.SetColor("_BaseColor", source.GetColor("_Color"));
        }
        if (source.HasProperty("_MainTex") && target.HasProperty("_BaseMap"))
        {
            target.SetTexture("_BaseMap", source.GetTexture("_MainTex"));
            target.SetTextureOffset("_BaseMap", source.GetTextureOffset("_MainTex"));
            target.SetTextureScale("_BaseMap", source.GetTextureScale("_MainTex"));
        }

        // シェード（影）
        if (source.HasProperty("_ShadeColor") && target.HasProperty("_Shadow2ndColor"))
        {
            Color shadeColor = source.GetColor("_ShadeColor");
            target.SetColor("_Shadow2ndColor", shadeColor);
            if (target.HasProperty("_ShadowColor"))
            {
                target.SetColor("_ShadowColor", Color.Lerp(Color.white, shadeColor, 0.5f));
            }
        }
        if (source.HasProperty("_ShadeTex") && target.HasProperty("_Shadow1stColorTex"))
        {
            target.SetTexture("_Shadow1stColorTex", source.GetTexture("_ShadeTex"));
        }
        if (source.HasProperty("_ShadingShiftFactor") && target.HasProperty("_ShadowBorder"))
        {
            float shift = source.GetFloat("_ShadingShiftFactor");
            target.SetFloat("_ShadowBorder", Mathf.Clamp01(0.5f + shift * 0.5f));
        }
        if (source.HasProperty("_ShadingToonyFactor") && target.HasProperty("_ShadowStrength"))
        {
            target.SetFloat("_ShadowStrength", source.GetFloat("_ShadingToonyFactor"));
        }
        if (target.HasProperty("_UseShadow"))
        {
            target.SetFloat("_UseShadow", hasShadow ? 1.0f : 0.0f);
        }

        // ノーマルマップ
        if (source.HasProperty("_BumpMap") && target.HasProperty("_BumpMap"))
        {
            target.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
        }
        if (source.HasProperty("_BumpScale") && target.HasProperty("_BumpScale"))
        {
            target.SetFloat("_BumpScale", source.GetFloat("_BumpScale"));
        }
        if (target.HasProperty("_UseBumpMap"))
        {
            target.SetFloat("_UseBumpMap", hasNormalMap ? 1.0f : 0.0f);
        }

        // リムライト
        if (source.HasProperty("_RimColor") && target.HasProperty("_RimColor"))
        {
            target.SetColor("_RimColor", source.GetColor("_RimColor"));
        }
        if (source.HasProperty("_RimTex") && target.HasProperty("_RimColorTex"))
        {
            target.SetTexture("_RimColorTex", source.GetTexture("_RimTex"));
        }
        if (source.HasProperty("_RimLightingMix") && target.HasProperty("_RimStrength"))
        {
            target.SetFloat("_RimStrength", source.GetFloat("_RimLightingMix"));
        }
        if (source.HasProperty("_RimFresnelPower") && target.HasProperty("_RimFresnelPower"))
        {
            target.SetFloat("_RimFresnelPower", source.GetFloat("_RimFresnelPower"));
        }
        if (target.HasProperty("_UseRim"))
        {
            target.SetFloat("_UseRim", hasRimLight ? 1.0f : 0.0f);
        }

        // マットキャップ
        if (hasMatCap && source.HasProperty("_MatcapTex") && target.HasProperty("_MatCapTex"))
        {
            target.SetTexture("_MatCapTex", source.GetTexture("_MatcapTex"));
        }
        if (hasMatCap && source.HasProperty("_MatcapColor") && target.HasProperty("_MatCapBlend"))
        {
            target.SetFloat("_MatCapBlend", source.GetColor("_MatcapColor").maxColorComponent);
        }
        if (target.HasProperty("_UseMatCap"))
        {
            target.SetFloat("_UseMatCap", hasMatCap ? 1.0f : 0.0f);
        }

        // アウトライン
        if (hasOutline && source.HasProperty("_OutlineColor") && target.HasProperty("_OutlineColor"))
        {
            target.SetColor("_OutlineColor", source.GetColor("_OutlineColor"));
        }
        if (hasOutline && source.HasProperty("_OutlineWidth") && target.HasProperty("_OutlineWidth"))
        {
            target.SetFloat("_OutlineWidth", source.GetFloat("_OutlineWidth") * 100.0f); // MToon10の値域を100倍に調整
        }
        if (target.HasProperty("_UseOutline"))
        {
            if (hasOutline)
            {
                target.SetFloat("_UseOutline", 1);
                Shader lilToonMultiOutlineShader = Shader.Find("Hidden/lilToonMultiOutline");
                if (lilToonMultiOutlineShader == null)
                {
                    Debug.LogError("lilToonMultiOutlineシェーダーが見つかりません！ lilToonMultiOutlineをインポートしてください。");
                }
                else
                {
                    target.shader = lilToonMultiOutlineShader;
                }
            }
            else
            {
                target.SetFloat("_UseOutline", 0);
            }
        }

        // エミッション
        if (hasEmission && source.HasProperty("_EmissionColor") && target.HasProperty("_EmissionColor"))
        {
            target.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
        }
        if (hasEmission && source.HasProperty("_EmissionMap") && target.HasProperty("_EmissionMap"))
        {
            target.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap"));
        }
        if (target.HasProperty("_UseEmission"))
        {
            target.SetFloat("_UseEmission", hasEmission ? 1.0f : 0.0f);
        }

        // アルファ設定（カットアウトと透明の処理）
        bool isTransparent = source.HasProperty("_AlphaMode") && source.GetInt("_AlphaMode") == (int)MToon10AlphaMode.Transparent;
        bool isCutout = source.HasProperty("_AlphaMode") && source.GetInt("_AlphaMode") == (int)MToon10AlphaMode.Cutoff;
        int renderQueueOffset = source.HasProperty("_RenderQueueOffset") ? source.GetInt("_RenderQueueOffset") : 0;

        if (source.HasProperty("_Cutoff") && target.HasProperty("_Cutoff"))
        {
            target.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
        }
        else if (isCutout)
        {
            target.SetFloat("_Cutoff", 0.5f); // デフォルトのカットオフ値
        }

        if (isTransparent)
        {
            Shader lilToonTransparentShader = Shader.Find("Hidden/lilToonTransparent");
            if (hasOutline)
            {
                lilToonTransparentShader = Shader.Find("Hidden/lilToonTransparentOutline");
            }
            if (lilToonTransparentShader == null)
            {
                Debug.LogError("lilToonTransparent系のシェーダーが見つかりません！ lilToonTransparentをインポートしてください。");
            }
            else
            {
                target.shader = lilToonTransparentShader;
                target.SetFloat("_Cutoff", 0.001f);
                target.SetInt("_ZWrite", source.HasProperty("_TransparentWithZWrite") ? source.GetInt("_TransparentWithZWrite") : 1);
                target.renderQueue = 3000 + renderQueueOffset;
            }
        }
        else if (isCutout)
        {
            Shader lilToonCutoutShader = Shader.Find("Hidden/lilToonCutout");
            if (hasOutline)
            {
                lilToonCutoutShader = Shader.Find("Hidden/lilToonCutoutOutline");
            }
            if (lilToonCutoutShader == null)
            {
                Debug.LogError("lilToonCutout系のシェーダーが見つかりません！ lilToonCutoutをインポートしてください。");
            }
            else
            {
                target.shader = lilToonCutoutShader;
                target.SetFloat("_Cutoff", source.HasProperty("_Cutoff") ? source.GetFloat("_Cutoff") : 0.5f);
                target.SetInt("_ZWrite", 1);
                target.renderQueue = 2450 + renderQueueOffset;
            }
        }
        else
        {
            // 不透明マテリアルの場合
            Shader targetShader = Shader.Find("lilToon");
            if (hasOutline)
            {
                targetShader = Shader.Find("Hidden/lilToonMultiOutline");
                if (targetShader == null)
                {
                    Debug.LogError("lilToonMultiOutlineシェーダーが見つかりません！ lilToonMultiOutlineをインポートしてください。");
                }
            }
            if (targetShader != null)
            {
                target.shader = targetShader;
                target.SetInt("_ZWrite", 1);
                target.renderQueue = 2000 + renderQueueOffset;
            }
        }
    }

    private void MapAndCopyPropertiesToMToon10FromLilToon(Material source, Material target)
    {
        // ノーマルマップ、リムライト、影、マットキャップ、アウトライン、エミッションの有効/無効フラグ
        bool hasNormalMap = source.HasProperty("_BumpMap") && source.GetTexture("_BumpMap") != null;
        bool hasRimLight = (source.HasProperty("_RimColor") && source.GetColor("_RimColor") != Color.black) ||
                           (source.HasProperty("_RimColorTex") && source.GetTexture("_RimColorTex") != null);
        bool hasShadow = (source.HasProperty("_Shadow2ndColor") && source.GetColor("_Shadow2ndColor") != Color.black) ||
                         (source.HasProperty("_Shadow1stColorTex") && source.GetTexture("_Shadow1stColorTex") != null);
        bool hasMatCap = source.HasProperty("_MatCapTex") && source.GetTexture("_MatCapTex") != null &&
                         source.HasProperty("_UseMatCap") && source.GetFloat("_UseMatCap") > 0;
        bool hasOutline = (source.HasProperty("_UseOutline") && source.GetFloat("_UseOutline") > 0 &&
                          source.HasProperty("_OutlineWidth") && source.GetFloat("_OutlineWidth") > 0) ||
                          source.shader.name.Contains("Outline"); // Outlineシェーダーの使用をチェック
        bool hasEmission = source.HasProperty("_UseEmission") && source.GetFloat("_UseEmission") > 0;

        // 共通プロパティをコピー
        CopyCommonProperties(source, target);

        // 2. lilToonとMToon10のプロパティを明示的にマッピング
        // Rendering
        if (source.HasProperty("_TransparentMode") && target.HasProperty("_AlphaMode"))
        {
            int transparentMode = source.GetInt("_TransparentMode");
            if (transparentMode == 1)
            {
                target.SetInt("_AlphaMode", (int)MToon10AlphaMode.Cutoff);
            }
            else if (transparentMode == 2)
            {
                target.SetInt("_AlphaMode", (int)MToon10AlphaMode.Transparent);
            }
            else
            {
                target.SetInt("_AlphaMode", (int)MToon10AlphaMode.Opaque);
            }
        }
        if (source.HasProperty("_ZWrite") && target.HasProperty("_TransparentWithZWrite"))
        {
            target.SetInt("_TransparentWithZWrite", source.GetInt("_ZWrite"));
        }
        if (source.HasProperty("_Cutoff") && target.HasProperty("_Cutoff"))
        {
            target.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
        }
        if (source.HasProperty("_Cull") && target.HasProperty("_DoubleSided"))
        {
            int cullMode = source.GetInt("_Cull");
            target.SetInt("_DoubleSided", cullMode == 0 ? 1 : 0);
        }

        // メインカラーとテクスチャ
        if (source.HasProperty("_BaseColor") && target.HasProperty("_Color"))
        {
            target.SetColor("_Color", source.GetColor("_BaseColor"));
        }
        if (source.HasProperty("_BaseMap") && target.HasProperty("_MainTex"))
        {
            target.SetTexture("_MainTex", source.GetTexture("_BaseMap"));
            target.SetTextureOffset("_MainTex", source.GetTextureOffset("_BaseMap"));
            target.SetTextureScale("_MainTex", source.GetTextureScale("_BaseMap"));
        }

        // シェード（影）
        if (source.HasProperty("_Shadow2ndColor") && target.HasProperty("_ShadeColor"))
        {
            target.SetColor("_ShadeColor", source.GetColor("_Shadow2ndColor"));
        }
        if (source.HasProperty("_Shadow1stColorTex") && target.HasProperty("_ShadeTex"))
        {
            target.SetTexture("_ShadeTex", source.GetTexture("_Shadow1stColorTex"));
        }
        if (source.HasProperty("_ShadowBorder") && target.HasProperty("_ShadingShiftFactor"))
        {
            float border = source.GetFloat("_ShadowBorder");
            target.SetFloat("_ShadingShiftFactor", (border - 0.5f) * 2.0f);
        }
        if (source.HasProperty("_ShadowStrength") && target.HasProperty("_ShadingToonyFactor"))
        {
            target.SetFloat("_ShadingToonyFactor", source.GetFloat("_ShadowStrength"));
        }

        // ノーマルマップ
        if (source.HasProperty("_BumpMap") && target.HasProperty("_BumpMap"))
        {
            target.SetTexture("_BumpMap", source.GetTexture("_BumpMap"));
        }
        if (source.HasProperty("_BumpScale") && target.HasProperty("_BumpScale"))
        {
            target.SetFloat("_BumpScale", source.GetFloat("_BumpScale"));
        }

        // リムライト
        if (source.HasProperty("_RimColor") && target.HasProperty("_RimColor"))
        {
            target.SetColor("_RimColor", source.GetColor("_RimColor"));
        }
        if (source.HasProperty("_RimColorTex") && target.HasProperty("_RimTex"))
        {
            target.SetTexture("_RimTex", source.GetTexture("_RimColorTex"));
        }
        if (source.HasProperty("_RimStrength") && target.HasProperty("_RimLightingMix"))
        {
            target.SetFloat("_RimLightingMix", source.GetFloat("_RimStrength"));
        }
        if (source.HasProperty("_RimFresnelPower") && target.HasProperty("_RimFresnelPower"))
        {
            target.SetFloat("_RimFresnelPower", source.GetFloat("_RimFresnelPower"));
        }

        // マットキャップ
        if (hasMatCap && source.HasProperty("_MatCapTex") && target.HasProperty("_MatcapTex"))
        {
            target.SetTexture("_MatcapTex", source.GetTexture("_MatCapTex"));
        }
        if (hasMatCap && source.HasProperty("_MatCapBlend") && target.HasProperty("_MatcapColor"))
        {
            target.SetColor("_Invitation", new Color(source.GetFloat("_MatCapBlend"), source.GetFloat("_MatCapBlend"), source.GetFloat("_MatCapBlend"), 1.0f));
        }
        else
        {
            target.SetColor("_MatcapColor", Color.black); // MatCap未使用時は黒
        }

        // アウトライン
        if (hasOutline && source.HasProperty("_OutlineColor") && target.HasProperty("_OutlineColor"))
        {
            target.SetColor("_OutlineColor", source.GetColor("_OutlineColor"));
        }
        if (hasOutline && source.HasProperty("_OutlineWidth") && target.HasProperty("_OutlineWidth"))
        {
            target.SetFloat("_OutlineWidth", source.GetFloat("_OutlineWidth") * 0.01f); // lilToonの値域を0.01倍に調整
        }
        if (source.HasProperty("_OutlineStrength") && target.HasProperty("_OutlineLightingMix"))
        {
            target.SetFloat("_OutlineLightingMix", source.GetFloat("_OutlineStrength"));
        }
        if (target.HasProperty("_OutlineWidthMode"))
        {
            if (hasOutline)
            {
                target.EnableKeyword("MTOON_OUTLINE_WIDTH_WORLD");
                target.EnableKeyword("MTOON_OUTLINE_COLOR_MIXED");
                target.SetInt("_OutlineWidthMode", 1); // WorldCoordinates
            }
            else
            {
                target.DisableKeyword("MTOON_OUTLINE_WIDTH_WORLD");
                target.DisableKeyword("MTOON_OUTLINE_WIDTH_SCREEN");
                target.DisableKeyword("MTOON_OUTLINE_COLOR_MIXED");
                target.DisableKeyword("MTOON_OUTLINE_COLOR_FIXED");
                target.SetInt("_OutlineWidthMode", 0);
            }
        }

        // エミッション
        if (hasEmission && source.HasProperty("_EmissionColor") && target.HasProperty("_EmissionColor"))
        {
            target.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
        }
        else
        {
            target.SetColor("_EmissionColor", Color.black); // エミッション無効時は黒
        }
        if (hasEmission && source.HasProperty("_EmissionMap") && target.HasProperty("_EmissionMap"))
        {
            target.SetTexture("_EmissionMap", source.GetTexture("_EmissionMap"));
        }
        else
        {
            target.SetTexture("_EmissionMap", null); // エミッション無効時はテクスチャをクリア
        }

        // アルファ設定
        bool isTransparent = source.HasProperty("_TransparentMode") && source.GetInt("_TransparentMode") == (int)MToon10AlphaMode.Transparent;
        bool isCutout = source.HasProperty("_TransparentMode") && source.GetInt("_TransparentMode") == (int)MToon10AlphaMode.Cutoff;
        int renderQueueOffset = source.HasProperty("_RenderQueueOffset") ? source.GetInt("_RenderQueueOffset") : 0;

        if (source.HasProperty("_Cutoff") && target.HasProperty("_Cutoff"))
        {
            target.SetFloat("_Cutoff", source.GetFloat("_Cutoff"));
        }
        else if (isCutout)
        {
            target.SetFloat("_Cutoff", 0.5f); // デフォルトのカットオフ値
        }

        // レンダーキュー設定
        if (isTransparent)
        {
            target.renderQueue = 3000 + renderQueueOffset;
            target.SetInt("_TransparentWithZWrite", source.HasProperty("_ZWrite") ? source.GetInt("_ZWrite") : 1);
        }
        else if (isCutout)
        {
            target.renderQueue = 2450 + renderQueueOffset;
            target.SetInt("_TransparentWithZWrite", 1); // カットアウトではZWriteをオン
        }
        else
        {
            target.renderQueue = 2000 + renderQueueOffset;
            target.SetInt("_TransparentWithZWrite", 1); // 不透明ではZWriteをオン
        }
    }

    private void ApplyLilToonDefaultSettings(Material material)
    {
        // lilToon特有のデフォルト設定（MToonの再現を優先しつつ調整）
        if (material.HasProperty("_LightMinLimit") && !material.HasProperty("_LightColorAttenuation"))
        {
            material.SetFloat("_LightMinLimit", 0.05f); // 最小ライティング
        }
        if (material.HasProperty("_LightMaxLimit"))
        {
            material.SetFloat("_LightMaxLimit", 1.0f); // 最大ライティング
        }
        if (material.HasProperty("_ShadowStrength") && material.HasProperty("_ShadeColor"))
        {
            material.SetFloat("_ShadowStrength", 0.8f); // 影の強さ
        }
        if (material.HasProperty("_AsUnlit"))
        {
            material.SetFloat("_AsUnlit", 0.0f); // Unlitモードオフ
        }
        if (material.HasProperty("_Cutoff"))
        {
            material.SetFloat("_Cutoff", 0.5f); // アルファカットオフ
        }
        // マットキャップは上書きしない（既存テクスチャを保持）
        if (material.HasProperty("_EmissionColor") && !material.HasProperty("_EmissionColor"))
        {
            material.SetColor("_EmissionColor", Color.black); // Emissionデフォルトオフ
        }
        if (material.HasProperty("_UseOutline") && !material.HasProperty("_OutlineColor"))
        {
            material.SetFloat("_UseOutline", 0); // アウトラインデフォルト無効
        }
    }
}
