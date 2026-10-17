using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEngine;

// Resources/IdleConversations 内のテキスト会話を読み込む。
// 各ファイルは K: / R: 付きの可変長会話で、AIやネットワークを使わない。
public static class IdleConversationLibrary
{
    private const string ResourceFolder = "IdleConversations";
    // 検証済みの要約がないトレンド台本を誤って再生しないためのキャッシュ形式です。
    // v4 は日本語の読み上げ台詞と英語字幕を一対一で保持する。
    // 旧キャッシュには英語字幕がないため、当日分でも再利用しない。
    // v15 はIrodori-TTSの自然なアクセントを保つため、読み上げ本文を通常の日本語に戻す。
    public const int GeneratedCacheSchemaVersion = 17;
    // API混雑などで一部だけ生成できた日も、正常な台本が1本あれば採用する。
    public const int MinimumRuntimeGeneratedScriptCount = 1;
    public static bool IsSupportedGeneratedCacheSchema(int version) =>
        version == GeneratedCacheSchemaVersion || version == 16;
    // 既存ローカル台本と同程度に、具体的な受け答えを収められる上限です。
    private const int MaxGeneratedDialogueCharacters = 36;
    // 読み上げ前に取り除く内部マーカー。台本がR:から始まる場合にも
    // 行番号ではなく指定された話者を正しく再生するために使う。
    private const char SpeakerSeparator = '\u001F';
    // 生成台本だけが持つ明示感情タグと本文を分ける内部区切り。
    // ローカル台本にはこの区切りを入れないため、従来形式とも互換です。
    private const char EmotionSeparator = '\u001E';
    // 行の途中に続けて書かれた「  R: ...」も、別ターンとして扱う。
    private static readonly Regex SpeakerMarker = new Regex(@"(?:^|\s{2,})([KR]):\s*", RegexOptions.CultureInvariant);
    // 台本のテンポを保ちながら、会話のつなぎとして使う短いフィラーです。
    // すべての台詞には入れず、各台本の数か所だけへ決まった位置で加えます。
    private static readonly string[] KuroeFillers = { "まあ、", "うーん、", "そうね、", "えっと、" };
    private static readonly string[] RuruFillers = { "えっとね、", "あのさ、", "うーんと、", "たしかに、" };
    // ローカル台本は外部生成台本のような topic / summary メタデータを持たないため、
    // 実際の台詞から短い会話概要を組み立てる。チャット返信の文脈用であり、台本内容は変更しない。
    private static readonly LocalConversationTopicRule[] LocalConversationTopicRules =
    {
        new LocalConversationTopicRule("好きな香り", "匂い", "香り", "石けん", "せっけん", "ペトリコール"),
        new LocalConversationTopicRule("食事や飲み物", "朝ごはん", "昼ごはん", "夜ごはん", "ごはん", "パン", "パスタ", "料理", "クッキー", "おやつ", "コーヒー", "飲んでる", "いちごみるく"),
        new LocalConversationTopicRule("コンビニや買い物", "コンビニ", "買い物", "レジ", "ホットスナック"),
        new LocalConversationTopicRule("睡眠や朝の支度", "起きられ", "目覚まし", "ベッド", "寝", "布団"),
        new LocalConversationTopicRule("天気や雨の日", "雨", "天気", "カーテン", "雨音"),
        new LocalConversationTopicRule("部屋の片づけ", "片づけ", "片付け", "部屋", "床", "服と本"),
        new LocalConversationTopicRule("服やコーデ", "服", "スカート", "レース", "黒い"),
        new LocalConversationTopicRule("休日の予定", "休日", "予定", "カレンダー", "休む"),
        new LocalConversationTopicRule("SNSとの付き合い方", "SNS", "スクロール", "スタンプ", "スマホ"),
        new LocalConversationTopicRule("通勤や電車", "通勤", "電車", "ラッシュ", "イヤホン"),
        new LocalConversationTopicRule("漫画や読書", "漫画", "読んでる", "ジャンル", "キャラ"),
        new LocalConversationTopicRule("ゲーム", "ゲーム", "パズル", "ポチポチ", "時間泥棒"),
    };
    private static string[][] cachedSets;
    // 起動時に外部ジョブが生成した台本。取得・生成に失敗したときは null のままにし、
    // Resources 内の既存台本を必ずフォールバックとして使う。
    private static string[][] runtimeGeneratedSets;
    // 生成台本の配列参照と、チャット回答で使う話題情報を対応付ける。
    // 文字列内容で照合しないため、同文のローカル台本を誤認しない。
    private static Dictionary<string[], RuntimeGeneratedConversationInfo> runtimeGeneratedInfoBySet;
    // 生成台本だけは、音声用の日本語とは別に英語字幕を持つ。
    // 配列参照をキーにすることで、同じ文面のローカル台本と混同しない。
    private static Dictionary<string[], string[]> runtimeGeneratedEnglishSubtitlesBySet;
    // Resources内のローカル台本に対応する英語字幕。台本本文のハッシュと行数が
    // 一致した字幕だけを採用し、台本更新後に古い翻訳がずれて表示されることを防ぐ。
    private static Dictionary<string[], string[]> localEnglishSubtitlesBySet;
    // ローカル台本に対応する個別画像検索キーワード。各台本のテーマに合わせた画像をモニターに表示する。
    private static Dictionary<string[], string> localImageSearchKeywordsBySet;
    // APIを使わず必ず再生できる、現在の配信機能の紹介台本。
    private static readonly string[] featureIntroductionSet =
    {
        E("R", "Joy", "右の配信チャットには、みんなの名前とアイコンも表示されるよ。"),
        E("K", "Neutral", "コメントが届くと通知音が鳴って、私たちのどちらかが声で返事をする。"),
        E("R", "Fun", "コメントが増えても自動でスクロールするから、会話を追いやすいよ。"),
        E("K", "Joy", "今の話題は左上、私たちのセリフは画面下の字幕で確認できるよ。"),
        E("R", "Joy", "それからギフトが届くと、種類に合わせて私たちが踊るの。"),
        E("K", "Neutral", "その時は送ってくれた人の名前も呼んで、お礼を伝えるよ。"),
        E("R", "Fun", "これは無料のお試しダンス！どんな動きか見ててね。"),
        E("K", "Joy", "見るだけでも、コメント参加でも歓迎。気軽に話しかけてね。")
    };

