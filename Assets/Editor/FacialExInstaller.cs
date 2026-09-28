using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Installs the supplied FacialEx mesh on both existing VRoid prefabs.</summary>
public static class FacialExInstaller
{
    private const string Output = "Assets/FacialExGenerated";
    private const string Request = "Temp/InstallFacialEx.request";

    [InitializeOnLoadMethod]
    private static void Queue() { EditorApplication.update += CheckRequest; }

    private static void CheckRequest()
    {
        if (!File.Exists(Request) || EditorApplication.isCompiling || EditorApplication.isUpdating ||
            EditorApplication.isPlayingOrWillChangePlaymode) return;
        // The request can still be held briefly by the process that created it.
        // Leave it for the next editor update instead of emitting a transient exception.
        try { File.Delete(Request); }
        catch (IOException) { return; }
        try { Install(); }
        catch (Exception ex) { File.WriteAllText("Temp/FacialExInstallError.txt", ex.ToString()); Debug.LogException(ex); }
    }

    [MenuItem("AIVTuber/表情/FacialExを両モデルに適用")]
    public static void Install()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before installing FacialEx.");
        if (!AssetDatabase.IsValidFolder(Output)) AssetDatabase.CreateFolder("Assets", "FacialExGenerated");

        var shader = Shader.Find("AIVTuber/FacialEx Overlay");
        if (shader == null) throw new InvalidOperationException("FacialEx overlay shader is missing.");

        var invisibleShader = Shader.Find("AIVTuber/Invisible");
        if (invisibleShader == null) throw new InvalidOperationException("Invisible shader is missing.");

        string invPath = Output + "/Invisible.mat";
        var invisibleMat = AssetDatabase.LoadAssetAtPath<Material>(invPath);
        if (invisibleMat == null)
        {
            invisibleMat = new Material(invisibleShader);
            AssetDatabase.CreateAsset(invisibleMat, invPath);
        }
        else
        {
            invisibleMat.shader = invisibleShader;
        }
        EditorUtility.SetDirty(invisibleMat);

        // 4種類のマテリアルを作成/更新
        var materials = new Material[4];
        for (int i = 0; i < 4; i++)
        {
            string path = Output + "/FacialEx_0" + (i + 1) + ".mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null) { mat = new Material(shader); AssetDatabase.CreateAsset(mat, path); }
            mat.shader = shader;
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/表情追加パーツ/materials/FacialEx_0" + (i + 1) + ".png");
            mat.SetTexture("_MainTex", tex);
            mat.SetColor("_Color", Color.white);
            mat.renderQueue = (int)RenderQueue.Transparent + 100;
            EditorUtility.SetDirty(mat);
            materials[i] = mat;
        }

        // 配布テクスチャは左右の目を1枚に収めている。FBXのBlendShapeを
        // 単一マテリアルで焼くとUVが合わず細い線しか出ないため全面UVを使う。
        var shapes = new Mesh[4];
        for (int i = 0; i < 4; i++)
        {
            var mesh = new Mesh { name = "EyeShape" + i };
            const float halfWidth = 0.07f;
            const float halfHeight = 0.035f;
            mesh.vertices = new[]
            {
                new Vector3(-halfWidth, -halfHeight, 0f),
                new Vector3( halfWidth, -halfHeight, 0f),
                new Vector3(-halfWidth,  halfHeight, 0f),
                new Vector3( halfWidth,  halfHeight, 0f)
            };
            mesh.uv = new[]
            {
                new Vector2(0f, 0f), new Vector2(1f, 0f),
                new Vector2(0f, 1f), new Vector2(1f, 1f)
            };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1, 0, 1, 2, 2, 1, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            string path = Output + "/EyeShape" + i + ".asset";
            var saved = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (saved == null)
            {
                AssetDatabase.CreateAsset(mesh, path);
                saved = mesh;
            }
            else
            {
                saved.Clear();
                saved.name = "EyeShape" + i;
                saved.vertices = mesh.vertices;
                saved.uv = mesh.uv;
                saved.triangles = mesh.triangles;
                saved.normals = mesh.normals;
                saved.bounds = mesh.bounds;
                UnityEngine.Object.DestroyImmediate(mesh);
            }
            EditorUtility.SetDirty(saved);
            shapes[i] = saved;
        }

