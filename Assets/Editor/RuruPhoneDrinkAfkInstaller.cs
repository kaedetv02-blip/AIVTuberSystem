using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// One-time editor setup for Ruru's seated phone-and-drink AFK animation.
/// Only the motion FBX under Actorcore's Motion folder is used; the Actor dummy
/// is intentionally never placed in the scene.
/// </summary>
public static class RuruPhoneDrinkAfkInstaller
{
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string ControllerPath = "Assets/RuruAnim.controller";
    private const string MotionPath = "Assets/Actorcore-Unity-0808-181873/Motion/sit-drinkusephone-f.fbx";
    private const string MotionAvatarSourcePath = "Assets/Actorcore-Unity-0808-181873/Actor/motion-dummy-female-643083/motion-dummy-female-643083.fbx";
    // ActorCore exports a separate bind-pose clip named "0_T-Pose" in the same
    // FBX.  This is the actual authored seated animation and must be selected
    // explicitly instead of taking the first AnimationClip sub-asset.
    private const string MotionClipName = "sit-drinkusephone-f";
    private const string PhonePath = "Assets/PURUPURU_IPhone_14_Pro/fbx/IPhone 14 pro.fbx";
    private const string DrinkPath = "Assets/monster-energy-can-outdated/source/MonsterCan.fbx";
    private const string PoseSettingsPath = "Assets/Resources/RuruPhoneDrinkAfkPoseSettings.asset";
    private const string SittingStateName = "Sitting Idle";
    private const string AfkStateName = "Ruru Phone Drink AFK";
    private const string AfkParameterName = "IsRuruPhoneDrinkAfk";
    private const string AutoInstallSessionKey = "AIVTuber.RuruPhoneDrinkAfk.Installed.V7";

    [InitializeOnLoadMethod]
    private static void QueueAutomaticInstall()
    {
        if (SessionState.GetBool(AutoInstallSessionKey, false)) return;
        EditorApplication.update += InstallWhenEditorIsReady;
    }

    private static void InstallWhenEditorIsReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;

