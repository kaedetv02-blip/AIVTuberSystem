using UnityEngine;

/// <summary>
/// Animator が出力したポーズの上に、呼吸・重心移動のようなごく小さな微動を重ねます。
/// Perlin Noise は規則的すぎない揺れ、サイン波は胸の呼吸周期に使います。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Animator))]
public sealed class CharacterBreathingMotion : MonoBehaviour
{
    [Range(0f, 1.5f)]
    [SerializeField] private float motionStrength = 0.55f;
    [SerializeField] private float motionSeed;
    [Range(0.1f, 2f)]
    [SerializeField] private float breathingCyclesPerSecond = 0.22f;
    [Range(0f, 4f)]
    [SerializeField] private float perlinNoiseStrength = 2.2f;

    private Animator characterAnimator;
    private Transform chest;
    private Transform upperChest;
    private Transform neck;
    private Transform leftShoulder;
    private Transform rightShoulder;

    public void Configure(float strength, float seed, float noiseStrength)
    {
        motionStrength = Mathf.Clamp(strength, 0f, 1.5f);
        motionSeed = seed;
        perlinNoiseStrength = Mathf.Clamp(noiseStrength, 0f, 4f);
        ResolveBones();
    }

    private void Awake()
    {
        ResolveBones();
    }

    private void OnEnable()
    {
        ResolveBones();
    }

    private void ResolveBones()
    {
        if (characterAnimator == null)
            characterAnimator = GetComponent<Animator>();
        if (characterAnimator == null || !characterAnimator.isHuman) return;

        chest = characterAnimator.GetBoneTransform(HumanBodyBones.Chest);
        upperChest = characterAnimator.GetBoneTransform(HumanBodyBones.UpperChest);
        neck = characterAnimator.GetBoneTransform(HumanBodyBones.Neck);
        leftShoulder = characterAnimator.GetBoneTransform(HumanBodyBones.LeftShoulder);
        rightShoulder = characterAnimator.GetBoneTransform(HumanBodyBones.RightShoulder);
    }

    private void LateUpdate()
    {
        if (motionStrength <= 0f) return;
        if (chest == null && upperChest == null && neck == null) ResolveBones();

        float time = Time.time;
        float breath = Mathf.Sin((time + motionSeed) * Mathf.PI * 2f * breathingCyclesPerSecond);
        float slowSway = Mathf.Sin((time + motionSeed * 3.1f) * 0.63f);
        float noiseX = (Mathf.PerlinNoise(time * 0.31f + motionSeed, motionSeed + 0.11f) - 0.5f) * 2f * perlinNoiseStrength;
        float noiseY = (Mathf.PerlinNoise(motionSeed + 0.67f, time * 0.37f + motionSeed) - 0.5f) * 2f * perlinNoiseStrength;

        // 呼吸のサイン波とは別に、強めたパーリン成分をAnimatorのポーズへ加算する。
        ApplyOffset(chest, new Vector3((breath * 0.46f) + (noiseX * 0.12f), noiseY * 0.08f, slowSway * 0.10f));
        ApplyOffset(upperChest, new Vector3((breath * 0.28f) + (noiseX * 0.08f), noiseY * 0.05f, -slowSway * 0.07f));
        ApplyOffset(leftShoulder, new Vector3(-breath * 0.10f, noiseX * 0.06f, breath * 0.20f));
        ApplyOffset(rightShoulder, new Vector3(-breath * 0.10f, -noiseX * 0.06f, -breath * 0.20f));
        ApplyOffset(neck, new Vector3(noiseX * 0.14f, slowSway * 0.18f, noiseY * 0.10f));
    }

    private void ApplyOffset(Transform bone, Vector3 eulerDegrees)
    {
        if (bone == null) return;
        bone.localRotation = bone.localRotation * Quaternion.Euler(eulerDegrees * motionStrength);
    }
}
