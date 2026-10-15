using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 感情ごとの上半身ポーズを、Animator の「加算レイヤー」としてクロエとルルの Animator Controller に追加する。
/// スクリプトで骨を後から回すのではなく、Animator が座りモーションと一緒に混ぜるので、モーションや他のスクリプトと競合しない。
/// 作るもの（Assets/EmotionPose）：
///   ・感情ごとのポーズ用アニメーション（Neutral / Joy / Fun / Angry / Sorrow）… 上半身のマッスル値だけを持つ、ゆっくり揺れるループ
///   ・話している間のうなずき・かしげ・手の動き（Talk）
///   ・上半身だけのアバターマスク（腕あり／腕なし）
/// Animator Controller に追加するレイヤー（どれも加算、重み 0 で開始。EmotionUpperBodyPose が重みと状態を切り替える）：
///   ・Emotion Pose … 上半身（体・頭・腕）
///   ・Emotion Pose No Arms … 上半身（体・頭のみ。ルルのスマホ待機中に使う）
///   ・Talk Gesture … 話している間の小さな身振り
/// 何度実行しても、同じ名前のレイヤーとアニメーションを作り直すだけ。ポーズの角度はアニメーションを Animation ウィンドウで直接いじってもよい。
/// </summary>
public static class EmotionPoseAnimatorInstaller
{
    private const string Folder = "Assets/EmotionPose";
    public const string PoseLayer = "Emotion Pose";
    public const string PoseNoArmsLayer = "Emotion Pose No Arms";
    public const string TalkLayer = "Talk Gesture";
    public const string ArmCorrectionLayer = "Arm Correction";
    private static readonly string[] Emotions = { "Neutral", "Joy", "Fun", "Angry", "Sorrow" };

    // ---- ポーズの値（Unity のマッスル値。0 がふつう、±1 が可動域いっぱい。前の語がマイナス、後ろの語がプラス） ----
    //   Front-Back：- で前へ / + で後ろへ、Down-Up：- で下へ / + で上へ、Left-Right：- で左へ / + で右へ、Forearm Stretch：- で曲げる
    // 一定の値 ＋ ゆっくりした揺れ（振幅・周期秒）で作る。
    private struct Channel
    {
        public string muscle;
        public float value;
        public float wave;
        public float period;
        public float phase;
        public Channel(string muscle, float value, float wave = 0f, float period = 4f, float phase = 0f)
        {
            this.muscle = muscle; this.value = value; this.wave = wave; this.period = period; this.phase = phase;
        }
    }

