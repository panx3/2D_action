using UnityEngine;

/// <summary>接近時と作動時に、遠景を固定して時計台の文字盤を見せる。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(ClockTower))]
public sealed class ClockTowerOverview : MonoBehaviour
{
    [SerializeField] private CameraFollow stageCamera;
    [SerializeField] private SpriteRenderer clockFace;
    [SerializeField] private ParallaxBackgroundLayer[] distantLayers = System.Array.Empty<ParallaxBackgroundLayer>();
    [SerializeField, Tooltip("このXを越えて時計台に近づくと、文字盤にフォーカスする。")]
    private float approachX = 453.1f;
    [SerializeField, Min(0.1f), Tooltip("接近を再検知するため、接近ラインから戻る距離。")]
    private float rearmDistance = 2.2f;
    [SerializeField, Min(0.1f)] private float focusDuration = 1.12f;
    [SerializeField, Min(0.1f)] private float returnDuration = 0.9f;

    private enum Shot { None, Approach, Activation }
    private Shot shot;
    private ClockTower tower;
    private Camera lens;
    private Player actor;
    private PlayerHealth health;
    private bool approachArmed = true;
    private bool activationShown;
    private bool returning;
    private float blend;
    private float holdElapsed;
    private float furthestApproachX;
    private Vector3 startPosition;
    private Vector3 overviewCenter;
    private float startSize;
    private float overviewSize;

    private void Awake()
    {
        tower = GetComponent<ClockTower>();
        if (stageCamera == null || clockFace == null || !stageCamera.TryGetComponent(out lens))
        {
            Debug.LogError("ClockTowerOverview: assign the camera and clock face renderer.", this);
            enabled = false;
        }
    }

    private void OnDisable() => EndShot();

    private void Update()
    {
        Player player = stageCamera.FollowPlayer;
        if (player != null && player.transform.position.x <= approachX - rearmDistance)
            approachArmed = true;

        if (shot != Shot.None)
        {
            UpdateShot(Time.deltaTime);
            return;
        }
        if (Time.deltaTime <= 0f || !stageCamera.isActiveAndEnabled || !lens.orthographic) return;

        if (player == null || !player.InputEnabled || player.IsGoalInputBlocked || player.IsGimmickInputBlocked) return;
        Vector2 position = player.transform.position;
        switch (tower.State)
        {
            case ClockTower.ClockState.Idle or ClockTower.ClockState.Completed when approachArmed:
                if (position.x >= approachX && position.x < transform.position.x - 6f &&
                    Mathf.Abs(position.y - transform.position.y) <= 4f && player.IsGrounded && BeginShot(Shot.Approach, player))
                    approachArmed = false;
                break;
            case ClockTower.ClockState.Activating or ClockTower.ClockState.Rotating when !activationShown:
                if (Mathf.Abs(position.x - transform.position.x) <= 19f)
                    activationShown = BeginShot(Shot.Activation, player);
                break;
        }
    }

    private bool BeginShot(Shot next, Player player)
    {
        if (!stageCamera.BeginEventControl(this)) return false;

        shot = next;
        actor = player;
        health = player.GetComponent<PlayerHealth>();
        startPosition = stageCamera.transform.position;
        startSize = lens.orthographicSize;
        furthestApproachX = player.transform.position.x;
        returning = false;
        blend = holdElapsed = 0f;

        Bounds frame = clockFace.bounds;
        float aspect = Mathf.Max(0.1f, lens.aspect);
        float faceAndPlayerWidth = frame.max.x - player.transform.position.x + 1.5f;
        overviewSize = Mathf.Max(startSize, (frame.extents.x + 0.65f) / aspect, (frame.extents.y + 0.65f) / 0.84f);
        overviewSize = Mathf.Max(overviewSize, Mathf.Min(startSize * 1.055f, faceAndPlayerWidth * 0.5f / aspect));

        // Use the nearest camera center that keeps the dial inside the frame, with room for the HUD.
        float horizontalSlack = Mathf.Max(0f, overviewSize * aspect - frame.extents.x - 0.55f);
        float lowestCenter = frame.max.y + 0.4f - overviewSize * 0.74f;
        float highestCenter = frame.min.y - 0.4f + overviewSize * 0.94f;
        overviewCenter = stageCamera.ClampToBounds(new Vector3(
            Mathf.Clamp(startPosition.x, frame.center.x - horizontalSlack, frame.center.x + horizontalSlack),
            Mathf.Clamp(startPosition.y, lowestCenter, highestCenter), startPosition.z));

        foreach (ParallaxBackgroundLayer layer in distantLayers)
            if (layer != null) layer.PinScreenComposition(lens);
        return true;
    }

    private void UpdateShot(float dt)
    {
        if (!stageCamera.IsEventControlledBy(this) || actor == null || actor.IsGoalInputBlocked ||
            (health != null && (health.IsDead || health.IsRespawning)))
        {
            EndShot();
            return;
        }
        if (dt <= 0f) return;

        Vector2 position = actor.transform.position;
        furthestApproachX = Mathf.Max(furthestApproachX, position.x);
        if (actor.IsGimmickInputBlocked || Mathf.Abs(position.x - transform.position.x) > 24f ||
            (shot == Shot.Approach && (furthestApproachX - position.x > 0.65f ||
                tower.State is not (ClockTower.ClockState.Idle or ClockTower.ClockState.Completed))))
            returning = true;

        if (!returning && blend >= 1f && (shot == Shot.Approach || tower.State == ClockTower.ClockState.Completed))
        {
            holdElapsed += dt;
            returning = holdElapsed >= (shot == Shot.Approach ? 0.65f : 0.34f);
        }

        blend = Mathf.MoveTowards(blend, returning ? 0f : 1f, dt / (returning ? returnDuration : focusDuration));
        float eased = Mathf.SmoothStep(0f, 1f, blend);
        stageCamera.SetEventFraming(this, Vector3.Lerp(startPosition, overviewCenter, eased),
            Mathf.Lerp(startSize, overviewSize, eased));
        if (returning && blend <= 0f) EndShot();
    }

    private void EndShot()
    {
        if (shot == Shot.None) return;
        shot = Shot.None;
        foreach (ParallaxBackgroundLayer layer in distantLayers)
            if (layer != null) layer.UnpinScreenComposition();
        if (stageCamera != null) stageCamera.EndEventControl(this);
    }
}
