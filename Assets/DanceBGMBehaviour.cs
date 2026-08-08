using UnityEngine;

public class DanceBGMBehaviour : StateMachineBehaviour
{
    // BGM開始はAIManagerがアニメーション開始位置の設定と同じフレームで行う。
    // StateMachineBehaviour側でも再生すると二重開始になり、曲だけ数フレームずれるため何もしない。
    override public void OnStateEnter(Animator animator, AnimatorStateInfo stateInfo, int layerIndex)
    {
        // 互換性のためBehaviour自体は残すが、再生制御はAIManagerへ一本化する。
    }
}