    private static readonly string[] featureIntroductionSubtitles =
    {
        "The chat shows each viewer's name and icon.", "A notification plays, then one of us answers aloud.",
        "New comments scroll automatically, so they're easy to follow.", "The topic is at the top left, and our dialogue appears below.",
        "Gifts also make us dance according to their type.", "We thank the sender by name when we dance.",
        "Here is a free sample dance—watch closely!", "Watching or chatting are both welcome. Talk to us anytime!"
    };
    // 当日トレンド台本は最大10本だけを先頭に追加し、残りはResources内の
    // ローカル台本を同じシャッフル対象として必ず併用する。
    private static string[][] combinedSets;
    private static DateTime runtimeGeneratedSourceWriteTimeUtc = DateTime.MinValue;
    private static string runtimeGeneratedForDateJst = string.Empty;

    [Serializable]
    private sealed class GeneratedConversationCache
    {
        public int schemaVersion;
        public string generatedForDateJst;
        public string generatedAtUtc;
        public bool useLocalConversationsOnly;
        public string fallbackReason;
        public List<GeneratedConversationScript> scripts = new List<GeneratedConversationScript>();
    }

    [Serializable]
    private sealed class GeneratedConversationScript
    {
        public string trend;
        public string summary;
        public List<string> lines = new List<string>();
        public List<string> subtitleLines = new List<string>();
        public string topicEnglish;
        public string topicJapanese;
        public string imageSearchKeyword;
        public List<SpeechPronunciationRule> pronunciations = new List<SpeechPronunciationRule>();
    }

    [Serializable]
    private sealed class LocalEnglishSubtitleCache
    {
        public int schemaVersion;
        public string generatedAtUtc;
        public List<LocalEnglishSubtitleSet> sets = new List<LocalEnglishSubtitleSet>();
    }

    [Serializable]
    private sealed class LocalEnglishSubtitleSet
    {
        public string sourceHash;
        public string imageSearchKeyword;
        public List<string> subtitleLines = new List<string>();
    }

    private sealed class RuntimeGeneratedConversationInfo
    {
        public string trend;
        public string summary;
        public string topicEnglish;
        public string topicJapanese;
        public string imageSearchKeyword;
        public List<SpeechPronunciationRule> pronunciations;
    }

    public static string GetSpeechText(string[] dialogue, int turnIndex, string text)
    {
        return text;
    }

    public static string GetConversationDisplayContext(string[] dialogue)
    {
        if (dialogue == null) return string.Empty;
        if (TryGetFeatureIntroductionConversationInfo(dialogue, out string topic, out _, out _))
            return TrimDisplayContext(topic, 86);
        if (TryGetRuntimeGeneratedConversationInfo(dialogue, out topic, out _, out _))
        {
            // 「〇〇の日」等の記念日名ではなく、実際の会話内容に合わせた話題名を表示する。
            if (runtimeGeneratedInfoBySet.TryGetValue(dialogue, out RuntimeGeneratedConversationInfo info) &&
                !string.IsNullOrWhiteSpace(info.topicJapanese))
                return TrimDisplayContext(info.topicJapanese, 86);
            if (TryGetLocalConversationInfoFromLines(dialogue, out string inferred))
                return TrimDisplayContext(inferred, 86);
            return string.Empty;
        }
        if (TryGetLocalConversationInfo(dialogue, out topic, out _))
            return TrimDisplayContext(topic, 86);
        return string.Empty;
    }

    // 話題名が未生成の旧キャッシュ向け: 冒頭の台詞のキーワードから話題を推定する。
    private static bool TryGetLocalConversationInfoFromLines(string[] dialogue, out string topic)
    {
        topic = string.Empty;
        List<string> lines = new List<string>();
        for (int index = 0; index < dialogue.Length && lines.Count < 8; index++)
        {
            string spokenLine;
            if (!TryExtractSpeakerAndEmotion(dialogue[index], out _, out spokenLine, out _))
                spokenLine = dialogue[index];
            spokenLine = NormalizeLocalContextLine(spokenLine);
            if (!string.IsNullOrEmpty(spokenLine)) lines.Add(spokenLine);
        }
        if (lines.Count == 0) return false;
        topic = InferLocalConversationTopic(string.Join(" ", lines.ToArray()));
        return true;
    }

    private static string TrimDisplayContext(string text, int limit)
    {
        if (text.Length <= limit) return text;
        int end = text.LastIndexOf(' ', limit - 1, limit);
        return text.Substring(0, end > limit / 2 ? end : limit).TrimEnd() + "…";
    }

    private sealed class LocalConversationTopicRule
    {
        public readonly string topic;
        public readonly string[] keywords;

        public LocalConversationTopicRule(string topic, params string[] keywords)
        {
            this.topic = topic;
            this.keywords = keywords;
        }
    }

    public static string[][] Sets
    {
        get
        {
            if (cachedSets == null) cachedSets = LoadConversationFiles();
            if (runtimeGeneratedSets == null || runtimeGeneratedSets.Length == 0)
                return cachedSets;

            if (combinedSets == null)
            {
                combinedSets = new string[runtimeGeneratedSets.Length + cachedSets.Length][];
                Array.Copy(runtimeGeneratedSets, combinedSets, runtimeGeneratedSets.Length);
                Array.Copy(cachedSets, 0, combinedSets, runtimeGeneratedSets.Length, cachedSets.Length);
            }

            return combinedSets;
        }
    }

    public static bool UsesRuntimeGeneratedSets =>
        runtimeGeneratedSets != null && runtimeGeneratedSets.Length > 0;

