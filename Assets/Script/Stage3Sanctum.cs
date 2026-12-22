using UnityEngine;

/// <summary>西城壁の横断面。橋から城を見上げ、門の下で通常の追従に戻す。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(CameraFollow))]
public sealed class Stage3Sanctum : MonoBehaviour
{
    [SerializeField] private SpriteRenderer facade;
    [SerializeField] private Rigidbody2D gate;
    [SerializeField] private AudioClip openClip;
    [SerializeField, Min(1)] private float approachDistance = 34f;
    [SerializeField, Min(1)] private float vistaHalfHeight = 10.8f;
    [SerializeField, Min(1)] private float openingDistance = 11f;
    [SerializeField, Min(0.1f)] private float openingSeconds = 0.85f;

    private static readonly int Opening = Shader.PropertyToID("_Opening");
    private MaterialPropertyBlock properties;
    private CameraFollow follow;
    private Vector2 closed;
    private float progress, travel;
    private bool opening;

    public float VistaHalfHeight => vistaHalfHeight;
    public float EntranceX => closed.x;
    public float Shelter => follow.FollowPlayer == null || gate == null ? 0f :
        Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(closed.x - 1f, closed.x + 5f, follow.FollowPlayer.transform.position.x));

    private void Awake()
    {
        follow = GetComponent<CameraFollow>();
        if (gate == null) return;
        properties = new MaterialPropertyBlock();
        closed = gate.position;
        travel = gate.GetComponent<BoxCollider2D>().size.y;
    }

    public float GetVistaWeight(float playerX)
    {
        if (gate == null) return 0f;
        float distance = closed.x - playerX;
        float approach = Mathf.InverseLerp(approachDistance, approachDistance * 0.45f, distance);
        float enter = Mathf.InverseLerp(-1f, openingDistance, distance);
        return Mathf.SmoothStep(0f, 1f, Mathf.Min(approach, enter));
    }

    public float GetVistaLift(float centerY, float playerY, float halfHeight, float weight)
    {
        float target = Mathf.Min(closed.y + 5.2f, playerY + halfHeight * 0.62f);
        return Mathf.Max(0, target - centerY) * weight;
    }

    private void FixedUpdate()
    {
        if (gate == null || facade == null || progress >= 1f || follow.FollowPlayer == null) return;
        if (!opening)
        {
            if (closed.x - follow.FollowPlayer.transform.position.x > openingDistance) return;
            opening = true;
            OneShotAudioUtility.Play2D(OneShotAudioUtility.FindWorldImpactSource(), openClip, 0.65f, closed);
        }
        progress = Mathf.Min(1f, progress + Time.fixedDeltaTime / openingSeconds);
        float height = Mathf.SmoothStep(0f, travel, progress);
        gate.MovePosition(closed + Vector2.up * height);
        facade.GetPropertyBlock(properties);
        properties.SetFloat(Opening, height / travel);
        facade.SetPropertyBlock(properties);
    }
}
