using UnityEngine;

/// <summary>Pixel art and timing for the broken power cables. The source and receiver own gameplay state.</summary>
[DisallowMultipleComponent]
public sealed class ElectricEquipmentVisuals : MonoBehaviour
{
    [SerializeField] private Transform cableEnd;
    [SerializeField] private Transform receiverFeedRoute;
    [SerializeField] private SpriteRenderer copperGlow;
    [SerializeField] private SpriteRenderer coilGlow;
    [SerializeField] private SpriteRenderer standbyGlow;
    [SerializeField] private SpriteRenderer poweredGlow;
    [SerializeField] private SpriteRenderer[] tubes;
    [SerializeField] private Transform sphere, winding;
    [SerializeField] private Transform firstInsulator, secondInsulator;
    [Header("Discharge")]
    [SerializeField] private Color arcColor = new Color(1f, 0.97f, 0.84f);
    [SerializeField, Min(0f)] private float arcFrequency = 2.8f;
    [SerializeField, Min(0f)] private float arcRange = 0.65f;
    [SerializeField, Min(0f)] private float sphereDischargeRadius = 0.59f;
    [SerializeField, Min(0f)] private float sparkFrequency = 1.65f;
    [SerializeField, Min(0f)] private float sparkSize = 0.34f;
    [Header("Receiver")]
    [SerializeField, Range(0f, 1f)] private float glowStrength = 0.88f;
    [SerializeField, Min(0f)] private float tubeInterval = 0.085f;
    [SerializeField, Min(0.01f)] private float connectionDuration = 0.8f;
    [SerializeField, Min(0f)] private float releaseDuration = 0.18f;

    private bool wasConducting, wasPowered;
    private ElectricArcEffect contactFlash;
    private float strikeAge = 1f, sourceClock;
    private float connectionAge, tubeAge, copperLevel;
    private float releaseAge = float.PositiveInfinity;
    internal Color ArcColor => arcColor;
    internal Transform CoilSphere => sphere;

    // The second broken end answers the first. Leave a clear rest between pairs.
    private static float StandbyAge(float delay) => Mathf.Clamp01(Mathf.Repeat(Time.time - delay, 2.1f) / 0.24f);

    private void DrawContactFlash(Vector2 tip, bool powered, float dt, float intensity)
    {
        bool started = powered && !wasPowered;
        wasPowered = powered;
        if (started)
        {
            if (contactFlash == null) contactFlash = gameObject.AddComponent<ElectricArcEffect>();
            contactFlash.UseFilaments = true;
            contactFlash.Tint = arcColor;
            strikeAge = 0f;
        }
        else
        {
            if (strikeAge >= 1f) return;
            strikeAge = powered ? Mathf.Min(1f, strikeAge + dt / 0.38f) : 1f;
        }
        contactFlash.DrawCircuitStrike(tip, strikeAge, intensity);
    }

    internal void DrawSource(ElectricArcEffect ambient, ElectricArcEffect terminal, Vector2 center,
        SpriteRenderer contact, bool conducting, bool powered, float intensity, float dt)
    {
        AlignCable(center);
        DrawContactFlash(center, powered, dt, intensity);
        float call = !conducting && !powered ? StandbyAge(0f) : 1f;
        ambient.Tint = terminal.Tint = arcColor;
        sourceClock += dt;
        ReadPulse(sourceClock, arcFrequency * (conducting ? 1.3f : 1f), 0.145f, out float arcAge, out int arcSeed);
        ReadPulse(sourceClock + 0.21f, sparkFrequency, 0.155f, out float sparkAge, out int sparkSeed);
        float sphereRadius = sphereDischargeRadius * sphere.TransformVector(Vector3.right).magnitude;
        ambient.DrawCoilDischarge(sphere.position, winding.position, CableDirection, arcAge, arcSeed,
            arcRange * (conducting ? 0.96f : 0.68f), sphereRadius, intensity * (conducting ? 1f : 0.83f), conducting);
        if (contact != null)
        {
            Vector2 target = ElectricArcEffect.ClosestOutlinePoint(contact, center);
            if (powered) terminal.Tint = new Color(0.55f, 1f, 0.85f);
            terminal.DrawConnectionPulse(center, target, 1f, intensity * (conducting ? 1f : 1f - arcAge * arcAge));
        }
        else
        {
            terminal.DrawCableDischarge(center, CableDirection, Mathf.Min(call, sparkAge), sparkSeed,
                sparkSize * (call < 1f ? 1.55f : 1f), intensity);
        }
        float charge = Mathf.Clamp01(intensity);
        float flicker = 1f - arcAge;
        float idleGlow = 0.18f + 0.08f * Mathf.Sin(sourceClock * 6f);
        SetLight(coilGlow, charge * Mathf.Clamp01(idleGlow + 0.64f * flicker + (contact != null ? 0.18f : 0f)));
        SetLight(poweredGlow, powered ? charge * (0.86f + 0.14f * flicker) : 0f);
        SetLight(copperGlow, charge * (conducting ? 0.8f + 0.2f * flicker : Mathf.Max(1f - call, 0.1f + 0.65f * (1f - sparkAge))));
    }