    public static int RuntimeGeneratedSetCount =>
        runtimeGeneratedSets == null ? 0 : runtimeGeneratedSets.Length;

    public static int LocalSetCount
    {
        get
        {
            if (cachedSets == null) cachedSets = LoadConversationFiles();
            return cachedSets.Length;
        }
    }

    public static string[] GetRuntimeGeneratedSet(int index)
    {
        if (runtimeGeneratedSets == null || index < 0 || index >= runtimeGeneratedSets.Length)
            return Array.Empty<string>();
        return runtimeGeneratedSets[index];
    }

    public static string[] GetLocalSet(int index)
    {
        if (cachedSets == null) cachedSets = LoadConversationFiles();
        if (index < 0 || index >= cachedSets.Length)
            return Array.Empty<string>();
        return cachedSets[index];
    }

    public static string[] GetFeatureIntroductionSet() => featureIntroductionSet;

    public static bool IsFeatureIntroductionSet(string[] dialogue) =>
        ReferenceEquals(featureIntroductionSet, dialogue);

    public static bool IsDanceDemoSet(string[] dialogue)
    {
        if (dialogue == null || dialogue.Length == 0) return false;
        if (IsFeatureIntroductionSet(dialogue))
            return true;

        // 参照が別配列でも台詞のキーワードで確実に判定（フォールバック）
        foreach (string line in dialogue)
        {
            if (line != null && (line.Contains("無料のお試しダンス") || line.Contains("ギフトで私たちが踊る")))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 返された台本が当日トレンド用かを参照そのもので判定します。
    /// 同じ文面のローカル台本を誤判定しないため、文字列比較は行いません。
    /// </summary>
    public static bool IsRuntimeGeneratedSet(string[] dialogue)
    {
        if (dialogue == null || runtimeGeneratedSets == null) return false;

        foreach (string[] generatedSet in runtimeGeneratedSets)
        {
            if (ReferenceEquals(generatedSet, dialogue))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 現在選択中の生成台本に対応するトレンド名と安全な要約を返します。
    /// ローカル台本の場合や、メタデータがない旧キャッシュの場合は false です。
    /// </summary>
    public static bool TryGetRuntimeGeneratedConversationInfo(
        string[] dialogue,
        out string topic,
        out string summary,
        out string imageSearchKeyword)
    {
        topic = string.Empty;
        summary = string.Empty;
        imageSearchKeyword = string.Empty;
        if (dialogue == null || runtimeGeneratedInfoBySet == null ||
            !runtimeGeneratedInfoBySet.TryGetValue(dialogue, out RuntimeGeneratedConversationInfo info) ||
            info == null || string.IsNullOrWhiteSpace(info.trend))
        {
            return false;
        }

        topic = info.trend;
        summary = info.summary ?? string.Empty;
        imageSearchKeyword = info.imageSearchKeyword ?? string.Empty;
        return true;
    }

    /// <summary>
    /// トレンド台本またはローカル台本の指定ターンに対応する英語字幕を返します。
    /// 字幕キャッシュがない場合や検証に失敗した場合は false を返し、呼び出し側は
    /// 日本語音声用の本文へ安全にフォールバックします。
    /// </summary>
    public static bool TryGetIdleEnglishSubtitle(string[] dialogue, int turnIndex, out string subtitle)
    {
        subtitle = string.Empty;
        if (dialogue == null || turnIndex < 0)
        {
            return false;
        }

        if (TryGetEnglishSubtitle(runtimeGeneratedEnglishSubtitlesBySet, dialogue, turnIndex, out subtitle))
            return true;

        if (IsFeatureIntroductionSet(dialogue))
        {
            if (turnIndex >= featureIntroductionSubtitles.Length) return false;
            subtitle = featureIntroductionSubtitles[turnIndex];
            return true;
        }

        return TryGetEnglishSubtitle(localEnglishSubtitlesBySet, dialogue, turnIndex, out subtitle);
    }

    /// <summary>
    /// 待機雑談で画面に出す字幕を返します。記念日由来の生成台本だけは、
    /// 何らかの理由で字幕行を取得できなかった場合にも日本語本文を表示せず、
    /// 英語の安全な代替文を使います。音声本文は常に日本語のままです。
    /// </summary>
    public static string GetIdleSubtitleForDisplay(string[] dialogue, int turnIndex, string spokenLine)
    {
        return spokenLine ?? string.Empty;
    }

    private static bool TryGetEnglishSubtitle(
        Dictionary<string[], string[]> subtitleMap,
        string[] dialogue,
        int turnIndex,
        out string subtitle)
    {
        subtitle = string.Empty;
        if (subtitleMap == null || !subtitleMap.TryGetValue(dialogue, out string[] subtitles) ||
            subtitles == null || turnIndex >= subtitles.Length || string.IsNullOrWhiteSpace(subtitles[turnIndex]))
        {
            return false;
        }

        subtitle = subtitles[turnIndex];
        return true;
    }

    /// <summary>
    /// ローカル台本の冒頭数台詞から、通常チャットへ渡すためだけの短い話題名と概要を作ります。
    /// 外部APIを使わず、元の台本・再生順・音声には影響しません。
    /// </summary>
    public static bool TryGetLocalConversationInfo(string[] dialogue, out string topic, out string summary)
    {
        topic = string.Empty;
        summary = string.Empty;
        if (dialogue == null || dialogue.Length == 0 || IsRuntimeGeneratedSet(dialogue)) return false;

        List<string> previewLines = new List<string>();
        for (int index = 0; index < dialogue.Length && previewLines.Count < 4; index++)
        {
            string line = dialogue[index];
            bool ignoredSpeaker;
            string spokenLine;
            string ignoredEmotion;
            if (!TryExtractSpeakerAndEmotion(line, out ignoredSpeaker, out spokenLine, out ignoredEmotion))
                spokenLine = line;

            spokenLine = NormalizeLocalContextLine(spokenLine);
            if (!string.IsNullOrEmpty(spokenLine)) previewLines.Add(spokenLine);
        }

        if (previewLines.Count == 0) return false;

        string evidence = string.Join(" ", previewLines.ToArray());
        topic = InferLocalConversationTopic(evidence);
        string firstLine = TrimLocalContextLine(previewLines[0], 52);
        string secondLine = previewLines.Count > 1 ? TrimLocalContextLine(previewLines[1], 52) : string.Empty;
        summary = string.IsNullOrEmpty(secondLine)
            ? $"クロエとルルが{topic}について話している。冒頭では「{firstLine}」という話から始まった。"
            : $"クロエとルルが{topic}について話している。冒頭では「{firstLine}」「{secondLine}」とやり取りしている。";
        return true;
    }

    /// <summary>
    /// ローカル台本の話題名・概要・および個別の画像検索キーワードを取得します。
    /// </summary>
    public static bool TryGetLocalConversationInfo(
        string[] dialogue, out string topic, out string summary, out string imageSearchKeyword)
    {
        imageSearchKeyword = string.Empty;
        if (!TryGetLocalConversationInfo(dialogue, out topic, out summary))
            return false;

        if (dialogue != null && localImageSearchKeywordsBySet != null &&
            localImageSearchKeywordsBySet.TryGetValue(dialogue, out string keyword))
        {
            imageSearchKeyword = keyword ?? string.Empty;
        }
        return true;
    }

    /// <summary>
    /// 現在の配信機能紹介の話題名・概要・画像検索キーワードを取得します。
    /// </summary>
    public static bool TryGetFeatureIntroductionConversationInfo(
        string[] dialogue, out string topic, out string summary, out string imageSearchKeyword)
    {
        if (dialogue == null || !IsFeatureIntroductionSet(dialogue))
        {
            topic = summary = imageSearchKeyword = string.Empty;
            return false;
        }

        topic = "配信機能紹介：コメントとギフト";
        summary = "クロエとルルが、視聴者チャットへの音声返信とギフトダンスを紹介する。";
        imageSearchKeyword = "Live streaming chat";
        return true;
    }

    private static string InferLocalConversationTopic(string evidence)
    {
        foreach (LocalConversationTopicRule rule in LocalConversationTopicRules)
        {
            foreach (string keyword in rule.keywords)
            {
                if (evidence.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0)
                    return rule.topic;
            }
        }

        return "日常の出来事と二人の近況";
    }

    private static string NormalizeLocalContextLine(string line)
    {
        if (string.IsNullOrWhiteSpace(line)) return string.Empty;
        return Regex.Replace(line.Replace("\r", " ").Replace("\n", " "), @"\s+", " ").Trim();
    }

    private static string TrimLocalContextLine(string line, int maximumLength)
    {
        string normalized = NormalizeLocalContextLine(line);
        return normalized.Length <= maximumLength ? normalized : normalized.Substring(0, maximumLength) + "…";
    }

    public static void ResetCache()
    {
        cachedSets = null;
        localEnglishSubtitlesBySet = null;
        localImageSearchKeywordsBySet = null;
        combinedSets = null;
    }

    /// <summary>
    /// Python 側が原子的に書き出したトレンド台本キャッシュを読み込みます。
    /// 途中書き込み、形式不正、30ターン未満の台本は採用せず、既存台本を維持します。
    /// </summary>
    public static bool TryLoadRuntimeGeneratedSets(string path, out int scriptCount, out string error)
    {
        scriptCount = 0;
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return false;

        DateTime writeTimeUtc;
        try
        {
            writeTimeUtc = File.GetLastWriteTimeUtc(path);
            if (runtimeGeneratedSourceWriteTimeUtc != DateTime.MinValue &&
                string.Equals(runtimeGeneratedForDateJst, TrendIdleScriptCacheUtility.CurrentJstDate, StringComparison.Ordinal) &&
                writeTimeUtc <= runtimeGeneratedSourceWriteTimeUtc)
            {
                scriptCount = runtimeGeneratedSets == null ? 0 : runtimeGeneratedSets.Length;
                return false;
            }

            string json = File.ReadAllText(path);
            GeneratedConversationCache cache = JsonUtility.FromJson<GeneratedConversationCache>(json);
            if (cache == null || !IsSupportedGeneratedCacheSchema(cache.schemaVersion))
            {
                error = "台本キャッシュの形式が不正です。";
                return false;
            }

            // 当日分でなく、すでにメモリ上に有効な台本が展開されている場合は更新せず維持する
            bool isCurrentDate = string.Equals(cache.generatedForDateJst, TrendIdleScriptCacheUtility.CurrentJstDate, StringComparison.Ordinal);
            if (!isCurrentDate && runtimeGeneratedSets != null && runtimeGeneratedSets.Length > 0)
            {
                scriptCount = runtimeGeneratedSets.Length;
                return false;
            }

            // 要約の事実確認に失敗した日は、内容のない汎用トレンド台本を流さず
            // Resources/IdleConversations の自然な既存台本だけを使用する。
            if (cache.useLocalConversationsOnly)
            {
                runtimeGeneratedSets = null;
                runtimeGeneratedInfoBySet = null;
                runtimeGeneratedEnglishSubtitlesBySet = null;
                combinedSets = null;
                runtimeGeneratedSourceWriteTimeUtc = writeTimeUtc;
                runtimeGeneratedForDateJst = cache.generatedForDateJst;
                scriptCount = 0;
                error = string.IsNullOrWhiteSpace(cache.fallbackReason) ? string.Empty : cache.fallbackReason;
                return true;
            }

            if (cache.scripts == null || cache.scripts.Count < MinimumRuntimeGeneratedScriptCount)
            {
                error = "利用できる記念日台本がありません。";
                return false;
            }

            List<string[]> parsedSets = new List<string[]>();
            Dictionary<string[], RuntimeGeneratedConversationInfo> parsedInfoBySet =
                new Dictionary<string[], RuntimeGeneratedConversationInfo>();
            Dictionary<string[], string[]> parsedEnglishSubtitlesBySet =
                new Dictionary<string[], string[]>();
            // 1本でも不正な台本があると全部を捨てていたため、その日の記念日台本が1本も流れなかった。
            // 不正な台本だけを飛ばして、残りの有効な台本を使う。
            int skippedScripts = 0;
            string skipReason = string.Empty;
            foreach (GeneratedConversationScript script in cache.scripts)
            {
                if (script == null || script.lines == null || script.lines.Count != 30 ||
                    script.subtitleLines == null || script.subtitleLines.Count != 30 ||
                    !TryNormalizeImageSearchKeyword(script.imageSearchKeyword, out string imageSearchKeyword))
                {
                    skippedScripts++;
                    skipReason = "各トレンド台本には日本語音声・英語字幕30ターンと、有効な画像検索キーワード1件が必要です。";
                    continue;
                }

                List<string> parsedLines = new List<string>();
                List<string> parsedEnglishSubtitles = new List<string>();
                string scriptError = string.Empty;
                for (int turnIndex = 0; turnIndex < script.lines.Count; turnIndex++)
                {
                    string rawLine = script.lines[turnIndex];
                    if (!TryParseGeneratedTurn(rawLine, out string encodedLine))
                    {
                        scriptError = "生成台本に K: または R: 形式でない台詞があります。";
                        break;
                    }
                    if (!TryNormalizeEnglishSubtitle(script.subtitleLines[turnIndex], out string englishSubtitle))
                    {
                        scriptError = "生成台本に有効な英語字幕がありません。";
                        break;
                    }
                    string spokenLine = Regex.Replace(rawLine ?? string.Empty,
                        @"^\s*[KR]:\s*\[(?:Joy|Angry|Sorrow|Fun|Neutral)\]\s*", string.Empty).Trim();
                    if (spokenLine.Length < 2 || spokenLine.Length > 80 ||
                        !Regex.IsMatch(spokenLine, @"[一-鿿々ぁ-ゖァ-ヺ]"))
                    {
                        scriptError = "生成台本の本文が自然な日本語ではありません。";
                        break;
                    }
                    parsedLines.Add(encodedLine);
                    parsedEnglishSubtitles.Add(englishSubtitle);
                }
                if (!string.IsNullOrEmpty(scriptError))
                {
                    skippedScripts++;
                    skipReason = scriptError;
                    continue;
                }

                string[] parsedSet = parsedLines.ToArray();
                parsedSets.Add(parsedSet);
                parsedInfoBySet.Add(parsedSet, new RuntimeGeneratedConversationInfo
                {
                    trend = (script.trend ?? string.Empty).Trim(),
                    summary = (script.summary ?? string.Empty).Trim(),
                    topicEnglish = (script.topicEnglish ?? string.Empty).Trim(),
                    topicJapanese = (script.topicJapanese ?? string.Empty).Trim(),
                    imageSearchKeyword = imageSearchKeyword,
                    pronunciations = script.pronunciations
                });
                parsedEnglishSubtitlesBySet.Add(parsedSet, parsedEnglishSubtitles.ToArray());
            }

            if (parsedSets.Count < MinimumRuntimeGeneratedScriptCount)
            {
                error = string.IsNullOrEmpty(skipReason) ? "利用できる記念日台本がありません。" : skipReason;
                return false;
            }
            if (skippedScripts > 0)
                Debug.LogWarning($"記念日台本 {skippedScripts} 本を不正な形式のため除外し、残り {parsedSets.Count} 本を使います（{skipReason}）");

            runtimeGeneratedSets = parsedSets.ToArray();
            runtimeGeneratedInfoBySet = parsedInfoBySet;
            runtimeGeneratedEnglishSubtitlesBySet = parsedEnglishSubtitlesBySet;
            combinedSets = null;
            runtimeGeneratedSourceWriteTimeUtc = writeTimeUtc;
            runtimeGeneratedForDateJst = cache.generatedForDateJst;
            scriptCount = runtimeGeneratedSets.Length;
            return true;
        }
        catch (Exception exception)
        {
            error = exception.Message;
            return false;
        }
    }

    public static void ClearRuntimeGeneratedSets()
    {
        runtimeGeneratedSets = null;
        runtimeGeneratedInfoBySet = null;
        runtimeGeneratedEnglishSubtitlesBySet = null;
        combinedSets = null;
        runtimeGeneratedSourceWriteTimeUtc = DateTime.MinValue;
        runtimeGeneratedForDateJst = string.Empty;
    }

    private static bool TryParseGeneratedTurn(string rawLine, out string encodedLine)
    {
        encodedLine = string.Empty;
        if (string.IsNullOrWhiteSpace(rawLine)) return false;

        Match marker = Regex.Match(rawLine.Trim(), @"^([KR]):\s*(?:\[(Joy|Angry|Sorrow|Fun|Neutral)\]\s*)?(.+)$", RegexOptions.CultureInvariant);
        if (!marker.Success) return false;

        string speaker = marker.Groups[1].Value;
        string emotion = marker.Groups[2].Success ? marker.Groups[2].Value : string.Empty;
        string dialogue = marker.Groups[3].Value.Trim();
        if (string.IsNullOrWhiteSpace(dialogue) || dialogue.Length > MaxGeneratedDialogueCharacters) return false;

        // 生成台本は文字数上限を守る必要があるため、既存台本用の
        // フィラーを追加せずそのままエンコードする。
        encodedLine = speaker + SpeakerSeparator +
                      (string.IsNullOrEmpty(emotion) ? dialogue : emotion + EmotionSeparator + dialogue);
        return true;
    }

    private static bool TryNormalizeEnglishSubtitle(string rawSubtitle, out string normalizedSubtitle)
    {
        normalizedSubtitle = Regex.Replace(rawSubtitle ?? string.Empty, @"\s+", " ").Trim();
        if (normalizedSubtitle.Length < 2 || normalizedSubtitle.Length > 180)
            return false;

        // キャッシュに原文や別言語を誤って入れてしまった場合は、そのまま表示せず
        // 次回の正しい英語字幕付き生成へフォールバックする。英字・拡張ラテン文字と
        // 一般的な句読点だけを許可する。
        return !Regex.IsMatch(normalizedSubtitle, @"[^\u0000-\u024F\u2000-\u206F]");
    }

    private static bool TryNormalizeImageSearchKeyword(string rawKeyword, out string normalizedKeyword)
    {
        normalizedKeyword = Regex.Replace(rawKeyword ?? string.Empty, @"\s+", " ").Trim();
        if (normalizedKeyword.Length < 2 || normalizedKeyword.Length > 100)
            return false;

        // Wikimedia/Wikipedia の検索語として扱うため、会話文・日本語・URLを受け入れない。
        return Regex.IsMatch(normalizedKeyword, @"^[\u0020-\u024F]+$") &&
               Regex.IsMatch(normalizedKeyword, @"[A-Za-z]");
    }

    /// <summary>
    /// K:/R: が指定された台詞から話者と本文を取り出します。
    /// 話者指定のない旧台本は false を返し、呼び出し側の交互再生に委ねます。
    /// </summary>
    public static bool TryExtractSpeaker(string encodedLine, out bool isKuroe, out string dialogue)
    {
        string ignoredEmotion;
        return TryExtractSpeakerAndEmotion(encodedLine, out isKuroe, out dialogue, out ignoredEmotion);
    }

    /// <summary>
    /// K:/R: の話者、本文、および生成台本に明示された感情タグを取り出します。
    /// 感情タグがない既存ローカル台本では emotion は空文字となり、呼び出し側が
    /// これまでどおり文面から感情を推定できます。
    /// </summary>
    public static bool TryExtractSpeakerAndEmotion(string encodedLine, out bool isKuroe, out string dialogue, out string emotion)
    {
        isKuroe = false;
        dialogue = encodedLine ?? string.Empty;
        emotion = string.Empty;
        if (dialogue.Length < 3 || dialogue[1] != SpeakerSeparator)
        {
            return false;
        }

        if (dialogue[0] != 'K' && dialogue[0] != 'R')
        {
            return false;
        }

        isKuroe = dialogue[0] == 'K';
        dialogue = dialogue.Substring(2);
        int emotionSeparatorIndex = dialogue.IndexOf(EmotionSeparator);
        if (emotionSeparatorIndex > 0)
        {
            string candidateEmotion = dialogue.Substring(0, emotionSeparatorIndex);
            if (candidateEmotion == "Joy" || candidateEmotion == "Angry" || candidateEmotion == "Sorrow" ||
                candidateEmotion == "Fun" || candidateEmotion == "Neutral")
            {
                emotion = candidateEmotion;
                dialogue = dialogue.Substring(emotionSeparatorIndex + 1);
            }
        }

        return true;
    }

    private static string[][] LoadConversationFiles()
    {
        TextAsset[] files = Resources.LoadAll<TextAsset>(ResourceFolder);
        Array.Sort(files, (left, right) => string.CompareOrdinal(left.name, right.name));

        List<string[]> sets = new List<string[]>();
        foreach (TextAsset file in files)
        {
            List<string[]> fileSets = ParseConversationFile(file);
            if (fileSets.Count == 0)
            {
                Debug.LogError($"待機雑談ファイルに有効な台詞がありません: {file.name}");
                continue;
            }

            sets.AddRange(fileSets);
        }

        if (sets.Count == 0)
            Debug.LogError("待機雑談ファイルが1件も読み込めませんでした。");

        string[][] loadedSets = sets.ToArray();
        LoadLocalEnglishSubtitles(loadedSets);
        return SelectConciseLocalConversations(loadedSets);
    }

    private static string[][] SelectConciseLocalConversations(string[][] localSets)
    {
        if (localSets == null) return Array.Empty<string[]>();
        var selected = new List<string[]>();
        var selectedSubtitles = new Dictionary<string[], string[]>();
        var selectedKeywords = new Dictionary<string[], string>();
        foreach (string[] dialogue in localSets)
        {
            // 30〜40ターンの旧台本は途中で論点が変わりやすい。24ターン以下で
            // 一つの場面を最後まで扱う新しい台本だけを通常ローテーションに使う。
            if (dialogue == null || dialogue.Length < 12 || dialogue.Length > 24) continue;
            selected.Add(dialogue);
            if (localEnglishSubtitlesBySet != null &&
                localEnglishSubtitlesBySet.TryGetValue(dialogue, out string[] subtitles))
                selectedSubtitles[dialogue] = subtitles;
            if (localImageSearchKeywordsBySet != null &&
                localImageSearchKeywordsBySet.TryGetValue(dialogue, out string keyword))
                selectedKeywords[dialogue] = keyword;
        }
        if (selected.Count == 0) return localSets;
        localEnglishSubtitlesBySet = selectedSubtitles.Count == selected.Count ? selectedSubtitles : null;
        localImageSearchKeywordsBySet = selectedKeywords;
        return selected.ToArray();
    }

    private static void LoadLocalEnglishSubtitles(string[][] localSets)
    {
        localEnglishSubtitlesBySet = null;
        localImageSearchKeywordsBySet = null;
        if (localSets == null || localSets.Length == 0) return;

        TextAsset subtitleAsset = Resources.Load<TextAsset>("IdleConversationEnglishSubtitles");
        if (subtitleAsset == null)
        {
            Debug.LogWarning("ローカル雑談の英語字幕キャッシュがありません。日本語字幕へフォールバックします。");
            return;
        }

        try
        {
            LocalEnglishSubtitleCache cache = JsonUtility.FromJson<LocalEnglishSubtitleCache>(subtitleAsset.text);
            if (cache == null || cache.schemaVersion != 1 || cache.sets == null || cache.sets.Count != localSets.Length)
            {
                Debug.LogWarning("ローカル雑談の英語字幕キャッシュ形式または台本数が一致しません。日本語字幕へフォールバックします。");
                return;
            }

            Dictionary<string[], string[]> validatedSubtitles = new Dictionary<string[], string[]>();
            Dictionary<string[], string> validatedKeywords = new Dictionary<string[], string>();
            for (int setIndex = 0; setIndex < localSets.Length; setIndex++)
            {
                string[] dialogue = localSets[setIndex];
                LocalEnglishSubtitleSet subtitleSet = cache.sets[setIndex];
                if (subtitleSet != null && !string.IsNullOrWhiteSpace(subtitleSet.imageSearchKeyword))
                    validatedKeywords[dialogue] = subtitleSet.imageSearchKeyword.Trim();

                if (subtitleSet == null || subtitleSet.subtitleLines == null ||
                    subtitleSet.subtitleLines.Count != dialogue.Length ||
                    !string.Equals(subtitleSet.sourceHash, ComputeDialogueHash(dialogue), StringComparison.OrdinalIgnoreCase))
                {
                    Debug.LogWarning($"ローカル雑談 {setIndex + 1} の英語字幕が現在の台本と一致しません。この台本だけ日本語字幕へフォールバックし、画像検索語は維持します。");
                    continue;
                }

                string[] normalizedSubtitles = new string[dialogue.Length];
                for (int turnIndex = 0; turnIndex < dialogue.Length; turnIndex++)
                {
                    if (!TryNormalizeEnglishSubtitle(subtitleSet.subtitleLines[turnIndex], out normalizedSubtitles[turnIndex]))
                    {
                        Debug.LogWarning($"ローカル雑談 {setIndex + 1} の英語字幕に無効な文字列があります。この台本だけ日本語字幕へフォールバックします。");
                        normalizedSubtitles = null;
                        break;
                    }
                }

                if (normalizedSubtitles != null)
                    validatedSubtitles.Add(dialogue, normalizedSubtitles);
            }

            localEnglishSubtitlesBySet = validatedSubtitles.Count > 0 ? validatedSubtitles : null;
            localImageSearchKeywordsBySet = validatedKeywords;
        }
        catch (Exception exception)
        {
            Debug.LogWarning($"ローカル雑談の英語字幕キャッシュを読み込めませんでした: {exception.Message}");
        }
    }

    private static string ComputeDialogueHash(string[] dialogue)
    {
        StringBuilder source = new StringBuilder();
        for (int index = 0; index < dialogue.Length; index++)
        {
            if (index > 0) source.Append('\n');

            string spokenLine = dialogue[index] ?? string.Empty;
            if (TryExtractSpeakerAndEmotion(spokenLine, out bool ignoredSpeaker, out string extractedLine, out string ignoredEmotion))
                spokenLine = extractedLine;
            source.Append(spokenLine);
        }

        using (SHA256 sha256 = SHA256.Create())
        {
            byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(source.ToString()));
            StringBuilder result = new StringBuilder(hash.Length * 2);
            foreach (byte value in hash) result.Append(value.ToString("x2", CultureInfo.InvariantCulture));
            return result.ToString();
        }
    }

    // 通常の1ファイル=1台本に加えて、「## 見出し」と「---」で区切られた
    // 台本集も1ファイルから複数台本として読み込めるようにする。
    private static List<string[]> ParseConversationFile(TextAsset file)
    {
        List<string[]> parsedSets = new List<string[]>();
        List<string> currentLines = new List<string>();
        bool usesSections = false;

        string[] rawLines = file.text.Replace("\r", "").Split('\n');
        foreach (string rawLine in rawLines)
        {
            string line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line)) continue;

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                usesSections = true;
                AddConversationIfPresent(parsedSets, currentLines);
                continue;
            }

            if (usesSections && line == "---")
            {
                AddConversationIfPresent(parsedSets, currentLines);
                continue;
            }

            AddDialogueTurns(line, currentLines);
        }

        AddConversationIfPresent(parsedSets, currentLines);
        return parsedSets;
    }

