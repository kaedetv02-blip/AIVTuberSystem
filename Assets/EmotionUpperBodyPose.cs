using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 感情タグ（Joy / Fun / Angry / Sorrow / Neutral）に合わせて、座ったアイドルモーションの上から上半身だけにポーズを重ねる。
/// アニメーションの結果に「足し算」で回転を加えるので、Sitting Idle（やルルのスマホ・飲み物の待機）の動きはそのまま残る。
/// ・体を傾ける軸はキャラ自身の向き（ルート）を基準にしているので、モデルが違っても同じ意味で効く
/// ・話している間は感情ポーズに加えて小さなうなずき・身振りが入り、話し終えると数秒かけてふつうの姿勢へ戻る
/// ・ダンス中・移動中（Sitting Idle 以外）は自動で 0 に戻る。ルルのスマホ待機中は腕を動かさない
/// 実行時に AIManager のクロエ・ルルへ自動で付く。キャラに手で付けておけば、Inspector で調整した値が保存される。
/// </summary>
[DefaultExecutionOrder(11500)] // 呼吸（CharacterBreathingMotion）や相手の方を向く処理の後に重ねる
[DisallowMultipleComponent]
public sealed class EmotionUpperBodyPose : MonoBehaviour
{
    [Serializable]
    public sealed class Pose
    {
        [Tooltip("前かがみ(+) / のけぞり(-)。背骨〜胸に分けてかかる（度）")]
        public float lean;
        [Tooltip("体を左右に傾ける（度）")]
        public float sideLean;
        [Tooltip("うつむき(+) / 見上げ(-)（度）")]
        public float headPitch;
        [Tooltip("首をかしげる（度）")]
        public float headTilt;
        [Tooltip("肩をすくめる(+) / 落とす(-)（度）")]
        public float shoulderRaise;
        [Tooltip("腕を体から少し開く(+) / 寄せる(-)（度）")]
        public float armOpen;
        [Tooltip("ゆらゆら揺れる大きさ（度）")]
        public float swayAmount;
        [Tooltip("揺れの速さ（1 秒あたりの回数）")]
        public float swaySpeed = 0.5f;
        [Tooltip("小さく弾む（喜び・楽しい時）大きさ（度）")]
        public float bounce;
        [Tooltip("腕（肩〜ひじ）を前へ出す(+) / 後ろへ引く(-)（度）")]
        public float armForward;
        [Tooltip("ひじを曲げて手を持ち上げる(+)（度）。マイナスにすると手が膝にめり込みやすい")]
        public float elbowLift;

        public Pose(float lean, float sideLean, float headPitch, float headTilt, float shoulderRaise, float armOpen, float swayAmount, float swaySpeed, float bounce, float armForward = 0f, float elbowLift = 0f)
        {
            this.lean = lean; this.sideLean = sideLean; this.headPitch = headPitch; this.headTilt = headTilt;
            this.shoulderRaise = shoulderRaise; this.armOpen = armOpen; this.swayAmount = swayAmount; this.swaySpeed = swaySpeed; this.bounce = bounce;
            this.armForward = armForward; this.elbowLift = elbowLift;
        }
    }

    public enum PreviewEmotion { Off, Neutral, Joy, Fun, Angry, Sorrow }

    [Tooltip("クロエなら ON、ルルなら OFF（自動で付く場合は自動設定）")]
    public bool isKuroe = true;
    [Tooltip("全体の強さ。0 で無効")]
    [Range(0f, 2f)] public float strength = 1f;
    [Tooltip("ポーズが切り替わる速さ（大きいほど素早い）")]
    [Range(0.5f, 10f)] public float blendSpeed = 2.5f;
    [Tooltip("話し終えてから、ふつうの姿勢へ戻り始めるまでの秒数")]
    public float holdAfterSpeech = 2.5f;
    [Tooltip("話している間の、うなずき・かしげ・手の身振りの大きさ")]
    [Range(0f, 2f)] public float speakingGesture = 1f;
    [Tooltip("プレイ中に感情を固定して見た目を確かめる（Off で通常動作）")]
    public PreviewEmotion preview = PreviewEmotion.Off;

