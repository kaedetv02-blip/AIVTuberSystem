using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// キャラクターのメイク（目の下の火照りチークなど）を焼き込んだテクスチャを、
/// 元の VRM を書き換えずに再生時だけ差し替える。
/// テクスチャは Tools &gt; Character Makeup &gt; Bake で作る（CharacterMakeupBaker）。
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterMakeup : MonoBehaviour
{
    [System.Serializable]
    public class TextureSwap
    {
        [Tooltip("差し替え前のテクスチャ名（この名前の _MainTex を使っている部分すべてに適用）")]
        public string originalTextureName;
        public Texture2D makeupTexture;
    }

    public bool applyMakeup = true;
    public List<TextureSwap> swaps = new List<TextureSwap>();

    private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
    private static readonly int ShadeTexId = Shader.PropertyToID("_ShadeTex");
    private readonly List<(Renderer renderer, int index)> applied = new List<(Renderer, int)>();

    private void Start() => Apply();

    private void OnDisable() => Clear();

    private void OnEnable()
    {
        if (applied.Count == 0 && Time.frameCount > 1) Apply();
    }

    public void Apply()
    {
        Clear();
        if (!applyMakeup || swaps.Count == 0) return;
        var block = new MaterialPropertyBlock();
        foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
        {
            Material[] materials = renderer.sharedMaterials;
            for (int i = 0; i < materials.Length; i++)
            {
                Material material = materials[i];
                if (material == null || !material.HasProperty(MainTexId)) continue;
                Texture main = material.GetTexture(MainTexId);
                if (main == null) continue;
                TextureSwap swap = swaps.Find(s => s.makeupTexture != null && s.originalTextureName == main.name);
                if (swap == null) continue;

                renderer.GetPropertyBlock(block, i);
                block.SetTexture(MainTexId, swap.makeupTexture);
                // 影色にも同じ絵を使っている素材は、影の側にもメイクが乗るようにそろえる
                if (material.HasProperty(ShadeTexId) && material.GetTexture(ShadeTexId) == main)
                    block.SetTexture(ShadeTexId, swap.makeupTexture);
                renderer.SetPropertyBlock(block, i);
                applied.Add((renderer, i));
            }
        }
    }

    private void Clear()
    {
        foreach (var (renderer, index) in applied)
            if (renderer != null) renderer.SetPropertyBlock(null, index);
        applied.Clear();
    }
}
