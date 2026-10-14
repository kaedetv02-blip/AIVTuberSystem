using System.Collections.Generic;
using UnityEngine;
using UniVRM10;

// Ruru の目を閉じたとき、瞳・白目・ハイライトを隠す。
// 閉じまぶた（顔のモーフ）の裏から瞳が透けないようにするためのもの。
// 目の閉じ具合は VRM の表情（blink / blinkLeft / blinkRight / happy / winkLeft / winkRight）の重みで判定する。
[RequireComponent(typeof(Vrm10Instance))]
public class RuruEyeHideOnBlink : MonoBehaviour
{
    [Tooltip("この重み以上で目を閉じた扱いにする")]
    [Range(0f, 1f)] public float threshold = 0.5f;

    Vrm10Instance vrm;
    readonly List<Renderer> leftEye = new List<Renderer>();
    readonly List<Renderer> rightEye = new List<Renderer>();
    bool leftHidden, rightHidden;
    static readonly ExpressionKey WinkLeft = ExpressionKey.CreateCustom("winkLeft");
    static readonly ExpressionKey WinkRight = ExpressionKey.CreateCustom("winkRight");

    void Awake()
    {
        vrm = GetComponent<Vrm10Instance>();
        foreach (var r in GetComponentsInChildren<Renderer>(true))
        {
            string n = r.name;
            if (n.Contains("Eyelid") || n.Contains("BlinkLid")) continue;
            bool eyeParts = n.Contains("Iris") || n.Contains("Sclera") || n.Contains("Pupil") || n.Contains("Highlight");
            if (!eyeParts) continue;
            if (n.StartsWith("Eye_L_")) leftEye.Add(r);
            else if (n.StartsWith("Eye_R_")) rightEye.Add(r);
        }
    }

    float W(Vrm10RuntimeExpression ex, ExpressionKey key)
    {
        try { return ex.GetWeight(key); } catch { return 0f; }
    }

    void LateUpdate()
    {
        if (vrm == null || vrm.Runtime == null || vrm.Runtime.Expression == null) return;
        var ex = vrm.Runtime.Expression;

        float both = Mathf.Max(W(ex, ExpressionKey.Blink), W(ex, ExpressionKey.Happy));
        float l = Mathf.Max(both, Mathf.Max(W(ex, ExpressionKey.BlinkLeft), W(ex, WinkLeft)));
        float r = Mathf.Max(both, Mathf.Max(W(ex, ExpressionKey.BlinkRight), W(ex, WinkRight)));

        bool closeL = l > threshold;
        bool closeR = r > threshold;

        if (closeL != leftHidden) { SetAll(leftEye, !closeL); leftHidden = closeL; }
        if (closeR != rightHidden) { SetAll(rightEye, !closeR); rightHidden = closeR; }
    }

    static void SetAll(List<Renderer> list, bool visible)
    {
        foreach (var r in list) if (r != null) r.enabled = visible;
    }

    void OnDisable()
    {
        SetAll(leftEye, true);
        SetAll(rightEye, true);
        leftHidden = rightHidden = false;
    }
}
