using UnityEngine;

/// <summary>自由転動する台車の設置・復帰・接触演出を管理する。</summary>
[DisallowMultipleComponent, SelectionBase]
[RequireComponent(typeof(Rigidbody2D))]
public sealed class ContainerCart : MonoBehaviour
{
    [SerializeField] private CircleCollider2D leftWheel;
    [SerializeField] private CircleCollider2D rightWheel;

    [Header("溝への固定")]
    [SerializeField] private bool lockInPocket = true;
    [SerializeField] private Transform seatedPose;
    [SerializeField] private Collider2D pocketFloor;
    [SerializeField] private Vector2 seatPositionTolerance = new Vector2(0.36f, 0.12f);
    [SerializeField, Min(0f)] private float seatAngleTolerance = 5f;
    [SerializeField, Min(0f)] private float seatSpeedTolerance = 0.25f;
    [SerializeField, Min(0f)] private float seatAngularSpeedTolerance = 20f;
    [SerializeField, Min(0f)] private float seatHoldTime = 0.2f;

    [Header("演出")]
    [SerializeField] private AudioSource rollingSource;
    [SerializeField, Range(0f, 1f)] private float rollingVolume = 0.3f;
    [SerializeField] private AudioClip morningStarImpact;
    [SerializeField] private AudioClip landingImpact;
    [SerializeField, Min(0f)] private float minimumBallImpactSpeed = 3.5f;
    [SerializeField, Min(0f)] private float minimumLandingSpeed = 2.5f;

    private Rigidbody2D body;
    private Rigidbody2D[] bodies;
    private Vector2[] spawnPositions;
    private float[] spawnAngles;
    private GimmickRespawnController respawn;
    private Player player;
    private AudioSource impactSource;
    private CameraShake2D cameraShake;
    private LayerMask groundLayers;
    private float seatedTime;
    private bool seated;
    private bool leftGrounded;
    private bool rightGrounded;
    private float leftFallSpeed;
    private float rightFallSpeed;
    private float nextImpactTime;

    private void Awake()
    {
        body = GetComponent<Rigidbody2D>();
        if (leftWheel == null || rightWheel == null
            || leftWheel.attachedRigidbody == null || rightWheel.attachedRigidbody == null)
        {
            enabled = false;
            return;
        }

        bodies = new[] { body, leftWheel.attachedRigidbody, rightWheel.attachedRigidbody };
        spawnPositions = new Vector2[bodies.Length];
        spawnAngles = new float[bodies.Length];
        for (int i = 0; i < bodies.Length; i++)
        {
            spawnPositions[i] = bodies[i].position;
            spawnAngles[i] = bodies[i].rotation;
        }
        groundLayers = LayerMask.GetMask("Default", "Walls");
        player = FindAnyObjectByType<Player>();
        respawn = FindAnyObjectByType<GimmickRespawnController>();
        impactSource = OneShotAudioUtility.FindWorldImpactSource();
        Camera mainCamera = Camera.main;
        if (mainCamera != null)
            cameraShake = mainCamera.GetComponent<CameraShake2D>();
        if (rollingSource != null && impactSource != null
            && rollingSource.outputAudioMixerGroup == null)
        {
            rollingSource.outputAudioMixerGroup = impactSource.outputAudioMixerGroup;
        }
    }

    private void OnEnable()
    {
        if (respawn != null)
            respawn.Respawned += ResetCart;
    }

    private void OnDisable()
    {
        if (respawn != null)
            respawn.Respawned -= ResetCart;
        if (rollingSource != null)
            rollingSource.Stop();
    }

    private void FixedUpdate()
    {
        if (seated)
            return;

        UpdateWheelContact(leftWheel, ref leftGrounded, ref leftFallSpeed);
        UpdateWheelContact(rightWheel, ref rightGrounded, ref rightFallSpeed);

        if (!CanSeat())
        {
            seatedTime = 0f;
            return;
        }

        seatedTime += Time.fixedDeltaTime;
        if (seatedTime < seatHoldTime)
            return;

        // 両輪が溝の底に乗った姿勢をそのまま保持する。
        seated = true;
        foreach (Rigidbody2D part in bodies)
            part.bodyType = RigidbodyType2D.Static;
    }

    private bool CanSeat()
    {
        if (!lockInPocket || seatedPose == null || pocketFloor == null)
            return false;

        Vector2 offset = seatedPose.InverseTransformPoint(body.position);
        return Mathf.Abs(offset.x) <= seatPositionTolerance.x
            && Mathf.Abs(offset.y) <= seatPositionTolerance.y
            && Mathf.Abs(Mathf.DeltaAngle(body.rotation, seatedPose.eulerAngles.z)) <= seatAngleTolerance
            && body.linearVelocity.sqrMagnitude <= seatSpeedTolerance * seatSpeedTolerance
            && Mathf.Abs(body.angularVelocity) <= seatAngularSpeedTolerance
            && Mathf.Abs(bodies[1].angularVelocity) <= seatAngularSpeedTolerance
            && Mathf.Abs(bodies[2].angularVelocity) <= seatAngularSpeedTolerance
            && leftWheel.IsTouching(pocketFloor) && rightWheel.IsTouching(pocketFloor);
    }

