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

    [Header("斜めから見たときの対策")]
    [Tooltip("表情パーツ表示中はまぶたを閉じ、奥に隠した元の白目を肌で覆う（斜めから白目が見えるのを防ぐ）。")]
    public bool coverEyesWithEyelids = true;
    [Tooltip("表情パーツを顔の肌の範囲だけに描く（lilToonのステンシルを使用）。顔の輪郭からのはみ出しを防ぐ。")]
    public bool clipOverlayToFace = true;
    [Tooltip("配信カメラが顔の正面からこの角度以上ずれたら、表情パーツをやめて通常の目に戻す。0で無効。")]
    [Range(0f, 90f)] public float maxViewAngle = 60f;
    [Tooltip("表情パーツを顔の正面方向へ浮かせる距離（m）。閉じたまぶたや頬が表情パーツに食い込む場合に増やす。")]
    [Range(0f, 0.03f)] public float overlayForwardOffset = 0.005f;

    public int ActiveShape { get; private set; } = -1;
    private float releaseAt;
    private int eyeCloseIndex = -1;
    private int eyeExtraIndex = -1;
    private int irisHideIndex = -1;
    private int highlightHideIndex = -1;
    private bool blendShapeIndicesCached = false;

    private static int nextStencilRef = 64;
    private int stencilRef;
    private bool stencilReady;
    private Material[] overlayMaterials;
    private int requestedShape = -1;
    private bool hiddenByAngle;
    private Transform headBone;
    private Vector3 headLocalForward = Vector3.forward;
    private Vector3 overlayBaseLocalPosition;
    private bool overlayBaseCached;
    // FacialExInstaller は肌からの距離をクロエ 8mm / ルル 3mm で配置している。ルルをクロエに合わせる差分。
    private const float KuroeClearance = 0.008f;
    private const float RuruClearance = 0.003f;
    private float clearanceAdjust;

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
            stencilReady = false;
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
        EnsureStencilMaterials();
    }

    /// <summary>
    /// 顔の肌マテリアル（実行時コピー）にステンシルを書かせ、表情パーツはその範囲だけに描く。
    /// lilToon以外（ステンシル設定がない）の場合はクリップせず従来どおり表示する。
    /// </summary>
    private void EnsureStencilMaterials()
    {
        if (stencilReady || maskedFaceMaterials == null || eyeMaterials == null) return;
        stencilReady = true;

        bool clipped = false;
        if (clipOverlayToFace)
        {
            if (stencilRef == 0)
            {
                stencilRef = nextStencilRef;
                nextStencilRef = nextStencilRef >= 250 ? 64 : nextStencilRef + 1;
            }
            for (int i = 0; i < maskedFaceMaterials.Length; i++)
            {
                Material mat = maskedFaceMaterials[i];
                if (mat == null || mat == invisibleMaterial || !IsFaceSkin(mat.name) || !mat.HasProperty("_StencilRef")) continue;
                Material stencilSkin = new Material(mat) { name = mat.name + " (FacialEx Stencil)" };
                stencilSkin.SetFloat("_StencilRef", stencilRef);
                SetIfExists(stencilSkin, "_StencilComp", (float)UnityEngine.Rendering.CompareFunction.Always);
                SetIfExists(stencilSkin, "_StencilPass", (float)UnityEngine.Rendering.StencilOp.Replace);
                SetIfExists(stencilSkin, "_StencilReadMask", 255f);
                SetIfExists(stencilSkin, "_StencilWriteMask", 255f);
                maskedFaceMaterials[i] = stencilSkin;
                clipped = true;
            }
        }

        overlayMaterials = new Material[eyeMaterials.Length];
        for (int i = 0; i < eyeMaterials.Length; i++)
        {
            if (eyeMaterials[i] == null) continue;
            Material overlay = new Material(eyeMaterials[i]) { name = eyeMaterials[i].name + " (Runtime)" };
            SetIfExists(overlay, "_StencilRef", stencilRef);
            SetIfExists(overlay, "_StencilComp", clipped
                ? (float)UnityEngine.Rendering.CompareFunction.Equal
                : (float)UnityEngine.Rendering.CompareFunction.Always);
            overlayMaterials[i] = overlay;
        }
    }

    private static bool IsFaceSkin(string materialName)
    {
        return materialName.Contains("SKIN") && materialName.Contains("Face") &&
               !materialName.Contains("Eye") && !materialName.Contains("Brow") && !materialName.Contains("Mouth");
    }

    private static void SetIfExists(Material material, string property, float value)
    {
        if (material.HasProperty(property)) material.SetFloat(property, value);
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
        requestedShape = shape;
        ActiveShape = shape;
        if (hiddenByAngle)
        {
            // 横向きすぎる間は通常の目のまま。正面へ戻ったら LateUpdate で表示する。
            expressionEyes.enabled = false;
            RestoreFace();
            return;
        }
        ApplyShape(shape);
    }

    private void ApplyShape(int shape)
    {
        CacheBlendShapeIndices();
        SetupMaterialsIfNeeded();
        // まぶたを閉じて、奥へ引っ込めた元の白目を肌で覆う（斜めからのぞき込まれても見えない）。
        if (eyeCloseIndex >= 0) face.SetBlendShapeWeight(eyeCloseIndex, coverEyesWithEyelids ? 100f : 0f);
        // 配布元の手順どおり、表情パーツを使う間だけ元の目を Eye Extra で隠す。
        if (eyeExtraIndex >= 0) face.SetBlendShapeWeight(eyeExtraIndex, 100f);
        if (irisHideIndex >= 0) face.SetBlendShapeWeight(irisHideIndex, 100f);
        if (highlightHideIndex >= 0) face.SetBlendShapeWeight(highlightHideIndex, 100f);

        // まつ毛・アイライン・瞳・ハイライトを消し、白目を肌色にするマテリアル配列を適用
        if (maskedFaceMaterials != null && maskedFaceMaterials.Length == face.sharedMaterials.Length)
        {
            face.sharedMaterials = maskedFaceMaterials;
        }

        ApplyOverlayOffset();
        expressionMesh.sharedMesh = eyeShapes[shape];
        expressionEyes.sharedMaterial = overlayMaterials != null && shape < overlayMaterials.Length && overlayMaterials[shape] != null
            ? overlayMaterials[shape]
            : eyeMaterials[shape];
        expressionEyes.enabled = true;
        ActiveShape = shape;
    }

    public void ClearExpression()
    {
        if (expressionEyes != null)
        {
            expressionEyes.enabled = false;
        }
        RestoreFace();
        requestedShape = -1;
        ActiveShape = -1;
        releaseAt = 0f;
    }

    private void RestoreFace()
    {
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
    }

    private void Awake()
    {
        SetupMaterialsIfNeeded();
        CacheHeadForward();
    }

    // 元の取り付け位置を基準に、顔の正面方向へ overlayForwardOffset だけずらす（頭の子なので以後も追従する）。
    private void ApplyOverlayOffset()
    {
        if (expressionEyes == null) return;
        Transform eyes = expressionEyes.transform;
        if (!overlayBaseCached)
        {
            overlayBaseLocalPosition = eyes.localPosition;
            overlayBaseCached = true;
        }
        eyes.localPosition = overlayBaseLocalPosition;
        float offset = overlayForwardOffset + clearanceAdjust;
        if (headBone == null || offset <= 0f) return;
        eyes.position += (headBone.rotation * headLocalForward).normalized * offset;
    }

    private void CacheHeadForward()
    {
        Animator animator = GetComponentInParent<Animator>();
        if (animator == null) return;
        if (animator.name.Contains("Ruru")) clearanceAdjust = KuroeClearance - RuruClearance;
        headBone = animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Head) : null;
        // 起動時（ほぼ基本姿勢）のキャラクター正面を頭ボーンのローカル方向として覚える。
        if (headBone != null) headLocalForward = Quaternion.Inverse(headBone.rotation) * animator.transform.forward;
    }

    private void LateUpdate()
    {
        if (requestedShape < 0 || maxViewAngle <= 0f || headBone == null)
        {
            if (requestedShape < 0) hiddenByAngle = false;
            return;
        }

        Camera viewCamera = Camera.main;
        if (viewCamera == null) return;

        Vector3 faceForward = headBone.rotation * headLocalForward;
        Vector3 toCamera = viewCamera.transform.position - headBone.position;
        float angle = Vector3.Angle(faceForward, toCamera);
        // 境界付近で点滅しないよう、戻すときは少し内側でヒステリシスをかける。
        bool tooSteep = hiddenByAngle ? angle > maxViewAngle - 6f : angle > maxViewAngle;
        if (tooSteep == hiddenByAngle) return;

        hiddenByAngle = tooSteep;
        if (hiddenByAngle)
        {
            if (expressionEyes != null) expressionEyes.enabled = false;
            RestoreFace();
        }
        else
        {
            ApplyShape(requestedShape);
        }
    }

    private void OnEnable() { ClearExpression(); }
    private void OnDisable() { ClearExpression(); }
}
