using UnityEngine;

/// <summary>
/// Hex-A-Goneサバイバル用 AIキャラクターコントローラー。
/// タイル上を決して立ち止まらず走り抜け、タイルの継ぎ目や段差でも停止しない連続移動AI。
/// </summary>
[DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
public sealed class AICharacterController : MonoBehaviour
{
    [SerializeField] private IceSurvivalManager board;
    [Header("Movement")]
    [SerializeField, Min(0.1f)] private float moveSpeed = 2.7f;
    [SerializeField, Min(0.02f)] private float reactionTime = 0.12f;
    [SerializeField, Min(0.1f)] private float jumpHeight = 1.1f;
    [SerializeField, Min(0f)] private float jumpForwardBoost = 2.0f;
    [Header("Decision Personality")]
    [SerializeField, Range(-1f, 1f)] private float lateralPreference;
    [SerializeField, Range(0f, 0.35f)] private float decisionOffset;

    private Rigidbody body;
    private IceSurvivalParticipant participant;
    private Vector3 currentTargetPos;
    private bool hasTarget;
    private float nextRetargetTime, jumpUntil, targetDeadline;
    private float lastGroundedTime;
    private Vector3 lastTrackedPos;
    private float lastProgressTime;
    private int playerIndex = -1;
    private readonly RaycastHit[] hits = new RaycastHit[16];
    private readonly Collider[] overlapCols = new Collider[16];
    private ParticleSystem runDust;
    private Material runDustMaterial;
    private Texture2D runDustTexture;
    private Transform leftFoot, rightFoot;
    private bool dustActive, nextDustLeft = true;
    private Vector3 dustLastPosition;
    private float dustTravel;
    private const float DustStepDistance = 0.7f;

    public bool IsGrounded { get; private set; }
    public bool IsJumping => Time.time < jumpUntil;
    public bool IsMoving => !body.isKinematic && !IsStunned;
    public float MoveSpeed => moveSpeed;
    public float StunnedUntil { get; set; }
    public bool IsStunned => Time.time < StunnedUntil;

    public void Configure(IceSurvivalManager owner) => board = owner;

    /// <summary>プレイヤーごとの進路の癖を設定する。負値は左寄り、正値は右寄りに安全地帯を選ぶ。</summary>
    public void SetMovementPersonality(float lateralBias, float retargetOffset)
    {
        lateralPreference = Mathf.Clamp(lateralBias, -1f, 1f);
        decisionOffset = Mathf.Clamp(retargetOffset, 0f, 0.35f);
    }

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        participant = GetComponent<IceSurvivalParticipant>();
        if (board == null) board = FindFirstObjectByType<IceSurvivalManager>(FindObjectsInactive.Include);
        ResolvePlayerIndex();

        // タイル継ぎ目での引っ掛かりをゼロにする摩擦ゼロ物理マテリアルを適用
        PhysicsMaterial frictionless = new PhysicsMaterial("CharacterFrictionless")
        {
            dynamicFriction = 0f,
            staticFriction = 0f,
            frictionCombine = PhysicsMaterialCombine.Minimum,
            bounciness = 0f,
            bounceCombine = PhysicsMaterialCombine.Minimum
        };
        foreach (Collider col in GetComponentsInChildren<Collider>())
        {
            col.sharedMaterial = frictionless;
        }
        CreateRunDust();
    }

    public void ResetAgent()
    {
        hasTarget = false;
        nextRetargetTime = jumpUntil = StunnedUntil = 0f;
        targetDeadline = 0f;
        lastProgressTime = Time.time;
        lastTrackedPos = transform.position;
        dustActive = false;
        dustTravel = 0f;
        dustLastPosition = transform.position;
        nextDustLeft = true;
        if (runDust != null) runDust.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void ResolvePlayerIndex()
    {
        if (board == null) return;
        Transform root = transform.root;
        for (int i = 0; i < 2; i++)
        {
            Transform player = board.GetCharacter(i);
            if (player == transform || player == root || (player != null && transform.IsChildOf(player)))
            {
                playerIndex = i;
                return;
            }
        }
    }

    private void OnDisable()
    {
        ResetAgent();
        SetDustActive(false);
    }

    private void OnDestroy()
    {
        if (runDustMaterial != null) Destroy(runDustMaterial);
        if (runDustTexture != null) Destroy(runDustTexture);
    }

    private void FixedUpdate()
    {
        if (board == null || !board.IsRunning || board.State != IceRoundState.Playing ||
            participant == null || !participant.IsInGame || body.isKinematic)
        {
            SetDustActive(false);
            return;
        }
        if (playerIndex < 0) ResolvePlayerIndex();

        // スタン中は水平速度を減衰
        if (IsStunned)
        {
            SetDustActive(false);
            Vector3 sv = body.linearVelocity;
            sv.x *= 0.5f; sv.z *= 0.5f;
            body.linearVelocity = sv;
            return;
        }

        // --- 接地判定（SphereCast ＋ OverlapSphere ＋ 下方Probe） ---
        bool rawGrounded = false;
        int hitCount = Physics.SphereCastNonAlloc(body.position + Vector3.up * 0.35f, 0.16f, Vector3.down, hits, 0.55f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hitCount; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col.transform.root == transform.root) continue;
            if ((board != null && board.IsSupportedCollider(col)) || col.name.StartsWith("HexTile"))
            {
                rawGrounded = true;
                break;
            }
        }

        if (!rawGrounded)
        {
            int oCount = Physics.OverlapSphereNonAlloc(body.position + Vector3.up * 0.12f, 0.30f, overlapCols, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < oCount; i++)
            {
                Collider col = overlapCols[i];
                if (col == null || col.transform.root == transform.root) continue;
                if ((board != null && board.IsSupportedCollider(col)) || col.name.StartsWith("HexTile"))
                {
                    rawGrounded = true;
                    break;
                }
            }
        }

        if (rawGrounded)
        {
            lastGroundedTime = Time.time;
            IsGrounded = true;
        }
        else
        {
            // タイルの微小な継ぎ目通過時のコヨーテタイム（0.20秒）
            IsGrounded = Time.time - lastGroundedTime < 0.20f;
        }

        Vector3 velocity = body.linearVelocity;

        // --- フィールド境界の幾何情報 ---
        Vector3 arenaCenter = board != null ? board.transform.position : Vector3.zero;
        Vector3 toChar = body.position - arenaCenter;
        toChar.y = 0f;
        float distFromCenter = toChar.magnitude;
        float maxRadius = board != null ? board.ArenaRadius : 4.6f;

        // --- フィールド境界の絶対クランプ（壁抜け・大爆発による外周脱出の100%防止） ---
        if (distFromCenter > maxRadius - 0.05f && distFromCenter > 0.01f)
        {
            Vector3 clampedPos = arenaCenter + toChar.normalized * (maxRadius - 0.05f);
            body.position = new Vector3(clampedPos.x, body.position.y, clampedPos.z);
            if (Vector3.Dot(velocity, toChar) > 0f)
            {
                velocity -= Vector3.Project(velocity, toChar);
            }
        }

        // --- 空中（落下または大ジャンプ中）の誘導 ---
        if (!IsGrounded && !rawGrounded)
        {
            SetDustActive(false);
            // 落下中も下層の安全タイルに向かって水平気流制御（着地直後から即座に走れるようにする）
            Vector3 airOffset = currentTargetPos - body.position;
            airOffset.y = 0f;
            if (airOffset.sqrMagnitude > 0.04f)
            {
                Vector3 airDir = airOffset.normalized;

                // 外周付近なら空中でも内側へ修正
                if (distFromCenter > maxRadius - 0.75f && distFromCenter > 0.01f)
                {
                    Vector3 inwardAir = -toChar.normalized;
                    airDir = Vector3.Slerp(airDir, inwardAir, 0.7f).normalized;
                }

                float airSpeed = moveSpeed * (IsJumping ? 1.25f : 0.85f);
                float steeringAcceleration = IsJumping ? 4f : 20f;
                Vector3 targetAirVel = airDir * airSpeed;
                velocity.x = Mathf.MoveTowards(velocity.x, targetAirVel.x, steeringAcceleration * Time.fixedDeltaTime);
                velocity.z = Mathf.MoveTowards(velocity.z, targetAirVel.z, steeringAcceleration * Time.fixedDeltaTime);
                if (airDir.sqrMagnitude > 0.01f)
                {
                    body.MoveRotation(Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(airDir), 540f * Time.fixedDeltaTime));
                }
            }
            body.linearVelocity = velocity;
            return;
        }

        // --- スタック検知（壁や角に引っかかって進まない場合の自動脱出） ---
        float movedDist = Vector2.Distance(new Vector2(body.position.x, body.position.z), new Vector2(lastTrackedPos.x, lastTrackedPos.z));
        if (movedDist > 0.12f)
        {
            lastTrackedPos = body.position;
            lastProgressTime = Time.time;
        }
        bool isStuck = Time.time - lastProgressTime > 0.45f;

        // --- 目標地点の算出と連続走行ウェイポイント更新 ---
        Vector3 offset = currentTargetPos - body.position;
        offset.y = 0f;
        float distToTarget = offset.magnitude;

        // 到着直前（0.75m以内）または時間切れ・スタック時に次のタイルへシームレスに更新
        bool targetBecameUnsafe = hasTarget && board != null && !board.IsSafeMoveTarget(currentTargetPos);
        bool shouldRetarget = !hasTarget || targetBecameUnsafe || distToTarget < 0.75f || Time.time >= targetDeadline || isStuck;

        if (shouldRetarget && Time.time >= nextRetargetTime)
        {
            // 前回の進行方向を渡すことで、毎回ランダムに折り返さず、危険地帯から連続して退避する。
            Vector3 heading = velocity;
            heading.y = 0f;
            if (heading.sqrMagnitude < 0.04f) heading = transform.forward;
            Vector3 nextTarget = board != null
                ? board.GetNextMoveTarget(body.position, heading, lateralPreference, GetSafeJumpDistance(), playerIndex)
                : body.position + transform.forward * 2f;
            currentTargetPos = nextTarget;
            hasTarget = true;
            nextRetargetTime = Time.time + reactionTime + decisionOffset;
            targetDeadline = Time.time + 1.65f + decisionOffset;
            if (isStuck) lastProgressTime = Time.time;

            offset = currentTargetPos - body.position;
            offset.y = 0f;
            distToTarget = offset.magnitude;
        }

        // 移動ベクトルの算出（目標が直下や至近の場合は前方またはアリーナ中心へ推進）
        Vector3 moveDir;
        if (distToTarget > 0.15f)
        {
            moveDir = offset / distToTarget;
        }
        else
        {
            // 目標とほぼ重なっている場合、アリーナ中心方向へ向かって走り抜ける
            Vector3 toCenter = arenaCenter - body.position;
            toCenter.y = 0f;
            moveDir = toCenter.sqrMagnitude > 0.2f ? toCenter.normalized : transform.forward;
        }

        // --- 外周接近時の内側旋回バイアス（境界手前0.85mからアリーナ中心方向へ舵取り） ---
        if (distFromCenter > maxRadius - 0.85f && distFromCenter > 0.01f)
        {
            Vector3 inwardDir = -toChar.normalized;
            float edgeWeight = Mathf.InverseLerp(maxRadius - 0.85f, maxRadius - 0.05f, distFromCenter);
            moveDir = Vector3.Slerp(moveDir, inwardDir, edgeWeight * 0.88f).normalized;
        }

        // --- 穴の飛び越えジャンプ判定（隣接タイル間はジャンプ不要で滑らかに走る。離れたタイルへの跳躍時のみジャンプ） ---
        bool jumpingOutward = distFromCenter > maxRadius - 1.1f && Vector3.Dot(moveDir, toChar) > 0.2f;
        Vector3 forwardProbe = body.position + moveDir * 0.95f + Vector3.up * 0.25f;
        bool holeAhead = !Physics.Raycast(forwardProbe, Vector3.down, 0.85f, ~0, QueryTriggerInteraction.Ignore);
        float safeJumpDistance = GetSafeJumpDistance();
        bool targetIsReachable = distToTarget <= safeJumpDistance;
        bool shouldLeapGap = holeAhead && distToTarget >= 2.0f && targetIsReachable && !jumpingOutward;
        bool shouldUnstick = isStuck && distToTarget > 1.2f && targetIsReachable && !jumpingOutward;

        // 足場が崩れて移動先だけが遠くなった場合は、届かないジャンプをせず即座に再探索する。
        if (holeAhead && !targetIsReachable)
        {
            hasTarget = false;
            nextRetargetTime = 0f;
        }

        if (IsGrounded && (shouldLeapGap || shouldUnstick) && Time.time >= jumpUntil)
        {
            velocity.y = Mathf.Sqrt(2f * Mathf.Abs(Physics.gravity.y) * jumpHeight);
            Vector3 horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z) + moveDir * jumpForwardBoost;
            float maxJumpSpeed = moveSpeed * 1.8f;
            if (horizontalVelocity.magnitude > maxJumpSpeed)
                horizontalVelocity = horizontalVelocity.normalized * maxJumpSpeed;
            velocity.x = horizontalVelocity.x;
            velocity.z = horizontalVelocity.z;
            jumpUntil = Time.time + 0.85f;
            participant?.PlayJumpAnimation();
        }

        // --- 連続走行物理（決して速度を0に落とさず、常にフルスピードで走り抜ける） ---
        Vector3 desiredVel = moveDir * moveSpeed;
        velocity.x = Mathf.MoveTowards(velocity.x, desiredVel.x, 40f * Time.fixedDeltaTime);
        velocity.z = Mathf.MoveTowards(velocity.z, desiredVel.z, 40f * Time.fixedDeltaTime);

        if (moveDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(moveDir);
            body.MoveRotation(Quaternion.RotateTowards(body.rotation, targetRot, 720f * Time.fixedDeltaTime));
        }

        body.linearVelocity = velocity;
        SetDustActive(rawGrounded && Mathf.Abs(velocity.y) < 0.8f &&
                      new Vector2(velocity.x, velocity.z).sqrMagnitude > 0.2f);
    }

    private float GetSafeJumpDistance()
    {
        float gravity = Mathf.Max(0.01f, Mathf.Abs(Physics.gravity.y));
        float takeoffSpeed = Mathf.Sqrt(2f * gravity * jumpHeight);
        float airTime = (2f * takeoffSpeed) / gravity;
        float horizontalSpeed = Mathf.Min(moveSpeed * 1.8f, moveSpeed + jumpForwardBoost);
        // 着地点の中心から外れる余地、フレーム遅延、タイル端部を見込み15%の安全余白を設ける。
        return Mathf.Max(1.5f, (horizontalSpeed * airTime - 0.55f) * 0.85f);
    }

    private void CreateRunDust()
    {
        GameObject dustObject = new GameObject("Run Foot Dust");
        dustObject.transform.SetParent(transform, false);
        dustObject.transform.localPosition = new Vector3(0f, 0.06f, 0f);
        runDust = dustObject.AddComponent<ParticleSystem>();
        runDust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = runDust.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.7f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.18f);
        main.startRotation = new ParticleSystem.MinMaxCurve(-Mathf.PI, Mathf.PI);
        main.startColor = new Color(0.78f, 0.86f, 0.9f, 0.38f);
        main.maxParticles = 96;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Shape;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;

        ParticleSystem.EmissionModule emission = runDust.emission;
        emission.rateOverTime = 0f;
        emission.rateOverDistance = 0f;
        ParticleSystem.ShapeModule shape = runDust.shape;
        shape.enabled = false;
        var size = runDust.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.55f), new Keyframe(0.3f, 1f), new Keyframe(1f, 1.8f)));
        var color = runDust.colorOverLifetime;
        color.enabled = true;
        Gradient fade = new Gradient();
        fade.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f),
                    new GradientAlphaKey(0.45f, 0.45f), new GradientAlphaKey(0f, 1f) });
        color.color = fade;
        var rotation = runDust.rotationOverLifetime;
        rotation.enabled = true;
        rotation.z = new ParticleSystem.MinMaxCurve(-0.65f, 0.65f);
        var limit = runDust.limitVelocityOverLifetime;
        limit.enabled = true;
        limit.limit = 0.35f;
        limit.dampen = 0.15f;

        Animator animator = GetComponent<Animator>();
        if (animator != null && animator.isHuman)
        {
            leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
            rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);
        }
        dustLastPosition = transform.position;
        ParticleSystemRenderer renderer = runDust.GetComponent<ParticleSystemRenderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (renderer != null && shader != null)
        {
            runDustMaterial = new Material(shader) { name = "Ice Survival Foot Dust" };
            runDustTexture = CreateDustTexture();
            runDustMaterial.SetTexture("_BaseMap", runDustTexture);
            runDustMaterial.SetColor("_BaseColor", Color.white);
            runDustMaterial.SetFloat("_Surface", 1f);
            runDustMaterial.SetFloat("_Blend", 0f);
            runDustMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            runDustMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            runDustMaterial.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            runDustMaterial.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            runDustMaterial.SetFloat("_ZWrite", 0f);
            runDustMaterial.SetFloat("_Cull", 0f);
            runDustMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            runDustMaterial.SetOverrideTag("RenderType", "Transparent");
            runDustMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            renderer.sharedMaterial = runDustMaterial;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sortMode = ParticleSystemSortMode.Distance;
        }
        else if (renderer != null) renderer.enabled = false;
    }

    private void SetDustActive(bool active)
    {
        dustActive = active;
        if (!active) dustTravel = 0f;
    }

    private void LateUpdate()
    {
        Vector3 displacement = transform.position - dustLastPosition;
        dustLastPosition = transform.position;
        float distance = new Vector2(displacement.x, displacement.z).magnitude;
        // リスポーンや大きな吹き飛びを歩行距離に含めない。
        if (!dustActive || runDust == null || body == null || body.isKinematic || IsStunned ||
            board == null || !board.IsRunning || board.State != IceRoundState.Playing ||
            participant == null || !participant.IsInGame || distance > 1f || Mathf.Abs(displacement.y) > 0.4f)
        {
            dustTravel = 0f;
            return;
        }
        dustTravel += distance;
        if (dustTravel < DustStepDistance) return;
        dustTravel %= DustStepDistance;
        Transform foot = nextDustLeft ? leftFoot : rightFoot;
        float side = nextDustLeft ? -1f : 1f;
        nextDustLeft = !nextDustLeft;
        Vector3 footPosition = foot != null ? foot.position : transform.position + transform.right * (side * 0.12f);
        int count = Physics.RaycastNonAlloc(footPosition + Vector3.up * 0.18f, Vector3.down,
            hits, 0.42f, ~0, QueryTriggerInteraction.Ignore);
        int closest = -1;
        for (int i = 0; i < count; i++)
            if (board.IsSupportedCollider(hits[i].collider) && hits[i].normal.y > 0.65f &&
                (closest < 0 || hits[i].distance < hits[closest].distance)) closest = i;
        if (closest < 0) return;

        Vector3 normal = hits[closest].normal;
        Vector3 direction = Vector3.ProjectOnPlane(body.linearVelocity, normal).normalized;
        Vector3 sideways = Vector3.Cross(normal, direction);
        float intensity = Mathf.Clamp01(body.linearVelocity.magnitude / Mathf.Max(0.1f, moveSpeed));
        if (!runDust.isPlaying) runDust.Play();
        // 足場面より少し上で発生させ、接地面を突き抜ける大きな煙の塊を避ける。
        for (int i = 0; i < 6; i++)
        {
            var puff = new ParticleSystem.EmitParams
            {
                position = hits[closest].point + normal * 0.07f + sideways * Random.Range(-0.055f, 0.055f),
                velocity = -direction * Random.Range(0.2f, 0.55f) * intensity +
                           sideways * Random.Range(-0.18f, 0.18f) + normal * Random.Range(0.10f, 0.24f),
                startSize = Random.Range(0.08f, 0.18f),
                startLifetime = Random.Range(0.35f, 0.7f),
                startColor = new Color(0.78f, 0.86f, 0.9f, Random.Range(0.22f, 0.42f) * intensity)
            };
            runDust.Emit(puff, 1);
        }
    }

    private static Texture2D CreateDustTexture()
    {
        const int size = 64;
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            name = "Soft Foot Dust", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
        };
        Color[] pixels = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                Vector2 uv = new Vector2(x, y) / (size - 1f);
                float edge = Mathf.Clamp01(1f - (uv * 2f - Vector2.one).sqrMagnitude);
                float grain = Mathf.PerlinNoise(uv.x * 7f + 0.3f, uv.y * 7f + 1.7f);
                pixels[y * size + x] = new Color(1f, 1f, 1f, edge * edge * Mathf.Lerp(0.35f, 1f, grain));
            }
        texture.SetPixels(pixels);
        texture.Apply(false, true);
        return texture;
    }
}