    private static Channel[] PoseChannels(string emotion)
    {
        switch (emotion)
        {
            case "Joy": // 少し胸を張って首をかしげ、肩を上げる。腕を前へ出して、手を胸の高さへ持ち上げる。ゆらゆら
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", 0.04f, 0.03f, 4f),
                    new Channel("Chest Front-Back", 0.03f),
                    new Channel("Spine Left-Right", 0f, 0.05f, 4f, 0.25f),
                    new Channel("Neck Nod Down-Up", 0.05f),
                    new Channel("Head Nod Down-Up", 0.08f, 0.03f, 2f),
                    new Channel("Neck Tilt Left-Right", 0.08f),
                    new Channel("Head Tilt Left-Right", 0.22f, 0.05f, 4f, 0.25f),
                }, Arms(0.18f, 0.22f, 0.25f, 0.4f, 0.2f, 0.05f, 2f));
            case "Fun": // 前のめりで見上げ、肩が上がる。両手を大きく持ち上げてはしゃぐ。小さく弾む
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", -0.07f, 0.03f, 1.4f),
                    new Channel("Chest Front-Back", -0.03f),
                    new Channel("Spine Left-Right", 0f, 0.06f, 2.2f),
                    new Channel("Neck Nod Down-Up", 0.06f),
                    new Channel("Head Nod Down-Up", 0.12f, 0.04f, 1.4f, 0.5f),
                    new Channel("Head Tilt Left-Right", -0.14f, 0.05f, 2.2f),
                }, Arms(0.3f, 0.35f, 0.35f, 0.55f, 0.3f, 0.08f, 1.4f));
            case "Angry": // 前かがみで少しうつむき、肩に力が入る。腕を体に引き寄せ、ひじを曲げて構える
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", -0.06f),
                    new Channel("Chest Front-Back", -0.03f),
                    new Channel("Neck Nod Down-Up", -0.08f),
                    new Channel("Head Nod Down-Up", -0.14f, 0.015f, 3f),
                }, Arms(0.35f, -0.1f, 0.15f, 0.45f, -0.15f, 0.02f, 3f));
            case "Sorrow": // 背中を丸めてうつむき、肩を落とす。腕は前で力なく下がる。ゆっくり揺れる
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", -0.14f, 0.02f, 5f),
                    new Channel("Chest Front-Back", -0.08f),
                    new Channel("UpperChest Front-Back", -0.05f),
                    new Channel("Spine Left-Right", 0.04f, 0.03f, 6f),
                    new Channel("Neck Nod Down-Up", -0.15f),
                    new Channel("Head Nod Down-Up", -0.3f),
                    new Channel("Head Tilt Left-Right", 0.14f),
                }, Arms(-0.25f, -0.1f, 0.2f, 0.15f, -0.25f, 0.02f, 5f));
            default: // Neutral：何も足さない
                return new[] { new Channel("Spine Front-Back", 0f) };
        }
    }

    // 左右の肩・腕・ひじ・手首。ポーズを保つだけで、腕は揺らさない（wave / period は使わない）
    //   shoulderUp：肩を上げる、armUp：腕（肩〜ひじ）を上げる、armFront：腕を前へ出す、elbowBend：ひじを曲げる、wristUp：手首を上へ反らす
    private static Channel[] Arms(float shoulderUp, float armUp, float armFront, float elbowBend, float wristUp, float wave, float period)
    {
        var list = new List<Channel>();
        foreach (string side in new[] { "Left", "Right" })
        {
            list.Add(new Channel($"{side} Shoulder Down-Up", shoulderUp));
            list.Add(new Channel($"{side} Arm Down-Up", armUp));
            list.Add(new Channel($"{side} Arm Front-Back", armFront));
            list.Add(new Channel($"{side} Forearm Stretch", -elbowBend));
            list.Add(new Channel($"{side} Hand Down-Up", wristUp));
        }
        return list.ToArray();
    }

    private static Channel[] Merge(Channel[] a, Channel[] b) => a.Concat(b).ToArray();

    // 話している間だけ：小さくうなずき、ゆっくりかしげ、手首と手がわずかに動く（話し終えると止まる）
    private static Channel[] TalkChannels() => new[]
    {
        new Channel("Head Nod Down-Up", 0f, 0.07f, 1.2f),
        new Channel("Neck Nod Down-Up", 0f, 0.035f, 2.4f, 0.3f),
        new Channel("Head Tilt Left-Right", 0f, 0.06f, 4.8f),
        new Channel("Spine Left-Right", 0f, 0.025f, 4.8f, 0.5f),
        new Channel("Left Forearm Stretch", -0.06f, 0.05f, 2.4f, 0.1f),
        new Channel("Right Forearm Stretch", -0.06f, 0.05f, 2.4f, 0.6f),
        new Channel("Left Hand Down-Up", 0f, 0.06f, 2.4f),
        new Channel("Right Hand Down-Up", 0f, 0.06f, 2.4f, 0.5f),
    };

    // 腕の高さの補正（座りモーションで腕が上がって見えるキャラ用）。重み 1 でこの分だけ腕と肩を下げる
    private static Channel[] ArmCorrectionChannels() => new[]
    {
        new Channel("Left Arm Down-Up", -0.4f), new Channel("Right Arm Down-Up", -0.4f),
        new Channel("Left Shoulder Down-Up", -0.15f), new Channel("Right Shoulder Down-Up", -0.15f),
    };

    [MenuItem("AIVTuber/キャラ/感情ポーズを Animator に追加（クロエ・ルル）")]
    public static void Install()
    {
        AIManager manager = Object.FindFirstObjectByType<AIManager>();
        var controllers = new List<AnimatorController>();
        if (manager != null)
        {
            AddController(controllers, manager.kuroeAnim);
            AddController(controllers, manager.ruruAnim);
        }
        foreach (string path in new[] { "Assets/KuroeAnim.controller", "Assets/RuruAnim.controller" })
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller != null && !controllers.Contains(controller)) controllers.Add(controller);
        }
        if (controllers.Count == 0)
        {
            Debug.LogError("クロエ・ルルの Animator Controller が見つかりません。");
            return;
        }

        if (!AssetDatabase.IsValidFolder(Folder)) AssetDatabase.CreateFolder("Assets", "EmotionPose");
        var validMuscles = new HashSet<string>(HumanTrait.MuscleName);

        AnimationClip reference = CreateClip("EmotionPose_Reference", AllMuscles(), validMuscles, true);
        var poseClips = new Dictionary<string, AnimationClip>();
        foreach (string emotion in Emotions)
            poseClips[emotion] = CreateClip("EmotionPose_" + emotion, PoseChannels(emotion), validMuscles, false, reference);
        AnimationClip talk = CreateClip("EmotionPose_Talk", TalkChannels(), validMuscles, false, reference);
        AnimationClip armCorrection = CreateClip("EmotionPose_ArmCorrection", ArmCorrectionChannels(), validMuscles, false, reference);

        AvatarMask upperBody = CreateMask("EmotionPose_UpperBody", true);
        AvatarMask upperBodyNoArms = CreateMask("EmotionPose_UpperBody_NoArms", false);

        foreach (AnimatorController controller in controllers)
        {
            Undo.RecordObject(controller, "Add Emotion Pose Layers");
            RemoveLayer(controller, PoseLayer);
            RemoveLayer(controller, PoseNoArmsLayer);
            RemoveLayer(controller, TalkLayer);
            RemoveLayer(controller, ArmCorrectionLayer);
            AddLoopLayer(controller, ArmCorrectionLayer, upperBody, armCorrection, "Lower Arms");
            AddPoseLayer(controller, PoseLayer, upperBody, poseClips);
            AddPoseLayer(controller, PoseNoArmsLayer, upperBodyNoArms, poseClips);
            AddLoopLayer(controller, TalkLayer, upperBody, talk, "Talk");
            EditorUtility.SetDirty(controller);
            Debug.Log($"{controller.name} に感情ポーズのレイヤーを追加しました。");
        }

        AssetDatabase.SaveAssets();
        EditorUtility.DisplayDialog("完了",
            "クロエ・ルルの Animator に感情ポーズのレイヤーを追加しました。\n" +
            "プレイ中、Kuroe / Ruru の「Emotion Upper Body Pose」の Preview で感情を固定すると確認できます。", "OK");
    }

    [MenuItem("AIVTuber/キャラ/感情ポーズを Animator から外す")]
    public static void Uninstall()
    {
        foreach (string path in new[] { "Assets/KuroeAnim.controller", "Assets/RuruAnim.controller" })
        {
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null) continue;
            Undo.RecordObject(controller, "Remove Emotion Pose Layers");
            RemoveLayer(controller, PoseLayer);
            RemoveLayer(controller, PoseNoArmsLayer);
            RemoveLayer(controller, TalkLayer);
            RemoveLayer(controller, ArmCorrectionLayer);
            EditorUtility.SetDirty(controller);
        }
        AssetDatabase.SaveAssets();
        Debug.Log("感情ポーズのレイヤーを外しました。");
    }

    private static void AddController(List<AnimatorController> list, Animator animator)
    {
        if (animator == null) return;
        string path = AssetDatabase.GetAssetPath(animator.runtimeAnimatorController);
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        if (controller != null && !list.Contains(controller)) list.Add(controller);
    }

    // 加算の基準になる「全部 0」のポーズ
    private static Channel[] AllMuscles()
    {
        var names = new HashSet<string>();
        foreach (string emotion in Emotions)
            foreach (Channel channel in PoseChannels(emotion)) names.Add(channel.muscle);
        foreach (Channel channel in TalkChannels()) names.Add(channel.muscle);
        foreach (Channel channel in ArmCorrectionChannels()) names.Add(channel.muscle);
        return names.Select(name => new Channel(name, 0f)).ToArray();
    }

    private static AnimationClip CreateClip(string clipName, Channel[] channels, HashSet<string> validMuscles, bool isReference, AnimationClip reference = null)
    {
        string path = $"{Folder}/{clipName}.anim";
        AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        if (clip == null)
        {
            clip = new AnimationClip { name = clipName };
            AssetDatabase.CreateAsset(clip, path);
        }
        clip.ClearCurves();

        // ループの長さは、使っている揺れの周期の最小公倍数に近い 9.6 秒（1.2 / 1.4 以外の周期はきれいに割り切れる）
        const float length = 9.6f;
        const int samples = 48;
        foreach (Channel channel in channels)
        {
            if (!validMuscles.Contains(channel.muscle))
            {
                Debug.LogWarning($"マッスル名 \"{channel.muscle}\" がこの Unity のヒューマノイドにありません。スキップします。");
                continue;
            }

            var curve = new AnimationCurve();
            if (isReference || Mathf.Approximately(channel.wave, 0f))
            {
                curve.AddKey(0f, channel.value);
                curve.AddKey(length, channel.value);
            }
            else
            {
                // 周期がループの長さで割り切れるよう、回数を整数に丸める（つなぎ目でカクッとしない）
                float cycles = Mathf.Max(1f, Mathf.Round(length / channel.period));
                for (int i = 0; i <= samples; i++)
                {
                    float time = length * i / samples;
                    float value = channel.value + channel.wave * Mathf.Sin((time / length * cycles + channel.phase) * Mathf.PI * 2f);
                    curve.AddKey(time, value);
                }
                for (int i = 0; i < curve.length; i++) curve.SmoothTangents(i, 0f);
            }

            var binding = EditorCurveBinding.FloatCurve(string.Empty, typeof(Animator), channel.muscle);
            AnimationUtility.SetEditorCurve(clip, binding, curve);
        }

        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = true;
        settings.loopBlend = true;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        if (reference != null) AnimationUtility.SetAdditiveReferencePose(clip, reference, 0f);
        EditorUtility.SetDirty(clip);
        return clip;
    }

    private static AvatarMask CreateMask(string maskName, bool includeArms)
    {
        string path = $"{Folder}/{maskName}.mask";
        AvatarMask mask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path);
        if (mask == null)
        {
            mask = new AvatarMask();
            AssetDatabase.CreateAsset(mask, path);
        }

        for (AvatarMaskBodyPart part = 0; part < AvatarMaskBodyPart.LastBodyPart; part++)
        {
            bool on = part == AvatarMaskBodyPart.Body || part == AvatarMaskBodyPart.Head ||
                      (includeArms && (part == AvatarMaskBodyPart.LeftArm || part == AvatarMaskBodyPart.RightArm));
            mask.SetHumanoidBodyPartActive(part, on);
        }
        EditorUtility.SetDirty(mask);
        return mask;
    }

    private static void RemoveLayer(AnimatorController controller, string layerName)
    {
        for (int i = controller.layers.Length - 1; i >= 0; i--)
            if (controller.layers[i].name == layerName) controller.RemoveLayer(i);
    }

    private static void AddPoseLayer(AnimatorController controller, string layerName, AvatarMask mask, Dictionary<string, AnimationClip> clips)
    {
        var machine = new AnimatorStateMachine { name = layerName, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        foreach (string emotion in Emotions)
        {
            AnimatorState state = machine.AddState(emotion);
            state.motion = clips[emotion];
            state.writeDefaultValues = false;
            if (emotion == "Neutral") machine.defaultState = state;
        }

        controller.AddLayer(new AnimatorControllerLayer
        {
            name = layerName,
            stateMachine = machine,
            avatarMask = mask,
            blendingMode = AnimatorLayerBlendingMode.Additive,
            defaultWeight = 0f,
        });
    }

    private static void AddLoopLayer(AnimatorController controller, string layerName, AvatarMask mask, AnimationClip clip, string stateName)
    {
        var machine = new AnimatorStateMachine { name = layerName, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        AnimatorState state = machine.AddState(stateName);
        state.motion = clip;
        state.writeDefaultValues = false;
        machine.defaultState = state;

        controller.AddLayer(new AnimatorControllerLayer
        {
            name = layerName,
            stateMachine = machine,
            avatarMask = mask,
            blendingMode = AnimatorLayerBlendingMode.Additive,
            defaultWeight = 0f,
        });
    }
}
