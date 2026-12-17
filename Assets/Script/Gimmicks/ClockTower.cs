using UnityEngine;

/// <summary>One powered cycle per scene. The hands are solid at rest and form a fixed bridge after turning.</summary>
[DisallowMultipleComponent]
public sealed class ClockTower : MonoBehaviour
{
    public enum ClockState { Idle, Activating, Rotating, Locking, Completed }

    [SerializeField] private SpriteRenderer face;
    [SerializeField] private SpriteRenderer minuteHand;
    [SerializeField] private SpriteRenderer hourHand;
    [SerializeField] private Collider2D minuteBarrier;
    [SerializeField] private Collider2D hourBarrier;
    [SerializeField] private Collider2D bridge;
    [SerializeField] private Collider2D ballBridge;

    [Header("Rotation")]
    [SerializeField, Min(1f)] private float minuteSpeed = 480f;
    [SerializeField, Min(0f)] private float accelerationTime = 0.36f;
    [SerializeField, Min(0f)] private float decelerationTime = 0.48f;
    [SerializeField, Min(0.01f)] private float hourStepTime = 0.13f;
    [SerializeField, Min(0f)] private float activationTime = 0.30f;
    [SerializeField, Min(0f)] private float lockingTime = 0.22f;
    [SerializeField, Range(0, 24), Tooltip("3 turns move the hour hand from 6 to 9. A bridge requires a horizontal final pose.")]
    private int minuteTurns = 3;
    [SerializeField, Range(0f, 359f), Tooltip("Clockwise from 12 o'clock. 90 degrees aligns the minute hand with the right bank.")]
    private float finalMinuteAngle = 90f;
    [SerializeField, Tooltip("固定した針が届く左右の足場端。時計台からのローカルX。両方が0なら既存の長さを使う。")]
    private Vector2 lockedHandSpan;

    [Header("Presentation")]
    [SerializeField] private Transform driveGear;
    [SerializeField] private Transform idlerGear;
    [SerializeField, Min(0f)] private float gearRatio = 0.65f;
    [SerializeField] private SpriteRenderer[] powerLights;
    [SerializeField] private SpriteRenderer[] lockSparks;
    [SerializeField, Tooltip("作動時の時計台へのフォーカスと、橋が固定されたときのカメラ揺れを使う。")]
    private bool frameActivation = true;
    [SerializeField] private CameraFollow stageCamera;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip gearSound;
    [SerializeField] private AudioClip spinSound;
    [SerializeField] private AudioClip stepSound;
    [SerializeField] private AudioClip lockSound;

    [Header("Approach Framing")]
    [SerializeField, Tooltip("接近時にカメラを寄せる時計台の外装。")]
    private SpriteRenderer approachTowerBody;
    [SerializeField, Min(0f), Tooltip("文字盤の外縁からこの距離に入ると構図を広げ始める。0で無効。")]
    private float approachDistance = 6.5f;
    [SerializeField, Min(0f), Tooltip("文字盤の外縁からこの距離で接近時の構図が最大になる。")]
    private float fullApproachDistance = 3.5f;

    public ClockState State { get; private set; }
    public float MinuteTravel { get; private set; }
    public int HourSteps { get; private set; }

    private float phaseTime;
    private float stepElapsed;
    private float peakSpeed;
    private float cruiseTime;
    private float gearTravel;
    private Camera lens;
    private CameraShake2D cameraShake;
    private ClockTowerOverview overview;
    internal bool ApproachSuppressed { get; private set; }

    internal void SuppressApproach()
    {
        ApproachSuppressed = true;
        if (overview != null) overview.CancelApproach();
    }
    private Player actor;
    private PlayerHealth health;
    private bool ownsInput;
    private Vector3 startingCameraPosition;
    private Vector3 activationFrameCenter;
    private float startingLens;
    private float activationFrameSize;
    private float cameraTime;
    private Vector2 handLengthsBeforeLock;
    private Vector2 handLengthsAfterLock;