    private void ResetCart()
    {
        foreach (Rigidbody2D part in bodies)
            part.simulated = false;

        for (int i = 0; i < bodies.Length; i++)
        {
            Rigidbody2D part = bodies[i];
            part.bodyType = RigidbodyType2D.Dynamic;
            Vector3 position = new Vector3(spawnPositions[i].x, spawnPositions[i].y, part.transform.position.z);
            part.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, spawnAngles[i]));
        }

        foreach (Rigidbody2D part in bodies)
        {
            part.simulated = true;
            part.linearVelocity = Vector2.zero;
            part.angularVelocity = 0f;
        }
        Physics2D.SyncTransforms();

        seated = false;
        seatedTime = 0f;
        leftGrounded = rightGrounded = false;
        leftFallSpeed = rightFallSpeed = 0f;
        nextImpactTime = 0f;
        if (rollingSource != null)
            rollingSource.Stop();
    }

    private void UpdateWheelContact(CircleCollider2D wheel, ref bool wasGrounded, ref float fallSpeed)
    {
        bool grounded = wheel.IsTouchingLayers(groundLayers);
        if (grounded && !wasGrounded && fallSpeed >= minimumLandingSpeed
            && Time.time >= nextImpactTime && Proximity() > 0f)
        {
            Vector2 point = wheel.bounds.center - Vector3.up * wheel.bounds.extents.y;
            PlayImpact(landingImpact, point, fallSpeed);
            var launcher = player != null ? player.GetComponent<MorningStarLauncher>() : null;
            if (launcher != null && launcher.BallBody != null
                && launcher.BallBody.TryGetComponent(out MorningStarImpactSparks sparks))
                sparks.PlayPressImpact(point, 12);
        }

        wasGrounded = grounded;
        fallSpeed = -wheel.attachedRigidbody.linearVelocity.y;
    }

    private void OnCollisionEnter2D(Collision2D collision)
    {
        if (!isActiveAndEnabled || Time.time < nextImpactTime || collision.contactCount == 0
            || collision.rigidbody == null
            || !collision.rigidbody.TryGetComponent<MorningStarCollisionReporter>(out _))
            return;

        ContactPoint2D contact = collision.GetContact(0);
        float speed = Mathf.Abs(Vector2.Dot(collision.relativeVelocity, contact.normal));
        if (speed >= minimumBallImpactSpeed)
            PlayImpact(morningStarImpact, contact.point, speed);
    }

    private void PlayImpact(AudioClip clip, Vector2 point, float speed)
    {
        nextImpactTime = Time.time + 0.12f;
        OneShotAudioUtility.Play2D(impactSource, clip, 0.6f * Proximity(), point);
        if (cameraShake != null && speed >= 6f && Proximity() > 0f)
            cameraShake.Shake(0.10f, 0.045f);
    }

    private void Update()
    {
        if (rollingSource == null || rollingSource.clip == null)
            return;

        float leftSpeed = leftGrounded ? GetWheelSpeed(leftWheel) : 0f;
        float rightSpeed = rightGrounded ? GetWheelSpeed(rightWheel) : 0f;
        float speed = Mathf.Max(leftSpeed, rightSpeed);
        float proximity = Proximity();
        if (seated || Time.timeScale <= 0f || speed < 0.18f || proximity <= 0f)
        {
            if (rollingSource.isPlaying)
                rollingSource.Stop();
            return;
        }

        float strength = Mathf.InverseLerp(0.18f, 4f, speed);
        rollingSource.volume = rollingVolume * proximity * proximity * Mathf.Lerp(0.5f, 1f, strength);
        rollingSource.pitch = Mathf.Lerp(0.85f, 1.15f, strength);
        if (!rollingSource.isPlaying)
            rollingSource.Play();
    }

    private static float GetWheelSpeed(CircleCollider2D wheel)
    {
        Rigidbody2D wheelBody = wheel.attachedRigidbody;
        float angularSpeed = Mathf.Abs(wheelBody.angularVelocity) * Mathf.Deg2Rad * wheel.bounds.extents.x;
        return Mathf.Min(wheelBody.linearVelocity.magnitude, angularSpeed);
    }

    private float Proximity() => player != null
        ? Mathf.Clamp01(1f - Vector2.Distance(player.transform.position, body.position) / 18f)
        : 1f;
}
