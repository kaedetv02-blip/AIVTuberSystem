using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 猫カフェ背景（LiveStudioBackground）をシーンへ設置・撤去するエディター拡張。
/// ・ソファ（名前に "sofa" を含む、カメラに一番近い表示中のオブジェクト）の真下に床の中心を置き、
///   カメラ → ソファ の向きを「奥」として、窓のある壁がソファの後ろに来るように自動で配置します。
/// ・既存の背景（Room 2 / Campsite Day / room_studio_01）は隠すだけで削除しません。
///   ソファがそれらの中にある場合は、ソファ以外の見た目とライトだけをオフにします。
/// ・撤去メニューで、隠したものを元に戻します。
/// </summary>
public static class LiveStudioBackgroundInstaller
{
    private const string RootName = "Live Studio Background";
    private const string MaterialFolder = "Assets/LiveStudio";
    private static readonly string[] EnvironmentNames = { "Room 2 Environment", "Campsite Day Environment", "room_studio_01" };

    [MenuItem("AIVTuber/背景/猫カフェ背景を設置")]
    public static void Install()
    {
        // 窓の外は森の景色。見つからなければ従来の昼の街並みにする
        Shader screenShader = Shader.Find("AIVTuber/LiveStudioForestView");
        if (screenShader == null) screenShader = Shader.Find("AIVTuber/LiveStudioScreen");
        Shader glowShader = Shader.Find("AIVTuber/LiveStudioNeon");
        Shader litShader = Shader.Find("Universal Render Pipeline/Lit");
        Shader beamShader = Shader.Find("AIVTuber/LiveStudioBeam");
        if (screenShader == null || glowShader == null || litShader == null)
        {
            Debug.LogError("背景用シェーダーが見つかりません。Assets/Shaders/LiveStudioScreen.shader と LiveStudioNeon.shader を確認してください。");
            return;
        }

        Camera camera = Camera.main;
        if (camera == null)
        {
            Debug.LogError("Main Camera が見つかりません。");
            return;
        }

        // 前回の設置を先に撤去して、隠していた背景を戻しておく（何度設置しても記録が失われないように）
        Uninstall(false);

        GameObject sofa = FindSofa(camera.transform.position);
        Bounds sofaBounds = sofa != null ? GetBounds(sofa) : default;
        if (sofa == null)
            Debug.LogWarning("ソファが見つからなかったため、カメラの前方 2.5m を基準に配置します。");

        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets", "LiveStudio");

        // 窓の外の景色（前回の設置で保存された値が残らないよう、毎回ここで設定し直す）
        Material screen = GetMaterial("Cafe Window View.mat", screenShader);
        screen.shader = screenShader;
        screen.SetFloat("_Speed", 1f);
        screen.SetFloat("_Intensity", 0.95f);
        screen.SetFloat("_Variant", 0f);
        EditorUtility.SetDirty(screen);

        // 床・壁・腰板・家具の木目・ラグ・ポスターは、テクスチャを自動生成して使う
        Material floor = GetMaterial("Cafe Floor.mat", litShader);
        SetupLit(floor, Color.white, 0.3f, CreateTexture("Cafe Floor Walnut.png", 512, 512, HerringboneOak));
        Material wall = GetMaterial("Cafe Wall.mat", litShader);
        SetupLit(wall, Color.white, 0.1f, CreateTexture("Cafe Plank Wall.png", 256, 256, PlankWall));
        Material wainscot = GetMaterial("Cafe Wainscot.mat", litShader);
        SetupLit(wainscot, Color.white, 0.2f, CreateTexture("Cafe Wainscot Moss.png", 512, 256, SageBeadboard));
        Material wood = GetMaterial("Cafe Wood.mat", litShader);
        SetupLit(wood, Color.white, 0.25f, CreateTexture("Cafe Wood Grain Forest.png", 256, 256, WoodGrain));
        // 色は部品ごとに CafeTint で付ける、無地のマテリアル
        Material lit = GetMaterial("Cafe Lit.mat", litShader);
        SetupLit(lit, Color.white, 0.2f, null);
        Material glow = GetMaterial("Cafe Glow.mat", glowShader);
        Material rug = GetMaterial("Cafe Rug.mat", litShader);
        SetupLit(rug, Color.white, 0.05f, CreateTexture("Cafe Cat Rug Moss.png", 512, 512, CatRug, true));
        SetAlphaClip(rug);
        Material[] posters =
        {
            PosterMaterial("Cafe Poster Moon Cat.mat", litShader, CreateTexture("Cafe Poster Moon Cat.png", 400, 500, PosterMoonCat, true)),
            PosterMaterial("Cafe Poster Fern.mat", litShader, CreateTexture("Cafe Poster Fern.png", 400, 400, PosterFern, true)),
            PosterMaterial("Cafe Poster Mushroom.mat", litShader, CreateTexture("Cafe Poster Mushroom.png", 400, 480, PosterMushroom, true)),
        };
        Material sunbeam = null;
        if (beamShader != null)
        {
            sunbeam = GetMaterial("Cafe Sunbeam.mat", beamShader);
            EditorUtility.SetDirty(sunbeam);
        }
        else
        {
            Debug.LogWarning("Assets/Shaders/LiveStudioBeam.shader が無いため、窓からの光の筋は省略します。");
        }

        GameObject root = new GameObject(RootName);
        Undo.RegisterCreatedObjectUndo(root, "Install Cat Cafe");

        // 配置：床の中心 = ソファの真下、+Z = カメラから見た奥
        Vector3 cameraPosition = camera.transform.position;
        Vector3 anchor = sofa != null
            ? new Vector3(sofaBounds.center.x, sofaBounds.min.y, sofaBounds.center.z)
            : cameraPosition + Flat(camera.transform.forward) * 2.5f + Vector3.down * 1.2f;
        Vector3 forward = Flat(anchor - cameraPosition);
        if (forward.sqrMagnitude < 0.0001f) forward = Flat(camera.transform.forward);
        root.transform.SetPositionAndRotation(anchor, Quaternion.LookRotation(forward, Vector3.up));

        LiveStudioBackground studio = root.AddComponent<LiveStudioBackground>();
        Vector3 toAnchor = anchor - cameraPosition;
        toAnchor.y = 0f;
        float cameraDistance = toAnchor.magnitude;
        // ソファの奥行きの半分（カメラから見た奥行き方向の大きさ）
        float sofaHalfDepth = sofa != null ? Mathf.Abs(sofaBounds.extents.x * forward.x) + Mathf.Abs(sofaBounds.extents.z * forward.z) : 0.5f;
        studio.wallDistance = sofaHalfDepth + 1.7f;
        studio.roomFront = -(cameraDistance + 4f);
        studio.screenMaterial = screen;
        studio.litMaterial = lit;
        studio.floorMaterial = floor;
        studio.wallMaterial = wall;
        studio.wainscotMaterial = wainscot;
        studio.woodMaterial = wood;
        studio.glowMaterial = glow;
        studio.rugMaterial = rug;
        studio.posterMaterials = posters;
        studio.sunbeamMaterial = sunbeam;
        studio.Build();

        HideEnvironments(studio, sofa);
        SetupCafeVolume(studio);

        Undo.RecordObject(camera, "Live Studio camera background");
        camera.clearFlags = CameraClearFlags.SolidColor;
        camera.backgroundColor = new Color(0.18f, 0.22f, 0.17f);

        EditorSceneManager.MarkSceneDirty(root.scene);
        Selection.activeGameObject = root;
        AssetDatabase.SaveAssets();
        Debug.Log($"猫カフェ背景を設置しました。基準のソファ: {(sofa != null ? sofa.name : "なし")} / " +
                  $"カメラ→ソファ {cameraDistance:0.00}m / 窓のある壁はソファの {studio.wallDistance:0.0}m 奥");
    }

