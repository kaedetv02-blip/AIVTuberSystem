using System.Collections.Generic;
using UniVRM10;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// モデルを入れ直して T ポーズのまま動かなくなったクロエ・ルルに、元のシーンで付いていた設定を付け直す。
/// ・Animator に KuroeAnim / RuruAnim を割り当てる（T ポーズの原因）
/// ・Rigidbody / AudioSource / AvatarFace / SimpleLipSync / CharacterMover（ルルは RuruPhoneDrinkAfk も）を元の値で付ける
/// ・AIManager のキャラ参照（Animator・顔・声・エフェクト位置）をつなぎ直す
/// ・キャラの位置・向きを元の座る位置へ戻す（再生中のカメラ構図はこの位置から自動で決まる）
/// ・Main Camera を元の位置・向き・画角へ戻す（別メニュー）
/// 値は GitHub に保存されていた SampleScene の設定。すでに付いている部品は残し、空の参照だけ埋める。
/// </summary>
public static class CharacterRestoreTool
{
    private const string KuroeControllerGuid = "66337942bc3dffb4aaa2449473f1a49f";
    private const string RuruControllerGuid = "992afb296c7bb9d4eaba77ce0f3dccf1";
    private const string PhoneModelGuid = "af611fa7316d2e942bf4112e139b7e07";
    private const string DrinkModelGuid = "9d0766a480860f74288d7af5285fe41d";
    private const string PhonePoseSettingsGuid = "d18787b445504584eba2084288cab476";

    [MenuItem("AIVTuber/キャラ/消えたキャラの設定を復元（クロエ・ルル）")]
    private static void RestoreCharacters()
    {
        var log = new List<string>();
        AIManager manager = Object.FindFirstObjectByType<AIManager>();
        if (manager == null) log.Add("⚠ AIManager がシーンにありません（参照のつなぎ直しは省略）");

        GameObject kuroe = FindCharacter("Kuroe", manager != null && manager.kuroeAnim != null ? manager.kuroeAnim.gameObject : null);
        GameObject ruru = FindCharacter("Ruru", manager != null && manager.ruruAnim != null ? manager.ruruAnim.gameObject : null);
        if (kuroe == null || ruru == null)
        {
            EditorUtility.DisplayDialog("キャラの設定を復元",
                "Hierarchy に「Kuroe」「Ruru」という名前のキャラが見つかりません。\n" +
                "モデル（VRM）をシーンに置いて、名前を Kuroe / Ruru にしてから、もう一度実行してください。", "OK");
            return;
        }

        Transform center = FindSceneObject("CenterPoint");
        if (center == null) log.Add("⚠ CenterPoint が見つかりません（CharacterMover の Target Center は空のまま）");

        Character k = SetupCharacter(kuroe, "クロエ", KuroeControllerGuid, "KuroeAnim", center,
            new Vector3(1.15f, 0f, 0f), ruruExtraSeatedYOffset: -0.1f, danceStateName: "どーも、天才です", log);
        Character r = SetupCharacter(ruru, "ルル", RuruControllerGuid, "RuruAnim", center,
            new Vector3(1.75f, 0f, 0f), ruruExtraSeatedYOffset: 0f, danceStateName: "01-TikTok_かわいくてごめん", log);

        SetupRuruPhoneAfk(ruru, r, k, log);

        if (manager != null)
        {
            Undo.RecordObject(manager, "Restore character references");
            manager.kuroeAnim = k.animator;
            manager.ruruAnim = r.animator;
            manager.kuroeFace = k.face;
            manager.ruruFace = r.face;
            manager.kuroeAudio = k.audio;
            manager.ruruAudio = r.audio;
            manager.kuroeEffectPoint = kuroe.transform;
            manager.ruruEffectPoint = ruru.transform;
            EditorUtility.SetDirty(manager);
            log.Add("✔ AIManager のキャラ参照をつなぎ直しました");
        }

        EditorSceneManager.MarkSceneDirty(kuroe.scene);
        string message = string.Join("\n", log) + "\n\nシーンを保存（Ctrl+S）してから再生してください。";
        Debug.Log("[キャラ復元]\n" + message);
        EditorUtility.DisplayDialog("キャラの設定を復元", message, "OK");
    }

    // ---- モデルの差し替え：シーンのキャラに付けた部品・設定は残したまま、元のモデル（VRM）だけを入れ替える ----

    [MenuItem("AIVTuber/キャラ/クロエのモデルを差し替え（Project で選んだ VRM）")]
    private static void ReplaceKuroeModel() => ReplaceModel("Kuroe", "クロエ");

