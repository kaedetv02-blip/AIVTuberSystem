using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 配信の見た目を一段上げる（再生中だけ働く）。
/// 1) 画面の実際の大きさに合わせて内部を高解像度で描き、縮めて表示する（スーパーサンプリング）。
///    Game 画面が小さいほど倍率を上げ、内部の高さが約 2100px になるようにする（最大 2 倍）。
/// 2) 二人にピントを合わせ、奥の背景（窓の外の森など）を少しぼかす（被写界深度）。
///    カメラが動いてもピントが二人に合い続けるよう、毎フレーム距離を測り直す。
/// 終了時には描画倍率を元の値に戻す（設定ファイルに残さない）。
/// </summary>
[DefaultExecutionOrder(900)]
public sealed class StreamGraphicsQuality : MonoBehaviour
{
    private const float TargetInternalHeight = 2100f;
    private const float MaxRenderScale = 2f;
    private const float BackgroundBlurStartBehind = 0.9f; // 二人の位置からこれだけ奥からぼかし始める（m）
    private const float BackgroundBlurLength = 3.5f;      // ここまで行くと最大のぼけ（m）

    private UniversalRenderPipelineAsset pipeline;
    private float originalRenderScale = 1f;
    private float nextScaleCheck;
    private DepthOfField depthOfField;
    private Volume volume;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Install()
    {
        if (FindFirstObjectByType<StreamGraphicsQuality>() != null) return;
        DontDestroyOnLoad(new GameObject("Stream Graphics Quality").AddComponent<StreamGraphicsQuality>());
    }

    private void Awake()
    {
        pipeline = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (pipeline != null) originalRenderScale = pipeline.renderScale;

        volume = gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50f;
        VolumeProfile profile = ScriptableObject.CreateInstance<VolumeProfile>();
        profile.name = "Stream Graphics Quality (runtime)";
        depthOfField = profile.Add<DepthOfField>(true);
        depthOfField.mode.Override(DepthOfFieldMode.Gaussian);
        depthOfField.gaussianMaxRadius.Override(1.1f);
        depthOfField.highQualitySampling.Override(true);
        volume.sharedProfile = profile;
    }

    private void Update()
    {
        if (pipeline != null && Time.unscaledTime >= nextScaleCheck)
        {
            nextScaleCheck = Time.unscaledTime + 1f;
            float height = Mathf.Max(1, Screen.height);
            float scale = Mathf.Clamp(TargetInternalHeight / height, 1f, MaxRenderScale);
            scale = Mathf.Round(scale * 20f) / 20f; // 0.05 刻み（細かく揺れないように）
            if (!Mathf.Approximately(pipeline.renderScale, scale)) pipeline.renderScale = scale;
        }
        UpdateFocus();
    }

    private void UpdateFocus()
    {
        Camera cam = Camera.main;
        AIManager manager = AIManager.Instance;
        if (cam == null || manager == null) { volume.weight = 0f; return; }

        float nearest = float.MaxValue;
        float farthest = 0f;
        int found = 0;
        foreach (Animator anim in new[] { manager.kuroeAnim, manager.ruruAnim })
        {
            if (anim == null || !anim.isActiveAndEnabled) continue;
            Transform head = anim.isHuman ? anim.GetBoneTransform(HumanBodyBones.Head) : anim.transform;
            if (head == null) continue;
            float depth = Vector3.Dot(head.position - cam.transform.position, cam.transform.forward);
            if (depth <= 0f) continue;
            nearest = Mathf.Min(nearest, depth);
            farthest = Mathf.Max(farthest, depth);
            found++;
        }
        if (found == 0) { volume.weight = 0f; return; }

        // 二人とも（奥にいる方も）くっきり見えるよう、奥の人より後ろからぼかす。
        float start = farthest + BackgroundBlurStartBehind;
        depthOfField.gaussianStart.Override(start);
        depthOfField.gaussianEnd.Override(start + BackgroundBlurLength);
        volume.weight = 1f;
    }

    private void OnDestroy()
    {
        if (pipeline != null) pipeline.renderScale = originalRenderScale;
        if (volume != null && volume.sharedProfile != null) Destroy(volume.sharedProfile);
    }

    private void OnApplicationQuit()
    {
        if (pipeline != null) pipeline.renderScale = originalRenderScale;
    }
}
