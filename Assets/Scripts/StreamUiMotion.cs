using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// UIに軽い「生きている感」を加える共通モーション。
/// ・ふわふわ浮遊（位置オフセット）・登場アニメ（スライド＋フェード＋オーバーシュート）・ポップ
/// 他のスクリプトが anchoredPosition を書き換えても、その値を新しい基準位置として追従します。
/// 毎フレームの割り当て（GC）はありません。
/// </summary>
[DisallowMultipleComponent]
public sealed class StreamUiMotion : MonoBehaviour
{
    public float floatAmplitude = 3f;
    public float floatPeriod = 4f;
    public float phase;
    public float breatheScale;          // 例: 0.006 で ±0.6% の呼吸スケール
    public Text watchText;              // 文字が変わったら登場アニメを再生
    public Vector2 enterSlide = new Vector2(-36f, 0f);
    public bool controlScale = true;   // 他スクリプトがスケールを動かす要素では false

    private RectTransform rect;
    private CanvasGroup group;
    private Vector2 lastApplied;
    private Vector2 lastOffset;
    private bool hasApplied;
    private float enterStart = -100f;
    private float popStart = -100f;
    private float popStrength;
    private string lastWatched;
    private const float EnterDuration = 0.5f;
    private const float PopDuration = 0.35f;

    public static StreamUiMotion Attach(GameObject target, float amplitude, float period, float phaseOffset)
    {
        if (target == null) return null;
        StreamUiMotion motion = target.GetComponent<StreamUiMotion>();
        if (motion == null) motion = target.AddComponent<StreamUiMotion>();
        motion.floatAmplitude = amplitude;
        motion.floatPeriod = Mathf.Max(0.5f, period);
        motion.phase = phaseOffset;
        return motion;
    }

    private void Awake()
    {
        rect = transform as RectTransform;
    }

    private void OnEnable()
    {
        hasApplied = false;
        if (watchText != null) PlayEnter();
    }

    public void PlayEnter()
    {
        enterStart = Time.unscaledTime;
        if (group == null) group = GetComponent<CanvasGroup>();
        if (group == null) group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
    }

    public void Pop(float strength = 0.08f)
    {
        popStart = Time.unscaledTime;
        popStrength = strength;
    }

    private void LateUpdate()
    {
        if (rect == null) return;

        if (watchText != null && watchText.text != lastWatched)
        {
            bool first = lastWatched == null;
            lastWatched = watchText.text;
            if (!first) PlayEnter();
        }

        float now = Time.unscaledTime;
        Vector2 basePos = hasApplied && rect.anchoredPosition == lastApplied
            ? lastApplied - lastOffset
            : rect.anchoredPosition;

        float wave = Mathf.Sin((now / floatPeriod + phase) * Mathf.PI * 2f);
        Vector2 offset = new Vector2(0f, wave * floatAmplitude);
        float scale = 1f + wave * breatheScale;

        float enterT = (now - enterStart) / EnterDuration;
        if (enterT < 1f)
        {
            float e = EaseOutBack(Mathf.Clamp01(enterT));
            offset += enterSlide * (1f - e);
            if (group != null) group.alpha = Mathf.Clamp01(enterT * 1.6f);
        }
        else if (group != null && group.alpha < 1f)
        {
            group.alpha = 1f;
        }

        float popT = (now - popStart) / PopDuration;
        if (popT < 1f) scale += Mathf.Sin(Mathf.Clamp01(popT) * Mathf.PI) * popStrength;

        lastOffset = offset;
        lastApplied = basePos + offset;
        rect.anchoredPosition = lastApplied;
        if (controlScale) rect.localScale = new Vector3(scale, scale, 1f);
        hasApplied = true;
    }

    private static float EaseOutBack(float t)
    {
        const float c1 = 1.4f;
        const float c3 = c1 + 1f;
        float u = t - 1f;
        return 1f + c3 * u * u * u + c1 * u * u;
    }
}

