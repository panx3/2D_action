using UnityEngine;

/// <summary>ステージ1のサソリを、接近時のカメラ演出から通常戦闘へつなぐ。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(BeamScorpionController), typeof(EnemyHealth))]
[DefaultExecutionOrder(50)]
public sealed class BeamScorpionEncounter : MonoBehaviour
{
    [SerializeField] private Player player;
    [SerializeField] private CameraFollow stageCamera;
    [SerializeField] private GimmickRespawnController respawn;
    [SerializeField] private Sprite titleSprite;
    [SerializeField] private ParallaxBackgroundLayer[] distantLayers;
    [SerializeField, Min(1f)] private float approachDistance = 6.8f;
    [SerializeField, Min(0.1f)] private float focusDuration = 0.9f;
    [SerializeField, Min(0.1f)] private float chargeDuration = 1.35f;
    [SerializeField, Min(0.1f)] private float fireDuration = 0.72f;
    [SerializeField, Min(0.1f)] private float holdDuration = 0.95f;
    [SerializeField, Min(0.1f)] private float returnDuration = 0.75f;

    private enum Phase { Waiting, Framing, Charging, Firing, Holding, Returning, Fighting }
    private Phase phase;
    private BeamScorpionController scorpion;
    private EnemyHealth health;
    private PlayerHealth playerHealth;
    private Rigidbody2D playerBody;
    private Camera lens;
    private BossIntroOverlay overlay;
    private GameBgmController bgm;
    private Vector3 cameraStart, cameraFocus;
    private float elapsed, titleElapsed;
    private bool armed = true;
    private bool inPresentation;
    private const float ClawCue = 0.48f;

    private void Awake()
    {
        if (player == null || stageCamera == null || titleSprite == null ||
            !stageCamera.TryGetComponent(out lens))
        {
            Debug.LogError("BeamScorpionEncounter: assign the player, camera and boss title.", this);
            enabled = false;
            return;
        }

        scorpion = GetComponent<BeamScorpionController>();
        health = GetComponent<EnemyHealth>();
        playerHealth = player.GetComponent<PlayerHealth>();
        playerBody = player.GetComponent<Rigidbody2D>();
        scorpion.enabled = false;
        health.enabled = false;
    }

    private void OnEnable()
    {
        if (respawn != null) respawn.Respawned += CancelPresentation;
    }

    private void OnDisable()
    {
        if (respawn != null) respawn.Respawned -= CancelPresentation;
        CancelPresentation();
    }

    private bool PlayerAvailable => player != null && player.isActiveAndEnabled && player.InputEnabled &&
        !player.IsGoalInputBlocked && (playerHealth == null || (!playerHealth.IsDead && !playerHealth.IsRespawning));

    private void LateUpdate()
    {
        if (phase == Phase.Fighting) return;
        if (phase == Phase.Waiting)
        {
            Vector2 offset = player.transform.position - transform.position;
            bool near = Mathf.Abs(offset.x) <= approachDistance && Mathf.Abs(offset.y) <= 2.4f;
            if (!near) armed = true;
            if (near && armed && PlayerAvailable && player.IsGrounded && !player.IsGimmickInputBlocked)
                BeginPresentation();
            return;
        }

        if (!PlayerAvailable || !player.IsGimmickInputBlocked || !stageCamera.IsEventControlledBy(this))
        {
            CancelPresentation();
            return;
        }

        float dt = Time.deltaTime;
        elapsed += dt;
        if (titleElapsed >= 0f) titleElapsed += dt;
        switch (phase)
        {
            case Phase.Framing:
                stageCamera.SetEventPosition(this, Vector3.Lerp(cameraStart, cameraFocus, Ease(elapsed, focusDuration)));
                float cue = focusDuration * ClawCue;
                if (elapsed - dt < cue && elapsed >= cue)
                    scorpion.SweepIntroClaw(focusDuration - cue);
                if (elapsed >= focusDuration)
                {
                    scorpion.PlayIntroCharge(player.transform.position.x, chargeDuration);
                    Advance(Phase.Charging);
                }
                break;
            case Phase.Charging:
                scorpion.UpdateIntroVisuals();
                if (elapsed >= chargeDuration)
                {
                    scorpion.FireIntroBeam(fireDuration);
                    titleElapsed = 0f;
                    Advance(Phase.Firing);
                    ApplyRecoil();
                }
                break;
            case Phase.Firing:
                ApplyRecoil();
                scorpion.UpdateIntroVisuals(elapsed / fireDuration);
                if (elapsed >= fireDuration)
                {
                    scorpion.ResolveIntroShot(holdDuration);
                    Advance(Phase.Holding);
                }
                break;
            case Phase.Holding:
                if (elapsed >= holdDuration) Advance(Phase.Returning);
                break;
            case Phase.Returning:
                stageCamera.SetEventPosition(this, Vector3.Lerp(cameraFocus, cameraStart, Ease(elapsed, returnDuration)));
                if (elapsed >= returnDuration)
                {
                    FinishPresentation(interrupted: false);
                    health.enabled = true;
                    scorpion.enabled = true;
                    Advance(Phase.Fighting);
                    return;
                }
                break;
        }
        UpdateOverlay();
    }

