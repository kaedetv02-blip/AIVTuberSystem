using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Ensures the Room 2 stream set has its presentation lighting when entering
/// Play mode.  This intentionally targets the architectural Room 2 model only
/// and leaves the user's untitled furniture hierarchy untouched.
/// </summary>
public static class Room2LightingRuntime
{
    private const string ArchitecturalModelName = "Room 2 Complete Model";
    private const string LightingRigName = "Room 2 Lighting Rig";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Apply()
    {
        GameObject architecturalModel = GameObject.Find("Room 2 Environment");
        if (architecturalModel == null)
        {
            architecturalModel = GameObject.Find(ArchitecturalModelName);
        }
        if (architecturalModel == null)
        {
            return;
        }

        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 35f);
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.035f, 0.025f, 0.075f);
        RenderSettings.fog = false;

        foreach (Renderer renderer in architecturalModel.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = ShadowCastingMode.On;
            renderer.receiveShadows = true;
            renderer.lightProbeUsage = LightProbeUsage.BlendProbes;
        }

        foreach (Light light in architecturalModel.GetComponentsInChildren<Light>(true))
        {
            light.shadows = LightShadows.None;
        }

        Camera streamCamera = Camera.main;
        if (streamCamera != null)
        {
            streamCamera.clearFlags = CameraClearFlags.SolidColor;
            streamCamera.backgroundColor = new Color(0.004f, 0.003f, 0.012f);
        }

        if (GameObject.Find(LightingRigName) != null)
        {
            return;
        }

        GameObject rig = new GameObject(LightingRigName);
        CreateSpot(rig.transform, "Key Softbox", new Vector3(1.5f, 3.8f, 3.4f),
            new Color(0.68f, 0.78f, 1f), 1150f, true);
        CreateSpot(rig.transform, "Pink Fill", new Vector3(-1.4f, 2.6f, 2.1f),
            new Color(1f, 0.22f, 0.68f), 420f, false);
        CreateSpot(rig.transform, "Cyan Rim", new Vector3(4.2f, 2.9f, 1.1f),
            new Color(0.15f, 0.85f, 1f), 500f, false);
    }

    private static void CreateSpot(Transform parent, string lightName, Vector3 position,
        Color color, float intensity, bool castsShadows)
    {
        GameObject lightObject = new GameObject(lightName);
        lightObject.transform.SetParent(parent, false);
        lightObject.transform.position = position;
        lightObject.transform.LookAt(new Vector3(1.5f, 0.95f, 1.5f));

        Light light = lightObject.AddComponent<Light>();
        light.type = LightType.Spot;
        light.color = color;
        light.intensity = intensity;
        light.range = 10f;
        light.spotAngle = 58f;
        light.innerSpotAngle = 38f;
        light.shadows = castsShadows ? LightShadows.Soft : LightShadows.None;
        light.shadowStrength = 0.62f;
        light.shadowBias = 0.05f;
        light.shadowNormalBias = 0.35f;
    }
}
