using UnityEngine;


public class SimpleLipSync : MonoBehaviour
{
    [Header("連携するコンポーネント")]
    public AudioSource audioSource;
    public AvatarFace faceProxy;

    [Header("口の開きの感度")]
    public float sensitivity = 50f; // 声が小さい場合はこの数値を上げます
    [Tooltip("会話中の口パクを有効にします。オフでは発話中も口の形を固定します。")]
    public bool enableLipSync = true;

    private float[] samples = new float[256];
    private float smoothed;

    void Update()
    {
        if (!enableLipSync)
        {
            if (faceProxy != null)
                faceProxy.SetMouthOpen(0f);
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
            // 小さい声でも口が見えるように、無音しきい値を超えたら最低限は開け、開閉は滑らかに追従させる。
            float target = Mathf.Clamp01(volume * sensitivity);
            if (volume > 0.004f) target = Mathf.Max(target, 0.25f);
            float speed = target > smoothed ? 30f : 14f;
            smoothed = Mathf.MoveTowards(smoothed, target, speed * Time.deltaTime);
            float mouthOpenWeight = smoothed;

            // 「あ(A)」の口の形を音量に合わせて変化させる
            faceProxy.SetMouthOpen(mouthOpenWeight);
        }
        else if (faceProxy != null)
        {
            // 音声が鳴っていない時は口を閉じる
            smoothed = 0f;
            faceProxy.SetMouthOpen(0f);
        }
    }
}
