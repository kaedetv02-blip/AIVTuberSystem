using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Assets/Unity Dance Pack 内で、同一フォルダ階層にMP3を持つ .anim を
/// クロエ／ルルの既存ダンス選択へ追加するための同期ツールです。
/// 未import（.anim がない）フォルダは一切変更しません。
/// </summary>
public static class UnityDancePackSynchronizer
{
    private const string DancePackRoot = "Assets/Unity Dance Pack";
    private const string ScenePath = "Assets/Scenes/SampleScene.unity";
    private const string KuroeControllerPath = "Assets/KuroeAnim.controller";
    private const string RuruControllerPath = "Assets/RuruAnim.controller";
    private const string StatePrefix = "DancePack_";
    private const string InitialSyncSessionKey = "AIVTuber.UnityDancePack.InitialSyncDone";
    private const string WalkingTransitionRepairSessionKey = "AIVTuber.UnityDancePack.WalkingTransitionRepairDone";
    private const string RootTransformBakeSessionKey = "AIVTuber.UnityDancePack.RootTransformBakeDone";
    private const float AudioSilenceThreshold = 0.003f;
    private const float AnimationMovementThreshold = 0.0001f;
    private const int AudioScanChunkFrames = 65536;

    private sealed class DanceEntry
    {
        public AnimationClip motion;
        public AudioClip bgm;
        public string stateName;
        public string assetPath;
    }

    [InitializeOnLoadMethod]
    private static void QueueInitialSync()
    {
        // このスクリプトを追加した直後だけ、開いているUnityエディター自身で同期する。
        // 再生中なら停止後まで待つため、Play中のシーンは変更しない。
        if (SessionState.GetBool(InitialSyncSessionKey, false)) return;
        EditorApplication.update += SyncWhenEditorIsReady;
    }

    [InitializeOnLoadMethod]
    private static void QueueWalkingTransitionRepair()
    {
        // 初期版が作成したAny State遷移を、既存ダンスと同じWalking遷移へ一度だけ置換する。
        if (SessionState.GetBool(WalkingTransitionRepairSessionKey, false)) return;
        EditorApplication.update += RepairWalkingTransitionsWhenEditorIsReady;
    }

    [InitializeOnLoadMethod]
    private static void QueueRootTransformBake()
    {
        if (SessionState.GetBool(RootTransformBakeSessionKey, false)) return;
        EditorApplication.update += ApplyRootTransformBakeWhenEditorIsReady;
    }

    private static void SyncWhenEditorIsReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;