/// <summary>カードの上を斜めの光が定期的に横切る演出。子に専用のクリップ領域を作るので既存要素は切れません。</summary>
[DisallowMultipleComponent]
public sealed class StreamUiShimmer : MonoBehaviour
{
    public float interval = 5f;
    public float duration = 0.9f;
    public float delay;
    private RectTransform band;
    private RectTransform area;
    private static Sprite bandSprite;

    public static StreamUiShimmer Attach(RectTransform card, float interval, float delay, float alpha = 0.22f)
    {
        if (card == null) return null;
        GameObject clip = new GameObject("Shimmer Clip", typeof(RectTransform), typeof(RectMask2D));
        clip.transform.SetParent(card, false);
        RectTransform clipRect = (RectTransform)clip.transform;
        clipRect.anchorMin = Vector2.zero;
        clipRect.anchorMax = Vector2.one;
        clipRect.offsetMin = new Vector2(3f, 3f);
        clipRect.offsetMax = new Vector2(-3f, -3f);

        GameObject bandObject = new GameObject("Shimmer", typeof(RectTransform), typeof(Image));
        bandObject.transform.SetParent(clip.transform, false);
        Image image = bandObject.GetComponent<Image>();
        image.sprite = GetBandSprite();
        image.color = new Color(1f, 1f, 1f, alpha);
        image.raycastTarget = false;
        RectTransform bandRect = (RectTransform)bandObject.transform;
        bandRect.anchorMin = bandRect.anchorMax = new Vector2(0f, 0.5f);
        bandRect.sizeDelta = new Vector2(70f, 260f);
        bandRect.localRotation = Quaternion.Euler(0f, 0f, -22f);

        StreamUiShimmer shimmer = clip.AddComponent<StreamUiShimmer>();
        shimmer.band = bandRect;
        shimmer.area = clipRect;
        shimmer.interval = interval;
        shimmer.delay = delay;
        return shimmer;
    }

    private void LateUpdate()
    {
        if (band == null || area == null) return;
        float t = Mathf.Repeat(Time.unscaledTime - delay, interval) / duration;
        bool active = t < 1f;
        if (band.gameObject.activeSelf != active) band.gameObject.SetActive(active);
        if (!active) return;
        float width = area.rect.width;
        band.anchoredPosition = new Vector2(Mathf.Lerp(-80f, width + 80f, t * t * (3f - 2f * t)), 0f);
    }

    private static Sprite GetBandSprite()
    {
        if (bandSprite != null) return bandSprite;
        const int w = 32;
        Texture2D texture = new Texture2D(w, 1, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int x = 0; x < w; x++)
        {
            float d = Mathf.Abs(x - (w - 1) * 0.5f) / ((w - 1) * 0.5f);
            texture.SetPixel(x, 0, new Color(1f, 1f, 1f, Mathf.Pow(1f - d, 2f)));
        }
        texture.Apply();
        bandSprite = Sprite.Create(texture, new Rect(0f, 0f, w, 1f), new Vector2(0.5f, 0.5f), 100f);
        return bandSprite;
    }
}

/// <summary>アイコンを定期的に「ぴょこっ」と揺らす（猫の手招き風）。</summary>
[DisallowMultipleComponent]
public sealed class StreamUiWiggle : MonoBehaviour
{
    public float interval = 3.2f;
    public float delay;
    public float angle = 10f;
    private const float Duration = 0.6f;

    private void LateUpdate()
    {
        float t = Mathf.Repeat(Time.unscaledTime - delay, interval) / Duration;
        if (t >= 1f)
        {
            if (transform.localRotation != Quaternion.identity) transform.localRotation = Quaternion.identity;
            if (transform.localScale != Vector3.one) transform.localScale = Vector3.one;
            return;
        }
        float decay = 1f - t;
        float rotation = Mathf.Sin(t * Mathf.PI * 4f) * angle * decay;
        float scale = 1f + Mathf.Sin(t * Mathf.PI) * 0.12f;
        transform.localRotation = Quaternion.Euler(0f, 0f, rotation);
        transform.localScale = new Vector3(scale, scale, 1f);
    }
}
