using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// TikTok の視聴者アイコンを読み込む（チャット欄・コンボ表示で共通）。
/// Unity は webp / heic を読めないため、読めなかったときは同じ画像の jpeg 版を試す。
/// 一度読めた画像は URL ごとに覚えておく。
/// </summary>
public static class ViewerAvatarLoader
{
    private static readonly Dictionary<string, Sprite> cache = new Dictionary<string, Sprite>();
    private static readonly HashSet<string> failed = new HashSet<string>();
    private static int warningsLogged;

    public static bool TryGetCached(string url, out Sprite sprite)
    {
        sprite = null;
        return !string.IsNullOrWhiteSpace(url) && cache.TryGetValue(url, out sprite) && sprite != null;
    }

    public static IEnumerator Load(string url, Action<Sprite> completed)
    {
        if (string.IsNullOrWhiteSpace(url)) yield break;
        if (TryGetCached(url, out Sprite cached)) { completed?.Invoke(cached); yield break; }
        if (failed.Contains(url)) yield break;

        Sprite sprite = null;
        string lastError = "";
        foreach (string candidate in Candidates(url))
        {
            using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(candidate))
            {
                request.timeout = 8;
                yield return request.SendWebRequest();
                if (request.result != UnityWebRequest.Result.Success)
                {
                    lastError = $"{request.result} {request.responseCode} {request.error}";
                    continue;
                }
                Texture2D texture = DownloadHandlerTexture.GetContent(request);
                // 読めない形式は 8x8 の仮画像になることがあるので、それも失敗として扱う。
                if (texture == null || (texture.width <= 8 && texture.height <= 8))
                {
                    lastError = "画像を読めない形式でした";
                    continue;
                }
                sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), Vector2.one * 0.5f, 100f);
                break;
            }
        }

        if (sprite == null)
        {
            failed.Add(url);
            if (warningsLogged < 3)
            {
                warningsLogged++;
                string host = "";
                try { host = new Uri(url).Host; } catch (UriFormatException) { host = "不正なURL"; }
                Debug.LogWarning($"[視聴者アイコン] 読み込めませんでした（{host}）: {lastError}");
            }
            yield break;
        }
        cache[url] = sprite;
        completed?.Invoke(sprite);
    }

    private static IEnumerable<string> Candidates(string url)
    {
        yield return url;
        string head = url, query = "";
        int q = url.IndexOf('?');
        if (q >= 0) { head = url.Substring(0, q); query = url.Substring(q); }
        foreach (string ext in new[] { ".webp", ".heic", ".avif" })
        {
            if (head.EndsWith(ext, StringComparison.OrdinalIgnoreCase))
            {
                yield return head.Substring(0, head.Length - ext.Length) + ".jpeg" + query;
                yield break;
            }
        }
    }
}