        EditorApplication.update -= SyncWhenEditorIsReady;
        try
        {
            int added = Synchronize();
            if (added > 0) Debug.Log($"Unity Dance Pack を自動同期しました。追加／更新: {added} 曲");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            SessionState.SetBool(InitialSyncSessionKey, true);
        }
    }

    private static void RepairWalkingTransitionsWhenEditorIsReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;

        EditorApplication.update -= RepairWalkingTransitionsWhenEditorIsReady;
        try
        {
            int added = Synchronize();
            if (added > 0) Debug.Log($"Unity Dance PackのWalking遷移を同期しました。追加／更新: {added} 曲");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            SessionState.SetBool(WalkingTransitionRepairSessionKey, true);
        }
    }

    private static void ApplyRootTransformBakeWhenEditorIsReady()
    {
        if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;

        EditorApplication.update -= ApplyRootTransformBakeWhenEditorIsReady;
        try
        {
            int updated = ApplyRootTransformSettingsToConfiguredDances();
            if (updated > 0) Debug.Log($"ダンスの Bake Into Pose / Foot IK を適用しました。更新: {updated} 本");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
        }
        finally
        {
            SessionState.SetBool(RootTransformBakeSessionKey, true);
        }
    }

    [MenuItem("AIVTuber/Unity Dance Pack を同期")]
    public static void SyncFromMenu()
    {
        try
        {
            int added = Synchronize();
            Debug.Log($"Unity Dance Pack を同期しました。追加／更新: {added} 曲");
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            throw;
        }
    }

    [MenuItem("AIVTuber/すべてのダンスに Bake Into Pose を適用")]
    public static void ApplyRootTransformSettingsFromMenu()
    {
        int updated = ApplyRootTransformSettingsToConfiguredDances();
        Debug.Log($"ダンスの Bake Into Pose / Foot IK を適用しました。更新: {updated} 本");
    }

    [MenuItem("AIVTuber/BGM終端に合わせてダンス開始位置を同期")]
    public static void CalibrateDanceEndTimingsFromMenu()
    {
        if (!TryCalibrateDanceEndTimings())
        {
            Debug.Log("BGM音声データをロード中です。数秒待ってから、もう一度このメニューを実行してください。");
        }
    }

    // Unity の -executeMethod 用。引数なしの public static メソッドにしてあります。
    public static void SyncFromCommandLine()
    {
        int added = Synchronize();
        Debug.Log($"Unity Dance Pack を同期しました。追加／更新: {added} 曲");
    }

    private static int Synchronize()
    {
        AssetDatabase.Refresh();
        List<DanceEntry> entries = FindImportedDanceEntries();
        if (entries.Count == 0)
            throw new InvalidOperationException("対応する .anim と MP3 の組が Assets/Unity Dance Pack に見つかりません。");

        AnimatorController kuroeController = AssetDatabase.LoadAssetAtPath<AnimatorController>(KuroeControllerPath);
        AnimatorController ruruController = AssetDatabase.LoadAssetAtPath<AnimatorController>(RuruControllerPath);
        if (kuroeController == null || ruruController == null)
            throw new InvalidOperationException("クロエまたはルルのAnimator Controllerを読み込めません。");

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        AIManager manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager == null)
            throw new InvalidOperationException("SampleScene内にAIManagerが見つかりません。");

        List<string> danceNames = new List<string>(manager.kuroeDanceStateNames ?? Array.Empty<string>());
        if (!SameNames(danceNames, manager.ruruDanceStateNames))
            throw new InvalidOperationException("クロエとルルのダンス名配列が一致していません。安全のため同期を中止しました。");

        List<AudioClip> kuroeBgms = new List<AudioClip>(manager.kuroeBGMs ?? Array.Empty<AudioClip>());
        List<AudioClip> ruruBgms = new List<AudioClip>(manager.ruruBGMs ?? Array.Empty<AudioClip>());
        ResizeWithNull(kuroeBgms, danceNames.Count);
        ResizeWithNull(ruruBgms, danceNames.Count);

        // A complete Love It clip and its helper clips share one MP3. Helpers
        // must not become independent random dances. Remove prior registrations
        // together with their BGM slots so all remaining indices stay aligned.
        for (int i = danceNames.Count - 1; i >= 0; i--)
        {
            if (!IsLoveItHelper(danceNames[i])) continue;
            RemoveHelperState(kuroeController, danceNames[i]);
            RemoveHelperState(ruruController, danceNames[i]);
            danceNames.RemoveAt(i);
            kuroeBgms.RemoveAt(i);
            ruruBgms.RemoveAt(i);
        }

        // 名前配列に残っていなくても、Controller側に補助Stateが残ると Walking からの遷移
        // (DanceType==32 等)が先に補助Stateへ入り、本体のダンスStateに入れずBGMも鳴らない。
        foreach (string helperName in new[] { "IntroOnly_LoveIt Dance", "Loop_LoveIt Dance", "pHM_Proxy_Standing" })
        {
            foreach (string helperState in new[] { StatePrefix + helperName, helperName })
            {
                RemoveHelperState(kuroeController, helperState);
                RemoveHelperState(ruruController, helperState);
            }
        }

        // 既に手動で作成されているStateは、同じモーションクリップを手掛かりに名前を引き継ぐ。
        // DancePack_接頭辞の重複StateやDanceTypeのずれを作らないため。
        ResolveExistingDanceStateNames(entries, kuroeController, ruruController, danceNames);

        foreach (DanceEntry entry in entries)
        {
            int danceType = danceNames.IndexOf(entry.stateName);
            if (danceType < 0)
            {
                danceType = danceNames.Count;
                danceNames.Add(entry.stateName);
                kuroeBgms.Add(null);
                ruruBgms.Add(null);
            }

            kuroeBgms[danceType] = entry.bgm;
            ruruBgms[danceType] = entry.bgm;
            EnsureDanceState(kuroeController, entry, danceType);
            EnsureDanceState(ruruController, entry, danceType);
        }

        manager.kuroeDanceStateNames = danceNames.ToArray();
        manager.ruruDanceStateNames = danceNames.ToArray();
        manager.kuroeBGMs = kuroeBgms.ToArray();
        manager.ruruBGMs = ruruBgms.ToArray();
        ApplyRootTransformSettings(kuroeController, manager.kuroeDanceStateNames);
        ApplyRootTransformSettings(ruruController, manager.ruruDanceStateNames);

        EditorUtility.SetDirty(kuroeController);
        EditorUtility.SetDirty(ruruController);
        EditorUtility.SetDirty(manager);
        AssetDatabase.SaveAssets();
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);

        return entries.Count;
    }

    private static int ApplyRootTransformSettingsToConfiguredDances()
    {
        AssetDatabase.Refresh();

        AnimatorController kuroeController = AssetDatabase.LoadAssetAtPath<AnimatorController>(KuroeControllerPath);
        AnimatorController ruruController = AssetDatabase.LoadAssetAtPath<AnimatorController>(RuruControllerPath);
        if (kuroeController == null || ruruController == null)
            throw new InvalidOperationException("ダンス用のAnimator Controllerを読み込めません。");

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        AIManager manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager == null)
            throw new InvalidOperationException("SampleScene内にAIManagerが見つかりません。");

        int updated = ApplyRootTransformSettings(kuroeController, manager.kuroeDanceStateNames) +
                      ApplyRootTransformSettings(ruruController, manager.ruruDanceStateNames);

        EditorUtility.SetDirty(kuroeController);
        EditorUtility.SetDirty(ruruController);
        AssetDatabase.SaveAssets();
        return updated;
    }

    /// <summary>
    /// BGMの末尾で波形がほぼ無音になる時刻と、モーションの最後の動きが終わる時刻を合わせる。
    /// 正の補正値はモーションの冒頭を飛ばし、負の補正値は初期ポーズを保持する。
    /// </summary>
    // 終端合わせの補正がこれより大きいときは、曲とモーションが別物とみなして先頭合わせにする。
    private const float MaxEndSyncOffsetSeconds = 6f;

    private static bool TryCalibrateDanceEndTimings()
    {
        AnimatorController kuroeController = AssetDatabase.LoadAssetAtPath<AnimatorController>(KuroeControllerPath);
        if (kuroeController == null)
            throw new InvalidOperationException("クロエのAnimator Controllerを読み込めません。");

        Scene scene = EditorSceneManager.GetActiveScene();
        if (scene.path != ScenePath)
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);

        AIManager manager = UnityEngine.Object.FindFirstObjectByType<AIManager>();
        if (manager == null)
            throw new InvalidOperationException("SampleScene内にAIManagerが見つかりません。");

        string[] names = manager.kuroeDanceStateNames ?? Array.Empty<string>();
        AudioClip[] bgms = manager.kuroeBGMs ?? Array.Empty<AudioClip>();
        AnimatorStateMachine stateMachine = kuroeController.layers[0].stateMachine;
        var timings = new List<AIManager.DanceMotionTiming>();
        bool waitingForAudioData = false;

        // 手で調整した既存の値は上書きしない（自動計算は、まだ値の無い曲だけに使う）。
        var existing = new Dictionary<string, float>();
        foreach (AIManager.DanceMotionTiming timing in manager.danceMotionTimings ?? Array.Empty<AIManager.DanceMotionTiming>())
            if (timing != null && !string.IsNullOrEmpty(timing.danceStateName)) existing[timing.danceStateName] = timing.animationStartOffsetSeconds;

        for (int i = 0; i < names.Length; i++)
        {
            string stateName = names[i];
            if (existing.TryGetValue(stateName, out float keptOffset))
            {
                timings.Add(new AIManager.DanceMotionTiming { danceStateName = stateName, animationStartOffsetSeconds = keptOffset });
                continue;
            }
            AnimatorState state = FindState(stateMachine, stateName);
            AudioClip bgm = i < bgms.Length ? bgms[i] : null;
            AnimationClip motion = state != null ? state.motion as AnimationClip : null;
            if (string.IsNullOrEmpty(stateName) || motion == null || bgm == null)
            {
                Debug.LogWarning($"終端同期を保留（モーションまたはBGMなし）: {stateName}");
                continue;
            }

            if (!TryGetAudioActiveEndTime(bgm, out float audioEndTime))
            {
                waitingForAudioData = true;
                continue;
            }

            float animationEndTime = GetAnimationActiveEndTime(motion);
            float offset = animationEndTime - audioEndTime;
            // 曲とモーションの長さが大きく違う（例: Love It はプロモ用の 35 秒の曲に 16 秒のモーション）ときは、
            // 終端合わせにするとモーションが十数秒止まったままになるため、先頭合わせ（0 秒）にする。
            if (Mathf.Abs(offset) > MaxEndSyncOffsetSeconds)
            {
                Debug.Log($"曲とモーションの長さが {offset:0.0} 秒ずれているため、先頭合わせにします: {stateName}");
                offset = 0f;
            }
            timings.Add(new AIManager.DanceMotionTiming
            {
                danceStateName = stateName,
                animationStartOffsetSeconds = offset
            });
        }

        if (waitingForAudioData) return false;

        manager.danceMotionTimings = timings.ToArray();
        EditorUtility.SetDirty(manager);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log($"BGM終端基準でダンス開始位置を同期しました。更新: {timings.Count} 曲");
        return true;
    }

    private static bool TryGetAudioActiveEndTime(AudioClip clip, out float activeEndTime)
    {
        activeEndTime = 0f;
        if (clip == null || clip.frequency <= 0 || clip.samples <= 0) return true;

        if (clip.loadState == AudioDataLoadState.Unloaded)
        {
            clip.LoadAudioData();
            return false;
        }
        if (clip.loadState == AudioDataLoadState.Loading) return false;
        if (clip.loadState == AudioDataLoadState.Failed)
        {
            Debug.LogWarning($"BGM音声データを読み込めません: {clip.name}");
            return true;
        }

        int channels = Mathf.Max(1, clip.channels);
        for (int endFrame = clip.samples; endFrame > 0;)
        {
            int startFrame = Mathf.Max(0, endFrame - AudioScanChunkFrames);
            int frameCount = endFrame - startFrame;
            var samples = new float[frameCount * channels];
            if (!clip.GetData(samples, startFrame))
            {
                Debug.LogWarning($"BGM波形を取得できません: {clip.name}");
                return true;
            }

            for (int sampleIndex = samples.Length - 1; sampleIndex >= 0; sampleIndex--)
            {
                if (Mathf.Abs(samples[sampleIndex]) < AudioSilenceThreshold) continue;

                int frame = startFrame + sampleIndex / channels + 1;
                activeEndTime = frame / (float)clip.frequency;
                return true;
            }
            endFrame = startFrame;
        }

        return true;
    }

    private static float GetAnimationActiveEndTime(AnimationClip clip)
    {
        if (clip == null) return 0f;

        float lastMovementTime = 0f;
        EditorCurveBinding[] bindings = AnimationUtility.GetCurveBindings(clip);
        foreach (EditorCurveBinding binding in bindings)
        {
            AnimationCurve curve = AnimationUtility.GetEditorCurve(clip, binding);
            if (curve == null || curve.length < 2) continue;

            Keyframe[] keys = curve.keys;
            for (int i = 1; i < keys.Length; i++)
            {
                if (Mathf.Abs(keys[i].value - keys[i - 1].value) >= AnimationMovementThreshold)
                    lastMovementTime = Mathf.Max(lastMovementTime, keys[i].time);
            }
        }

        // カーブが取得できない形式では、クリップの末尾を終端とみなす。
        return lastMovementTime > 0f ? lastMovementTime : clip.length;
    }

    private static int ApplyRootTransformSettings(AnimatorController controller, string[] danceStateNames)
    {
        if (controller == null || danceStateNames == null) return 0;

        int updated = 0;
        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
        foreach (string stateName in danceStateNames)
        {
            AnimatorState state = FindState(stateMachine, stateName);
            if (state == null) continue;

            bool stateChanged = !state.iKOnFeet;
            state.iKOnFeet = true;

            if (state.motion is AnimationClip clip)
            {
                AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
                bool clipChanged = !settings.keepOriginalOrientation ||
                                   !settings.keepOriginalPositionY ||
                                   !settings.keepOriginalPositionXZ ||
                                   !settings.heightFromFeet;

                settings.keepOriginalOrientation = true;
                settings.keepOriginalPositionY = true;
                settings.keepOriginalPositionXZ = true;
                settings.heightFromFeet = true;

                if (clipChanged)
                {
                    AnimationUtility.SetAnimationClipSettings(clip, settings);
                    EditorUtility.SetDirty(clip);
                }

                if (stateChanged || clipChanged) updated++;
            }
            else if (stateChanged)
            {
                updated++;
            }
        }

        return updated;
    }

    private static List<DanceEntry> FindImportedDanceEntries()
    {
        var entries = new List<DanceEntry>();
        var registeredClipNames = new HashSet<string>(StringComparer.Ordinal);
        string absoluteRoot = Path.GetFullPath(DancePackRoot);
        string[] animationFiles = Directory.GetFiles(absoluteRoot, "*.anim", SearchOption.AllDirectories);
        Array.Sort(animationFiles, StringComparer.Ordinal);

        foreach (string absoluteAnimationPath in animationFiles)
        {
            // ポケダンス等の _Loop は同じ曲の補助クリップなので、通常版だけを登録する。
            string clipName = Path.GetFileNameWithoutExtension(absoluteAnimationPath);
            if (clipName.EndsWith("_Loop", StringComparison.OrdinalIgnoreCase) || IsLoveItHelper(clipName)) continue;
            if (!registeredClipNames.Add(clipName))
            {
                Debug.LogWarning($"Dance Packの重複モーションをスキップ: {ToAssetPath(absoluteAnimationPath)}");
                continue;
            }

            string mp3Path = FindNearestMp3(absoluteAnimationPath, absoluteRoot);
            if (string.IsNullOrEmpty(mp3Path))
            {
                Debug.LogWarning($"Dance Packを保留（対応MP3なし）: {ToAssetPath(absoluteAnimationPath)}");
                continue;
            }

            string animationAssetPath = ToAssetPath(absoluteAnimationPath);
            AnimationClip motion = AssetDatabase.LoadAssetAtPath<AnimationClip>(animationAssetPath);
            AudioClip bgm = AssetDatabase.LoadAssetAtPath<AudioClip>(ToAssetPath(mp3Path));
            if (motion == null || bgm == null)
            {
                Debug.LogWarning($"Dance Packを保留（Unityのimport完了待ち）: {animationAssetPath}");
                continue;
            }

            entries.Add(new DanceEntry
            {
                motion = motion,
                bgm = bgm,
                stateName = StatePrefix + clipName,
                assetPath = animationAssetPath
            });
        }

        return entries;
    }

    private static bool IsLoveItHelper(string name)
    {
        if (string.IsNullOrEmpty(name)) return false;
        if (name.StartsWith(StatePrefix, StringComparison.Ordinal)) name = name.Substring(StatePrefix.Length);
        return name == "IntroOnly_LoveIt Dance" || name == "Loop_LoveIt Dance" || name == "pHM_Proxy_Standing";
    }

    private static void RemoveHelperState(AnimatorController controller, string name)
    {
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState helper = FindState(machine, name);
        if (helper == null) return;
        RemoveLegacyAnyStateTransitions(machine, helper);
        foreach (ChildAnimatorState child in machine.states)
            foreach (AnimatorStateTransition transition in child.state.transitions)
                if (transition.destinationState == helper) child.state.RemoveTransition(transition);
        machine.RemoveState(helper);
    }

    private static void ResolveExistingDanceStateNames(
        List<DanceEntry> entries,
        AnimatorController kuroeController,
        AnimatorController ruruController,
        List<string> configuredDanceNames)
    {
        if (entries == null || configuredDanceNames == null) return;

        AnimatorStateMachine kuroeStateMachine = kuroeController.layers[0].stateMachine;
        AnimatorStateMachine ruruStateMachine = ruruController.layers[0].stateMachine;
        foreach (DanceEntry entry in entries)
        {
            if (configuredDanceNames.Contains(entry.stateName)) continue;

            AnimatorState kuroeState = FindStateByMotion(kuroeStateMachine, entry.motion);
            AnimatorState ruruState = FindStateByMotion(ruruStateMachine, entry.motion);
            if (kuroeState != null && ruruState != null && kuroeState.name == ruruState.name &&
                configuredDanceNames.Contains(kuroeState.name))
            {
                entry.stateName = kuroeState.name;
            }
        }
    }

    private static string FindNearestMp3(string animationPath, string absoluteRoot)
    {
        DirectoryInfo folder = new FileInfo(animationPath).Directory;
        while (folder != null && folder.FullName.StartsWith(absoluteRoot, StringComparison.OrdinalIgnoreCase))
        {
            string[] mp3Files = Directory.GetFiles(folder.FullName, "*.mp3", SearchOption.TopDirectoryOnly);
            if (mp3Files.Length > 0)
            {
                Array.Sort(mp3Files, StringComparer.Ordinal);
                return mp3Files[0];
            }
            folder = folder.Parent;
        }
        return null;
    }

    private static void EnsureDanceState(AnimatorController controller, DanceEntry entry, int danceType)
    {
        AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
        AnimatorState danceState = FindState(stateMachine, entry.stateName);
        if (danceState == null)
        {
            float y = 800f + danceType * 70f;
            danceState = stateMachine.AddState(entry.stateName, new Vector3(1320f, y, 0f));
        }

        danceState.motion = entry.motion;
        danceState.speed = 1f;
        danceState.writeDefaultValues = true;
        danceState.iKOnFeet = true;

        // このツールの旧版が作ったAny State遷移を除去する。
        RemoveLegacyAnyStateTransitions(stateMachine, danceState);

        AnimatorState walking = FindState(stateMachine, "Walking");
        AnimatorState walkingBack = FindState(stateMachine, "WalkingBack");
        if (walking == null || walkingBack == null)
            throw new InvalidOperationException($"{controller.name} に Walking または WalkingBack ステートがありません。");

        if (!HasDanceExitTransition(danceState, walkingBack))
        {
            AnimatorStateTransition exitTransition = danceState.AddTransition(walkingBack);
            exitTransition.hasExitTime = false;
            exitTransition.duration = 0.25f;
            exitTransition.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDancing");
        }

        // 既存ダンスと同じく、座席からWalkingに入った後にDanceTypeで分岐する。
        // Reindex an existing transition after removing helper entries.
        foreach (AnimatorStateTransition transition in walking.transitions)
        {
            if (transition.destinationState != danceState) continue;
            AnimatorCondition[] conditions = transition.conditions;
            for (int i = 0; i < conditions.Length; i++)
                if (conditions[i].parameter == "DanceType" && conditions[i].mode == AnimatorConditionMode.Equals)
                    conditions[i].threshold = danceType;
            transition.conditions = conditions;
        }
        // Any State は使わず、開始遷移の Has Exit Time は有効にする。
        if (!HasDanceStartTransition(walking, danceState, danceType))
        {
            AnimatorStateTransition startTransition = walking.AddTransition(danceState);
            startTransition.hasExitTime = true;
            startTransition.exitTime = 0.73684216f;
            startTransition.duration = 0.25f;
            startTransition.canTransitionToSelf = true;
            startTransition.AddCondition(AnimatorConditionMode.Equals, danceType, "DanceType");
        }
    }

    private static AnimatorState FindState(AnimatorStateMachine stateMachine, string stateName)
    {
        foreach (ChildAnimatorState childState in stateMachine.states)
        {
            if (childState.state != null && childState.state.name == stateName)
                return childState.state;
        }
        return null;
    }

    private static AnimatorState FindStateByMotion(AnimatorStateMachine stateMachine, AnimationClip motion)
    {
        if (stateMachine == null || motion == null) return null;
        foreach (ChildAnimatorState childState in stateMachine.states)
        {
            if (childState.state != null && childState.state.motion == motion)
                return childState.state;
        }
        return null;
    }

    private static void RemoveLegacyAnyStateTransitions(AnimatorStateMachine stateMachine, AnimatorState destination)
    {
        AnimatorStateTransition[] transitions = stateMachine.anyStateTransitions;
        foreach (AnimatorStateTransition transition in transitions)
        {
            if (transition.destinationState == destination)
                stateMachine.RemoveAnyStateTransition(transition);
        }
    }

    private static bool HasDanceExitTransition(AnimatorState source, AnimatorState destination)
    {
        foreach (AnimatorStateTransition transition in source.transitions)
        {
            if (transition.destinationState != destination) continue;
            foreach (AnimatorCondition condition in transition.conditions)
            {
                if (condition.parameter == "IsDancing" && condition.mode == AnimatorConditionMode.IfNot)
                    return true;
            }
        }
        return false;
    }

    private static bool HasDanceStartTransition(AnimatorState source, AnimatorState destination, int danceType)
    {
        foreach (AnimatorStateTransition transition in source.transitions)
        {
            if (transition.destinationState != destination) continue;
            bool danceTypeCondition = false;
            foreach (AnimatorCondition condition in transition.conditions)
            {
                danceTypeCondition |= condition.parameter == "DanceType" && condition.mode == AnimatorConditionMode.Equals &&
                                      Mathf.Approximately(condition.threshold, danceType);
            }
            if (danceTypeCondition) return true;
        }
        return false;
    }

    private static bool SameNames(List<string> expected, string[] actual)
    {
        if (actual == null || expected.Count != actual.Length) return false;
        for (int i = 0; i < expected.Count; i++)
        {
            if (expected[i] != actual[i]) return false;
        }
        return true;
    }

    private static void ResizeWithNull(List<AudioClip> clips, int targetCount)
    {
        while (clips.Count < targetCount) clips.Add(null);
        if (clips.Count > targetCount) clips.RemoveRange(targetCount, clips.Count - targetCount);
    }

    private static string ToAssetPath(string absolutePath)
    {
        string projectRoot = Path.GetFullPath(".").TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return absolutePath.Replace(projectRoot + Path.DirectorySeparatorChar, "").Replace('\\', '/');
    }
}
