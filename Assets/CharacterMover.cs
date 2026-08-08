using UnityEngine;

public class CharacterMover : MonoBehaviour
{
    private Animator anim;
    public float moveSpeed = 1.0f;
    public Transform targetCenter;

    // 【追加】キャラクターごとにダンスの箱の名前をInspectorから設定できるようにする
    [HideInInspector] public string danceStateName = "";

    private Vector3 initialPosition;
    private Quaternion initialRotation;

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
            transform.position = Vector3.MoveTowards(transform.position, initialPosition, moveSpeed * Time.deltaTime);
            Vector3 direction = initialPosition - transform.position;
            direction.y = 0;
            if (direction != Vector3.zero) transform.rotation = Quaternion.LookRotation(direction);

            Vector3 currentPos = transform.position; currentPos.y = 0;
            Vector3 targetPos = initialPosition; targetPos.y = 0;

            if (Vector3.Distance(currentPos, targetPos) < 0.05f)
            {
                anim.Play("SittingDown");
            }
        }
        // ③ 座り中
        else if (stateInfo.IsName("SittingDown") || stateInfo.IsName("Sitting Idle"))
        {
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