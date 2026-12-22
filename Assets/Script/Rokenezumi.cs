using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>歩行、震え、7発の射出、再装填を管理する。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D), typeof(BoxCollider2D), typeof(EnemyHealth))]
public sealed class Rokenezumi : MonoBehaviour
{
    private enum State { Ready, Windup, Launch, Recovery, Reload }
    [Header("移動・索敵")]
    [SerializeField, Min(0f)] private float moveSpeed = 1f;
    [SerializeField, Min(0f)] private float detectionRange = 9f;
    [SerializeField, Min(0f)] private float attackRange = 9f;
    [SerializeField] private LayerMask terrainLayers = (1 << 0) | (1 << 6);
    [Header("発射・再装填")]
    [SerializeField, Min(0.1f)] private float windupDuration = 0.98f;
    [SerializeField, Min(0.05f)] private float launchInterval = 0.27f;
    [SerializeField, Min(0f)] private float reloadDelay = 0.8f;
    [SerializeField, Min(0.1f)] private float reloadDuration = 2.7f;
    [SerializeField, Min(0f)] private float attackCooldown = 1f;
    [Header("針ミサイル")]
    [SerializeField, Min(0.1f)] private float missileSpeed = 5f;
    [SerializeField, Min(0f)] private float missileTurnDegrees = 110f;
    [SerializeField, Min(0.1f)] private float missileLifetime = 8f;
    [SerializeField, Min(0.01f)] private float missileHitRadius = 0.10f;
    [SerializeField, Min(0f)] private float explosionRadius = 1f;
    [SerializeField, Min(0)] private int explosionDamage = 1;
    [SerializeField, Min(0f)] private float explosionKnockback = 5f;
    [Header("表示素材")]
    [SerializeField] private SpriteRenderer visual;
    [SerializeField, Min(0f), Tooltip("発射前の表示の横揺れ幅。")] private float windupShake = 0.1f;
    [SerializeField, Min(0f), Tooltip("装填中の表示の横揺れ幅。")] private float reloadShake = 0.075f;
    [SerializeField] private Sprite[] idleFrames;
    [SerializeField] private Sprite[] walkFrames;
    [SerializeField] private Sprite[] windupFrames;
    [SerializeField] private Sprite[] launchFrames;
    [SerializeField] private Sprite[] reloadFrames;
    [SerializeField] private Sprite missileSprite;
    [SerializeField] private Sprite flameSprite;
    [SerializeField] private GameObject explosionEffect;

