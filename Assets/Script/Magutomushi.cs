using UnityEngine;

/// <summary>地上を巡回し、プレイヤーが範囲外へ逃げるまで鉄球を吸引する。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(EnemyHealth))]
public sealed class Magutomushi : MonoBehaviour
{
    private enum ActionState { Patrol, Charge, Attract, Cooldown }
    [Header("Patrol")]
    [SerializeField, Min(0f)] private float moveSpeed = 1.2f;
    [SerializeField] private bool startFacingRight;
    [SerializeField, Min(0f), Tooltip("初期位置から左右に巡回する距離。0なら地形の端まで巡回。")]
    private float patrolRadius;
    [SerializeField] private LayerMask terrainLayers = (1 << 0) | (1 << 6);
    [SerializeField, Min(0.01f)] private float groundDetectionDepth = 0.15f;
    [Header("Magnet Attack")]
    [SerializeField, Min(0f)] private float detectionRange = 5f;
    [SerializeField, Min(0f), Tooltip("Attraction Pointを中心とした吸引範囲。")]
    private float attractionRadius = 6f;
    [SerializeField, Min(0.1f), Tooltip("プレイヤーがこの距離まで離れると吸着を解除。吸引範囲以下に制限されます。")]
    private float escapeDistance = 7f;
    [SerializeField, Min(0f), Tooltip("既存マグネットと同じ吸引力。0なら吸引しません。")]
    private float pullStrength = 15f;
    [SerializeField, Min(0f), Tooltip("吸引力の倍率。Pull Strengthの設定を維持したまま強さを調整します。")]
    private float pullStrengthMultiplier = 1.5f;
    [SerializeField, Min(0.1f), Tooltip("吸着後、鎖の通常最大長からさらに引くと外れる距離。")]
    private float dragEscapeDistance = 1.5f;
    [SerializeField, Min(0.01f), Tooltip("外れる距離の倍率。Drag Escape Distanceに掛けて調整します。")]
    private float dragEscapeDistanceMultiplier = 0.67f;
    [SerializeField, Min(0f), Tooltip("脱出距離で離れる方向に入力し続ける時間。")]
    private float escapeHoldDuration = 1f;
    [SerializeField, HideInInspector] // 旧Prefabの値を保持。
    private float magnetWeightMultiplier = 100f;
    [SerializeField, Min(0f), Tooltip("吸着後にプレイヤーを引き寄せる目標速度。")]
    private float ropePullSpeed = 1.5f;
    public float RopePullSpeed => Mathf.Max(0f, ropePullSpeed);
    public float EscapeStretchDistance => Mathf.Max(0.1f, dragEscapeDistance * dragEscapeDistanceMultiplier);
    internal float EscapePullProgress => Mathf.Clamp01(escapeHoldElapsed / Mathf.Max(0.0001f, escapeHoldDuration));
    [SerializeField, Min(0f), Tooltip("ギミックのマグネットと同じ鉄球の最高速度。")]
    private float maxPullSpeed = 6f;
    [SerializeField, Min(0f), Tooltip("この距離まで鉄球が近づくと、磁石と同じ方法で吸着します。")]
    private float attachDistance = 0.8f;
    [SerializeField, Min(0f)] private float chargeDuration = 0.7f;
    [SerializeField, HideInInspector] private float attractionDuration = 1.5f; // 旧Prefabの値を保持。
    [SerializeField, Min(0f)] private float attackCooldown = 2f;
    [SerializeField, Min(0f), Tooltip("脱出時に確保するプレイヤー方向の最低速度。")]
    private float escapeReboundSpeed = 12f;
    [Header("Body contact")]
    [SerializeField, Min(0)] private int contactDamage = 1;
    [SerializeField, Min(0f)] private float contactKnockback = 5f;
    [SerializeField, Min(0.02f)] private float contactCooldown = 0.7f;
    [Header("References")]
    [SerializeField] private Transform attractionPoint;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private Animator visualAnimator;
    [SerializeField] private SpriteRenderer visualRenderer;
    [SerializeField] private Texture2D attackTexture;
    [SerializeField, Min(0.01f)] private float chargeAnimationLength = 0.4f;
    [Header("Magnetic Field VFX")]
    [SerializeField] private MeshRenderer fieldRenderer;

