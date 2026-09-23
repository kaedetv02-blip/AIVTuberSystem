using UnityEngine;
using VRM;

public class SimpleLipSync : MonoBehaviour
{
    [Header("連携するコンポーネント")]
    public AudioSource audioSource;
    public VRMBlendShapeProxy faceProxy;

    [Header("口の開きの感度")]
    public float sensitivity = 50f; // 声が小さい場合はこの数値を上げます
    [Tooltip("会話中の口パクを有効にします。オフでは発話中も口の形を固定します。")]
    public bool enableLipSync = true;

    private float[] samples = new float[256];

    void Update()
    {
        bool isGamePhase = PhaseManager.Instance != null && PhaseManager.Instance.CurrentPhase == StreamPhase.GamePhase;
        if (!enableLipSync && !isGamePhase)
        {
            if (faceProxy != null)
                faceProxy.ImmediatelySetValue(BlendShapeKey.CreateFromPreset(BlendShapePreset.A), 0f);
            return;
        }
        // 音声が再生されている時だけ処理する
        if (audioSource != null && audioSource.isPlaying && faceProxy != null)
        {
            // 音声の波形データを取得
            audioSource.GetOutputData(samples, 0);
            float volume = 0f;
            foreach (float sample in samples)
            {
                volume += Mathf.Abs(sample);
            }
            volume /= samples.Length;

            // 音量から口の開き具合（0.0 〜 1.0）を計算
            float mouthOpenWeight = Mathf.Clamp01(volume * sensitivity);

            // 「あ(A)」の口の形を音量に合わせて変化させる
            faceProxy.ImmediatelySetValue(BlendShapeKey.CreateFromPreset(BlendShapePreset.A), mouthOpenWeight);
        }
        else if (faceProxy != null)
        {
            // 音声が鳴っていない時は口を閉じる
            faceProxy.ImmediatelySetValue(BlendShapeKey.CreateFromPreset(BlendShapePreset.A), 0f);
        }
    }
}
