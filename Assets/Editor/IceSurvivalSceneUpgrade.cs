using System.Collections.Generic;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class IceSurvivalSceneUpgrade
{
    [MenuItem("Tools/AIVTuber/Ice Survival/Upgrade Scene")]
    public static void UpgradeScene() => PhaseSystemSceneSetup.ExecuteSetup(true);

    [MenuItem("Tools/AIVTuber/Ice Survival/Start Game Now")]
    public static void StartNow() => Object.FindFirstObjectByType<PhaseManager>()?.StartPhaseLoop(StreamPhase.GamePhase);

    [MenuItem("Tools/AIVTuber/Ice Survival/Return to Chat")]
    public static void ReturnToChat() => Object.FindFirstObjectByType<PhaseManager>()?.StartPhaseLoop(StreamPhase.RestPhase);

    [MenuItem("Tools/AIVTuber/Ice Survival/Start Game Now", true)]
    [MenuItem("Tools/AIVTuber/Ice Survival/Return to Chat", true)]
    public static bool CanControl() => EditorApplication.isPlaying && Object.FindFirstObjectByType<PhaseManager>() != null;

    [MenuItem("Tools/AIVTuber/Ice Survival/[Test] ギフト妨害：クロエに爆弾投下！")]
    public static void TestBombKuroe() => Object.FindFirstObjectByType<IceSurvivalManager>()?.TriggerBombInterference(0, "ギフト視聴者");

    [MenuItem("Tools/AIVTuber/Ice Survival/[Test] ギフト妨害：ルルに爆弾投下！")]
    public static void TestBombRuru() => Object.FindFirstObjectByType<IceSurvivalManager>()?.TriggerBombInterference(1, "ギフト視聴者");

    [MenuItem("Tools/AIVTuber/Ice Survival/[Test] ギフト妨害：クロエに爆弾投下！", true)]
    [MenuItem("Tools/AIVTuber/Ice Survival/[Test] ギフト妨害：ルルに爆弾投下！", true)]
    public static bool CanTestGift() => EditorApplication.isPlaying && Object.FindFirstObjectByType<IceSurvivalManager>() != null;

    [MenuItem("Tools/AIVTuber/Ice Survival/Upgrade Scene", true)]
    public static bool CanUpgrade() => !EditorApplication.isPlayingOrWillChangePlaymode;
    public static void Apply(Scene scene, IceSurvivalManager board, PhaseManager phase, Animator first, Animator second, Camera camera)
    {
        bool firstUpgrade = board.GetComponent<IceSurvivalArenaView>() == null;
        var view = board.GetComponent<IceSurvivalArenaView>();
        if (view == null) view = board.gameObject.AddComponent<IceSurvivalArenaView>();
        var so = new SerializedObject(view);
        so.FindProperty("board").objectReferenceValue = board;
        so.FindProperty("hudFont").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
        so.FindProperty("accentMaterial").objectReferenceValue = Material("IceAccent", "Universal Render Pipeline/Unlit", new Color(0.3f, 0.9f, 1));
        SerializedProperty emberMaterial = so.FindProperty("emberMaterial");
        if (emberMaterial != null)
            emberMaterial.objectReferenceValue = Material("IceEmbers", "Universal Render Pipeline/Particles/Unlit", new Color(1, 0.2f, 0.025f));
        so.FindProperty("useColorfulSpace").boolValue = true;
        so.ApplyModifiedPropertiesWithoutUndo();
        var boardSo = new SerializedObject(board);
        boardSo.FindProperty("playRounds").boolValue = true;
        boardSo.FindProperty("roundTimeLimit").floatValue = 180f;
        boardSo.FindProperty("collapseInterval").floatValue = 0.65f;
        boardSo.FindProperty("warningDuration").floatValue = 1.85f;
        boardSo.FindProperty("warningEmission").colorValue = new Color(3.5f, 0.12f, 0.03f);
        boardSo.FindProperty("magmaMaterial").objectReferenceValue = Material("IceAbyss", "IceSurvival/Abyss", new Color(1.8f, 0.45f, 0.05f, 1f));
        boardSo.ApplyModifiedPropertiesWithoutUndo();

        Material ice = AssetDatabase.LoadAssetAtPath<Material>("Assets/IceSurvival/Mat_IceTile.mat");
        if (ice != null)
        {
            Shader frost = Shader.Find("IceSurvival/Frosted Ice");
            if (frost != null) ice.shader = frost;
            ice.SetColor("_BaseColor", new Color(0.06f, 0.07f, 0.09f, 1f)); // 重厚な黒タイル
            ice.SetColor("_RimColor", new Color(0.18f, 0.55f, 0.85f, 1f)); // クールなサイバーエッジ
            ice.SetColor("_EmissionColor", Color.black);
            if (ice.HasProperty("_Smoothness")) ice.SetFloat("_Smoothness", 0.7f);
            ice.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(ice);
        }
        foreach (string name in new[] { "CyberpunkPillars", "IceSurvival_BackgroundParticles" })
        {
            Transform legacy = board.transform.Find(name);
            if (legacy == null) continue;
            foreach (ParticleSystem particles in legacy.GetComponentsInChildren<ParticleSystem>(true))
            {
                particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                var velocity = particles.velocityOverLifetime;
                velocity.enabled = false;
            }
            legacy.gameObject.SetActive(false);
        }
        Unity.AI.Navigation.NavMeshSurface oldSurface = board.GetComponent<Unity.AI.Navigation.NavMeshSurface>();
        if (oldSurface != null) oldSurface.enabled = false;
        SetupPlayer(first, board, 0);
        SetupPlayer(second, board, 1);
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == "SplitSecondCamera") root.SetActive(false);
        if (camera != null) camera.rect = new Rect(0, 0, 1, 1);
        IceSurvivalAnimatorSetup.Setup();
    }
    private static void SetupPlayer(Animator animator, IceSurvivalManager board, int index)
    {
        if (animator == null) return;
        var participant = animator.GetComponent<IceSurvivalParticipant>();
        if (participant == null) participant = animator.gameObject.AddComponent<IceSurvivalParticipant>();
        var ai = animator.GetComponent<AICharacterController>();
        if (ai == null) ai = animator.gameObject.AddComponent<AICharacterController>();
        Rigidbody body = animator.GetComponent<Rigidbody>();
        body.isKinematic = true;
        var oldAgent = animator.GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (oldAgent != null) oldAgent.enabled = false;
        var pso = new SerializedObject(participant);
        pso.FindProperty("board").objectReferenceValue = board;
        pso.FindProperty("jumpSound").objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/mario-bros-jump.mp3");
        pso.FindProperty("jumpSoundVolume").floatValue = 0.8f;
        List<Behaviour> rest = new List<Behaviour>();
        CharacterMover mover = animator.GetComponent<CharacterMover>(); if (mover != null) rest.Add(mover);
        RuruPhoneDrinkAfk afk = animator.GetComponent<RuruPhoneDrinkAfk>(); if (afk != null) rest.Add(afk);
        SerializedProperty array = pso.FindProperty("restBehaviours"); array.arraySize = rest.Count;
        for (int i = 0; i < rest.Count; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = rest[i];
        Transform spawn = pso.FindProperty("spawnPoint").objectReferenceValue as Transform;
        if (spawn != null)
        {
            spawn.position = board.GetTileSpawnPosition(index == 0 ? board.GridSize / 3 : board.GridSize * 2 / 3, board.GridSize / 2);
            spawn.rotation = Quaternion.identity;
        }
        pso.ApplyModifiedPropertiesWithoutUndo();
        var aso = new SerializedObject(ai);
        aso.FindProperty("board").objectReferenceValue = board;
        aso.FindProperty("moveSpeed").floatValue = 2.7f;
        // クロエは左回りで素早く、ルルは右回りで少し慎重に判断する。
        aso.FindProperty("reactionTime").floatValue = index == 0 ? 0.11f : 0.16f;
        aso.FindProperty("jumpHeight").floatValue = 1.1f;
        aso.FindProperty("jumpForwardBoost").floatValue = 2.0f;
        aso.FindProperty("lateralPreference").floatValue = index == 0 ? -0.8f : 0.8f;
        aso.FindProperty("decisionOffset").floatValue = index == 0 ? 0.02f : 0.16f;
        aso.ApplyModifiedPropertiesWithoutUndo();
    }
    private static Material Material(string name, string shaderName, Color color)
    {
        string path = "Assets/IceSurvival/" + name + ".mat";
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        Shader shader = Shader.Find(shaderName);
        if (shader == null) return null;
        material = new Material(shader) { name = name };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }
}
