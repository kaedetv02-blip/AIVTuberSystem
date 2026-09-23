using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Chat Completions の Server-Sent Events をフレームごとに取り出すための DownloadHandler。
/// HTTPの受信中でも delta を公開するため、Irodori-TTSへの文単位の先行合成に使えます。
/// </summary>
public sealed class OpenAIChatCompletionsSseHandler : DownloadHandlerScript
{
    [Serializable]
    private sealed class StreamEnvelope
    {
        public List<StreamChoice> choices;
        public OpenAIUsage usage;
    }

    [Serializable]
    private sealed class StreamChoice
    {
        public StreamDelta delta;
        public string finish_reason;
    }

    [Serializable]
    private sealed class StreamDelta
    {
        public string content;
    }

    private readonly Decoder decoder = new UTF8Encoding(false).GetDecoder();
    private readonly StringBuilder pendingText = new StringBuilder();
    private readonly StringBuilder nonEventResponse = new StringBuilder();
    private readonly Queue<string> deltas = new Queue<string>();

    public bool ReceivedDone { get; private set; }
    public OpenAIUsage Usage { get; private set; }
    public string NonEventResponse => nonEventResponse.ToString();

    public OpenAIChatCompletionsSseHandler() : base(new byte[8192])
    {
    }

    protected override bool ReceiveData(byte[] data, int dataLength)
    {
        if (data == null || dataLength <= 0) return true;

        int characterCount = decoder.GetCharCount(data, 0, dataLength, false);
        if (characterCount <= 0) return true;

        char[] characters = new char[characterCount];
        int decodedCount = decoder.GetChars(data, 0, dataLength, characters, 0, false);
        pendingText.Append(characters, 0, decodedCount);
        DrainCompleteLines();
        return true;
    }

    public bool TryDequeueDelta(out string delta)
    {
        if (deltas.Count > 0)
        {
            delta = deltas.Dequeue();
            return true;
        }

        delta = string.Empty;
        return false;
    }

    public void Finish()
    {
        if (pendingText.Length > 0)
        {
            ProcessLine(pendingText.ToString());
            pendingText.Length = 0;
        }
    }

    private void DrainCompleteLines()
    {
        while (true)
        {
            int lineEnd = IndexOfNewline(pendingText);
            if (lineEnd < 0) return;

            string line = pendingText.ToString(0, lineEnd);
            pendingText.Remove(0, lineEnd + 1);
            ProcessLine(line);
        }
    }

    private void ProcessLine(string line)
    {
        if (string.IsNullOrEmpty(line)) return;
        line = line.TrimEnd('\r');
        if (!line.StartsWith("data:", StringComparison.Ordinal))
        {
            nonEventResponse.Append(line);
            return;
        }

        string payload = line.Substring(5).TrimStart();
        if (string.Equals(payload, "[DONE]", StringComparison.Ordinal))
        {
            ReceivedDone = true;
            return;
        }

        try
        {
            StreamEnvelope envelope = JsonUtility.FromJson<StreamEnvelope>(payload);
            if (envelope?.usage != null) Usage = envelope.usage;
            if (envelope == null || envelope.choices == null) return;
            for (int index = 0; index < envelope.choices.Count; index++)
            {
                string content = envelope.choices[index] != null && envelope.choices[index].delta != null
                    ? envelope.choices[index].delta.content
                    : null;
                if (!string.IsNullOrEmpty(content)) deltas.Enqueue(content);
            }
        }
        catch (Exception)
        {
            // 途中で切れた行は次のチャンクまで保留できない形式なので、
            // 通常のリトライ判定で扱えるよう本文を残しておく。
            nonEventResponse.Append(payload);
        }
    }

    private static int IndexOfNewline(StringBuilder builder)
    {
        for (int index = 0; index < builder.Length; index++)
        {
            if (builder[index] == '\n') return index;
        }
        return -1;
    }
}
