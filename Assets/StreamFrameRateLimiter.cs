using UnityEngine;

/// <summary>
/// 配信中の描画フレームレートに上限を付けて、GPU を Irodori-TTS と取り合わないようにする。
/// 上限が無いと Unity は GPU が出せるだけ（数百fps）描画し続け、音声合成が遅くなる。
/// TikTok LIVE などの配信は 30fps が基本なので、既定は 30fps。
/// 実行時に自動で付く。シーンのオブジェクトに手で付けておけば、Inspector の値が保存される。
/// </summary>
[DisallowMultipleComponent]
public sealed class StreamFrameRateLimiter : MonoBehaviour
{
    [Tooltip("描画の上限fps。配信が 60fps なら 60。0 で上限なし（GPU 負荷が最大になる）")]
    [Range(0, 120)] public int targetFrameRate = 30;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInstall()
    {
        if (FindFirstObjectByType<StreamFrameRateLimiter>() != null) return;
        GameObject host = new GameObject("Stream Frame Rate Limiter");
        DontDestroyOnLoad(host);
        host.AddComponent<StreamFrameRateLimiter>();
    }

    private void OnEnable() => Apply();
    private void OnValidate() { if (Application.isPlaying) Apply(); }

    private void Apply()
    {
        // vSync が有効だと targetFrameRate は無視されるため切る（モニターのリフレッシュレートに縛られない）
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = targetFrameRate > 0 ? targetFrameRate : -1;
    }
}