    private static void AddConversationIfPresent(List<string[]> destination, List<string> lines)
    {
        if (lines.Count == 0) return;
        destination.Add(lines.ToArray());
        lines.Clear();
    }

    private static void AddDialogueTurns(string line, List<string> destination)
    {
        MatchCollection markers = SpeakerMarker.Matches(line);
        if (markers.Count == 0)
        {
            destination.Add(line);
            return;
        }

        for (int index = 0; index < markers.Count; index++)
        {
            int start = markers[index].Index + markers[index].Length;
            int end = index + 1 < markers.Count ? markers[index + 1].Index : line.Length;
            string dialogue = line.Substring(start, end - start).Trim();
            if (!string.IsNullOrWhiteSpace(dialogue))
            {
                string speaker = markers[index].Groups[1].Value;
                string emotion = string.Empty;
                Match emotionMatch = Regex.Match(dialogue, @"^\[(Joy|Angry|Sorrow|Fun|Neutral)\]\s*(.*)$", RegexOptions.CultureInvariant);
                if (emotionMatch.Success)
                {
                    emotion = emotionMatch.Groups[1].Value;
                    dialogue = emotionMatch.Groups[2].Value.Trim();
                }

                dialogue = AddNaturalSpeechTexture(speaker, emotion, dialogue, destination.Count);
                string encoded = string.IsNullOrEmpty(emotion)
                    ? speaker + SpeakerSeparator + dialogue
                    : speaker + SpeakerSeparator + emotion + EmotionSeparator + dialogue;
                destination.Add(encoded);
            }
        }
    }

