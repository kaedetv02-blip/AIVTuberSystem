using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.SceneManagement;
using UniVRM10;
using Object = UnityEngine.Object;

/// <summary>
/// SampleScene の Kuroe / Ruru（VRoid製 VRM 0.x）を、Blender製の新モデル（VRM 1.0）へ差し替える。
/// 旧モデルの位置・アニメーター・CharacterMover・AudioSource・SimpleLipSync・RuruPhoneDrinkAfk を引き継ぎ、
/// シーン内の旧モデルへの参照（AIManager など）を新モデルへ付け替える。旧プレハブ／旧VRMファイルは消さない。
/// メニュー: AIVTuber/モデルを新VRM(1.0)へ差し替え。未実行なら、スクリプト再読み込み後に自動で1回だけ実行する。
/// </summary>
public static class Vrm1ModelMigration
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string KuroeVrm = "Assets/Kuroe_catgirl.vrm";
    private const string RuruVrm = "Assets/Ruru_latest.vrm";
    private const string MarkerPath = "Library/Vrm1ModelMigration.done";

    private sealed class Swap
    {
        public string name;
        public string vrmPath;
        public Animator oldAnimator;
        public GameObject oldRoot;
        public GameObject newRoot;
        public Animator newAnimator;
        public AvatarFace face;
    }

    [InitializeOnLoadMethod]
    private static void AutoRun()
    {
        EditorApplication.delayCall += () =>
        {
            if (File.Exists(MarkerPath)) return;
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || EditorApplication.isUpdating) return;
            if (!File.Exists(KuroeVrm) || !File.Exists(RuruVrm)) return;
            Execute(false);
        };
    }

    [MenuItem("AIVTuber/モデルを新VRM(1.0)へ差し替え")]
    private static void Menu() => Execute(true);

    private static bool EnsureVrm10Import(string path)
    {
        AssetImporter importer = AssetImporter.GetAtPath(path);
        if (importer == null || importer.GetType().Name == "DefaultImporter")
        {
            // パッケージ導入前に作られた DefaultImporter の .meta を作り直し、VRM 1.0 インポーターで取り込む。
            string meta = path + ".meta";
            if (File.Exists(meta)) File.Delete(meta);
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            importer = AssetImporter.GetAtPath(path);
        }
        if (importer == null || importer.GetType().Name == "DefaultImporter")
        {
            Debug.LogWarning("[Vrm1ModelMigration] VRM 1.0 インポーターが見つかりません（パッケージ com.vrmc.vrm の導入待ち）: " + path);
            return false;
        }
        return AssetDatabase.LoadAssetAtPath<GameObject>(path) != null;
    }

    private static void Execute(bool manual)
    {
        try
        {
            if (!EnsureVrm10Import(KuroeVrm) || !EnsureVrm10Import(RuruVrm)) return;

            Scene scene = SceneManager.GetActiveScene();
            if (scene.path != ScenePath)
            {
                if (scene.isDirty && !manual)
                {
                    Debug.LogWarning("[Vrm1ModelMigration] 開いているシーンに未保存の変更があるため自動実行を見送りました。メニュー AIVTuber > モデルを新VRM(1.0)へ差し替え から実行してください。");
                    return;
                }
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            }
            else if (scene.isDirty && !manual)
            {
                Debug.LogWarning("[Vrm1ModelMigration] SampleScene に未保存の変更があるため自動実行を見送りました。保存後にメニューから実行してください。");
                return;
            }

            var swaps = new List<Swap>
            {
                new Swap { name = "Kuroe", vrmPath = KuroeVrm },
                new Swap { name = "Ruru", vrmPath = RuruVrm },
            };
            foreach (Swap s in swaps)
            {
                s.oldAnimator = FindOldAnimator(s.name);
                if (s.oldAnimator == null)
                {
                    Debug.LogError("[Vrm1ModelMigration] 旧モデルが見つかりません（差し替え済みの可能性）: " + s.name);
                    return;
                }
                s.oldRoot = s.oldAnimator.gameObject;
            }

            var map = new Dictionary<Object, Object>();
            foreach (Swap s in swaps) CreateNewModel(scene, s, map);

            RemapReferences(scene, swaps, map);

            // AIManager の表情窓口（型が VRMBlendShapeProxy → AvatarFace に変わったので明示的に設定する）
            AIManager ai = Object.FindFirstObjectByType<AIManager>();
            if (ai != null)
            {
                ai.kuroeFace = swaps[0].face;
                ai.ruruFace = swaps[1].face;
                EditorUtility.SetDirty(ai);
            }
            else Debug.LogWarning("[Vrm1ModelMigration] AIManager が見つかりません。kuroeFace / ruruFace を手動で設定してください。");

            foreach (Swap s in swaps) Object.DestroyImmediate(s.oldRoot);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            File.WriteAllText(MarkerPath, DateTime.Now.ToString("o"));
            Debug.Log("[Vrm1ModelMigration] 完了: Kuroe / Ruru を新VRM(1.0)へ差し替えて SampleScene を保存しました。");
        }
        catch (Exception e)
        {
            Debug.LogError("[Vrm1ModelMigration] 失敗（シーンは保存していません）: " + e);
        }
    }

    private static Animator FindOldAnimator(string name)
    {
        foreach (Animator a in Object.FindObjectsByType<Animator>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (a.gameObject.name == name && a.GetComponent<Vrm10Instance>() == null && a.GetComponent<AvatarFace>() == null)
                return a;
        }
        return null;
    }

    private static bool ShouldCopy(Type t)
    {
        if (t == typeof(Transform) || t == typeof(Animator)) return false;
        if (t == typeof(AudioSource) || t == typeof(Rigidbody)) return true;
        string ns = t.Namespace ?? "";
        if (ns.StartsWith("VRM") || ns.StartsWith("UniVRM") || ns.StartsWith("UniGLTF") || ns.StartsWith("UniHumanoid")) return false;
        if (ns != "") return false;
        // 旧 VRM0 用のまばたき・差分PNG表情は新モデルでは不要（AvatarFace が代替）。
        return t.Name != "Blinker" && t.Name != "FacialExConversationExpression";
    }

    private static void CreateNewModel(Scene scene, Swap s, Dictionary<Object, Object> map)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(s.vrmPath);
        GameObject oldGo = s.oldRoot;
        GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
        go.name = s.name;
        go.transform.SetParent(oldGo.transform.parent, false);
        go.transform.SetPositionAndRotation(oldGo.transform.position, oldGo.transform.rotation);
        go.layer = oldGo.layer;
        go.SetActive(oldGo.activeSelf);
        go.transform.SetSiblingIndex(oldGo.transform.GetSiblingIndex() + 1);

        Animator na = go.GetComponent<Animator>();
        if (na == null) na = go.AddComponent<Animator>();
        Animator oa = s.oldAnimator;
        na.runtimeAnimatorController = oa.runtimeAnimatorController;
        na.applyRootMotion = oa.applyRootMotion;
        na.updateMode = oa.updateMode;
        na.cullingMode = oa.cullingMode;

        foreach (Component c in oldGo.GetComponents<Component>())
        {
            if (c == null || !ShouldCopy(c.GetType())) continue;
            if (!ComponentUtility.CopyComponent(c)) continue;
            ComponentUtility.PasteComponentAsNew(go);
            Component pasted = go.GetComponent(c.GetType());
            if (pasted != null) map[c] = pasted;
        }

        AvatarFace face = go.GetComponent<AvatarFace>();
        if (face == null) face = go.AddComponent<AvatarFace>();
        face.vrm = go.GetComponent<Vrm10Instance>();
        SimpleLipSync lip = go.GetComponent<SimpleLipSync>();
        if (lip != null) lip.faceProxy = face;

        map[oldGo] = go;
        map[oldGo.transform] = go.transform;
        map[oa] = na;
        foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones)))
        {
            if (b == HumanBodyBones.LastBone) continue;
            Transform ot = oa.GetBoneTransform(b);
            Transform nt = na.GetBoneTransform(b);
            if (ot != null && nt != null) map[ot] = nt;
        }

        s.newRoot = go;
        s.newAnimator = na;
        s.face = face;
        Transform oh = oa.GetBoneTransform(HumanBodyBones.Head), nh = na.GetBoneTransform(HumanBodyBones.Head);
        if (oh != null && nh != null)
            Debug.Log($"[Vrm1ModelMigration] {s.name}: 頭の高さ 旧 {oh.position.y - oldGo.transform.position.y:F2}m / 新 {nh.position.y - go.transform.position.y:F2}m");
    }

    private static bool IsUnder(Object o, GameObject root)
    {
        Transform t = o is Component c ? c.transform : (o is GameObject g ? g.transform : null);
        return t != null && t.IsChildOf(root.transform);
    }

    private static void RemapReferences(Scene scene, List<Swap> swaps, Dictionary<Object, Object> map)
    {
        int remapped = 0, unresolved = 0;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            foreach (MonoBehaviour mb in root.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (mb == null) continue;
                bool skip = false;
                foreach (Swap s in swaps)
                {
                    if (mb.transform.IsChildOf(s.oldRoot.transform)) { skip = true; break; }
                    // 新モデル内部（メッシュ・ボーン）のコンポーネントは対象外。ルート直下のものだけ付け替える。
                    if (mb.transform != s.newRoot.transform && mb.transform.IsChildOf(s.newRoot.transform)) { skip = true; break; }
                }
                if (skip) continue;

                var so = new SerializedObject(mb);
                SerializedProperty it = so.GetIterator();
                bool changed = false;
                while (it.NextVisible(true))
                {
                    if (it.propertyType != SerializedPropertyType.ObjectReference) continue;
                    Object v = it.objectReferenceValue;
                    if (v == null) continue;
                    if (map.TryGetValue(v, out Object nv)) { it.objectReferenceValue = nv; changed = true; remapped++; continue; }
                    foreach (Swap s in swaps)
                    {
                        if (IsUnder(v, s.oldRoot))
                        {
                            unresolved++;
                            Debug.LogWarning($"[Vrm1ModelMigration] 付け替え先がない参照: {mb.GetType().Name}.{it.propertyPath} → {v.name}（旧モデル内）");
                            break;
                        }
                    }
                }
                if (changed) so.ApplyModifiedPropertiesWithoutUndo();
            }
        }
        Debug.Log($"[Vrm1ModelMigration] 参照の付け替え: {remapped} 件 / 付け替え先なし: {unresolved} 件");
    }
}
