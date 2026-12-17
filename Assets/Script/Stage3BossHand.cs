using BossRobotHand;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(EnemyHealth), typeof(BossHandColliderProjection))]
public sealed class Stage3BossHand : MonoBehaviour, IEnemyMorningStarHitGuard, IEnemyMorningStarDamageModifier
{
    public enum HandState { Idle, Telegraph, Attacking, Recovery, Returning, Defeated }

    [Header("Presentation")]
    [SerializeField] private BossHandView view;
    [SerializeField] private bool leftHand;
    [SerializeField] private BossHandMotionSettings.IdleView idlePose = new BossHandMotionSettings.IdleView();
    [SerializeField, Min(.1f)] private float size = 4.4f;
    [SerializeField, Min(0)] private float floatAmplitude = 1f;
    [SerializeField, Min(0)] private float idleSpeed = 1f;
    [Header("Travel")]
    [SerializeField] private Vector2 minPosition = new Vector2(-7.7f, -1.9f);
    [SerializeField] private Vector2 maxPosition = new Vector2(7.7f, 3.35f);
    [SerializeField, Min(.05f)] private float moveSpeed = 2.8f;
    [SerializeField, Min(1)] private float turnSpeed = 110f;
    [Header("Damage")]
    [SerializeField, Min(0)] private int contactDamage = 1;
    [SerializeField, Min(0)] private int attackDamage = 2;
    [SerializeField, Min(0)] private float knockback = 3.5f;
    [SerializeField, Min(1)] private float coreMultiplier = 2f;
    [SerializeField] private Color coreFlash = new Color(1, .79f, .14f);
    [SerializeField, Min(0)] private float coreFlashSeconds = .18f;
    [SerializeField] private Collider2D attackHitbox;
    [Header("Play Mode controls")]
    [SerializeField] private HandState state;
    [SerializeField] private Vector2 targetPosition;
    [SerializeField] private Vector3 targetRotation;
    [SerializeField] private bool freezeIdle;
    [SerializeField] private bool openHand;

    private readonly BossHandMotionSettings motion = new BossHandMotionSettings();
    private readonly float[] flexion = new float[15];
    private readonly RaycastHit2D[] blockingHits = new RaycastHit2D[12];
    private Rigidbody2D body;
    private EnemyHealth health;
    private BossHandColliderProjection projection;
    private ContactFilter2D blockingFilter;
    private Vector2 home;
    private Quaternion rotation;
    private HandState appliedState;
    private float idleTime, flashUntil;
    private bool ready, criticalHit;
    private MorningStarLauncher lastThrowSource;
    private uint lastThrow;
    private double lastAcceptedStep = double.NegativeInfinity;
    private PlayerHealth attackVictim;

