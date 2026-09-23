using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ヒューマノイドモデルのボーンからラグドールを自動構築し、爆発被弾時の吹っ飛び物理シミュレーションと起き上がりを制御します。
/// 通常時は全ボーンの物理・コライダーを無効化し、通常アニメーションや移動に一切干渉しません。
/// </summary>
[DisallowMultipleComponent]
public class HumanoidRagdoll : MonoBehaviour
{
    private struct RagdollBone
    {
        public Transform transform;
        public Rigidbody body;
        public Collider collider;
        public CharacterJoint joint;
        public Vector3 localPosition;
        public Quaternion localRotation;
    }

    [Header("Ragdoll Settings")]
    [SerializeField] private float launchHorizontalSpeed = 3.2f;
    [SerializeField] private float launchUpwardSpeed = 1.5f;
    [SerializeField] private float recoveryDelaySeconds = 3.0f;

    private readonly List<RagdollBone> bones = new List<RagdollBone>();
    private Transform hipsTransform;
    private Rigidbody hipsRigidbody;
    private Animator animator;
    private CapsuleCollider rootCollider;
    private Rigidbody rootRigidbody;
    private AICharacterController aiController;
    private IceSurvivalManager board;

    public bool IsRagdolled { get; private set; }
    public Transform HipsTransform => hipsTransform;
    public Vector3 CurrentPosition => (IsRagdolled && hipsTransform != null) ? hipsTransform.position : transform.position;
    private Coroutine recoveryCoroutine;
    private bool isInitialized = false;

    private void Awake()
    {
        InitializeRagdoll();
    }

    public void InitializeRagdoll()
    {
        if (isInitialized) return;

        animator = GetComponent<Animator>();
        rootCollider = GetComponent<CapsuleCollider>();
        rootRigidbody = GetComponent<Rigidbody>();
        aiController = GetComponent<AICharacterController>();
        board = FindFirstObjectByType<IceSurvivalManager>(FindObjectsInactive.Include);

        if (animator == null || !animator.isHuman)
        {
            isInitialized = true;
            return;
        }

        // 必須の主要ボーンをヒューマノイドから取得
        Transform hips = animator.GetBoneTransform(HumanBodyBones.Hips);
        if (hips == null)
        {
            isInitialized = true;
            return;
        }
        hipsTransform = hips;

        Transform spine = animator.GetBoneTransform(HumanBodyBones.Spine) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = animator.GetBoneTransform(HumanBodyBones.Head);
        Transform leftUpLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform leftLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform rightUpLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rightLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform leftArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform leftForeArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform rightArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rightForeArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);

        // 各ボーンの物理・コライダーを生成・設定
        hipsRigidbody = AddBone(hips, null, 12f, 0.16f, true);
        Rigidbody spineRb = AddBone(spine, hipsRigidbody, 9f, 0.14f, false);
        AddBone(head, spineRb != null ? spineRb : hipsRigidbody, 4f, 0.12f, true);

        // 脚部
        Rigidbody lUpLegRb = AddBone(leftUpLeg, hipsRigidbody, 5f, 0.10f, false);
        AddBone(leftLeg, lUpLegRb, 3.5f, 0.08f, false);

        Rigidbody rUpLegRb = AddBone(rightUpLeg, hipsRigidbody, 5f, 0.10f, false);
        AddBone(rightLeg, rUpLegRb, 3.5f, 0.08f, false);

        // 腕部
        Rigidbody parentArmRb = spineRb != null ? spineRb : hipsRigidbody;
        Rigidbody lArmRb = AddBone(leftArm, parentArmRb, 3f, 0.07f, false);
        AddBone(leftForeArm, lArmRb, 2f, 0.06f, false);

        Rigidbody rArmRb = AddBone(rightArm, parentArmRb, 3f, 0.07f, false);
        AddBone(rightForeArm, rArmRb, 2f, 0.06f, false);

