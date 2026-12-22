using UnityEngine;

/// <summary>時計台への到達と引き返しを、中ボスの登場と歯車の解放につなぐ。</summary>
[DisallowMultipleComponent]
public sealed class ClockTowerMantisEncounter : MonoBehaviour
{
    [Header("Encounter")]
    [SerializeField] private Player player;
    [SerializeField] private GimmickRespawnController respawn;
    [SerializeField] private SlashMantis mantis;
    [SerializeField] private ClockGearSocket gearSocket;
    [SerializeField, Tooltip("差し込み口の手前で時計台への到達を記録するX座標。")]
    private float approachX = 455.5f;
    [SerializeField, Min(0.1f), Tooltip("時計台側へ最も進んだ位置から引き返す距離。")]
    private float retreatDistance = 4f;
    [SerializeField, Min(0f), Tooltip("時計台に近づいてから登場できるようになるまでの最短時間。")]
    private float minimumApproachTime = 0.8f;

    [Header("Entrance")]
    [SerializeField] private SpriteRenderer mantisSprite;
    [SerializeField] private Sprite fallingPose;
    [SerializeField] private Sprite readyPose;
    [SerializeField] private Camera stageCamera;
    [SerializeField] private ParticleSystem landingDust;
    [SerializeField] private Sprite[] landingImpactFrames;
    [SerializeField] private Sprite[] flourishFrames;
    [SerializeField] private Sprite flourishSlash;
    [SerializeField] private Material entranceImpactMaterial;
    [SerializeField] private AudioClip entranceCue;
    [SerializeField] private AudioClip landingSound;
    [SerializeField] private AudioClip flourishSound;
    [SerializeField, Min(0.1f)] private float cueDuration = 0.95f;
    [SerializeField, Min(0.1f)] private float dropDuration = 0.86f;
    [SerializeField, Min(0.1f)] private float readyDuration = 1.15f;
    [SerializeField, Min(0.1f)] private float flourishDuration = 1.35f;
    [SerializeField, Min(0.1f)] private float resolveDuration = 0.82f;
    [SerializeField, Min(0.1f), Tooltip("登場の予兆を始める前にカメラを寄せる時間。")]
    private float framingDuration = 0.88f;
    [SerializeField, Min(0f), Tooltip("倍率を固定したまま、登場前にカマキリ側へ寄せる最大距離。")]
    private float entranceCameraShift = 1.85f;

    private enum EncounterState { Approaching, Retreating, Framing, Cue, Falling, Ready, Flourish, Resolve, Fighting, Defeated }
    private EncounterState state;
    private PlayerHealth playerHealth;
    private Rigidbody2D playerBody;
    private Collider2D playerCollider;
    private EnemyHealth mantisHealth;
    private SpriteRenderer entranceSprite;
    private MotionSpriteEcho fallEcho;
    private ClockTowerMantisPresentation presentation;
    private CameraFollow cameraFollow;
    private AudioSource impactAudio;
    private float furthestApproachX;
    private float elapsed;
    private float entranceHeight;
    private bool ownsInput;
    private Vector3 cameraStart;
    private float cameraShift;
    private bool acquiredCamera;
    private const float ImpactHold = 0.085f;
    private const float CollapseTail = 0.55f;
    private float ResolveProgress => Mathf.Clamp01((elapsed - CollapseTail) / resolveDuration);

    private void Awake()
    {
        if (player == null || respawn == null || mantis == null || gearSocket == null || mantisSprite == null)
        {
            Debug.LogError("ClockTowerMantisEncounter: assign the player, respawn controller, mantis, sprite and gear socket.", this);
            enabled = false;
            return;
        }

        mantisHealth = mantis.GetComponent<EnemyHealth>();
        playerHealth = player.GetComponent<PlayerHealth>();
        playerBody = player.GetComponent<Rigidbody2D>();
        playerCollider = player.GetComponent<Collider2D>();
        presentation = GetComponent<ClockTowerMantisPresentation>();
        presentation?.Prepare(stageCamera);
        if (stageCamera != null) cameraFollow = stageCamera.GetComponent<CameraFollow>();
    }

    private void OnEnable()
    {
        respawn.Respawned += OnPlayerRespawned;
        if (mantisHealth != null) mantisHealth.HitConfirmed += OnMantisHit;
    }

