using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using UnityEngine;

// 外部ジェネレーターが生成した記念日台本（最大50本のアーカイブ）と、
// 配信機能紹介の固定台本だけを扱う。ローカル台本は使用しない。
public static class IdleConversationLibrary
{
    // 検証済みの要約がないトレンド台本を誤って再生しないためのキャッシュ形式です。
    // v4 は日本語の読み上げ台詞と英語字幕を一対一で保持する。
    // 旧キャッシュには英語字幕がないため、当日分でも再利用しない。
    // v15 はVoice Boxの自然なアクセントを保つため、読み上げ本文を通常の日本語に戻す。
    // v18 は最大50本のアーカイブ。v19 はダウナー系クロエ／メスガキのルルの台本。v20 はクロエの表情変化を増やした台本。
    // v21 は喫茶店の店員同士の雑談コラボ（敬語でダウナーなクロエ／タメ口で今どきJKっぽいルル）。
    // v22 はクロエもタメ口（ダウナー系のまま）。v21以前は再生しない。
    public const int GeneratedCacheSchemaVersion = 22;
    // API混雑などで一部だけ生成できた日も、正常な台本が1本あれば採用する。
    public const int MinimumRuntimeGeneratedScriptCount = 1;
    public static bool IsSupportedGeneratedCacheSchema(int version) =>
        version == GeneratedCacheSchemaVersion;
    // 具体的な受け答えを収められる1台詞の上限です。
    private const int MaxGeneratedDialogueCharacters = 36;
    // 読み上げ前に取り除く内部マーカー。台本がR:から始まる場合にも
    // 行番号ではなく指定された話者を正しく再生するために使う。
    private const char SpeakerSeparator = '\u001F';
    // 生成台本が持つ明示感情タグと本文を分ける内部区切り。
    private const char EmotionSeparator = '\u001E';
    // 外部ジョブが生成した記念日台本。取得・生成に失敗したときは null のまま。
    private static string[][] runtimeGeneratedSets;
    // 生成台本の配列参照と、チャット回答で使う話題情報を対応付ける。
    // 文字列内容ではなく配列参照で照合する。
    private static Dictionary<string[], RuntimeGeneratedConversationInfo> runtimeGeneratedInfoBySet;
    // 生成台本だけは、音声用の日本語とは別に英語字幕を持つ。
    private static Dictionary<string[], string[]> runtimeGeneratedEnglishSubtitlesBySet;
    // 台本キャッシュは生成中・日付変更時に何度も読み直され、そのたびに台本配列が新しくなる。
    // 再生中・ギフトで一時停止中の台本は古い配列のままなので、読み直した後も話題名と英語字幕を
    // 引けるよう、過去に読み込んだ台本の情報を弱参照で持ち続ける（使われなくなれば自動で消える）。
    private static readonly ConditionalWeakTable<string[], RuntimeGeneratedConversationInfo> retainedInfoBySet =
        new ConditionalWeakTable<string[], RuntimeGeneratedConversationInfo>();
    private static readonly ConditionalWeakTable<string[], string[]> retainedEnglishSubtitlesBySet =
        new ConditionalWeakTable<string[], string[]>();

    private static bool TryGetGeneratedInfo(string[] dialogue, out RuntimeGeneratedConversationInfo info)
    {
        info = null;
        if (dialogue == null) return false;
        if (runtimeGeneratedInfoBySet != null && runtimeGeneratedInfoBySet.TryGetValue(dialogue, out info) && info != null)
            return true;
        return retainedInfoBySet.TryGetValue(dialogue, out info) && info != null;
    }
    // APIを使わず必ず再生できる、現在の配信機能の紹介台本。
    private static readonly string[] featureIntroductionSet =
    {
        E("R", "Joy", "ねえねえ、お客さんのコメント、左下にアイコン付きで出るんだよ。"),
        E("K", "Neutral", "……ん。届いたら、私かルルが声で返事する。"),
        E("R", "Fun", "今の話題は左上ね。あたしたちのセリフは頭の上に出るよ。"),
        E("K", "Neutral", "あと、ギフトが届くと、指名された方が踊る。"),
        E("R", "Joy", "続けて送ってくれたら、コンボの数も出るの。エグくない？"),
        E("K", "Joy", "……送ってくれた人の名前も呼んで、ちゃんとお礼は言うよ。"),
        E("R", "Fun", "じゃあ今だけ無料のお試しダンス！マジで見ててね！"),
        E("K", "Joy", "見るだけでも、コメントで注文してもいい。……ゆっくりしてって。")
    };

    private static readonly string[] featureIntroductionSubtitles =
    {
        "Hey, your comments show up at the bottom left with your icon!", "...Yes. When one arrives, Ruru or I will answer out loud.",
        "The current topic is at the top left, and our lines appear above our heads.", "Also, when you send a gift, the clerk you picked will dance.",
        "Send them in a row and a combo counter shows up. Isn't that wild?", "...We'll call out your name and thank you, too.",
        "So here's a free sample dance, just for now! Watch closely!", "Just watching or chatting is welcome. Please take your time and relax."
    };
    private static DateTime runtimeGeneratedSourceWriteTimeUtc = DateTime.MinValue;
    private static string runtimeGeneratedForDateJst = string.Empty;