    private readonly RaycastHit2D[] hits = new RaycastHit2D[24];
    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private EnemyHealth health;
    private Transform player;
    private PlayerHealth playerHealth;
    private Player playerController;
    private MorningStarLauncher launcher;
    private ContactFilter2D terrainFilter;
    private ActionState state;
    private float stateElapsed;
    private EnemySfx.Stride footsteps;
    private int direction;
    private float patrolCenterX;
    private Vector3 attractionOffset;
    private MagnetPoint magnet;
    private MaterialPropertyBlock colorProperties;
    private MaterialPropertyBlock fieldProperties;
    private Texture lastVisualTexture;
    private float nextContactTime;
    private bool ballCaptured;
    private float escapeHoldElapsed;
    private RigidbodyConstraints2D constraintsBeforeAttraction;
    private bool attractionPositionLocked;
    private static readonly int Walk = Animator.StringToHash("Walk");
    private static readonly int Charge = Animator.StringToHash("Charge");
    private static readonly int PaletteGain = Shader.PropertyToID("_PaletteGain");
    private static readonly int Field = Shader.PropertyToID("_Field");
    private static readonly int IronBall = Shader.PropertyToID("_IronBall");
    private static readonly Vector4 AttackPaletteGain = new Vector4(1.28f, 1.50f, 1.75f, 1f);

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        patrolCenterX = body.position.x;
        bodyCollider = GetComponent<BoxCollider2D>();
        health = GetComponent<EnemyHealth>();
        terrainFilter = new ContactFilter2D { useTriggers = false };
        terrainFilter.SetLayerMask(terrainLayers);
        if (attractionPoint != null)
        {
            attractionOffset = attractionPoint.localPosition;
            magnet = attractionPoint.GetComponent<MagnetPoint>();
        }
        if (visualRenderer == null && visualRoot != null) visualRenderer = visualRoot.GetComponent<SpriteRenderer>();
        colorProperties = new MaterialPropertyBlock();
        if (fieldRenderer != null) fieldProperties = new MaterialPropertyBlock();
        health.HitConfirmed += OnHitConfirmed;
        FindPlayer();
    }

    private void OnEnable()
    {
        direction = startFacingRight ? 1 : -1;
        SetState(ActionState.Patrol);
        Face();
    }

    private void OnDisable()
    {
        StopMagnet();
        UnlockAttractionPosition();
        if (fieldRenderer != null) fieldRenderer.enabled = false;
        lastVisualTexture = null;
        if (visualAnimator != null) visualAnimator.speed = 0f;
    }
    private void OnDestroy()
    {
        if (health != null) health.HitConfirmed -= OnHitConfirmed;
    }

    private void FindPlayer()
    {
        GameObject target = GameObject.FindGameObjectWithTag("Player");
        if (target == null) return;
        player = target.transform;
        playerHealth = target.GetComponent<PlayerHealth>();
        playerController = target.GetComponent<Player>();
        launcher = target.GetComponent<MorningStarLauncher>();
    }

    private bool TargetAvailable => player != null && player.gameObject.activeInHierarchy
        && (playerHealth == null || (!playerHealth.IsDead && !playerHealth.IsRespawning));

    private void FixedUpdate()
    {
        if (health.IsDeathHandled || health.CurrentHp <= 0) return;
        if (health.IsHitStunned) return; // EnemyHealth owns knockback during hit stun.
        if (player == null) FindPlayer();
        stateElapsed += Time.fixedDeltaTime;
        float speed = 0f;
        switch (state)
        {
            case ActionState.Patrol:
                if (TargetAvailable && TargetInRange())
                {
                    Vector2 target = player.position;
                    if (BallAvailable() && (launcher.BallBody.position - body.position).sqrMagnitude
                        < (target - body.position).sqrMagnitude) target = launcher.BallBody.position;
                    direction = target.x >= body.position.x ? 1 : -1;
                    Face();
                    SetState(ActionState.Charge);
                }
                else if (IsGrounded())
                {
                    bool approaching = patrolRadius > 0f && TargetAvailable &&
                        Vector2.Distance(player.position, body.position) <= detectionRange + 2f * patrolRadius;
                    int facing = approaching ? (player.position.x >= body.position.x ? 1 : -1) : direction;
                    if (CanWalk(facing)) speed = facing * moveSpeed;
                    else if (!approaching && CanWalk(-facing))
                    {
                        facing = -facing;
                        speed = facing * moveSpeed;
                    }
                    if (direction != facing) { direction = facing; Face(); }
                }
                break;
            case ActionState.Charge:
                if (!TargetAvailable) SetState(ActionState.Cooldown);
                else if (stateElapsed >= chargeDuration) SetState(ActionState.Attract);
                break;
            case ActionState.Attract:
                if (!TargetAvailable) SetState(ActionState.Cooldown);
                else if ((ballCaptured && HasHeldEscapePullLongEnough())
                    || (!ballCaptured && magnet != null && Vector2.Distance(player.position, magnet.ControlledPosition)
                    > Mathf.Min(Mathf.Max(0.1f, escapeDistance), Mathf.Max(0f, attractionRadius))))
                {
                    if (launcher != null && magnet != null)
                        launcher.ReleaseEnemyMagnetOnEscape(magnet, escapeReboundSpeed);
                    SetState(ActionState.Cooldown);
                }
                else PullBall();
                break;
            case ActionState.Cooldown:
                if (stateElapsed >= attackCooldown) SetState(ActionState.Patrol);
                break;
        }
        if (state != ActionState.Attract)
            body.linearVelocity = new Vector2(speed, body.linearVelocity.y);
        footsteps.Walk(body.position, speed, true);
        if (state == ActionState.Patrol && visualAnimator != null)
            visualAnimator.speed = Mathf.Abs(speed) > 0.001f ? 1f : 0f;
    }

    private bool BallAvailable() => launcher != null && launcher.isActiveAndEnabled && launcher.BallBody != null
        && launcher.BallBody.gameObject.activeInHierarchy;

    private bool HasPulledChainFarEnough()
    {
        if (playerController == null || launcher == null
            || !launcher.TryGetEnemyMagnetRopeSlack(magnet, out float slack) || slack > 0f)
            return false;

        float away = Mathf.Sign(launcher.RopeAnchorWorld.x - magnet.ControlledPosition.x);
        return playerController.MoveInputX * away > 0.1f;
    }

    private bool HasHeldEscapePullLongEnough()
    {
        if (!HasPulledChainFarEnough())
        {
            escapeHoldElapsed = 0f;
            return false;
        }
        float previousProgress = EscapePullProgress;
        escapeHoldElapsed += Time.fixedDeltaTime;
        if (escapeHoldElapsed + 0.0001f >= Mathf.Max(0f, escapeHoldDuration))
            return true;

        const int creakCount = 3;
        float progress = EscapePullProgress;
        if (previousProgress == 0f || (int)(progress * creakCount) > (int)(previousProgress * creakCount))
            launcher.PlayEnemyMagnetChainCreak(progress);
        return false;
    }

    private void LateUpdate()
    {
        if (state == ActionState.Attract && health.CurrentHp > 0)
            EnemySfx.Loop(this, "MagnetField", body.position, ballCaptured ? 0.034f : 0.059f);
        UpdateSpritePalette();
        UpdateMagneticField();
    }

    private void UpdateSpritePalette()
    {
        if (visualRenderer == null || visualRenderer.sprite == null) return;
        Texture current = visualRenderer.sprite.texture;
        if (current == lastVisualTexture) return;
        lastVisualTexture = current;
        visualRenderer.GetPropertyBlock(colorProperties);
        colorProperties.SetVector(PaletteGain, current == attackTexture ? AttackPaletteGain : Vector4.one);
        visualRenderer.SetPropertyBlock(colorProperties);
    }

    private bool TargetInRange()
    {
        float rangeSquared = detectionRange * detectionRange;
        Vector2 origin = body.position;
        return ((Vector2)player.position - origin).sqrMagnitude <= rangeSquared
            || (BallAvailable() && (launcher.BallBody.position - origin).sqrMagnitude <= rangeSquared);
    }

    private void PullBall()
    {
        if (BallAvailable() && magnet != null)
        {
            Rigidbody2D ball = launcher.BallBody;
            magnet.AttractControlledBall(ball, launcher, attractionRadius,
                pullStrength * pullStrengthMultiplier, maxPullSpeed, attachDistance);
            bool captured = launcher.IsAttachedToMagnet(magnet, ball);
            if (ballCaptured != captured)
            {
                ballCaptured = captured;
                escapeHoldElapsed = 0f;
            }
        }
        else
            StopMagnet();
    }

    private void StopMagnet()
    {
        ballCaptured = false;
        escapeHoldElapsed = 0f;
        if (magnet != null)
            magnet.StopControlledAttraction(launcher, launcher != null ? launcher.BallBody : null);
    }

    private void UnlockAttractionPosition()
    {
        if (!attractionPositionLocked) return;
        if (body != null) body.constraints = constraintsBeforeAttraction;
        attractionPositionLocked = false;
    }

    private void UpdateMagneticField()
    {
        if (fieldRenderer == null) return;
        bool visible = (state == ActionState.Charge || state == ActionState.Attract)
            && magnet != null && attractionRadius > 0f && pullStrength * pullStrengthMultiplier > 0f;
        fieldRenderer.enabled = visible;
        if (!visible) return;

        // 吸引の判定と同じワールド座標・半径を使い、配置時の拡縮から切り離す。
        Vector2 center = magnet.ControlledPosition;
        float halfExtent = attractionRadius + 0.12f;
        Transform fieldTransform = fieldRenderer.transform;
        Vector3 parentScale = fieldTransform.parent.lossyScale;
        fieldTransform.position = new Vector3(center.x, center.y, attractionPoint.position.z);
        fieldTransform.localScale = new Vector3(2f * halfExtent / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
            2f * halfExtent / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)), 1f);

        float phase = state == ActionState.Attract ? -1f : Mathf.Clamp01(stateElapsed / Mathf.Max(0.01f, chargeDuration));
        Vector4 ironBall = Vector4.zero;
        if (state == ActionState.Attract && BallAvailable())
        {
            Rigidbody2D ball = launcher.BallBody;
            if (launcher.IsAttachedToMagnet(magnet, ball))
            {
                ironBall.w = 1f;
            }
            else if (launcher.IsEnemyMagnetPullingFrom(magnet))
            {
                Vector2 offset = (Vector2)ball.transform.position - center;
                float markerRadius = ball.TryGetComponent<CircleCollider2D>(out var ballCollider)
                    ? Mathf.Max(ballCollider.bounds.extents.x, ballCollider.bounds.extents.y) + 0.35f
                    : 1.20f;
                ironBall = new Vector4(offset.x, offset.y, markerRadius, 0f);
            }
        }

        fieldProperties.SetVector(Field, new Vector4(attractionRadius, halfExtent, stateElapsed, phase));
        fieldProperties.SetVector(IronBall, ironBall);
        fieldRenderer.SetPropertyBlock(fieldProperties);
    }

    private void SetState(ActionState next)
    {
        if (next == ActionState.Charge) EnemySfx.Play("MagnetCharge", transform.position, 0.17f, duration: chargeDuration);
        if (state == ActionState.Attract && next != ActionState.Attract)
        {
            if (next == ActionState.Cooldown) EnemySfx.Play("MagnetOff", transform.position, 0.13f);
            StopMagnet();
            UnlockAttractionPosition();
        }
        if (next == ActionState.Attract && state != ActionState.Attract && body != null)
        {
            constraintsBeforeAttraction = body.constraints;
            body.linearVelocity = Vector2.zero;
            body.constraints |= RigidbodyConstraints2D.FreezePosition;
            attractionPositionLocked = true;
        }
        state = next;
        stateElapsed = 0f;
        if (visualAnimator == null) return;
        if (next == ActionState.Charge)
        {
            visualAnimator.Play(Charge, 0, 0f);
            visualAnimator.speed = chargeDuration > 0f ? chargeAnimationLength / chargeDuration : 1f;
        }
        else if (next == ActionState.Attract)
        {
            visualAnimator.Play(Charge, 0, 0.999f);
            visualAnimator.speed = 0f;
        }
        else
        {
            visualAnimator.Play(Walk, 0, 0f);
            visualAnimator.speed = 0f;
        }
    }

    private void OnHitConfirmed(MorningStarHitContext context, bool lethal)
    {
        if (!isActiveAndEnabled) return;
        if (state == ActionState.Patrol) body.linearVelocity = new Vector2(0f, body.linearVelocity.y);
        SetState(ActionState.Cooldown);
    }

    private void OnCollisionEnter2D(Collision2D collision) => TryContactDamage(collision.collider);
    private void OnCollisionStay2D(Collision2D collision) => TryContactDamage(collision.collider);

    private void TryContactDamage(Collider2D other)
    {
        if (!isActiveAndEnabled || health == null || health.CurrentHp <= 0 || health.IsDeathHandled
            || health.IsHitStunned || contactDamage <= 0 || Time.time < nextContactTime
            || !PlayerColliderUtility.IsPlayerBody(other)) return;
        var target = other.GetComponentInParent<PlayerHealth>();
        if (target == null || target.IsDead || target.IsRespawning || target.IsInvincible) return;
        float away = other.bounds.center.x >= bodyCollider.bounds.center.x ? 1f : -1f;
        if (target.TakeEnemyDamage(contactDamage, new Vector2(away, 0.2f).normalized * contactKnockback))
            nextContactTime = Time.time + Mathf.Max(0.02f, contactCooldown);
    }

    private void Face()
    {
        if (visualRoot != null) visualRoot.localScale = new Vector3(direction > 0 ? -1f : 1f, 1f, 1f);
        if (attractionPoint != null)
            attractionPoint.localPosition = new Vector3(Mathf.Abs(attractionOffset.x) * direction,
                attractionOffset.y, attractionOffset.z);
    }

    private bool IsGrounded()
    {
        if (body.linearVelocity.y > 0.1f) return false;
        int count = bodyCollider.Cast(Vector2.down, terrainFilter, hits, 0.05f);
        for (int i = 0; i < count; i++)
            if (IsTerrain(hits[i]) && hits[i].normal.y > 0.5f) return true;
        return false;
    }

    private bool CanWalk(int facing)
    {
        if (patrolRadius > 0f && (body.position.x - patrolCenterX) * facing + moveSpeed * Time.fixedDeltaTime > patrolRadius)
            return false;
        float step = moveSpeed * Time.fixedDeltaTime + 0.02f;
        Vector2 forward = Vector2.right * facing;
        int count = bodyCollider.Cast(forward, terrainFilter, hits, Mathf.Max(0.08f, step));
        for (int i = 0; i < count; i++)
            if (IsTerrain(hits[i]) && Vector2.Dot(hits[i].normal, forward) < -0.5f) return false;
        Bounds b = bodyCollider.bounds;
        Vector2 origin = new Vector2(b.center.x + facing * (b.extents.x + Mathf.Max(0.08f, step)), b.min.y + 0.04f);
        count = gameObject.scene.GetPhysicsScene2D().Raycast(origin, Vector2.down, 0.04f + groundDetectionDepth, terrainFilter, hits);
        for (int i = 0; i < count; i++)
            if (IsTerrain(hits[i]) && hits[i].normal.y > 0.5f) return true;
        return false;
    }

    private bool IsTerrain(RaycastHit2D hit) => hit.collider != null && hit.collider.attachedRigidbody != body
        && !hit.collider.transform.IsChildOf(transform);
}
