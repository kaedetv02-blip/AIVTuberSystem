using UnityEngine;

/// <summary>
/// 感情タグ（Joy / Fun / Angry / Sorrow / Neutral）に合わせて、上半身だけのポーズを付ける。
/// 骨を直接回すのではなく、Animator の加算レイヤー（メニュー「AIVTuber → キャラ → 感情ポーズを Animator に追加」で作る）の
/// 重みと状態を切り替えるだけなので、座りモーション・呼吸・相手の方を向く処理と競合しない（Animator が一緒に混ぜる）。
/// ・話している間は「Talk Gesture」レイヤーで小さくうなずく・かしげる・手が動く
/// ・話し終えて少し経つとふつうの姿勢（Neutral）へゆっくり戻る
/// ・ダンス中・移動中（Sitting Idle 以外）は重みを 0 にする。ルルのスマホ待機中は腕なしのレイヤーに切り替える
/// 実行時に AIManager のクロエ・ルルへ自動で付く。キャラに手で付けておけば、Inspector で調整した値が保存される。
/// </summary>
[DisallowMultipleComponent]
public sealed class EmotionUpperBodyPose : MonoBehaviour
{
    public enum PreviewEmotion { Off, Neutral, Joy, Fun, Angry, Sorrow }

    private const string PoseLayer = "Emotion Pose";
    private const string PoseNoArmsLayer = "Emotion Pose No Arms";
    private const string TalkLayer = "Talk Gesture";
    private const string ArmCorrectionLayer = "Arm Correction";

    [Tooltip("クロエなら ON、ルルなら OFF（自動で付く場合は自動設定）")]
    public bool isKuroe = true;
    [Tooltip("感情ポーズの強さ（0〜1）")]
    [Range(0f, 1f)] public float strength = 1f;
    [Tooltip("話している間の、うなずき・かしげ・手の動きの強さ（0〜1）")]
    [Range(0f, 1f)] public float talkGesture = 1f;
    [Tooltip("座っている間、腕を下げる補正（0〜1）。0 で元の座りモーションのまま。Neutral（ふつう）のときは効かない")]
    [Range(0f, 1f)] public float armLowerCorrection = 0f;
    [Tooltip("感情が切り替わるときのフェード秒数")]
    [Range(0.05f, 2f)] public float crossFadeSeconds = 0.6f;
    [Tooltip("話し終えてから、ふつうの姿勢へ戻り始めるまでの秒数")]
    public float holdAfterSpeech = 2.5f;
    [Tooltip("プレイ中に感情を固定して見た目を確かめる（Off で通常動作）")]
    public PreviewEmotion preview = PreviewEmotion.Off;

    private Animator animator;
    private int poseLayer = -1, poseNoArmsLayer = -1, talkLayer = -1, armCorrectionLayer = -1;
    private bool hasDancingParameter;
    private string currentState = "Neutral";
    private float lastSpeechTime = -100f;
    private float active, armWeight = 1f, speaking, emotionWeight;
    private bool warned;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void AutoInstall()
    {
        AIManager manager = AIManager.Instance != null ? AIManager.Instance : FindFirstObjectByType<AIManager>();
        if (manager == null) return;
        Attach(manager.kuroeAnim, true);
        Attach(manager.ruruAnim, false);
    }

    private static void Attach(Animator target, bool kuroe)
    {
        if (target == null || target.GetComponent<EmotionUpperBodyPose>() != null) return;
        EmotionUpperBodyPose pose = target.gameObject.AddComponent<EmotionUpperBodyPose>();
        pose.isKuroe = kuroe;
        pose.armLowerCorrection = 0f;
    }

    private void Awake()
    {
        animator = GetComponent<Animator>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        ResolveLayers();
    }

    private void ResolveLayers()
    {
        if (animator == null || animator.runtimeAnimatorController == null) return;
        poseLayer = animator.GetLayerIndex(PoseLayer);
        poseNoArmsLayer = animator.GetLayerIndex(PoseNoArmsLayer);
        talkLayer = animator.GetLayerIndex(TalkLayer);
        armCorrectionLayer = animator.GetLayerIndex(ArmCorrectionLayer);
        hasDancingParameter = false;
        foreach (AnimatorControllerParameter parameter in animator.parameters)
            if (parameter.type == AnimatorControllerParameterType.Bool && parameter.name == "IsDancing") hasDancingParameter = true;
    }