        EditorApplication.update -= InstallWhenEditorIsReady;
        try
        {
            Install();
            Debug.Log("Ruru's seated phone-and-drink AFK animation was installed (Humanoid + Loop). ");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            SessionState.SetBool(AutoInstallSessionKey, true);
        }
    }

    [MenuItem("AIVTuber/Install Ruru Phone & Drink AFK")]
    public static void InstallFromMenu()
    {
        Install();
        Debug.Log("Ruru's seated phone-and-drink AFK animation was installed (Humanoid + Loop). ");
    }

    public static void InstallFromCommandLine()
    {
        Install();
    }

    private static void Install()
    {
        AssetDatabase.Refresh();
        AnimationClip afkMotion = ConfigureMotionAsHumanoidLoop();
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) throw new InvalidOperationException("Ruru Animator Controller was not found.");

        ConfigureAnimator(controller, afkMotion);

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            if (scene.isDirty)
            {
                throw new InvalidOperationException("Save the current scene before installing the Ruru AFK setup.");
            }

            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        GameObject ruru = GameObject.Find("Ruru");
        if (ruru == null) throw new InvalidOperationException("Ruru was not found in SampleScene.");

        Animator ruruAnimator = ruru.GetComponentInChildren<Animator>();
        if (ruruAnimator == null) throw new InvalidOperationException("Ruru Animator was not found.");

        RuruPhoneDrinkAfk afk = ruru.GetComponent<RuruPhoneDrinkAfk>();
        if (afk == null) afk = ruru.AddComponent<RuruPhoneDrinkAfk>();

        afk.animator = ruruAnimator;
        AIManager manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager != null)
        {
            afk.speechAudio = manager.ruruAudio;
            afk.otherCharacterSpeechAudio = manager.kuroeAudio;
        }
        afk.phonePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PhonePath);
        afk.drinkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(DrinkPath);
        afk.persistentPoseSettings = GetOrCreatePoseSettings();
        afk.phoneLocalEulerAngles = new Vector3(90f, 0f, -90f);
        // These FBX assets are authored at a much larger real-world scale than
        // Ruru's VRM hands.  Use separate, hand-sized scale presets.
        afk.phoneLocalScale = Vector3.one * 0.01f;
        afk.phoneMeshLocalPosition = new Vector3(8.71f, -3.88f, 7.03f);
        afk.phoneMeshLocalEulerAngles = new Vector3(60.851f, -21.224f, -152.948f);
        afk.phoneMeshLocalScale = Vector3.one * 5.8f;
        afk.phoneGripOffset = new Vector3(0f, -0.01f, 0.01f);
        afk.drinkLocalPosition = new Vector3(0.0544f, -0.0293f, 0.0515f);
        afk.drinkLocalEulerAngles = new Vector3(-44.498f, -263.73f, 93.987f);
        afk.drinkLocalScale = Vector3.one * -0.025f;
        afk.drinkGripOffset = new Vector3(0f, -0.015f, 0.01f);
        afk.propBaseColorMultiplier = 0.4f;
        // This is a seated ambient gesture, not a mute-only state.  Keep it
        // running beneath normal chat and idle-script speech; dance states are
        // still handled by RuruPhoneDrinkAfk as a hard interruption.
        afk.allowDuringSpeech = true;

        if (afk.phonePrefab == null) throw new InvalidOperationException("The iPhone prefab was not found.");
        if (afk.drinkPrefab == null) throw new InvalidOperationException("The Monster can prefab was not found.");

        EditorUtility.SetDirty(controller);
        EditorUtility.SetDirty(afk);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    private static AnimationClip ConfigureMotionAsHumanoidLoop()
    {
        // The ActorCore character is never instantiated. Its Avatar asset is used
        // only to map the motion-only FBX to a valid Humanoid skeleton.
        Avatar sourceAvatar = CreateActorCoreMotionAvatar();

        ModelImporter importer = AssetImporter.GetAtPath(MotionPath) as ModelImporter;
        if (importer == null) throw new InvalidOperationException("The Actorcore motion FBX was not found.");

        importer.importAnimation = true;
        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CopyFromOther;
        importer.sourceAvatar = sourceAvatar;

        ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
        if (clips == null || clips.Length == 0) clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0)
            throw new InvalidOperationException("No animation clip was found in the Actorcore motion FBX.");

        foreach (ModelImporterClipAnimation clip in clips)
        {
            clip.loopTime = true;
            clip.loopPose = true;
        }

        importer.clipAnimations = clips;
        importer.SaveAndReimport();

        AnimationClip[] importedClips = AssetDatabase.LoadAllAssetsAtPath(MotionPath)
            .OfType<AnimationClip>()
            .ToArray();
        AnimationClip motion = importedClips.FirstOrDefault(clip => clip.name == MotionClipName);
        if (motion == null)
        {
            throw new InvalidOperationException(
                $"The ActorCore motion clip '{MotionClipName}' was not found. " +
                "The bind-pose clip '0_T-Pose' is intentionally not usable as animation.");
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(motion);
        settings.loopTime = true;
        settings.loopBlend = true;
        settings.keepOriginalOrientation = true;
        settings.keepOriginalPositionY = true;
        settings.keepOriginalPositionXZ = true;
        // A seated clip should keep the hip based root position.  Feet-based
        // correction pulls the pelvis upward and makes the body look unbalanced.
        settings.heightFromFeet = false;
        AnimationUtility.SetAnimationClipSettings(motion, settings);
        EditorUtility.SetDirty(motion);
        return motion;
    }

    private static Avatar CreateActorCoreMotionAvatar()
    {
        ModelImporter importer = AssetImporter.GetAtPath(MotionAvatarSourcePath) as ModelImporter;
        if (importer == null) throw new InvalidOperationException("The ActorCore motion avatar source was not found.");

        importer.animationType = ModelImporterAnimationType.Human;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.importAnimation = true;
        importer.SaveAndReimport();

        Avatar avatar = AssetDatabase.LoadAllAssetsAtPath(MotionAvatarSourcePath)
            .OfType<Avatar>()
            .FirstOrDefault(candidate => candidate.isHuman);
        if (avatar == null)
        {
            throw new InvalidOperationException("ActorCore's source skeleton could not be converted to a Humanoid Avatar.");
        }

        return avatar;
    }

    private static void ConfigureAnimator(AnimatorController controller, AnimationClip motion)
    {
        if (!controller.parameters.Any(parameter => parameter.name == AfkParameterName))
        {
            controller.AddParameter(AfkParameterName, AnimatorControllerParameterType.Bool);
        }

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState sittingState = FindState(machine, SittingStateName);
        if (sittingState == null) throw new InvalidOperationException("Ruru's Sitting Idle state was not found.");

        AnimatorState afkState = FindState(machine, AfkStateName);
        if (afkState == null)
        {
            // AnimatorState does not carry its graph position; this only controls
            // where the state appears in the Animator editor.
            afkState = machine.AddState(AfkStateName, new Vector3(900f, 450f, 0f));
        }

        afkState.motion = motion;
        afkState.speed = 1f;
        // Prevent a failed/unavailable retarget from resetting Ruru to a bind/T pose.
        // The valid Humanoid clip still drives all animated bones normally.
        afkState.writeDefaultValues = false;
        afkState.iKOnFeet = false;

        RemoveTransitionsBetween(sittingState, afkState);
        AddTransition(sittingState, afkState, AnimatorConditionMode.If);
        AddTransition(afkState, sittingState, AnimatorConditionMode.IfNot);
    }

    private static void RemoveTransitionsBetween(AnimatorState sittingState, AnimatorState afkState)
    {
        foreach (AnimatorStateTransition transition in sittingState.transitions.ToArray())
        {
            if (transition.destinationState == afkState) sittingState.RemoveTransition(transition);
        }

        foreach (AnimatorStateTransition transition in afkState.transitions.ToArray())
        {
            if (transition.destinationState == sittingState) afkState.RemoveTransition(transition);
        }
    }

    private static void AddTransition(AnimatorState from, AnimatorState to, AnimatorConditionMode condition)
    {
        AnimatorStateTransition transition = from.AddTransition(to);
        transition.hasExitTime = false;
        transition.hasFixedDuration = true;
        transition.duration = 0.18f;
        transition.offset = 0f;
        transition.AddCondition(condition, 0f, AfkParameterName);
    }

    private static AnimatorState FindState(AnimatorStateMachine machine, string stateName)
    {
        foreach (ChildAnimatorState child in machine.states)
        {
            if (child.state != null && child.state.name == stateName) return child.state;
        }

        return null;
    }

    private static RuruPhoneDrinkAfkPoseSettings GetOrCreatePoseSettings()
    {
        RuruPhoneDrinkAfkPoseSettings settings =
            AssetDatabase.LoadAssetAtPath<RuruPhoneDrinkAfkPoseSettings>(PoseSettingsPath);
        if (settings != null) return settings;

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
        {
            AssetDatabase.CreateFolder("Assets", "Resources");
        }

        settings = ScriptableObject.CreateInstance<RuruPhoneDrinkAfkPoseSettings>();
        AssetDatabase.CreateAsset(settings, PoseSettingsPath);
        return settings;
    }
}
