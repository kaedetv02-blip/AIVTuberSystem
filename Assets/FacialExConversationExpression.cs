using UnityEngine;

/// <summary>Head-mounted FacialEx eyes, driven by the same emotion as the spoken line.</summary>
[DisallowMultipleComponent]
public sealed class FacialExConversationExpression : MonoBehaviour
{
    public SkinnedMeshRenderer face;
    public MeshRenderer expressionEyes;
    public MeshFilter expressionMesh;
    public Mesh[] eyeShapes;
    public Material[] eyeMaterials;
    public Material invisibleMaterial;
    public Material[] normalFaceMaterials;
    public Material[] maskedFaceMaterials;

    [Tooltip("FacialEx blendshape index. -1 keeps the original VRoid expression.")]
    // 表情名ではなく実際の見た目に合わせて、会話での意味を割り当てる。
    // 01: かわいい閉じ目（納得・肯定）、02: 丸目（軽い戸惑い）、
    // 03: ぐるぐる目（本気で困った場面）。04 は会話には使わない。
    public int joyShape = 0;
    public int funShape = 1;
    // 怒りは既存のVRM Angry を優先し、コミカルな追加目元は重ねない。
    public int angryShape = -1;
    public int sorrowShape = 2;
    [Min(0f)] public float releaseDelay = 0.2f;

    public int ActiveShape { get; private set; } = -1;
    private float releaseAt;
    private int eyeCloseIndex = -1;
    private int eyeExtraIndex = -1;
    private int irisHideIndex = -1;
    private int highlightHideIndex = -1;
    private bool blendShapeIndicesCached = false;

    private void CacheBlendShapeIndices()
    {
        if (blendShapeIndicesCached || face == null || face.sharedMesh == null) return;
        eyeCloseIndex = face.sharedMesh.GetBlendShapeIndex("Fcl_EYE_Close");
        eyeExtraIndex = face.sharedMesh.GetBlendShapeIndex("Fcl_EYE_Extra");
        irisHideIndex = face.sharedMesh.GetBlendShapeIndex("Fcl_EYE_Iris_Hide");
        highlightHideIndex = face.sharedMesh.GetBlendShapeIndex("Fcl_EYE_Highlight_Hide");
        blendShapeIndicesCached = true;
    }

    public void SetupMaterialsIfNeeded(bool force = false)
    {
        if (face == null) return;
        if (force || normalFaceMaterials == null || normalFaceMaterials.Length != face.sharedMaterials.Length)
        {
            normalFaceMaterials = face.sharedMaterials;
        }
        bool needRebuild = force || maskedFaceMaterials == null || maskedFaceMaterials.Length != normalFaceMaterials.Length;
        if (!needRebuild && invisibleMaterial != null)
        {
            // 以前の版で保存されたマテリアル配列も更新する。白目はVRoid固有の
            // 色と陰影を維持し、アイライン・瞳・眉だけを隠す。
            for (int i = 0; i < normalFaceMaterials.Length; i++)
            {
                var mat = normalFaceMaterials[i];
                if (mat == null) continue;
                string matName = mat.name;
                bool shouldBeInvisible = matName.Contains("Eyeline") || matName.Contains("EyeLine") ||
                    matName.Contains("EyeLash") || matName.Contains("EyeIris") ||
                    matName.Contains("EyeHighlight") || matName.Contains("FaceBrow") ||
                    matName.Contains("Eyebrow");
                if (shouldBeInvisible && maskedFaceMaterials[i] != invisibleMaterial)
                {
                    needRebuild = true;
                    break;
                }
            }
        }

        if (needRebuild)
        {
            maskedFaceMaterials = (Material[])normalFaceMaterials.Clone();
            for (int i = 0; i < maskedFaceMaterials.Length; i++)
            {
                var mat = maskedFaceMaterials[i];
                if (mat == null) continue;
                string matName = mat.name;
                // FacialEx の絵柄と重なる元の目元を不可視にする。FaceBrow も
                // 表情によっては目元へ下がり、赤いアイラインのように見えるため隠す。
                if (matName.Contains("Eyeline") || matName.Contains("EyeLine") || matName.Contains("EyeLash") ||
                    matName.Contains("EyeIris") || matName.Contains("EyeHighlight") ||
                    matName.Contains("FaceBrow") || matName.Contains("Eyebrow"))
                {
                    if (invisibleMaterial != null)
                    {
                        maskedFaceMaterials[i] = invisibleMaterial;
                    }
                }
            }
        }
    }