    private void OnDisable()
    {
        if (respawn != null) respawn.Respawned -= OnPlayerRespawned;
        if (mantisHealth != null) mantisHealth.HitConfirmed -= OnMantisHit;
        CancelEntrance();
        if (state == EncounterState.Fighting) presentation?.EndBattle();
    }

    private void OnPlayerRespawned()
    {
        CancelEntrance();
        if (state == EncounterState.Retreating) state = EncounterState.Approaching;
    }

    private void Update()
    {
        if (ownsInput && !PlayerAvailable)
        {
            CancelEntrance();
            return;
        }

        Vector2 position = player.transform.position;
        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        elapsed += dt;
        switch (state)
        {
            case EncounterState.Approaching:
                if (!CanTriggerAt(position) || position.x < approachX) break;
                furthestApproachX = position.x;
                elapsed = 0f;
                state = EncounterState.Retreating;
                break;
            case EncounterState.Retreating:
                if (!CanTriggerAt(position)) break;
                furthestApproachX = Mathf.Max(furthestApproachX, position.x);
                if (elapsed >= minimumApproachTime && player.IsGrounded && furthestApproachX - position.x >= retreatDistance)
                    BeginEntrance();
                break;
            case EncounterState.Framing:
                AdvanceFraming();
                break;
            case EncounterState.Cue:
                presentation?.ShowWarning(Mathf.Clamp01(elapsed / cueDuration));
                if (elapsed >= cueDuration) BeginFall();
                break;
            case EncounterState.Falling:
                AdvanceFall(dt);
                break;
            case EncounterState.Ready:
                fallEcho.Tick(dt, 0f);
                SetLandingScale();
                if (elapsed >= readyDuration + ImpactHold)
                {
                    elapsed = 0f;
                    state = EncounterState.Flourish;
                }
                break;
            case EncounterState.Flourish:
                AdvanceFlourish(dt);
                break;
            case EncounterState.Resolve:
                if (elapsed >= resolveDuration + CollapseTail) BeginFight();
                break;
        }
        // Hold only the landing pose and its effects, without pausing world physics.
        if (state == EncounterState.Ready && elapsed < ImpactHold) return;
        if (ownsInput) presentation?.Tick(dt, state == EncounterState.Resolve ? 1f - ResolveProgress : 1f);
    }

    private bool PlayerAvailable => player.isActiveAndEnabled && player.InputEnabled && !player.IsGoalInputBlocked &&
        (playerHealth == null || (!playerHealth.IsDead && !playerHealth.IsRespawning));

    private bool CanTriggerAt(Vector2 position)
    {
        if (!PlayerAvailable || player.IsGimmickInputBlocked) return false;
        float feet = playerCollider != null ? playerCollider.bounds.min.y : position.y;
        return Mathf.Abs(feet - transform.position.y) <= 4f &&
            position.x <= gearSocket.transform.position.x + 2.5f;
    }

    private void BeginEntrance()
    {
        state = EncounterState.Framing;
        elapsed = 0f;
        acquiredCamera = false;
        ownsInput = true;
        player.SetGimmickInputBlocked(true);
        if (playerBody != null) playerBody.linearVelocityX = 0f;
    }

    private void AdvanceFraming()
    {
        if (entranceCameraShift <= 0f || cameraFollow == null || !cameraFollow.isActiveAndEnabled)
        {
            BeginCue();
            return;
        }

        if (!acquiredCamera)
        {
            if (!cameraFollow.BeginEventControl(this))
            {
                // Give the previous clock shot time to return without holding the player indefinitely.
                if (elapsed >= 1.6f) BeginCue();
                return;
            }

            acquiredCamera = true;
            elapsed = 0f;
            cameraStart = cameraFollow.transform.position;
            float focusX = Mathf.Lerp(transform.position.x, player.transform.position.x, 0.35f);
            cameraShift = Mathf.Clamp(focusX - cameraStart.x, -entranceCameraShift, entranceCameraShift);
        }

        float weight = Mathf.SmoothStep(0f, 1f, elapsed / framingDuration);
        presentation?.PlaceSteel(player.transform.position.x, cameraStart.x + cameraShift, weight);
        bool positioned = cameraFollow.SetEventPosition(this, cameraStart + Vector3.right * (cameraShift * weight));
        if (!positioned || elapsed >= framingDuration) BeginCue();
    }