    private float TotalTravel => minuteTurns * 360f + finalMinuteAngle;

    private void Awake()
    {
        SetHands(0f, 0f);
        minuteBarrier.enabled = hourBarrier.enabled = true;
        bridge.enabled = ballBridge.enabled = false;
        SetLight(powerLights, 0f);
        SetLight(lockSparks, 0f);
        TryGetComponent(out overview);

        if (stageCamera == null && Camera.main != null)
            stageCamera = Camera.main.GetComponent<CameraFollow>();
        if (stageCamera != null)
        {
            lens = stageCamera.GetComponent<Camera>();
            cameraShake = stageCamera.GetComponent<CameraShake2D>();
        }
    }

    private void OnDisable()
    {
        ReleaseInput();
        if (State != ClockState.Completed && overview != null) overview.CancelActivation();
        ReleaseCamera();
    }

    internal float GetApproachFraming(CameraFollow camera, Vector2 playerPosition, out Vector2 focus)
    {
        focus = default;
        if (overview != null && overview.isActiveAndEnabled) return 0f;
        if (ApproachSuppressed || !isActiveAndEnabled || State != ClockState.Idle || stageCamera != camera || face == null)
            return 0f;

        Bounds faceBounds = face.bounds;
        float distance = Vector2.Distance(playerPosition, faceBounds.ClosestPoint(playerPosition));
        if (distance >= approachDistance) return 0f;

        Bounds towerBounds = approachTowerBody != null ? approachTowerBody.bounds : faceBounds;
        focus = (Vector2)towerBounds.center + Vector2.up * (towerBounds.extents.y * 0.2f);
        float blendRange = Mathf.Max(0.01f, approachDistance - fullApproachDistance);
        return Mathf.SmoothStep(0f, 1f, (approachDistance - distance) / blendRange);
    }

    internal bool TryActivate(Player initiator)
    {
        if (!isActiveAndEnabled || State != ClockState.Idle) return false;

        // Keep the stationary hand colliders until the blades begin to turn.
        State = ClockState.Activating;
        phaseTime = 0f;
        float rampTime = accelerationTime + decelerationTime;
        peakSpeed = rampTime > 0f ? Mathf.Min(minuteSpeed, 2f * TotalTravel / rampTime) : minuteSpeed;
        cruiseTime = peakSpeed > 0f ? Mathf.Max(0f, TotalTravel / peakSpeed - rampTime * 0.5f) : 0f;
        actor = initiator;
        health = actor != null ? actor.GetComponent<PlayerHealth>() : null;
        if (ActorAvailable && !actor.IsGimmickInputBlocked)
        {
            ownsInput = true;
            actor.SetGimmickInputBlocked(true);
            if (actor.TryGetComponent<Rigidbody2D>(out var body)) body.linearVelocityX = 0f;
        }
        if (overview != null && overview.isActiveAndEnabled)
        {
            if (ActorAvailable) overview.BeginActivation(actor, activationTime);
        }
        else
            BeginCamera();
        return true;
    }

    private void Update()
    {
        if (ownsInput && !ActorAvailable) ReleaseInput();
        float dt = Time.deltaTime;
        if (dt <= 0f || State == ClockState.Idle) return;
        phaseTime += dt;
        switch (State)
        {
            case ClockState.Activating:
                TurnGears(dt * 40f);
                SetLight(powerLights, Mathf.Clamp01(phaseTime * 7f));
                SetLight(lockSparks, 1f - Mathf.Clamp01(phaseTime / 0.32f));
                if (phaseTime >= activationTime)
                {
                    State = ClockState.Rotating;
                    minuteBarrier.enabled = hourBarrier.enabled = false;
                    phaseTime = 0f;
                    Play(gearSound);
                    Play(spinSound);
                }
                break;
            case ClockState.Rotating:
                AdvanceHands(dt);
                break;
            case ClockState.Locking:
                if (handLengthsAfterLock.x > 0f)
                    SetHandLengths(Mathf.SmoothStep(0f, 1f, phaseTime / Mathf.Max(0.01f, lockingTime)));
                if (phaseTime >= lockingTime) Complete();
                break;
            case ClockState.Completed:
                SetLight(lockSparks, 1f - Mathf.Clamp01(phaseTime / 0.30f));
                if (phaseTime >= 0.30f) enabled = false;
                break;
        }
        UpdateCamera(dt);
    }

