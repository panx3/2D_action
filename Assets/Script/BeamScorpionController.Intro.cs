using UnityEngine;

public sealed partial class BeamScorpionController
{
    private BeamScorpionBurstVfx introCharge, introMuzzle;
    private BeamScorpionBeamVfx introBeam;
    private Vector2 introBeamDirection;

    internal void PlayIntroCharge(float facingX, float duration)
    {
        direction = facingX < transform.position.x ? -1 : 1;
        PlayIntroPose(ActionState.Windup, Mathf.Max(0.1f, windupTime) / duration);
        introCharge = SpawnBurst(chargeVfxPrefab, Origin, Vector2.right * direction, duration, IntroColor, 1.7f);
    }

    internal void FireIntroBeam(float duration)
    {
        if (introCharge != null) Destroy(introCharge.gameObject);
        PlayIntroPose(ActionState.Firing, Mathf.Max(0.02f, beamDuration) / duration);
        introBeamDirection = new Vector2(direction, 0.28f).normalized;
        introMuzzle = SpawnBurst(muzzleVfxPrefab, Origin, introBeamDirection, tint: IntroColor, strength: 1.7f);
        if (beamVfxPrefab != null)
        {
            introBeam = Instantiate(beamVfxPrefab, transform);
            UpdateIntroVisuals();
        }
        OneShotAudioUtility.Play2D(audioSource, beamFireSE, beamSEVolume, Origin);
    }

    internal void UpdateIntroVisuals()
    {
        UpdateOrigin();
        if (introCharge != null) introCharge.transform.position = Origin;
        if (introMuzzle != null) introMuzzle.transform.position = Origin;
        if (introBeam != null)
            introBeam.SetBeam(Origin, Origin + introBeamDirection * beamLength, beamThickness * 1.65f, IntroColor);
    }

    internal void ResolveIntroShot(float duration)
    {
        if (introBeam != null) introBeam.FadeOut(0.32f);
        PlayIntroPose(ActionState.Recovery, Mathf.Max(0.1f, attackCooldown) / duration);
    }

    internal void ClearIntroVisuals(bool interrupted)
    {
        if (introCharge != null) Destroy(introCharge.gameObject);
        if (introMuzzle != null) Destroy(introMuzzle.gameObject);
        if (introBeam != null) Destroy(introBeam.gameObject);
        if (interrupted && audioSource != null) audioSource.Stop();
        PlayIntroPose(ActionState.Patrol, 0f);
    }

    private Color IntroColor => Color.Lerp(beamColor, new Color(1f, 0.62f, 0.16f), 0.56f);

    private void PlayIntroPose(ActionState pose, float speed)
    {
        if (visualRenderer != null) visualRenderer.flipX = direction > 0;
        if (visualAnimator != null && visualAnimator.runtimeAnimatorController != null)
        {
            visualAnimator.speed = speed;
            visualAnimator.Play(pose.ToString(), 0, 0f);
            visualAnimator.Update(0f);
        }
        UpdateOrigin();
    }
}
