using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class Room2WallFixer
{
    private const string TargetScenePath = "Assets/Scenes/SampleScene.unity";
    private const string EnvironmentRootName = "Room 2 Environment";
    private const string CompleteModelName = "Room 2 Complete Model";
    private const string SourceVisualRootName = "untitled";
    private const string BloomName = "Room 2 Neon Bloom";
    private const string LightingRigName = "Room 2 Lighting Rig";

    static Room2WallFixer()
    {
        EditorApplication.delayCall += FixDuplicateWallsAutomatically;
    }

    [MenuItem("Tools/AIVTuber/重複した背景壁の修正＆ライト復旧 (Fix Walls & Restore Lighting)")]
    public static void FixDuplicateWallsManual()
    {
        if (IsCafeBackgroundInstalled() &&
            !EditorUtility.DisplayDialog("Room 2 のライト復旧",
                "猫カフェ背景が設置されています。\nRoom 2 のネオンライトと照明リグを点け直すと、猫カフェが眩しくなります。\n続けますか？",
                "続ける", "やめる"))
            return;

        bool fixedAny = ExecuteFix();
        if (fixedAny)
        {
            Debug.Log("<color=green>[Room2WallFixer]</color> 壁の重なり解消およびネオンライト・部屋の明るさ復旧を完了しました。");
        }
        else
        {
            Debug.Log("[Room2WallFixer] 既に正常に修復されています。");
        }
    }

    private static void FixDuplicateWallsAutomatically()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        // 猫カフェ背景（AIVTuber → 背景 → 猫カフェ背景を設置）が、Room 2 のライト・照明リグ・壁をわざと消している。
        // ここで自動復旧すると Unity を起動するたびに猫カフェの設定が元に戻ってしまうので、設置中は何もしない。
        if (IsCafeBackgroundInstalled())
            return;

        ExecuteFix();
    }

    private static bool IsCafeBackgroundInstalled()
    {
        Scene scene = SceneManager.GetSceneByPath(TargetScenePath);
        if (!scene.isLoaded)
        {
            // シーンを開かずにファイルの中身だけで判定する（猫カフェのコンポーネント名が含まれているか）
            string fullPath = System.IO.Path.Combine(Application.dataPath, "..", TargetScenePath);
            if (!System.IO.File.Exists(fullPath)) return false;
            string text = System.IO.File.ReadAllText(fullPath);
            return text.Contains("Assembly-CSharp::LiveStudioBackground") || text.Contains("m_Name: Live Studio Background");
        }

        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.GetComponentInChildren<LiveStudioBackground>(true) != null)
                return true;
        return false;
    }

    public static bool ExecuteFix()
    {
        Scene scene = SceneManager.GetSceneByPath(TargetScenePath);
        bool shouldCloseScene = false;

        if (!scene.isLoaded)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path == TargetScenePath)
            {
                scene = activeScene;
            }
            else
            {
                scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Additive);
                shouldCloseScene = true;
            }
        }

        if (!scene.IsValid())
            return false;

        bool modified = false;

        // 1. Room 2 Environment の取得
        GameObject envRoot = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == EnvironmentRootName)
            {
                envRoot = root;
                break;
            }
        }

        if (envRoot == null)
            return false;

        // 2. Room 2 Complete Model をアクティブに復帰（正規の壁とネオンライト5灯を復活）
        Transform completeModelTransform = envRoot.transform.Find(CompleteModelName);
        if (completeModelTransform != null)
        {
            if (!completeModelTransform.gameObject.activeSelf)
            {
                completeModelTransform.gameObject.SetActive(true);
                EditorUtility.SetDirty(completeModelTransform.gameObject);
                modified = true;
                Debug.Log("<color=#00FFAA>[Room2WallFixer]</color> Room 2 Complete Model をアクティブに復帰しました (ネオンライト5灯＆正規壁の点灯)。");
            }

            // CompleteModel配下のライトが確実に点灯していることを保証
            foreach (Light l in completeModelTransform.GetComponentsInChildren<Light>(true))
            {
                if (!l.enabled)
                {
                    l.enabled = true;
                    EditorUtility.SetDirty(l);
                    modified = true;
                }
            }
        }

        // 3. CompleteModelが持つ構造体メッシュを収集し、untitled側の重複メッシュRendererを無効化
        HashSet<string> completeMeshNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (completeModelTransform != null)
        {
            foreach (MeshFilter mf in completeModelTransform.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh != null)
                {
                    completeMeshNames.Add(mf.sharedMesh.name);
                }
            }
        }

        Transform untitledTransform = envRoot.transform.Find(SourceVisualRootName);
        if (untitledTransform != null && completeMeshNames.Count > 0)
        {
            int disabledWallCount = 0;
            // untitled 直下およびその近傍のRendererのうち、CompleteModelと全く同じメッシュ（壁・床・天井等）を持つものの描画をオフにする
            foreach (MeshFilter mf in untitledTransform.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;

                if (completeMeshNames.Contains(mf.sharedMesh.name))
                {
                    MeshRenderer mr = mf.GetComponent<MeshRenderer>();
                    if (mr != null && mr.enabled)
                    {
                        mr.enabled = false;
                        EditorUtility.SetDirty(mr);
                        modified = true;
                        disabledWallCount++;
                    }
                }
            }

            if (disabledWallCount > 0)
            {
                Debug.Log($"<color=#00FFAA>[Room2WallFixer]</color> untitled 側の重複壁・床メッシュ {disabledWallCount} 個のRendererを無効化しました (Z-fighting解消)。家具・小物はアクティブのまま維持されています。");
            }
        }

        // 4. 環境光（アンビエント）を部屋が暗くなりすぎない適正値に調整
        if (RenderSettings.ambientMode != AmbientMode.Flat || RenderSettings.ambientLight.maxColorComponent < 0.08f)
        {
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.12f, 0.10f, 0.18f); // 落ち着いたネオンスタジオの環境光
            RenderSettings.fog = false;
            modified = true;
            Debug.Log("[Room2WallFixer] 環境光 (Ambient Light) をスタジオに適した明るさに調整しました。");
        }

        // 5. Room 2 Lighting Rig の確認
        GameObject lightingRig = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == LightingRigName)
            {
                lightingRig = root;
                break;
            }
        }

        if (lightingRig != null && !lightingRig.activeSelf)
        {
            lightingRig.SetActive(true);
            EditorUtility.SetDirty(lightingRig);
            modified = true;
        }

        // 6. Room 2 Neon Bloom の重複を整理（1つ残す）
        List<GameObject> bloomObjects = new List<GameObject>();
        for (int i = 0; i < envRoot.transform.childCount; i++)
        {
            Transform child = envRoot.transform.GetChild(i);
            if (child.name == BloomName)
            {
                bloomObjects.Add(child.gameObject);
            }
        }
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == BloomName && !bloomObjects.Contains(root))
            {
                bloomObjects.Add(root);
            }
        }

        if (bloomObjects.Count > 1)
        {
            for (int i = 1; i < bloomObjects.Count; i++)
            {
                if (bloomObjects[i] != null)
                {
                    UnityEngine.Object.DestroyImmediate(bloomObjects[i]);
                    modified = true;
                }
            }
        }

        if (modified)
        {
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
        }

        if (shouldCloseScene)
        {
            EditorSceneManager.CloseScene(scene, true);
        }

        return modified;
    }
}