    // Original C-plan attachment points in the shared art canvas.
    private static readonly Vector2[] Mounts = {
        new Vector2(690,230), new Vector2(890,245), new Vector2(1045,250),
        new Vector2(820,365), new Vector2(955,305), new Vector2(1075,345), new Vector2(1190,385)
    };
    private static readonly float[] Angles = { -38f, -12f, 30f, -22f, 10f, 45f, 72f };
    // Distance per walking loop, in the unscaled character's local units.
    private const float WalkCycleDistance = 0.46f;
    private readonly RaycastHit2D[] terrainHits = new RaycastHit2D[16];
    private Rigidbody2D body;
    private BoxCollider2D bodyCollider;
    private EnemyHealth health;
    private Transform target;
    private PlayerHealth targetHealth;
    private ContactFilter2D terrainFilter;
    private State state;
    private float elapsed;
    private float nextAttack;
    private int launched;
    private EnemySfx.Stride footsteps;
    private int facing = -1;
    private bool moving;
    private float walkedDistance;
    private float lastBodyX;
    private Vector3 visualRestPosition;
    private Vector3 visualRestScale;
    private Quaternion visualRestRotation;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        bodyCollider = GetComponent<BoxCollider2D>();
        health = GetComponent<EnemyHealth>();
        terrainFilter = new ContactFilter2D { useTriggers = false };
        terrainFilter.SetLayerMask(terrainLayers);
        body.freezeRotation = true;
        if (visual != null)
        {
            visualRestPosition = visual.transform.localPosition;
            visualRestScale = visual.transform.localScale;
            visualRestRotation = visual.transform.localRotation;
        }
    }

    private void OnEnable()
    {
        state = State.Ready;
        elapsed = 0f;
        launched = 0;
        moving = false;
        walkedDistance = 0f;
        lastBodyX = body.position.x;
        nextAttack = Time.time + attackCooldown;
    }

    private void FixedUpdate()
    {
        float deltaX = body.position.x - lastBodyX;
        lastBodyX = body.position.x;
        if (health.IsDeathHandled || health.CurrentHp <= 0) return;
        if (health.IsHitStunned) { moving = false; return; }
        if (moving)
        {
            float scale = Mathf.Max(0.01f, Mathf.Abs(transform.lossyScale.x));
            walkedDistance = Mathf.Repeat(walkedDistance + Mathf.Max(0f, deltaX * facing) / scale, WalkCycleDistance);
        }
        if (target == null)
        {
            var player = GameObject.FindGameObjectWithTag("Player");
            if (player != null) { target = player.transform; targetHealth = player.GetComponent<PlayerHealth>(); }
        }
        bool available = target != null && target.gameObject.activeInHierarchy &&
            (targetHealth == null || (!targetHealth.IsDead && !targetHealth.IsRespawning));
        float distance = available ? Vector2.Distance(body.position, target.position) : float.PositiveInfinity;
        elapsed += Time.fixedDeltaTime;
        float horizontal = 0f;
        moving = false;
        switch (state)
        {
            case State.Ready:
                if (available && distance <= detectionRange)
                {
                    float dx = target.position.x - body.position.x;
                    if (Mathf.Abs(dx) > 0.05f) facing = dx > 0f ? 1 : -1;
                    if (distance <= attackRange && Time.time >= nextAttack && IsGrounded())
                        ChangeState(State.Windup);
                    else if (distance > attackRange && IsGrounded() && CanAdvance(facing))
                    {
                        horizontal = facing * moveSpeed;
                        moving = true;
                    }
                }
                break;
            case State.Windup:
                if (!available) ChangeState(State.Ready);
                else if (elapsed >= windupDuration) { launched = 0; ChangeState(State.Launch); }
                break;
            case State.Launch:
                while (launched < Mounts.Length && elapsed >= launched * launchInterval)
                {
                    Fire(launched);
                    launched++;
                }
                if (launched == Mounts.Length && elapsed >= Mounts.Length * launchInterval)
                    ChangeState(State.Recovery);
                break;
            case State.Recovery:
                if (elapsed >= reloadDelay) ChangeState(State.Reload);
                break;
            case State.Reload:
                if (elapsed >= reloadDuration)
                {
                    nextAttack = Time.time + attackCooldown;
                    ChangeState(State.Ready);
                }
                break;
        }
        body.linearVelocity = new Vector2(horizontal, body.linearVelocity.y);
        footsteps.Walk(body.position, horizontal);
    }

    private void Update()
    {
        if (visual == null) return;
        Sprite[] frames = idleFrames;
        int frame = 0;
        switch (state)
        {
            case State.Ready:
                frames = moving ? walkFrames : idleFrames;
                frame = moving && frames != null
                    ? Mathf.FloorToInt(walkedDistance / WalkCycleDistance * frames.Length)
                    : Mathf.FloorToInt(Time.time * 7.14f);
                if (frames != null && frames.Length > 0) frame %= frames.Length;
                break;
            case State.Windup:
                frames = windupFrames;
                frame = frames != null ? Mathf.FloorToInt(elapsed / Mathf.Max(0.01f, windupDuration) * frames.Length) : 0;
                break;
            case State.Launch:
                frames = launched > 0 ? launchFrames : windupFrames;
                frame = launched > 0 ? launched - 1 : (frames != null ? frames.Length - 1 : 0);
                break;
            case State.Recovery:
                frames = launchFrames;
                frame = frames != null ? frames.Length - 1 : 0;
                break;
            case State.Reload:
                frames = reloadFrames;
                frame = frames != null ? Mathf.FloorToInt(elapsed / Mathf.Max(0.01f, reloadDuration) * frames.Length) : 0;
                break;
        }
        if (frames != null && frames.Length > 0) visual.sprite = frames[Mathf.Clamp(frame, 0, frames.Length - 1)];
        ApplyVisualPose();
    }

    private void Fire(int index)
    {
        if (visual == null || missileSprite == null) return;
        ApplyVisualPose();
        // Sprite pivot is anchored at the feet, with 150 pixels per unit.
        Vector2 pixel = Mounts[index];
        Vector3 local = new Vector3((pixel.x - 768f) / 600f, (860f - pixel.y) / 600f, 0f);
        Vector3 position = visual.transform.TransformPoint(local);
        float angle = Angles[index] * Mathf.Deg2Rad;
        Vector2 direction = visual.transform.TransformVector(new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f));
        var missile = new GameObject("Rokenezumi Missile");
        missile.transform.position = position;
        missile.AddComponent<RokenezumiMissile>().Initialize(target, direction, missileSprite, flameSprite,
            explosionEffect, missileSpeed, missileTurnDegrees, missileLifetime, missileHitRadius,
            explosionRadius, explosionDamage, explosionKnockback);
        EnemySfx.PlayClip(GameplaySfx.Clip("RocketLaunch"), position, 0.15f);
    }

    private void ApplyVisualPose()
    {
        Vector3 offset = Vector3.zero;
        float tilt = 0f;
        switch (state)
        {
            case State.Windup:
                float buildup = Mathf.SmoothStep(0.2f, 1f, elapsed / windupDuration);
                float shake = Mathf.Sin(elapsed * 11f * 2f * Mathf.PI) * buildup;
                offset = new Vector3(shake * windupShake, -0.028f * Mathf.Abs(shake), 0f);
                tilt = shake * windupShake * 75f;
                break;
            case State.Launch when launched > 0:
                float timeSinceShot = elapsed - (launched - 1) * launchInterval;
                float recoil = 1f - Mathf.SmoothStep(0f, 1f, timeSinceShot / Mathf.Min(launchInterval, 0.16f));
                offset = new Vector3(-facing * 0.065f * recoil, -0.058f * recoil, 0f);
                tilt = facing * 6f * recoil;
                break;
            case State.Reload:
                // Each needle locks after eight frames, with a three-frame stagger.
                float reloadFrame = elapsed * 27f / reloadDuration;
                float locking = reloadFrame < 8f ? 0f : 1f - Mathf.Repeat(reloadFrame - 8f, 3f) / 3f;
                float ratchet = Mathf.Sin(elapsed * 10f * 2f * Mathf.PI) * Mathf.Lerp(0.45f, 1f, locking);
                float taper = Mathf.Clamp01((27f - reloadFrame) * 0.8f);
                offset = new Vector3(ratchet * reloadShake, -0.024f * locking, 0f) * taper;
                tilt = ratchet * reloadShake * 80f * taper;
                break;
        }
        visual.transform.localPosition = visualRestPosition + offset;
        visual.transform.localRotation = visualRestRotation * Quaternion.Euler(0f, 0f, tilt);
        Vector3 scale = visualRestScale;
        if (facing > 0) scale.x = -scale.x;
        visual.transform.localScale = scale;
    }

    private void ChangeState(State next)
    {
        state = next;
        elapsed = 0f;
        if (next == State.Windup) EnemySfx.Play("ArmSalvo", body.position, 0.24f);
        if (next == State.Reload) EnemySfx.Play("Reload", body.position, 0.14f);
    }

    private bool IsGrounded()
    {
        if (body.linearVelocity.y > 0.1f) return false;
        int n = bodyCollider.Cast(Vector2.down, terrainFilter, terrainHits, 0.08f);
        for (int i = 0; i < n; i++) if (terrainHits[i].collider != null && terrainHits[i].normal.y > 0.5f) return true;
        return false;
    }

    private bool CanAdvance(int direction)
    {
        float step = moveSpeed * Time.fixedDeltaTime + 0.04f;
        int n = bodyCollider.Cast(Vector2.right * direction, terrainFilter, terrainHits, step);
        for (int i = 0; i < n; i++) if (terrainHits[i].collider != null && Vector2.Dot(terrainHits[i].normal, Vector2.right * direction) < -0.5f) return false;
        Bounds bounds = bodyCollider.bounds;
        Vector2 origin = new Vector2(bounds.center.x + direction * (bounds.extents.x + step), bounds.min.y + 0.15f);
        n = gameObject.scene.GetPhysicsScene2D().Raycast(origin, Vector2.down, 0.32f, terrainFilter, terrainHits);
        for (int i = 0; i < n; i++) if (terrainHits[i].collider != null && terrainHits[i].normal.y > 0.5f) return true;
        return false;
    }
}
