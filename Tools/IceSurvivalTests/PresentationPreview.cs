using System;
using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using TMPro;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

// Copied to the isolated test project's Assets/Editor directory by Preview.ps1.
[InitializeOnLoad]
public static class IceSurvivalPreview
{
    static IceSurvivalPreview() { EditorApplication.playModeStateChanged += OnPlay; }
    public static void Resume()
    {
        EditorSceneManager.OpenScene("Assets/Preview.unity");
        SessionState.SetBool("IcePreview.Active", true);
        EditorApplication.EnterPlaymode();
    }
    public static void RefreshPreview()
    {
        EditorSceneManager.OpenScene("Assets/Preview.unity");
        Material ice = AssetDatabase.LoadAssetAtPath<Material>("Assets/PreviewIce.mat");
        ice.shader = Shader.Find("IceSurvival/Frosted Ice");
        ice.SetColor("_EmissionColor", new Color(0.015f,0.04f,0.06f));
        foreach (var participant in UnityEngine.Object.FindObjectsByType<IceSurvivalParticipant>(FindObjectsSortMode.None))
        {
            Animator animator = participant.GetComponent<Animator>();
            if (!animator.isHuman) throw new Exception("Imported preview avatar is not humanoid.");
            if (participant.GetComponentInChildren<Renderer>() != null) continue;
            // Mixamo animation-only FBX: draw a simple rig proxy on the animated bones.
            Material tint = AssetDatabase.LoadAssetAtPath<Material>(participant.name.StartsWith("Kuroe") ? "Assets/Player0.mat" : "Assets/Player1.mat");
            foreach (HumanBodyBones bone in new[] {HumanBodyBones.Head, HumanBodyBones.Chest, HumanBodyBones.Hips,
                HumanBodyBones.LeftUpperArm, HumanBodyBones.RightUpperArm, HumanBodyBones.LeftLowerArm, HumanBodyBones.RightLowerArm,
                HumanBodyBones.LeftUpperLeg, HumanBodyBones.RightUpperLeg, HumanBodyBones.LeftLowerLeg, HumanBodyBones.RightLowerLeg})
            {
                Transform joint = animator.GetBoneTransform(bone); if (joint == null) continue;
                GameObject proxy = GameObject.CreatePrimitive(bone == HumanBodyBones.Head ? PrimitiveType.Sphere : PrimitiveType.Capsule);
                UnityEngine.Object.DestroyImmediate(proxy.GetComponent<Collider>());
                proxy.transform.SetParent(joint, false);
                proxy.transform.localScale = bone == HumanBodyBones.Head ? Vector3.one * 0.22f : new Vector3(0.12f, 0.14f, 0.12f);
                proxy.GetComponent<Renderer>().sharedMaterial = tint;
            }
        }
        AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene());
        SessionState.SetBool("IcePreview.Active", true);
        EditorApplication.EnterPlaymode();
    }
    public static void Build()
    {
        var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
        AssetDatabase.CreateAsset(renderer, "Assets/PreviewRenderer.asset");
        var pipeline = UniversalRenderPipelineAsset.Create(renderer);
        AssetDatabase.CreateAsset(pipeline, "Assets/PreviewPipeline.asset");
        GraphicsSettings.defaultRenderPipeline = pipeline; QualitySettings.renderPipeline = pipeline;
        AnimatorController.CreateAnimatorControllerAtPath("Assets/KuroeAnim.controller");
        AnimatorController.CreateAnimatorControllerAtPath("Assets/RuruAnim.controller");
        IceSurvivalAnimatorSetup.Setup();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        GameObject root = new GameObject("Ice Survival");
        var board = root.AddComponent<IceSurvivalManager>();
        GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube); floor.name = "Tile Source";
        floor.transform.localScale = new Vector3(0.95f, 0.18f, 0.95f); floor.SetActive(false);
        var ice = new Material(Shader.Find("Universal Render Pipeline/Lit")); ice.SetColor("_BaseColor", new Color(0.22f, 0.48f, 0.62f)); ice.SetFloat("_Smoothness", 0.4f);
        floor.GetComponent<Renderer>().sharedMaterial = ice; AssetDatabase.CreateAsset(ice, "Assets/PreviewIce.mat");
        Set(board, "tileMaterial", ice); Set(board, "playRounds", true); Set(board, "collapseInterval", 0.65f); Set(board, "warningDuration", 1.85f);
        Set(board, "warningEmission", new Color(2f, 0.09f, 0.025f));
        var magma = new Material(Shader.Find("IceSurvival/Abyss")); AssetDatabase.CreateAsset(magma, "Assets/PreviewMagma.mat"); Set(board, "magmaMaterial", magma);
        for (int i = 0; i < 2; i++)
        {
            GameObject model = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/X Bot@Idle.fbx"));
            model.name = i == 0 ? "Kuroe preview rig" : "Ruru preview rig";
            model.transform.position = board.GetTileSpawnPosition(i == 0 ? 2 : 5, 4);
            Animator animator = model.GetComponent<Animator>();
            animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(i == 0 ? "Assets/KuroeAnim.controller" : "Assets/RuruAnim.controller");
            Material color = new Material(ice); color.SetColor("_BaseColor", i == 0 ? new Color(0.25f, 0.85f, 1f) : new Color(1f, 0.22f, 0.5f));
            AssetDatabase.CreateAsset(color, $"Assets/Player{i}.mat");
            foreach (Renderer body in model.GetComponentsInChildren<Renderer>()) body.sharedMaterials = body.sharedMaterials.Select(_ => color).ToArray();
            var participant = model.AddComponent<IceSurvivalParticipant>(); participant.Configure(board);
            Set(participant, "animator", animator);
            model.AddComponent<AICharacterController>().Configure(board);
            Set(board, i == 0 ? "character1" : "character2", model.transform);
        }
        var view = root.AddComponent<IceSurvivalArenaView>(); view.Configure(board);
        Set(view, "hudFont", AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset"));
        var accent = new Material(Shader.Find("Universal Render Pipeline/Unlit")); AssetDatabase.CreateAsset(accent, "Assets/Accent.mat"); Set(view, "accentMaterial", accent);
        GameObject cameraObject = new GameObject("Preview Camera"); Camera camera = cameraObject.AddComponent<Camera>(); cameraObject.tag = "MainCamera"; camera.fieldOfView = 52f;
        cameraObject.AddComponent<UniversalAdditionalCameraData>(); cameraObject.AddComponent<AudioListener>();
        AssetDatabase.SaveAssets(); EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), "Assets/Preview.unity");
        SessionState.SetBool("IcePreview.Active", true);
        EditorApplication.EnterPlaymode();
    }
    private static bool capturedEarly, capturedLate;
    private static double deadline;
    private static void OnPlay(PlayModeStateChange state)
    {
        if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool("IcePreview.Active", false)) return;
        Debug.Log("[IcePreview] Starting physical match and graphics capture.");
        var board = UnityEngine.Object.FindFirstObjectByType<IceSurvivalManager>();
        foreach (var participant in UnityEngine.Object.FindObjectsByType<IceSurvivalParticipant>(FindObjectsSortMode.None)) participant.EnterGame();
        board.StartGame();
        board.KuroeScore = 8;
        board.RuruScore = 6;
        Camera camera = Camera.main; camera.aspect = 9f / 16f;
        board.GetComponent<IceSurvivalArenaView>().Present(camera);
        Vector3 target = board.GetPlayerPosition(0);
        camera.transform.position = target + new Vector3(0f, 2.2f, -3.4f);
        camera.transform.LookAt(target + Vector3.up * 0.75f);
        if (RenderSettings.skybox == null || !RenderSettings.skybox.shader.isSupported ||
            RenderSettings.skybox.shader.name != "IceSurvival/Galaxy Sky")
            throw new Exception("Galaxy panorama was not loaded or the shader is unsupported.");
        deadline = EditorApplication.timeSinceStartup + 50;
        EditorApplication.update += Capture;
    }
    private static void Capture()
    {
        var board = UnityEngine.Object.FindFirstObjectByType<IceSurvivalManager>();
        if (board == null) return;
        Vector3 target = board.GetPlayerPosition(0);
        Camera.main.transform.position = target + new Vector3(0f, 2.2f, -3.4f);
        Camera.main.transform.LookAt(target + Vector3.up * 0.75f);
        if (!capturedEarly && board.RoundElapsed > 3) { Screenshot("preview-early.png"); capturedEarly = true; }
        if (board.RoundElapsed > 5 && board.State == IceRoundState.Playing)
        {
            var loser = UnityEngine.Object.FindObjectsByType<IceSurvivalParticipant>(FindObjectsSortMode.None)
                .First(p => p.name.StartsWith("Ruru"));
            loser.GetComponent<Rigidbody>().position = new Vector3(0, board.DefeatHeight - 2f, 0);
        }
        if (!capturedLate && board.State == IceRoundState.Result && board.StateSeconds < 3f)
        {
            var audio = board.transform.Find("Victory Audio").GetComponent<AudioSource>();
            if (Resources.Load<AudioClip>("IceVictory") == null || !audio.isPlaying)
                throw new Exception("Victory audio did not start.");
            Screenshot("preview-late.png"); capturedLate = true;
        }
        if (capturedLate || EditorApplication.timeSinceStartup > deadline)
        {
            EditorApplication.update -= Capture;
            File.WriteAllText("preview-result.txt", $"Early={capturedEarly} Late={capturedLate} Round={board.RoundNumber} State={board.State}");
            EditorApplication.Exit(capturedLate ? 0 : 1);
        }
    }
    private static void Screenshot(string path)
    {
        Camera camera = Camera.main;
        RenderTexture rt = new RenderTexture(720, 1280, 24); rt.Create();
        foreach (Canvas canvas in UnityEngine.Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        { canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 0.5f; }
        camera.targetTexture = rt; Canvas.ForceUpdateCanvases();
        RenderPipeline.SubmitRenderRequest(camera, new UniversalRenderPipeline.SingleCameraRequest { destination = rt });
        RenderTexture previous = RenderTexture.active; RenderTexture.active = rt;
        Texture2D texture = new Texture2D(720, 1280, TextureFormat.RGB24, false); texture.ReadPixels(new Rect(0, 0, 720, 1280), 0, 0); texture.Apply();
        File.WriteAllBytes(path, texture.EncodeToPNG());
        RenderTexture.active = previous; camera.targetTexture = null; rt.Release(); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(texture);
    }
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
}
