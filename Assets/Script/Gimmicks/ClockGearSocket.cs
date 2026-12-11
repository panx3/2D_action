using UnityEngine;

/// <summary>Receives the clock's loose gear and couples it to the spinning motor.</summary>
[DisallowMultipleComponent]
public sealed class ClockGearSocket : MonoBehaviour
{
    [SerializeField] private ClockTower tower;
    [SerializeField] private Rigidbody2D gear;
    [SerializeField] private CircleCollider2D gearCollider;
    [SerializeField] private SpriteRenderer gearSprite;
    [SerializeField] private BoxCollider2D leftRim;
    [SerializeField] private Collider2D rightRim;
    [SerializeField] private BoxCollider2D pocketFloor;
    [SerializeField] private Transform axle;
    [SerializeField] private Transform motor;
    [SerializeField] private SpriteRenderer engagedLamp;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip seatSound;

    [SerializeField, Min(0.01f)] private float captureDepth = 0.2f;
    [SerializeField, Min(0.01f)] private float seatingDuration = 0.25f;
    [SerializeField, Min(0.1f)] private float maxRollSpeed = 4.5f;
    [SerializeField, Min(0f)] private float motorSpeed = 68f;
    [SerializeField] private LayerMask respawnBlockers;
    [SerializeField, Tooltip("中ボスの撃破で落とすまで歯車を隠す。")]
    private bool waitForGearDrop;

    private const float ToothAngle = 360f / 14f;
    private enum GearState { Rolling, WaitingToReturn, Seating, Engaged, AwaitingDrop }
    private GearState state;
    private Player player;
    private Vector3 spawnPosition, seatingStart;
    private float spawnAngle, seatingStartAngle, motorAngle, meshPhase, seatingTime, radius;
    private ContactFilter2D returnFilter;
    private readonly Collider2D[] returnHits = new Collider2D[1];

    internal bool IsAtOpening(Vector2 feet, float margin = 0f)
    {
        Bounds floor = pocketFloor.bounds;
        float lip = Mathf.Min(leftRim.bounds.max.y, rightRim.bounds.max.y);
        return feet.x >= floor.min.x - margin && feet.x <= floor.max.x + margin &&
            feet.y >= floor.min.y - margin && feet.y <= lip + 0.25f + margin;
    }

    private void Awake()
    {
        if (tower == null || gear == null || gearCollider == null || gearSprite == null ||
            leftRim == null || rightRim == null || pocketFloor == null || axle == null || motor == null)
        {
            Debug.LogError("ClockGearSocket: assign the clock, gear, pocket colliders, axle and motor.", this);
            enabled = false;
            return;
        }

        spawnPosition = gear.transform.position;
        spawnAngle = gear.rotation;
        motorAngle = motor.localEulerAngles.z;
        radius = gearCollider.radius * Mathf.Abs(gearCollider.transform.lossyScale.x);
        returnFilter = new ContactFilter2D { useTriggers = false };
        returnFilter.SetLayerMask(respawnBlockers);
        if (engagedLamp != null) engagedLamp.enabled = false;
        if (waitForGearDrop)
        {
            state = GearState.AwaitingDrop;
            gear.simulated = false;
            gearSprite.enabled = false;
        }
    }

    internal void DropGear(Vector2 burstOrigin, Vector2 impactDirection)
    {
        if (state != GearState.AwaitingDrop) return;

        // Keep the burst on the loading route and send the gear away from the pocket when close to its rim.
        float rightmostDrop = Mathf.Max(spawnPosition.x, leftRim.bounds.min.x - radius - 0.1f);
        Vector3 dropPosition = spawnPosition;
        dropPosition.x = Mathf.Clamp(burstOrigin.x, spawnPosition.x, rightmostDrop);
        dropPosition.y = Mathf.Max(burstOrigin.y, spawnPosition.y);
        float direction = impactDirection.x < 0f || rightmostDrop - dropPosition.x < radius ? -1f : 1f;
        PlaceRollingGear(dropPosition);
        gear.linearVelocity = new Vector2(direction * 2.8f, 5.6f);
        gear.angularVelocity = -direction * 160f;
    }

