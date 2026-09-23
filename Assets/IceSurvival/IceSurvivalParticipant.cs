using UnityEngine;

/// <summary>Scene adapter: gives a seated avatar a standing pose and falling physics for one round.</summary>
[DisallowMultipleComponent]
public sealed class IceSurvivalParticipant : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private Transform spawnPoint;
    [Tooltip("Stand Up clip: its final pose is held during the game.")]
    [SerializeField] private AnimationClip standingClip;
    [Tooltip("Seat movement / phone poses to suspend while the game owns this avatar.")]
    [SerializeField] private Behaviour[] restBehaviours = new Behaviour[0];
    [SerializeField, Min(0.1f)] private float bodyHeight = 1.55f;
    [SerializeField, Min(0.05f)] private float bodyRadius = 0.22f;
    [Header("Game Sound Effects")]
    [Tooltip("Jump effect played when this character leaps across an ice gap.")]
    [SerializeField] private AudioClip jumpSound;
    [SerializeField, Range(0f, 1f)] private float jumpSoundVolume = 1f;

    public bool IsInGame { get; private set; }
    private Rigidbody body;
    private AudioSource jumpAudio;
    private CapsuleCollider gameCollider;
    private Collider[] restColliders;
    private bool[] colliderEnabled;
    private bool[] behaviourEnabled;
    private Vector3 seatPosition;
    private Quaternion seatRotation;
    private bool originalKinematic, originalGravity, originalRootMotion;
    private RigidbodyConstraints originalConstraints;
    private RigidbodyInterpolation originalInterpolation;
    [SerializeField] private IceSurvivalManager board;
    private UnityEngine.AI.NavMeshAgent legacyAgent;
    private bool hasSpeed, hasJump, hasGame;
    private int observedRound = -1;
    private LineRenderer impactRing;
    private Material impactMaterial;
    private float impactAge = 1f;
    private float impactStrength;
    private bool wasAirborne;
    private float airborneSince;
    public void Configure(IceSurvivalManager owner) { board = owner; }

    private static readonly int SpeedHash = Animator.StringToHash("Speed");
    private static readonly int JumpHash = Animator.StringToHash("Jump");
    private static readonly int InIceGameHash = Animator.StringToHash("InIceGame");

    private void Awake()
    {
        seatPosition = transform.position;
        seatRotation = transform.rotation;
        if (animator == null) animator = GetComponent<Animator>();
        if (jumpSound == null)
            jumpSound = Resources.Load<AudioClip>("Sounds/action_jump");
        jumpAudio = gameObject.AddComponent<AudioSource>();
        jumpAudio.playOnAwake = false;
        // 配信画面では両キャラのジャンプを一定音量で聞かせる。
        jumpAudio.spatialBlend = 0f;
        jumpAudio.volume = 1f;
        body = GetComponent<Rigidbody>();
        if (body == null)
        {
            body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
        }
        legacyAgent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (legacyAgent != null) legacyAgent.enabled = false;
        if (board == null) board = FindFirstObjectByType<IceSurvivalManager>(FindObjectsInactive.Include);
        hasSpeed = animator != null && HasParameter(animator, SpeedHash);
        hasJump = animator != null && HasParameter(animator, JumpHash);
        hasGame = animator != null && HasParameter(animator, InIceGameHash);
        restColliders = GetComponents<Collider>();
        gameCollider = gameObject.AddComponent<CapsuleCollider>();
        gameCollider.height = bodyHeight;
        gameCollider.radius = bodyRadius;
        gameCollider.center = Vector3.up * (bodyHeight * 0.5f);
        gameCollider.sharedMaterial = new PhysicsMaterial("FrictionlessParticipant")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounciness = 0f,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        gameCollider.enabled = false;
    }

    public void EnterGame()
    {
        if (IsInGame || !isActiveAndEnabled) return;
        IsInGame = true;
        originalKinematic = body.isKinematic;
        originalGravity = body.useGravity;
        originalConstraints = body.constraints;
        originalInterpolation = body.interpolation;
        behaviourEnabled = new bool[restBehaviours.Length];
        for (int i = 0; i < restBehaviours.Length; i++)
        {
            if (restBehaviours[i] == null || restBehaviours[i] == this) continue;
            behaviourEnabled[i] = restBehaviours[i].enabled;
            restBehaviours[i].enabled = false;
        }
        colliderEnabled = new bool[restColliders.Length];
        for (int i = 0; i < restColliders.Length; i++)
        {
            if (restColliders[i] == null) continue;
            colliderEnabled[i] = restColliders[i].enabled;
            restColliders[i].enabled = false;
        }
        if (animator != null)
        {
            originalRootMotion = animator.applyRootMotion;
            animator.applyRootMotion = false;
            animator.speed = 1f;
            if (hasGame) animator.SetBool(InIceGameHash, true);
            if (hasSpeed) animator.SetFloat(SpeedHash, 0f);
            
            // ShortName と FullName の両方で検索し確実に Ice Locomotion に遷移
            int hashShort = Animator.StringToHash("Ice Locomotion");
            int hashFull = Animator.StringToHash("Base Layer.Ice Locomotion");
            if (animator.HasState(0, hashShort))
                animator.CrossFade(hashShort, 0.15f, 0);
            else if (animator.HasState(0, hashFull))
                animator.CrossFade(hashFull, 0.15f, 0);
            else if (animator.HasState(0, Animator.StringToHash("Stand Up")))
                animator.Play("Stand Up", 0, 0f);
        }
        
        // Real gravity lets the avatar fall as soon as its supporting tile disappears.
        body.isKinematic = false;
        body.useGravity = true;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        ClearVelocity();
        body.interpolation = RigidbodyInterpolation.Interpolate;
        if (spawnPoint != null)
        {
            transform.SetPositionAndRotation(spawnPoint.position, spawnPoint.rotation);
            body.position = spawnPoint.position;
            body.rotation = spawnPoint.rotation;
        }
        gameCollider.enabled = true;

        // キャラクター同士の押し合い・衝突めり込みを防止
        foreach (IceSurvivalParticipant other in FindObjectsByType<IceSurvivalParticipant>(FindObjectsSortMode.None))
        {
            if (other != this && other.gameCollider != null)
            {
                Physics.IgnoreCollision(gameCollider, other.gameCollider, true);
            }
        }
    }

    private void FixedUpdate()
    {
        if (!IsInGame || body == null) return;
        bool freeze = board != null && board.State != IceRoundState.Playing;
        if (body.isKinematic != freeze)
        {
            body.isKinematic = false;
            ClearVelocity();
            body.isKinematic = freeze;
        }
        if (board != null && observedRound != board.RoundNumber)
        {
            observedRound = board.RoundNumber;
            GetComponent<AICharacterController>()?.ResetAgent();
        }
    }
    private void Update()
    {
        UpdateImpactFeedback();
        if (!IsInGame || animator == null || !hasSpeed) return;
        AICharacterController ai = GetComponent<AICharacterController>();
        Vector3 horizontalVel = body != null ? body.linearVelocity : Vector3.zero;
        horizontalVel.y = 0f;
        bool moving = (ai != null && ai.IsMoving) || horizontalVel.magnitude > 0.4f;
        // 実際の走行速度を渡すので、低速化してもIdle/Runブレンドが自然につながる。
        float maxSpeed = ai != null ? ai.MoveSpeed : 2.4f;
        float targetSpeed = moving ? Mathf.Clamp(horizontalVel.magnitude, 0f, maxSpeed) : 0f;
        if (moving && targetSpeed < 0.15f) targetSpeed = maxSpeed * 0.55f;
        animator.SetFloat(SpeedHash, targetSpeed, 0.08f, Time.deltaTime);
    }

    public void PlayJumpAnimation()
    {
        if (IsInGame) ShowImpactRing(0.65f);
        if (IsInGame && animator != null && hasJump)
            animator.SetTrigger(JumpHash);
        if (IsInGame && jumpAudio != null && jumpSound != null)
            jumpAudio.PlayOneShot(jumpSound, jumpSoundVolume);
    }

    public void ExitGame()
    {
        if (!IsInGame) return;
        IsInGame = false;
        wasAirborne = false;
        if (impactRing != null) impactRing.enabled = false;
        gameCollider.enabled = false;
        body.isKinematic = false;
        ClearVelocity();
        body.isKinematic = originalKinematic;
        body.useGravity = originalGravity;
        body.constraints = originalConstraints;
        body.interpolation = originalInterpolation;
        transform.SetPositionAndRotation(seatPosition, seatRotation);
        body.position = seatPosition;
        body.rotation = seatRotation;
        if (animator != null)
        {
            if (hasGame) animator.SetBool(InIceGameHash, false);
            if (hasSpeed) animator.SetFloat(SpeedHash, 0f);
            animator.applyRootMotion = originalRootMotion;
            animator.speed = 1f;
            foreach (AnimatorControllerParameter parameter in animator.parameters)
                if (parameter.name == "IsDancing") animator.SetBool(parameter.nameHash, false);
            int seated = Animator.StringToHash("Base Layer.Sitting Idle");
            if (animator.HasState(0, seated))
            {
                animator.Play(seated, 0, 0f);
                animator.Update(0f);
            }
        }
        for (int i = 0; i < restColliders.Length; i++)
            if (restColliders[i] != null) restColliders[i].enabled = colliderEnabled[i];
        for (int i = 0; i < restBehaviours.Length; i++)
            if (restBehaviours[i] != null && restBehaviours[i] != this) restBehaviours[i].enabled = behaviourEnabled[i];
    }

    private static bool HasParameter(Animator target, int hash)
    {
        foreach (AnimatorControllerParameter parameter in target.parameters)
            if (parameter.nameHash == hash) return true;
        return false;
    }

    private void ShowImpactRing(float strength)
    {
        if (impactRing == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Color");
            if (shader == null) return;
            impactMaterial = new Material(shader) { name = "Ice Landing Ring" };
            GameObject ring = new GameObject("Jump Landing Ripple");
            ring.transform.SetParent(transform, false);
            impactRing = ring.AddComponent<LineRenderer>();
            impactRing.sharedMaterial = impactMaterial;
            impactRing.useWorldSpace = true;
            impactRing.loop = true;
            impactRing.positionCount = 40;
            impactRing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            impactRing.receiveShadows = false;
        }
        impactAge = 0f;
        impactStrength = strength;
        impactRing.enabled = true;
        Vector3 center = transform.position + Vector3.up * 0.04f;
        // Store a stationary origin so the ripple remains at the takeoff/landing point.
        impactOrigin = center;
    }

    private void UpdateImpactFeedback()
    {
        if (!IsInGame) return;
        AICharacterController agent = GetComponent<AICharacterController>();
        bool grounded = agent != null && agent.IsGrounded;
        if (!grounded && !wasAirborne)
        {
            wasAirborne = true;
            airborneSince = Time.time;
        }
        if (grounded && wasAirborne)
        {
            if (Time.time - airborneSince > 0.18f) ShowImpactRing(1f);
            wasAirborne = false;
        }
        if (impactRing == null || !impactRing.enabled) return;
        impactAge += Time.deltaTime;
        float t = Mathf.Clamp01(impactAge / 0.38f);
        if (t >= 1f) { impactRing.enabled = false; return; }
        float radius = Mathf.Lerp(0.15f, 0.85f * impactStrength, 1f - (1f - t) * (1f - t));
        impactRing.widthMultiplier = 0.065f * (1f - t);
        Color color = Color.Lerp(new Color(0.35f, 0.95f, 1f), new Color(0.04f, 0.18f, 0.3f), t);
        if (impactMaterial.HasProperty("_BaseColor")) impactMaterial.SetColor("_BaseColor", color);
        if (impactMaterial.HasProperty("_Color")) impactMaterial.SetColor("_Color", color);
        for (int i = 0; i < 40; i++)
        {
            float angle = i * Mathf.PI * 2f / 40f;
            impactRing.SetPosition(i, impactOrigin + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * radius);
        }
    }

    private Vector3 impactOrigin;

    private void ClearVelocity()
    {
        if (body == null || body.isKinematic) return;
#if UNITY_6000_0_OR_NEWER
        body.linearVelocity = Vector3.zero;
#else
        body.velocity = Vector3.zero;
#endif
        body.angularVelocity = Vector3.zero;
    }

    private void OnDisable() => ExitGame();
    private void OnDestroy()
    {
        if (impactMaterial != null) Destroy(impactMaterial);
        if (gameCollider != null) Destroy(gameCollider);
    }
}
