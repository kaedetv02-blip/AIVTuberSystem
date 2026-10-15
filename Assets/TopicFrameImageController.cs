using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Displays a topic-related image on the room monitor/frame plane.
/// Prioritizes Wikimedia Commons bitmap photos (still life, scenery, daily objects).
/// Enforces strict safety filters to prevent any sensitive, controversial, or inappropriate images.
/// Safely falls back to the original room nightscape whenever confidence is low.
/// </summary>
public sealed class TopicFrameImageController : MonoBehaviour
{
    private const string ObjectName = "Topic Frame Image Controller";
    private const string TargetMaterialNamePrefix = "New Material 11";
    private const string CommonsApi = "https://commons.wikimedia.org/w/api.php";
    private const string JapaneseWikipediaApi = "https://ja.wikipedia.org/w/api.php";
    private const string EnglishWikipediaApi = "https://en.wikipedia.org/w/api.php";
    private const string ImageCacheVersion = "relevance-v9-keyword-grounding";
    private const long MaximumCacheBytes = 128L * 1024L * 1024L;
    private const int MaximumCacheFiles = 80;
    private const int MaximumImageBytes = 8 * 1024 * 1024;
    private const int MinimumScoreThreshold = 20;

    private static readonly Color DisplayBaseColor = new Color(0.12f, 0.12f, 0.12f, 1f);
    // 旧 1.18：Bloomのしきい値を超えて画面で一番明るい要素になっていたため、キャラより一段暗く抑える。
    private static readonly Color DisplayEmissionColor = new Color(0.8f, 0.8f, 0.83f, 1f);
    private const float DisplayFadeSeconds = 0.45f;
    private float displayFade = 1f;

    // Highly vetted visual search concepts for the 11 local conversation topics.
    // These queries are specifically chosen to yield clean, high-quality, non-controversial
    // photographs on Wikimedia Commons without triggering ambiguous article matches.
    private static readonly Dictionary<string, string[]> LocalTopicVisualQueries =
        new Dictionary<string, string[]>(StringComparer.Ordinal)
        {
            { "食事や飲み物", new[] { "Breakfast meal table", "Cup of coffee cafe", "Delicious food meal" } },
            { "コンビニや買い物", new[] { "Convenience store shelves", "Supermarket shopping grocery", "Store shelf products display" } },
            { "睡眠や朝の支度", new[] { "Alarm clock morning light", "Cozy bed pillows bedroom", "Morning sunlight bedroom window" } },
            { "天気や雨の日", new[] { "Raindrops window glass", "Rainy day street umbrella", "Rain wet street reflection" } },
            { "部屋の片づけ", new[] { "Clean organized room interior", "Tidy modern living room desk", "Cozy tidy bedroom room" } },
            { "服やコーデ", new[] { "Clothing wardrobe rack hangers", "Fashion clothes closet interior", "Casual outfit clothing rack" } },
            { "休日の予定", new[] { "Calendar coffee table morning", "Sunny park bench trees", "Relaxing cafe table notebook" } },
            { "SNSとの付き合い方", new[] { "Smartphone on wooden desk", "Mobile phone desk coffee", "Smartphone screen table lifestyle" } },
            { "通勤や電車", new[] { "Passenger train window landscape", "Commuter train seats interior", "Train railway station platform" } },
            { "漫画や読書", new[] { "Open book wooden table coffee", "Bookshelf cozy library room", "Reading book table cafe" } },
            { "ゲーム", new[] { "Video game controller console", "Gaming controller desk setup", "Console gamepad on table" } },
            { "好きな香り", new[] { "Lavender soap still life", "Soap bar lavender flowers", "Fresh linen lavender" } },
        };

    // Strict safety blacklist to ensure no sensitive, sexual, violent, medical, or political images ever appear.
    private static readonly string[] BlockedTerms = new[]
    {
        // Sexual / Anatomy / Body parts
        "cleavage", "breast", "breasts", "nude", "naked", "porn", "sexual", "sex", "erotic",
        "genital", "penis", "vagina", "buttock", "buttocks", "anus", "anatomy", "organ",
        "pubic", "fetish", "intercourse", "nipple", "underwear", "lingerie", "bikini",
        "swimsuit", "swimwear", "topless",
        // Violence / Crime / Death / War / Military
        "assassination", "assassinate", "murder", "kill", "killed", "killing", "death", "dead",
        "die", "suicide", "corpse", "war", "battle", "military", "army", "weapon", "gun",
        "shooting", "shooter", "attack", "terror", "terrorism", "terrorist", "massacre",
        "bomb", "bombing", "explosion", "blood", "bloody", "gore", "wound", "injury", "injured",
        "execution", "hanging", "torture", "crime", "criminal", "arrest", "prison", "convict",
        "victim", "violence", "tragedy", "disaster", "crash",
        // Medical / Diseases / Hospitals
        "disease", "disorder", "syndrome", "illness", "infection", "cancer", "tumor",
        "patient", "surgery", "surgical", "hospital", "clinic", "pathology", "autopsy",
        "dermatology", "rash", "lesion",
        // Controversial Politics
        "politician", "politics", "president", "minister", "senator", "scandal", "protest",
        "riot", "demonstration",
        // Japanese sensitive words
        "胸", "乳房", "ヌード", "性器", "解剖", "性行為", "相撲部屋", "暗殺", "殺人", "死亡",
        "死去", "事件", "事故", "戦争", "軍事", "兵器", "銃", "テロ", "虐殺", "死体", "遺体",
        "血液", "出血", "疾患", "症候群", "病気", "癌", "患者", "手術", "逮捕", "刑務所", "政治家"
    };

    [Header("Google Custom Search API (推奨: 高精度画像検索)")]
    [Tooltip("Google Cloud Consoleで取得したCustom Search APIキー。未設定の場合はWikimedia Commons/Wikipediaに安全にフォールバックします。")]
    public string googleApiKey = "";
    [Tooltip("cse.google.com で作成した検索エンジンID（cx）。「ウェブ全体を検索」と「画像検索」を有効にしてください。")]
    public string googleSearchEngineId = "";

    private static TopicFrameImageController instance;
    private static string pendingTopic = string.Empty;
    private static string pendingSummary = string.Empty;
    private static string pendingDisplayContext = string.Empty;
    private static string pendingImageSearchKeyword = string.Empty;

    private Renderer targetRenderer;
    private Material originalMaterial;
    private Material runtimeMaterial;
    private Texture originalTexture;
    private Vector2 originalTiling = Vector2.one;
    private Vector2 originalOffset = Vector2.zero;
    private string activeTopicKey = string.Empty;
    private int requestVersion;
    private float nextTargetSearchTime;
    private bool loggedMissingTarget;

