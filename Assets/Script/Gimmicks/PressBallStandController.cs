using UnityEngine;

/// <summary>上から降りてくる鉄球の位置を補助し、台座上の実接触を表示する。</summary>
[DisallowMultipleComponent]
public sealed class PressBallStandController : MonoBehaviour
{
    [SerializeField] private BoxCollider2D supportSurface;
    [SerializeField] private SpriteRenderer stoneLights;
    [SerializeField] private SpriteRenderer stoneGlow;
    [SerializeField] private MorningStarLauncher launcher;
    [SerializeField, Min(0.01f)] private float surfaceTolerance = 0.12f;
    [SerializeField, Min(0.01f), Tooltip("台座上面から鉄球の底までの吸い寄せ範囲（高さ）。")]
    private float placementHeight = 1.55f;
    [SerializeField, Min(0.01f), Tooltip("台座の端から外側へ吸い寄せが届く距離。")]
    private float placementSideReach = 1f;
    [SerializeField, Min(0f), Tooltip("鉄球を台座中央へ寄せる最大加速度。0で無効。")]
    private float placementAcceleration = 20f;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip placedSound;
    [SerializeField] private Color emptyColor = new Color(1f, 0.12f, 0.08f, 1f);
    [SerializeField] private Color occupiedColor = new Color(0.45f, 1f, 1f, 1f);
    private readonly ContactPoint2D[] contacts = new ContactPoint2D[16];
    private Collider2D ballCollider;
    public bool IsOccupied { get; private set; }
    public float FloorY => transform.position.y;
    public BoxCollider2D SupportSurface => supportSurface;
    public Color StoneColor => stoneLights != null ? stoneLights.color : Color.clear;

    private void Awake()
    {
        if (launcher == null) launcher = FindAnyObjectByType<MorningStarLauncher>();
        if (launcher != null && launcher.BallBody != null)
            foreach (var c in launcher.BallBody.GetComponentsInChildren<Collider2D>())
                if (!c.isTrigger) { ballCollider = c; break; }
    }

    public bool TryGetSupport(out Bounds ballBounds)
    {
        ballBounds = default;
        if (!CanUseBall) return false;
        ballBounds = ballCollider.bounds;
        Bounds surface = supportSurface.bounds;
        if (ballBounds.center.y <= surface.max.y || !supportSurface.IsTouching(ballCollider)) return false;
        int count = supportSurface.GetContacts(contacts);
        for (int i = 0; i < count; i++)
        {
            var contact = contacts[i];
            if ((contact.collider == ballCollider || contact.otherCollider == ballCollider) &&
                Mathf.Abs(contact.normal.y) >= 0.5f && contact.point.y >= surface.max.y - surfaceTolerance)
                return true;
        }
        return false;
    }

    private bool CanUseBall => isActiveAndEnabled && supportSurface != null && supportSurface.enabled
        && supportSurface.gameObject.activeInHierarchy && launcher != null && launcher.isActiveAndEnabled
        && ballCollider != null && ballCollider.enabled && ballCollider.gameObject.activeInHierarchy
        && launcher.BallBody != null && launcher.BallBody.simulated;

    private void FixedUpdate()
    {
        if (placementAcceleration <= 0f || !CanUseBall || launcher.IsEnemyMagnetPulling
            || launcher.IsElectricHeld || launcher.IsElectricStunned) return;

        var state = launcher.State;
        if (state != MorningStarLauncher.MorningStarState.Dragging
            && state != MorningStarLauncher.MorningStarState.Dropping
            && state != MorningStarLauncher.MorningStarState.Thrown) return;

        Rigidbody2D ball = launcher.BallBody;
        Vector2 velocity = ball.linearVelocity;
        if (ball.bodyType != RigidbodyType2D.Dynamic || velocity.y > 0.25f || Mathf.Abs(velocity.x) >= 7f) return;

        Bounds surface = supportSurface.bounds;
        Bounds bounds = ballCollider.bounds;
        float height = bounds.min.y - surface.max.y;
        // 下面や側面から鉄球を引き上げず、上面に着地できる高さだけを補助する。
        if (height < -Physics2D.defaultContactOffset || height >= placementHeight) return;

        float dx = surface.center.x - bounds.center.x;
        float sideWeight = 1f - Mathf.InverseLerp(surface.extents.x, surface.extents.x + placementSideReach, Mathf.Abs(dx));
        float heightWeight = 1f - Mathf.Clamp01(height / placementHeight);
        // 接地するまでは中心へ導き、接地後は横滑りを強めに抑える。
        bool seated = height <= surfaceTolerance && TryGetSupport(out _);
        float steering = Mathf.Clamp(dx * (seated ? 3f : 1.65f) - velocity.x * (seated ? 1.1f : 0.62f), -1f, 1f);
        float acceleration = placementAcceleration * steering * sideWeight * heightWeight;
        if (Mathf.Abs(acceleration) > 0.05f)
            ball.AddForce(Vector2.right * (ball.mass * acceleration));
    }

    private void Update()
    {
        bool occupied = TryGetSupport(out _);
        if (occupied && !IsOccupied && audioSource != null && placedSound != null)
            audioSource.PlayOneShot(placedSound, 0.3f);
        IsOccupied = occupied;
        ApplyFeedback();
    }

    private void ApplyFeedback()
    {
        Color color = IsOccupied ? occupiedColor : emptyColor;
        if (stoneLights != null) stoneLights.color = color;
        if (stoneGlow != null) { color.a = IsOccupied ? 0.8f : 0.35f; stoneGlow.color = color; }
    }
    private void OnDisable() { IsOccupied = false; ApplyFeedback(); }
    private void OnDrawGizmosSelected()
    {
        if (supportSurface == null) return;
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(supportSurface.bounds.center, supportSurface.bounds.size);
    }
}