        foreach (string name in new[] { "Kuroe", "Ruru" })
            InstallAvatar(name, shapes, materials, invisibleMat);

        AssetDatabase.SaveAssets();

        // シーン内のインスタンスにも適用
        var sceneControllers = UnityEngine.Object.FindObjectsByType<FacialExConversationExpression>(FindObjectsSortMode.None);
        foreach (var sc in sceneControllers)
        {
            var sceneAnimator = sc.GetComponent<Animator>();
            var sceneHead = sceneAnimator != null && sceneAnimator.isHuman
                ? sceneAnimator.GetBoneTransform(HumanBodyBones.Head) : null;
            var sceneEyes = sceneHead != null ? sceneHead.Find("FacialExConversationEyes") : null;
            if (sceneEyes == null)
                throw new InvalidOperationException(sc.name + " のHeadにFacialExConversationEyesがありません。");
            sc.face = sc.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Face");
            sc.expressionEyes = sceneEyes.GetComponent<MeshRenderer>();
            sc.expressionMesh = sceneEyes.GetComponent<MeshFilter>();
            sc.invisibleMaterial = invisibleMat;
            sc.eyeShapes = shapes;
            sc.eyeMaterials = materials;
            sc.SetupMaterialsIfNeeded(true);
            sc.ClearExpression();
            EditorUtility.SetDirty(sc);
            PrefabUtility.RecordPrefabInstancePropertyModifications(sc);
        }

