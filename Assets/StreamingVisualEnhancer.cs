using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 配信画面向けに、キャラクターを見せる三点照明とネオン室内向けのURPポスト処理を追加します。
/// 既存の部屋・家具・マテリアルの配置は変更しません。
/// リムライトはライトを増やさず、キャラクターのマテリアル（lilToon / MToon）のリム機能で付けます（GPU負荷ほぼゼロ）。
/// </summary>
[DisallowMultipleComponent]
public sealed class StreamingVisualEnhancer : MonoBehaviour
{
    private const float DefaultBloomIntensity = 0.35f;
    // 顔の白飛び対策：旧 520 / 220。キー:フィル ≒ 2:1 を維持しつつ全体を下げる。
    // 暖炉の火の光（CafeFireLight）が主役になるよう、正面のキーは控えめ（旧 150）。
    private const float KeyIntensity = 115f;
    // 反対側から窓の朝の光がうっすら回り込む程度のフィル（旧 70）。
    private const float FillIntensity = 40f;

    [Header("キャラクター別リム（マテリアル）")]
    [Range(0f, 1.5f)] public float rimStrength = 0.85f;
    private bool rimApplied;

    private Animator kuroeAnimator;
    private Animator ruruAnimator;
    private Camera streamCamera;
    private float bloomIntensity = DefaultBloomIntensity;
    private float lightingStrength = 1f;

    private Transform rig;
    private Light keyLight;
    private Light fillLight;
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
        if (!rimApplied)
        {
            ApplyCharacterRim(kuroeAnimator, StreamPalette.Kuroe, rimStrength);
            ApplyCharacterRim(ruruAnimator, StreamPalette.Ruru, rimStrength);
            rimApplied = true;
        }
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

    // 一度無効→有効に戻ったとき（オブジェクトの一時的な非表示など）、キャラ用ライトが消えたままにならないよう戻す。
    // これが無いと、配信中にキャラが急に暗く・逆光ぎみに見えることがあった。
    private void OnEnable()
    {
        if (rig != null) rig.gameObject.SetActive(true);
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

        // 暖炉の火に照らされた店内：キーは火の色（ゆらぎは CafeFireLight に合わせる）、
        // フィルは窓から入る朝の青白い光（旧：ピンク寄りのキー／ラベンダーのフィル）
        keyLight = CreateSpotLight("Character Key Softbox", new Color(1f, 0.70f, 0.45f), true);
        fillLight = CreateSpotLight("Character Lavender Fill", new Color(0.70f, 0.78f, 0.95f), false);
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
            bloom.threshold.Override(1.3f);
            bloom.scatter.Override(0.68f);
            // GTX1060向け：高品質フィルタは負荷の割に見た目の差が小さいのでオフ。
            bloom.highQualityFiltering.Override(false);
            bloom.tint.Override(new Color(1f, 0.85f, 0.65f));

            ColorAdjustments colors = profile.Add<ColorAdjustments>(true);
            colors.postExposure.Override(0f);
            colors.contrast.Override(10f);
            colors.saturation.Override(5f);
            colors.colorFilter.Override(new Color(1f, 0.96f, 0.89f));

            Tonemapping tonemapping = profile.Add<Tonemapping>(true);
            // ACESはトゥーン肌をくすませ色相もずらすため、Neutralで原色を保つ。
            tonemapping.mode.Override(TonemappingMode.Neutral);

            Vignette vignette = profile.Add<Vignette>(true);
            vignette.color.Override(new Color(0.08f, 0.04f, 0.02f));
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
        // 影の距離はURPアセット(PC_RPAsset)側で設定する（URPではQualitySettings.shadowDistanceは使われない）。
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
        if (streamCamera == null || keyLight == null || fillLight == null) return;

        Vector3 target = GetCharacterTarget();
        Vector3 forward = streamCamera.transform.forward.normalized;
        Vector3 right = streamCamera.transform.right.normalized;

        PlaceLight(keyLight, target - forward * 2.4f - right * 1.15f + Vector3.up * 2.25f,
            target + Vector3.up * 0.95f, KeyIntensity * lightingStrength * CafeFireLight.Flicker);
        PlaceLight(fillLight, target - forward * 1.25f + right * 2.35f + Vector3.up * 1.25f,
            target + Vector3.up * 1.05f, FillIntensity * lightingStrength);
    }

    /// <summary>髪・服のマテリアルにキャラ色のリムを付け、暗い背景からシルエットを分離する。顔・目は対象外。</summary>
    private static void ApplyCharacterRim(Animator character, Color color, float strength)
    {
        if (character == null || strength <= 0f) return;

        foreach (Renderer renderer in character.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is ParticleSystemRenderer) continue;
            if (!NeedsRim(renderer.sharedMaterials)) continue;

            Material[] materials = renderer.materials; // 実行時インスタンス（元アセットは変更しない）
            foreach (Material material in materials)
            {
                if (material == null || IsFaceMaterial(material.name)) continue;

                if (material.HasProperty("_UseRim"))
                {
                    // lilToon
                    material.SetFloat("_UseRim", 1f);
                    material.SetColor("_RimColor", new Color(color.r * 1.2f, color.g * 1.2f, color.b * 1.2f, strength));
                    SetIfExists(material, "_RimBorder", 0.55f);
                    SetIfExists(material, "_RimBlur", 0.35f);
                    SetIfExists(material, "_RimFresnelPower", 3f);
                    SetIfExists(material, "_RimEnableLighting", 0.15f);
                    SetIfExists(material, "_RimShadowMask", 0f);
                    SetIfExists(material, "_RimBackfaceMask", 1f);
                }
                else if (material.HasProperty("_RimColor"))
                {
                    // MToon (0.x / 1.0)
                    material.SetColor("_RimColor", color * strength);
                    SetIfExists(material, "_RimLightingMix", 0.2f);
                    SetIfExists(material, "_RimLightingMixFactor", 0.2f);
                    SetIfExists(material, "_RimFresnelPower", 3.5f);
                    SetIfExists(material, "_RimLift", 0.05f);
                }
            }
        }
    }

    private static bool NeedsRim(Material[] materials)
    {
        foreach (Material material in materials)
        {
            if (material == null || IsFaceMaterial(material.name)) continue;
            if (material.HasProperty("_UseRim") || material.HasProperty("_RimColor")) return true;
        }
        return false;
    }

    private static bool IsFaceMaterial(string materialName)
    {
        string name = materialName.ToLowerInvariant();
        return name.Contains("face") || name.Contains("eye") || name.Contains("brow") ||
               name.Contains("mouth") || name.Contains("teeth") || name.Contains("skin");
    }

    private static void SetIfExists(Material material, string property, float value)
    {
        if (material.HasProperty(property)) material.SetFloat(property, value);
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