    private void BeginCue()
    {
        float cameraX = acquiredCamera ? cameraStart.x + cameraShift :
            stageCamera != null ? stageCamera.transform.position.x : transform.position.x;
        presentation?.PlaceSteel(player.transform.position.x, cameraX, 1f);
        state = EncounterState.Cue;
        elapsed = 0f;
        impactAudio = OneShotAudioUtility.FindWorldImpactSource();
        presentation?.Begin(impactAudio, mantisSprite);
        OneShotAudioUtility.Play2D(impactAudio, entranceCue, 0.52f, transform.position);
    }

    private void LateUpdate()
    {
        if (!acquiredCamera || !ownsInput || cameraFollow == null || !cameraFollow.IsEventControlledBy(this)) return;
        Vector3 entrance = cameraStart + Vector3.right * cameraShift;
        if (state == EncounterState.Resolve)
        {
            float weight = Mathf.SmoothStep(0f, 1f, ResolveProgress);
            cameraFollow.SetEventPosition(this, Vector3.Lerp(entrance, FightCameraPosition(), weight));
        }
        else if (state == EncounterState.Ready || state == EncounterState.Flourish)
        {
            float age = state == EncounterState.Ready ? elapsed - ImpactHold : elapsed - flourishDuration * 0.48f;
            float recoil = Mathf.Pow(1f - Mathf.Clamp01(age / 0.28f), 2f);
            if (age >= 0f)
                cameraFollow.SetEventPosition(this, entrance + new Vector3(0.09f * Mathf.Sin(age * 89f),
                    -0.22f * Mathf.Cos(age * 72f)) * recoil);
        }
    }

    private Vector3 FightCameraPosition()
    {
        Vector3 position = cameraStart;
        position.x = player.transform.position.x + cameraFollow.FollowOffset.x;
        return position;
    }

    private void BeginFall()
    {
        state = EncounterState.Falling;
        elapsed = 0f;
        entranceHeight = 8f;
        if (stageCamera != null && stageCamera.orthographic)
            entranceHeight = Mathf.Max(entranceHeight, stageCamera.transform.position.y +
                stageCamera.orthographicSize - transform.position.y + 0.2f);

        // Only the sprite falls. The scene's enemy stays inactive until the stance finishes.
        entranceSprite = new GameObject("Mantis entrance sprite").AddComponent<SpriteRenderer>();
        entranceSprite.transform.SetParent(transform, false);
        entranceSprite.transform.position = transform.position + Vector3.up * entranceHeight;
        entranceSprite.transform.localScale = mantisSprite.transform.lossyScale;
        entranceSprite.gameObject.layer = mantisSprite.gameObject.layer;
        entranceSprite.sortingLayerID = mantisSprite.sortingLayerID;
        entranceSprite.sortingOrder = mantisSprite.sortingOrder;
        entranceSprite.sharedMaterial = mantisSprite.sharedMaterial;
        entranceSprite.sprite = fallingPose != null ? fallingPose : mantisSprite.sprite;
        entranceSprite.flipX = player.transform.position.x > transform.position.x;
        fallEcho = new MotionSpriteEcho(entranceSprite, transform, 0.17f, 0.62f);
    }

    private void AdvanceFall(float dt)
    {
        float progress = Mathf.Clamp01(elapsed / dropDuration);
        entranceSprite.transform.position = transform.position + Vector3.up * (entranceHeight * (1f - progress * progress * progress));
        // The echo samples the tint at capture time. Restore the silhouette before rendering.
        entranceSprite.color = new Color(0.14f, 0.74f, 1f);
        fallEcho.Tick(dt, Mathf.InverseLerp(0.2f, 0.72f, progress));
        entranceSprite.color = Color.Lerp(new Color(0.09f, 0.14f, 0.24f), Color.white,
            Mathf.SmoothStep(0f, 1f, (progress - 0.77f) / 0.23f));
        presentation?.Trail(entranceSprite.transform.position, dt);
        if (progress < 1f) return;

        elapsed = 0f;
        state = EncounterState.Ready;
        if (readyPose != null) entranceSprite.sprite = readyPose;
        presentation?.Land();
        SetLandingScale();
        if (presentation == null)
            SlashMantisEffect.Play(null, entranceSprite, gameObject.scene, (Vector2)transform.position + Vector2.up * 0.8f,
                entranceSprite.flipX ? -1 : 1, new Vector2(3.6f, 1.65f), 0.77f, landingImpactFrames, material: entranceImpactMaterial);
        PlayLandingDust(-2.35f);
        PlayLandingDust(0f);
        PlayLandingDust(2.35f);
        OneShotAudioUtility.Play2D(impactAudio, landingSound, 0.98f, transform.position);
    }

