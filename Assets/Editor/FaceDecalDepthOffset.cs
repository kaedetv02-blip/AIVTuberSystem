using UnityEditor;
using UnityEngine;

/// <summary>
/// 目・口・眉などの顔パーツ用マテリアルに深度オフセットをかけ、肌との奥行き競合（ちらつき・消失）を防ぎます。
/// 座る動きなどで距離がわずかに変わると、目や口が肌と同じ深度になって消えるため、顔パーツを少し手前へ出します。
/// </summary>
public static class FaceDecalDepthOffset
{
    private const string KuroeObjectName = "Kuroe";
    private const string RuruObjectName = "Ruru";
    private const float AppliedOffsetFactor = -1f;
    private const float AppliedOffsetUnits = -1f;
    // Kuroe の顔パーツは FacePatch（MToon10）として別メッシュで重なっている。
    private static readonly string[] FacePartKeywords = { "eye", "mouth", "brow", "lash", "iris", "highlight", "facepatch", "tongue" };

    [MenuItem("AIVTuber/表情/顔パーツの深度オフセットを適用（目・口）")]
    public static void Apply()
    {
        SetOffset(AppliedOffsetFactor, AppliedOffsetUnits);
    }

    [MenuItem("AIVTuber/表情/顔パーツの深度オフセットを元に戻す")]
    public static void Revert()
    {
        SetOffset(0f, 0f);
    }

    [MenuItem("AIVTuber/表情/Kuroe・Ruruのマテリアル名を表示")]
    public static void ListMaterials()
    {
        foreach (string objectName in new[] { KuroeObjectName, RuruObjectName })
        {
            GameObject root = GameObject.Find(objectName);
            if (root == null)
            {
                Debug.LogWarning($"シーン内に {objectName} が見つかりません。");
                continue;
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    string materialName = material != null ? material.name : "(null)";
                    Debug.Log($"[Material] {objectName} / {renderer.name} / {materialName} / shader={(material != null ? material.shader.name : "-")}");
                }
            }
        }
    }

    [MenuItem("AIVTuber/表情/顔パーツ素材の深度関連プロパティを表示")]
    public static void ListDepthProperties()
    {
        GameObject root = GameObject.Find(KuroeObjectName);
        if (root == null)
        {
            Debug.LogWarning($"シーン内に {KuroeObjectName} が見つかりません。");
            return;
        }

        var printedShaders = new System.Collections.Generic.HashSet<string>();
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null || !IsFacePart(material.name)) continue;
                Shader shader = material.shader;
                if (!printedShaders.Add(shader.name)) continue;

                for (int i = 0; i < ShaderUtil.GetPropertyCount(shader); i++)
                {
                    string propertyName = ShaderUtil.GetPropertyName(shader, i);
                    string lower = propertyName.ToLowerInvariant();
                    if (lower.Contains("offset") || lower.Contains("depth") || lower.Contains("ztest") ||
                        lower.Contains("zwrite") || lower.Contains("queue") || lower.Contains("cull"))
                    {
                        Debug.Log($"[DepthProp] {shader.name} / {propertyName} / {ShaderUtil.GetPropertyType(shader, i)}");
                    }
                }
                Debug.Log($"[DepthProp] 例: {renderer.name} / {material.name} / renderQueue={material.renderQueue}");
            }
        }
    }

    private static void SetOffset(float factor, float units)
    {
        int changed = 0;
        foreach (string objectName in new[] { KuroeObjectName, RuruObjectName })
        {
            GameObject root = GameObject.Find(objectName);
            if (root == null)
            {
                Debug.LogWarning($"シーン内に {objectName} が見つかりません。");
                continue;
            }

            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                foreach (Material material in renderer.sharedMaterials)
                {
                    if (material == null || !IsFacePart(material.name)) continue;

                    if (material.HasProperty("_OffsetFactor") && material.HasProperty("_OffsetUnits"))
                    {
                        material.SetFloat("_OffsetFactor", factor);
                        material.SetFloat("_OffsetUnits", units);
                    }
                    else if (material.HasProperty("_M_ZWrite") && material.name.ToLowerInvariant().Contains("facepatch"))
                    {
                        // MToon10 には深度オフセットがないため、パッチを肌の後に描き、深度を書かない。
                        bool applied = factor < 0f;
                        material.SetFloat("_M_ZWrite", applied ? 0f : 1f);
                        material.renderQueue = applied ? 2001 : 2000;
                    }
                    else
                    {
                        continue;
                    }

                    EditorUtility.SetDirty(material);
                    changed++;
                }
            }
        }

        AssetDatabase.SaveAssets();
        Debug.Log($"顔パーツのマテリアルを {changed} 件更新しました（OffsetFactor={factor}, OffsetUnits={units}）。");
    }

    private static bool IsFacePart(string materialName)
    {
        string lower = materialName.ToLowerInvariant();
        foreach (string keyword in FacePartKeywords)
        {
            if (lower.Contains(keyword)) return true;
        }
        return false;
    }
}