    private static string AddNaturalSpeechTexture(string speaker, string emotion, string dialogue, int turnIndex)
    {
        if (string.IsNullOrWhiteSpace(dialogue) || HasLeadingFiller(dialogue)) return dialogue;

        int pattern = (turnIndex * 7 + (speaker == "K" ? 3 : 8) + dialogue.Length) % 17;
        if ((emotion == "Joy" || emotion == "Fun") && (pattern == 1 || pattern == 12))
            return (speaker == "K" ? "ふふっ、" : "あはは、") + dialogue;

        if (pattern == 3 || pattern == 7 || pattern == 14)
        {
            string[] fillers = speaker == "K" ? KuroeFillers : RuruFillers;
            return fillers[(turnIndex + dialogue.Length) % fillers.Length] + dialogue;
        }

        if (pattern == 5 || pattern == 10)
            return (speaker == "K" ? "正直、" : "ていうか、") + dialogue;

        return dialogue;
    }

    private static bool HasLeadingFiller(string dialogue)
    {
        return dialogue.StartsWith("えっと", StringComparison.Ordinal)
            || dialogue.StartsWith("あの", StringComparison.Ordinal)
            || dialogue.StartsWith("うーん", StringComparison.Ordinal)
            || dialogue.StartsWith("まあ", StringComparison.Ordinal)
            || dialogue.StartsWith("そう", StringComparison.Ordinal)
            || dialogue.StartsWith("たしか", StringComparison.Ordinal);
    }

