using System.Collections;
using UnityEngine;

/// <summary>
/// Lets Ruru occasionally remain seated and play the phone-and-drink animation.
/// It is deliberately independent from the dance system: spoken dialogue may
/// continue over the ambient motion, while a gift dance still takes precedence.
/// </summary>
public sealed class RuruPhoneDrinkAfk : MonoBehaviour
{
    private const string AfkStateName = "Ruru Phone Drink AFK";
    private const string AfkParameterName = "IsRuruPhoneDrinkAfk";

    [Header("References")]
    public Animator animator;
    public AudioSource speechAudio;
    public AudioSource otherCharacterSpeechAudio;
    public GameObject phonePrefab;
    public GameObject drinkPrefab;
    public RuruPhoneDrinkAfkPoseSettings persistentPoseSettings;

    [Header("On / Off")]
    [Tooltip("オフの間はスマホ＋ドリンクのAFKモーションを自動再生しない（再開したい時はオンにする）。")]
    public bool enableAfk = false;

    [Header("Random timing (seconds)")]
    [Min(1f)] public float minimumInterval = 45f;
    [Min(1f)] public float maximumInterval = 90f;
    [Min(1f)] public float minimumDuration = 18f;
    [Min(1f)] public float maximumDuration = 32f;

    [Header("Dialogue behaviour")]
    [Tooltip("Keep the seated phone-and-drink motion active while either character is speaking. Gift dances still interrupt it immediately.")]
    public bool allowDuringSpeech = true;

    [Header("Phone in left hand")]
    public Vector3 phoneLocalPosition = new Vector3(0.01f, 0.025f, 0.015f);
    public Vector3 phoneLocalEulerAngles = new Vector3(90f, 0f, -90f);
    public Vector3 phoneLocalScale = new Vector3(0.01f, 0.01f, 0.01f);

    [Header("Phone mesh correction (IPhone.004)")]
    public Vector3 phoneMeshLocalPosition = new Vector3(8.71f, -3.88f, 7.03f);
    public Vector3 phoneMeshLocalEulerAngles = new Vector3(60.851f, -21.224f, -152.948f);
    public Vector3 phoneMeshLocalScale = new Vector3(5.8f, 5.8f, 5.8f);
    public Vector3 phoneGripOffset = new Vector3(0f, -0.01f, 0.01f);

    [Header("Drink can in right hand")]
    public Vector3 drinkLocalPosition = new Vector3(0f, 0.035f, 0.015f);
    public Vector3 drinkLocalEulerAngles = new Vector3(0f, 0f, 0f);
    public Vector3 drinkLocalScale = new Vector3(0.015f, 0.015f, 0.015f);
    public Vector3 drinkGripOffset = new Vector3(0f, -0.015f, 0.01f);

    [Header("Prop brightness")]
    [Range(0f, 1f)] public float propBaseColorMultiplier = 0.4f;

    private GameObject phoneInstance;
    private GameObject drinkInstance;
    private Coroutine afkRoutine;
    private float nextStartTime;
    private bool isAfkActive;
    private bool poseAdjustmentPreview;

    /// <summary>True while the Unity Inspector is holding the AFK pose for prop adjustment.</summary>
    public bool IsPoseAdjustmentPreview => poseAdjustmentPreview;

    /// <summary>True while Ruru is actively playing the seated AFK animation.</summary>
    public bool IsAfkActive => isAfkActive;

