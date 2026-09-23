using UnityEngine;

/// <summary>
/// Delivers short, prepared match callouts. Lines intentionally name the other
/// player so the commentary remains clear without relying on AI generation.
/// </summary>
[DefaultExecutionOrder(210)]
public sealed class IceSurvivalDialogueDirector : MonoBehaviour
{
    private static IceSurvivalDialogueDirector instance;
    private IceSurvivalManager board;
    private AIManager aiManager;
    private IceRoundState previousState = IceRoundState.Idle;
    private int lastStartLine = -1;
    private int lastPlayLine = -1;
    private int lastResultLine = -1;
    // 開始演出はカウントダウン→開始直後で二言続くため、同じ話者が
    // 続けて話さないよう最初の話者を記録する。
    private bool? openingSpeaker;
    private float lastBombDialogueTime = -999f;
    private const float BombDialogueCooldown = 4.0f;
    private float nextAmbientCalloutTime;
    private int lastAmbientLine = -1;

    private static readonly GameLine[] CountdownLines =
    {
        new GameLine(true, "ルル、準備はいい？　氷上サバイバル、始めよう。", "Joy", "Ruru, are you ready? Let's begin Ice Survival!"),
        new GameLine(false, "クロエ、今日は負けないからね。いくよ！", "Joy", "Kuroe, I won't lose today! Let's go!"),
        new GameLine(true, "ルル、足元を見て。最後まで一緒に戦おう。", "Neutral", "Ruru, watch your step. Let's fight together until the end."),
        new GameLine(false, "クロエ、ちゃんと名前を呼んで応援してよね！", "Joy", "Kuroe, make sure to cheer for me by name!")
    };

    private static readonly GameLine[] PlayingLines =
    {
        new GameLine(true, "ルル、慌てないで。安全な足場を選ぼう。", "Neutral", "Ruru, don't panic. Let's pick safe footing."),
        new GameLine(false, "クロエ、その調子！　ルルも絶対についていくよ。", "Joy", "Kuroe, keep it up! Ruru definitely won't fall behind!"),
        new GameLine(true, "ルル、次の一歩が勝負だよ。", "Joy", "Ruru, the next step is what counts."),
        new GameLine(false, "クロエ、まだ終わってないからね！", "Joy", "Kuroe, it's not over yet!")
    };

    private static readonly GameLine[] AmbientLines =
    {
        new GameLine(true, "危ない、足元が消える！", "Fun", "Watch out! The floor is disappearing!"),
        new GameLine(false, "待って、落ちる！　次の足場どこ？", "Fun", "Wait, I'm falling! Where's the next platform?"),
        new GameLine(true, "みんな、クロエとルル、どっちを応援する？", "Joy", "Chat, who are you cheering for—Kuroe or Ruru?"),
        new GameLine(false, "まだいける！　コメントで応援して！", "Joy", "I can still do this! Cheer for us in chat!"),
        new GameLine(true, "ギフトのボムが来る前に、安全な床へ！", "Fun", "Get to safe ground before another gift bomb drops!"),
        new GameLine(false, "見てるみんな、ハート一個でパワーちょうだい！", "Joy", "Everyone watching, send one heart for power!")
    };

    private static readonly GameLine[] DangerLines =
    {
        new GameLine(true, "下の層まで来た。ルル、ここから慎重に！", "Fun", "We're on the lower layers. Ruru, be careful now!"),
        new GameLine(false, "床がもう少ない！　クロエ、落ちないで！", "Fun", "There's barely any floor left! Kuroe, don't fall!"),
        new GameLine(true, "ピンチだね。みんな、名前を呼んで応援して！", "Fun", "This is close! Chat, call our names and cheer!"),
        new GameLine(false, "落ちそう！　でも最後まであきらめないよ！", "Sorrow", "I'm about to fall, but I won't give up!")
    };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void CreateForStream()
    {
        if (instance != null) return;
        GameObject host = new GameObject("Ice Survival Dialogue Director");
        DontDestroyOnLoad(host);
        host.AddComponent<IceSurvivalDialogueDirector>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
    }

    private void OnDestroy()
    {
        if (board != null) board.OnBombTriggered -= OnBombTriggered;
        if (instance == this) instance = null;
    }

    private void Update()
    {
        if (board == null)
        {
            board = FindFirstObjectByType<IceSurvivalManager>();
            if (board != null) board.OnBombTriggered += OnBombTriggered;
        }
        if (aiManager == null) aiManager = AIManager.Instance;
        if (board == null || aiManager == null) return;

        // ゲームフェーズ中以外はミニゲームの掛け合いを行わない
        if (PhaseManager.Instance != null && PhaseManager.Instance.CurrentPhase != StreamPhase.GamePhase)
        {
            previousState = IceRoundState.Idle;
            openingSpeaker = null;
            return;
        }

        if (board.State == IceRoundState.Playing && Time.unscaledTime >= nextAmbientCalloutTime)
        {
            EnqueueAmbientCallout();
            nextAmbientCalloutTime = Time.unscaledTime + Random.Range(10f, 14f);
        }

        if (previousState == board.State) return;
        previousState = board.State;

        switch (board.State)
        {
            case IceRoundState.Countdown:
                openingSpeaker = EnqueueDifferent(CountdownLines, ref lastStartLine);
                break;
            case IceRoundState.Playing:
                EnqueueDifferent(PlayingLines, ref lastPlayLine, openingSpeaker);
                nextAmbientCalloutTime = Time.unscaledTime + Random.Range(8f, 11f);
                break;
            case IceRoundState.Result:
                openingSpeaker = null;
                EnqueueResultLine(board.Winner);
                break;
        }
    }