    [MenuItem("AIVTuber/キャラ/ルルのモデルを差し替え（Project で選んだ VRM）")]
    private static void ReplaceRuruModel() => ReplaceModel("Ruru", "ルル");

    [MenuItem("AIVTuber/キャラ/クロエのモデルを差し替え（Project で選んだ VRM）", true)]
    [MenuItem("AIVTuber/キャラ/ルルのモデルを差し替え（Project で選んだ VRM）", true)]
    private static bool CanReplaceModel() => GetSelectedModel(out _) != null;

    private static GameObject GetSelectedModel(out string path)
    {
        path = Selection.activeObject != null ? AssetDatabase.GetAssetPath(Selection.activeObject) : null;
        if (string.IsNullOrEmpty(path)) return null;
        string extension = System.IO.Path.GetExtension(path).ToLowerInvariant();
        if (extension != ".vrm" && extension != ".prefab" && extension != ".fbx") return null;
        return AssetDatabase.LoadAssetAtPath<GameObject>(path);
    }

    private static void ReplaceModel(string characterName, string label)
    {
        GameObject model = GetSelectedModel(out string modelPath);
        AIManager manager = Object.FindFirstObjectByType<AIManager>();
        Animator managed = manager == null ? null : characterName == "Kuroe" ? manager.kuroeAnim : manager.ruruAnim;
        GameObject character = FindCharacter(characterName, managed != null ? managed.gameObject : null);
        if (model == null || character == null)
        {
            EditorUtility.DisplayDialog("モデルの差し替え",
                model == null ? "Project ウィンドウで、使いたいモデル（.vrm）を1つ選んでから実行してください。"
                              : $"Hierarchy に「{characterName}」が見つかりません。", "OK");
            return;
        }

        GameObject instanceRoot = PrefabUtility.GetOutermostPrefabInstanceRoot(character);
        string current = instanceRoot != null
            ? AssetDatabase.GetAssetPath(PrefabUtility.GetCorrespondingObjectFromSource(instanceRoot))
            : "（プレハブではないオブジェクト）";
        if (!EditorUtility.DisplayDialog("モデルの差し替え",
                $"{label}のモデルを差し替えます。\n\n今: {current}\n新: {modelPath}\n\n" +
                "付けている部品（表情・口パク・移動など）と位置はそのまま残します。",
                "差し替える", "やめる"))
            return;

        if (instanceRoot != null && instanceRoot == character)
        {
            var settings = new PrefabReplacingSettings
            {
                objectMatchMode = ObjectMatchMode.ByHierarchy,
                prefabOverridesOptions = PrefabOverridesOptions.KeepAllPossibleOverrides,
                logInfo = false,
            };
            PrefabUtility.ReplacePrefabAssetOfPrefabInstance(instanceRoot, model, settings, InteractionMode.UserAction);
        }
        else
        {
            EditorUtility.DisplayDialog("モデルの差し替え",
                $"「{characterName}」がモデルのプレハブとして置かれていないため、自動では差し替えられません。\n" +
                "新しいモデルをシーンに置いて名前を変え、「消えたキャラの設定を復元」を実行してください。", "OK");
            return;
        }

        EditorSceneManager.MarkSceneDirty(character.scene);
        Selection.activeGameObject = character;
        EditorUtility.DisplayDialog("モデルの差し替え",
            $"{label}のモデルを {System.IO.Path.GetFileName(modelPath)} に差し替えました。\n" +
            "続けて「消えたキャラの設定を復元（クロエ・ルル）」を実行してから、シーンを保存（Ctrl+S）してください。", "OK");
    }

