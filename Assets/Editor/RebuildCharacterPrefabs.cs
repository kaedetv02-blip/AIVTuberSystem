using UnityEngine;
using UnityEditor;

public static class RebuildCharacterPrefabs
{
    [MenuItem("Tools/Rebuild Character Prefabs")]
    public static void Rebuild()
    {
        // 1. Kuroe Prefab Rebuild
        GameObject kuroeVrm = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Kuroe.vrm");
        if (kuroeVrm == null) kuroeVrm = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Kuroe_catgirl.vrm");
        if (kuroeVrm != null)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(kuroeVrm);
            PrefabUtility.SaveAsPrefabAsset(inst, "Assets/Kuroe.prefab");
            Object.DestroyImmediate(inst);
            Debug.Log("[RebuildCharacterPrefabs] Successfully rebuilt Assets/Kuroe.prefab from latest VRM!");
        }
        else
        {
            Debug.LogError("[RebuildCharacterPrefabs] Kuroe VRM asset not found!");
        }

        // 2. Ruru Prefab Rebuild
        GameObject ruruVrm = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Ruru.vrm");
        if (ruruVrm == null) ruruVrm = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Ruru_latest.vrm");
        if (ruruVrm != null)
        {
            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(ruruVrm);
            PrefabUtility.SaveAsPrefabAsset(inst, "Assets/Ruru.prefab");
            Object.DestroyImmediate(inst);
            Debug.Log("[RebuildCharacterPrefabs] Successfully rebuilt Assets/Ruru.prefab from latest VRM!");
        }
        else
        {
            Debug.LogError("[RebuildCharacterPrefabs] Ruru VRM asset not found!");
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }
}