    // Animator が評価する前（Update）に重みと状態を決める
    private void Update()
    {
        if (animator == null) return;
        if (poseLayer < 0)
        {
            ResolveLayers();
            if (poseLayer < 0)
            {
                if (!warned)
                {
                    warned = true;
                    Debug.LogWarning($"{name}: 感情ポーズのレイヤーがありません。メニュー「AIVTuber → キャラ → 感情ポーズを Animator に追加」を実行してください。");
                }
                return;
            }
        }

        float dt = Time.deltaTime;
        AIManager manager = AIManager.Instance;

        // ---- 今の感情と、話しているか ----
        string emotion = "Neutral";
        bool isSpeaking = false;
        if (preview != PreviewEmotion.Off)
        {
            emotion = preview.ToString();
            isSpeaking = true;
        }
        else if (manager != null)
        {
            emotion = manager.GetDisplayedEmotion(isKuroe);
            isSpeaking = manager.IsCharacterSpeaking(isKuroe);
        }
        if (isSpeaking) lastSpeechTime = Time.time;
        string targetState = Time.time - lastSpeechTime < holdAfterSpeech ? emotion : "Neutral";
        if (targetState != "Joy" && targetState != "Fun" && targetState != "Angry" && targetState != "Sorrow") targetState = "Neutral";

        if (targetState != currentState)
        {
            currentState = targetState;
            animator.CrossFadeInFixedTime(currentState, crossFadeSeconds, poseLayer);
            if (poseNoArmsLayer >= 0) animator.CrossFadeInFixedTime(currentState, crossFadeSeconds, poseNoArmsLayer);
        }

        // ---- 効かせる条件：座ったアイドル中だけ。ダンス中・移動中は 0 ----
        AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
        bool dancing = hasDancingParameter && animator.GetBool("IsDancing");
        bool phoneAfk = state.IsName("Ruru Phone Drink AFK");
        bool seated = state.IsName("Sitting Idle") || phoneAfk;
        active = Mathf.MoveTowards(active, !dancing && seated ? 1f : 0f, dt * 2f);
        // スマホと飲み物を持っている間は、腕なしのレイヤーへ切り替える（持ち物が手から浮かないように）
        bool useNoArms = phoneAfk && poseNoArmsLayer >= 0;
        armWeight = Mathf.MoveTowards(armWeight, useNoArms ? 0f : 1f, dt * 3f);
        speaking = Mathf.MoveTowards(speaking, isSpeaking ? 1f : 0f, dt * 3f);

        // Neutral（ふつう）で話していないときは、追加のレイヤーをすべて 0 にして、元の座りモーションそのままにする
        emotionWeight = Mathf.MoveTowards(emotionWeight, currentState == "Neutral" ? 0f : 1f, dt / Mathf.Max(0.05f, crossFadeSeconds));
        float weight = active * strength * emotionWeight;
        animator.SetLayerWeight(poseLayer, weight * armWeight);
        if (poseNoArmsLayer >= 0) animator.SetLayerWeight(poseNoArmsLayer, weight * (1f - armWeight));
        if (talkLayer >= 0) animator.SetLayerWeight(talkLayer, active * speaking * talkGesture * (useNoArms ? 0f : 1f));
        // 腕の高さ補正は、スマホ待機中は効かせない（持ち物の位置がずれないように）
        if (armCorrectionLayer >= 0) animator.SetLayerWeight(armCorrectionLayer, active * emotionWeight * armLowerCorrection * armWeight);
    }

    private void OnDisable()
    {
        if (animator == null) return;
        if (poseLayer >= 0) animator.SetLayerWeight(poseLayer, 0f);
        if (poseNoArmsLayer >= 0) animator.SetLayerWeight(poseNoArmsLayer, 0f);
        if (talkLayer >= 0) animator.SetLayerWeight(talkLayer, 0f);
        if (armCorrectionLayer >= 0) animator.SetLayerWeight(armCorrectionLayer, 0f);
    }
}