    private void FixedUpdate()
    {
        if (state == GearState.WaitingToReturn)
        {
            TryReturnGear();
            return;
        }
        if (state != GearState.Rolling) return;

        Vector2 center = gear.position;
        Bounds left = leftRim.bounds;
        Bounds right = rightRim.bounds;
        Bounds floor = pocketFloor.bounds;
        if (center.y < floor.min.y - 2f || center.x < spawnPosition.x - 3.6f ||
            center.x > right.min.x + radius + 0.2f)
        {
            state = GearState.WaitingToReturn;
            gear.simulated = false;
            gearSprite.enabled = false;
            TryReturnGear();
            return;
        }

        Vector2 velocity = gear.linearVelocity;
        float rollSpeed = Mathf.Clamp(velocity.x, -maxRollSpeed, maxRollSpeed);
        if (rollSpeed != velocity.x)
            gear.linearVelocity = new Vector2(rollSpeed, velocity.y);

        // Use the same surfaces that support the player and guide the rolling gear.
        float tolerance = 2f * Physics2D.defaultContactOffset;
        float lip = Mathf.Min(left.max.y, right.max.y);
        float gearBottom = center.y - radius;
        bool betweenRims = center.x - radius >= left.max.x - tolerance &&
                           center.x + radius <= right.min.x + tolerance;
        if (tower.isActiveAndEnabled && tower.State == ClockTower.ClockState.Idle && betweenRims &&
            gearBottom <= lip - captureDepth && gearBottom >= floor.max.y - tolerance && velocity.y <= 0f)
            BeginSeating();
    }

    private void BeginSeating()
    {
        state = GearState.Seating;
        seatingStart = new Vector3(gear.position.x, gear.position.y, gear.transform.position.z);
        seatingStartAngle = gear.rotation;
        // Align the gap with the opposing tooth along the line between the axles.
        Vector2 centerLine = axle.position - motor.position;
        float contactAngle = Mathf.Atan2(centerLine.y, centerLine.x) * Mathf.Rad2Deg;
        float motorHeading = motor.eulerAngles.z;
        float difference = 2f * contactAngle + ToothAngle * 0.5f - motorHeading - seatingStartAngle;
        float correction = Mathf.Repeat(difference + ToothAngle * 0.5f, ToothAngle) - ToothAngle * 0.5f;
        meshPhase = seatingStartAngle + correction + motorHeading;
        gear.linearVelocity = Vector2.zero;
        gear.angularVelocity = 0f;
        gear.simulated = false;
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt <= 0f || tower.State == ClockTower.ClockState.Completed) return;

        motorAngle = Mathf.Repeat(motorAngle - motorSpeed * dt, 360f);
        motor.localRotation = Quaternion.Euler(0f, 0f, motorAngle);
        if (state == GearState.Engaged)
        {
            gear.transform.rotation = Quaternion.Euler(0f, 0f, meshPhase - motor.eulerAngles.z);
            return;
        }
        if (state != GearState.Seating) return;

        seatingTime += dt;
        float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(seatingTime / seatingDuration));
        gear.transform.SetPositionAndRotation(Vector3.Lerp(seatingStart, axle.position, t),
            Quaternion.Euler(0f, 0f, Mathf.LerpAngle(seatingStartAngle, meshPhase - motor.eulerAngles.z, t)));

        if (seatingTime < seatingDuration || !tower.isActiveAndEnabled) return;
        if (!tower.TryActivate(FindPlayer())) return;

        state = GearState.Engaged;
        if (engagedLamp != null) engagedLamp.enabled = true;
        if (audioSource != null && seatSound != null) audioSource.PlayOneShot(seatSound, 0.65f);
    }

    private Player FindPlayer()
    {
        if (player != null && player.isActiveAndEnabled) return player;
        foreach (GameObject root in gameObject.scene.GetRootGameObjects())
        {
            player = root.GetComponentInChildren<Player>();
            if (player != null && player.isActiveAndEnabled) return player;
        }
        return null;
    }

    private void TryReturnGear()
    {
        if (Physics2D.OverlapCircle(spawnPosition, radius, returnFilter, returnHits) > 0) return;

        PlaceRollingGear(spawnPosition);
    }

    private void PlaceRollingGear(Vector3 position)
    {
        gear.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, 0f, spawnAngle));
        gear.position = position;
        gear.rotation = spawnAngle;
        gear.simulated = true;
        gear.linearVelocity = Vector2.zero;
        gear.angularVelocity = 0f;
        gear.WakeUp();
        gearSprite.enabled = true;
        state = GearState.Rolling;
    }
}