    private void EnqueueAmbientCallout()
    {
        if (aiManager == null || aiManager.IsMinigameSpeechBusy) return;
        int dangerThreshold = Mathf.CeilToInt(board.LayerCount * 0.35f);
        bool danger = board.GetPlayerLayer(0) <= dangerThreshold || board.GetPlayerLayer(1) <= dangerThreshold ||
                      board.RoundTimeRemaining <= 45f;
        EnqueueDifferent(danger ? DangerLines : AmbientLines, ref lastAmbientLine);
    }

    private void OnBombTriggered(int targetPlayerIndex, string senderName)
    {
        // ゲームプレイ中以外（休憩中やリザルト中）は爆弾セリフを発話しない
        if (board == null || board.State != IceRoundState.Playing) return;
        if (PhaseManager.Instance != null && PhaseManager.Instance.CurrentPhase != StreamPhase.GamePhase) return;

        // 爆弾本体は連投可能だが、セリフは重複を防ぐためクールダウンを設ける
        float now = Time.unscaledTime;
        if (now - lastBombDialogueTime < BombDialogueCooldown) return;
        lastBombDialogueTime = now;

        if (aiManager == null) aiManager = AIManager.Instance;
        if (aiManager == null) return;

        string viewer = string.IsNullOrWhiteSpace(senderName) ? "Viewer" : senderName;
        if (targetPlayerIndex == 0)
            aiManager.EnqueuePreparedGameLine(false, $"クロエ、{viewer}さんの爆弾よ！　右へ避けて！", "Fun", $"Kuroe, a bomb from {viewer}! Dodge right!");
        else
            aiManager.EnqueuePreparedGameLine(true, $"ルル、{viewer}さんの爆弾が来てる。左へ避けて！", "Fun", $"Ruru, incoming bomb from {viewer}! Dodge left!");
    }

    private void EnqueueResultLine(int winner)
    {
        GameLine[] lines;
        if (winner == 0)
        {
            lines = new[]
            {
                new GameLine(true, "ルル、いい勝負だった。今回はクロエの勝ち。", "Joy", "Ruru, that was a great match. This time Kuroe wins!"),
                new GameLine(false, "クロエ、悔しいけどすごかった。次はルルが勝つからね。", "Neutral", "Kuroe, I hate losing, but you were awesome! Next time Ruru wins!")
            };
        }
        else if (winner == 1)
        {
            lines = new[]
            {
                new GameLine(false, "クロエ、見てた？　今回はルルの勝ちだよ！", "Joy", "Kuroe, did you see that? Ruru wins this time!"),
                new GameLine(true, "ルル、おめでとう。次は負けないよ。", "Neutral", "Ruru, congratulations. I won't lose next time.")
            };
        }
        else
        {
            lines = new[]
            {
                new GameLine(true, "ルル、最後まで本当にいい勝負だったね。", "Neutral", "Ruru, that was really a great match till the very end."),
                new GameLine(false, "クロエ、引き分けでも楽しかった。また勝負しようね。", "Joy", "Kuroe, even a tie was so fun! Let's play again!")
            };
        }
        EnqueueDifferent(lines, ref lastResultLine);
    }

    private bool? EnqueueDifferent(GameLine[] lines, ref int lastIndex, bool? excludedSpeaker = null)
    {
        if (lines == null || lines.Length == 0 || aiManager == null) return null;
        if (PhaseManager.Instance != null && PhaseManager.Instance.CurrentPhase != StreamPhase.GamePhase) return null;

        int index = Random.Range(0, lines.Length);
        if (lines.Length > 1 && index == lastIndex)
            index = (index + 1) % lines.Length;

        // 開始時の二言目は、必ず最初とは別のキャラクターにする。
        if (excludedSpeaker.HasValue && lines.Length > 1 && lines[index].isKuroeSpeaker == excludedSpeaker.Value)
        {
            for (int offset = 1; offset < lines.Length; offset++)
            {
                int candidate = (index + offset) % lines.Length;
                if (lines[candidate].isKuroeSpeaker != excludedSpeaker.Value && candidate != lastIndex)
                {
                    index = candidate;
                    break;
                }
            }
        }

        lastIndex = index;
        GameLine line = lines[index];
        aiManager.EnqueuePreparedGameLine(line.isKuroeSpeaker, line.text, line.emotion, line.subtitle);
        return line.isKuroeSpeaker;
    }

    private readonly struct GameLine
    {
        public readonly bool isKuroeSpeaker;
        public readonly string text;
        public readonly string emotion;
        public readonly string subtitle;

        public GameLine(bool isKuroeSpeaker, string text, string emotion, string subtitle = null)
        {
            this.isKuroeSpeaker = isKuroeSpeaker;
            this.text = text;
            this.emotion = emotion;
            this.subtitle = subtitle;
        }
    }
}
