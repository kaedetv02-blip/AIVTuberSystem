using UnityEngine;

/// <summary>
/// 座っている間（Sitting Idle）、両手を膝の上に置く。座りモーションの腕の位置がキャラに合っていなくても、
/// Animator の IK で毎フレーム「膝の少し上」に手を合わせるので、手が浮いたり膝にめり込んだりしない。
/// ・ひじは体の横〜少し後ろへ曲がるように誘導する
/// ・感情ポーズ（EmotionUpperBodyPose の加算レイヤー）は、膝に置いた手を基準に上から重なる
/// ・ダンス中・移動中・ルルのスマホ待機中は自動で重み 0
/// 使うには Animator Controller の Base Layer で「IK Pass」がオンになっている必要がある
/// （メニュー「AIVTuber → キャラ → 感情ポーズを Animator に追加」で自動でオンになる）。
/// 実行時にクロエへ自動で付く（ルルは付けない）。手で付けておけば Inspector の値が保存される。
/// </summary>
[DisallowMultipleComponent]
public sealed class SeatedHandsOnKnees : MonoBehaviour
{
    [Tooltip("手を膝に置く強さ（0〜1）")]
    [Range(0f, 1f)] public float weight = 1f;
    [Tooltip("太ももの付け根(0)〜膝(1)のどこに手を置くか")]
    [Range(0f, 1.2f)] public float alongThigh = 0.82f;
    [Tooltip("太ももの上面からの高さ（m）。手が脚にめり込むときは上げる")]
    public float heightAboveThigh = -24.83f;
    [Tooltip("内側へ寄せる量（m）。+ で脚の内側、- で外側")]
    public float inward = -6.11f;
    [Tooltip("前後のずらし（m）。+ で膝の先へ")]
    public float forward = -2.12f;
    [Tooltip("ひじの曲がる向きの誘導の強さ（0〜1）")]
    [Range(0f, 1f)] public float elbowHintWeight = 0.6f;
    [Tooltip("重みが切り替わる速さ")]
    public float blendSpeed = 3f;

    private Animator animator;
    private Transform leftUpperLeg, leftLowerLeg, rightUpperLeg, rightLowerLeg, leftUpperArm, rightUpperArm;
    private bool hasDancingParameter;
    private float current;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInstall()
    {
        AIManager manager = AIManager.Instance != null ? AIManager.Instance : FindFirstObjectByType<AIManager>();
        if (manager == null || manager.kuroeAnim == null) return;
        if (manager.kuroeAnim.GetComponent<SeatedHandsOnKnees>() == null)
            manager.kuroeAnim.gameObject.AddComponent<SeatedHandsOnKnees>();
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator == null || !animator.isHuman) return;
        leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        foreach (AnimatorControllerParameter parameter in animator.parameters)
            if (parameter.type == AnimatorControllerParameterType.Bool && parameter.name == "IsDancing") hasDancingParameter = true;
    }

    private void Update()
    {
        if (animator == null) return;
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool dancing = hasDancingParameter && animator.GetBool("IsDancing");
        bool seated = state.IsName("Sitting Idle") && !animator.IsInTransition(0);
        current = Mathf.MoveTowards(current, seated && !dancing ? weight : 0f, Time.deltaTime * blendSpeed);
    }

    // Base Layer の IK Pass で呼ばれる（加算レイヤーの感情ポーズはこの後に重なる）
    private void OnAnimatorIK(int layerIndex)
    {
        if (layerIndex != 0 || animator == null) return;
        SetHand(AvatarIKGoal.LeftHand, AvatarIKHint.LeftElbow, leftUpperLeg, leftLowerLeg, leftUpperArm, -1f);
        SetHand(AvatarIKGoal.RightHand, AvatarIKHint.RightElbow, rightUpperLeg, rightLowerLeg, rightUpperArm, 1f);
    }

    private void SetHand(AvatarIKGoal goal, AvatarIKHint hint, Transform upperLeg, Transform lowerLeg, Transform upperArm, float side)
    {
        if (current <= 0.001f || upperLeg == null || lowerLeg == null)
        {
            animator.SetIKPositionWeight(goal, 0f);
            animator.SetIKHintPositionWeight(hint, 0f);
            return;
        }

        Transform root = animator.transform;
        Vector3 up = root.up, right = root.right;
        Vector3 thigh = lowerLeg.position - upperLeg.position;
        Vector3 thighForward = Vector3.ProjectOnPlane(thigh, up).normalized;
        if (thighForward.sqrMagnitude < 0.0001f) thighForward = root.forward;

        // 太ももの上、膝寄りの位置。少し内側へ寄せる
        Vector3 target = upperLeg.position + thigh * alongThigh
                         + up * heightAboveThigh
                         - right * side * inward
                         + thighForward * forward;
        animator.SetIKPosition(goal, target);
        animator.SetIKPositionWeight(goal, current);

        // ひじは体の横・少し後ろ・下へ
        if (upperArm != null && elbowHintWeight > 0f)
        {
            Vector3 elbow = upperArm.position + right * side * 0.18f - root.forward * 0.08f - up * 0.22f;
            animator.SetIKHintPosition(hint, elbow);
            animator.SetIKHintPositionWeight(hint, current * elbowHintWeight);
        }
    }

    private void OnDisable()
    {
        current = 0f;
    }
}