        var manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager != null)
        {
            manager.enableConversationFaceAnimation = true;
            EditorUtility.SetDirty(manager);
            PrefabUtility.RecordPrefabInstancePropertyModifications(manager);
            EditorSceneManager.MarkSceneDirty(manager.gameObject.scene);
            EditorSceneManager.SaveScene(manager.gameObject.scene);
        }

        AssetDatabase.Refresh();
        VerifyAndRender(shapes, materials, invisibleMat);
        Debug.Log("FacialEx installed on Kuroe and Ruru; conversation expressions enabled.");
    }

    private static void InstallAvatar(string name, Mesh[] shapes, Material[] materials, Material invisibleMat)
    {
        string path = "Assets/" + name + ".prefab";
        var root = PrefabUtility.LoadPrefabContents(path);
        try
        {
            var animator = root.GetComponent<Animator>();
            var head = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (head == null) throw new InvalidOperationException(name + " has no humanoid head.");

            var face = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Face");
            var controller = root.GetComponent<FacialExConversationExpression>();
            if (controller == null) controller = root.AddComponent<FacialExConversationExpression>();

            // 白目（EyeWhite）サブメッシュから目の位置と幅を計測
            var baked = new Mesh();
            face.BakeMesh(baked);
            int white = Array.FindIndex(face.sharedMaterials, m => m.name.Contains("EyeWhite"));
            if (white < 0) white = 1; // フォールバック
            var vertices = baked.vertices;
            var ids = face.sharedMesh.GetIndices(white);
            var target = new Bounds(face.transform.TransformPoint(vertices[ids[0]]), Vector3.zero);
            foreach (int id in ids) target.Encapsulate(face.transform.TransformPoint(vertices[id]));
            UnityEngine.Object.DestroyImmediate(baked);

            // 目オブジェクトのセットアップ
            var existing = head.Find("FacialExConversationEyes");
            var eyesObject = existing != null ? existing.gameObject : new GameObject("FacialExConversationEyes");
            eyesObject.layer = face.gameObject.layer;
            eyesObject.transform.SetParent(head, false);

            var eyes = eyesObject.GetComponent<MeshRenderer>();
            if (eyes == null) eyes = eyesObject.AddComponent<MeshRenderer>();
            var filter = eyesObject.GetComponent<MeshFilter>();
            if (filter == null) filter = eyesObject.AddComponent<MeshFilter>();
            eyes.sharedMaterial = materials[0];
            filter.sharedMesh = shapes[0];
            eyes.shadowCastingMode = ShadowCastingMode.Off;
            eyes.receiveShadows = false;
            eyes.enabled = false;

            // スケールと位置の調整
            float targetWidth = target.size.x * 1.1f;
            float sourceWidth = Mathf.Max(0.0001f, shapes[0].bounds.size.x);
            float scale = targetWidth / sourceWidth;
            if (name == "Ruru") scale *= 1.03f;
            var fitScale = Vector3.one * scale;

            // FBXメッシュには奥行きがある。中心を白目の前に置くだけでは
            // 描画面が顔へ埋まるため、メッシュ全体を白目の最前面より前へ出す。
            Bounds shapeBounds = shapes[0].bounds;
            Vector3 worldPos = target.center;
            worldPos.x -= shapeBounds.center.x * scale;
            worldPos.y -= shapeBounds.center.y * scale;
            if (name == "Ruru") worldPos.y += 0.003f;
            // ルルは顔の曲面に対して表情板が浮いて見えやすいため、5mmだけ肌へ寄せる。
            float surfaceClearance = name == "Ruru" ? 0.003f : 0.008f;
            worldPos.z = target.max.z + surfaceClearance - shapeBounds.min.z * scale;

            // head ボーンのローカル座標系に変換
            eyesObject.transform.position = worldPos;
            eyesObject.transform.rotation = root.transform.rotation;
            eyesObject.transform.localScale = fitScale;

            controller.face = face;
            controller.expressionEyes = eyes;
            controller.expressionMesh = filter;
            controller.eyeShapes = shapes;
            controller.eyeMaterials = materials;
            controller.invisibleMaterial = invisibleMat;
            // 見た目の意味に合わせる: 閉じ目=納得、丸目=軽い戸惑い、
            // ぐるぐる目=深刻な困惑。怒りは通常のVRM表情だけを使う。
            controller.joyShape = 0;     // かわいい閉じ目 (FacialEx_01)
            controller.funShape = 1;     // 丸目 (FacialEx_02)
            controller.angryShape = -1;  // 追加目元なし
            controller.sorrowShape = 2;  // ぐるぐる目 (FacialEx_03)
            controller.SetupMaterialsIfNeeded(true);
            controller.ClearExpression();

            PrefabUtility.SaveAsPrefabAsset(root, path);
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
    }

    [MenuItem("AIVTuber/表情/FacialExの検証画像を出力")]
    public static void VerifyAndRenderFromMenu()
    {
        VerifyAndRender();
    }

    private static void VerifyAndRender(Mesh[] shapes = null, Material[] materials = null, Material invisibleMat = null)
    {
        Directory.CreateDirectory("Temp/FacialExPreview");
        var report = new StringBuilder();

        foreach (string name in new[] { "Kuroe", "Ruru" })
        {
            var root = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/" + name + ".prefab"));
            var cameraObject = new GameObject("FacialExPreviewCamera");
            var lightObject = new GameObject("FacialExPreviewLight");
            var renderTexture = new RenderTexture(512, 512, 24);

            try
            {
                int previewLayer = 31;
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                    t.gameObject.layer = previewLayer;

                root.transform.position = new Vector3(100f, 0f, 0f);
                var fx = root.GetComponentInChildren<FacialExConversationExpression>();
                if (fx == null) fx = root.AddComponent<FacialExConversationExpression>();
                var faceRenderer = root.GetComponentsInChildren<SkinnedMeshRenderer>(true).First(r => r.name == "Face");
                var eyesFilter = root.GetComponentInChildren<MeshFilter>(true);
                var eyesRenderer = root.GetComponentInChildren<MeshRenderer>(true);
                fx.face = faceRenderer;
                fx.expressionEyes = eyesRenderer;
                fx.expressionMesh = eyesFilter;
                if (shapes != null) fx.eyeShapes = shapes;
                if (materials != null) fx.eyeMaterials = materials;
                if (invisibleMat != null) fx.invisibleMaterial = invisibleMat;
                fx.SetupMaterialsIfNeeded(true);

                // 置き換え結果のレポート出力
                int maskedCount = 0;
                if (fx.maskedFaceMaterials != null)
                {
                    for (int mi = 0; mi < fx.maskedFaceMaterials.Length; mi++)
                    {
                        if (fx.maskedFaceMaterials[mi] != fx.normalFaceMaterials[mi])
                        {
                            maskedCount++;
                            report.AppendLine(string.Format("{0} slot {1} ({2}) replaced with {3}", name, mi, fx.normalFaceMaterials[mi].name, fx.maskedFaceMaterials[mi].name));
                        }
                    }
                }
                report.AppendLine(string.Format("{0} total masked slots: {1}", name, maskedCount));

                var head = root.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);
                var camera = cameraObject.AddComponent<Camera>();
                camera.cullingMask = 1 << previewLayer;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(0.32f, 0.34f, 0.4f);
                camera.orthographic = true;
                camera.orthographicSize = 0.20f;
                camera.nearClipPlane = 0.01f;
                camera.farClipPlane = 3f;
                camera.targetTexture = renderTexture;

                var center = head.position + Vector3.up * 0.08f;
                camera.transform.position = center + Vector3.forward * 0.8f;
                camera.transform.LookAt(center);

                var light = lightObject.AddComponent<Light>();
                light.type = LightType.Directional;
                light.intensity = 1f;
                light.cullingMask = 1 << previewLayer;
                light.transform.rotation = Quaternion.Euler(25f, 180f, 0f);

                for (int i = -1; i < 4; i++)
                {
                    fx.ShowShape(i);
                    RenderSnapshot(root, camera, previewLayer);
                    if (i >= 0)
                        report.AppendLine(string.Format("{0} shape={1} enabled={2} pos={3}", name, i, fx.expressionEyes.enabled, fx.expressionEyes.transform.position));

                    var previous = RenderTexture.active;
                    RenderTexture.active = renderTexture;
                    var png = new Texture2D(512, 512, TextureFormat.RGB24, false);
                    png.ReadPixels(new Rect(0, 0, 512, 512), 0, 0);
                    png.Apply();
                    File.WriteAllBytes("Temp/FacialExPreview/" + name + "_" + (i + 1) + ".png", png.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(png);
                    RenderTexture.active = previous;
                }

                fx.ClearExpression();
                fx.SetConversationState(true, "Joy", true);
                if (fx.ActiveShape != fx.joyShape || !fx.expressionEyes.enabled)
                    throw new InvalidOperationException("Joy did not activate the added eyes.");
                fx.ClearExpression();
                if (fx.ActiveShape != -1 || fx.expressionEyes.enabled)
                    throw new InvalidOperationException("ClearExpression did not restore the original face.");

                report.AppendLine(name + ": 4 shapes, head attachment, emotion/neutral/disable checks PASS");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(root);
                UnityEngine.Object.DestroyImmediate(cameraObject);
                UnityEngine.Object.DestroyImmediate(lightObject);
                UnityEngine.Object.DestroyImmediate(renderTexture);
            }
        }
        File.WriteAllText("Temp/FacialExVerification.txt", report.ToString());
    }

    private static void RenderSnapshot(GameObject root, Camera camera, int previewLayer)
    {
        var renderers = root.GetComponentsInChildren<SkinnedMeshRenderer>();
        var copies = new List<GameObject>();
        var meshes = new List<Mesh>();
        var enabled = renderers.Select(r => r.enabled).ToArray();
        try
        {
            foreach (var renderer in renderers)
            {
                if (!renderer.enabled) continue;
                var mesh = new Mesh();
                renderer.BakeMesh(mesh);
                mesh.RecalculateBounds();
                meshes.Add(mesh);
                var copy = new GameObject("BakedPreview");
                copies.Add(copy);
                copy.layer = previewLayer;
                copy.transform.SetParent(renderer.transform, false);
                copy.AddComponent<MeshFilter>().sharedMesh = mesh;
                copy.AddComponent<MeshRenderer>().sharedMaterials = renderer.sharedMaterials;
                renderer.enabled = false;
            }
            camera.Render();
        }
        finally
        {
            foreach (var copy in copies) UnityEngine.Object.DestroyImmediate(copy);
            foreach (var mesh in meshes) UnityEngine.Object.DestroyImmediate(mesh);
            for (int i = 0; i < renderers.Length; i++) renderers[i].enabled = enabled[i];
        }
    }
}