    [MenuItem("AIVTuber/背景/猫カフェ背景を撤去して元の背景を戻す")]
    public static void UninstallMenu()
    {
        Uninstall(true);
    }

    private static void Uninstall(bool log)
    {
        GameObject root = GameObject.Find(RootName);
        if (root == null) return;

        LiveStudioBackground studio = root.GetComponent<LiveStudioBackground>();
        if (studio != null)
        {
            foreach (GameObject target in studio.deactivatedObjects)
            {
                if (target == null) continue;
                Undo.RecordObject(target, "Restore background");
                target.SetActive(true);
            }

            foreach (Renderer renderer in studio.disabledRenderers)
            {
                if (renderer == null) continue;
                Undo.RecordObject(renderer, "Restore background");
                renderer.enabled = true;
            }

            foreach (Behaviour behaviour in studio.disabledBehaviours)
            {
                if (behaviour == null) continue;
                Undo.RecordObject(behaviour, "Restore background");
                behaviour.enabled = true;
            }

            foreach (Light light in studio.disabledLights)
            {
                if (light == null) continue;
                Undo.RecordObject(light, "Restore background");
                light.enabled = true;
            }
        }

        Undo.DestroyObjectImmediate(root);
        if (log) Debug.Log("ライブスタジオ背景を撤去し、隠していた背景を元に戻しました。");
    }

    private static void HideEnvironments(LiveStudioBackground studio, GameObject sofa)
    {
        foreach (string name in EnvironmentNames)
        {
            GameObject environment = FindInScene(name);
            if (environment == null || !environment.activeSelf) continue;

            bool containsSofa = sofa != null && sofa.transform.IsChildOf(environment.transform);
            if (!containsSofa)
            {
                Undo.RecordObject(environment, "Hide background");
                environment.SetActive(false);
                studio.deactivatedObjects.Add(environment);
                continue;
            }

            // ソファを含む背景は、ソファ以外の見た目とライトだけをオフにする
            foreach (Renderer renderer in environment.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled || renderer.transform.IsChildOf(sofa.transform)) continue;
                Undo.RecordObject(renderer, "Hide background");
                renderer.enabled = false;
                studio.disabledRenderers.Add(renderer);
            }

            foreach (Light light in environment.GetComponentsInChildren<Light>(true))
            {
                if (!light.enabled) continue;
                Undo.RecordObject(light, "Hide background");
                light.enabled = false;
                studio.disabledLights.Add(light);
            }

            // 旧背景のポストエフェクト（暗い部屋のネオン用の強いブルームなど）も止める
            foreach (Volume volume in environment.GetComponentsInChildren<Volume>(true))
            {
                if (!volume.enabled) continue;
                Undo.RecordObject(volume, "Hide background");
                volume.enabled = false;
                studio.disabledBehaviours.Add(volume);
            }
        }

        // 旧 Room 2 用の強いスポットライト（暗い部屋向けの 400〜1150）は、明るいカフェでは白飛びの原因になるので消す
        GameObject oldRig = FindInScene("Room 2 Lighting Rig");
        if (oldRig != null)
        {
            foreach (Light light in oldRig.GetComponentsInChildren<Light>(true))
            {
                if (!light.enabled) continue;
                Undo.RecordObject(light, "Hide old lighting");
                light.enabled = false;
                studio.disabledLights.Add(light);
            }
        }

