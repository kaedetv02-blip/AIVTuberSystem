using System;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// Keeps both VTuber Animator Controllers wired to the shared ice-game locomotion clips.
/// Existing sitting, conversation and dance states are left untouched.
/// </summary>
[InitializeOnLoad]
public static class IceSurvivalAnimatorSetup
{
    private const string IdlePath = "Assets/X Bot@Idle.fbx";
    private const string RunningPath = "Assets/X Bot@Fast Run.fbx";
    private const string JumpPath = "Assets/X Bot@Jump.fbx";
    private static readonly string[] ControllerPaths =
    {
        "Assets/KuroeAnim.controller",
        "Assets/RuruAnim.controller"
    };

    static IceSurvivalAnimatorSetup()
    {
        EditorApplication.delayCall += SetupWhenReady;
    }

    [MenuItem("Tools/AIVTuber/Setup Ice Survival Animator (Speed / Jump)")]
    public static void SetupManual()
    {
        if (Setup())
            Debug.Log("[IceSurvivalAnimatorSetup] Speed / Jump / Idle-Run Blend Tree を両方のAnimatorに設定しました。");
    }

    private static void SetupWhenReady()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            return;
        Setup();
    }

    public static bool Setup()
    {
        ConfigureClipImporter(IdlePath, true);
        ConfigureClipImporter(RunningPath, true);
        ConfigureClipImporter(JumpPath, false);

        AnimationClip idle = LoadClip(IdlePath);
        AnimationClip run = LoadClip(RunningPath);
        AnimationClip jump = LoadClip(JumpPath);
        if (idle == null || run == null || jump == null)
        {
            Debug.LogWarning("[IceSurvivalAnimatorSetup] Idle / Running / Jump のいずれかを読み込めませんでした。");
            return false;
        }

        bool changed = false;
        foreach (string path in ControllerPaths)
            changed |= ConfigureController(path, idle, run, jump);
        if (changed) AssetDatabase.SaveAssets();
        return true;
    }

    private static void ConfigureClipImporter(string path, bool loop)
    {
        ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
        if (importer == null) return;
        bool changed = false;
        if (importer.animationType != ModelImporterAnimationType.Human)
        {
            importer.animationType = ModelImporterAnimationType.Human;
            importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            changed = true;
        }

        ModelImporterClipAnimation[] clips = importer.clipAnimations;
        if (clips == null || clips.Length == 0) clips = importer.defaultClipAnimations;
        foreach (ModelImporterClipAnimation clip in clips)
        {
            if (clip.loopTime == loop) continue;
            clip.loopTime = loop;
            changed = true;
        }
        if (changed)
        {
            importer.clipAnimations = clips;
            importer.SaveAndReimport();
        }
    }

    private static AnimationClip LoadClip(string path)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>()
            .FirstOrDefault(clip => !clip.name.StartsWith("__preview__", StringComparison.Ordinal));
    }

    private static bool ConfigureController(string path, AnimationClip idle, AnimationClip run, AnimationClip jump)
    {
        AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller == null)
        {
            Debug.LogWarning($"[IceSurvivalAnimatorSetup] Animator Controller が見つかりません: {path}");
            return false;
        }

        bool changed = EnsureParameter(controller, "Speed", AnimatorControllerParameterType.Float);
        changed |= EnsureParameter(controller, "Jump", AnimatorControllerParameterType.Trigger);
        changed |= EnsureParameter(controller, "InIceGame", AnimatorControllerParameterType.Bool);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState locomotion = FindState(machine, "Ice Locomotion");
        if (locomotion == null)
        {
            locomotion = machine.AddState("Ice Locomotion", new Vector3(550f, 70f, 0f));
            changed = true;
        }

        BlendTree tree = locomotion.motion as BlendTree;
        if (tree == null || tree.name != "Ice Idle Run")
        {
            tree = new BlendTree { name = "Ice Idle Run", hideFlags = HideFlags.HideInHierarchy };
            AssetDatabase.AddObjectToAsset(tree, controller);
            locomotion.motion = tree;
            changed = true;
        }
        tree.blendType = BlendTreeType.Simple1D;
        tree.blendParameter = "Speed";
        tree.useAutomaticThresholds = false;
        if (!HasExpectedChildren(tree, idle, run))
        {
            tree.children = new[]
            {
                new ChildMotion { motion = idle, threshold = 0f, timeScale = 1f },
                new ChildMotion { motion = run, threshold = 2.4f, timeScale = 0.78f }
            };
            changed = true;
        }

        AnimatorState jumpState = FindState(machine, "Ice Jump");
        if (jumpState == null)
        {
            jumpState = machine.AddState("Ice Jump", new Vector3(800f, 70f, 0f));
            changed = true;
        }
        if (jumpState.motion != jump) { jumpState.motion = jump; changed = true; }

        if (!machine.anyStateTransitions.Any(t => t.destinationState == jumpState))
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(jumpState);
            transition.hasExitTime = false;
            transition.duration = 0.12f;
            transition.canTransitionToSelf = false;
            transition.AddCondition(AnimatorConditionMode.If, 0f, "InIceGame");
            transition.AddCondition(AnimatorConditionMode.If, 0f, "Jump");
            changed = true;
        }
        if (!jumpState.transitions.Any(t => t.destinationState == locomotion))
        {
            AnimatorStateTransition transition = jumpState.AddTransition(locomotion);
            transition.hasExitTime = true;
            transition.exitTime = 0.9f;
            transition.duration = 0.15f;
            changed = true;
        }

        if (changed) EditorUtility.SetDirty(controller);
        return changed;
    }

    private static bool EnsureParameter(AnimatorController controller, string name, AnimatorControllerParameterType type)
    {
        AnimatorControllerParameter existing = controller.parameters.FirstOrDefault(parameter => parameter.name == name);
        if (existing != null)
        {
            if (existing.type == type) return false;
            controller.RemoveParameter(existing);
        }
        controller.AddParameter(name, type);
        return true;
    }

    private static AnimatorState FindState(AnimatorStateMachine machine, string name)
    {
        foreach (ChildAnimatorState child in machine.states)
            if (child.state != null && child.state.name == name) return child.state;
        return null;
    }

    private static bool HasExpectedChildren(BlendTree tree, AnimationClip idle, AnimationClip run)
    {
        ChildMotion[] children = tree.children;
        return children.Length == 2 && children[0].motion == idle && children[1].motion == run &&
            Mathf.Approximately(children[0].threshold, 0f) && Mathf.Approximately(children[1].threshold, 2.4f) &&
            Mathf.Approximately(children[1].timeScale, 0.78f);
    }
}