    [MenuItem("AIVTuber/キャラ/カメラを元の位置に戻す")]
    private static void RestoreCamera()
    {
        Camera camera = null;
        foreach (Camera candidate in Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (candidate.name == "Main Camera" && candidate.transform.parent == null) { camera = candidate; break; }
        if (camera == null) camera = Camera.main;
        if (camera == null)
        {
            EditorUtility.DisplayDialog("カメラを元の位置に戻す", "Main Camera が見つかりません。", "OK");
            return;
        }

        Undo.RecordObject(camera.transform, "Restore camera");
        Undo.RecordObject(camera, "Restore camera");
        camera.transform.SetPositionAndRotation(new Vector3(1.63f, 1.151f, 2.223f), Quaternion.Euler(8.45f, 180f, 0f));
        camera.fieldOfView = 60f;
        camera.nearClipPlane = 0.02f;
        camera.farClipPlane = 1000f;
        EditorSceneManager.MarkSceneDirty(camera.gameObject.scene);
        Selection.activeGameObject = camera.gameObject;
        EditorUtility.DisplayDialog("カメラを元の位置に戻す",
            "Main Camera を元の位置 (1.63, 1.151, 2.223)・向き (8.45, 180, 0)・画角 60 に戻しました。\nシーンを保存してください。", "OK");
    }

    private struct Character
    {
        public Animator animator;
        public AudioSource audio;
        public AvatarFace face;
    }

    private static Character SetupCharacter(GameObject go, string label, string controllerGuid, string controllerName,
        Transform center, Vector3 seatPosition, float ruruExtraSeatedYOffset, string danceStateName, List<string> log)
    {
        var result = new Character();

        // ---- 位置・向き：再生開始時のこの位置が「座る場所」になり、カメラもキャラの頭と腰から自動で構図を決める ----
        Undo.RecordObject(go.transform, "Restore character transform");
        if (go.transform.parent != null)
        {
            Undo.SetTransformParent(go.transform, null, "Restore character transform");
            log.Add($"✔ {label}: 親オブジェクトから外してシーン直下へ移しました");
        }
        go.transform.SetPositionAndRotation(seatPosition, Quaternion.identity);
        go.transform.localScale = Vector3.one;
        log.Add($"✔ {label}: 位置を元の ({seatPosition.x}, {seatPosition.y}, {seatPosition.z})・向き (0, 0, 0) に戻しました");

        // ---- Animator：コントローラーが空だと T ポーズのまま動かない ----
        Animator animator = go.GetComponent<Animator>();
        if (animator == null) animator = Undo.AddComponent<Animator>(go);
        Undo.RecordObject(animator, "Restore animator");
        AnimatorController controller = LoadAsset<AnimatorController>(controllerGuid, controllerName + " t:AnimatorController");
        if (controller != null)
        {
            animator.runtimeAnimatorController = controller;
            log.Add($"✔ {label}: Animator に {controller.name} を割り当てました");
        }
        else log.Add($"⚠ {label}: {controllerName}.controller が見つかりません（Project で探して Animator の Controller へ入れてください）");
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        animator.enabled = true;
        if (animator.avatar == null || !animator.avatar.isHuman)
            log.Add($"⚠ {label}: Animator の Avatar が Humanoid ではありません（VRM の Import 設定を確認してください）");
        result.animator = animator;

        // ---- Rigidbody（キネマティック）----
        Rigidbody body = go.GetComponent<Rigidbody>();
        if (body == null) body = Undo.AddComponent<Rigidbody>(go);
        Undo.RecordObject(body, "Restore rigidbody");
        body.isKinematic = true;
        body.useGravity = true;

        // ---- 声の AudioSource ----
        AudioSource audio = go.GetComponent<AudioSource>();
        if (audio == null) audio = Undo.AddComponent<AudioSource>(go);
        Undo.RecordObject(audio, "Restore audio");
        audio.playOnAwake = false;
        audio.loop = false;
        audio.volume = 1f;
        audio.spatialBlend = 0f;
        result.audio = audio;

        // ---- 表情・まばたき ----
        AvatarFace face = go.GetComponent<AvatarFace>();
        if (face == null) face = Undo.AddComponent<AvatarFace>(go);
        Undo.RecordObject(face, "Restore face");
        if (face.vrm == null) face.vrm = go.GetComponentInChildren<Vrm10Instance>(true);
        if (face.vrm == null) log.Add($"⚠ {label}: Vrm10Instance がありません（VRM 1.0 として読み込んだモデルか確認してください）");
        face.autoBlink = true;
        face.blinkInterval = new Vector2(2.5f, 6f);
        face.blinkCloseSeconds = 0.07f;
        face.blinkOpenSeconds = 0.12f;
        result.face = face;

        // ---- 口パク ----
        SimpleLipSync lipSync = go.GetComponent<SimpleLipSync>();
        if (lipSync == null) lipSync = Undo.AddComponent<SimpleLipSync>(go);
        Undo.RecordObject(lipSync, "Restore lip sync");
        lipSync.audioSource = audio;
        lipSync.faceProxy = face;
        lipSync.sensitivity = 50f;
        lipSync.enableLipSync = true;

        // ---- ソファへの移動・着席 ----
        CharacterMover mover = go.GetComponent<CharacterMover>();
        if (mover == null) mover = Undo.AddComponent<CharacterMover>(go);
        Undo.RecordObject(mover, "Restore mover");
        mover.moveSpeed = 1f;
        if (center != null) mover.targetCenter = center;
        mover.sittingDownApproachOffset = 0.12f;
        mover.seatedYOffset = 0f;
        mover.ruruExtraSeatedYOffset = ruruExtraSeatedYOffset;
        mover.commonExtraSeatedYOffset = 0f;
        mover.danceStateName = danceStateName;

        foreach (Object component in new Object[] { animator, body, audio, face, lipSync, mover })
            EditorUtility.SetDirty(component);
        log.Add($"✔ {label}: 表情・口パク・声・移動の部品を付けました");
        return result;
    }

    private static void SetupRuruPhoneAfk(GameObject ruru, Character r, Character k, List<string> log)
    {
        RuruPhoneDrinkAfk afk = ruru.GetComponent<RuruPhoneDrinkAfk>();
        if (afk == null) afk = Undo.AddComponent<RuruPhoneDrinkAfk>(ruru);
        Undo.RecordObject(afk, "Restore phone AFK");
        afk.animator = r.animator;
        afk.speechAudio = r.audio;
        afk.otherCharacterSpeechAudio = k.audio;
        if (afk.phonePrefab == null) afk.phonePrefab = LoadAsset<GameObject>(PhoneModelGuid, "IPhone 14 pro t:Model");
        if (afk.drinkPrefab == null) afk.drinkPrefab = LoadAsset<GameObject>(DrinkModelGuid, "MonsterCan t:Model");
        if (afk.persistentPoseSettings == null)
            afk.persistentPoseSettings = LoadAsset<RuruPhoneDrinkAfkPoseSettings>(PhonePoseSettingsGuid, "RuruPhoneDrinkAfkPoseSettings");
        afk.enableAfk = false;
        afk.minimumInterval = 45f;
        afk.maximumInterval = 90f;
        afk.minimumDuration = 18f;
        afk.maximumDuration = 32f;
        afk.allowDuringSpeech = true;
        afk.phoneLocalPosition = new Vector3(0.01f, 0.025f, 0.015f);
        afk.phoneLocalEulerAngles = new Vector3(90f, 0f, -90f);
        afk.phoneLocalScale = new Vector3(0.01f, 0.01f, 0.01f);
        afk.phoneMeshLocalPosition = new Vector3(8.71f, -3.88f, 7.03f);
        afk.phoneMeshLocalEulerAngles = new Vector3(60.851f, -21.224f, -152.948f);
        afk.phoneMeshLocalScale = new Vector3(5.8f, 5.8f, 5.8f);
        afk.phoneGripOffset = new Vector3(0f, -0.01f, 0.01f);
        afk.drinkLocalPosition = new Vector3(0.0544f, -0.0293f, 0.0515f);
        afk.drinkLocalEulerAngles = new Vector3(-44.498f, -263.73f, 93.987f);
        afk.drinkLocalScale = new Vector3(-0.025f, -0.025f, -0.025f);
        afk.drinkGripOffset = new Vector3(0f, -0.015f, 0.01f);
        afk.propBaseColorMultiplier = 0.4f;
        EditorUtility.SetDirty(afk);
        if (afk.phonePrefab == null || afk.drinkPrefab == null)
            log.Add("⚠ ルル: スマホ / 缶のモデルが見つかりません（RuruPhoneDrinkAfk の欄に手で入れてください）");
        else log.Add("✔ ルル: スマホ・ドリンク待機の設定を付けました");
    }

    private static GameObject FindCharacter(string name, GameObject fromManager)
    {
        if (fromManager != null && fromManager.scene.IsValid()) return fromManager;
        Transform found = FindSceneObject(name);
        return found != null ? found.gameObject : null;
    }

    private static Transform FindSceneObject(string name)
    {
        foreach (GameObject root in EditorSceneManager.GetActiveScene().GetRootGameObjects())
            if (root.name == name) return root.transform;
        foreach (Transform t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (t.name == name) return t;
        return null;
    }

    // まず元の GUID で探し、見つからなければ（移動・入れ直しで GUID が変わった場合）名前で探す
    private static T LoadAsset<T>(string guid, string searchFilter) where T : Object
    {
        string path = AssetDatabase.GUIDToAssetPath(guid);
        T asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        foreach (string candidate in AssetDatabase.FindAssets(searchFilter))
        {
            asset = AssetDatabase.LoadAssetAtPath<T>(AssetDatabase.GUIDToAssetPath(candidate));
            if (asset != null) return asset;
        }
        return null;
    }
}