    [Header("感情ごとのポーズ")]
    public Pose joy = new Pose(-3f, 0f, -4f, 9f, 3f, 4f, 2.5f, 0.55f, 1.2f, 8f, 12f);
    public Pose fun = new Pose(6f, 0f, -6f, -5f, 5f, 6f, 3.5f, 0.9f, 1.8f, 12f, 18f);
    public Pose angry = new Pose(5f, 0f, 7f, 0f, 7f, -6f, 0.8f, 0.3f, 0f, -2f, 8f);
    public Pose sorrow = new Pose(9f, 2f, 15f, 6f, -5f, -4f, 1.2f, 0.2f, 0f, 3f, 0f);
    public Pose neutral = new Pose(0f, 0f, 0f, 0f, 0f, 0f, 0.6f, 0.25f, 0f);

    private Animator animator;
    private Transform spine, chest, upperChest, neck, head;
    private Transform leftShoulder, rightShoulder, leftUpperArm, rightUpperArm, leftLowerArm, rightLowerArm;
    // 各ボーンの「キャラの正面」方向（ボーン自身の向きで表したもの）。相手の方を向いていても、その向きを基準に頷き・かしげる
    private readonly Dictionary<Transform, Vector3> localFacing = new Dictionary<Transform, Vector3>();

    private readonly Pose current = new Pose(0f, 0f, 0f, 0f, 0f, 0f, 0f, 0.3f, 0f);
    private string lastEmotion = "Neutral";
    private float lastSpeechTime = -100f;
    private float active;     // 座っている・踊っていないなどの条件（0〜1）
    private float armWeight = 1f;
    private float speaking;   // 話している度合い（0〜1）
    private bool hasDancingParameter;

    // 毎フレーム「アニメーションが決めた姿勢」に足すため、前のフレームに足した分が残っていたら先に戻す
    // （アニメーターが書き直さなかったボーンで回転が積み重なり、カタカタ震えるのを防ぐ）
    private readonly Dictionary<Transform, Quaternion> basePose = new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<Transform, Quaternion> appliedPose = new Dictionary<Transform, Quaternion>();
    private Transform[] bones = new Transform[0];
    // 揺れ・弾みを、さらになめらかにするためのフィルター済みの値
    private float smoothSway, smoothBounce, smoothNod, smoothTalkTilt, smoothTalkShoulder;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInstall()
    {
        AIManager manager = AIManager.Instance != null ? AIManager.Instance : FindFirstObjectByType<AIManager>();
        if (manager == null) return;
        Attach(manager.kuroeAnim, true);
        Attach(manager.ruruAnim, false);
    }

    private static void Attach(Animator target, bool kuroe)
    {
        if (target == null) return;
        EmotionUpperBodyPose pose = target.GetComponent<EmotionUpperBodyPose>();
        if (pose == null)
        {
            pose = target.gameObject.AddComponent<EmotionUpperBodyPose>();
            pose.isKuroe = kuroe;
        }
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (animator == null || !animator.isHuman) return;
        spine = animator.GetBoneTransform(HumanBodyBones.Spine);
        chest = animator.GetBoneTransform(HumanBodyBones.Chest);
        upperChest = animator.GetBoneTransform(HumanBodyBones.UpperChest);
        neck = animator.GetBoneTransform(HumanBodyBones.Neck);
        head = animator.GetBoneTransform(HumanBodyBones.Head);
        leftShoulder = animator.GetBoneTransform(HumanBodyBones.LeftShoulder);
        rightShoulder = animator.GetBoneTransform(HumanBodyBones.RightShoulder);
        leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        bones = new[] { spine, chest, upperChest, neck, head, leftShoulder, rightShoulder, leftUpperArm, rightUpperArm, leftLowerArm, rightLowerArm };
        // 起動時（基本姿勢）のキャラの正面を、各ボーンのローカル方向として覚える
        foreach (Transform bone in new[] { spine, chest, upperChest, neck, head })
            if (bone != null) localFacing[bone] = Quaternion.Inverse(bone.rotation) * animator.transform.forward;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
            if (parameter.type == AnimatorControllerParameterType.Bool && parameter.name == "IsDancing") hasDancingParameter = true;
    }

