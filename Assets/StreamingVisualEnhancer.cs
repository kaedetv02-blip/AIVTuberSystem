using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 配信画面向けに、キャラクターを見せる三点照明とネオン室内向けのURPポスト処理を追加します。
/// 既存の部屋・家具・マテリアルの配置は変更しません。
/// </summary>
[DisallowMultipleComponent]
public sealed class StreamingVisualEnhancer : MonoBehaviour
{
    private const float DefaultBloomIntensity = 1.05f;

    private Animator kuroeAnimator;
    private Animator ruruAnimator;
    private Camera streamCamera;
    private float bloomIntensity = DefaultBloomIntensity;
    private float lightingStrength = 1f;

    private Transform rig;
    private Light keyLight;
    private Light fillLight;
    private Light rimLight;
    private VolumeProfile profile;

    public void Configure(Animator kuroe, Animator ruru, Camera camera, float bloom, float lighting)
    {
        kuroeAnimator = kuroe;
        ruruAnimator = ruru;
        streamCamera = camera;
        bloomIntensity = Mathf.Clamp(bloom, 0f, 2f);
        lightingStrength = Mathf.Clamp(lighting, 0.25f, 2f);

        EnsureEnhancementRig();
        ConfigureCamera();
        ConfigureCharacterRenderers(kuroeAnimator);
        ConfigureCharacterRenderers(ruruAnimator);
        ConfigureQuality();
        UpdateLighting();
    }

    private void LateUpdate()
    {
        if (rig == null) return;
        if (streamCamera == null) streamCamera = Camera.main;
        UpdateLighting();
    }

    private void OnDisable()
    {
        if (rig != null) rig.gameObject.SetActive(false);
    }

    private void EnsureEnhancementRig()
    {
        if (rig != null)
        {
            rig.gameObject.SetActive(true);
            ConfigurePostProcessing();
            return;
        }

        GameObject rigObject = new GameObject("Streaming Visual Enhancement");
        rigObject.transform.SetParent(transform, false);
        rig = rigObject.transform;

        keyLight = CreateSpotLight("Character Key Softbox", new Color(1f, 0.82f, 0.92f), true);
        fillLight = CreateSpotLight("Character Lavender Fill", new Color(0.48f, 0.50f, 1f), false);
        rimLight = CreateSpotLight("Character Cyan Rim", new Color(0.20f, 0.92f, 1f), false);
        ConfigurePostProcessing();
    }

    private Light CreateSpotLight(string lightName, Color color, bool castsShadows)
    {
        GameObject lightObject = new GameObject(lightName);
        lightObject.transform.SetParent(rig, false);

        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = color;
        // キャラクターへだけ届く範囲に絞り、背面のソファへ白い光が回り込みすぎないようにする。
        light.range = 7f;
        light.spotAngle = 50f;
        light.innerSpotAngle = 30f;
        light.renderMode = LightRenderMode.ForcePixel;
        light.shadows = castsShadows ? LightShadows.Soft : LightShadows.None;
        light.shadowStrength = 0.58f;
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.32f;
        return light;
    }

    private void ConfigurePostProcessing()
    {
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();

            Bloom bloom = profile.Add<Bloom>(true);
            bloom.threshold.Override(1.05f);
            bloom.scatter.Override(0.68f);
            bloom.highQualityFiltering.Override(true);
            bloom.tint.Override(new Color(0.88f, 0.83f, 1f));

            ColorAdjustments colors = profile.Add<ColorAdjustments>(true);
            colors.postExposure.Override(0.08f);
            colors.contrast.Override(10f);
            colors.saturation.Override(5f);
            colors.colorFilter.Override(new Color(0.97f, 0.94f, 1f));

            Tonemapping tonemapping = profile.Add<Tonemapping>(true);
            tonemapping.mode.Override(TonemappingMode.ACES);

            Vignette vignette = profile.Add<Vignette>(true);
            vignette.color.Override(new Color(0.025f, 0.012f, 0.06f));
            vignette.intensity.Override(0.16f);
            vignette.smoothness.Override(0.32f);
            vignette.rounded.Override(true);
        }

        if (profile.TryGet(out Bloom activeBloom))
            activeBloom.intensity.Override(bloomIntensity);

        Volume volume = rig.GetComponent<Volume>();
        if (volume == null) volume = rig.gameObject.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 50f;
        volume.weight = 1f;
        volume.sharedProfile = profile;
    }

    private void ConfigureCamera()
    {
        if (streamCamera == null) return;

        streamCamera.allowHDR = true;
        UniversalAdditionalCameraData cameraData = streamCamera.GetComponent<UniversalAdditionalCameraData>();
        if (cameraData == null) return;

        cameraData.renderPostProcessing = true;
        cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        cameraData.antialiasingQuality = AntialiasingQuality.High;
    }

    private static void ConfigureQuality()
    {
        QualitySettings.shadows = UnityEngine.ShadowQuality.All;
        QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 28f);
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
    }

    private static void ConfigureCharacterRenderers(Animator character)
    {
        if (character == null) return;

        foreach (Renderer renderer in character.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.BlendProbes;
        }
    }

    private void UpdateLighting()
    {
        if (streamCamera == null || keyLight == null || fillLight == null || rimLight == null) return;

        Vector3 target = GetCharacterTarget();
        Vector3 forward = streamCamera.transform.forward.normalized;
        Vector3 right = streamCamera.transform.right.normalized;

        PlaceLight(keyLight, target - forward * 2.4f - right * 1.15f + Vector3.up * 2.25f,
            target + Vector3.up * 0.95f, 520f * lightingStrength);
        PlaceLight(fillLight, target - forward * 1.25f + right * 2.35f + Vector3.up * 1.25f,
            target + Vector3.up * 1.05f, 220f * lightingStrength);
        PlaceLight(rimLight, target + forward * 2.1f - right * 0.65f + Vector3.up * 2.0f,
            target + Vector3.up * 1.2f, 300f * lightingStrength);
    }

    private Vector3 GetCharacterTarget()
    {
        bool hasKuroe = kuroeAnimator != null;
        bool hasRuru = ruruAnimator != null;
        if (hasKuroe && hasRuru)
            return (kuroeAnimator.transform.position + ruruAnimator.transform.position) * 0.5f;
        if (hasKuroe) return kuroeAnimator.transform.position;
        if (hasRuru) return ruruAnimator.transform.position;
        return transform.position;
    }

    private static void PlaceLight(Light light, Vector3 position, Vector3 target, float intensity)
    {
        Transform lightTransform = light.transform;
        lightTransform.position = position;
        lightTransform.rotation = Quaternion.LookRotation((target - position).normalized, Vector3.up);
        light.intensity = intensity;
    }
}