    private void SetLandingScale()
    {
        float compressed = 1f - Mathf.SmoothStep(0f, 1f, (elapsed - ImpactHold) / 0.2f);
        Vector3 scale = mantisSprite.transform.lossyScale;
        entranceSprite.transform.localScale = new Vector3(scale.x * (1f + compressed * 0.14f),
            scale.y * (1f - compressed * 0.27f), scale.z);
    }

    private void PlayLandingDust(float offset)
    {
        if (landingDust == null) return;
        Vector3 point = transform.position + Vector3.right * offset;
        ParticleSystem dust = Instantiate(landingDust, point, Quaternion.identity, transform);
        dust.Play();
        Destroy(dust.gameObject, 2f);
    }

    private void BeginFight()
    {
        state = EncounterState.Fighting;
        gearSocket.GetComponentInParent<ClockTower>()?.SuppressApproach();
        presentation?.StartBattle();
        FinishPresentation(restoreCamera: true);
        mantis.transform.position = transform.position;
        mantis.gameObject.SetActive(true);
        mantis.Face(player.transform.position.x < mantis.transform.position.x ? -1 : 1);
    }

    private void AdvanceFlourish(float dt)
    {
        fallEcho.Tick(dt, 0f);
        float strikeTime = flourishDuration * 0.48f;
        float animationProgress = elapsed < strikeTime
            ? 0.5f * Mathf.InverseLerp(0f, strikeTime, elapsed)
            : Mathf.Lerp(0.5f, 1f, Mathf.InverseLerp(strikeTime, flourishDuration, elapsed));
        if (flourishFrames is { Length: > 0 })
        {
            int frame = Mathf.Min(flourishFrames.Length - 1, Mathf.FloorToInt(animationProgress * flourishFrames.Length));
            entranceSprite.sprite = flourishFrames[frame];
        }
        presentation?.Sweep(entranceSprite, elapsed - strikeTime);
        if (elapsed - dt < strikeTime && elapsed >= strikeTime)
        {
            int facing = entranceSprite.flipX ? 1 : -1;
            Vector2 tip = (Vector2)transform.position + new Vector2(facing * 2.1f, 0.1f);
            if (presentation != null) presentation.Strike(tip, facing);
            else SlashMantisEffect.Play(flourishSlash, entranceSprite, gameObject.scene, tip, facing,
                new Vector2(3.7f, 2.32f), 0.72f, material: entranceImpactMaterial);
            PlayLandingDust(facing * 2.1f);
            OneShotAudioUtility.Play2D(impactAudio, flourishSound, 0.93f, tip);
        }
        if (elapsed >= flourishDuration)
        {
            elapsed = 0f;
            state = EncounterState.Resolve;
            if (readyPose != null) entranceSprite.sprite = readyPose;
        }
    }

    private void CancelEntrance()
    {
        if (!ownsInput) return;
        state = EncounterState.Approaching;
        presentation?.RestoreSteel();
        FinishPresentation(restoreCamera: false);
    }

    private void FinishPresentation(bool restoreCamera)
    {
        if (cameraFollow != null && cameraFollow.IsEventControlledBy(this))
        {
            if (restoreCamera) cameraFollow.SetEventPosition(this, FightCameraPosition());
            cameraFollow.EndEventControl(this);
        }
        if (ownsInput && player != null) player.SetGimmickInputBlocked(false);
        ownsInput = false;
        presentation?.End();
        fallEcho?.Dispose();
        fallEcho = null;
        if (entranceSprite == null) return;
        entranceSprite.enabled = false;
        Destroy(entranceSprite.gameObject);
        entranceSprite = null;
    }

    private void OnMantisHit(MorningStarHitContext hit, bool lethal)
    {
        if (!lethal || state != EncounterState.Fighting) return;
        state = EncounterState.Defeated;
        presentation?.EndBattle();
        gearSocket.DropGear(mantisSprite.bounds.center, hit.ImpactDirection);
    }
}
