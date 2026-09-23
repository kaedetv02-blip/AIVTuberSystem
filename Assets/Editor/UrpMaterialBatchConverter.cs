using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

[InitializeOnLoad]
public static class UrpMaterialBatchConverter
{
    private static readonly string[] TargetFolders = new[]
    {
        "Assets/3D model",
        "Assets/1sa3d",
        "Assets/Room2"
    };

    static UrpMaterialBatchConverter()
    {
        EditorApplication.delayCall += ConvertMaterialsAutomatically;
    }

    [MenuItem("Tools/AIVTuber/Convert Pink Materials to URP Lit (ピンク色マテリアルの一括変換)")]
    public static void ConvertMaterialsManual()
    {
        int converted = ExecuteConversion(true);
        Debug.Log($"<color=green>[UrpMaterialBatchConverter]</color> 変換完了: {converted} 個のマテリアルを URP/Lit に変換しました。");
    }

    private static void ConvertMaterialsAutomatically()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        ExecuteConversion(false);
    }

    public static int ExecuteConversion(bool forceLog)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogError("[UrpMaterialBatchConverter] 'Universal Render Pipeline/Lit' シェーダーが見つかりません。");
            return 0;
        }

        string[] guids = AssetDatabase.FindAssets("t:Material", TargetFolders);
        int convertedCount = 0;

        foreach (string guid in guids)
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null || mat.shader == null)
                continue;

            string shaderName = mat.shader.name;
            // 既にURPシェーダーまたはlilToonの場合はスキップ
            if (shaderName.StartsWith("Universal Render Pipeline/", StringComparison.Ordinal) ||
                shaderName.StartsWith("lilToon", StringComparison.Ordinal) ||
                shaderName.StartsWith("Shader Graphs/", StringComparison.Ordinal))
            {
                continue;
            }

            // 変換対象: Standard, Autodesk, Legacy, ErrorShader など
            Texture mainTex = mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null;
            Texture baseMap = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap") : null;
            Texture bumpMap = mat.HasProperty("_BumpMap") ? mat.GetTexture("_BumpMap") : null;
            Texture emissionMap = mat.HasProperty("_EmissionMap") ? mat.GetTexture("_EmissionMap") : null;

            Color color = mat.HasProperty("_Color") ? mat.GetColor("_Color") :
                          (mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor") : Color.white);
            Color emissionColor = mat.HasProperty("_EmissionColor") ? mat.GetColor("_EmissionColor") : Color.black;
            float metallic = mat.HasProperty("_Metallic") ? mat.GetFloat("_Metallic") : 0f;
            float smoothness = mat.HasProperty("_Smoothness") ? mat.GetFloat("_Smoothness") :
                               (mat.HasProperty("_Glossiness") ? mat.GetFloat("_Glossiness") : 0.35f);

            // シェーダーを URP Lit に切り替え
            mat.shader = urpLit;

            // テクスチャとプロパティの割り当て
            Texture texToAssign = mainTex != null ? mainTex : baseMap;
            if (texToAssign != null)
            {
                mat.SetTexture("_BaseMap", texToAssign);
            }
            mat.SetColor("_BaseColor", color);

            if (bumpMap != null)
            {
                mat.SetTexture("_BumpMap", bumpMap);
                mat.EnableKeyword("_NORMALMAP");
            }

            if (emissionMap != null || emissionColor.maxColorComponent > 0.001f)
            {
                if (emissionMap != null) mat.SetTexture("_EmissionMap", emissionMap);
                mat.SetColor("_EmissionColor", emissionColor);
                mat.EnableKeyword("_EMISSION");
            }

            mat.SetFloat("_Metallic", metallic);
            mat.SetFloat("_Smoothness", smoothness);

            EditorUtility.SetDirty(mat);
            convertedCount++;
        }

        if (convertedCount > 0)
        {
            AssetDatabase.SaveAssets();
            Debug.Log($"<color=#00FFAA>[UrpMaterialBatchConverter]</color> {convertedCount} 個の非URPマテリアル（ピンク色原因）を 'Universal Render Pipeline/Lit' に自動変換しました。");
        }
        else if (forceLog)
        {
            Debug.Log("[UrpMaterialBatchConverter] 変換対象のマテリアルはありませんでした（既にすべてURP対応済みです）。");
        }

        return convertedCount;
    }
}