    public int ShapeForEmotion(string emotion)
    {
        switch (emotion)
        {
            case "Joy": return joyShape;
            case "Fun": return funShape;
            case "Surprised": return funShape;
            case "Angry": return angryShape;
            case "Sorrow": return sorrowShape;
            default: return -1;
        }
    }

    public void SetConversationState(bool speaking, string emotion, bool expressionsEnabled)
    {
        if (!isActiveAndEnabled || !expressionsEnabled) { ClearExpression(); return; }
        int shape = ShapeForEmotion(emotion);
        if (speaking && shape >= 0)
        {
            releaseAt = Time.unscaledTime + releaseDelay;
            ShowShape(shape);
        }
        else if (speaking && shape < 0)
        {
            ClearExpression();
        }
        else if (Time.unscaledTime >= releaseAt)
        {
            ClearExpression();
        }
    }

    public void ShowShape(int shape)
    {
        if (face == null || expressionEyes == null || expressionMesh == null || eyeShapes == null || eyeMaterials == null) return;
        if (shape < 0 || shape >= eyeShapes.Length || shape >= eyeMaterials.Length)
        {
            ClearExpression();
            return;
        }
        CacheBlendShapeIndices();
        SetupMaterialsIfNeeded();

        // 目は閉じず（Fcl_EYE_Closeは0のまま）、瞳とハイライトのみ隠す
        if (eyeCloseIndex >= 0) face.SetBlendShapeWeight(eyeCloseIndex, 0f);
        // 配布元の手順どおり、表情パーツを使う間だけ元の目を Eye Extra で隠す。
        if (eyeExtraIndex >= 0) face.SetBlendShapeWeight(eyeExtraIndex, 100f);
        if (irisHideIndex >= 0) face.SetBlendShapeWeight(irisHideIndex, 100f);
        if (highlightHideIndex >= 0) face.SetBlendShapeWeight(highlightHideIndex, 100f);

        // まつ毛・アイライン・瞳・ハイライトを消し、白目を肌色にするマテリアル配列を適用
        if (maskedFaceMaterials != null && maskedFaceMaterials.Length == face.sharedMaterials.Length)
        {
            face.sharedMaterials = maskedFaceMaterials;
        }

        expressionMesh.sharedMesh = eyeShapes[shape];
        expressionEyes.sharedMaterial = eyeMaterials[shape];
        expressionEyes.enabled = true;
        ActiveShape = shape;
    }

    public void ClearExpression()
    {
        if (expressionEyes != null)
        {
            expressionEyes.enabled = false;
        }
        if (face != null && face.sharedMesh != null)
        {
            CacheBlendShapeIndices();
            if (eyeCloseIndex >= 0) face.SetBlendShapeWeight(eyeCloseIndex, 0f);
            if (eyeExtraIndex >= 0) face.SetBlendShapeWeight(eyeExtraIndex, 0f);
            if (irisHideIndex >= 0) face.SetBlendShapeWeight(irisHideIndex, 0f);
            if (highlightHideIndex >= 0) face.SetBlendShapeWeight(highlightHideIndex, 0f);

            // 通常のマテリアル配列に復帰
            if (normalFaceMaterials != null && normalFaceMaterials.Length == face.sharedMaterials.Length)
            {
                face.sharedMaterials = normalFaceMaterials;
            }
        }
        ActiveShape = -1;
        releaseAt = 0f;
    }

    private void Awake()
    {
        SetupMaterialsIfNeeded();
    }

    private void OnEnable() { ClearExpression(); }
    private void OnDisable() { ClearExpression(); }
}