    private void AdvanceHands(float dt)
    {
        float travel = TravelAt(phaseTime);
        TurnGears((travel - MinuteTravel) * gearRatio);
        MinuteTravel = travel;
        int earned = Mathf.Min(minuteTurns, Mathf.FloorToInt(MinuteTravel / 360f));
        float stepFraction = 0f;
        if (HourSteps < earned)
        {
            if (stepElapsed == 0f) Play(stepSound);
            stepElapsed += dt;
            stepFraction = Mathf.SmoothStep(0f, 1f, stepElapsed / hourStepTime);
            if (stepElapsed >= hourStepTime)
            {
                HourSteps++;
                stepElapsed = stepFraction = 0f;
            }
        }
        SetHands(MinuteTravel, (HourSteps + stepFraction) * 30f);
        SetLight(powerLights, 0.72f + 0.28f * Mathf.Sin(phaseTime * 19f));
        if (MinuteTravel >= TotalTravel && HourSteps == minuteTurns)
        {
            State = ClockState.Locking;
            phaseTime = 0f;
            PrepareHandExtension();
        }
    }

    private float TravelAt(float time)
    {
        if (time < accelerationTime)
            return peakSpeed * time * time / (2f * accelerationTime);

        time -= accelerationTime;
        float accelerationTravel = peakSpeed * accelerationTime * 0.5f;
        if (time < cruiseTime) return accelerationTravel + peakSpeed * time;

        time -= cruiseTime;
        if (time >= decelerationTime) return TotalTravel;
        return accelerationTravel + peakSpeed * (cruiseTime + time - time * time / (2f * decelerationTime));
    }

    private void Complete()
    {
        if (Mathf.Abs(Mathf.DeltaAngle(finalMinuteAngle, 90f)) > 0.01f ||
            Mathf.Abs(Mathf.DeltaAngle(minuteTurns * 30f, 90f)) > 0.01f)
        {
            Debug.LogError("ClockTower: both hands must finish horizontal to release the bridge.", this);
            ReleaseCamera();
            enabled = false;
            return;
        }

        // Match the walkable plane exactly, including after long frames.
        SetHands(90f, 90f);
        if (handLengthsAfterLock.x > 0f)
        {
            SetHandLengths(1f);
            SetBridgeSpan(bridge);
            SetBridgeSpan(ballBridge);
        }
        bridge.enabled = ballBridge.enabled = true;
        State = ClockState.Completed;
        phaseTime = 0f;
        SetLight(powerLights, 1f);
        SetLight(lockSparks, 1f);
        Play(lockSound);
        ReleaseInput();
        ReleaseCamera();
        if (frameActivation && cameraShake != null && actor != null && Mathf.Abs(actor.transform.position.x - transform.position.x) < 19f)
            cameraShake.Shake(0.16f, 0.13f);
    }

    private void SetHands(float minute, float hour)
    {
        minuteHand.transform.localRotation = Quaternion.Euler(0f, 0f, -minute);
        hourHand.transform.localRotation = Quaternion.Euler(0f, 0f, 180f - hour);
    }

    private void PrepareHandExtension()
    {
        if (lockedHandSpan.x >= 0f || lockedHandSpan.y <= 0f) return;
        float left = transform.TransformPoint(Vector3.right * lockedHandSpan.x).x;
        float right = transform.TransformPoint(Vector3.right * lockedHandSpan.y).x;
        float hourX = hourHand.transform.position.x;
        float minuteX = minuteHand.transform.position.x;
        float leftLength = hourX - hourHand.bounds.min.x;
        float rightLength = minuteHand.bounds.max.x - minuteX;
        if (leftLength < 0.01f || rightLength < 0.01f || left >= hourX || right <= minuteX) return;

        handLengthsBeforeLock = new Vector2(hourHand.transform.localScale.y, minuteHand.transform.localScale.y);
        handLengthsAfterLock = Vector2.Scale(handLengthsBeforeLock, new Vector2((hourX - left) / leftLength,
            (right - minuteX) / rightLength));
    }