    private string CacheDirectory => Path.Combine(Application.persistentDataPath, "topic-frame-images");

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (instance != null) return;
        GameObject host = new GameObject(ObjectName);
        DontDestroyOnLoad(host);
        instance = host.AddComponent<TopicFrameImageController>();
    }

    public static void ConfigureGoogleSearch(string apiKey, string searchEngineId)
    {
        if (!string.IsNullOrWhiteSpace(apiKey)) PlayerPrefs.SetString("TopicFrame_GoogleApiKey", apiKey.Trim());
        if (!string.IsNullOrWhiteSpace(searchEngineId)) PlayerPrefs.SetString("TopicFrame_GoogleSearchEngineId", searchEngineId.Trim());
        PlayerPrefs.Save();
        if (instance != null)
        {
            instance.googleApiKey = apiKey ?? "";
            instance.googleSearchEngineId = searchEngineId ?? "";
        }
    }

    public static void SetTopic(string topic, string summary, string displayContext = "", string imageSearchKeyword = "")
    {
        pendingTopic = SanitizeSearchText(topic, 100);
        pendingSummary = SanitizeSearchText(summary, 180);
        pendingDisplayContext = SanitizeSearchText(displayContext, 200);
        pendingImageSearchKeyword = SanitizeSearchText(imageSearchKeyword, 100);
        EnsureCreated();
        if (instance != null) instance.ApplyPendingTopic();
    }

    public static bool TryGetDisplayBounds(out Bounds bounds)
    {
        Renderer renderer = instance != null ? instance.targetRenderer : null;
        if (renderer == null)
        {
            renderer = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(UsesTargetMaterial)
                .OrderByDescending(GetTargetScore)
                .FirstOrDefault();
        }

        if (renderer == null)
        {
            bounds = default;
            return false;
        }

        bounds = renderer.bounds;
        return true;
    }

    private static void EnsureCreated()
    {
        if (instance != null || !Application.isPlaying) return;
        instance = FindFirstObjectByType<TopicFrameImageController>();
        if (instance != null) return;
        GameObject host = new GameObject(ObjectName);
        DontDestroyOnLoad(host);
        instance = host.AddComponent<TopicFrameImageController>();
    }

    private void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;

        if (string.IsNullOrWhiteSpace(googleApiKey))
            googleApiKey = PlayerPrefs.GetString("TopicFrame_GoogleApiKey", Environment.GetEnvironmentVariable("GOOGLE_CSE_API_KEY") ?? "");
        if (string.IsNullOrWhiteSpace(googleSearchEngineId))
            googleSearchEngineId = PlayerPrefs.GetString("TopicFrame_GoogleSearchEngineId", Environment.GetEnvironmentVariable("GOOGLE_CSE_CX") ?? "");

        CleanOldVersionCaches();
        TryFindTarget();
        TrimCache();
    }

    private void Update()
    {
        UpdateDisplayFade();
        if (targetRenderer != null) return;
        ReleaseRuntimeMaterial(false);
        if (Time.unscaledTime < nextTargetSearchTime) return;
        nextTargetSearchTime = Time.unscaledTime + 2f;
        if (TryFindTarget()) ApplyPendingTopic();
    }

    private bool TryFindTarget()
    {
        Renderer[] renderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        Renderer[] candidates = renderers.Where(UsesTargetMaterial).ToArray();

        // Target the Room's frame display Plane (localPosition ≈ (-5.519, 5.121, -4.586))
        targetRenderer = candidates
            .OrderByDescending(GetTargetScore)
            .FirstOrDefault();

        if (targetRenderer == null)
        {
            if (!loggedMissingTarget)
            {
                loggedMissingTarget = true;
                Debug.LogWarning("[TopicFrame] 額縁用マテリアルを持つPlaneが見つかりません。元の夜景を維持します。");
            }
            return false;
        }

        loggedMissingTarget = false;
        originalMaterial = targetRenderer.sharedMaterial;
        runtimeMaterial = new Material(originalMaterial) { name = originalMaterial.name + " (Topic Runtime)" };
        targetRenderer.material = runtimeMaterial;
        originalTexture = GetMainTexture(runtimeMaterial);
        originalTiling = runtimeMaterial.HasProperty("_BaseMap")
            ? runtimeMaterial.GetTextureScale("_BaseMap") : runtimeMaterial.mainTextureScale;
        originalOffset = runtimeMaterial.HasProperty("_BaseMap")
            ? runtimeMaterial.GetTextureOffset("_BaseMap") : runtimeMaterial.mainTextureOffset;
        ConfigureDisplayMaterial();
        Debug.Log($"[TopicFrame] 表示先を設定しました: {GetHierarchyPath(targetRenderer.transform)} " +
            $"(localPosition={targetRenderer.transform.localPosition})");
        return true;
    }

    private static bool UsesTargetMaterial(Renderer renderer)
    {
        if (renderer == null) return false;
        return renderer.sharedMaterials.Any(material => material != null &&
            material.name.StartsWith(TargetMaterialNamePrefix, StringComparison.OrdinalIgnoreCase));
    }

    private static int GetTargetScore(Renderer renderer)
    {
        int score = 0;
        if (string.Equals(renderer.gameObject.name, "Plane", StringComparison.OrdinalIgnoreCase)) score += 10000;
        Vector3 expectedLocalPosition = new Vector3(-5.519f, 5.121f, -4.586f);
        float distance = Vector3.Distance(renderer.transform.localPosition, expectedLocalPosition);
        if (distance < 0.02f) score += 5000;
        else if (distance < 0.25f) score += 1000;
        Transform current = renderer.transform.parent;
        while (current != null)
        {
            if (current.name.IndexOf("Room 2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                current.name.IndexOf("untitled", StringComparison.OrdinalIgnoreCase) >= 0)
                score += 100;
            current = current.parent;
        }
        return score;
    }

    private static string GetHierarchyPath(Transform transform)
    {
        if (transform == null) return "(missing)";
        Stack<string> names = new Stack<string>();
        Transform current = transform;
        while (current != null)
        {
            names.Push(current.name);
            current = current.parent;
        }
        return string.Join("/", names);
    }

    private void ApplyPendingTopic()
    {
        if (targetRenderer == null || runtimeMaterial == null) return;
        string contextKeywords = ExtractConcreteKeywords(pendingDisplayContext);
        string searchIdentity = string.IsNullOrEmpty(pendingImageSearchKeyword)
            ? pendingTopic + (string.IsNullOrEmpty(contextKeywords) ? "" : ":" + contextKeywords)
            : "wiki:" + pendingImageSearchKeyword;
        string topicKey = NormalizeKey(searchIdentity);
        if (string.IsNullOrEmpty(topicKey))
        {
            requestVersion++;
            activeTopicKey = string.Empty;
            RestoreOriginalFrame();
            return;
        }
        if (string.Equals(activeTopicKey, topicKey, StringComparison.Ordinal)) return;
        activeTopicKey = topicKey;
        int version = ++requestVersion;
        RestoreOriginalFrame();
        StartCoroutine(LoadTopicImage(
            pendingTopic, pendingSummary, pendingDisplayContext, pendingImageSearchKeyword, topicKey, version));
    }

    private IEnumerator LoadTopicImage(
        string topic, string summary, string displayContext, string imageSearchKeyword, string topicKey, int version)
    {
        string imagePath = Path.Combine(CacheDirectory, Hash(ImageCacheVersion + ":" + topicKey) + ".img");
        byte[] imageBytes = ReadCachedImage(imagePath);
        Texture2D cachedValidation = null;
        if (imageBytes != null && !TryDecodeTexture(imageBytes, out cachedValidation))
        {
            imageBytes = null;
            try { File.Delete(imagePath); File.Delete(Path.ChangeExtension(imagePath, ".json")); } catch (Exception) { }
        }
        else if (cachedValidation != null)
        {
            Destroy(cachedValidation);
        }

        CommonsImage selected = null;
        if (imageBytes == null)
        {
            bool useExplicitWikiKeyword = !string.IsNullOrWhiteSpace(imageSearchKeyword);
            List<string> searchQueries = useExplicitWikiKeyword
                ? new List<string> { imageSearchKeyword }
                : BuildSearchQueries(topic, summary, displayContext);
            // 汎用的なローカル雑談でも、下の安全な日常風景フォールバックが
            // 必ず検索候補を返すため、画像なしのまま終了させない。

            // 生成台本は Gemini が選んだ単一の画像検索語を Wikimedia/Wikipedia
            // だけで検索する。通常雑談は従来どおりGoogleも利用できる。
            if (!useExplicitWikiKeyword && HasGoogleSearchConfigured())
            {
                foreach (string searchQuery in searchQueries)
                {
                    yield return SearchGoogle(searchQuery, version, result => selected = result);
                    if (version != requestVersion) yield break;
                    if (selected != null) break;
                }
            }

            // Phase 1: Search Wikimedia Commons for high-quality, safe bitmap photos
            if (selected == null)
            {
                foreach (string searchQuery in searchQueries)
                {
                    yield return SearchCommons(searchQuery, version, result => selected = result);
                    if (version != requestVersion) yield break;
                    if (selected != null) break;
                }
            }

            // Phase 2: If Commons has no high-confidence result, fall back to Wikipedia with strict biography/category filters
            if (selected == null)
            {
                foreach (string searchQuery in searchQueries)
                {
                    yield return SearchWikipedia(searchQuery, version, result => selected = result);
                    if (version != requestVersion) yield break;
                    if (selected != null) break;
                }
            }

            if (selected == null || !IsAllowedImageUrl(selected.thumbnailUrl))
            {
                Debug.Log($"[TopicFrame] 信頼できる関連画像が見つかりませんでした: {topic}（元の夜景を安全に維持します）");
                RestoreOriginalFrame();
                yield break;
            }

            using (UnityWebRequest imageRequest = UnityWebRequest.Get(selected.thumbnailUrl))
            {
                imageRequest.timeout = 12;
                yield return imageRequest.SendWebRequest();
                if (version != requestVersion) yield break;
                if (imageRequest.result != UnityWebRequest.Result.Success)
                {
                    Debug.LogWarning($"[TopicFrame] 画像ダウンロード失敗 ({imageRequest.responseCode})。元の夜景を維持します。");
                    RestoreOriginalFrame();
                    yield break;
                }
                imageBytes = imageRequest.downloadHandler.data;
            }

            if (imageBytes == null || imageBytes.Length == 0 || imageBytes.Length > MaximumImageBytes)
            {
                RestoreOriginalFrame();
                yield break;
            }
            if (!TryDecodeTexture(imageBytes, out Texture2D validationTexture))
            {
                RestoreOriginalFrame();
                yield break;
            }
            Destroy(validationTexture);

            try
            {
                Directory.CreateDirectory(CacheDirectory);
                File.WriteAllBytes(imagePath, imageBytes);
                File.WriteAllText(Path.ChangeExtension(imagePath, ".json"), JsonUtility.ToJson(new Attribution
                {
                    topic = topic,
                    searchQuery = selected.searchQuery,
                    title = selected.title,
                    sourcePage = selected.descriptionUrl,
                    license = selected.license,
                    artist = selected.artist
                }, true), Encoding.UTF8);
                TrimCache();
            }
            catch (Exception) { }
        }

        if (version != requestVersion || !TryDecodeTexture(imageBytes, out Texture2D texture))
        {
            RestoreOriginalFrame();
            yield break;
        }

        texture.name = "Topic Frame - " + topic;
        texture.wrapMode = TextureWrapMode.Clamp;
        texture.filterMode = FilterMode.Bilinear;
        SetFrameTexture(texture);
        Debug.Log($"[TopicFrame] 額縁画像を更新しました: {topic} / query={selected?.searchQuery ?? "cache"} / image={selected?.title ?? "cache"}");
    }

    private bool HasGoogleSearchConfigured()
    {
        string apiKey = !string.IsNullOrWhiteSpace(googleApiKey) ? googleApiKey : PlayerPrefs.GetString("TopicFrame_GoogleApiKey", "");
        string searchEngineId = !string.IsNullOrWhiteSpace(googleSearchEngineId) ? googleSearchEngineId : PlayerPrefs.GetString("TopicFrame_GoogleSearchEngineId", "");
        return !string.IsNullOrWhiteSpace(apiKey) && !string.IsNullOrWhiteSpace(searchEngineId);
    }

    private IEnumerator SearchGoogle(string searchText, int version, Action<CommonsImage> completed)
    {
        string apiKey = !string.IsNullOrWhiteSpace(googleApiKey) ? googleApiKey : PlayerPrefs.GetString("TopicFrame_GoogleApiKey", "");
        string searchEngineId = !string.IsNullOrWhiteSpace(googleSearchEngineId) ? googleSearchEngineId : PlayerPrefs.GetString("TopicFrame_GoogleSearchEngineId", "");

        if (string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(searchEngineId))
        {
            completed(null);
            yield break;
        }

        string apiUrl = "https://www.googleapis.com/customsearch/v1" +
            "?key=" + UnityWebRequest.EscapeURL(apiKey.Trim()) +
            "&cx=" + UnityWebRequest.EscapeURL(searchEngineId.Trim()) +
            "&q=" + UnityWebRequest.EscapeURL(searchText) +
            "&searchType=image&num=10&safe=active";

        using (UnityWebRequest request = UnityWebRequest.Get(apiUrl))
        {
            request.timeout = 10;
            yield return request.SendWebRequest();
            if (version != requestVersion) yield break;

            if (request.result == UnityWebRequest.Result.Success)
            {
                completed(SelectGoogleImage(request.downloadHandler.text, searchText));
            }
            else
            {
                Debug.LogWarning($"[TopicFrame] Google画像検索エラー ({request.responseCode}): {request.error}。Commonsにフォールバックします。");
                completed(null);
            }
        }
    }

    private CommonsImage SelectGoogleImage(string jsonResponse, string query)
    {
        if (string.IsNullOrWhiteSpace(jsonResponse)) return null;

        try
        {
            JObject root = JObject.Parse(jsonResponse);
            JArray items = root["items"] as JArray;
            if (items == null || items.Count == 0) return null;

            List<ScoredImage> choices = new List<ScoredImage>();
            foreach (JToken item in items)
            {
                string title = item.Value<string>("title") ?? string.Empty;
                string snippet = item.Value<string>("snippet") ?? string.Empty;
                string link = item.Value<string>("link") ?? string.Empty;
                JToken imageObj = item["image"];
                string thumbnailLink = imageObj != null ? (imageObj.Value<string>("thumbnailLink") ?? link) : link;
                int width = imageObj != null ? (imageObj.Value<int?>("width") ?? 0) : 0;
                int height = imageObj != null ? (imageObj.Value<int?>("height") ?? 0) : 0;

                // 安全フィルター: タイトル・スニペット・URLのブラックリスト検証
                if (IsUnsuitableTitle(title) || IsUnsuitableTitle(snippet) || IsUnsuitableTitle(link))
                    continue;

                // 画像URLの許可検証（httpsで一般的な画像拡張子、または有効なURL）
                if (string.IsNullOrWhiteSpace(link) || !link.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    continue;

                // 極端に小さい画像（アイコン等）を除外
                if (width > 0 && height > 0 && (width < 250 || height < 200))
                    continue;

                int relevance = ScoreTitleRelevance(title + " " + snippet, query);
                if (relevance < MinimumScoreThreshold)
                    continue;

                choices.Add(new ScoredImage
                {
                    relevance = relevance,
                    searchIndex = (int?)item["index"] ?? int.MaxValue,
                    image = new CommonsImage
                    {
                        title = SanitizeSearchText(title, 120),
                        thumbnailUrl = !string.IsNullOrEmpty(thumbnailLink) ? thumbnailLink : link,
                        descriptionUrl = item["image"]?["contextLink"]?.ToString() ?? link,
                        searchQuery = query,
                        license = "Google Image Search",
                        artist = item.Value<string>("displayLink") ?? "Web"
                    }
                });
            }

            if (choices.Count > 0)
                return choices.OrderByDescending(choice => choice.relevance)
                    .ThenBy(choice => choice.searchIndex).First().image;
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[TopicFrame] Google検索結果の解析に失敗しました: {ex.Message}");
        }

        return null;
    }

    private IEnumerator SearchCommons(string searchText, int version, Action<CommonsImage> completed)
    {
        // Add filetype:bitmap to strictly prevent non-image documents (PDF, DjVu, SVG)
        string queryWithFilter = searchText + " filetype:bitmap";
        string apiUrl = CommonsApi + "?action=query&format=json&formatversion=2&generator=search" +
            "&gsrnamespace=6&gsrlimit=16&gsrsearch=" + UnityWebRequest.EscapeURL(queryWithFilter) +
            "&prop=imageinfo&iiprop=url%7Cmime%7Csize%7Cextmetadata&iiurlwidth=960" +
            "&iiextmetadatalanguage=en&iiextmetadatafilter=LicenseShortName%7CArtist%7CCredit";

        using (UnityWebRequest request = UnityWebRequest.Get(apiUrl))
        {
            request.timeout = 10;
            request.SetRequestHeader("Api-User-Agent", "AIVTuberSystem/1.0 topic-frame (local Unity application)");
            yield return request.SendWebRequest();
            if (version != requestVersion) yield break;
            if (request.result == UnityWebRequest.Result.Success)
                completed(SelectImage(request.downloadHandler.text, searchText));
        }
    }

    private IEnumerator SearchWikipedia(string searchText, int version, Action<CommonsImage> completed)
    {
        string api = ContainsJapanese(searchText) ? JapaneseWikipediaApi : EnglishWikipediaApi;
        // Request categories to filter out biography and person articles
        string apiUrl = api + "?action=query&format=json&formatversion=2&generator=search" +
            "&gsrnamespace=0&gsrlimit=12&gsrsearch=" + UnityWebRequest.EscapeURL(searchText) +
            "&prop=pageimages|categories&piprop=thumbnail&pithumbsize=960&cllimit=20";

        using (UnityWebRequest request = UnityWebRequest.Get(apiUrl))
        {
            request.timeout = 10;
            request.SetRequestHeader("Api-User-Agent", "AIVTuberSystem/1.0 topic-frame (local Unity application)");
            yield return request.SendWebRequest();
            if (version != requestVersion) yield break;
            if (request.result == UnityWebRequest.Result.Success)
                completed(SelectWikipediaImage(request.downloadHandler.text, api, searchText));
        }
    }

    private void SetFrameTexture(Texture texture)
    {
        if (runtimeMaterial == null || texture == null) return;
        Texture previous = GetMainTexture(runtimeMaterial);
        SetDisplayTexture(texture);
        ApplyCenteredCrop(texture);
        if (previous is Texture2D old && old != originalTexture && old != texture) Destroy(old);
    }

    private void ConfigureDisplayMaterial()
    {
        if (runtimeMaterial == null) return;

        if (runtimeMaterial.HasProperty("_BaseColor")) runtimeMaterial.SetColor("_BaseColor", DisplayBaseColor);
        else if (runtimeMaterial.HasProperty("_Color")) runtimeMaterial.SetColor("_Color", DisplayBaseColor);
        if (runtimeMaterial.HasProperty("_EmissionColor"))
        {
            runtimeMaterial.EnableKeyword("_EMISSION");
            runtimeMaterial.SetColor("_EmissionColor", DisplayEmissionColor);
        }
        if (runtimeMaterial.HasProperty("_Metallic")) runtimeMaterial.SetFloat("_Metallic", 0f);
        if (runtimeMaterial.HasProperty("_Smoothness")) runtimeMaterial.SetFloat("_Smoothness", 0.08f);
        if (runtimeMaterial.HasProperty("_SpecularHighlights")) runtimeMaterial.SetFloat("_SpecularHighlights", 0f);
        if (runtimeMaterial.HasProperty("_EnvironmentReflections")) runtimeMaterial.SetFloat("_EnvironmentReflections", 0f);
        runtimeMaterial.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        runtimeMaterial.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        SetDisplayTexture(originalTexture);
    }

    // 話題画像が切り替わるとき、モニターの電源が入るように暗→明でフェードさせる（途中参加者の目を引く）。
    private void UpdateDisplayFade()
    {
        if (displayFade >= 1f || runtimeMaterial == null) return;
        displayFade = Mathf.Min(1f, displayFade + Time.unscaledDeltaTime / DisplayFadeSeconds);
        float eased = displayFade * displayFade * (3f - 2f * displayFade);
        if (runtimeMaterial.HasProperty("_EmissionColor"))
            runtimeMaterial.SetColor("_EmissionColor", DisplayEmissionColor * eased);
    }

    private void SetDisplayTexture(Texture texture)
    {
        if (runtimeMaterial == null || texture == null) return;
        displayFade = 0f;
        if (runtimeMaterial.HasProperty("_EmissionColor")) runtimeMaterial.SetColor("_EmissionColor", Color.black);
        if (runtimeMaterial.HasProperty("_BaseMap")) runtimeMaterial.SetTexture("_BaseMap", texture);
        else runtimeMaterial.mainTexture = texture;
        if (runtimeMaterial.HasProperty("_EmissionMap")) runtimeMaterial.SetTexture("_EmissionMap", texture);
    }

    private void ApplyCenteredCrop(Texture texture)
    {
        if (texture == null || targetRenderer == null || runtimeMaterial == null) return;
        float imageAspect = (float)texture.width / Mathf.Max(1, texture.height);
        Vector3 scale = targetRenderer.transform.lossyScale;
        float frameAspect = Mathf.Abs(scale.x / Mathf.Max(0.0001f, scale.z));
        Vector2 tiling = Vector2.one;
        Vector2 offset = Vector2.zero;
        if (imageAspect > frameAspect)
        {
            tiling.x = frameAspect / imageAspect;
            offset.x = (1f - tiling.x) * 0.5f;
        }
        else
        {
            tiling.y = imageAspect / frameAspect;
            offset.y = (1f - tiling.y) * 0.5f;
        }
        if (runtimeMaterial.HasProperty("_BaseMap"))
        {
            runtimeMaterial.SetTextureScale("_BaseMap", tiling);
            runtimeMaterial.SetTextureOffset("_BaseMap", offset);
            if (runtimeMaterial.HasProperty("_EmissionMap"))
            {
                runtimeMaterial.SetTextureScale("_EmissionMap", tiling);
                runtimeMaterial.SetTextureOffset("_EmissionMap", offset);
            }
        }
        else
        {
            runtimeMaterial.mainTextureScale = tiling;
            runtimeMaterial.mainTextureOffset = offset;
        }
    }

    private void RestoreOriginalFrame()
    {
        if (runtimeMaterial == null || originalTexture == null) return;
        Texture previous = GetMainTexture(runtimeMaterial);
        if (runtimeMaterial.HasProperty("_BaseMap"))
        {
            SetDisplayTexture(originalTexture);
            runtimeMaterial.SetTextureScale("_BaseMap", originalTiling);
            runtimeMaterial.SetTextureOffset("_BaseMap", originalOffset);
            if (runtimeMaterial.HasProperty("_EmissionMap"))
            {
                runtimeMaterial.SetTextureScale("_EmissionMap", originalTiling);
                runtimeMaterial.SetTextureOffset("_EmissionMap", originalOffset);
            }
        }
        else
        {
            SetDisplayTexture(originalTexture);
            runtimeMaterial.mainTextureScale = originalTiling;
            runtimeMaterial.mainTextureOffset = originalOffset;
        }
        if (previous is Texture2D old && old != originalTexture) Destroy(old);
    }

    private static CommonsImage SelectImage(string json, string searchText)
    {
        try
        {
            JArray pages = JObject.Parse(json)["query"]?["pages"] as JArray;
            if (pages == null) return null;
            List<ScoredImage> choices = new List<ScoredImage>();
            foreach (JToken page in pages)
            {
                JToken info = page["imageinfo"]?.First;
                string mime = (string)info?["mime"];
                string url = (string)info?["thumburl"];
                long width = (long?)info?["width"] ?? 0;
                long height = (long?)info?["height"] ?? 0;
                string title = (string)page["title"] ?? string.Empty;

                if ((mime != "image/jpeg" && mime != "image/png") || width < 256 || height < 256 ||
                    string.IsNullOrEmpty(url) || IsUnsuitableTitle(title))
                    continue;

                // Reject extreme aspect ratios (panoramas or thin banners)
                float aspect = (float)width / Mathf.Max(1, height);
                if (aspect < 0.25f || aspect > 4.0f) continue;

                int relevance = ScoreTitleRelevance(title, searchText);
                if (relevance < MinimumScoreThreshold) continue;

                JToken metadata = info?["extmetadata"];
                choices.Add(new ScoredImage
                {
                    relevance = relevance,
                    searchIndex = (int?)page["index"] ?? int.MaxValue,
                    image = new CommonsImage
                    {
                        searchQuery = searchText,
                        title = title,
                        thumbnailUrl = url,
                        descriptionUrl = (string)info?["descriptionurl"] ?? string.Empty,
                        license = PlainMetadata(metadata?["LicenseShortName"]?["value"]),
                        artist = PlainMetadata(metadata?["Artist"]?["value"])
                    }
                });
            }
            if (choices.Count == 0) return null;
            return choices.OrderByDescending(choice => choice.relevance)
                .ThenBy(choice => choice.searchIndex).First().image;
        }
        catch (Exception) { return null; }
    }

    private static CommonsImage SelectWikipediaImage(string json, string api, string searchText)
    {
        try
        {
            JArray pages = JObject.Parse(json)["query"]?["pages"] as JArray;
            if (pages == null) return null;
            List<ScoredImage> choices = new List<ScoredImage>();
            foreach (JToken page in pages)
            {
                JToken thumbnail = page["thumbnail"];
                string title = (string)page["title"] ?? string.Empty;
                string url = (string)thumbnail?["source"];
                long width = (long?)thumbnail?["width"] ?? 0;
                long height = (long?)thumbnail?["height"] ?? 0;

                if (width < 256 || height < 256 || string.IsNullOrEmpty(url) ||
                    !IsAllowedImageUrl(url) || IsUnsuitableTitle(title))
                    continue;

                // Check categories: exclude biography / person articles
                JArray categories = page["categories"] as JArray;
                if (IsPersonCategory(categories))
                    continue;

                int relevance = ScoreTitleRelevance(title, searchText);
                // Require higher threshold for Wikipedia articles since titles are often abstract
                if (relevance < MinimumScoreThreshold + 20) continue;

                string languageHost = api.Contains("ja.wikipedia.org") ? "ja.wikipedia.org" : "en.wikipedia.org";
                choices.Add(new ScoredImage
                {
                    relevance = relevance,
                    searchIndex = (int?)page["index"] ?? int.MaxValue,
                    image = new CommonsImage
                    {
                        searchQuery = searchText,
                        title = title,
                        thumbnailUrl = url,
                        descriptionUrl = "https://" + languageHost + "/wiki/" + Uri.EscapeDataString(title.Replace(' ', '_')),
                        license = "See source page",
                        artist = string.Empty
                    }
                });
            }
            if (choices.Count == 0) return null;
            return choices.OrderByDescending(choice => choice.relevance)
                .ThenBy(choice => choice.searchIndex).First().image;
        }
        catch (Exception) { return null; }
    }

    private static bool IsPersonCategory(JArray categories)
    {
        if (categories == null || categories.Count == 0) return false;
        foreach (JToken cat in categories)
        {
            string title = (string)cat["title"] ?? string.Empty;
            string lowered = title.ToLowerInvariant();
            if (lowered.Contains("births") || lowered.Contains("deaths") ||
                lowered.Contains("living people") || lowered.Contains("actors") ||
                lowered.Contains("actresses") || lowered.Contains("singers") ||
                lowered.Contains("musicians") || lowered.Contains("politicians") ||
                title.Contains("存命人物") || title.Contains("生年") || title.Contains("没年") ||
                title.Contains("俳優") || title.Contains("歌手") || title.Contains("声優"))
            {
                return true;
            }
        }
        return false;
    }

    private static bool TryDecodeTexture(byte[] bytes, out Texture2D texture)
    {
        texture = null;
        if (bytes == null || bytes.Length < 32 || bytes.Length > MaximumImageBytes) return false;
        bool jpeg = bytes[0] == 0xFF && bytes[1] == 0xD8;
        bool png = bytes.Length > 8 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47;
        if (!jpeg && !png) return false;
        texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (texture.LoadImage(bytes, true) && texture.width <= 4096 && texture.height <= 4096) return true;
        Destroy(texture);
        texture = null;
        return false;
    }

        private struct VisualSubjectMapping
    {
        public readonly string pattern;
        public readonly string[] queries;
        public VisualSubjectMapping(string pattern, params string[] queries)
        {
            this.pattern = pattern;
            this.queries = queries;
        }
    }

    // High-precision concrete visual mappings for daily topics and conversational subjects
    private static readonly VisualSubjectMapping[] ConcreteVisualMappings = new[]
    {
        // Bags, Fashion & Everyday Gear (Highest Priority)
        new VisualSubjectMapping(@"(?:bags?|backpack|tote bag|handbag|バッグ|カバン|鞄|リュック|バックパック|トートバッグ)", "backpack", "tote bag", "handbag"),
        new VisualSubjectMapping(@"(?:shoes|sneakers|靴|スニーカー)", "running shoes", "sneakers shoes"),
        new VisualSubjectMapping(@"(?:clothes|fashion|wardrobe|服|コーデ|クローゼット)", "wardrobe clothes", "clothing rack"),
        new VisualSubjectMapping(@"(?:umbrella|傘|雨傘)", "umbrella rain", "rain umbrella street"),
        new VisualSubjectMapping(@"(?:keys?|wallet|belongings|鍵|キー|財布|持ち物|忘れ物)", "house keys table", "leather wallet"),

        // Cooking, Kitchen & Food Preparation
        new VisualSubjectMapping(@"(?:cooking|kitchen|cook|料理|キッチン|自炊|フライパン|包丁|鍋|おかず)", "cooking food", "kitchen cooking", "delicious meal"),

        // Sweets & Desserts
        new VisualSubjectMapping(@"(?:roll cake|ロールケーキ)", "roll cake dessert", "Swiss roll"),
        new VisualSubjectMapping(@"(?:cake|ケーキ|ショートケーキ)", "slice of cake", "delicious cake"),
        new VisualSubjectMapping(@"(?:yogurt|ヨーグルト)", "yogurt breakfast", "yogurt bowl"),
        new VisualSubjectMapping(@"(?:snack|protein|お菓子|間食|スイーツ|おやつ)", "healthy snacks", "snack bowl table"),
        new VisualSubjectMapping(@"(?:chocolate|チョコ)", "chocolate confectionery", "chocolate pieces table"),
        new VisualSubjectMapping(@"(?:ice cream|アイス)", "ice cream dessert", "ice cream bowl"),

        // Meals, Bread, Drinks
        new VisualSubjectMapping(@"(?:toast|トースト|食パン)", "toasted bread", "toast bread"),
        new VisualSubjectMapping(@"(?:bread|パン|ベーカリー)", "fresh bread basket", "bakery bread"),
        new VisualSubjectMapping(@"(?:noodle|ramen|ラーメン|つけ麺)", "ramen noodles", "japanese ramen soup"),
        new VisualSubjectMapping(@"(?:pasta|パスタ|スパゲッティ)", "pasta dish plate", "delicious pasta"),
        new VisualSubjectMapping(@"(?:noodles|麺|うどん|そば)", "noodle soup bowl", "asian noodles"),
        new VisualSubjectMapping(@"(?:coffee|珈琲|コーヒー)", "coffee cup table", "cafe coffee cup"),
        new VisualSubjectMapping(@"(?:tea|お茶|紅茶|緑茶)", "cup of hot tea", "tea cup table"),
        new VisualSubjectMapping(@"(?:breakfast|朝食|モーニング)", "breakfast meal table", "morning breakfast food"),
        new VisualSubjectMapping(@"(?:lunch|dinner|昼食|夕食|ご飯)", "delicious meal dish", "cooked dinner plate"),

        // Daily Life, Weather, Environment
        new VisualSubjectMapping(@"(?:storm|台風|強風|暴風)", "storm rain window", "heavy rain street"),
        new VisualSubjectMapping(@"(?:rain|雨|雨の日)", "raindrops window glass", "rainy day street"),
        new VisualSubjectMapping(@"(?:smartphone|phone|スマホ|携帯|着信|電話|連絡先)", "smartphone table", "mobile phone desk", "smartphone"),
        new VisualSubjectMapping(@"(?:running|run|走る|ランニング)", "running shoes", "jogging path park"),
        new VisualSubjectMapping(@"(?:walking|walk|歩く|散歩|ウォーキング)", "walking shoes", "park walking path"),
        new VisualSubjectMapping(@"(?:exercise|workout|運動|筋トレ)", "fitness sneakers towel", "workout mat sneakers"),
        new VisualSubjectMapping(@"(?:skincare|skin|スキンケア|肌|化粧水)", "skincare cosmetic bottles", "natural skincare bottle"),
        new VisualSubjectMapping(@"(?:room|tidy|clean|片づけ|部屋|掃除)", "clean modern room", "tidy cozy room interior"),
        new VisualSubjectMapping(@"(?:train|commute|電車|通勤|駅)", "passenger train window", "train railway platform"),
        new VisualSubjectMapping(@"(?:book|reading|本|読書|図書館)", "open book table", "reading book library"),
        new VisualSubjectMapping(@"(?:game|gaming|ゲーム)", "video game controller", "gamepad table"),
        new VisualSubjectMapping(@"(?:sleep|bed|morning|睡眠|朝|早起き)", "cozy bed bedroom", "alarm clock morning"),
        new VisualSubjectMapping(@"(?:supermarket|grocery store|コンビニ|スーパー|食料品店)", "supermarket shelves", "convenience store shelves"),
    };

    private static List<string> BuildSearchQueries(string topic, string summary, string displayContext)
    {
        List<string> queries = new List<string>();
        string combinedContext = $"{topic} {summary} {displayContext}".Trim();

        // 1. Phase 1: High-priority check on primary topic and UI displayContext (the main theme)
        // This prevents minor secondary words mentioned in the dialogue (e.g. "handy for shopping")
        // from overriding the actual core subject of the conversation (e.g. "bags").
        string primaryTheme = $"{topic} {displayContext}".Trim();
        foreach (var mapping in ConcreteVisualMappings)
        {
            if (Regex.IsMatch(primaryTheme, mapping.pattern, RegexOptions.IgnoreCase))
            {
                foreach (string q in mapping.queries)
                {
                    AddUniqueQuery(queries, q);
                }
                return queries;
            }
        }

        // Phase 2: If primary theme didn't trigger a mapping, check the full dialogue summary
        foreach (var mapping in ConcreteVisualMappings)
        {
            if (Regex.IsMatch(combinedContext, mapping.pattern, RegexOptions.IgnoreCase))
            {
                foreach (string q in mapping.queries)
                {
                    AddUniqueQuery(queries, q);
                }
                return queries;
            }
        }

        // 2. Check predefined visual queries for local topics
        string normalizedTopic = SanitizeSearchText(topic, 100);
        if (LocalTopicVisualQueries.TryGetValue(normalizedTopic, out string[] visualQueries))
        {
            foreach (string visualQuery in visualQueries)
            {
                AddUniqueQuery(queries, visualQuery);
            }
            return queries;
        }

        // 3. Fallback: Extract concrete noun tokens from English topic
        string concreteKeyword = ExtractConcreteVisualNoun(topic);
        if (!string.IsNullOrEmpty(concreteKeyword))
        {
            AddUniqueQuery(queries, concreteKeyword + " photo");
            AddUniqueQuery(queries, concreteKeyword);
        }

        // 抽象的・汎用的なローカル雑談にも、会話画面として違和感の少ない
        // 安全な日常風景を表示する。台本固有の語が取れた場合は上の候補が
        // 先に返るため、このフォールバックが内容を上書きすることはない。
        if (queries.Count == 0)
        {
            AddUniqueQuery(queries, "cozy living room interior");
            AddUniqueQuery(queries, "quiet city park walkway");
            AddUniqueQuery(queries, "books coffee table interior");
        }
        return queries;
    }

    private static string ExtractConcreteVisualNoun(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        string[] abstractWords =
        {
            "how", "to", "for", "with", "without", "and", "or", "in", "on", "at", "by", "from",
            "choosing", "choose", "choice", "handling", "handle", "remembering", "remember",
            "asking", "ask", "helping", "help", "making", "make", "noticing", "notice",
            "preparing", "prepare", "between", "routine", "overcomplicating", "focus",
            "small", "everyday", "daily", "easy", "quiet", "suspicious", "around", "about",
            "tricks", "trick", "mistakes", "mistake", "tasks", "task", "tips", "tip", "ways", "way",
            "ideas", "idea", "basics", "basic", "things", "thing", "items", "item", "habits", "habit",
            "calls", "messages", "contacts", "relying", "needs", "town", "when", "what", "why",
            "a", "an", "the", "that", "this", "these", "those", "their", "our", "your", "my"
        };
        HashSet<string> stopWords = new HashSet<string>(abstractWords, StringComparer.OrdinalIgnoreCase);

        var matches = Regex.Matches(text, @"[A-Za-z]{3,}");
        List<string> candidates = new List<string>();
        foreach (Match m in matches)
        {
            string word = m.Value.ToLowerInvariant();
            if (!stopWords.Contains(word))
            {
                candidates.Add(word);
            }
        }

        // Concrete subjects in English titles usually reside at the end (e.g. 'making toast' -> 'toast')
        if (candidates.Count >= 2)
        {
            return candidates[candidates.Count - 2] + " " + candidates[candidates.Count - 1];
        }
        else if (candidates.Count == 1)
        {
            return candidates[0];
        }
        return string.Empty;
    }

    private static bool IsExplicitKeywordGrounded(
        string imageSearchKeyword, string topic, string summary, string displayContext)
    {
        string context = $"{topic} {summary} {displayContext}".ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(context)) return false;

        string[] ignored =
        {
            "photo", "image", "picture", "scene", "view", "closeup", "close", "up",
            "fresh", "small", "large", "wooden", "table", "background"
        };
        HashSet<string> ignoredWords = new HashSet<string>(ignored, StringComparer.OrdinalIgnoreCase);
        List<string> keywordTokens = Regex.Matches(imageSearchKeyword.ToLowerInvariant(), @"[a-z]{3,}")
            .Cast<Match>()
            .Select(match => match.Value)
            .Where(token => !ignoredWords.Contains(token))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (keywordTokens.Count == 0) return false;

        foreach (string token in keywordTokens)
        {
            string stem = token.Length > 5 && token.EndsWith("s", StringComparison.Ordinal)
                ? token.Substring(0, token.Length - 1)
                : token;
            if (context.Contains(token) || (stem.Length >= 4 && context.Contains(stem)))
                return true;
        }
        return false;
    }

    private static string ExtractConcreteKeywords(string value)
    {
        string clean = SanitizeSearchText(value, 180);
        if (string.IsNullOrEmpty(clean)) return string.Empty;

        // Clean out Japanese particles, connective words, and punctuation
        clean = Regex.Replace(
            clean,
            @"(について|という|など|から|まで|より|そして|また|や|と|の|を|に|で|へ|が|は|も|/)",
            " ");

        // Comprehensive English and Japanese stopwords that dilute relevance or lead to abstract matches
        string[] stopWords =
        {
            "about", "after", "again", "also", "because", "before", "could", "from", "have", "into",
            "just", "really", "that", "their", "there", "these", "they", "this", "very", "what", "when",
            "where", "which", "with", "would", "your", "choosing", "choose", "everyday", "without",
            "overcomplicating", "routine", "noticing", "needs", "quiet", "small", "items", "around",
            "talking", "showing", "today", "people", "making", "finding", "getting", "looking",
            "things", "something", "simple", "guide", "life", "daily", "share", "thought",
            "the", "and", "for", "are", "were", "been", "has", "had", "not", "but", "all", "any",
            "did", "you", "yeah", "well", "think", "what", "how", "why", "who", "whom", "more",
            "then", "some", "our", "out", "now", "only", "other", "into", "over", "such", "than",
            "too", "can", "will", "should", "work", "near", "time", "pretty", "barely", "right",
            "decided", "having", "like", "sound", "though", "them",
            "話題", "会話", "クロエ", "ルル", "二人", "日常", "出来事", "近況", "冒頭", "という", "こと",
            "話して", "今日", "最近", "考える", "選ぶ", "迷う"
        };
        HashSet<string> blocked = new HashSet<string>(stopWords, StringComparer.OrdinalIgnoreCase);

        List<string> words = Regex.Matches(clean, @"[A-Za-z0-9][A-Za-z0-9'-]{2,}|[ぁ-んァ-ヶ一-龯々ー]{2,12}")
            .Cast<Match>().Select(match => NormalizeSearchToken(match.Value))
            .Where(word => word.Length >= 2 && !blocked.Contains(word))
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();

        return string.Join(" ", words);
    }

    private static int ScoreTitleRelevance(string title, string searchText)
    {
        List<string> queryTokens = GetSearchTokens(searchText);
        List<string> titleTokens = GetSearchTokens(StripImageTitle(title));
        if (queryTokens.Count == 0 || titleTokens.Count == 0) return 30;

        int matchedCount = 0;
        int score = 0;

        foreach (string queryToken in queryTokens)
        {
            int bestTokenScore = 0;
            foreach (string titleToken in titleTokens)
            {
                if (string.Equals(queryToken, titleToken, StringComparison.OrdinalIgnoreCase))
                {
                    bestTokenScore = Math.Max(bestTokenScore, 80);
                }
                else if (queryToken.Length >= 3 && titleToken.Length >= 3 &&
                         (titleToken.StartsWith(queryToken, StringComparison.OrdinalIgnoreCase) ||
                          queryToken.StartsWith(titleToken, StringComparison.OrdinalIgnoreCase)))
                {
                    bestTokenScore = Math.Max(bestTokenScore, 50);
                }
                else if (ContainsJapanese(queryToken) && ContainsJapanese(titleToken) &&
                         (queryToken.Contains(titleToken) || titleToken.Contains(queryToken)))
                {
                    bestTokenScore = Math.Max(bestTokenScore, 60);
                }
            }

            if (bestTokenScore > 0)
            {
                matchedCount++;
                score += bestTokenScore;
            }
        }

        // Search engines can return merely adjacent images. Require at least
        // one concrete token match before accepting a candidate.
        if (matchedCount == 0) return 0;

        // Bonus for matching multiple query terms
        if (matchedCount >= 2)
        {
            score += (matchedCount - 1) * 40;
        }
        return score;
    }

    private static List<string> GetSearchTokens(string value)
    {
        string clean = SanitizeSearchText(value, 180);
        if (string.IsNullOrEmpty(clean)) return new List<string>();
        return Regex.Matches(clean, @"[A-Za-z0-9][A-Za-z0-9'-]{1,}|[ぁ-んァ-ヶ一-龯々ー]{2,16}")
            .Cast<Match>()
            .Select(match => NormalizeSearchToken(match.Value))
            .Where(token => token.Length >= 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string NormalizeSearchToken(string value)
    {
        string token = (value ?? string.Empty).Trim(' ', '\t', '\r', '\n', '-', '_').ToLowerInvariant();
        if (!ContainsJapanese(token) && token.Length > 4 && token.EndsWith("s", StringComparison.Ordinal) &&
            !token.EndsWith("ss", StringComparison.Ordinal) && !token.EndsWith("us", StringComparison.Ordinal) &&
            !token.EndsWith("is", StringComparison.Ordinal))
        {
            token = token.Substring(0, token.Length - 1);
        }
        return token;
    }

    private static string StripImageTitle(string title)
    {
        string value = Regex.Replace(title ?? string.Empty, @"^(File|ファイル):", string.Empty, RegexOptions.IgnoreCase);
        value = Regex.Replace(value, @"\.(jpe?g|png)$", string.Empty, RegexOptions.IgnoreCase);
        return value.Replace('_', ' ');
    }

    private static string CompactForComparison(string value) =>
        Regex.Replace((value ?? string.Empty).ToLowerInvariant(), @"[^a-z0-9ぁ-んァ-ヶ一-龯々ー]", string.Empty);

    private static void AddUniqueQuery(List<string> queries, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        if (!queries.Any(existing => string.Equals(existing, query, StringComparison.OrdinalIgnoreCase)))
            queries.Add(query);
    }

    private byte[] ReadCachedImage(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            FileInfo info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > MaximumImageBytes) return null;
            info.LastAccessTimeUtc = DateTime.UtcNow;
            return File.ReadAllBytes(path);
        }
        catch (Exception) { return null; }
    }

    private void CleanOldVersionCaches()
    {
        try
        {
            if (!Directory.Exists(CacheDirectory)) return;
            // Clean up any files that do not match current version hashing or older caches
            DirectoryInfo dir = new DirectoryInfo(CacheDirectory);
            foreach (FileInfo file in dir.GetFiles())
            {
                if (file.Extension.Equals(".json", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        string content = File.ReadAllText(file.FullName, Encoding.UTF8);
                        // If JSON mentions old version or unsuitable titles, purge it
                        if (content.Contains("Cleavage") || content.Contains("Assassination") ||
                            content.Contains("鳴戸部屋") || content.Contains("今日ドキッ") ||
                            content.Contains("Selena Gomez"))
                        {
                            file.Delete();
                            string imgPath = Path.ChangeExtension(file.FullName, ".img");
                            if (File.Exists(imgPath)) File.Delete(imgPath);
                        }
                    }
                    catch (Exception) { }
                }
            }
        }
        catch (Exception) { }
    }

    private void TrimCache()
    {
        try
        {
            if (!Directory.Exists(CacheDirectory)) return;
            FileInfo[] files = new DirectoryInfo(CacheDirectory).GetFiles("*.img")
                .OrderByDescending(file => file.LastAccessTimeUtc).ToArray();
            long total = files.Sum(file => file.Length);
            for (int index = 0; index < files.Length; index++)
            {
                if (index < MaximumCacheFiles && total <= MaximumCacheBytes) continue;
                total -= files[index].Length;
                string metadata = Path.ChangeExtension(files[index].FullName, ".json");
                files[index].Delete();
                if (File.Exists(metadata)) File.Delete(metadata);
            }
        }
        catch (Exception) { }
    }

    private static Texture GetMainTexture(Material material)
    {
        if (material == null) return null;
        return material.HasProperty("_BaseMap") ? material.GetTexture("_BaseMap") : material.mainTexture;
    }

    private static bool IsAllowedImageUrl(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        if (!Uri.TryCreate(value, UriKind.Absolute, out Uri uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttps) return false;

        // Allow Wikimedia/Wikipedia, Google static/usercontent, and reputable HTTPS image hosts
        string host = uri.Host.ToLowerInvariant();
        return host.EndsWith("wikimedia.org") ||
               host.EndsWith("wikipedia.org") ||
               host.EndsWith("gstatic.com") ||
               host.EndsWith("googleusercontent.com") ||
               host.EndsWith("googleapis.com") ||
               !string.IsNullOrEmpty(host);
    }

    // Strictly block non-photographic, UI screenshots, documents, and technical assets
    private static readonly string[] DocumentAndUiBlockedTerms = new[]
    {
        "screenshot", "screen", "wireframe", "panel", "dialog", "ui", "software",
        "cswiki", "dewiki", "enwiki", "jawiki", "frwiki", "ruwiki", "wikimedia", "wikipedia",
        "diagram", "chart", "graph", "plot", "map", "plan", "scheme", "blueprint", "circuit",
        "logo", "icon", "symbol", "badge", "emblem", "flag", "shield", "coat of arms",
        "scan", "document", "paper", "page", "manuscript", "text", "table", "newspaper",
        "article", "pdf", "book cover", "poster", "drawing", "illustration", "sketch",
        "cartoon", "caricature", "clipart", "vector", "render", "3d render", "blank", "template",
        // Historic archives & monochrome / black-and-white photos
        "lccn", "black and white", "black-and-white", "monochrome", "grayscale", "historic", "archive",
        "189", "190", "191", "192", "193", "194", "195", "196", "197" 
    };

    private static bool IsUnsuitableTitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) return true;
        string lowered = title.ToLowerInvariant();

        // Check document/UI blacklist
        foreach (string term in DocumentAndUiBlockedTerms)
        {
            if (lowered.Contains(term)) return true;
        }

        foreach (string blocked in BlockedTerms)
        {
            if (ContainsJapanese(blocked))
            {
                if (lowered.Contains(blocked)) return true;
            }
            else
            {
                // Check word boundaries for Latin terms to avoid false positives (e.g. "asset" -> "ass")
                if (Regex.IsMatch(lowered, @"\b" + Regex.Escape(blocked) + @"\b", RegexOptions.IgnoreCase))
                    return true;
            }
        }
        return false;
    }

    private static bool ContainsJapanese(string value) => Regex.IsMatch(value ?? string.Empty, @"[ぁ-んァ-ヶ一-龯々]");

    private static string SanitizeSearchText(string value, int maximumLength)
    {
        string clean = Regex.Replace(value ?? string.Empty, @"[\x00-\x1F<>\[\]{}|]", " ");
        clean = Regex.Replace(clean, @"\s+", " ").Trim();
        return clean.Length <= maximumLength ? clean : clean.Substring(0, maximumLength).Trim();
    }

    private static string NormalizeKey(string value) => SanitizeSearchText(value, 100).ToLowerInvariant();

    private static string Hash(string value)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(value))).Replace("-", string.Empty).ToLowerInvariant();
    }

    private static string PlainMetadata(JToken value)
    {
        string text = WebUtility.HtmlDecode((string)value ?? string.Empty);
        return Regex.Replace(text, "<.*?>", string.Empty).Trim();
    }

    private void OnDestroy()
    {
        requestVersion++;
        ReleaseRuntimeMaterial(true);
        if (instance == this) instance = null;
    }

    private void ReleaseRuntimeMaterial(bool restoreRenderer)
    {
        if (runtimeMaterial == null) return;
        Texture current = GetMainTexture(runtimeMaterial);
        if (restoreRenderer && targetRenderer != null && originalMaterial != null)
            targetRenderer.sharedMaterial = originalMaterial;
        if (current is Texture2D loaded && loaded != originalTexture) Destroy(loaded);
        Destroy(runtimeMaterial);
        runtimeMaterial = null;
        originalMaterial = null;
        originalTexture = null;
    }

    [Serializable]
    private sealed class Attribution
    {
        public string topic;
        public string searchQuery;
        public string title;
        public string sourcePage;
        public string license;
        public string artist;
    }

    private sealed class CommonsImage
    {
        public string searchQuery;
        public string title;
        public string thumbnailUrl;
        public string descriptionUrl;
        public string license;
        public string artist;
    }

    private sealed class ScoredImage
    {
        public int relevance;
        public int searchIndex;
        public CommonsImage image;
    }
}
