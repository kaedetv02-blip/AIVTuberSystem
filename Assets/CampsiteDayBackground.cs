using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 配信シーンのキャラクター・カメラをそのまま残して、
/// LMArt Campsite の昼シーンだけを背景として追加するブートストラップです。
/// </summary>
[DefaultExecutionOrder(-1000)]
public sealed class CampsiteDayBackground : MonoBehaviour
{
    private const string SampleScenePath = "Assets/Scenes/SampleScene.unity";
    private const string CampsiteSceneName = "Campsite_day";
    private const string CampsiteScenePath = "Assets/LMArt-StylizedEnvironmentKit/Campsite/Scenes/Campsite_day.unity";

    // キャンプ場の地面を既存キャラクターの足元（Y = 0）に保つため、
    // 背景の向き合わせは水平方向だけで行います。
    private const float GroundHeightOffset = 0f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateForSampleScene()
    {
        if (SceneManager.GetActiveScene().path != SampleScenePath)
        {
            return;
        }

        if (Object.FindFirstObjectByType<CampsiteDayBackground>() != null)
        {
            return;
        }

        var bootstrap = new GameObject("Campsite Day Background");
        bootstrap.AddComponent<CampsiteDayBackground>();
    }

    private IEnumerator Start()
    {
        if (GameObject.Find("Room 2 Environment") != null)
        {
            yield break;
        }

        // エディターで恒久配置済みなら、実行時に同じ背景を二重に追加しません。
        GameObject existingBackground = GameObject.Find("Campsite Day Environment");
        if (existingBackground != null)
        {
            ConvertLegacyCampsiteMaterials(existingBackground);
            ConfigureSpecialCampsiteMaterials(existingBackground);
            ConfigureCampsiteShadows(existingBackground);
            SetActiveIfFound("room_studio_01", false);
            yield break;
        }

        Scene campsiteScene = SceneManager.GetSceneByName(CampsiteSceneName);
        if (!campsiteScene.isLoaded)
        {
            AsyncOperation loadOperation = SceneManager.LoadSceneAsync(CampsiteSceneName, LoadSceneMode.Additive);
            if (loadOperation == null)
            {
                Debug.LogError($"昼のキャンプ場シーンを読み込めません: {CampsiteScenePath}");
                yield break;
            }

            yield return loadOperation;
            campsiteScene = SceneManager.GetSceneByName(CampsiteSceneName);
        }

        if (!campsiteScene.isLoaded)
        {
            Debug.LogError($"昼のキャンプ場シーンを読み込めません: {CampsiteScenePath}");
            yield break;
        }

        ConfigureCampsite(campsiteScene);
    }

    private static void ConfigureCampsite(Scene campsiteScene)
    {
        Camera streamCamera = Camera.main;
        GameObject campsiteCameraObject = FindRootObject(campsiteScene, "Main Camera");
        if (streamCamera == null || campsiteCameraObject == null)
        {
            Debug.LogError("キャンプ場背景のカメラ設定に必要なオブジェクトが見つかりません。");
            return;
        }

        Transform campsiteCamera = campsiteCameraObject.transform;
        float yawOffset = Mathf.DeltaAngle(campsiteCamera.eulerAngles.y, streamCamera.transform.eulerAngles.y);
        Quaternion backgroundRotation = Quaternion.Euler(0f, yawOffset, 0f);

        // 昼シーンの撮影位置の X/Z を、今まで使用している配信カメラへ合わせます。
        // Y は地面の高さを維持するため移動させません。
        Vector3 rotatedCampsiteCameraPosition = backgroundRotation * campsiteCamera.position;
        Vector3 backgroundPosition = new Vector3(
            streamCamera.transform.position.x - rotatedCampsiteCameraPosition.x,
            GroundHeightOffset,
            streamCamera.transform.position.z - rotatedCampsiteCameraPosition.z);

        var backgroundRoot = new GameObject("Campsite Day Environment");
        SceneManager.MoveGameObjectToScene(backgroundRoot, campsiteScene);
        backgroundRoot.transform.SetPositionAndRotation(backgroundPosition, backgroundRotation);

        foreach (GameObject root in campsiteScene.GetRootGameObjects())
        {
            if (root == backgroundRoot)
            {
                continue;
            }

            if (root.name == "Main Camera")
            {
                // 配信カメラと AudioListener は既存のものだけを使います。
                root.SetActive(false);
                continue;
            }

            // 元の昼シーン上のローカル配置を保ったまま、背景全体の座標系へ入れます。
            root.transform.SetParent(backgroundRoot.transform, false);
        }

        ConvertLegacyCampsiteMaterials(backgroundRoot);
        ConfigureSpecialCampsiteMaterials(backgroundRoot);
        ConfigureCampsiteShadows(backgroundRoot);
        SetActiveIfFound("room_studio_01", false);

        // 昼シーンの空・フォグ・ライティング設定を使用します。
        SceneManager.SetActiveScene(campsiteScene);
        Debug.Log("🏕️ 昼のキャンプ場背景を配置しました。");
    }

