using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using TMPro;

[InitializeOnLoad]
public static class PhaseSystemSceneSetup
{
    private const string TargetScenePath = "Assets/Scenes/SampleScene.unity";
    private const string PhaseSystemRootName = "[Phase System]";
    private const string IceSurvivalRootName = "IceSurvivalBoard";

    static PhaseSystemSceneSetup()
    {
        EditorApplication.delayCall += SetupPhaseSystemAutomatically;
        EditorApplication.playModeStateChanged += state =>
        {
            if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += SetupPhaseSystemAutomatically;
        };
    }

    [MenuItem("Tools/AIVTuber/Setup Phase System in SampleScene (フェーズ・タイマー自動セットアップ)")]
    public static void SetupPhaseSystemManual()
    {
        bool ok = ExecuteSetup(true);
        if (ok)
        {
            Debug.Log("<color=green>[PhaseSystemSceneSetup]</color> フェーズ進行システム・16:9タイマーUI・IceSurvivalのセットアップが完了しました！");
        }
    }

    private static void SetupPhaseSystemAutomatically()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            return;

        Scene scene = SceneManager.GetSceneByPath(TargetScenePath);
        if (!scene.isLoaded) return;
        IceSurvivalManager existingBoard = UnityEngine.Object.FindFirstObjectByType<IceSurvivalManager>(FindObjectsInactive.Include);
        if (existingBoard != null && existingBoard.GetComponent<IceSurvivalArenaView>() != null)
        {
            AudioClip expectedExplosion = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/roblox-explosion-sound.mp3");
            AudioClip expectedChat = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/すとろべりーどるちぇ-1時間ver.mp3");
            AudioClip expectedGame = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/Escape-Loop-Game-BGM.mp3");
            AudioClip expectedJump = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/mario-bros-jump.mp3");
            AudioClip expectedTileStep = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/tile-step.mp3");
            SerializedObject boardSettings = new SerializedObject(existingBoard);
            SerializedProperty sound = boardSettings.FindProperty("explosionSound");
            SerializedProperty tileStepSound = boardSettings.FindProperty("tileStepSound");
            SerializedProperty warning = boardSettings.FindProperty("warningDuration");
            SerializedProperty colorfulSpace = new SerializedObject(existingBoard.GetComponent<IceSurvivalArenaView>()).FindProperty("useColorfulSpace");
            Transform phase = Array.Find(scene.GetRootGameObjects(), root => root.name == PhaseSystemRootName)?.transform;
            AudioSource chat = phase != null ? phase.Find("ChatBGMAudioSource")?.GetComponent<AudioSource>() : null;
            AudioSource game = phase != null ? phase.Find("GameBGMAudioSource")?.GetComponent<AudioSource>() : null;
            bool participantsReady = true;
            foreach (IceSurvivalParticipant participant in UnityEngine.Object.FindObjectsByType<IceSurvivalParticipant>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedProperty jump = new SerializedObject(participant).FindProperty("jumpSound");
                participantsReady &= jump != null && jump.objectReferenceValue == expectedJump;
            }
            bool agentsReady = true;
            foreach (AICharacterController agent in UnityEngine.Object.FindObjectsByType<AICharacterController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                SerializedObject agentSettings = new SerializedObject(agent);
                SerializedProperty speed = agentSettings.FindProperty("moveSpeed");
                SerializedProperty jumpHeight = agentSettings.FindProperty("jumpHeight");
                SerializedProperty jumpBoost = agentSettings.FindProperty("jumpForwardBoost");
                SerializedProperty lateralPreference = agentSettings.FindProperty("lateralPreference");
                agentsReady &= speed != null && Mathf.Approximately(speed.floatValue, 2.7f) &&
                    jumpHeight != null && Mathf.Approximately(jumpHeight.floatValue, 1.1f) &&
                    jumpBoost != null && Mathf.Approximately(jumpBoost.floatValue, 2.0f) &&
                    lateralPreference != null && Mathf.Abs(lateralPreference.floatValue) >= 0.7f;
            }
            if (sound != null && sound.objectReferenceValue == expectedExplosion &&
                tileStepSound != null && tileStepSound.objectReferenceValue == expectedTileStep &&
                warning != null && warning.floatValue >= 1.84f &&
                colorfulSpace != null && colorfulSpace.boolValue &&
                chat != null && chat.clip == expectedChat && game != null && game.clip == expectedGame &&
                participantsReady && agentsReady) return;
        }
        ExecuteSetup(false);
    }

    public static bool ExecuteSetup(bool forceRecreate)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return false;
        Scene scene = SceneManager.GetSceneByPath(TargetScenePath);
        bool wasDirty = scene.isLoaded && scene.isDirty;
        bool shouldClose = false;

        if (!scene.isLoaded)
        {
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.path == TargetScenePath)
            {
                scene = activeScene;
            }
            else
            {
                scene = EditorSceneManager.OpenScene(TargetScenePath, OpenSceneMode.Additive);
                shouldClose = true;
            }
        }

        if (!scene.IsValid())
            return false;

        // 1. AIManager を探してキャラクターの Animator を取得
        AIManager aiManager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        Animator kuroeAnim = aiManager != null ? aiManager.kuroeAnim : null;
        Animator ruruAnim = aiManager != null ? aiManager.ruruAnim : null;

        // Stand Up アニメーションクリップのロード
        AnimationClip standClip = null;
        string standFbxPath = "Assets/X Bot@Stand Up.fbx";
        if (File.Exists(standFbxPath))
        {
            foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(standFbxPath))
            {
                if (obj is AnimationClip clip && !clip.name.StartsWith("__preview__"))
                {
                    standClip = clip;
                    break;
                }
            }
        }

        // 2. IceSurvivalManager のセットアップ
        IceSurvivalManager iceSurvival = UnityEngine.Object.FindFirstObjectByType<IceSurvivalManager>(FindObjectsInactive.Include);
        if (iceSurvival == null)
        {
            GameObject iceBoardGo = new GameObject(IceSurvivalRootName);
            SceneManager.MoveGameObjectToScene(iceBoardGo, scene);
            iceBoardGo.transform.position = new Vector3(1.5f, 0f, 1.5f);
            iceSurvival = iceBoardGo.AddComponent<IceSurvivalManager>();
            EditorUtility.SetDirty(iceBoardGo);
        }

        // スポーンポイントの作成（盤面 1.5, 0, 1.5 の上の左右）
        Transform spawn1 = iceSurvival.transform.Find("SpawnPoint1");
        if (spawn1 == null)
        {
            GameObject sp1Go = new GameObject("SpawnPoint1");
            sp1Go.transform.SetParent(iceSurvival.transform, false);
            sp1Go.transform.localPosition = new Vector3(-0.6f, 0.15f, 0f);
            spawn1 = sp1Go.transform;
        }
        Transform spawn2 = iceSurvival.transform.Find("SpawnPoint2");
        if (spawn2 == null)
        {
            GameObject sp2Go = new GameObject("SpawnPoint2");
            sp2Go.transform.SetParent(iceSurvival.transform, false);
            sp2Go.transform.localPosition = new Vector3(0.6f, 0.15f, 0f);
            spawn2 = sp2Go.transform;
        }

        // キャラクターに IceSurvivalParticipant を設定
        IceSurvivalParticipant kuroeParticipant = null;
        if (kuroeAnim != null)
        {
            kuroeParticipant = kuroeAnim.GetComponent<IceSurvivalParticipant>();
            if (kuroeParticipant == null)
            {
                kuroeParticipant = kuroeAnim.gameObject.AddComponent<IceSurvivalParticipant>();
            }
            SerializedObject pSo = new SerializedObject(kuroeParticipant);
            pSo.FindProperty("animator").objectReferenceValue = kuroeAnim;
            pSo.FindProperty("spawnPoint").objectReferenceValue = spawn1;
            if (standClip != null) pSo.FindProperty("standingClip").objectReferenceValue = standClip;
            pSo.ApplyModifiedProperties();
        }

        IceSurvivalParticipant ruruParticipant = null;
        if (ruruAnim != null)
        {
            ruruParticipant = ruruAnim.GetComponent<IceSurvivalParticipant>();
            if (ruruParticipant == null)
            {
                ruruParticipant = ruruAnim.gameObject.AddComponent<IceSurvivalParticipant>();
            }
            SerializedObject pSo = new SerializedObject(ruruParticipant);
            pSo.FindProperty("animator").objectReferenceValue = ruruAnim;
            pSo.FindProperty("spawnPoint").objectReferenceValue = spawn2;
            if (standClip != null) pSo.FindProperty("standingClip").objectReferenceValue = standClip;
            pSo.ApplyModifiedProperties();
        }

        // IceSurvivalManager のプロパティ設定
        SerializedObject iceSurvivalSo = new SerializedObject(iceSurvival);
        SerializedProperty char1Prop = iceSurvivalSo.FindProperty("character1");
        SerializedProperty char2Prop = iceSurvivalSo.FindProperty("character2");
        SerializedProperty floorProp = iceSurvivalSo.FindProperty("floorPrefab");
        SerializedProperty respawn1Prop = iceSurvivalSo.FindProperty("respawnPoint1");
        SerializedProperty respawn2Prop = iceSurvivalSo.FindProperty("respawnPoint2");

        if (char1Prop != null && kuroeAnim != null) char1Prop.objectReferenceValue = kuroeAnim.transform;
        if (char2Prop != null && ruruAnim != null) char2Prop.objectReferenceValue = ruruAnim.transform;
        if (respawn1Prop != null) respawn1Prop.objectReferenceValue = spawn1;
        if (respawn2Prop != null) respawn2Prop.objectReferenceValue = spawn2;

        // floorPrefab が空の場合、プリミティブCubeのPrefabを作成・割り当て
        if (floorProp != null && floorProp.objectReferenceValue == null)
        {
            string prefabFolder = "Assets/IceSurvival";
            if (!AssetDatabase.IsValidFolder(prefabFolder))
            {
                AssetDatabase.CreateFolder("Assets", "IceSurvival");
            }
            string prefabPath = "Assets/IceSurvival/IceTilePrefab.prefab";
            GameObject tilePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (tilePrefab == null)
            {
                GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
                cube.transform.localScale = new Vector3(0.95f, 0.15f, 0.95f);
                Rigidbody rb = cube.AddComponent<Rigidbody>();
                rb.isKinematic = true;

                Shader urpLit = Shader.Find("Universal Render Pipeline/Lit");
                if (urpLit != null)
                {
                    Material iceMat = new Material(urpLit);
                    iceMat.name = "Mat_IceTile";
                    iceMat.SetColor("_BaseColor", new Color(0.65f, 0.90f, 1f, 0.95f));
                    iceMat.SetFloat("_Smoothness", 0.9f);
                    AssetDatabase.CreateAsset(iceMat, "Assets/IceSurvival/Mat_IceTile.mat");
                    cube.GetComponent<Renderer>().sharedMaterial = iceMat;
                }

                tilePrefab = PrefabUtility.SaveAsPrefabAsset(cube, prefabPath);
                UnityEngine.Object.DestroyImmediate(cube);
            }
            floorProp.objectReferenceValue = tilePrefab;
        }
        iceSurvivalSo.ApplyModifiedProperties();

        // 3. [Phase System] GameObject のセットアップ
        GameObject phaseSystemGo = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == PhaseSystemRootName)
            {
                phaseSystemGo = root;
                break;
            }
        }

        if (phaseSystemGo == null)
        {
            phaseSystemGo = new GameObject(PhaseSystemRootName);
            SceneManager.MoveGameObjectToScene(phaseSystemGo, scene);
        }

        // PhaseManager コンポーネントの設定
        PhaseManager phaseManager = phaseSystemGo.GetComponent<PhaseManager>();
        if (phaseManager == null)
        {
            phaseManager = phaseSystemGo.AddComponent<PhaseManager>();
        }

        SerializedObject pmSo = new SerializedObject(phaseManager);
        pmSo.FindProperty("autoControlIceSurvival").boolValue = true;
        pmSo.FindProperty("iceSurvivalManager").objectReferenceValue = iceSurvival;

        // gameParticipants の登録
        SerializedProperty gpProp = pmSo.FindProperty("gameParticipants");
        gpProp.ClearArray();
        int curIdx = 0;
        if (kuroeParticipant != null)
        {
            gpProp.InsertArrayElementAtIndex(curIdx);
            gpProp.GetArrayElementAtIndex(curIdx).objectReferenceValue = kuroeParticipant;
            curIdx++;
        }
        if (ruruParticipant != null)
        {
            gpProp.InsertArrayElementAtIndex(curIdx);
            gpProp.GetArrayElementAtIndex(curIdx).objectReferenceValue = ruruParticipant;
            curIdx++;
        }
        pmSo.ApplyModifiedProperties();

        // 4. 16:9 タイマーUI のセットアップ
        GameObject canvasObject = null;
        foreach (GameObject root in scene.GetRootGameObjects()) if (root.name == "StreamPhaseCanvas") canvasObject = root;
        Canvas targetCanvas = canvasObject != null ? canvasObject.GetComponent<Canvas>() : null;
        if (targetCanvas == null)
        {
            GameObject canvasGo = new GameObject("StreamPhaseCanvas");
            SceneManager.MoveGameObjectToScene(canvasGo, scene);
            targetCanvas = canvasGo.AddComponent<Canvas>();
            targetCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080, 1920);
            scaler.matchWidthOrHeight = 0f;
            targetCanvas.sortingOrder = 70;
            canvasGo.AddComponent<GraphicRaycaster>();
        }

        PhaseTimerUI existingUi = UnityEngine.Object.FindFirstObjectByType<PhaseTimerUI>(FindObjectsInactive.Include);
        if (existingUi != null) existingUi.transform.SetParent(targetCanvas.transform, false);
        Transform existingTimer = targetCanvas.transform.Find("PhaseTimerHUD");
        GameObject timerHudGo = existingTimer != null ? existingTimer.gameObject : null;
        if (timerHudGo == null)
        {
            timerHudGo = new GameObject("PhaseTimerHUD");
            timerHudGo.transform.SetParent(targetCanvas.transform, false);

            RectTransform rt = timerHudGo.AddComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 1f);
            rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = new Vector2(0f, -105f);
            rt.sizeDelta = new Vector2(240f, 110f);

            // 背景パネル（半透明ブラック）
            Image bg = timerHudGo.AddComponent<Image>();
            bg.color = new Color(0.02f, 0.03f, 0.06f, 0.85f);

            // 円形ゲージ画像
            GameObject gaugeGo = new GameObject("FillGauge");
            gaugeGo.transform.SetParent(timerHudGo.transform, false);
            RectTransform gaugeRt = gaugeGo.AddComponent<RectTransform>();
            gaugeRt.anchorMin = new Vector2(0.5f, 0.5f);
            gaugeRt.anchorMax = new Vector2(0.5f, 0.5f);
            gaugeRt.anchoredPosition = new Vector2(0f, -10f);
            gaugeRt.sizeDelta = new Vector2(56f, 56f);
            Image gaugeImg = gaugeGo.AddComponent<Image>();
            gaugeImg.type = Image.Type.Filled;
            gaugeImg.fillMethod = Image.FillMethod.Radial360;
            gaugeImg.fillOrigin = (int)Image.Origin360.Top;
            gaugeImg.fillClockwise = true;
            gaugeImg.fillAmount = 1f;
            gaugeImg.color = new Color(1f, 0.45f, 0.75f, 1f);

            // タイマーテキスト
            GameObject textGo = new GameObject("TimerText");
            textGo.transform.SetParent(timerHudGo.transform, false);
            RectTransform textRt = textGo.AddComponent<RectTransform>();
            textRt.anchorMin = new Vector2(0.5f, 0.5f);
            textRt.anchorMax = new Vector2(0.5f, 0.5f);
            textRt.anchoredPosition = new Vector2(0f, -10f);
            textRt.sizeDelta = new Vector2(120f, 40f);
            TextMeshProUGUI tmp = textGo.AddComponent<TextMeshProUGUI>();
            tmp.text = "01:30";
            tmp.fontSize = 22;
            tmp.fontStyle = FontStyles.Bold;
            tmp.alignment = TextAlignmentOptions.Center;
            tmp.color = Color.white;

            // フェーズタイトルラベル
            GameObject titleGo = new GameObject("PhaseTitle");
            titleGo.transform.SetParent(timerHudGo.transform, false);
            RectTransform titleRt = titleGo.AddComponent<RectTransform>();
            titleRt.anchorMin = new Vector2(0.5f, 1f);
            titleRt.anchorMax = new Vector2(0.5f, 1f);
            titleRt.pivot = new Vector2(0.5f, 1f);
            titleRt.anchoredPosition = new Vector2(0f, -8f);
            titleRt.sizeDelta = new Vector2(200f, 26f);
            TextMeshProUGUI titleTmp = titleGo.AddComponent<TextMeshProUGUI>();
            titleTmp.text = "REST & DANCE";
            titleTmp.fontSize = 15;
            titleTmp.fontStyle = FontStyles.Bold;
            titleTmp.alignment = TextAlignmentOptions.Center;
            titleTmp.color = new Color(1f, 0.45f, 0.75f, 1f);

            // PhaseTimerUI コンポーネントの設定
            PhaseTimerUI timerUi = timerHudGo.AddComponent<PhaseTimerUI>();
            SerializedObject timerSo = new SerializedObject(timerUi);
            timerSo.FindProperty("phaseManager").objectReferenceValue = phaseManager;
            timerSo.FindProperty("fillGaugeImage").objectReferenceValue = gaugeImg;
            timerSo.FindProperty("timerText").objectReferenceValue = tmp;
            timerSo.FindProperty("phaseLabelText").objectReferenceValue = titleTmp;
            timerSo.ApplyModifiedProperties();
        }

        // 5. GiftRouter のセットアップ
        GiftRouter giftRouter = phaseSystemGo.GetComponent<GiftRouter>();
        if (giftRouter == null)
        {
            giftRouter = phaseSystemGo.AddComponent<GiftRouter>();
        }

        SerializedObject grSo = new SerializedObject(giftRouter);
        grSo.FindProperty("phaseManager").objectReferenceValue = phaseManager;
        SerializedProperty charsProp = grSo.FindProperty("characters");
        charsProp.ClearArray();

        if (kuroeAnim != null)
        {
            charsProp.InsertArrayElementAtIndex(0);
            SerializedProperty slot = charsProp.GetArrayElementAtIndex(0);
            slot.FindPropertyRelative("characterId").stringValue = "Kuroe";
            slot.FindPropertyRelative("animator").objectReferenceValue = kuroeAnim;
            if (aiManager != null && aiManager.kuroeEffectPoint != null)
            {
                slot.FindPropertyRelative("giftImpactAnchor").objectReferenceValue = aiManager.kuroeEffectPoint;
            }
        }

        if (ruruAnim != null)
        {
            int index = charsProp.arraySize;
            charsProp.InsertArrayElementAtIndex(index);
            SerializedProperty slot = charsProp.GetArrayElementAtIndex(index);
            slot.FindPropertyRelative("characterId").stringValue = "Ruru";
            slot.FindPropertyRelative("animator").objectReferenceValue = ruruAnim;
            if (aiManager != null && aiManager.ruruEffectPoint != null)
            {
                slot.FindPropertyRelative("giftImpactAnchor").objectReferenceValue = aiManager.ruruEffectPoint;
            }
        }
        grSo.ApplyModifiedProperties();

        // 6. EnvironmentController のセットアップ
        EnvironmentController envController = phaseSystemGo.GetComponent<EnvironmentController>();
        if (envController == null)
        {
            envController = phaseSystemGo.AddComponent<EnvironmentController>();
        }

        // 空間GameObjectの自動検索 (Chat: Room 2 Environment, Game: IceSurvivalBoard)
        GameObject room2Env = null;
        GameObject iceBoard = null;
        Light dirLight = null;
        Camera mainCam = null;

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Room 2 Environment") room2Env = root;
            if (root.name == IceSurvivalRootName) iceBoard = root;
            if (dirLight == null)
            {
                Light l = root.GetComponentInChildren<Light>(true);
                if (l != null && l.type == LightType.Directional) dirLight = l;
            }
            if (mainCam == null)
            {
                Camera c = root.GetComponentInChildren<Camera>(true);
                if (c != null && c.CompareTag("MainCamera")) mainCam = c;
            }
        }

        // BGM AudioSource のセットアップ (PhaseSystemの子として作成)
        Transform chatBgmTr = phaseSystemGo.transform.Find("ChatBGMAudioSource");
        AudioSource chatBgmSource = chatBgmTr != null ? chatBgmTr.GetComponent<AudioSource>() : null;
        if (chatBgmSource == null)
        {
            GameObject bgmGo = new GameObject("ChatBGMAudioSource");
            bgmGo.transform.SetParent(phaseSystemGo.transform, false);
            chatBgmSource = bgmGo.AddComponent<AudioSource>();
            chatBgmSource.loop = true;
            chatBgmSource.playOnAwake = false;
            chatBgmSource.spatialBlend = 0f; // 2D BGM
        }

        Transform gameBgmTr = phaseSystemGo.transform.Find("GameBGMAudioSource");
        AudioSource gameBgmSource = gameBgmTr != null ? gameBgmTr.GetComponent<AudioSource>() : null;
        if (gameBgmSource == null)
        {
            GameObject bgmGo = new GameObject("GameBGMAudioSource");
            bgmGo.transform.SetParent(phaseSystemGo.transform, false);
            gameBgmSource = bgmGo.AddComponent<AudioSource>();
            gameBgmSource.loop = true;
            gameBgmSource.playOnAwake = false;
            gameBgmSource.spatialBlend = 0f; // 2D BGM
        }
        AudioClip chatMusic = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/すとろべりーどるちぇ-1時間ver.mp3");
        AudioClip gameMusic = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/Escape-Loop-Game-BGM.mp3");
        if (chatMusic != null) chatBgmSource.clip = chatMusic;
        if (gameMusic != null) gameBgmSource.clip = gameMusic;
        if (aiManager != null && aiManager.lobbyBGM != null)
        {
            aiManager.lobbyBGM.playOnAwake = false;
            EditorUtility.SetDirty(aiManager.lobbyBGM);
        }
        // 雑談中は感情タグだけを固定する。口パクは発話に合わせて動かす。
        if (aiManager != null)
            aiManager.enableConversationFaceAnimation = false;
        foreach (SimpleLipSync lipSync in UnityEngine.Object.FindObjectsByType<SimpleLipSync>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            lipSync.enableLipSync = true;

        // カメラトランジション用アンカー / Virtual Camera オブジェクトのセットアップ
        Transform chatCamTr = phaseSystemGo.transform.Find("ChatCameraAnchor");
        GameObject chatCamGo = chatCamTr != null ? chatCamTr.gameObject : null;
        if (chatCamGo == null)
        {
            chatCamGo = new GameObject("ChatCameraAnchor");
            chatCamGo.transform.SetParent(phaseSystemGo.transform, false);
            // 既存のメインカメラの位置・回転をコピー
            if (mainCam != null)
            {
                chatCamGo.transform.position = mainCam.transform.position;
                chatCamGo.transform.rotation = mainCam.transform.rotation;
            }
            else
            {
                chatCamGo.transform.position = new Vector3(1.45f, 1.15f, 2.22f);
                chatCamGo.transform.rotation = Quaternion.Euler(5f, 180f, 0f);
            }
        }

        Transform gameCamTr = phaseSystemGo.transform.Find("GameCameraAnchor");
        GameObject gameCamGo = gameCamTr != null ? gameCamTr.gameObject : null;
        if (gameCamGo == null)
        {
            gameCamGo = new GameObject("GameCameraAnchor");
            gameCamGo.transform.SetParent(phaseSystemGo.transform, false);
        }
        // 盤面（1.5, 0, 1.5）を手前（-Z側）から斜めに見下ろすスマホ縦画面（9:16）最適画角
        gameCamGo.transform.position = new Vector3(1.5f, 6.5f, -4.5f);
        gameCamGo.transform.rotation = Quaternion.Euler(38f, 0f, 0f);

        // メインカメラの ClearFlags を Skybox に確実に設定（真っ黒画面の防止）
        if (mainCam != null)
        {
            mainCam.clearFlags = CameraClearFlags.Skybox;
            EditorUtility.SetDirty(mainCam);
        }

        // 雑談時専用の追加GameObject（スタジオ照明Rigなど）の収集
        List<GameObject> extraChatObjs = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == "Room 2 Lighting Rig" || root.name == "LowSofa" || root.name == "CenterPoint")
            {
                extraChatObjs.Add(root);
            }
        }

        SerializedObject envSo = new SerializedObject(envController);
        envSo.FindProperty("phaseManager").objectReferenceValue = phaseManager;
        envSo.FindProperty("chatEnvironment").objectReferenceValue = room2Env;
        envSo.FindProperty("gameEnvironment").objectReferenceValue = iceBoard;
        envSo.FindProperty("chatBgmAudioSource").objectReferenceValue = chatBgmSource;
        envSo.FindProperty("gameBgmAudioSource").objectReferenceValue = gameBgmSource;
        envSo.FindProperty("mainDirectionalLight").objectReferenceValue = dirLight;
        envSo.FindProperty("chatVirtualCamera").objectReferenceValue = chatCamGo;
        envSo.FindProperty("gameVirtualCamera").objectReferenceValue = gameCamGo;
        envSo.FindProperty("mainCamera").objectReferenceValue = mainCam;
        envSo.FindProperty("kuroeAnim").objectReferenceValue = kuroeAnim;
        envSo.FindProperty("ruruAnim").objectReferenceValue = ruruAnim;

        SerializedProperty extraChatProp = envSo.FindProperty("additionalChatObjects");
        extraChatProp.ClearArray();
        for (int i = 0; i < extraChatObjs.Count; i++)
        {
            extraChatProp.InsertArrayElementAtIndex(i);
            extraChatProp.GetArrayElementAtIndex(i).objectReferenceValue = extraChatObjs[i];
        }

        envSo.ApplyModifiedProperties();

        SerializedObject upgradedBoard = new SerializedObject(iceSurvival);
        SerializedProperty explosionSound = upgradedBoard.FindProperty("explosionSound");
        if (explosionSound != null)
            explosionSound.objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/roblox-explosion-sound.mp3");
        SerializedProperty tileStepSound = upgradedBoard.FindProperty("tileStepSound");
        if (tileStepSound != null)
            tileStepSound.objectReferenceValue = AssetDatabase.LoadAssetAtPath<AudioClip>("Assets/Audio/Stream/tile-step.mp3");
        upgradedBoard.ApplyModifiedPropertiesWithoutUndo();

        IceSurvivalSceneUpgrade.Apply(scene, iceSurvival, phaseManager, kuroeAnim, ruruAnim, mainCam);
        EditorSceneManager.MarkSceneDirty(scene);
        if (!wasDirty || shouldClose) EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        if (shouldClose)
        {
            EditorSceneManager.CloseScene(scene, true);
        }

        Debug.Log("<color=#00FFAA>[PhaseSystemSceneSetup]</color> PhaseManager, PhaseTimerUI, GiftRouter, EnvironmentController, IceSurvivalManager をSampleSceneに正常配置・配線しました！");
        return true;
    }
}