    private void SetHandLengths(float progress)
    {
        Vector2 lengths = Vector2.Lerp(handLengthsBeforeLock, handLengthsAfterLock, progress);
        Vector3 hour = hourHand.transform.localScale;
        Vector3 minute = minuteHand.transform.localScale;
        hour.y = lengths.x;
        minute.y = lengths.y;
        hourHand.transform.localScale = hour;
        minuteHand.transform.localScale = minute;
    }

    private void SetBridgeSpan(Collider2D collider)
    {
        if (collider is not BoxCollider2D box) return;
        float left = box.transform.InverseTransformPoint(transform.TransformPoint(Vector3.right * lockedHandSpan.x)).x;
        float right = box.transform.InverseTransformPoint(transform.TransformPoint(Vector3.right * lockedHandSpan.y)).x;
        box.size = new Vector2(Mathf.Abs(right - left), box.size.y);
        box.offset = new Vector2((left + right) * 0.5f, box.offset.y);
    }

    private void TurnGears(float degrees)
    {
        gearTravel = Mathf.Repeat(gearTravel + degrees, 1440f);
        driveGear.localRotation = Quaternion.Euler(0f, 0f, -gearTravel);
        idlerGear.localRotation = Quaternion.Euler(0f, 0f, gearTravel * 1.75f);
    }

    private static void SetLight(SpriteRenderer[] lights, float alpha)
    {
        foreach (SpriteRenderer light in lights)
        {
            Color color = light.color;
            color.a = alpha;
            light.color = color;
        }
    }

    private void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip);
    }

    private bool ActorAvailable => actor != null && actor.isActiveAndEnabled && actor.InputEnabled && !actor.IsGoalInputBlocked &&
        (health == null || (!health.IsDead && !health.IsRespawning));

    private void ReleaseInput()
    {
        if (!ownsInput) return;
        ownsInput = false;
        if (actor != null) actor.SetGimmickInputBlocked(false);
    }

    private void BeginCamera()
    {
        if (!frameActivation || !ActorAvailable || lens == null || !stageCamera.isActiveAndEnabled ||
            Mathf.Abs(actor.transform.position.x - transform.position.x) > 18f || !stageCamera.BeginEventControl(this))
            return;
        startingCameraPosition = stageCamera.transform.position;
        startingLens = lens.orthographicSize;
        Bounds frame = face.bounds;
        frame.Encapsulate(actor.transform.position + Vector3.up * 1.7f);
        frame.Expand(new Vector3(3.6f, 1.3f, 0f));
        activationFrameCenter = frame.center;
        activationFrameSize = Mathf.Max(startingLens, frame.extents.y, frame.extents.x / Mathf.Max(0.1f, lens.aspect));
        cameraTime = 0f;
    }

    private void UpdateCamera(float dt)
    {
        if (stageCamera == null || !stageCamera.IsEventControlledBy(this)) return;
        if (!ActorAvailable)
        {
            ReleaseCamera();
            return;
        }
        cameraTime += dt;
        float blend = Mathf.SmoothStep(0f, 1f, cameraTime / Mathf.Max(0.01f, activationTime));
        stageCamera.SetEventFraming(this, Vector3.Lerp(startingCameraPosition, activationFrameCenter, blend),
            Mathf.Lerp(startingLens, activationFrameSize, blend));
    }

    private void ReleaseCamera()
    {
        if (stageCamera == null || !stageCamera.IsEventControlledBy(this)) return;
        // CameraFollow adopts this framing and blends back along its normal tracking path.
        stageCamera.EndEventControl(this);
    }
}
