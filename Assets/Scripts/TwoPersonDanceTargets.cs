using UnityEngine;

// CharacterMover より先に目標地点を切り替え、各キャラが正面を向いて直進できるようにする。
[DefaultExecutionOrder(-200)]
public sealed class TwoPersonDanceTargets : MonoBehaviour
{
    private AIManager manager;
    private CharacterMover kuroeMover;
    private CharacterMover ruruMover;
    private Transform originalCenter;
    private Transform kuroeTarget;
    private Transform ruruTarget;
    private bool usingSplitTargets;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<TwoPersonDanceTargets>() == null)
            new GameObject("Two Person Dance Targets").AddComponent<TwoPersonDanceTargets>();
    }

    private void Update()
    {
        if (!TryInitialize()) return;

        bool bothDancing = manager.kuroeAnim.GetBool("IsDancing") &&
                           manager.ruruAnim.GetBool("IsDancing");
        if (bothDancing)
        {
            UpdateTargetPositions();
            if (!usingSplitTargets)
            {
                // 画面上の正しい並び: クロエを左、ルルを右へ。
                kuroeMover.targetCenter = kuroeTarget;
                ruruMover.targetCenter = ruruTarget;
                usingSplitTargets = true;
            }
        }
        else if (usingSplitTargets)
        {
            kuroeMover.targetCenter = originalCenter;
            ruruMover.targetCenter = originalCenter;
            usingSplitTargets = false;
        }
    }

    private bool TryInitialize()
    {
        if (manager != null && kuroeMover != null && ruruMover != null && originalCenter != null)
            return true;

        manager = AIManager.Instance ?? FindFirstObjectByType<AIManager>();
        if (manager == null || manager.kuroeAnim == null || manager.ruruAnim == null) return false;
        kuroeMover = manager.kuroeAnim.GetComponent<CharacterMover>();
        ruruMover = manager.ruruAnim.GetComponent<CharacterMover>();
        if (kuroeMover == null || ruruMover == null) return false;
        originalCenter = kuroeMover.targetCenter != null ? kuroeMover.targetCenter : ruruMover.targetCenter;
        if (originalCenter == null) return false;

        kuroeTarget = new GameObject("Kuroe Duo Dance Target").transform;
        ruruTarget = new GameObject("Ruru Duo Dance Target").transform;
        kuroeTarget.SetParent(originalCenter, false);
        ruruTarget.SetParent(originalCenter, false);
        UpdateTargetPositions();
        return true;
    }

    private void UpdateTargetPositions()
    {
        float spacing = Mathf.Max(0f, manager.twoPersonDanceHalfSpacing);
        // targetCenter.right の負方向が画面左、正方向が画面右。
        kuroeTarget.localPosition = Vector3.left * spacing;
        ruruTarget.localPosition = Vector3.right * spacing;
        kuroeTarget.localRotation = Quaternion.identity;
        ruruTarget.localRotation = Quaternion.identity;
    }

    private void OnDestroy()
    {
        if (usingSplitTargets && kuroeMover != null && ruruMover != null)
        {
            kuroeMover.targetCenter = originalCenter;
            ruruMover.targetCenter = originalCenter;
        }
    }
}