    private static GameObject FindRootObject(Scene scene, string objectName)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == objectName)
            {
                return root;
            }
        }

        return null;
    }

    private static void SetActiveIfFound(string objectName, bool active)
    {
        GameObject target = GameObject.Find(objectName);
        if (target != null)
        {
            target.SetActive(active);
        }
    }

    private static void ConvertLegacyCampsiteMaterials(GameObject backgroundRoot)
    {
        Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
        if (urpLit == null)
        {
            Debug.LogWarning("URP/Lit シェーダーが見つからないため、キャンプ場マテリアルを変換できませんでした。");
            return;
        }

        foreach (Renderer renderer in backgroundRoot.GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            bool changed = false;

            for (int index = 0; index < materials.Length; index++)
            {
                Material source = materials[index];
                if (source == null || source.shader == null ||
                    source.shader.name.StartsWith("Universal Render Pipeline/") ||
                    source.shader.name.StartsWith("AIVTuber/Campsite/") ||
                    source.shader.name.StartsWith("lilToon"))
                {
                    continue;
                }

                Material replacement = new Material(urpLit)
                {
                    name = source.name + " (URP Runtime)"
                };

                CopyTexture(source, replacement, "_BaseMap", "_AlbedoTex", "_MainTex", "_BaseMap");
                CopyTexture(source, replacement, "_BumpMap", "_SABumpMap", "_NormalMap", "_BumpMap");
                CopyTexture(source, replacement, "_EmissionMap", "_EmissionMap");

                if (replacement.GetTexture("_BumpMap") != null)
                {
                    replacement.EnableKeyword("_NORMALMAP");
                }

                if (source.HasProperty("_Color"))
                {
                    replacement.SetColor("_BaseColor", source.GetColor("_Color"));
                }
                else if (source.HasProperty("_BaseColor"))
                {
                    replacement.SetColor("_BaseColor", source.GetColor("_BaseColor"));
                }

                if (source.HasProperty("_EmissionColor"))
                {
                    replacement.SetColor("_EmissionColor", source.GetColor("_EmissionColor"));
                    if (source.GetTexture("_EmissionMap") != null)
                    {
                        replacement.EnableKeyword("_EMISSION");
                    }
                }

                if (source.shader.name.Contains("NatureLeaves"))
                {
                    replacement.SetFloat("_AlphaClip", 1f);
                    replacement.SetFloat("_Cutoff", source.HasProperty("_CutOff") ? source.GetFloat("_CutOff") : 0.5f);
                    replacement.SetFloat("_Cull", 0f);
                    replacement.EnableKeyword("_ALPHATEST_ON");
                }

                materials[index] = replacement;
                changed = true;
            }

            if (changed)
            {
                renderer.sharedMaterials = materials;
            }
        }
    }

    private static void CopyTexture(Material source, Material destination, string destinationProperty, params string[] sourceProperties)
    {
        foreach (string sourceProperty in sourceProperties)
        {
            if (!source.HasProperty(sourceProperty))
            {
                continue;
            }

            Texture texture = source.GetTexture(sourceProperty);
            if (texture == null)
            {
                continue;
            }

            destination.SetTexture(destinationProperty, texture);
            destination.SetTextureScale(destinationProperty, source.GetTextureScale(sourceProperty));
            destination.SetTextureOffset(destinationProperty, source.GetTextureOffset(sourceProperty));
            return;
        }
    }

    // URP/Lit cannot reproduce the original package's cutout foliage / vertex wind
    // or the transparent fire sheet.  Apply their dedicated URP shaders at runtime
    // too, so a build behaves the same as the editor scene.
    private static void ConfigureSpecialCampsiteMaterials(GameObject backgroundRoot)
    {
        Shader foliageWind = Shader.Find("AIVTuber/Campsite/Foliage Wind");
        Shader fireTransparent = Shader.Find("AIVTuber/Campsite/Fire Transparent");

        if (foliageWind == null || fireTransparent == null)
        {
            Debug.LogWarning("キャンプ場の炎・葉用URPシェーダーを読み込めませんでした。Assets/Shaders のシェーダーを確認してください。");
            return;
        }

        foreach (Renderer renderer in backgroundRoot.GetComponentsInChildren<Renderer>(true))
        {
            foreach (Material material in renderer.sharedMaterials)
            {
                if (material == null)
                {
                    continue;
                }

                if (IsFireMaterial(material.name))
                {
                    material.shader = fireTransparent;
                    material.SetFloat("_Intensity", 1f);
                }
                else if (IsFoliageMaterial(material.name))
                {
                    material.shader = foliageWind;
                    material.SetFloat("_Cutoff", 0.5f);
                    material.SetFloat("_WindStrength", 0.075f);
                    material.SetFloat("_WindSpeed", 1.2f);
                }
            }
        }
    }

    private static bool IsFireMaterial(string materialName)
    {
        return materialName.IndexOf("FireSheet", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool IsFoliageMaterial(string materialName)
    {
        return materialName.IndexOf("Leaves", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               materialName.IndexOf("Sakura", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               materialName.IndexOf("ConiferCommon", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
               materialName.IndexOf("CampNature", System.StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static void ConfigureCampsiteShadows(GameObject backgroundRoot)
    {
        QualitySettings.shadows = ShadowQuality.All;
        QualitySettings.shadowDistance = Mathf.Max(QualitySettings.shadowDistance, 50f);
        // Keep the large ground texture sharp at shallow camera angles.
        QualitySettings.anisotropicFiltering = AnisotropicFiltering.ForceEnable;

        foreach (Renderer renderer in backgroundRoot.GetComponentsInChildren<Renderer>(true))
        {
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;
        }

        foreach (Light light in backgroundRoot.GetComponentsInChildren<Light>(true))
        {
            light.shadows = LightShadows.Soft;
            light.shadowStrength = 1f;
            light.shadowBias = 0.05f;
            light.shadowNormalBias = 0.4f;
        }
    }
}