    /// <summary>
    /// 外部（ギフト受信やダンスデモ開始など）から即座にAFKを中断し、小道具を片付けて Sitting Idle へ復帰させます。
    /// </summary>
    public void InterruptAfk()
    {
        if (poseAdjustmentPreview) return;

        if (afkRoutine != null)
        {
            StopCoroutine(afkRoutine);
            afkRoutine = null;
        }

        isAfkActive = false;
        if (animator != null)
        {
            animator.SetBool(AfkParameterName, false);
            if (animator.isActiveAndEnabled && !animator.GetBool("IsDancing"))
            {
                animator.CrossFade("Sitting Idle", 0.15f, 0);
            }
        }

        HideProps();
        ScheduleNextStart();
    }

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
    }

    private void Start()
    {
        CreateHandProps();
        HideProps();
        ScheduleNextStart();
    }

    private void Update()
    {
        if (animator == null) return;

        // The editor adjustment preview deliberately owns this state until its
        // operator closes it. Do not let normal AFK timing hide the props.
        if (poseAdjustmentPreview) return;

        // AFKモーション無効時は自動開始しない。再生中にオフにされた場合も着席へ戻す。
        if (!enableAfk)
        {
            if (isAfkActive) FinishAfk();
            return;
        }

        // A dance always has precedence. Dialogue can optionally play over this
        // seated ambient motion, so Ruru may naturally keep checking her phone
        // while she or Kuroe is speaking.
        if (isAfkActive && (!CanContinueAfk() || animator.GetBool("IsDancing")))
        {
            FinishAfk();
            return;
        }

        if (!isAfkActive && Time.unscaledTime >= nextStartTime)
        {
            if (CanStartAfk())
            {
                afkRoutine = StartCoroutine(PlayAfk());
            }
            else
            {
                // Try again soon after an incompatible state (for example a dance)
                // finishes without making the effect trigger immediately on the
                // following frame.
                nextStartTime = Time.unscaledTime + Random.Range(4f, 8f);
            }
        }
    }

    private IEnumerator PlayAfk()
    {
        isAfkActive = true;
        ShowProps();
        animator.SetBool(AfkParameterName, true);

        float activationDeadline = Time.unscaledTime + 2f;
        while (!IsAfkStateActive() && Time.unscaledTime < activationDeadline)
        {
            if (!CanContinueAfk())
            {
                FinishAfk();
                yield break;
            }

            yield return null;
        }

        if (!IsAfkStateActive())
        {
            Debug.LogWarning("Ruru AFK animation could not enter its Animator state. Returning to Sitting Idle.", this);
            FinishAfk();
            yield break;
        }

        float endTime = Time.unscaledTime + Random.Range(
            Mathf.Min(minimumDuration, maximumDuration),
            Mathf.Max(minimumDuration, maximumDuration));

        while (Time.unscaledTime < endTime)
        {
            if (!CanContinueAfk())
            {
                FinishAfk();
                yield break;
            }

            yield return null;
        }

        FinishAfk();
    }

    private bool CanStartAfk()
    {
        if (animator == null || !animator.isActiveAndEnabled) return false;
        if (animator.GetBool("IsDancing") || animator.IsInTransition(0)) return false;
        if (!allowDuringSpeech)
        {
            if (speechAudio != null && speechAudio.isPlaying) return false;
            if (otherCharacterSpeechAudio != null && otherCharacterSpeechAudio.isPlaying) return false;
        }

        return animator.GetCurrentAnimatorStateInfo(0).IsName("Sitting Idle");
    }

    private bool CanContinueAfk()
    {
        if (animator == null || !animator.isActiveAndEnabled || animator.GetBool("IsDancing"))
            return false;

        if (allowDuringSpeech) return true;
        return (speechAudio == null || !speechAudio.isPlaying) &&
               (otherCharacterSpeechAudio == null || !otherCharacterSpeechAudio.isPlaying);
    }

    private bool IsAfkStateActive()
    {
        if (animator == null) return false;

        if (animator.GetCurrentAnimatorStateInfo(0).IsName(AfkStateName)) return true;
        return animator.IsInTransition(0) && animator.GetNextAnimatorStateInfo(0).IsName(AfkStateName);
    }

    private void FinishAfk()
    {
        if (!isAfkActive && afkRoutine == null) return;

        isAfkActive = false;
        if (animator != null) animator.SetBool(AfkParameterName, false);
        HideProps();
        afkRoutine = null;
        ScheduleNextStart();
    }

    private void ScheduleNextStart()
    {
        nextStartTime = Time.unscaledTime + Random.Range(
            Mathf.Min(minimumInterval, maximumInterval),
            Mathf.Max(minimumInterval, maximumInterval));
    }

    private void CreateHandProps()
    {
        if (animator == null) return;

        if (phoneInstance == null && phonePrefab != null)
        {
            phoneInstance = CreateProp(phonePrefab, HumanBodyBones.LeftHand,
                phoneLocalPosition, phoneLocalEulerAngles, phoneLocalScale, "Ruru AFK Phone");
            ApplyPhoneMeshTransform();
            if (!HasSavedPose()) CenterPropGeometryOnGrip(phoneInstance, phoneGripOffset);
            ToneDownPropMaterials(phoneInstance);
        }

        if (drinkInstance == null && drinkPrefab != null)
        {
            drinkInstance = CreateProp(drinkPrefab, HumanBodyBones.RightHand,
                drinkLocalPosition, drinkLocalEulerAngles, drinkLocalScale, "Ruru AFK Drink");
            if (!HasSavedPose()) CenterPropGeometryOnGrip(drinkInstance, drinkGripOffset);
            ToneDownPropMaterials(drinkInstance);
        }

        ApplySavedPose();
    }

    private GameObject CreateProp(GameObject prefab, HumanBodyBones handBone, Vector3 localPosition,
        Vector3 localEulerAngles, Vector3 localScale, string instanceName)
    {
        Transform hand = animator.GetBoneTransform(handBone);
        if (hand == null)
        {
            Debug.LogWarning($"Ruru AFK prop could not find {handBone} on the humanoid avatar.", this);
            return null;
        }

        GameObject instance = Instantiate(prefab, hand);
        instance.name = instanceName;
        Transform propTransform = instance.transform;
        propTransform.localPosition = localPosition;
        propTransform.localRotation = Quaternion.Euler(localEulerAngles);
        propTransform.localScale = localScale;
        return instance;
    }

    private void ApplyPhoneMeshTransform()
    {
        if (phoneInstance == null) return;

        Transform phoneMesh = FindChildRecursively(phoneInstance.transform, "IPhone.004");
        if (phoneMesh == null)
        {
            Debug.LogWarning("Ruru AFK phone mesh 'IPhone.004' was not found.", this);
            return;
        }

        phoneMesh.localPosition = phoneMeshLocalPosition;
        phoneMesh.localRotation = Quaternion.Euler(phoneMeshLocalEulerAngles);
        phoneMesh.localScale = phoneMeshLocalScale;
    }

    private void ToneDownPropMaterials(GameObject prop)
    {
        if (prop == null) return;

        foreach (Renderer renderer in prop.GetComponentsInChildren<Renderer>(true))
        {
            // Renderer.materials deliberately creates per-instance materials, so the
            // original imported prop assets and any other scene object stay unchanged.
            foreach (Material material in renderer.materials)
            {
                if (material == null) continue;

                if (material.HasProperty("_EmissionColor"))
                {
                    material.SetColor("_EmissionColor", Color.black);
                    material.DisableKeyword("_EMISSION");
                }

                if (material.HasProperty("_EmissiveColor"))
                {
                    material.SetColor("_EmissiveColor", Color.black);
                }

                MultiplyMaterialColor(material, "_BaseColor");
                MultiplyMaterialColor(material, "_Color");
            }
        }
    }

    private void CenterPropGeometryOnGrip(GameObject prop, Vector3 gripOffset)
    {
        if (prop == null) return;

        Renderer[] renderers = prop.GetComponentsInChildren<Renderer>(true);
        bool hasBounds = false;
        Bounds combinedBounds = default;
        foreach (Renderer renderer in renderers)
        {
            if (renderer == null) continue;
            if (!hasBounds)
            {
                combinedBounds = renderer.bounds;
                hasBounds = true;
            }
            else
            {
                combinedBounds.Encapsulate(renderer.bounds);
            }
        }

        if (!hasBounds) return;

        Transform propTransform = prop.transform;
        Vector3 centreInPropSpace = propTransform.InverseTransformPoint(combinedBounds.center);
        Vector3 centreInHandSpace = propTransform.localRotation *
            Vector3.Scale(propTransform.localScale, centreInPropSpace);
        propTransform.localPosition += gripOffset - centreInHandSpace;
    }

    private void MultiplyMaterialColor(Material material, string propertyName)
    {
        if (!material.HasProperty(propertyName)) return;

        Color color = material.GetColor(propertyName);
        color.r *= propBaseColorMultiplier;
        color.g *= propBaseColorMultiplier;
        color.b *= propBaseColorMultiplier;
        material.SetColor(propertyName, color);
    }

    private static Transform FindChildRecursively(Transform parent, string childName)
    {
        if (parent == null) return null;
        if (parent.name == childName) return parent;

        for (int index = 0; index < parent.childCount; index++)
        {
            Transform match = FindChildRecursively(parent.GetChild(index), childName);
            if (match != null) return match;
        }

        return null;
    }

    /// <summary>Called by the editor helper immediately before leaving Play Mode.</summary>
    public bool SaveCurrentPropTransforms()
    {
        if (persistentPoseSettings == null || phoneInstance == null || drinkInstance == null) return false;

        Transform phoneMesh = FindChildRecursively(phoneInstance.transform, "IPhone.004");
        if (phoneMesh == null) return false;

        persistentPoseSettings.phoneRootLocalPosition = phoneInstance.transform.localPosition;
        persistentPoseSettings.phoneRootLocalEulerAngles = phoneInstance.transform.localEulerAngles;
        persistentPoseSettings.phoneRootLocalScale = phoneInstance.transform.localScale;
        persistentPoseSettings.phoneMeshLocalPosition = phoneMesh.localPosition;
        persistentPoseSettings.phoneMeshLocalEulerAngles = phoneMesh.localEulerAngles;
        persistentPoseSettings.phoneMeshLocalScale = phoneMesh.localScale;
        persistentPoseSettings.drinkRootLocalPosition = drinkInstance.transform.localPosition;
        persistentPoseSettings.drinkRootLocalEulerAngles = drinkInstance.transform.localEulerAngles;
        persistentPoseSettings.drinkRootLocalScale = drinkInstance.transform.localScale;
        persistentPoseSettings.hasSavedPose = true;

#if UNITY_EDITOR
        UnityEditor.EditorUtility.SetDirty(persistentPoseSettings);
        UnityEditor.AssetDatabase.SaveAssets();
#endif
        return true;
    }

    /// <summary>
    /// Opens a stable AFK-pose preview for authoring hand-prop transforms in
    /// the Unity Inspector. This is intentionally Play Mode only.
    /// </summary>
    public void BeginPoseAdjustmentPreview()
    {
        if (!Application.isPlaying || animator == null) return;

        if (afkRoutine != null)
        {
            StopCoroutine(afkRoutine);
            afkRoutine = null;
        }

        CreateHandProps();
        // A fresh install first uses the automatic geometry-centering result as
        // the editable baseline, then all subsequent Inspector edits persist.
        if (!HasSavedPose()) SaveCurrentPropTransforms();

        poseAdjustmentPreview = true;
        isAfkActive = true;
        ShowProps();
        animator.SetBool(AfkParameterName, true);
    }

    /// <summary>Applies the persisted Inspector values to the live props.</summary>
    public void ApplyPoseSettingsNow()
    {
        CreateHandProps();
        ApplySavedPose();
    }

    /// <summary>Closes the authoring preview and returns to normal AFK timing.</summary>
    public void EndPoseAdjustmentPreview()
    {
        if (!poseAdjustmentPreview) return;
        poseAdjustmentPreview = false;
        isAfkActive = false;
        if (animator != null) animator.SetBool(AfkParameterName, false);
        HideProps();
        ScheduleNextStart();
    }

    private bool HasSavedPose()
    {
        return persistentPoseSettings != null && persistentPoseSettings.hasSavedPose;
    }

    private void ApplySavedPose()
    {
        if (!HasSavedPose() || phoneInstance == null || drinkInstance == null) return;

        phoneInstance.transform.localPosition = persistentPoseSettings.phoneRootLocalPosition;
        phoneInstance.transform.localRotation = Quaternion.Euler(persistentPoseSettings.phoneRootLocalEulerAngles);
        phoneInstance.transform.localScale = persistentPoseSettings.phoneRootLocalScale;

        Transform phoneMesh = FindChildRecursively(phoneInstance.transform, "IPhone.004");
        if (phoneMesh != null)
        {
            phoneMesh.localPosition = persistentPoseSettings.phoneMeshLocalPosition;
            phoneMesh.localRotation = Quaternion.Euler(persistentPoseSettings.phoneMeshLocalEulerAngles);
            phoneMesh.localScale = persistentPoseSettings.phoneMeshLocalScale;
        }

        drinkInstance.transform.localPosition = persistentPoseSettings.drinkRootLocalPosition;
        drinkInstance.transform.localRotation = Quaternion.Euler(persistentPoseSettings.drinkRootLocalEulerAngles);
        drinkInstance.transform.localScale = persistentPoseSettings.drinkRootLocalScale;
    }

    private void ShowProps()
    {
        CreateHandProps();
        if (phoneInstance != null) phoneInstance.SetActive(true);
        if (drinkInstance != null) drinkInstance.SetActive(true);
    }

    private void HideProps()
    {
        if (phoneInstance != null) phoneInstance.SetActive(false);
        if (drinkInstance != null) drinkInstance.SetActive(false);
    }

    private void OnDisable()
    {
        if (afkRoutine != null) StopCoroutine(afkRoutine);
        if (animator != null) animator.SetBool(AfkParameterName, false);
        HideProps();
        isAfkActive = false;
        poseAdjustmentPreview = false;
        afkRoutine = null;
    }

    private void OnDestroy()
    {
        if (animator != null) animator.SetBool(AfkParameterName, false);
    }
}