    private void LateUpdate()
    {
        if (animator == null || head == null) return;
        float dt = Time.deltaTime;
        RestoreAndCaptureBase();
        AIManager manager = AIManager.Instance;

        // ---- 今の感情と、話しているか ----
        string emotion = lastEmotion;
        bool isSpeaking = false;
        if (preview != PreviewEmotion.Off)
        {
            emotion = preview.ToString();
            isSpeaking = true;
        }
        else if (manager != null)
        {
            emotion = manager.GetDisplayedEmotion(isKuroe);
            isSpeaking = manager.IsCharacterSpeaking(isKuroe);
        }

        if (isSpeaking) lastSpeechTime = Time.time;
        lastEmotion = emotion;
        // 話し終えて少し経ったら、ふつうの姿勢へ戻す
        bool holding = Time.time - lastSpeechTime < holdAfterSpeech;
        Pose target = holding ? PoseFor(emotion) : neutral;

        // ---- 効かせる条件：座ったアイドル中だけ。ダンス中・移動中は戻す ----
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool dancing = hasDancingParameter && animator.GetBool("IsDancing");
        bool phoneAfk = state.IsName("Ruru Phone Drink AFK");
        bool seated = state.IsName("Sitting Idle") || phoneAfk;
        bool transitioning = animator.IsInTransition(0) && !seated;
        float wantActive = !dancing && seated && !transitioning ? 1f : 0f;
        active = Mathf.MoveTowards(active, wantActive, dt * 2f);
        // スマホと飲み物を持っている間は、腕を動かさない（持ち物が手から浮かないように）
        armWeight = Mathf.MoveTowards(armWeight, phoneAfk ? 0f : 1f, dt * 3f);
        speaking = Mathf.MoveTowards(speaking, isSpeaking ? 1f : 0f, dt * 4f);

        Blend(target, 1f - Mathf.Exp(-blendSpeed * dt));
        float weight = active * strength;
        if (weight <= 0.0001f)
        {
            appliedPose.Clear();
            return;
        }

        // ---- 揺れ・弾み・話しながらのうなずき（どれもゆっくりした正弦波だけで作り、角ばった動きを入れない） ----
        float t = Time.time + (isKuroe ? 0f : 1.7f);
        float sway = Mathf.Sin(t * Mathf.PI * 2f * current.swaySpeed) * current.swayAmount;
        float bounce = (0.5f - 0.5f * Mathf.Cos(t * Mathf.PI * 2f * 0.8f)) * current.bounce;
        float nod = speaking * speakingGesture * (Mathf.Sin(t * 2.6f) * 1.8f + Mathf.Sin(t * 1.15f + 1f) * 1.1f);
        float talkTilt = speaking * speakingGesture * Mathf.Sin(t * 0.9f) * 2.2f;
        float talkShoulder = speaking * speakingGesture * (0.5f - 0.5f * Mathf.Cos(t * 1.7f)) * 1.2f;
        // フレームの揺らぎで細かく震えないよう、最後にもう一段なめらかにする
        float k = 1f - Mathf.Exp(-8f * dt);
        smoothSway = Mathf.Lerp(smoothSway, sway, k);
        smoothBounce = Mathf.Lerp(smoothBounce, bounce, k);
        smoothNod = Mathf.Lerp(smoothNod, nod, k);
        smoothTalkTilt = Mathf.Lerp(smoothTalkTilt, talkTilt, k);
        smoothTalkShoulder = Mathf.Lerp(smoothTalkShoulder, talkShoulder, k);
        sway = smoothSway; bounce = smoothBounce; nod = smoothNod; talkTilt = smoothTalkTilt; talkShoulder = smoothTalkShoulder;

        Transform root = animator.transform;
        Vector3 up = root.up;
        float talkHand = speaking * speakingGesture * (0.5f - 0.5f * Mathf.Cos(t * 1.9f)) * 6f;

        // 体：前後の傾きを背骨・胸・上胸に分けて自然に曲げる。左右の傾きと揺れも同じように分ける。
        // 軸は各ボーンが今向いている方向から求める（相手の方へ体をひねっていても、その向きのまま傾く）
        float lean = (current.lean - bounce * 0.5f) * weight;
        float side = (current.sideLean + sway * 0.6f) * weight;
        Pitch(spine, lean * 0.4f);
        Pitch(chest, lean * 0.35f);
        Pitch(upperChest, lean * 0.25f);
        Roll(spine, side * 0.5f);
        Roll(chest != null ? chest : spine, side * 0.5f);
        Rotate(spine, up, sway * 0.4f * weight);

        // 首と頭：うつむき・見上げ、かしげ。話している間は小さく頷く。
        // 相手の方を向く処理（ConversationPartnerFacing）の後に、顔が向いている方向を基準に頷く・かしげるので、横向きは崩さない
        float pitch = (current.headPitch + nod - bounce * 0.6f) * weight;
        float tilt = (current.headTilt + talkTilt + sway * 0.5f) * weight;
        Pitch(neck, pitch * 0.4f);
        Pitch(head, pitch * 0.6f);
        Roll(neck, tilt * 0.4f);
        Roll(head, tilt * 0.6f);

        // 肩と腕。軸は上胸の向き（相手の方へひねった体）を基準にする。スマホ待機中は 0
        Transform armBase = upperChest != null ? upperChest : (chest != null ? chest : spine);
        Facing(armBase, out Vector3 bodyRight, out Vector3 bodyForward);
        float arms = weight * armWeight;
        float shoulder = (current.shoulderRaise + talkShoulder + bounce * 0.8f) * arms;
        Rotate(leftShoulder, bodyForward, -shoulder);
        Rotate(rightShoulder, bodyForward, shoulder);
        float open = current.armOpen * arms;
        Rotate(leftUpperArm, bodyForward, -open);
        Rotate(rightUpperArm, bodyForward, open);
        // 腕を前へ出し、ひじを曲げて手を持ち上げる（話している間は手が小さく動く）
        float forwardArm = current.armForward * arms;
        Rotate(leftUpperArm, bodyRight, -forwardArm);
        Rotate(rightUpperArm, bodyRight, -forwardArm);
        float elbow = (current.elbowLift + talkHand) * arms;
        Rotate(leftLowerArm, bodyRight, -elbow);
        Rotate(rightLowerArm, bodyRight, -elbow * 0.85f);

        foreach (Transform bone in bones)
            if (bone != null) appliedPose[bone] = bone.localRotation;
    }

