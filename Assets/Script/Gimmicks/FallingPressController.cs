using System.Collections.Generic;
using UnityEngine;

/// <summary>Kinematicのプレスのみを動かす。鉄球・Player・鎖のStateと物理設定は変更しない。</summary>
[DisallowMultipleComponent]
public sealed class FallingPressController : MonoBehaviour
{
    public enum CycleState { TopWait, Warning, Descending, BottomWait, Rising, BallBlocked, StandBlocked, PlayerBlocked, FloorBlocked }
    [Header("Pair / geometry (root = floor, head pivot = underside)")]
    [SerializeField, Tooltip("配置確認用の任意参照。停止判定はこの参照に依存せず、接触した台座・鉄球を使います。")]
    private PressBallStandController ballStand;
    [SerializeField] private Rigidbody2D head;
    [SerializeField] private BoxCollider2D pressCollider;
    [SerializeField] private BoxCollider2D damageDetector;
    [SerializeField] private BoxCollider2D playerTopSurface;
    [SerializeField] private SpriteRenderer body;
    [SerializeField] private SpriteRenderer warningLight;
    [SerializeField] private Transform[] pistons;
    [SerializeField, Min(2f), Tooltip("プレスの横幅。両端のドット絵を保ち、中央をタイルで埋めます。")]
    private float width = 7f;
    [SerializeField, Min(0.2f)] private float bodyHeight = 2f;
    [SerializeField, Min(0.5f)] private float travelDistance = 6f;
    [Header("Cycle")]
    [SerializeField, Min(0.1f)] private float descentSpeed = 12f;
    [SerializeField, Min(0.1f)] private float ascentSpeed = 2.5f;
    [SerializeField, Min(0f)] private float topWait = 2f;
    [SerializeField, Min(0f)] private float bottomWait = 1.8f;
    [SerializeField, Min(0.01f)] private float warningTime = 0.7f;
    [SerializeField, Range(0f, 1f), Tooltip("通常サイクルの開始位置。複数台の時差用")]
    private float startPhase;
    [SerializeField, Tooltip("同じ周期・開始位相のプレスを共通時間で同期します")]
    private bool synchronize = true;
    [SerializeField, Tooltip("同じ高さで一体として動かす親プレス。未設定の場合は独立して動きます。")]
    private FallingPressController motionLeader;
    [Header("Physical support")]
    [SerializeField, Min(0.1f), Tooltip("床からプレス下面までに必要な高さ。Player実寸3.3 + 余裕")]
    private float requiredPlayerClearance = 3.5f;
    [SerializeField, Min(0f)] private float contactSkin = 0.04f;
    [SerializeField, Tooltip("プレスを止める床・地形のレイヤー")]
    private LayerMask floorLayers = (1 << 0) | (1 << 6);
    [Header("Damage / feedback")]
    [SerializeField, Min(1)] private int damage = 1;
    [SerializeField, Tooltip("設定したプレスでは、挟まれると被弾無敵中でもHPを失い、この地点へ戻ります。")]
    private Transform crushReturnPoint;
    [SerializeField, Range(0.05f, 0.2f), Tooltip("プレスで圧縮しきってから、電子分解が始まるまでの秒数。")]
    private float crushHold = 0.10f;
    [SerializeField] private Vector2 knockback = new Vector2(7f, 0f);
    [SerializeField, Range(0.08f, 0.5f)] private float minimumSquashHeight = 0.15f;
    [SerializeField, Range(1f, 1.4f)] private float maximumSquashWidth = 1.18f;
    [SerializeField, Min(0f)] private float squashHoldTime = 0.12f;
    [SerializeField, Min(0.01f)] private float squashRecoveryTime = 0.18f;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip floorImpact;
    [SerializeField] private AudioClip ballImpact;
    [SerializeField, HideInInspector] private ParticleSystem sparks; // 旧Prefab参照を維持する。
    [SerializeField] private MorningStarImpactSparks impactSparks;
    [SerializeField, Range(0, 256), Tooltip("プレスの衝突時に発生する鉄球と同じ火花の本数。0で無効")]
    private int impactSparkCount = 24;
    private readonly List<RaycastHit2D> supportHits = new List<RaycastHit2D>(16);
    private readonly List<Collider2D> damageHits = new List<Collider2D>(8);
    private readonly List<RaycastHit2D> groundHits = new List<RaycastHit2D>(16);
    private readonly List<IgnoredContact> ignoredContacts = new List<IgnoredContact>(4);
    private readonly List<FallingPressController> linkedHeads = new List<FallingPressController>(2);
    private FallingPressController registeredLeader;
    private struct PressStop
    {
        public FallingPressController source;
        public float height;
        public bool onBall, onFloor;
        public Vector2 point;
    }
    private sealed class IgnoredContact
    {
        public Collider2D collider;
        public bool bodyWasIgnored, topWasIgnored;
        public float feedbackUntil = -1f, visualUnderside;
    }
    private readonly ContactPoint2D[] playerSupportContacts = new ContactPoint2D[16];
    private ContactFilter2D damageFilter;
    private MorningStarLauncher launcher;
    private DeathRespawnManager respawnManager;
    private float elapsed;
    private CameraShake2D cameraShake;
    private AudioSource liftLoop;
    public CycleState State { get; private set; }
    public bool IsBallBlocked => State == CycleState.BallBlocked;
    public bool IsStandBlocked => State == CycleState.StandBlocked;
    public bool IsPlayerBlocked => State == CycleState.PlayerBlocked;
    public bool IsFloorBlocked => State == CycleState.FloorBlocked;
    public bool IsBlocked => IsBallBlocked || IsStandBlocked || IsFloorBlocked;
    public float UndersideY => head != null ? head.position.y : transform.position.y;
    public float CurrentClearance => UndersideY - transform.position.y;
    public bool HasSafeClearance => (IsBallBlocked || IsStandBlocked) && CurrentClearance >= requiredPlayerClearance;
    public PressBallStandController BallStand => ballStand;
    internal float HeadWidth => width;
    internal float Stroke => travelDistance;
    internal LayerMask SupportLayers => floorLayers;
    internal float WarningProgress => State == CycleState.Warning ? Mathf.Clamp01(elapsed / warningTime) : 0;
    internal Vector2? BallContact { get; private set; }
    internal event System.Action<FallingPressController> Landed;

