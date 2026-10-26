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
            case "Joy": // うれしい：胸の前で手を合わせて、首を大きくかしげる。少し胸を張る
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", 0.05f, 0.02f, 4f),
                    new Channel("Chest Front-Back", 0.04f),
                    new Channel("Spine Left-Right", 0f, 0.04f, 4f, 0.25f),
                    new Channel("Neck Nod Down-Up", 0.06f),
                    new Channel("Head Nod Down-Up", 0.1f, 0.03f, 2f),
                    new Channel("Neck Tilt Left-Right", 0.15f),
                    new Channel("Head Tilt Left-Right", 0.35f, 0.04f, 4f, 0.25f),
                },
                Arm("Left", shoulderUp: 0.2f, armUp: 0.1f, armFront: 0.55f, elbowBend: 0.75f, wristUp: 0.1f, wristIn: 0.3f),
                Arm("Right", shoulderUp: 0.2f, armUp: 0.1f, armFront: 0.55f, elbowBend: 0.75f, wristUp: 0.1f, wristIn: 0.3f));
            case "Fun": // 楽しい：右手を上げてはしゃぐ。前のめりで見上げ、左手は胸の前
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", -0.08f, 0.03f, 1.4f),
                    new Channel("Chest Front-Back", -0.03f),
                    new Channel("Spine Left-Right", -0.05f, 0.05f, 2.2f),
                    new Channel("Neck Nod Down-Up", 0.08f),
                    new Channel("Head Nod Down-Up", 0.15f, 0.04f, 1.4f, 0.5f),
                    new Channel("Head Tilt Left-Right", -0.15f, 0.04f, 2.2f),
                },
                Arm("Left", shoulderUp: 0.2f, armUp: 0.15f, armFront: 0.4f, elbowBend: 0.6f, wristUp: 0.1f, wristIn: 0.15f),
                Arm("Right", shoulderUp: 0.4f, armUp: 0.75f, armFront: 0.3f, elbowBend: 0.5f, wristUp: 0.3f, wristIn: 0f));
            case "Angry": // 怒り：腕組み風に腕を前で寄せ、肩をいからせ、顔をぷいっと横へ。少しのけぞる
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", 0.05f),
                    new Channel("Chest Front-Back", 0.03f),
                    new Channel("Neck Nod Down-Up", -0.08f),
                    new Channel("Head Nod Down-Up", -0.15f, 0.015f, 3f),
                    new Channel("Head Turn Left-Right", 0.3f),
                    new Channel("Neck Turn Left-Right", 0.12f),
                },
                Arm("Left", shoulderUp: 0.35f, armUp: -0.15f, armFront: 0.65f, elbowBend: 0.9f, wristUp: 0f, wristIn: 0.4f),
                Arm("Right", shoulderUp: 0.35f, armUp: -0.1f, armFront: 0.6f, elbowBend: 0.85f, wristUp: 0f, wristIn: 0.4f));
            case "Sorrow": // 悲しい：背中を丸めて深くうつむき、肩を落とす。腕は前で力なく下がる
                return Merge(new[]
                {
                    new Channel("Spine Front-Back", -0.2f, 0.02f, 5f),
                    new Channel("Chest Front-Back", -0.1f),
                    new Channel("UpperChest Front-Back", -0.06f),
                    new Channel("Spine Left-Right", 0.04f, 0.02f, 6f),
                    new Channel("Neck Nod Down-Up", -0.25f),
                    new Channel("Head Nod Down-Up", -0.4f),
                    new Channel("Head Tilt Left-Right", 0.12f),
                },
                Arm("Left", shoulderUp: -0.3f, armUp: -0.15f, armFront: 0.3f, elbowBend: 0.2f, wristUp: -0.3f, wristIn: 0f),
                Arm("Right", shoulderUp: -0.3f, armUp: -0.15f, armFront: 0.3f, elbowBend: 0.2f, wristUp: -0.3f, wristIn: 0f));
            default: // Neutral：何も足さない
                return new[] { new Channel("Spine Front-Back", 0f) };
        }
    }

    // 片腕のポーズ。ポーズを保つだけで、腕は揺らさない
    //   shoulderUp：肩を上げる、armUp：腕（肩〜ひじ）を上げる、armFront：腕を前へ出す、
    //   elbowBend：ひじを曲げる、wristUp：手首を上へ反らす、wristIn：手首を内側へ向ける
    private static Channel[] Arm(string side, float shoulderUp, float armUp, float armFront, float elbowBend, float wristUp, float wristIn)
    {
        return new[]
        {
            new Channel($"{side} Shoulder Down-Up", shoulderUp),
            new Channel($"{side} Arm Down-Up", armUp),
            new Channel($"{side} Arm Front-Back", armFront),
            new Channel($"{side} Forearm Stretch", -elbowBend),
            new Channel($"{side} Hand Down-Up", wristUp),
            new Channel($"{side} Hand In-Out", wristIn),
        };
    }

    private static Channel[] Merge(params Channel[][] parts) => parts.SelectMany(part => part).ToArray();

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

    // 話している間の身振りのバリエーション。EmotionUpperBodyPose が台詞ごとに1つ選ぶ。
    // 1つ目の "Talk" は従来の小さな動き。クロエは小さく気だるい動き、ルルは大きく元気な動きを多めに選ぶ。
    public static readonly string[] TalkStates =
    {
        "Talk", "Talk Explain Right", "Talk Explain Left", "Talk Both Hands", "Talk Point", "Talk Shrug", "Talk Chin", "Talk Lazy Wave",
    };

    private static Channel[] TalkVariantChannels(string state)
    {
        Channel[] head =
        {
            new Channel("Head Nod Down-Up", 0f, 0.06f, 1.2f),
            new Channel("Head Tilt Left-Right", 0f, 0.05f, 4.8f),
        };
        switch (state)
        {
            case "Talk Explain Right": // 右手を前へ出し、手のひらを見せるように説明する
                return Merge(head,
                    Gesture("Right", armUp: 0.1f, armFront: 0.35f, elbowBend: 0.45f, wristUp: 0.15f, wave: 0.08f, period: 1.6f));
            case "Talk Explain Left": // 左手で説明する
                return Merge(head,
                    Gesture("Left", armUp: 0.1f, armFront: 0.35f, elbowBend: 0.45f, wristUp: 0.15f, wave: 0.08f, period: 1.6f, phase: 0.2f));
            case "Talk Both Hands": // 両手を前に出して、リズムよく動かす
                return Merge(head,
                    Gesture("Left", armUp: 0.08f, armFront: 0.3f, elbowBend: 0.5f, wristUp: 0.1f, wave: 0.07f, period: 1.2f),
                    Gesture("Right", armUp: 0.08f, armFront: 0.3f, elbowBend: 0.5f, wristUp: 0.1f, wave: 0.07f, period: 1.2f, phase: 0.5f));
            case "Talk Point": // 右手を上げて相手を指すように強調する
                return Merge(head,
                    Gesture("Right", armUp: 0.3f, armFront: 0.4f, elbowBend: 0.35f, wristUp: 0.05f, wave: 0.06f, period: 1.2f),
                    new[] { new Channel("Right Shoulder Down-Up", 0.12f), new Channel("Spine Left-Right", 0f, 0.03f, 2.4f) });
            case "Talk Shrug": // 肩をすくめて両手を少し開く
                return Merge(head,
                    new[]
                    {
                        new Channel("Left Shoulder Down-Up", 0.12f, 0.1f, 2.4f),
                        new Channel("Right Shoulder Down-Up", 0.12f, 0.1f, 2.4f),
                    },
                    Gesture("Left", armUp: 0.05f, armFront: 0.15f, elbowBend: 0.35f, wristUp: 0.2f, wave: 0f, period: 2.4f),
                    Gesture("Right", armUp: 0.05f, armFront: 0.15f, elbowBend: 0.35f, wristUp: 0.2f, wave: 0f, period: 2.4f));
            case "Talk Chin": // 右手をあごの近くへ寄せて考えるように話す
                return Merge(head,
                    Gesture("Right", armUp: 0.12f, armFront: 0.45f, elbowBend: 0.85f, wristUp: 0.1f, wave: 0.02f, period: 4.8f),
                    new[] { new Channel("Head Tilt Left-Right", 0.1f, 0.03f, 4.8f) });
            case "Talk Lazy Wave": // 手首だけをゆるく振る、気だるい身振り
                return Merge(head,
                    new[]
                    {
                        new Channel("Right Forearm Stretch", -0.15f, 0.04f, 2.4f),
                        new Channel("Right Hand Down-Up", 0f, 0.18f, 1.6f),
                        new Channel("Right Hand In-Out", 0f, 0.1f, 1.6f, 0.25f),
                    });
            default:
                return TalkChannels();
        }
    }

    // 身振り用の片腕。腕を前へ出した位置を中心に、ひじと手首を周期的に動かす
    private static Channel[] Gesture(string side, float armUp, float armFront, float elbowBend, float wristUp, float wave, float period, float phase = 0f)
    {
        return new[]
        {
            new Channel($"{side} Arm Down-Up", armUp, wave * 0.5f, period, phase),
            new Channel($"{side} Arm Front-Back", armFront, wave, period, phase),
            new Channel($"{side} Forearm Stretch", -elbowBend, wave, period, phase + 0.25f),
            new Channel($"{side} Hand Down-Up", wristUp, wave * 1.5f, period, phase + 0.1f),
        };
    }

    // 腕の高さの補正（座りモーションで腕が上がって見えるキャラ用）。重み 1 でこの分だけ腕と肩を下げる
    private static Channel[] ArmCorrectionChannels() => new[]
    {
        new Channel("Left Arm Down-Up", -0.4f), new Channel("Right Arm Down-Up", -0.4f),
        new Channel("Left Shoulder Down-Up", -0.15f), new Channel("Right Shoulder Down-Up", -0.15f),
    };

    [MenuItem("AIVTuber/キャラ/感情ポーズを Animator に追加（クロエ・ルル）")]
    public static void Install() => Install(false);

    public static void Install(bool silent)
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
        var talkClips = new Dictionary<string, AnimationClip>();
        foreach (string talkState in TalkStates)
        {
            string clipName = talkState == "Talk" ? "EmotionPose_Talk" : "EmotionPose_" + talkState.Replace(" ", "");
            talkClips[talkState] = CreateClip(clipName, TalkVariantChannels(talkState), validMuscles, false, reference);
        }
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
            AddMultiStateLayer(controller, TalkLayer, upperBody, talkClips, "Talk");
            // 座っている間に手を膝へ置く IK（SeatedHandsOnKnees）のため、Base Layer の IK Pass をオンにする。
            // IK の重みは座っている間だけ上がるので、ダンスなど他のモーションには影響しない。
            AnimatorControllerLayer[] layers = controller.layers;
            if (layers.Length > 0 && !layers[0].iKPass)
            {
                layers[0].iKPass = true;
                controller.layers = layers;
            }
            EditorUtility.SetDirty(controller);
            Debug.Log($"{controller.name} に感情ポーズのレイヤーを追加しました。");
        }

        AssetDatabase.SaveAssets();
        if (silent) return;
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
        foreach (string talkState in TalkStates)
            foreach (Channel channel in TalkVariantChannels(talkState)) names.Add(channel.muscle);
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

    private static void AddMultiStateLayer(AnimatorController controller, string layerName, AvatarMask mask,
        Dictionary<string, AnimationClip> clips, string defaultStateName)
    {
        var machine = new AnimatorStateMachine { name = layerName, hideFlags = HideFlags.HideInHierarchy };
        AssetDatabase.AddObjectToAsset(machine, controller);
        foreach (KeyValuePair<string, AnimationClip> entry in clips)
        {
            AnimatorState state = machine.AddState(entry.Key);
            state.motion = entry.Value;
            state.writeDefaultValues = false;
            if (entry.Key == defaultStateName) machine.defaultState = state;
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

/// <summary>
/// 身振りのバリエーション（Talk Explain Right など）がまだ Animator に無い場合、エディター起動時に一度だけ自動で追加する。
/// </summary>
[InitializeOnLoad]
public static class EmotionPoseTalkVariantAutoUpgrade
{
    static EmotionPoseTalkVariantAutoUpgrade()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            foreach (string path in new[] { "Assets/KuroeAnim.controller", "Assets/RuruAnim.controller" })
            {
                var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
                if (controller == null) continue;
                AnimatorControllerLayer talk = controller.layers.FirstOrDefault(layer => layer.name == EmotionPoseAnimatorInstaller.TalkLayer);
                // 感情ポーズ自体が未導入のプロジェクトは触らない
                if (talk == null) continue;
                bool hasVariants = talk.stateMachine != null &&
                                   talk.stateMachine.states.Any(child => child.state != null && child.state.name == "Talk Explain Right");
                if (hasVariants) continue;
                EmotionPoseAnimatorInstaller.Install(true);
                Debug.Log("話している間の腕の身振りバリエーションを Animator に追加しました。");
                return;
            }
        };
    }
}