    internal void DrawReceiver(ElectricArcEffect terminal, ElectricArcEffect chain, ElectricArcEffect bridge, ElectricArcEffect insulatorArc,
        MorningStarLauncher launcher, Vector2 tip, bool conducting, bool powered, bool towardBall, float dt, float intensity, float charge)
    {
        AlignCable(tip);
        DrawContactFlash(tip, powered, dt, intensity);
        terminal.Tint = chain.Tint = bridge.Tint = arcColor;
        if (conducting)
        {
            connectionAge = wasConducting ? connectionAge + dt : 0f;
            releaseAge = float.PositiveInfinity;
        }
        else
        {
            releaseAge = wasConducting ? 0f : releaseAge + dt;
        }
        wasConducting = conducting;

        float startProgress = powered ? 1f : Mathf.Max(charge, Mathf.Clamp01(connectionAge / Mathf.Max(0.01f, connectionDuration)));
        bool reachedReceiver = conducting && startProgress >= 0.72f;
        bool standby = !powered && !conducting && releaseAge >= releaseDuration;
        float response = standby ? StandbyAge(0.34f) : 1f;
        // The standby marker is a reflected light on the break and a small pilot lamp.
        // The glass tubes light up as current reaches the unit.
        float standbyPulse = standby ? 0.5f + 0.5f * Mathf.Sin(Time.time * 5f) : 0f;
        SetLight(standbyGlow, standby ? Mathf.Max(1f - response, 0.62f + 0.35f * standbyPulse) : 0f);
        UpdateLights(powered || reachedReceiver, reachedReceiver, standby ? Mathf.Max(1f - response, 0.48f + 0.34f * standbyPulse) : 0f, dt);

        if (powered && conducting && firstInsulator != null && secondInsulator != null)
        {
            ReadPulse(connectionAge, arcFrequency * 0.58f, 0.12f, out float capAge, out int capSeed);
            insulatorArc.Tint = arcColor;
            insulatorArc.DrawInsulatorArc(firstInsulator.position, secondInsulator.position, capAge, capSeed, intensity);
        }
        else
        {
            insulatorArc.Hide();
        }

        const float contactSparkDuration = 0.21f;
        bool connectionBurst = conducting && connectionAge < contactSparkDuration;
        float sparkAge = conducting
            ? Mathf.Clamp01(connectionAge / contactSparkDuration)
            : releaseDuration > 0f ? Mathf.Clamp01(releaseAge / releaseDuration) : 1f;
        float sparkReach = sparkSize * (conducting ? 1.55f : 0.55f);
        if (response < 1f)
        {
            sparkAge = response;
            sparkReach = sparkSize * 1.55f;
        }
        ReadPulse(connectionAge, arcFrequency, 0.21f, out float flowAge, out int seed);
        if (conducting && startProgress >= 1f)
        {
            ReadPulse(connectionAge + 0.29f, sparkFrequency, 0.13f, out sparkAge, out seed);
            sparkReach = sparkSize * 0.72f;
        }
        float cableProgress = reachedReceiver
            ? startProgress < 1f ? Mathf.InverseLerp(0.72f, 1f, startProgress) : flowAge
            : 1f;
        terminal.DrawCableDischarge(tip, CableDirection, sparkAge, seed, sparkReach,
            intensity * (conducting || response < 1f ? 1f : 0.45f), cableProgress, arcRange, receiverFeedRoute, connectionBurst);

        if (!conducting || launcher == null || arcFrequency <= 0f || arcRange <= 0f || intensity <= 0f)
        {
            chain.Hide();
            bridge.Hide();
        }
        else if (!powered || strikeAge < 0.75f)
        {
            float strength = intensity * (powered ? 1f - Mathf.InverseLerp(0.35f, 0.75f, strikeAge) : 1f);
            if (powered) chain.Tint = bridge.Tint = new Color(0.55f, 1f, 0.85f);
            chain.DrawChainPulse(launcher, Mathf.Min(1f, 2f * startProgress), strength, arcRange, towardBall, trace: true);
            Vector2 origin = towardBall ? launcher.BallBody.position : launcher.VisualRopeAnchorWorld;
            bridge.DrawConnectionPulse(origin, tip,
                Mathf.InverseLerp(0.5f, 0.72f, startProgress), strength);
        }
        else
        {
            bridge.Hide();
            chain.DrawChain(launcher, intensity, arcFrequency / 2.8f, arcRange, connectionAge, towardBall);
        }
    }