    internal Transform HeadVisual => body.transform.parent;
    internal Transform PistonVisual => pistons[0].parent;
    internal void VibrateBall(Vector2 offset)
    {
        if (launcher != null) launcher.ApplyPressVibration(offset);
    }

    internal void PlayPressureSound(AudioClip clip, float volume)
    {
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip, volume * FaceGain(UndersideY, 16f));
    }

    private float FaceGain(float y, float range)
    {
        float center = head != null ? head.position.x : transform.position.x;
        return EnemySfx.Gain(new Vector2(center, y), range, width * 0.5f);
    }

    // A synchronized press reports a single impact, possibly from its farthest head.
    private float ImpactGain(float y)
    {
        var leader = registeredLeader != null && registeredLeader.isActiveAndEnabled ? registeredLeader : this;
        float gain = leader.FaceGain(y, 16f);
        foreach (var linked in leader.linkedHeads)
            gain = Mathf.Max(gain, linked.FaceGain(y, 16f));
        return gain;
    }

    internal void Strain(int count)
    {
        if (!BallContact.HasValue) return;
        var emitter = impactSparks != null ? impactSparks : launcher != null && launcher.BallBody != null
            ? launcher.BallBody.GetComponent<MorningStarImpactSparks>() : null;
        if (emitter != null) emitter.PlayPressCrush(BallContact.Value, Mathf.Min(count, impactSparkCount));
    }

    private void Awake()
    {
        ApplyGeometry();
        // The 2D face calculation replaces Unity's additional 3D falloff from the root.
        if (audioSource != null) audioSource.spatialBlend = 0f;
        int chargeContactLayer = LayerMask.GetMask(PlayerColliderUtility.ChargeContactLayer);
        if (pressCollider != null)
        {
            // Inspectorで追加した床レイヤーにも実Colliderが接触するようにする。
            pressCollider.includeLayers = (pressCollider.includeLayers.value | floorLayers.value) & ~chargeContactLayer;
            pressCollider.excludeLayers = (pressCollider.excludeLayers.value & ~floorLayers.value) | chargeContactLayer;
        }
        if (playerTopSurface != null)
            playerTopSurface.excludeLayers = playerTopSurface.excludeLayers.value | chargeContactLayer;
        damageFilter = new ContactFilter2D { useTriggers = false };
        damageFilter.SetLayerMask(~chargeContactLayer);
        launcher = FindAnyObjectByType<MorningStarLauncher>();
        if (crushReturnPoint != null) respawnManager = FindAnyObjectByType<DeathRespawnManager>();
        cameraShake = Camera.main != null ? Camera.main.GetComponent<CameraShake2D>() : null;
        InitializePhase();
    }

    private void OnEnable()
    {
        if (motionLeader == null || motionLeader == this || !motionLeader.synchronize || motionLeader.motionLeader != null) return;
        registeredLeader = motionLeader;
        registeredLeader.linkedHeads.Add(this);
    }

    private void OnDisable()
    {
        if (liftLoop != null)
        {
            liftLoop.Stop();
            liftLoop.volume = 0f;
        }
        if (registeredLeader != null) registeredLeader.linkedHeads.Remove(this);
        registeredLeader = null;
        if (head != null) head.linearVelocity = Vector2.zero;
        RestoreContacts(true);
    }

    public void ApplyGeometry()
    {
        if (body != null && body.sprite != null)
        {
            Sprite sprite = body.sprite;
            // スプライトの横方向のピクセル密度は固定し、端と中央のタイルを描き分ける。
            float spriteHeight = sprite.bounds.size.y;
            width = Mathf.Max(width, (sprite.border.x + sprite.border.z + 1f) / sprite.pixelsPerUnit);
            body.transform.localScale = new Vector3(1f, bodyHeight / spriteHeight, 1f);
            if (body.drawMode != SpriteDrawMode.Tiled) body.drawMode = SpriteDrawMode.Tiled;
            if (body.tileMode != SpriteTileMode.Continuous) body.tileMode = SpriteTileMode.Continuous;
            Vector2 spriteSize = new Vector2(width, spriteHeight);
            if (body.size != spriteSize) body.size = spriteSize;
        }
        if (pressCollider != null) { pressCollider.size = new Vector2(width, bodyHeight); pressCollider.offset = new Vector2(0f, bodyHeight * 0.5f); }
        if (damageDetector != null) { damageDetector.size = new Vector2(width + 0.04f, bodyHeight + 0.04f); damageDetector.offset = new Vector2(0f, bodyHeight * 0.5f); }
        if (playerTopSurface != null) { playerTopSurface.size = new Vector2(width, 0.12f); playerTopSurface.offset = new Vector2(0f, bodyHeight - 0.06f); }
        if (warningLight != null) warningLight.transform.localScale = new Vector3(width * 0.43f, 0.08f, 1f);
        if (pistons != null)
            foreach (Transform piston in pistons)
                if (piston != null)
                {
                    Vector3 position = piston.localPosition;
                    position.x = Mathf.Sign(position.x) * width * 0.3f;
                    piston.localPosition = position;
                }
    }

    private void InitializePhase()
    {
        float down = travelDistance / descentSpeed, up = travelDistance / ascentSpeed;
        float time = Mathf.Repeat(startPhase, 1f) * (topWait + warningTime + down + bottomWait + up);
        float y = travelDistance;
        if (time < topWait) { State = CycleState.TopWait; elapsed = time; }
        else if ((time -= topWait) < warningTime) { State = CycleState.Warning; elapsed = time; }
        else if ((time -= warningTime) < down) { State = CycleState.Descending; y -= time * descentSpeed; }
        else if ((time -= down) < bottomWait) { State = CycleState.BottomWait; elapsed = time; y = 0f; }
        else { time -= bottomWait; State = CycleState.Rising; y = time * ascentSpeed; }
        // 開始位相が下降途中でも、実Colliderを突き抜けた位置から始めない。
        float top = transform.position.y + contactSkin + travelDistance;
        head.position = new Vector2(transform.position.x, top);
        float target = transform.position.y + contactSkin + y;
        if (LimitDescent(top - target, out float allowed, out bool onBall, out bool onFloor, out _))
        { target = top - allowed; Enter(onBall ? CycleState.BallBlocked : onFloor ? CycleState.FloorBlocked : CycleState.StandBlocked); }
        head.position = new Vector2(transform.position.x, target);
    }

    private bool LimitDescent(float distance, out float allowed, out bool onBall, out bool onFloor, out Vector2 point)
    {
        allowed = distance; onBall = onFloor = false; point = default;
        if (pressCollider == null) return false;
        // 実際に当たった鉄球・台座・床を支点とし、Playerでは停止しない。
        pressCollider.Cast(Vector2.down, damageFilter, supportHits, distance + contactSkin, true);
        bool found = false;
        float nearest = float.PositiveInfinity;
        foreach (var hit in supportHits)
        {
            Collider2D c = hit.collider;
            if (c == null || hit.normal.y <= 0.001f) continue;
            bool ball = launcher != null && c.attachedRigidbody == launcher.BallBody;
            bool stand = c.GetComponentInParent<PressBallStandController>() != null;
            bool floor = !ball && !stand && (floorLayers.value & (1 << c.gameObject.layer)) != 0 &&
                c.GetComponentInParent<Player>() == null && c.GetComponentInParent<FallingPressController>() == null;
            if ((!ball && !stand && !floor) || (floor ? hit.point.y : c.bounds.max.y) > UndersideY + contactSkin) continue;
            if (hit.distance >= nearest) continue;
            found = true; nearest = hit.distance; point = hit.point; onBall = ball; onFloor = floor;
        }
        if (found) allowed = Mathf.Clamp(nearest - contactSkin, 0f, distance);
        return found;
    }

    private void FixedUpdate()
    {
        if (head == null || (registeredLeader != null && registeredLeader.isActiveAndEnabled && registeredLeader.head != null)) return;
        BallContact = null;
        foreach (var linked in linkedHeads) linked.BallContact = null;
        float dt = Time.fixedDeltaTime;
        float bottom = transform.position.y + contactSkin, top = bottom + travelDistance;
        float y = head.position.y, next = y;
        RestoreContacts(false);
        elapsed += dt;
        if (synchronize)
        {
            UpdateSynchronized(y, bottom, top, dt);
            return;
        }
        switch (State)
        {
            case CycleState.TopWait: if (elapsed >= topWait) Enter(CycleState.Warning); break;
            case CycleState.Warning: if (elapsed >= warningTime) Enter(CycleState.Descending); break;
            case CycleState.Descending:
            case CycleState.BallBlocked:
            case CycleState.StandBlocked:
            case CycleState.FloorBlocked:
                next = Mathf.MoveTowards(y, bottom, descentSpeed * dt);
                if (LimitDescent(y - next, out float allowed, out bool onBall, out bool onFloor, out Vector2 point))
                {
                    next = y - allowed;
                    CycleState blocked = onBall ? CycleState.BallBlocked : onFloor ? (next <= bottom + Physics2D.defaultContactOffset ? CycleState.BottomWait : CycleState.FloorBlocked) : CycleState.StandBlocked;
                    if (onBall) BallContact = point;
                    if (State != blocked) { Enter(blocked); Impact(onBall, point); }
                    if (elapsed >= bottomWait) Enter(CycleState.Rising);
                }
                else
                {
                    if (IsBlocked) Enter(CycleState.Descending);
                    if (next <= bottom) { Enter(CycleState.BottomWait); Impact(false, new Vector2(head.position.x, bottom)); }
                }
                break;
            case CycleState.BottomWait: if (elapsed >= bottomWait) Enter(CycleState.Rising); break;
            case CycleState.Rising:
                next = Mathf.MoveTowards(y, top, ascentSpeed * dt);
                if (next >= top) Enter(CycleState.TopWait);
                break;
        }
        ApplyCrushDamage(y, next);
        head.MovePosition(new Vector2(transform.position.x, next));
    }

    private void Enter(CycleState state) { State = state; elapsed = 0f; }

    private void UpdateSynchronized(float y, float bottom, float top, float dt)
    {
        float downTime = travelDistance / descentSpeed, upTime = travelDistance / ascentSpeed;
        float cycle = topWait + warningTime + downTime + bottomWait + upTime;
        float time = Mathf.Repeat(Time.fixedTime + startPhase * cycle, cycle);
        float warningStart = topWait, downStart = warningStart + warningTime;
        float downEnd = downStart + downTime, upStart = downEnd + bottomWait;
        float next;
        CycleState phase;
        if (time < downStart)
        {
            phase = time < warningStart ? CycleState.TopWait : CycleState.Warning;
            next = Mathf.MoveTowards(y, top, ascentSpeed * dt);
        }
        else if (time < upStart)
        {
            float scheduled = time < downEnd ? Mathf.Max(bottom, top - descentSpeed * (time - downStart)) : bottom;
            next = Mathf.MoveTowards(y, scheduled, descentSpeed * dt);
            // すべてのヘッドを動かす前に、それぞれの接触を調べて一番高い停止面を共有する。
            PressStop stop = default;
            ProbeSynchronizedStop(next, ref stop);
            foreach (var linked in linkedHeads) linked.ProbeSynchronizedStop(next, ref stop);
            if (stop.source != null)
            {
                next = stop.height;
                phase = stop.onBall ? CycleState.BallBlocked : stop.onFloor
                    ? (next <= bottom + Physics2D.defaultContactOffset ? CycleState.BottomWait : CycleState.FloorBlocked)
                    : CycleState.StandBlocked;
                if (stop.onBall) stop.source.BallContact = stop.point;
                if (State != phase) stop.source.Impact(stop.onBall, stop.point);
            }
            else if (next <= bottom)
            {
                phase = CycleState.BottomWait;
                if (State != phase) Impact(false, new Vector2(head.position.x, bottom));
            }
            else phase = CycleState.Descending;
        }
        else
        {
            phase = CycleState.Rising;
            next = Mathf.MoveTowards(y, top, ascentSpeed * dt);
        }
        CommitSynchronizedMove(next, phase);
        foreach (var linked in linkedHeads)
        {
            if (linked.head == null) continue;
            linked.RestoreContacts(false);
            linked.elapsed += dt;
            linked.CommitSynchronizedMove(next, phase);
        }
    }

    private void ProbeSynchronizedStop(float target, ref PressStop stop)
    {
        if (head == null || UndersideY < target ||
            !LimitDescent(UndersideY - target, out float allowed, out bool onBall, out bool onFloor, out Vector2 point)) return;
        float height = UndersideY - allowed;
        if (stop.source != null && (height < stop.height || (height == stop.height && !onBall))) return;
        stop = new PressStop { source = this, height = height, onBall = onBall, onFloor = onFloor, point = point };
    }

    private void CommitSynchronizedMove(float next, CycleState phase)
    {
        if (State != phase) Enter(phase);
        float y = head.position.y;
        ApplyCrushDamage(y, next);
        head.MovePosition(new Vector2(transform.position.x, next));
    }

    private float PlayerDownSpace(Collider2D c, float requested)
    {
        if (HasFootSupport(c)) return 0f;
        Player player = c.GetComponentInParent<Player>();
        ContactFilter2D filter = damageFilter; filter.SetLayerMask(player.GroundLayers);
        c.Cast(Vector2.down, filter, groundHits, requested + contactSkin, true);
        float available = requested;
        foreach (var hit in groundHits)
        {
            if (hit.collider == null || hit.normal.y <= 0.5f || hit.collider.attachedRigidbody == head ||
                hit.collider.transform.IsChildOf(player.transform) || Physics2D.GetIgnoreCollision(c, hit.collider)) continue;
            var oneWay = hit.collider.GetComponentInParent<OneWayPlatform>();
            if (oneWay != null && !oneWay.BlocksBodyCorrection(c.attachedRigidbody, Vector2.down, hit.normal)) continue;
            available = Mathf.Min(available, Mathf.Max(0f, hit.distance - contactSkin));
        }
        return available;
    }

    private void ApplyCrushDamage(float from, float to)
    {
        if (State == CycleState.TopWait || State == CycleState.Warning || State == CycleState.Rising) return;
        // 移動とは独立したダメージ判定。解除した実体衝突に依存せず、移動区間も含めて検出する。
        Vector2 center = new Vector2(head.position.x, (from + to + bodyHeight) * 0.5f);
        Vector2 size = new Vector2(width + 0.04f, bodyHeight + Mathf.Abs(to - from) + 0.04f);
        Physics2D.OverlapBox(center, size, 0f, damageFilter, damageHits);
        foreach (var c in damageHits)
        {
            PlayerHealth hp = c.GetComponentInParent<PlayerHealth>();
            if (hp == null || hp.IsDead || hp.IsRespawning || hp.GetComponent<Player>() == null) continue;
            Bounds player = c.bounds, press = pressCollider.bounds;
            float overlap = Mathf.Min(player.max.x, press.max.x) - Mathf.Max(player.min.x, press.min.x);
            IgnoredContact contact = FindIgnoredContact(c);
            if (contact == null)
            {
                if (to >= from || overlap <= 0f || player.center.y >= from || player.max.y < to - contactSkin) continue;
                float needed = Mathf.Max(0f, player.max.y + contactSkin - to);
                if (PlayerDownSpace(c, needed) >= needed - 0.001f) continue;
                // 挟む直前に、このプレスとの押し込みだけを解除。Playerの床・台座・他プレスとの衝突は維持。
                contact = IgnoreContact(c);
            }
            if (overlap < player.size.x * 0.5f || !HasFootSupport(c)) continue;
            if (TryCrushRespawn(player, to)) continue;
            if (contact.feedbackUntil < 0f)
            {
                // 旧Player停止時と同じ接触面・保持期間で既存の演出を呼ぶ。下降位置には使わない。
                contact.visualUnderside = player.max.y + contactSkin;
                contact.feedbackUntil = Time.fixedTime + bottomWait;
            }
            if (Time.fixedTime >= contact.feedbackUntil) continue;
            var squash = hp.GetComponent<PressPlayerSquash>();
            if (squash == null) squash = hp.gameObject.AddComponent<PressPlayerSquash>();
            Collider2D ballCollider = launcher != null && launcher.BallBody != null
                ? launcher.BallBody.GetComponent<Collider2D>() : null;
            float ballHeight = ballCollider != null ? ballCollider.bounds.size.y : 0f;
            squash.Contact(contact.visualUnderside, minimumSquashHeight, maximumSquashWidth,
                squashHoldTime, squashRecoveryTime, body != null ? body.sortingOrder : 3, ballHeight);
            float side = player.center.x < head.position.x ? -1f : 1f;
            hp.TakeDamage(damage, new Vector2(knockback.x * side, knockback.y));
        }
    }

    private bool TryCrushRespawn(Bounds player, float underside)
    {
        if (crushReturnPoint == null || respawnManager == null) return false;
        Vector2 scale = new Vector2(maximumSquashWidth, minimumSquashHeight);
        float lowestPose = Mathf.Max(transform.position.y, player.min.y + player.size.y * minimumSquashHeight);
        float compressionTime = Mathf.Max(0f, underside - lowestPose) / descentSpeed;
        if (!respawnManager.RespawnFromCrush(crushReturnPoint.position, damage, compressionTime + crushHold, scale, body)) return false;

        Vector2 point = new Vector2(player.center.x, Mathf.Min(underside, player.max.y));
        var ballSparks = impactSparks != null ? impactSparks : launcher != null && launcher.BallBody != null
            ? launcher.BallBody.GetComponent<MorningStarImpactSparks>() : null;
        if (ballSparks != null) ballSparks.PlayPressCrush(point, impactSparkCount);
        AudioClip clip = ballImpact != null ? ballImpact : floorImpact;
        PlayPressureSound(clip, 0.78f);
        if (cameraShake != null) cameraShake.Shake(0.17f, 0.18f);
        return true;
    }

    private IgnoredContact IgnoreContact(Collider2D c)
    {
        var contact = FindIgnoredContact(c);
        if (contact == null)
        {
            contact = new IgnoredContact { collider = c, bodyWasIgnored = Physics2D.GetIgnoreCollision(pressCollider, c),
                topWasIgnored = playerTopSurface != null && Physics2D.GetIgnoreCollision(playerTopSurface, c) };
            ignoredContacts.Add(contact);
        }
        Physics2D.IgnoreCollision(pressCollider, c, true);
        if (playerTopSurface != null) Physics2D.IgnoreCollision(playerTopSurface, c, true);
        return contact;
    }

    private IgnoredContact FindIgnoredContact(Collider2D c)
    {
        foreach (var contact in ignoredContacts)
            if (contact.collider == c) return contact;
        return null;
    }

    private void RestoreContacts(bool all)
    {
        for (int i = ignoredContacts.Count - 1; i >= 0; i--)
        {
            var contact = ignoredContacts[i]; Collider2D c = contact.collider;
            if (!all && c != null && c.enabled && c.gameObject.activeInHierarchy)
            {
                ColliderDistance2D separation = pressCollider.Distance(c);
                if (separation.isValid && separation.distance <= contactSkin + 0.01f) continue;
            }
            // 重なっている間は戻さない。離脱・復帰後は閉じた隙間への侵入も通常Colliderが防ぐ。
            if (c != null && c.gameObject.activeInHierarchy)
            {
                if (pressCollider != null && pressCollider.gameObject.activeInHierarchy)
                    Physics2D.IgnoreCollision(pressCollider, c, contact.bodyWasIgnored);
                if (playerTopSurface != null && playerTopSurface.gameObject.activeInHierarchy)
                    Physics2D.IgnoreCollision(playerTopSurface, c, contact.topWasIgnored);
            }
            ignoredContacts.RemoveAt(i);
        }
    }

    private bool HasFootSupport(Collider2D playerCollider)
    {
        Bounds player = playerCollider.bounds;
        int count = playerCollider.GetContacts(playerSupportContacts);
        for (int i = 0; i < count; i++)
        {
            ContactPoint2D contact = playerSupportContacts[i];
            if (contact.normal.y <= 0.5f || contact.point.y > player.min.y + 0.12f) continue;
            Collider2D support = contact.collider == playerCollider ? contact.otherCollider : contact.collider;
            if (support == null || support.isTrigger || support.transform.IsChildOf(playerCollider.transform) ||
                support.attachedRigidbody == head) continue;
            // 接地猶予フラグを使わず実接触を見る。跳び立った直後の古い接触も除く。
            float supportSpeed = support.attachedRigidbody != null
                ? support.attachedRigidbody.GetPointVelocity(contact.point).y : 0f;
            float playerSpeed = playerCollider.attachedRigidbody != null
                ? playerCollider.attachedRigidbody.GetPointVelocity(contact.point).y : 0f;
            if (playerSpeed - supportSpeed <= 0.1f) return true;
        }
        return false;
    }

    private void Impact(bool onBall, Vector2 point)
    {
        if (!onBall && point.y <= transform.position.y + contactSkin + 0.1f) Landed?.Invoke(this);
        AudioClip clip = onBall ? GameplaySfx.Clip("PressBallHit") : floorImpact;
        if (onBall && clip == null) clip = ballImpact;
        if (audioSource != null && clip != null)
            audioSource.PlayOneShot(clip, ImpactGain(point.y));
        var ballSparks = impactSparks != null ? impactSparks : launcher != null && launcher.BallBody != null
            ? launcher.BallBody.GetComponent<MorningStarImpactSparks>() : null;
        if (ballSparks != null) ballSparks.PlayPressImpact(point, impactSparkCount);
        if (cameraShake != null)
            cameraShake.Shake(0.18f, (onBall ? 0.11f : 0.18f) * EnemySfx.Gain(point, 14f));
    }

    private void LateUpdate()
    {
        // Stop at the top even if the cycle still says Rising.
        float liftVolume = 0f;
        if (head != null && State == CycleState.Rising && CurrentClearance < travelDistance + contactSkin - 0.001f)
            liftVolume = 0.22f * FaceGain(UndersideY, 12f);
        GameplaySfx.UpdateLoop(ref liftLoop, gameObject, "PressLift", liftVolume, 1f);

        if (warningLight != null)
            warningLight.color = State == CycleState.Warning
                ? Color.Lerp(new Color(1f, 0.15f, 0.08f), Color.yellow, Mathf.PingPong(elapsed * 10f, 1f))
                : IsBlocked ? (HasSafeClearance ? new Color(0.3f, 1f, 0.75f) : new Color(1f, 0.55f, 0.08f)) : Color.cyan;
        if (pistons == null || head == null) return;
        foreach (Transform piston in pistons)
        {
            if (piston == null) continue;
            float length = Mathf.Max(0.3f, transform.position.y + travelDistance + bodyHeight + 1f - head.position.y - bodyHeight);
            Vector3 p = piston.position; p.y = head.position.y + bodyHeight + length * 0.5f; piston.position = p;
            Vector3 scale = piston.localScale; scale.y = length / 3f; piston.localScale = scale;
        }
    }

    private void OnValidate()
    {
        width = Mathf.Max(2f, width); bodyHeight = Mathf.Max(0.2f, bodyHeight);
        travelDistance = Mathf.Max(0.5f, travelDistance);
        descentSpeed = Mathf.Max(0.1f, descentSpeed); ascentSpeed = Mathf.Max(0.1f, ascentSpeed);
#if UNITY_EDITOR
        // Tiled SpriteRenderer changes send messages, so apply Inspector edits after validation.
        UnityEditor.EditorApplication.delayCall -= ApplyValidatedGeometry;
        UnityEditor.EditorApplication.delayCall += ApplyValidatedGeometry;
#endif
    }

#if UNITY_EDITOR
    private void ApplyValidatedGeometry()
    {
        if (this != null && body != null && body.sprite != null) ApplyGeometry();
    }
#endif
}