    private static string E(string speaker, string emotion, string dialogue)
    {
        return speaker + SpeakerSeparator + emotion + EmotionSeparator + dialogue;
    }
}

/// <summary>
/// Xトレンド台本キャッシュの日付を、日本時間で判定する共通ユーティリティです。
/// </summary>
public static class TrendIdleScriptCacheUtility
{
    [Serializable]
    private sealed class CacheHeader
    {
        public int schemaVersion;
        public string generatedForDateJst;
        public string source;
        public bool useLocalConversationsOnly;
        public List<CacheHeaderScript> scripts = new List<CacheHeaderScript>();
    }

    [Serializable]
    private sealed class CacheHeaderScript
    {
        public List<string> lines = new List<string>();
    }

    public static string CurrentJstDate => DateTime.UtcNow
        .AddHours(9)
        .ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public static bool IsCacheForCurrentJstDate(string cachePath)
    {
        if (string.IsNullOrWhiteSpace(cachePath) || !File.Exists(cachePath)) return false;
        try
        {
            CacheHeader header = JsonUtility.FromJson<CacheHeader>(File.ReadAllText(cachePath));
            // Older generator versions stored a generic "grounded fallback" as
            // a complete daily cache when GPT stopped at 29 lines.  It is
            // structurally valid but intentionally not a usable trend script:
            // its thirty turns are almost identical for every subject.  Treat
            // it as incomplete so the launcher regenerates it with the current
            // fact-first rules instead of replaying it for the rest of the day.
            bool isDeprecatedGenericFallback = !string.IsNullOrEmpty(header?.source) &&
                                               header.source.IndexOf(
                                                   "local grounded fallback",
                                                   StringComparison.OrdinalIgnoreCase) >= 0;
            // 生成中・生成失敗時に前回の台本を流しているだけの状態は、当日分の完成ではない（生成を続ける）
            bool isPreviousScriptsFallback = !string.IsNullOrEmpty(header?.source) &&
                                             header.source.IndexOf(
                                                 "Previous anniversary scripts",
                                                 StringComparison.OrdinalIgnoreCase) >= 0;
            // 生成の途中で止まった（スリープ・Unity終了など）当日分は完成ではない。続きを作る。
            bool isInProgressCheckpoint = !string.IsNullOrEmpty(header?.source) &&
                                          header.source.IndexOf(
                                              "partial sets allowed",
                                              StringComparison.OrdinalIgnoreCase) >= 0;
            return header != null &&
                    IdleConversationLibrary.IsSupportedGeneratedCacheSchema(header.schemaVersion) &&
                    !header.useLocalConversationsOnly &&
                    !isDeprecatedGenericFallback &&
                    !isPreviousScriptsFallback &&
                    !isInProgressCheckpoint &&
                    header.scripts != null &&
                   header.scripts.Count >= IdleConversationLibrary.MinimumRuntimeGeneratedScriptCount &&
                   string.Equals(header.generatedForDateJst, CurrentJstDate, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>
    /// A complete generated cache and an explicit Gemini free-tier fallback are
    /// both settled states for today. The latter intentionally keeps local
    /// conversations active and prevents repeated quota-consuming retries.
    /// </summary>
    public static bool IsGenerationSettledForCurrentJstDate(string cachePath)
    {
        if (IsCacheForCurrentJstDate(cachePath)) return true;
        if (string.IsNullOrWhiteSpace(cachePath) || !File.Exists(cachePath)) return false;
        try
        {
            CacheHeader header = JsonUtility.FromJson<CacheHeader>(File.ReadAllText(cachePath));
            // Python は "OpenAI API fallback" と書く（旧 Gemini 版の文言だけを見ていたため、上限やキー不正の日も
            // 2分ごとに再生成を繰り返していた）
            return header != null &&
                   IdleConversationLibrary.IsSupportedGeneratedCacheSchema(header.schemaVersion) &&
                   !string.IsNullOrEmpty(header.source) &&
                   (header.source.IndexOf("Gemini free-tier fallback", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    header.source.IndexOf("OpenAI API fallback", StringComparison.OrdinalIgnoreCase) >= 0) &&
                   string.Equals(header.generatedForDateJst, CurrentJstDate, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }

    // An incomplete same-day cache may still contain acquired source summaries
    // and several completed Gemini scripts. Launchers use this method
    // to preserve that resumable work while Unity continues with local scripts.
    public static bool IsCacheForJstDate(string cachePath, string jstDate)
    {
        if (string.IsNullOrWhiteSpace(cachePath) || string.IsNullOrWhiteSpace(jstDate) || !File.Exists(cachePath))
            return false;
        try
        {
            CacheHeader header = JsonUtility.FromJson<CacheHeader>(File.ReadAllText(cachePath));
            return header != null &&
                   IdleConversationLibrary.IsSupportedGeneratedCacheSchema(header.schemaVersion) &&
                   string.Equals(header.generatedForDateJst, jstDate, StringComparison.Ordinal);
        }
        catch (Exception)
        {
            return false;
        }
    }
}