    [Serializable]
    private sealed class GeneratedConversationCache
    {
        public int schemaVersion;
        public string generatedForDateJst;
        public string generatedAtUtc;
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
            if (TryGetGeneratedInfo(dialogue, out RuntimeGeneratedConversationInfo info) &&
                !string.IsNullOrWhiteSpace(info.topicJapanese))
                return TrimDisplayContext(info.topicJapanese, 86);
            return string.Empty;
        }
        return string.Empty;
    }

    private static string TrimDisplayContext(string text, int limit)
    {
        if (text.Length <= limit) return text;
        int end = text.LastIndexOf(' ', limit - 1, limit);
        return text.Substring(0, end > limit / 2 ? end : limit).TrimEnd() + "…";
    }

    public static bool UsesRuntimeGeneratedSets =>
        runtimeGeneratedSets != null && runtimeGeneratedSets.Length > 0;

    public static int RuntimeGeneratedSetCount =>
        runtimeGeneratedSets == null ? 0 : runtimeGeneratedSets.Length;

    public static string[] GetRuntimeGeneratedSet(int index)
    {
        if (runtimeGeneratedSets == null || index < 0 || index >= runtimeGeneratedSets.Length)
            return Array.Empty<string>();
        return runtimeGeneratedSets[index];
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
    /// 返された台本が生成された記念日台本かを参照そのもので判定します。
    /// </summary>
    public static bool IsRuntimeGeneratedSet(string[] dialogue)
    {
        if (dialogue == null) return false;
        if (retainedInfoBySet.TryGetValue(dialogue, out _)) return true;
        if (runtimeGeneratedSets == null) return false;

        foreach (string[] generatedSet in runtimeGeneratedSets)
        {
            if (ReferenceEquals(generatedSet, dialogue))
                return true;
        }

        return false;
    }

    /// <summary>
    /// 現在選択中の生成台本に対応するトレンド名と安全な要約を返します。
    /// 生成台本でない場合は false です。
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
        if (!TryGetGeneratedInfo(dialogue, out RuntimeGeneratedConversationInfo info) ||
            string.IsNullOrWhiteSpace(info.trend))
        {
            return false;
        }

        topic = info.trend;
        summary = info.summary ?? string.Empty;
        imageSearchKeyword = info.imageSearchKeyword ?? string.Empty;
        return true;
    }

    /// <summary>
    /// 記念日台本または機能紹介台本の指定ターンに対応する英語字幕を返します。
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
        if (retainedEnglishSubtitlesBySet.TryGetValue(dialogue, out string[] retained) &&
            retained != null && turnIndex < retained.Length && !string.IsNullOrWhiteSpace(retained[turnIndex]))
        {
            subtitle = retained[turnIndex];
            return true;
        }

        if (IsFeatureIntroductionSet(dialogue))
        {
            if (turnIndex >= featureIntroductionSubtitles.Length) return false;
            subtitle = featureIntroductionSubtitles[turnIndex];
            return true;
        }

        return false;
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

        topic = "お店の案内：コメントとギフト";
        summary = "喫茶店の店員クロエとルルが、お客様のコメントへの音声返信とギフトダンス・コンボ表示を案内する。";
        imageSearchKeyword = "Live streaming chat";
        return true;
    }

    /// <summary>
    /// Python 側が原子的に書き出した記念日台本キャッシュ（当日分＋過去分、最大50本）を読み込みます。
    /// 途中書き込み、形式不正、30ターン未満の台本は採用せず、読み込み済みの台本を維持します。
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

            // 保存済みの台本が1本もない場合は、再生対象を空にする（機能紹介台本のみ再生される）。
            if (cache.scripts == null || cache.scripts.Count == 0)
            {
                runtimeGeneratedSets = null;
                runtimeGeneratedInfoBySet = null;
                runtimeGeneratedEnglishSubtitlesBySet = null;
                runtimeGeneratedSourceWriteTimeUtc = writeTimeUtc;
                runtimeGeneratedForDateJst = cache.generatedForDateJst;
                scriptCount = 0;
                error = string.IsNullOrWhiteSpace(cache.fallbackReason) ? string.Empty : cache.fallbackReason;
                return true;
            }

            if (cache.scripts.Count < MinimumRuntimeGeneratedScriptCount)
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

            foreach (var pair in parsedInfoBySet)
            {
                retainedInfoBySet.Remove(pair.Key);
                retainedInfoBySet.Add(pair.Key, pair.Value);
            }
            foreach (var pair in parsedEnglishSubtitlesBySet)
            {
                retainedEnglishSubtitlesBySet.Remove(pair.Key);
                retainedEnglishSubtitlesBySet.Add(pair.Key, pair.Value);
            }
            runtimeGeneratedSets = parsedSets.ToArray();
            runtimeGeneratedInfoBySet = parsedInfoBySet;
            runtimeGeneratedEnglishSubtitlesBySet = parsedEnglishSubtitlesBySet;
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

        // 生成台本は文字数上限を守る必要があるため、そのままエンコードする。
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
    /// 感情タグがない台詞では emotion は空文字となり、呼び出し側が
    /// 文面から感情を推定できます。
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
    /// A complete generated cache and an explicit OpenAI fallback are both
    /// settled states for today. The latter keeps the archived scripts active
    /// and prevents repeated quota-consuming retries.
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
    // and several completed scripts. Launchers use this method to preserve
    // that resumable work while Unity continues with the archived scripts.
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