    private void RestoreAndCaptureBase()
    {
        foreach (Transform bone in bones)
        {
            if (bone == null) continue;
            // 前のフレームに足した姿勢のまま（＝アニメーターが書き直さなかった）なら、足す前の姿勢へ戻す
            if (appliedPose.TryGetValue(bone, out Quaternion applied) && basePose.TryGetValue(bone, out Quaternion previousBase)
                && Quaternion.Angle(bone.localRotation, applied) < 0.01f)
                bone.localRotation = previousBase;
            basePose[bone] = bone.localRotation;
        }
    }

    private Pose PoseFor(string emotion)
    {
        switch (emotion)
        {
            case "Joy": return joy;
            case "Fun": return fun;
            case "Angry": return angry;
            case "Sorrow": return sorrow;
            default: return neutral;
        }
    }

    private void Blend(Pose target, float k)
    {
        current.lean = Mathf.Lerp(current.lean, target.lean, k);
        current.sideLean = Mathf.Lerp(current.sideLean, target.sideLean, k);
        current.headPitch = Mathf.Lerp(current.headPitch, target.headPitch, k);
        current.headTilt = Mathf.Lerp(current.headTilt, target.headTilt, k);
        current.shoulderRaise = Mathf.Lerp(current.shoulderRaise, target.shoulderRaise, k);
        current.armOpen = Mathf.Lerp(current.armOpen, target.armOpen, k);
        current.swayAmount = Mathf.Lerp(current.swayAmount, target.swayAmount, k);
        current.swaySpeed = Mathf.Lerp(current.swaySpeed, target.swaySpeed, k);
        current.bounce = Mathf.Lerp(current.bounce, target.bounce, k);
        current.armForward = Mathf.Lerp(current.armForward, target.armForward, k);
        current.elbowLift = Mathf.Lerp(current.elbowLift, target.elbowLift, k);
    }

    // ボーンが今向いている「正面」を水平面で求める（右方向と正面方向）
    private void Facing(Transform bone, out Vector3 right, out Vector3 forward)
    {
        Transform root = animator.transform;
        Vector3 up = root.up;
        forward = root.forward;
        if (bone != null && localFacing.TryGetValue(bone, out Vector3 local))
        {
            Vector3 f = Vector3.ProjectOnPlane(bone.rotation * local, up);
            if (f.sqrMagnitude > 0.0001f) forward = f.normalized;
        }
        right = Vector3.Cross(up, forward).normalized;
    }

    // 前後に倒す（+ で前・下向き）
    private void Pitch(Transform bone, float degrees)
    {
        if (bone == null) return;
        Facing(bone, out Vector3 right, out _);
        Rotate(bone, right, degrees);
    }

    // 左右に傾ける
    private void Roll(Transform bone, float degrees)
    {
        if (bone == null) return;
        Facing(bone, out _, out Vector3 forward);
        Rotate(bone, forward, degrees);
    }

    // 指定した軸で、ボーンを今の姿勢から追加で回す
    private static void Rotate(Transform bone, Vector3 axis, float degrees)
    {
        if (bone == null || Mathf.Abs(degrees) < 0.0001f) return;
        bone.rotation = Quaternion.AngleAxis(degrees, axis) * bone.rotation;
    }
}