        // 初期状態はキネマティック＆コライダー無効化
        SetRagdollPhysics(false);
        isInitialized = true;
    }

    private Rigidbody AddBone(Transform bone, Rigidbody parentRb, float mass, float radius, bool isSphere)
    {
        if (bone == null) return null;

        Rigidbody rb = bone.GetComponent<Rigidbody>();
        if (rb == null) rb = bone.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.isKinematic = true;
        rb.useGravity = false;
        rb.interpolation = RigidbodyInterpolation.Interpolate;

        Collider col = bone.GetComponent<Collider>();
        if (col == null)
        {
            if (isSphere)
            {
                SphereCollider sc = bone.gameObject.AddComponent<SphereCollider>();
                sc.radius = radius;
                col = sc;
            }
            else
            {
                CapsuleCollider cc = bone.gameObject.AddComponent<CapsuleCollider>();
                cc.radius = radius;
                cc.height = radius * 3.4f;
                cc.direction = 1; // Y軸方向
                col = cc;
            }
        }
        col.enabled = false;

        CharacterJoint joint = null;
        if (parentRb != null)
        {
            joint = bone.GetComponent<CharacterJoint>();
            if (joint == null) joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parentRb;
            joint.enableProjection = true;
            joint.enableCollision = false;

            SoftJointLimit springLimit = new SoftJointLimit { limit = 45f };
            joint.twistLimitSpring = new SoftJointLimitSpring { spring = 20f, damper = 2f };
            joint.lowTwistLimit = new SoftJointLimit { limit = -30f };
            joint.highTwistLimit = springLimit;
            joint.swing1Limit = springLimit;
            joint.swing2Limit = springLimit;
        }

        // キャラクター本体のルートコライダーとの干渉を避ける
        if (rootCollider != null && col != null)
        {
            Physics.IgnoreCollision(col, rootCollider, true);
        }

        bones.Add(new RagdollBone
        {
            transform = bone,
            body = rb,
            collider = col,
            joint = joint,
            localPosition = bone.localPosition,
            localRotation = bone.localRotation
        });

        return rb;
    }

    private void SetRagdollPhysics(bool active)
    {
        IsRagdolled = active;

        for (int i = 0; i < bones.Count; i++)
        {
            RagdollBone b = bones[i];
            if (b.body != null)
            {
                if (!active)
                {
                    if (!b.body.isKinematic)
                    {
#if UNITY_6000_0_OR_NEWER
                        b.body.linearVelocity = Vector3.zero;
#else
                        b.body.velocity = Vector3.zero;
#endif
                        b.body.angularVelocity = Vector3.zero;
                    }
                    b.body.isKinematic = true;
                    b.body.useGravity = false;
                }
                else
                {
                    b.body.isKinematic = false;
                    b.body.useGravity = true;
                }
            }
            if (b.collider != null)
            {
                b.collider.enabled = active;
            }
        }
    }

    /// <summary>
    /// 爆発被弾時にラグドールを起動し、爆心地から外側＋上空へ激しく吹き飛ばします。
    /// </summary>
    /// <param name="explosionCenter">爆心地の座標</param>
    /// <param name="powerScale">爆風の強さ係数</param>
    public void BlowAway(Vector3 explosionCenter, float powerScale = 1.0f)
    {
        if (!isInitialized) InitializeRagdoll();
        if (hipsTransform == null || hipsRigidbody == null) return;

        // 1. 通常モーション・移動制御を停止
        if (animator != null) animator.enabled = false;
        if (aiController != null) aiController.enabled = false;
        if (rootCollider != null) rootCollider.enabled = false;
        if (rootRigidbody != null)
        {
            if (!rootRigidbody.isKinematic)
            {
#if UNITY_6000_0_OR_NEWER
                rootRigidbody.linearVelocity = Vector3.zero;
#else
                rootRigidbody.velocity = Vector3.zero;
#endif
                rootRigidbody.angularVelocity = Vector3.zero;
            }
            rootRigidbody.isKinematic = true;
        }

        // 2. 全ボーンのラグドール物理を解放
        SetRagdollPhysics(true);

        // 3. 爆風インパルスの計算（水平吹き飛び ＋ 上空への打ち上げ ＋ ランダムな回転トルク）
        Vector3 dir = hipsTransform.position - explosionCenter;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = -transform.forward;
        dir.Normalize();

        Vector3 launchVelocity = (dir * launchHorizontalSpeed + Vector3.up * launchUpwardSpeed) * powerScale;
        Vector3 tumbleTorque = Random.insideUnitSphere * (10f * powerScale);

        hipsRigidbody.AddForce(launchVelocity, ForceMode.VelocityChange);
        hipsRigidbody.angularVelocity = tumbleTorque;

        // ※全ボーンに直接VelocityChangeを加えるとジョイント拘束の反発で空高く打ち上がるため、
        // ルートであるHipsへのみインパルスを加え、他ボーンはジョイント追従により自然に転がらせます。

        // 4. 起き上がりタイマーの開始
        if (recoveryCoroutine != null) StopCoroutine(recoveryCoroutine);
        recoveryCoroutine = StartCoroutine(RecoveryRoutine());
    }

    private IEnumerator RecoveryRoutine()
    {
        yield return new WaitForSeconds(recoveryDelaySeconds);

        if (!IsRagdolled) yield break;

        // 溶岩（DefeatHeight）に落下中または試合終了の場合は起き上がらない
        float defeatHeight = board != null ? board.DefeatHeight : -3.0f;
        if (hipsTransform != null && hipsTransform.position.y <= defeatHeight)
        {
            yield break;
        }

        if (board != null && board.State != IceRoundState.Playing)
        {
            yield break;
        }

        // 生存している場合：足元の地面（氷床）に親Transformをスナップさせて起き上がり復帰
        ResetRagdoll();
    }

    /// <summary>
    /// ラグドールを解除し、通常のアニメーション・移動状態へ安全に復帰させます。
    /// 接地判定により氷床表面にルート座標をスナップさせ、空中歩行を防止します。
    /// </summary>
    public void ResetRagdoll()
    {
        if (recoveryCoroutine != null)
        {
            StopCoroutine(recoveryCoroutine);
            recoveryCoroutine = null;
        }

        // 1. 倒れているHipsの足元に向けてRaycastし、氷床表面に親TransformとRigidbodyをスナップ
        if (hipsTransform != null)
        {
            Vector3 hipPos = hipsTransform.position;
            Vector3 rayOrigin = hipPos + Vector3.up * 0.5f;
            Vector3 targetRootPos = hipPos;

            if (Physics.Raycast(rayOrigin, Vector3.down, out RaycastHit hit, 12f, ~0, QueryTriggerInteraction.Ignore))
            {
                targetRootPos = hit.point;
            }
            else
            {
                float defaultY = board != null ? (board.LayerCount - 1) * board.LayerHeight + 0.35f : transform.position.y;
                targetRootPos = new Vector3(hipPos.x, defaultY, hipPos.z);
            }

            transform.position = targetRootPos;
            if (rootRigidbody != null)
            {
                rootRigidbody.position = targetRootPos;
            }
        }

        // 2. 物理シミュレーションを停止
        SetRagdollPhysics(false);

        // 3. 各ボーンのローカル座標・回転を初期状態に戻し、メッシュのねじれを防ぐ
        for (int i = 0; i < bones.Count; i++)
        {
            RagdollBone b = bones[i];
            if (b.transform != null)
            {
                b.transform.localPosition = b.localPosition;
                b.transform.localRotation = b.localRotation;
            }
        }

        if (rootCollider != null) rootCollider.enabled = true;
        if (rootRigidbody != null)
        {
            rootRigidbody.isKinematic = false;
#if UNITY_6000_0_OR_NEWER
            rootRigidbody.linearVelocity = Vector3.zero;
#else
            rootRigidbody.velocity = Vector3.zero;
#endif
            rootRigidbody.angularVelocity = Vector3.zero;
        }

        if (animator != null)
        {
            animator.enabled = true;
            if (animator.gameObject.activeInHierarchy)
            {
                int hash = Animator.StringToHash("Stand Up");
                if (animator.HasState(0, hash))
                {
                    animator.CrossFadeInFixedTime(hash, 0.2f, 0);
                }
            }
        }

        if (aiController != null)
        {
            aiController.ResetAgent();
            aiController.enabled = true;
        }

        IsRagdolled = false;
    }

    private void OnDisable()
    {
        if (recoveryCoroutine != null)
        {
            StopCoroutine(recoveryCoroutine);
            recoveryCoroutine = null;
        }
        SetRagdollPhysics(false);
        IsRagdolled = false;
    }
}
