using UnityEngine;

public class CharacterMover : MonoBehaviour
{
    private Animator anim;
    public float moveSpeed = 1.0f;
    public Transform targetCenter;

    [Header("Sitting-down approach")]
    [Tooltip("How far in front of the sofa the character starts the SittingDown animation. The final Sitting Idle position remains unchanged.")]
    [Min(0f)] public float sittingDownApproachOffset = 0.12f;
    [Tooltip("Vertical offset applied while seated (meters, negative = lower).")] public float seatedYOffset = -0.04f;
    [Tooltip("Extra vertical offset only for the Ruru VRM (her sitting pose floats above the sofa; negative = lower). Tune in Inspector.")] public float ruruExtraSeatedYOffset = 0f;
    [Tooltip("Extra vertical offset for both characters while seated (negative = lower).")] public float commonExtraSeatedYOffset = 0f;

    // 【追加】キャラクターごとにダンスの箱の名前をInspectorから設定できるようにする
    [HideInInspector] public string danceStateName = "";

    private Vector3 initialPosition;
    private Quaternion initialRotation;
    private Vector3 sittingDownStartPosition;
    private bool isReturningToSeat;

    void Start()
    {
        anim = GetComponent<Animator>();
        initialPosition = transform.position;
        initialRotation = transform.rotation;

    }

    void Update()
    {
        if (anim == null) return;
        AnimatorStateInfo stateInfo = anim.GetCurrentAnimatorStateInfo(0);

        // ① センターへ向かって歩く
        if (stateInfo.IsName("Walking"))
        {
            if (targetCenter != null)
            {
                transform.position = Vector3.MoveTowards(transform.position, targetCenter.position, moveSpeed * Time.deltaTime);
                Vector3 direction = targetCenter.position - transform.position;
                direction.y = 0;
                if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);
            }
        }
        // ② ソファへ向かって歩いて戻る
        else if (stateInfo.IsName("WalkingBack"))
        {
            Vector3 sittingDownApproachPosition = initialPosition + initialRotation * Vector3.forward * sittingDownApproachOffset;
            transform.position = Vector3.MoveTowards(transform.position, sittingDownApproachPosition, moveSpeed * Time.deltaTime);
            Vector3 direction = sittingDownApproachPosition - transform.position;
            direction.y = 0;
            if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);

            Vector3 currentPos = transform.position; currentPos.y = 0;
            Vector3 targetPos = sittingDownApproachPosition; targetPos.y = 0;

            if (Vector3.Distance(currentPos, targetPos) < 0.05f)
            {
                // Begin the sitting animation slightly forward, then ease back to the
                // original idle coordinate before the state changes to Sitting Idle.
                sittingDownStartPosition = transform.position;
                isReturningToSeat = true;
                anim.Play("SittingDown");
            }
        }
        // ③ 座り中
        else if (stateInfo.IsName("SittingDown"))
        {
            // Keep the approach position for the whole seated-motion clip.  The
            // original idle position is restored only when Sitting Idle begins.
            if (isReturningToSeat) transform.position = sittingDownStartPosition;
            transform.rotation = Quaternion.Lerp(transform.rotation, initialRotation, Time.deltaTime * 5f);
        }
        // ③ 座り中: 元々のアイドル座標を維持する。
        else if (stateInfo.IsName("Sitting Idle"))
        {
            if (isReturningToSeat)
            {
                float extra = commonExtraSeatedYOffset + (name.IndexOf("Ruru", System.StringComparison.OrdinalIgnoreCase) >= 0 ? ruruExtraSeatedYOffset : 0f);
                transform.position = initialPosition + Vector3.up * (seatedYOffset + extra);
                isReturningToSeat = false;
            }
            transform.rotation = Quaternion.Lerp(transform.rotation, initialRotation, Time.deltaTime * 5f);
        }
        // ④ ダンス中（Inspectorで設定した名前と一致するかチェック）
        else if (anim.GetBool("IsDancing"))
        {
            transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.Euler(0, 0, 0), Time.deltaTime * 5f);
        }
        // ⑤ 立ち上がり中など、その他の状態
        else
        {
            transform.rotation = Quaternion.Lerp(transform.rotation, Quaternion.Euler(0, 0, 0), Time.deltaTime * 5f);
        }
    }
}