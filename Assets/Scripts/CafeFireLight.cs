using UnityEngine;

/// <summary>
/// 暖炉の火の光。画面の外（手前の低い位置）にある暖炉が、店内と二人をゆらゆら照らしている想定。
/// 明るさと色を、炎らしく不規則にゆらす。ほかのライト（キャラ用の正面ライトなど）も
/// <see cref="Flicker"/> を掛ければ、同じリズムで火に合わせてゆれる。
/// </summary>
[RequireComponent(typeof(Light))]
public sealed class CafeFireLight : MonoBehaviour
{
    [Tooltip("ゆれていない時の明るさ")]
    public float baseIntensity = 3.2f;
    [Range(0f, 0.5f), Tooltip("明るさのゆれ幅（割合）")]
    public float flickerAmount = 0.16f;
    [Tooltip("ゆれの速さ")]
    public float flickerSpeed = 2.4f;
    public Color emberColor = new Color(1f, 0.42f, 0.16f);
    public Color flameColor = new Color(1f, 0.62f, 0.28f);

    /// <summary>今の火のゆれ（1 を中心に、およそ 1±flickerAmount）。火が無い時は 1。</summary>
    public static float Flicker { get; private set; } = 1f;
    /// <summary>今の火の色。</summary>
    public static Color CurrentColor { get; private set; } = new Color(1f, 0.55f, 0.24f);

    private Light fireLight;
    private Vector3 basePosition;
    private float seed;

    private void Awake()
    {
        fireLight = GetComponent<Light>();
        basePosition = transform.localPosition;
        seed = Random.Range(0f, 100f);
    }

    private void OnDisable() => Flicker = 1f;

    private void Update()
    {
        float t = Time.time * flickerSpeed + seed;
        // ゆっくりした揺らぎ＋細かいちらつきを重ねて、炎らしい不規則さにする
        float slow = Mathf.PerlinNoise(t * 0.35f, 0.3f) - 0.5f;
        float fast = Mathf.PerlinNoise(t * 1.7f, 7.1f) - 0.5f;
        float pop = Mathf.Pow(Mathf.PerlinNoise(t * 3.1f, 13.7f), 6f) * 0.6f; // ときどきパチッと明るく
        float n = Mathf.Clamp(slow * 1.2f + fast * 0.8f + pop, -1f, 1f);
        Flicker = 1f + n * flickerAmount;

        Color color = Color.Lerp(emberColor, flameColor, Mathf.Clamp01(0.5f + n * 0.8f));
        CurrentColor = color;
        fireLight.color = color;
        fireLight.intensity = baseIntensity * Flicker;
        // 炎が揺れて光源の位置もわずかに動く
        transform.localPosition = basePosition + new Vector3(fast, slow, 0f) * 0.03f;
    }
}