    internal void ResetLights()
    {
        wasConducting = false;
        wasPowered = false;
        strikeAge = 1f;
        if (contactFlash != null) contactFlash.Hide();
        connectionAge = tubeAge = copperLevel = 0f;
        releaseAge = float.PositiveInfinity;
        SetLight(copperGlow, 0f);
        SetLight(coilGlow, 0f);
        SetLight(standbyGlow, 0f);
        SetLight(poweredGlow, 0f);
        foreach (var tube in tubes) SetLight(tube, 0f);
    }

    private Vector2 CableDirection => transform.TransformVector(Vector3.right).normalized;

    private void AlignCable(Vector2 terminal)
    {
        // Move the whole assembly so the exposed strands stay on the gameplay contact.
        if ((Vector2)cableEnd.position != terminal)
            cableEnd.position = new Vector3(terminal.x, terminal.y, cableEnd.position.z);
    }

    private void UpdateLights(bool live, bool cableLive, float standbyCopper, float dt)
    {
        // Keep already-lit tubes steady while a latched mechanism remains powered.
        tubeAge = live ? tubeAge + dt : tubeAge;
        float fade = live ? 1f : releaseDuration > 0f ? 1f - Mathf.Clamp01(releaseAge / releaseDuration) : 0f;
        for (int i = 0; i < tubes.Length; i++)
        {
            float age = tubeAge - i * tubeInterval;
            float warmup = Mathf.Clamp01(age / 0.16f);
            float ripple = 0.92f + 0.08f * Mathf.Sin(tubeAge * 11f - 1.3f * i);
            float level = Mathf.Clamp01(age / 0.045f) * Mathf.Lerp(1f, ripple, warmup);
            SetLight(tubes[i], fade * level);
        }
        if (!live && fade <= 0f) tubeAge = 0f;

        float fadeStep = releaseDuration > 0f ? dt / releaseDuration : 1f;
        copperLevel = cableLive ? 0.86f + 0.14f * Mathf.Sin(connectionAge * 16f) : Mathf.MoveTowards(copperLevel, 0f, fadeStep);
        SetLight(copperGlow, Mathf.Max(copperLevel, standbyCopper));
    }

    private void SetLight(SpriteRenderer target, float level)
    {
        if (target == null) return;
        target.enabled = level > 0f && glowStrength > 0f;
        target.color = new Color(1f, 1f, 1f, level * glowStrength);
    }

    private static void ReadPulse(float time, float frequency, float duration, out float age, out int seed)
    {
        float cycle = time * frequency;
        seed = Mathf.FloorToInt(cycle);
        age = frequency > 0f ? Mathf.Clamp01((cycle - seed) / Mathf.Min(0.6f, duration * frequency)) : 1f;
    }
}
