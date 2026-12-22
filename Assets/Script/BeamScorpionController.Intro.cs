using UnityEngine;

public sealed partial class BeamScorpionController
{
    private BeamScorpionBurstVfx introCharge, introMuzzle;
    private BeamScorpionBeamVfx introBeam;
    private BeamScorpionBurstVfx introClaw;
    private readonly BeamScorpionBeamVfx[] introTrails = new BeamScorpionBeamVfx[5];
    private int nextTrail;

    internal void RaiseIntroClaw(float facingX, float duration)
    {
        direction = facingX < transform.position.x ? -1 : 1;
        PlayIntroPose(ActionState.ClawWindup, ClawWindupClipLength / duration);
        EnemySfx.Play("ClawOpen", ClawPivot(direction), 0.2f);
    }

    internal void SweepIntroClaw(float duration)
    {
        // 名乗りでは戦闘用の接触判定を走らせない。
        PlayIntroPose(ActionState.ClawSwing, ClawSwingClipLength / duration);
        Vector2 pivot = ClawPivot(direction);
        EnemySfx.Play("ClawSweep", pivot, 0.21f);
        if (muzzleVfxPrefab == null) return;
        introClaw = Instantiate(muzzleVfxPrefab, pivot, Quaternion.identity, transform);
        introClaw.PlayClawArc(ClawColor, direction, clawReach * 1.25f,
            ClawSwingTime * duration / ClawSwingClipLength, ClawLowAngle, ClawHighAngle);
    }

    internal void PlayIntroCharge(float facingX, float duration)
    {
        direction = facingX < transform.position.x ? -1 : 1;
        PlayIntroPose(ActionState.Windup, Mathf.Max(0.1f, windupTime) / duration);
        EnemySfx.Play("BeamCharge", Origin, 0.17f, duration: duration);
        introCharge = SpawnBurst(chargeVfxPrefab, Origin, Vector2.right * direction, duration, IntroColor, 1.7f);
    }

    internal void FireIntroBeam(float duration)
    {
        if (introCharge != null) Destroy(introCharge.gameObject);
        PlayIntroPose(ActionState.Firing, Mathf.Max(0.02f, beamDuration) / duration);
        nextTrail = 0;
        introMuzzle = SpawnBurst(muzzleVfxPrefab, Origin, IntroAim(0f), tint: IntroColor, strength: 2f);
        if (beamVfxPrefab != null)
        {
            introBeam = Instantiate(beamVfxPrefab, transform);
            UpdateIntroVisuals();
        }
        OneShotAudioUtility.Play2D(audioSource, beamFireSE, beamSEVolume, Origin);
    }

    private Vector2 IntroAim(float progress)
    {
        float sweep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.08f, 0.78f, progress));
        float angle = Mathf.Lerp(46f, 9f, sweep) * Mathf.Deg2Rad;
        return new Vector2(direction * Mathf.Cos(angle), Mathf.Sin(angle));
    }

    internal void UpdateIntroVisuals(float progress = 0f)
    {
        UpdateOrigin();
        if (introCharge != null) introCharge.transform.position = Origin;
        if (introMuzzle != null) introMuzzle.transform.position = Origin;
        if (introBeam != null)
        {
            EnemySfx.Loop(this, "BeamTone", Origin, 0.064f);
            float width = Mathf.Lerp(2.65f, 1.65f, Mathf.Clamp01(progress * 3f));
            introBeam.SetBeam(Origin, Origin + IntroAim(progress) * beamLength, beamThickness * width, IntroColor);
            // 砲身の角度ごとに残光を置き、フレームレートで本数が変わらないようにする。
            while (afterglowVfxPrefab != null && nextTrail < introTrails.Length)
            {
                float sample = 0.2f + nextTrail * 0.11f;
                if (progress < sample) break;
                var trail = Instantiate(afterglowVfxPrefab, transform);
                introTrails[nextTrail++] = trail;
                trail.SetBeam(Origin, Origin + IntroAim(sample) * beamLength, beamThickness * 0.78f, beamColor);
                trail.FadeOut(0.19f);
            }
        }
    }

    internal void ResolveIntroShot(float duration)
    {
        if (introBeam != null) introBeam.FadeOut(0.32f);
        PlayIntroPose(ActionState.Recovery, Mathf.Max(0.1f, attackCooldown) / duration);
    }

    internal void ClearIntroVisuals(bool interrupted)
    {
        if (introClaw != null) Destroy(introClaw.gameObject);
        foreach (var trail in introTrails)
            if (trail != null) Destroy(trail.gameObject);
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
