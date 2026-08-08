#if VRC_SDK_VRCSDK3
using UdonSharp;

namespace VRCBilliards
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Continuous)]
    public class PoolPositioner : UdonSharpBehaviour
    {
        public PoolStateManager gameStateManager;

        public override void OnDrop()
        {
            gameStateManager.PlaceBall();
        }
    }
}
#endif // VRC_SDK_VRCSDK3
