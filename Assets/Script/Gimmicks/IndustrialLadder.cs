using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class IndustrialLadder : MonoBehaviour
{
    public enum PlatformSide { Right, Left }

    [SerializeField, Min(2), Tooltip("段数。下の床面を原点、上の床面を段数×1 Unity単位に合わせます。")]
    private int rungCount = 8;
    [SerializeField, Tooltip("はしごをつかめる範囲を横に広げる向き。")]
    private PlatformSide platformSide = PlatformSide.Right;
    [SerializeField, Tooltip("上り切ったときに真下に着地する一方通行の足場。")]
    private OneWayPlatform landingPlatform;
    [SerializeField] private SpriteRenderer railAndRungs;
    [SerializeField] private SpriteRenderer topFittings;

    public const float RungSpacing = 1f;
    private const float SideReach = 1.85f;
    private const float OppositeReach = 0.9f;
    private const float HandrailHeight = 3f;
    private BoxCollider2D climbTrigger;

    public float CenterX => transform.position.x;
    public float BottomY => transform.position.y;
    public float TopY => landingPlatform != null
        ? landingPlatform.SurfaceY
        : BottomY + Mathf.Max(2, rungCount) * RungSpacing;
    internal bool HasLandingPlatform => landingPlatform != null;

    private void Awake() => RefreshGeometry();

    internal bool Contains(Collider2D body) => isActiveAndEnabled && climbTrigger != null
        && climbTrigger.enabled && climbTrigger.bounds.Intersects(body.bounds);

    public void RefreshGeometry()
    {
        float height = Mathf.Max(2, rungCount) * RungSpacing;
        climbTrigger = GetComponent<BoxCollider2D>();
        climbTrigger.isTrigger = true;
        climbTrigger.size = new Vector2(SideReach + OppositeReach, height + HandrailHeight);
        float side = platformSide == PlatformSide.Left ? -1f : 1f;
        climbTrigger.offset = new Vector2((SideReach - OppositeReach) * 0.5f * side,
            climbTrigger.size.y * 0.5f);

        if (railAndRungs != null && railAndRungs.sprite != null)
        {
            railAndRungs.size = new Vector2(railAndRungs.sprite.bounds.size.x, height + HandrailHeight);
            railAndRungs.transform.localPosition = Vector2.up * railAndRungs.size.y * 0.5f;
        }
        if (topFittings != null)
            topFittings.transform.localPosition = Vector2.up * (height + HandrailHeight);
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent(out Player player))
            player.NotifyLadderOverlap(this, other, true);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.attachedRigidbody != null && other.attachedRigidbody.TryGetComponent(out Player player))
            player.NotifyLadderOverlap(this, other, false);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.9f, 0.72f, 0.26f);
        var top = new Vector3(CenterX, TopY, transform.position.z);
        Gizmos.DrawLine(top + Vector3.left * OppositeReach, top + Vector3.right * OppositeReach);
    }
}