    private void BeginPresentation()
    {
        if (!stageCamera.BeginEventControl(this)) return;
        inPresentation = true;
        cameraStart = stageCamera.transform.position;
        float x = Mathf.Clamp((transform.position.x - cameraStart.x) * 0.75f, -2.55f, 2.55f);
        float y = Mathf.Clamp(transform.position.y + 2.4f - cameraStart.y, -0.35f, 0.35f);
        cameraFocus = stageCamera.ClampToBounds(cameraStart + new Vector3(x, y, 0f));
        foreach (var layer in distantLayers)
            if (layer != null) layer.PinScreenComposition(lens);

        player.SetGimmickInputBlocked(true);
        if (playerBody != null) playerBody.linearVelocityX = 0f;
        scorpion.RaiseIntroClaw(player.transform.position.x, focusDuration * ClawCue);
        overlay ??= new BossIntroOverlay(transform, titleSprite, "Scorpion cinematic overlay", "Beam Scorpion nameplate");
        overlay.Root.SetActive(true);
        titleElapsed = -1f;
        bgm = GameBgmController.Instance;
        if (bgm != null) bgm.BeginPresentationDuck(this);
        Advance(Phase.Framing);
        UpdateOverlay();
    }

    private void ApplyRecoil()
    {
        float t = Mathf.Clamp01(elapsed / Mathf.Min(0.32f, fireDuration));
        float kick = (1f - t) * (1f - t);
        float side = Mathf.Sign(transform.position.x - player.transform.position.x);
        Vector3 offset = new Vector3(side * 0.19f * Mathf.Cos(t * 12f), 0.09f * Mathf.Cos(t * 21f), 0f);
        stageCamera.SetEventPosition(this, cameraFocus + offset * kick);
    }

    private void UpdateOverlay()
    {
        float opacity = phase == Phase.Framing ? Ease(elapsed, focusDuration) :
            phase == Phase.Returning ? 1f - Ease(elapsed, returnDuration) : 1f;
        float reveal = titleElapsed < 0f ? 0f : Ease(titleElapsed, 0.14f);
        float charge = phase == Phase.Charging ? Ease(elapsed, chargeDuration) : 0f;
        float flash = titleElapsed < 0f ? 0f : 1f - Ease(titleElapsed, 0.13f);
        var shade = new Color(0.065f, 0.035f, 0.009f, (0.31f + charge * 0.17f) * opacity);
        overlay.Shade.color = Color.Lerp(shade, new Color(1f, 0.79f, 0.48f, 0.36f), flash);
        overlay.TopBar.anchorMin = new Vector2(0f, 1f - opacity * 0.105f);
        overlay.BottomBar.anchorMax = new Vector2(1f, opacity * 0.105f);
        overlay.Title.alpha = reveal * opacity;
        float settle = titleElapsed < 0f ? 0f : Ease(titleElapsed - 0.14f, 0.12f);
        overlay.Title.transform.localScale = Vector3.one * (Mathf.Lerp(1.32f, 0.96f, reveal) + 0.04f * settle);
    }

    private void CancelPresentation()
    {
        if (!inPresentation) return;
        FinishPresentation(interrupted: true);
        armed = false;
        Advance(Phase.Waiting);
    }

    private void FinishPresentation(bool interrupted)
    {
        inPresentation = false;
        if (stageCamera != null && stageCamera.IsEventControlledBy(this))
        {
            stageCamera.SetEventPosition(this, cameraStart);
            stageCamera.EndEventControl(this);
        }
        foreach (var layer in distantLayers)
            if (layer != null) layer.UnpinScreenComposition();
        if (player != null) player.SetGimmickInputBlocked(false);
        if (bgm != null) bgm.EndPresentationDuck(this);
        overlay.Root.SetActive(false);
        scorpion.ClearIntroVisuals(interrupted);
    }

    private void Advance(Phase next)
    {
        phase = next;
        elapsed = 0f;
    }

    private static float Ease(float time, float duration) => Mathf.SmoothStep(0f, 1f, time / duration);
}
