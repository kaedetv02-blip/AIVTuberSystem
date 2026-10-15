using UnityEngine;

/// <summary>
/// 猫カフェ背景の部品ごとの色・テクスチャの繰り返し・シェーダーの値を覚えておき、
/// シーンを開いたとき（エディターでもプレイ中でも）に MaterialPropertyBlock として掛け直す。
/// MaterialPropertyBlock はシーンに保存されないため、これが無いと保存して開き直したときに色が消えてしまう。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CafeTint : MonoBehaviour
{
    public bool useColor;
    public Color color = Color.white;
    public bool useTiling;
    public Vector4 tiling = new Vector4(1f, 1f, 0f, 0f);
    public string[] floatNames = new string[0];
    public float[] floatValues = new float[0];

    private void OnEnable() => Apply();
    private void OnValidate() => Apply();

    public void Apply()
    {
        Renderer target = GetComponent<Renderer>();
        if (target == null) return;
        var block = new MaterialPropertyBlock();
        target.GetPropertyBlock(block);
        if (useColor) block.SetColor("_BaseColor", color);
        if (useTiling) block.SetVector("_BaseMap_ST", tiling);
        if (floatNames != null && floatValues != null)
        {
            for (int i = 0; i < floatNames.Length && i < floatValues.Length; i++)
                if (!string.IsNullOrEmpty(floatNames[i])) block.SetFloat(floatNames[i], floatValues[i]);
        }
        target.SetPropertyBlock(block);
    }

    public static CafeTint SetColor(Renderer renderer, Color value)
    {
        CafeTint tint = Get(renderer);
        tint.useColor = true;
        tint.color = value;
        tint.Apply();
        return tint;
    }

    public static CafeTint SetTiling(Renderer renderer, Vector2 repeat)
    {
        CafeTint tint = Get(renderer);
        tint.useTiling = true;
        tint.tiling = new Vector4(repeat.x, repeat.y, 0f, 0f);
        tint.Apply();
        return tint;
    }

    public static CafeTint SetFloat(Renderer renderer, string property, float value)
    {
        CafeTint tint = Get(renderer);
        int count = tint.floatNames.Length;
        System.Array.Resize(ref tint.floatNames, count + 1);
        System.Array.Resize(ref tint.floatValues, count + 1);
        tint.floatNames[count] = property;
        tint.floatValues[count] = value;
        tint.Apply();
        return tint;
    }

    private static CafeTint Get(Renderer renderer)
    {
        CafeTint tint = renderer.GetComponent<CafeTint>();
        return tint != null ? tint : renderer.gameObject.AddComponent<CafeTint>();
    }
}
