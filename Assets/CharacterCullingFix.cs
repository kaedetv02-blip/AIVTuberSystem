using UnityEngine;

/// <summary>
/// クロエ・ルルの SkinnedMeshRenderer が、座る・踊るなどで体が大きく動いたときに
/// 「画面外」と誤判定されて消える（特に目などの小さなパーツ）のを防ぐ。
/// SkinnedMeshRenderer の当たり判定の箱（bounds）は元の姿勢を基準にしているため、
/// アニメーションでパーツが箱の外へ出ると、映っていても描画されなくなることがある。
/// updateWhenOffscreen をオンにして、毎フレーム実際の姿勢で箱を計算し直す。
/// モデルを入れ替えて再インポートしても効くよう、シーン設定ではなく実行時に適用する。
/// </summary>
public static class CharacterCullingFix
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Apply()
    {
        AIManager manager = AIManager.Instance != null ? AIManager.Instance : Object.FindFirstObjectByType<AIManager>();
        if (manager == null) return;
        int count = Fix(manager.kuroeAnim) + Fix(manager.ruruAnim);
        if (count > 0) Debug.Log($"キャラクターの描画切れ対策を {count} 個のメッシュに適用しました。");
    }

    private static int Fix(Animator character)
    {
        if (character == null) return 0;
        int count = 0;
        foreach (SkinnedMeshRenderer renderer in character.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (renderer.updateWhenOffscreen) continue;
            renderer.updateWhenOffscreen = true;
            count++;
        }
        return count;
    }
}
