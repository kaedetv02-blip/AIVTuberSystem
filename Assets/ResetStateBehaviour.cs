using UnityEngine;
using VRM; // VRMの表情機能を使うため

// 通常の MonoBehaviour ではなく StateMachineBehaviour にします
public class ResetStateBehaviour : StateMachineBehaviour
{
    // このアニメーション（箱）に入った瞬間に1回だけ自動で実行される処理
    override public void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        if (!stateInfo.IsName("Sitting Idle")) return;

        // 1. 念のため、ダンスのスイッチ(Bool)を確実にOFFにする
        animator.SetBool("IsDancing", false);

        // 2. このアニメーターが付いているキャラクターの表情コンポーネントを取得
        VRMBlendShapeProxy face = animator.GetComponent<VRMBlendShapeProxy>();
        if (face != null)
        {
            // 笑顔(Joy)を0%にして真顔に戻す
            face.ImmediatelySetValue(BlendShapeKey.CreateFromPreset(BlendShapePreset.Joy), 0.0f);
        }
    }
}