    public HandState State => state;
    public bool IsLeftHand => leftHand;
    public Vector2 Home => home;
    public Vector2 Position => body.position;
    public EnemyHealth Health => health;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        health = GetComponent<EnemyHealth>();
        projection = GetComponent<BossHandColliderProjection>();
        home = targetPosition = body.position;
        rotation = Quaternion.Euler(idlePose.rotation);
        targetRotation = idlePose.rotation;
        blockingFilter.SetLayerMask(LayerMask.GetMask("player"));
        blockingFilter.useTriggers = false;
        health.HitConfirmed += OnHitConfirmed;
        if (attackHitbox) attackHitbox.enabled = false;
    }

    private void Start()
    {
        if (!view || !view.Rig) return;
        // Flatten the root's display transform so model rotation never rotates the physics body.
        view.mirrored = leftHand;
        UpdatePose();
        projection.Initialize(view, LayerMask.GetMask("player", "morningstar"));
        ready = true;
        ApplyState();
    }

    public void MoveTo(Vector2 position) => targetPosition = ClampPosition(position);
    public void TurnTo(Vector3 eulerAngles) => targetRotation = eulerAngles;

    public void ReturnHome()
    {
        if (state == HandState.Defeated || health.IsDeathHandled) return;
        state = HandState.Returning;
        targetPosition = home;
        targetRotation = idlePose.rotation;
    }

    public void SetState(HandState next)
    {
        if (health.IsDeathHandled || next == HandState.Defeated) return;
        if (next == HandState.Returning) ReturnHome();
        else state = next;
        if (ready) ApplyState();
    }

    public void SetAttackHitbox(bool active)
    {
        if (!attackHitbox) return;
        bool shouldEnable = active && state == HandState.Attacking && !health.IsDeathHandled;
        if (shouldEnable && !attackHitbox.enabled) attackVictim = null;
        attackHitbox.enabled = shouldEnable;
    }

    private void FixedUpdate()
    {
        if (!ready || health.IsDeathHandled) return;
        if (state == HandState.Defeated) state = appliedState;
        if (state != appliedState)
        {
            if (state == HandState.Returning) ReturnHome();
            ApplyState();
        }

        if (!freezeIdle) idleTime += Time.fixedDeltaTime * idleSpeed;
        rotation = Quaternion.RotateTowards(rotation, Quaternion.Euler(targetRotation), turnSpeed * Time.fixedDeltaTime);
        var frame = UpdatePose();
        projection.UpdateShapes(view);

        Vector2 destination = ClampPosition(targetPosition + frame.offset * floatAmplitude);
        MoveBody(destination);
        if (state == HandState.Returning && (body.position - destination).sqrMagnitude < .015f * .015f
            && Quaternion.Angle(rotation, Quaternion.Euler(targetRotation)) < .5f)
            SetState(HandState.Idle);
    }

    private BossHandMotionSettings.Frame UpdatePose()
    {
        var frame = motion.Evaluate(BossHandMotionSettings.Clip.Idle, idleTime, leftHand,
            view.mirrored, size, view.Rig, flexion, viewOverride: idlePose);
        view.orientation = (rotation * Quaternion.Euler(0, 0, frame.rotation.z - idlePose.rotation.z)).eulerAngles;
        view.displaySize = size * frame.scale;
        if (openHand) view.Rig.Sample(view.Rig.openClip, 0);
        else BossHandMotionSettings.ApplyPose(view.Rig, flexion, frame);
        return frame;
    }

    private void MoveBody(Vector2 destination)
    {
        Vector2 step = Vector2.ClampMagnitude(destination - body.position, moveSpeed * Time.fixedDeltaTime);
        float distance = step.magnitude;
        if (distance <= .0001f) return;
        Vector2 direction = step / distance;
        int count = body.Cast(direction, blockingFilter, blockingHits, distance + .025f);
        for (int i = 0; i < count; i++)
        {
            // Allow retreat and sliding when already touching. Never keep driving into the Player.
            RaycastHit2D hit = blockingHits[i];
            if (Vector2.Dot(hit.normal, direction) >= -.05f) continue;
            if (hit.distance < .001f &&
                Vector2.Dot((Vector2)hit.collider.bounds.center - body.position, direction) < 0f) continue;
            if (hit.distance <= distance + .01f)
                DamagePlayer(hit.collider, hit.point, false);
            distance = Mathf.Min(distance, Mathf.Max(0, hit.distance - .0125f));
        }
        body.MovePosition(body.position + direction * distance);
    }

    private Vector2 ClampPosition(Vector2 position) => new Vector2(
        Mathf.Clamp(position.x, minPosition.x, maxPosition.x),
        Mathf.Clamp(position.y, minPosition.y, maxPosition.y));

    private void ApplyState()
    {
        appliedState = state;
        if (state != HandState.Attacking) SetAttackHitbox(false);
        view.signal = state switch
        {
            HandState.Telegraph => BossHandView.Signal.Telegraph,
            HandState.Attacking => BossHandView.Signal.Attack,
            HandState.Defeated => BossHandView.Signal.Disabled,
            _ => BossHandView.Signal.Normal
        };
    }

    private void Update()
    {
        if (view && view.CoreColorOverride.HasValue && Time.time >= flashUntil)
        {
            view.CoreColorOverride = null;
            if (state == HandState.Defeated) view.signal = BossHandView.Signal.Disabled;
        }
    }

    private void OnCollisionEnter2D(Collision2D collision) => DamageContact(collision);
    private void OnCollisionStay2D(Collision2D collision) => DamageContact(collision);

    private void DamageContact(Collision2D collision)
    {
        if (collision.contactCount > 0)
            DamagePlayer(collision.collider, collision.GetContact(0).point, false);
    }

    private void OnTriggerEnter2D(Collider2D other) => DamageWithAttack(other);
    private void OnTriggerStay2D(Collider2D other) => DamageWithAttack(other);

    private void DamageWithAttack(Collider2D other)
    {
        if (attackHitbox && attackHitbox.enabled && attackHitbox.IsTouching(other))
            DamagePlayer(other, attackHitbox.ClosestPoint(other.bounds.center), true);
    }

    private void DamagePlayer(Collider2D other, Vector2 point, bool attack)
    {
        if (state is HandState.Recovery or HandState.Defeated) return;
        bool attackActive = attackHitbox && attackHitbox.enabled;
        if (attack && !attackActive) return;
        var player = other.GetComponentInParent<PlayerHealth>();
        if (!player || (attackActive && attackVictim == player)) return;
        if (!attack && attackActive && attackHitbox.IsTouching(other)) return;
        Vector2 direction = (Vector2)player.transform.position - point;
        direction.y = Mathf.Max(.25f, direction.y);
        if (player.TakeEnemyDamage(attack ? attackDamage : contactDamage, direction.normalized * knockback) && attackActive)
            attackVictim = player;
    }

    bool IEnemyMorningStarHitGuard.TryGuardMorningStarHit(MorningStarHitContext hit)
    {
        uint sequence = hit.Source ? hit.Source.ActiveThrowSequence : 0;
        return state != HandState.Recovery || lastAcceptedStep == Time.fixedTimeAsDouble
            || (sequence != 0 && sequence == lastThrow && hit.Source == lastThrowSource);
    }

    int IEnemyMorningStarDamageModifier.ModifyMorningStarDamage(MorningStarHitContext hit, int damage, int currentHp)
    {
        lastAcceptedStep = Time.fixedTimeAsDouble;
        lastThrowSource = hit.Source;
        lastThrow = hit.Source ? hit.Source.ActiveThrowSequence : 0;
        CircleCollider2D ball = hit.Source && hit.Source.BallBody
            ? hit.Source.BallBody.GetComponent<CircleCollider2D>() : null;
        Vector2 center = ball ? (Vector2)ball.bounds.center : hit.ImpactPoint;
        float radius = ball ? Mathf.Max(ball.bounds.extents.x, ball.bounds.extents.y) : .04f;
        criticalHit = ready && projection.HitsVisibleCore(center, radius);
        return criticalHit ? Mathf.RoundToInt(damage * coreMultiplier) : damage;
    }

    private void OnHitConfirmed(MorningStarHitContext hit, bool lethal)
    {
        if (criticalHit)
        {
            view.CoreColorOverride = coreFlash;
            flashUntil = Time.time + coreFlashSeconds;
        }
        if (!lethal) return;
        state = HandState.Defeated;
        ApplyState();
        if (criticalHit) view.signal = BossHandView.Signal.Normal;
    }

    private void OnDestroy()
    {
        if (health) health.HitConfirmed -= OnHitConfirmed;
    }
}
