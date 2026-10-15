using UnityEngine;
using UniVRM10;

/// <summary>
/// VRM 1.0 モデルの表情・口パク・まばたき・視線を AIManager / SimpleLipSync から扱うための窓口。
/// 旧 VRM 0.x の VRMBlendShapeProxy / VRMLookAtHead / Blinker の代わりをする。
/// 表情はモデル側（Blender）で作った VRM 標準表情（happy / relaxed / angry / sad / surprised / aa / blink）を使う。
/// </summary>
[DisallowMultipleComponent]
public sealed class AvatarFace : MonoBehaviour
{
    public Vrm10Instance vrm;

    [Header("自動まばたき")]
    public bool autoBlink = true;
    public Vector2 blinkInterval = new Vector2(2.5f, 6f);
    [Min(0.02f)] public float blinkCloseSeconds = 0.07f;
    [Min(0.02f)] public float blinkOpenSeconds = 0.12f;

    private float nextBlinkAt;
    private float blinkStartedAt = -1f;

    // 視線の注視先。AIManager が Target を差し替える（旧 VRMLookAtHead.Target と同じ使い方）。
    public Transform Target
    {
        get => vrm != null ? vrm.LookAtTarget : null;
        set { if (vrm != null) vrm.LookAtTarget = value; }
    }

    private void Awake()
    {
        if (vrm == null) vrm = GetComponent<Vrm10Instance>();
        if (vrm == null) vrm = GetComponentInChildren<Vrm10Instance>();
        ScheduleBlink();
        AllowMouthDuringEmotions();
        ApplyMaterialBrightness();
    }

    // 感情表情が override_mouth=block だと、笑顔などが少しでも掛かっている間は口パク(aa)が完全に止まる。
    // 会話中は常に感情が乗るので、口パクが効くよう blend(感情の強さぶんだけ弱まる)に揃える。
    private void AllowMouthDuringEmotions()
    {
        try
        {
            if (vrm == null || vrm.Vrm == null || vrm.Vrm.Expression == null) return;
            var ex = vrm.Vrm.Expression;
            foreach (var e in new object[] { ex.Happy, ex.Angry, ex.Sad, ex.Relaxed, ex.Surprised })
                SetMouthOverrideToBlend(e);
        }
        catch (System.Exception ex)
        {
            Debug.LogWarning("口パク用の表情設定に失敗しました: " + ex.Message);
        }
    }

    private static void SetMouthOverrideToBlend(object expression)
    {
        if (expression == null) return;
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        var type = expression.GetType();
        var prop = type.GetProperty("OverrideMouth", flags);
        var field = prop == null ? type.GetField("OverrideMouth", flags) ?? type.GetField("m_overrideMouth", flags) : null;
        System.Type enumType = prop != null ? prop.PropertyType : field != null ? field.FieldType : null;
        if (enumType == null || !enumType.IsEnum) return;
        object current = prop != null ? prop.GetValue(expression) : field.GetValue(expression);
        if (!string.Equals(current.ToString(), "block", System.StringComparison.OrdinalIgnoreCase)) return;
        object blend = System.Enum.Parse(enumType, "blend", true);
        if (prop != null && prop.CanWrite) prop.SetValue(expression, blend);
        else if (field != null) field.SetValue(expression, blend);

    }

    [Range(0.2f, 1.2f)] public float materialBrightness = 0.6f;
    [Tooltip("materialBrightness に掛ける追加の係数。まだ眩しい場合は下げる。")] [Range(0.3f, 1.2f)] public float brightnessScale = 0.8f;

    // MToon has no light clamp (unlike lilToon), so tame lit/shade colors to avoid blown-out looks.
    private void ApplyMaterialBrightness()
    {
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            foreach (var m in r.materials)
            {
                foreach (var prop in new[] { "_Color", "_ShadeColor" })
                {
                    if (!m.HasProperty(prop)) continue;
                    Color c = m.GetColor(prop);
                    m.SetColor(prop, new Color(c.r * materialBrightness * brightnessScale, c.g * materialBrightness * brightnessScale, c.b * materialBrightness * brightnessScale, c.a));
                }
            }
        }
    }

    private void Reset()
    {
        vrm = GetComponent<Vrm10Instance>();
    }

    private void ScheduleBlink()
    {
        nextBlinkAt = Time.time + Random.Range(blinkInterval.x, Mathf.Max(blinkInterval.x, blinkInterval.y));
    }

    private void Update()
    {
        if (vrm == null) return;
        float weight = 0f;
        if (autoBlink)
        {
            if (blinkStartedAt < 0f && Time.time >= nextBlinkAt) blinkStartedAt = Time.time;
            if (blinkStartedAt >= 0f)
            {
                float t = Time.time - blinkStartedAt;
                if (t < blinkCloseSeconds) weight = t / blinkCloseSeconds;
                else if (t < blinkCloseSeconds + blinkOpenSeconds) weight = 1f - (t - blinkCloseSeconds) / blinkOpenSeconds;
                else { blinkStartedAt = -1f; ScheduleBlink(); }
            }
        }
        vrm.Runtime.Expression.SetWeight(ExpressionKey.Blink, Mathf.Clamp01(weight));
    }

    /// <summary>会話の感情。Joy=happy、Fun=relaxed、Angry=angry、Sorrow=sad に対応させる。</summary>
    public void SetEmotion(float joy, float fun, float angry, float sorrow, float surprised = 0f)
    {
        if (vrm == null) return;
        var e = vrm.Runtime.Expression;
        e.SetWeight(ExpressionKey.Happy, Mathf.Clamp01(joy));
        e.SetWeight(ExpressionKey.Relaxed, Mathf.Clamp01(fun));
        e.SetWeight(ExpressionKey.Angry, Mathf.Clamp01(angry));
        e.SetWeight(ExpressionKey.Sad, Mathf.Clamp01(sorrow));
        e.SetWeight(ExpressionKey.Surprised, Mathf.Clamp01(surprised));
        e.SetWeight(ExpressionKey.Neutral, 0f);
    }

    public void ResetEmotions() => SetEmotion(0f, 0f, 0f, 0f, 0f);

    /// <summary>口の開き（あ）。音量に合わせて SimpleLipSync が呼ぶ。</summary>
    public void SetMouthOpen(float weight)
    {
        if (vrm == null) return;
        vrm.Runtime.Expression.SetWeight(ExpressionKey.Aa, Mathf.Clamp01(weight));
    }
}