        // ほかに残っているライトを一覧にする（明るすぎる・暗すぎるときの手がかり）
        var report = new System.Text.StringBuilder();
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (!light.enabled || light.transform.IsChildOf(studio.transform)) continue;
            report.AppendLine($"  {light.name}（{light.type}） 明るさ {light.intensity:0.##}");
        }
        if (report.Length > 0) Debug.Log("猫カフェ以外で点いているライト:\n" + report);

        EditorUtility.SetDirty(studio);
    }

    private static GameObject FindSofa(Vector3 cameraPosition)
    {
        GameObject best = null;
        float bestScore = float.MaxValue;
        foreach (Renderer renderer in Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (!renderer.enabled || !IsVisibleIgnoringEnvironments(renderer.transform)) continue;
            Transform candidate = FindSofaAncestor(renderer.transform);
            if (candidate == null || candidate.GetComponentInParent<LiveStudioBackground>(true) != null) continue;

            // 名前が LowSofa のものを優先し、それ以外はカメラに近いものを選ぶ
            float score = Vector3.Distance(cameraPosition, renderer.bounds.center);
            if (candidate.name == "LowSofa") score -= 1000f;
            if (score < bestScore)
            {
                bestScore = score;
                best = candidate.gameObject;
            }
        }

        // 旧バージョンの設置で背景ごと非表示にされていた場合は、その背景を表示に戻す（ソファ以外は後で隠す）
        if (best != null && !best.activeInHierarchy)
        {
            for (Transform current = best.transform; current != null; current = current.parent)
            {
                if (current.gameObject.activeSelf) continue;
                Undo.RecordObject(current.gameObject, "Show sofa");
                current.gameObject.SetActive(true);
            }
        }

        return best;
    }

    // 自分と親がすべて表示中か（既存背景のルートだけは非表示でもよい）
    private static bool IsVisibleIgnoringEnvironments(Transform transform)
    {
        for (Transform current = transform; current != null; current = current.parent)
        {
            if (current.gameObject.activeSelf) continue;
            if (System.Array.IndexOf(EnvironmentNames, current.name) >= 0) continue;
            return false;
        }

        return true;
    }

    // 名前に sofa を含む、一番上の親（ソファ全体）を返す
    private static Transform FindSofaAncestor(Transform transform)
    {
        Transform found = null;
        for (Transform current = transform; current != null; current = current.parent)
        {
            if (current.name.ToLowerInvariant().Contains("sofa")) found = current;
        }

        return found;
    }

    private static Bounds GetBounds(GameObject target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers.Length > 0 ? renderers[0].bounds : new Bounds(target.transform.position, Vector3.one);
        foreach (Renderer renderer in renderers) bounds.Encapsulate(renderer.bounds);
        return bounds;
    }

    private static Vector3 Flat(Vector3 value)
    {
        value.y = 0f;
        return value.sqrMagnitude > 0.000001f ? value.normalized : Vector3.zero;
    }

    private static Material GetMaterial(string fileName, Shader shader)
    {
        string path = MaterialFolder + "/" + fileName;
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader);
            AssetDatabase.CreateAsset(material, path);
        }

        if (material.shader != shader) material.shader = shader;
        EditorUtility.SetDirty(material);
        return material;
    }

    private static void SetupLit(Material material, Color color, float smoothness, Texture2D texture)
    {
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", smoothness);
        material.SetFloat("_Metallic", 0f);
        if (texture != null) material.SetTexture("_BaseMap", texture);
        // 両面描画（裏から見ても抜けない）
        material.SetFloat("_Cull", (float)CullMode.Off);
        // 反射プローブ（古い背景が写り込んでいる）を使わない
        material.SetFloat("_EnvironmentReflections", 0f);
        material.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        EditorUtility.SetDirty(material);
    }

    // 明るいカフェ用のポストエフェクト：ブルームは控えめ（明るい壁が白く飛ばない）、露出は標準。
    // シーンの他の Volume より優先度を高くして上書きする。
    private static void SetupCafeVolume(LiveStudioBackground studio)
    {
        string path = MaterialFolder + "/Cafe Volume.asset";
        VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }

        Bloom bloom = GetOrAddVolumeComponent<Bloom>(profile);
        bloom.threshold.Override(1.3f);
        bloom.intensity.Override(0.28f);
        bloom.scatter.Override(0.6f);
        Tonemapping tonemapping = GetOrAddVolumeComponent<Tonemapping>(profile);
        tonemapping.mode.Override(TonemappingMode.Neutral);
        ColorAdjustments color = GetOrAddVolumeComponent<ColorAdjustments>(profile);
        color.postExposure.Override(studio.exposure);
        color.contrast.Override(4f);
        color.saturation.Override(-8f);
        Vignette vignette = GetOrAddVolumeComponent<Vignette>(profile);
        vignette.intensity.Override(0.24f);
        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();

        GameObject host = new GameObject(LiveStudioBackground.PostProcessingName);
        host.transform.SetParent(studio.transform, false);
        Volume volume = host.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 100f;
        volume.sharedProfile = profile;
    }

    private static T GetOrAddVolumeComponent<T>(VolumeProfile profile) where T : VolumeComponent
    {
        if (profile.TryGet(out T existing)) return existing;
        T component = profile.Add<T>(true);
        component.name = typeof(T).Name;
        AssetDatabase.AddObjectToAsset(component, profile);
        return component;
    }

    private static Material PosterMaterial(string fileName, Shader litShader, Texture2D texture)
    {
        Material material = GetMaterial(fileName, litShader);
        SetupLit(material, Color.white, 0.1f, texture);
        return material;
    }

    // 透明な部分を切り抜く（ラグの外側など）
    private static void SetAlphaClip(Material material)
    {
        material.SetFloat("_AlphaClip", 1f);
        material.SetFloat("_Cutoff", 0.5f);
        material.EnableKeyword("_ALPHATEST_ON");
        material.renderQueue = 2450;
        EditorUtility.SetDirty(material);
    }

    // ---- テクスチャの自動生成（PNG として Assets/LiveStudio に保存） ----
    // painter には画像内のピクセル座標（左下が 0,0、ピクセルの中心）が渡される。

    private static Texture2D CreateTexture(string fileName, int width, int height, System.Func<Vector2, Color> painter, bool clamp = false)
    {
        string path = MaterialFolder + "/" + fileName;
        Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, true);
        Color[] pixels = new Color[width * height];
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
            pixels[y * width + x] = painter(new Vector2(x + 0.5f, y + 0.5f));
        texture.SetPixels(pixels);
        texture.Apply();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(Application.dataPath, "..", path), texture.EncodeToPNG());
        Object.DestroyImmediate(texture);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer != null)
        {
            importer.wrapMode = clamp ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            importer.alphaIsTransparency = clamp;
            importer.anisoLevel = 4;
            importer.SaveAndReimport();
        }

        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // 1 枚 = 1.2m 四方。ヘリンボーン（シェブロン）張りの明るいオーク。幅 30cm の帯が 4 本、板の幅は 10cm。
    private static Color HerringboneOak(Vector2 p)
    {
        const float size = 512f;
        const int bands = 4, planksPerTile = 12;
        float u = p.x / size, v = p.y / size;
        int band = Mathf.FloorToInt(u * bands);
        float local = u * bands - band;
        float sign = band % 2 == 0 ? 1f : -1f;
        float q = v + sign * local / bands;
        float plankPos = Mathf.Repeat(q * planksPerTile, planksPerTile);
        int plank = Mathf.FloorToInt(plankPos);
        float across = plankPos - plank;
        float tone = 0.95f + 0.1f * Hash(band * 31 + plank);
        float grain = 0.97f + 0.03f * Mathf.Sin((local * 2f + Mathf.PerlinNoise(band * 5.1f + local * 1.5f, plank * 3.3f) * 2f) * 6.2831f)
                      + 0.025f * (Mathf.PerlinNoise(local * 25f + band * 9f, across * 2f + plank * 4f) - 0.5f);
        Color oak = new Color(0.56f, 0.42f, 0.3f) * tone * grain;
        float seamBand = Mathf.Min(local, 1f - local) * size / bands;
        float seamPlank = Mathf.Min(across, 1f - across) * size / planksPerTile;
        float seam = Mathf.Clamp01(Mathf.Min(seamBand, seamPlank) / 1.2f);
        Color color = Color.Lerp(oak * 0.82f, oak, seam);
        color.a = 1f;
        return color;
    }

    // 1 枚 = 1.5m 四方。あたたかい白に、ピンクとセージの小さな水玉
    private static Color DotWallpaper(Vector2 p)
    {
        const float size = 256f;
        Vector2 uv = p / size * 6f;
        int row = Mathf.FloorToInt(uv.y);
        uv.x += row % 2 == 0 ? 0f : 0.5f;
        Vector2 cell = new Vector2(uv.x - Mathf.Floor(uv.x), uv.y - row) - new Vector2(0.5f, 0.5f);
        int column = Mathf.FloorToInt(uv.x);
        float noise = Mathf.PerlinNoise(p.x * 0.05f, p.y * 0.05f) * 0.02f;
        Color color = new Color(0.985f - noise, 0.96f - noise, 0.925f - noise, 1f);
        float dot = Cover((cell.magnitude - 0.075f) * size / 6f);
        Color dotColor = (row + column) % 2 == 0 ? new Color(0.96f, 0.78f, 0.78f) : new Color(0.75f, 0.86f, 0.76f);
        return Color.Lerp(color, dotColor, dot * 0.7f);
    }

    // 幅 1.2m 分。セージグリーンの羽目板（10cm ごとの溝）
    private static Color SageBeadboard(Vector2 p)
    {
        const float width = 512f, height = 256f;
        float u = p.x / width * 12f;
        float local = u - Mathf.Floor(u);
        float shade = Mathf.Lerp(0.93f, 1.02f, p.y / height) + (Mathf.PerlinNoise(p.x * 0.02f, p.y * 0.2f) - 0.5f) * 0.03f;
        Color sage = new Color(0.36f, 0.44f, 0.33f) * shade;
        float groove = Cover((local * width / 12f - 2f));
        float highlight = Cover(Mathf.Abs(local * width / 12f - 3.5f) - 1f);
        Color color = Color.Lerp(sage, sage * 0.78f, groove);
        color = Color.Lerp(color, sage * 1.08f, highlight * 0.6f);
        color.a = 1f;
        return color;
    }

    // 家具用の明るい木目（縦方向）
    private static Color WoodGrain(Vector2 p)
    {
        float u = p.x / 256f, v = p.y / 256f;
        float rings = Mathf.Sin((u * 14f + Mathf.PerlinNoise(u * 2f, v * 3f) * 3f) * 6.2831f) * 0.5f + 0.5f;
        float fine = Mathf.PerlinNoise(u * 60f, v * 4f);
        Color color = Color.Lerp(new Color(0.58f, 0.43f, 0.3f), new Color(0.72f, 0.56f, 0.4f), rings * 0.6f + fine * 0.4f);
        color.a = 1f;
        return color;
    }

    // 猫の顔の形のラグ（外側は透明）。クリーム地にピンクの縁、ステッチ、にっこり目、ω の口
    private static Color CatRug(Vector2 p)
    {
        float head = Circle(p, new Vector2(256f, 230f), 196f);
        float ears = Mathf.Min(Triangle(p, new Vector2(84f, 330f), new Vector2(196f, 410f), new Vector2(104f, 494f)) - 14f,
                               Triangle(p, new Vector2(428f, 330f), new Vector2(316f, 410f), new Vector2(408f, 494f)) - 14f);
        float shape = Mathf.Min(head, ears);
        Color blush = new Color(0.5f, 0.6f, 0.42f), cream = new Color(0.86f, 0.8f, 0.68f), ink = new Color(0.36f, 0.3f, 0.24f);
        Color color = new Color(blush.r, blush.g, blush.b, Cover(shape));
        color = Over(color, cream, Cover(shape + 20f));
        // ステッチ（点線）
        float angle = Mathf.Atan2(p.y - 230f, p.x - 256f);
        float dash = Mathf.Repeat(angle * 30f + p.y * 0.05f, 1f) < 0.55f ? 1f : 0f;
        color = Over(color, blush, Cover(Mathf.Abs(shape + 34f) - 2.5f) * dash);
        // 耳の内側
        color = Over(color, new Color(0.66f, 0.74f, 0.56f), Cover(Triangle(p, new Vector2(118f, 352f), new Vector2(188f, 404f), new Vector2(126f, 452f)) - 6f));
        color = Over(color, new Color(0.66f, 0.74f, 0.56f), Cover(Triangle(p, new Vector2(394f, 352f), new Vector2(324f, 404f), new Vector2(386f, 452f)) - 6f));
        // にっこり目（上向きの弧）
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 eye = new Vector2(256f + side * 72f, 250f);
            float arc = p.y > eye.y ? Mathf.Abs(Vector2.Distance(p, eye) - 24f) - 5f : 99f;
            color = Over(color, ink, Cover(arc));
            color = Over(color, new Color(0.8f, 0.62f, 0.5f), Cover(Ellipse(p, new Vector2(256f + side * 112f, 196f), new Vector2(30f, 18f))) * 0.8f);
            // ひげ
            color = Over(color, ink, Cover(Segment(p, new Vector2(256f + side * 120f, 222f), new Vector2(256f + side * 180f, 236f)) - 3f));
            color = Over(color, ink, Cover(Segment(p, new Vector2(256f + side * 120f, 206f), new Vector2(256f + side * 178f, 196f)) - 3f));
        }
        color = Over(color, new Color(0.72f, 0.5f, 0.42f), Cover(Triangle(p, new Vector2(240f, 222f), new Vector2(272f, 222f), new Vector2(256f, 204f)) - 4f));
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 c = new Vector2(256f + side * 16f, 202f);
            float arc = p.y < c.y ? Mathf.Abs(Vector2.Distance(p, c) - 16f) - 3.5f : 99f;
            color = Over(color, ink, Cover(arc));
        }
        return color;
    }

    // ポスター：ピンクの水玉に、白猫の顔と小さなハート
    private static Color PosterCatFace(Vector2 p)
    {
        Vector2 cell = new Vector2(Mathf.Repeat(p.x, 40f), Mathf.Repeat(p.y + (Mathf.FloorToInt(p.x / 40f) % 2) * 20f, 40f)) - new Vector2(20f, 20f);
        Color color = Color.Lerp(new Color(0.98f, 0.84f, 0.84f, 1f), new Color(1f, 0.93f, 0.93f, 1f), Cover(cell.magnitude - 4f));
        DrawCatFace(ref color, p, new Vector2(200f, 240f), 1f, new Color(0.99f, 0.98f, 0.96f), true);
        color = Over(color, new Color(0.95f, 0.88f, 0.62f), Cover(p.y - 70f));
        for (int i = 0; i < 5; i++)
            color = Over(color, new Color(1f, 1f, 1f), Cover(PawShape(p, new Vector2(60f + i * 70f, 34f), 0.45f)));
        color = Over(color, new Color(0.95f, 0.55f, 0.62f), Cover(Heart(p, new Vector2(330f, 420f), 22f)));
        color = Over(color, new Color(0.95f, 0.55f, 0.62f), Cover(Heart(p, new Vector2(72f, 400f), 16f)));
        return color;
    }

    // ポスター：ミントの地に、大きな白い肉球とハート
    private static Color PosterPaw(Vector2 p)
    {
        Color color = new Color(0.74f, 0.9f, 0.84f, 1f);
        color = Over(color, new Color(0.84f, 0.95f, 0.9f), Cover(Circle(p, new Vector2(200f, 200f), 170f)));
        color = Over(color, Color.white, Cover(PawShape(p, new Vector2(200f, 180f), 2.4f)));
        color = Over(color, new Color(0.96f, 0.62f, 0.68f), Cover(Heart(p, new Vector2(200f, 160f), 26f)));
        return color;
    }

    // ポスター：バターイエローの地に、猫のラテアートのカップと湯気
    private static Color PosterLatte(Vector2 p)
    {
        Color color = new Color(1f, 0.92f, 0.68f, 1f);
        Color cup = new Color(0.99f, 0.98f, 0.96f);
        color = Over(color, new Color(0.92f, 0.8f, 0.55f), Cover(Ellipse(p, new Vector2(200f, 110f), new Vector2(150f, 26f))));
        color = Over(color, cup, Cover(Ellipse(p, new Vector2(200f, 116f), new Vector2(140f, 20f))));
        color = Over(color, cup, Cover(Mathf.Abs(Vector2.Distance(p, new Vector2(318f, 220f)) - 42f) - 13f));
        color = Over(color, cup, Cover(RoundBox(p, new Vector2(200f, 210f), new Vector2(120f, 90f), 40f)));
        color = Over(color, new Color(0.96f, 0.72f, 0.74f), Cover(Mathf.Abs(p.y - 190f) - 9f) * Cover(RoundBox(p, new Vector2(200f, 210f), new Vector2(120f, 90f), 40f)));
        color = Over(color, new Color(0.75f, 0.55f, 0.38f), Cover(Ellipse(p, new Vector2(200f, 298f), new Vector2(118f, 24f))));
        DrawCatFace(ref color, new Vector2((p.x - 200f) * 1f + 200f, (p.y - 298f) * 4.2f + 298f), new Vector2(200f, 296f), 0.5f, new Color(0.98f, 0.92f, 0.82f), false);
        for (int i = -1; i <= 1; i++)
        {
            float x0 = 200f + i * 40f;
            float wave = p.y > 340f && p.y < 450f ? Mathf.Abs(p.x - (x0 + 12f * Mathf.Sin((p.y - 340f) * 0.06f + i))) - 5f : 99f;
            color = Over(color, Color.white, Cover(wave) * 0.85f);
        }
        return color;
    }

    // 1 枚 = 1.5m 四方。横張りの山小屋風の板壁（はちみつ色、板ごとに濃淡、節あり）
    private static Color PlankWall(Vector2 p)
    {
        const float size = 256f;
        const int planks = 8;
        float v = p.y / size * planks;
        int plank = Mathf.FloorToInt(v);
        float across = v - plank;
        float u = p.x / size + Hash(plank * 7 + 3) * 3f;
        float tone = 0.9f + 0.16f * Hash(plank * 13 + 1);
        float grain = 0.95f + 0.05f * Mathf.Sin((across * 3f + Mathf.PerlinNoise(u * 3f, plank * 2.7f) * 4f) * 6.2831f)
                      + 0.04f * (Mathf.PerlinNoise(u * 40f, across * 3f + plank * 5f) - 0.5f);
        Color wood = new Color(0.62f, 0.47f, 0.32f) * tone * grain;
        // 節
        Vector2 knot = new Vector2(Mathf.Repeat(u * size, size) - size * Hash(plank * 3 + 11), (across - 0.5f) * size / planks);
        float knotRing = knot.magnitude;
        wood = Color.Lerp(wood, wood * 0.6f, Cover(knotRing - 3.5f) * (Hash(plank * 5) > 0.45f ? 1f : 0f));
        // 板の継ぎ目（影と、上側のかすかなハイライト）
        float seam = Mathf.Min(across, 1f - across) * size / planks;
        Color color = Color.Lerp(wood * 0.55f, wood, Mathf.Clamp01(seam / 1.6f));
        color = Color.Lerp(color, wood * 1.08f, Cover(Mathf.Abs((1f - across) * size / planks - 2.5f) - 0.8f) * 0.5f);
        color.a = 1f;
        return color;
    }

    // ポスター：森の夜。満月と木々のシルエット、切り株に座る黒猫の後ろ姿
    private static Color PosterMoonCat(Vector2 p)
    {
        Color color = Color.Lerp(new Color(0.22f, 0.3f, 0.3f, 1f), new Color(0.42f, 0.5f, 0.44f, 1f), Mathf.Clamp01(1f - p.y / 500f));
        Vector2 moonC = new Vector2(250f, 360f);
        color = Over(color, new Color(0.6f, 0.66f, 0.56f), Cover(Circle(p, moonC, 110f) * 0.25f) * 0.35f);
        color = Over(color, new Color(0.95f, 0.9f, 0.72f), Cover(Circle(p, moonC, 72f)));
        Color tree = new Color(0.14f, 0.2f, 0.17f);
        for (int i = 0; i < 6; i++)
        {
            float x = 20f + i * 72f + Hash(i + 40) * 30f;
            float h = 230f + Hash(i + 50) * 120f;
            float w = 46f + Hash(i + 60) * 20f;
            for (int tier = 0; tier < 3; tier++)
            {
                float baseY = 70f + tier * h * 0.25f;
                color = Over(color, tree, Cover(Triangle(p, new Vector2(x - w * (1f - tier * 0.2f), baseY), new Vector2(x + w * (1f - tier * 0.2f), baseY), new Vector2(x, baseY + h * 0.42f))));
            }
        }
        color = Over(color, new Color(0.18f, 0.24f, 0.19f), Cover(p.y - 80f - 8f * Mathf.Sin(p.x * 0.03f)));
        Color stump = new Color(0.3f, 0.23f, 0.18f);
        color = Over(color, stump, Cover(RoundBox(p, new Vector2(200f, 100f), new Vector2(46f, 26f), 6f)));
        Color cat = new Color(0.08f, 0.08f, 0.1f);
        color = Over(color, cat, Cover(Ellipse(p, new Vector2(200f, 160f), new Vector2(36f, 44f))));
        color = Over(color, cat, Cover(Circle(p, new Vector2(200f, 214f), 26f)));
        color = Over(color, cat, Cover(Triangle(p, new Vector2(178f, 226f), new Vector2(196f, 236f), new Vector2(182f, 258f)) - 2f));
        color = Over(color, cat, Cover(Triangle(p, new Vector2(222f, 226f), new Vector2(204f, 236f), new Vector2(218f, 258f)) - 2f));
        color = Over(color, cat, Cover(Mathf.Abs(Vector2.Distance(p, new Vector2(258f, 150f)) - 34f) - 6f) * (p.x > 236f && p.y < 170f ? 1f : 0f));
        for (int i = 0; i < 14; i++)
        {
            Vector2 star = new Vector2(Hash(i + 80) * 400f, 300f + Hash(i + 90) * 190f);
            color = Over(color, new Color(0.95f, 0.95f, 0.8f), Cover(Circle(p, star, 1.6f)) * 0.8f);
        }
        return color;
    }

    // ポスター：生成り地にシダの葉の植物画
    private static Color PosterFern(Vector2 p)
    {
        Color color = new Color(0.9f, 0.86f, 0.76f, 1f);
        color = Over(color, new Color(0.84f, 0.79f, 0.68f), Cover(-RoundBox(p, new Vector2(200f, 200f), new Vector2(178f, 178f), 4f)) * 0.6f);
        Color stem = new Color(0.32f, 0.42f, 0.26f);
        Vector2 Spine(float t) => new Vector2(200f + 40f * Mathf.Sin(t * 2.2f) * t, 40f + t * 320f);
        for (int i = 0; i < 24; i++)
        {
            float t0 = i / 24f, t1 = (i + 1) / 24f;
            color = Over(color, stem, Cover(Segment(p, Spine(t0), Spine(t1)) - 2.5f));
        }
        for (int i = 2; i < 22; i++)
        {
            float t = i / 24f;
            Vector2 c = Spine(t);
            float len = 92f * Mathf.Sin(t * 3.1f) + 8f;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 tip = c + new Vector2(side * len, len * 0.35f);
                Vector2 mid = (c + tip) * 0.5f;
                Vector2 dir = (tip - c).normalized;
                Vector2 local = new Vector2(Vector2.Dot(p - mid, dir), Vector2.Dot(p - mid, new Vector2(-dir.y, dir.x)));
                float leaflet = Ellipse(local, Vector2.zero, new Vector2(len * 0.5f, 7f + len * 0.04f));
                float serr = Mathf.Abs(Mathf.Sin(local.x * 0.45f)) * 4f;
                color = Over(color, Color.Lerp(new Color(0.36f, 0.5f, 0.3f), new Color(0.5f, 0.62f, 0.38f), Hash(i * 2 + side + 5)), Cover(leaflet + serr));
            }
        }
        return color;
    }

    // ポスター：秋色の地に、きのこと落ち葉
    private static Color PosterMushroom(Vector2 p)
    {
        Color color = new Color(0.82f, 0.66f, 0.46f, 1f);
        color = Over(color, new Color(0.46f, 0.52f, 0.32f), Cover(p.y - 110f - 10f * Mathf.Sin(p.x * 0.025f)));
        DrawMushroom(ref color, p, new Vector2(170f, 110f), 1f, new Color(0.72f, 0.36f, 0.26f));
        DrawMushroom(ref color, p, new Vector2(275f, 105f), 0.62f, new Color(0.62f, 0.46f, 0.3f));
        for (int i = 0; i < 6; i++)
        {
            Vector2 c = new Vector2(40f + Hash(i + 20) * 320f, 300f + Hash(i + 30) * 160f);
            float a = Hash(i + 35) * 6.28f;
            Vector2 d = p - c;
            Vector2 local = new Vector2(d.x * Mathf.Cos(a) + d.y * Mathf.Sin(a), -d.x * Mathf.Sin(a) + d.y * Mathf.Cos(a));
            color = Over(color, i % 2 == 0 ? new Color(0.72f, 0.42f, 0.22f) : new Color(0.62f, 0.6f, 0.3f), Cover(Ellipse(local, Vector2.zero, new Vector2(20f, 10f))));
        }
        return color;
    }

    private static void DrawMushroom(ref Color color, Vector2 p, Vector2 basePoint, float scale, Color cap)
    {
        Color stem = new Color(0.95f, 0.9f, 0.8f);
        color = Over(color, stem, Cover(RoundBox(p, basePoint + new Vector2(0f, 60f) * scale, new Vector2(24f, 60f) * scale, 12f * scale)));
        float capShape = Mathf.Max(Ellipse(p, basePoint + new Vector2(0f, 120f) * scale, new Vector2(95f, 80f) * scale), basePoint.y + 118f * scale - p.y);
        color = Over(color, cap, Cover(capShape));
        for (int i = 0; i < 5; i++)
        {
            Vector2 dot = basePoint + new Vector2((i - 2) * 34f, 150f + (i % 2) * 26f) * scale;
            color = Over(color, new Color(0.96f, 0.92f, 0.82f), Cover(Circle(p, dot, 10f * scale)) * Cover(capShape));
        }
    }

    // 白猫の顔（ポスター・ラテアート用）。scale=1 で頭の半径 120px
    private static void DrawCatFace(ref Color color, Vector2 p, Vector2 center, float scale, Color fur, bool details)
    {
        Vector2 Local(Vector2 v) => center + v * scale;
        float head = Ellipse(p, center, new Vector2(125f, 105f) * scale);
        float ears = Mathf.Min(Triangle(p, Local(new Vector2(-112f, 30f)), Local(new Vector2(-30f, 92f)), Local(new Vector2(-92f, 140f))) - 10f * scale,
                               Triangle(p, Local(new Vector2(112f, 30f)), Local(new Vector2(30f, 92f)), Local(new Vector2(92f, 140f))) - 10f * scale);
        float shape = Mathf.Min(head, ears);
        Color ink = new Color(0.32f, 0.24f, 0.24f);
        if (details) color = Over(color, new Color(0.85f, 0.7f, 0.7f), Cover(shape - 4f));
        color = Over(color, fur, Cover(shape));
        if (!details) return;
        color = Over(color, new Color(1f, 0.78f, 0.8f), Cover(Triangle(p, Local(new Vector2(-96f, 44f)), Local(new Vector2(-42f, 86f)), Local(new Vector2(-84f, 118f))) - 4f));
        color = Over(color, new Color(1f, 0.78f, 0.8f), Cover(Triangle(p, Local(new Vector2(96f, 44f)), Local(new Vector2(42f, 86f)), Local(new Vector2(84f, 118f))) - 4f));
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 eye = Local(new Vector2(side * 46f, 8f));
            color = Over(color, ink, Cover(Ellipse(p, eye, new Vector2(15f, 19f) * scale)));
            color = Over(color, Color.white, Cover(Circle(p, eye + new Vector2(-5f, 7f) * scale, 5f * scale)));
            color = Over(color, new Color(1f, 0.74f, 0.78f), Cover(Ellipse(p, Local(new Vector2(side * 78f, -30f)), new Vector2(18f, 10f) * scale)));
            color = Over(color, ink, Cover(Segment(p, Local(new Vector2(side * 70f, -14f)), Local(new Vector2(side * 128f, -4f))) - 2f));
            color = Over(color, ink, Cover(Segment(p, Local(new Vector2(side * 70f, -26f)), Local(new Vector2(side * 126f, -34f))) - 2f));
        }
        color = Over(color, new Color(0.96f, 0.56f, 0.62f), Cover(Triangle(p, Local(new Vector2(-12f, -16f)), Local(new Vector2(12f, -16f)), Local(new Vector2(0f, -30f))) - 3f));
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 c = Local(new Vector2(side * 12f, -32f));
            float arc = p.y < c.y ? Mathf.Abs(Vector2.Distance(p, c) - 12f * scale) - 2.5f : 99f;
            color = Over(color, ink, Cover(arc));
        }
    }

    private static float PawShape(Vector2 p, Vector2 center, float scale)
    {
        float d = Ellipse(p, center, new Vector2(30f, 25f) * scale);
        Vector2[] toes = { new Vector2(-32f, 28f), new Vector2(-12f, 44f), new Vector2(12f, 44f), new Vector2(32f, 28f) };
        foreach (Vector2 toe in toes) d = Mathf.Min(d, Ellipse(p, center + toe * scale, new Vector2(11f, 13f) * scale));
        return d;
    }

    private static float Heart(Vector2 p, Vector2 center, float size)
    {
        float lobes = Mathf.Min(Circle(p, center + new Vector2(-0.5f, 0.35f) * size, 0.62f * size), Circle(p, center + new Vector2(0.5f, 0.35f) * size, 0.62f * size));
        float tip = Triangle(p, center + new Vector2(-1.08f, 0.15f) * size, center + new Vector2(1.08f, 0.15f) * size, center + new Vector2(0f, -1.05f) * size);
        return Mathf.Min(lobes, tip);
    }

    // ---- 2D の形（符号付き距離。単位はピクセル、内側が負） ----

    private static float Cover(float distance) => Mathf.Clamp01(0.5f - distance);

    private static Color Over(Color below, Color above, float amount)
    {
        float a = Mathf.Clamp01(above.a * amount);
        float outA = a + below.a * (1f - a);
        if (outA <= 0f) return new Color(0f, 0f, 0f, 0f);
        Color rgb = (above * a + below * below.a * (1f - a)) / outA;
        return new Color(rgb.r, rgb.g, rgb.b, outA);
    }

    private static float Circle(Vector2 p, Vector2 c, float r) => Vector2.Distance(p, c) - r;

    private static float Ellipse(Vector2 p, Vector2 c, Vector2 r)
    {
        Vector2 q = new Vector2((p.x - c.x) / r.x, (p.y - c.y) / r.y);
        return (q.magnitude - 1f) * Mathf.Min(r.x, r.y);
    }

    private static float RoundBox(Vector2 p, Vector2 c, Vector2 half, float r)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - c.x) - half.x + r, Mathf.Abs(p.y - c.y) - half.y + r);
        Vector2 outside = new Vector2(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f));
        return outside.magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    private static float Segment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / Vector2.Dot(ba, ba));
        return (pa - ba * h).magnitude;
    }

    private static float Triangle(Vector2 p, Vector2 p0, Vector2 p1, Vector2 p2)
    {
        Vector2 e0 = p1 - p0, e1 = p2 - p1, e2 = p0 - p2;
        Vector2 v0 = p - p0, v1 = p - p1, v2 = p - p2;
        Vector2 pq0 = v0 - e0 * Mathf.Clamp01(Vector2.Dot(v0, e0) / Vector2.Dot(e0, e0));
        Vector2 pq1 = v1 - e1 * Mathf.Clamp01(Vector2.Dot(v1, e1) / Vector2.Dot(e1, e1));
        Vector2 pq2 = v2 - e2 * Mathf.Clamp01(Vector2.Dot(v2, e2) / Vector2.Dot(e2, e2));
        float s = Mathf.Sign(e0.x * e2.y - e0.y * e2.x);
        Vector2 d = Vector2.Min(Vector2.Min(
                new Vector2(Vector2.Dot(pq0, pq0), s * (v0.x * e0.y - v0.y * e0.x)),
                new Vector2(Vector2.Dot(pq1, pq1), s * (v1.x * e1.y - v1.y * e1.x))),
            new Vector2(Vector2.Dot(pq2, pq2), s * (v2.x * e2.y - v2.y * e2.x)));
        return -Mathf.Sqrt(d.x) * Mathf.Sign(d.y);
    }

    private static float Hash(int n)
    {
        return Mathf.Repeat(Mathf.Sin(n * 127.1f) * 43758.5453f, 1f);
    }

    private static GameObject FindInScene(string name)
    {
        foreach (GameObject go in Resources.FindObjectsOfTypeAll<GameObject>())
        {
            if (go.name == name && go.scene.IsValid() && !EditorUtility.IsPersistent(go)) return go;
        }

        return null;
    }
}
