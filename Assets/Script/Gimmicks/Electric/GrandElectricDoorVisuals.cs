using System.Collections.Generic;
using UnityEngine;

/// <summary>大型門の表示だけを所有する。通電判定・扉板・通路Colliderは変更しない。</summary>
[DisallowMultipleComponent]
public sealed class GrandElectricDoorVisuals : MonoBehaviour
{
    [SerializeField] private SpriteRenderer frameBack;
    [SerializeField] private SpriteRenderer frameFront;
    [SerializeField] private SpriteRenderer[] powerRenderers;
    [SerializeField] private Transform[] lockBolts;
    [SerializeField] private Vector3[] boltRetractions;
    [SerializeField] private Transform[] motorRotors;
    [SerializeField] private Sprite[] rotorDrumFrames;
    [SerializeField, Min(0f), Tooltip("扉が全閉から全開になる間に、ドラムの溝が通過する回数。")]
    private float rotorCyclesPerOpening = 5f;
    [SerializeField] private SpriteRenderer[] chargeSegments;
    [SerializeField] private Transform vibrationRoot;
    [SerializeField] private ElectricReceiverCable receiver;
    [SerializeField] private Sprite receiverClampSprite;
    [SerializeField] private Material receiverClampMaterial;
    [SerializeField] private Vector3 powerInlet = new Vector3(-4f, 0.7f, 0f);
    [SerializeField] private Material wireMaterial;
    [SerializeField] private AudioSource mechanismAudio;
    [SerializeField] private AudioClip lockSound;
    [SerializeField] private AudioClip stopSound;
    [SerializeField] private Vector3[] steamVents = { new Vector3(-4.8f, 4.8f), new Vector3(4.3f, 8.7f) };
    [Header("Mechanical sparks")]
    [SerializeField] private Material mechanicalSparkMaterial;
    [SerializeField] private Transform rotorSparkPoint;
    [SerializeField] private Transform leftScrapePoint, rightScrapePoint;
    [SerializeField] private SpriteMask scrapeOpening;
    [SerializeField, Min(0.02f)] private float sparkInterval = 0.08f;
    [SerializeField, Range(0, 32)] private int rotorSparkCount = 20;
    [SerializeField, Range(0, 12)] private int panelSparkCount = 4;
    private ElectricDoor door;
    private MaterialPropertyBlock block;
    private Vector3[] boltClosed;
    private SpriteRenderer[] rotorDrums;
    private Vector3 vibrationRest;
    private LineRenderer cable;
    private MeshRenderer pulse;
    private Mesh pulseMesh;
    private const float CurrentPixelSize = 1f / 32f;
    private const float InletFlowPosition = 0.21f;
    private readonly List<Vector3> pulseVertices = new List<Vector3>(512);
    private readonly List<Color32> pulseColors = new List<Color32>(512);
    private readonly List<int> pulseTriangles = new List<int>(768);
    private float pulseClock;
    private const float InletTime = 0.36f;
    private const float CircuitTime = 0.96f;
    private float circuitAge = float.PositiveInfinity;
    private bool hadPower;
    private ElectricArcEffect inletStrike;
    private AudioClip connectionChime;
    private ParticleSystem steam;
    private ParticleSystem mechanicalSparks;
    private System.Random sparkRandom;
    private float previousSparkOpening, nextSparkBurst;
    private float clock, impactRemaining;
    private int lockBeat;
    private bool wasMoving;
    private static readonly int PowerId = Shader.PropertyToID("_GatePower");
    private static readonly int PulseId = Shader.PropertyToID("_GatePulse");
    private static readonly int FlowId = Shader.PropertyToID("_GateFlow");
    public Bounds ArtworkBounds => frameBack != null ? frameBack.bounds : new Bounds(transform.position + Vector3.up * 8f, new Vector3(12f, 16f, 0f));

    private void Awake()
    {
        door = GetComponent<ElectricDoor>();
        block = new MaterialPropertyBlock();
        boltClosed = new Vector3[lockBolts != null ? lockBolts.Length : 0];
        for (int i = 0; i < boltClosed.Length; i++) if (lockBolts[i] != null) boltClosed[i] = lockBolts[i].localPosition;
        rotorDrums = new SpriteRenderer[motorRotors != null ? motorRotors.Length : 0];
        for (int i = 0; i < rotorDrums.Length; i++)
            if (motorRotors[i] != null)
                rotorDrums[i] = motorRotors[i].GetComponent<SpriteRenderer>();
        if (vibrationRoot != null) vibrationRest = vibrationRoot.localPosition;
        if (wireMaterial != null)
        {
            cable = MakeLine("GrandGatePowerCable", 0.055f);
            MakePixelPulse();
            MakeSteam();
        }
        if (mechanicalSparkMaterial != null) MakeMechanicalSparks();
        if (mechanismAudio != null) connectionChime = MakeConnectionChime();
    }

    private void Start()
    {
        if (receiver != null)
            receiver.ApplyClampAppearance(receiverClampSprite, receiverClampMaterial);
    }

    private void MakeSteam()
    {
        var go = new GameObject("GrandGateSteam") { hideFlags = HideFlags.DontSave };
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        steam = go.AddComponent<ParticleSystem>();
        steam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = steam.main;
        main.playOnAwake = false;
        main.loop = false;
        main.simulationSpace = ParticleSystemSimulationSpace.Local;
        main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.14f, 0.3f);
        main.startSpeed = 0f;
        main.maxParticles = 48;
        var emission = steam.emission;
        emission.enabled = false;
        var shape = steam.shape;
        shape.enabled = false;
        var fade = steam.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(new Color(0.75f, 0.7f, 0.6f), 0f), new GradientColorKey(new Color(0.5f, 0.48f, 0.43f), 1f) },
            new[] { new GradientAlphaKey(0.32f, 0f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var growth = steam.sizeOverLifetime;
        growth.enabled = true;
        growth.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 2.5f));
        var renderer = steam.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = wireMaterial;
        SetMechanismEffectSorting(renderer);
    }

    private void EmitSteam(int count)
    {
        if (steam == null || steamVents == null) return;
        steam.Play();
        foreach (Vector3 vent in steamVents)
            for (int i = 0; i < count; i++)
            {
                float side = vent.x < 0f ? -1f : 1f;
                var emit = new ParticleSystem.EmitParams
                {
                    position = vent + new Vector3(0f, i * 0.025f, 0f),
                    velocity = new Vector3(side * (0.6f + i * 0.07f), 0.5f + i * 0.12f, 0f)
                };
                steam.Emit(emit, 1);
            }
    }

    private void MakeMechanicalSparks()
    {
        var go = new GameObject("GrandGateMechanicalSparks") { hideFlags = HideFlags.DontSave, layer = gameObject.layer };
        go.transform.SetParent(transform, false);
        mechanicalSparks = go.AddComponent<ParticleSystem>();
        mechanicalSparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        sparkRandom = new System.Random(GetInstanceID());
        previousSparkOpening = door.OpeningProgress;
        var main = mechanicalSparks.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = 0.65f;
        main.maxParticles = 160;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = mechanicalSparks.emission;
        emission.enabled = false;
        var shape = mechanicalSparks.shape;
        shape.enabled = false;
        var color = mechanicalSparks.colorOverLifetime;
        var heat = new Gradient();
        heat.SetKeys(new[] {
            new GradientColorKey(new Color(1f, 0.94f, 0.72f), 0f),
            new GradientColorKey(new Color(1f, 0.62f, 0.18f), 0.34f),
            new GradientColorKey(new Color(0.64f, 0.16f, 0.025f), 1f)
        }, new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.42f), new GradientAlphaKey(0f, 1f) });
        color.enabled = true;
        color.color = heat;
        var size = mechanicalSparks.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.15f));
        var renderer = mechanicalSparks.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = mechanicalSparkMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Stretch;
        renderer.lengthScale = 2.8f;
        renderer.velocityScale = 0.045f;
        renderer.cameraVelocityScale = 0f;
        SetMechanismEffectSorting(renderer);
    }

    private void UpdateMechanicalSparks(float opening, float dt)
    {
        if (mechanicalSparks == null) return;
        var main = mechanicalSparks.main;
        main.useUnscaledTime = door.IsPresentationControlled;
        float travel = opening - previousSparkOpening;
        previousSparkOpening = opening;
        if (dt <= 0f || Mathf.Abs(travel) < 0.000001f)
        {
            nextSparkBurst = 0f;
            return;
        }

        nextSparkBurst -= dt;
        if (nextSparkBurst > 0f) return;
        nextSparkBurst += Mathf.Max(sparkInterval, 0.02f);
        nextSparkBurst = Mathf.Max(nextSparkBurst, 0f);
        float direction = Mathf.Sign(travel);
        EmitMechanicalSparks(rotorSparkPoint, new Vector2(1f, -0.6f + direction * 0.24f), rotorSparkCount, 51f, 1.4f);
        EmitPanelScrape(leftScrapePoint, direction);
        EmitPanelScrape(rightScrapePoint, -direction);
    }

    private void EmitPanelScrape(Transform point, float direction)
    {
        if (point == null) return;
        if (scrapeOpening != null)
        {
            Bounds bounds = scrapeOpening.bounds;
            if (point.position.x < bounds.min.x || point.position.x > bounds.max.x) return;
        }
        EmitMechanicalSparks(point, new Vector2(direction, 0.55f), panelSparkCount, 18f, 0.95f);
    }

    private void EmitMechanicalSparks(Transform point, Vector2 spray, int count, float spread, float scale)
    {
        if (point == null || count <= 0) return;
        if (!mechanicalSparks.isPlaying) mechanicalSparks.Play(false);
        Vector2 normal = transform.TransformDirection(spray.normalized);
        Vector2 tangent = new Vector2(-normal.y, normal.x);
        for (int i = 0; i < count; i++)
        {
            float angle = SparkRange(-spread, spread) * Mathf.Deg2Rad;
            var spark = new ParticleSystem.EmitParams
            {
                position = point.position + (Vector3)tangent * SparkRange(-0.075f, 0.075f),
                velocity = (normal * Mathf.Cos(angle) + tangent * Mathf.Sin(angle)) * SparkRange(3.4f, 8.1f) * scale,
                startLifetime = SparkRange(0.12f, 0.29f) * scale,
                startSize = SparkRange(0.052f, 0.103f) * scale,
                startColor = new Color(1f, SparkRange(0.89f, 1f), SparkRange(0.62f, 0.94f), SparkRange(0.76f, 1f))
            };
            mechanicalSparks.Emit(spark, 1);
        }
    }

    private float SparkRange(float min, float max) => Mathf.Lerp(min, max, (float)sparkRandom.NextDouble());

    private LineRenderer MakeLine(string name, float width)
    {
        var go = new GameObject(name) { hideFlags = HideFlags.DontSave };
        go.layer = gameObject.layer;
        go.transform.SetParent(transform, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = wireMaterial;
        line.useWorldSpace = true;
        line.widthMultiplier = width;
        line.numCapVertices = 0;
        line.numCornerVertices = 0;
        SetMechanismEffectSorting(line);
        return line;
    }

    private void MakePixelPulse()
    {
        var go = new GameObject("GrandGateCurrentPulse", typeof(MeshFilter), typeof(MeshRenderer))
        {
            hideFlags = HideFlags.DontSave,
            layer = gameObject.layer
        };
        go.transform.SetParent(transform, false);
        pulseMesh = new Mesh { name = "Grand Gate Current Pixels", hideFlags = HideFlags.DontSave };
        pulseMesh.MarkDynamic();
        go.GetComponent<MeshFilter>().sharedMesh = pulseMesh;
        pulse = go.GetComponent<MeshRenderer>();
        pulse.sharedMaterial = wireMaterial;
        pulse.enabled = false;
        SetMechanismEffectSorting(pulse);
    }

    private void SetMechanismEffectSorting(Renderer renderer)
    {
        // Draw the gate's surface effects over its metalwork and behind the player.
        SpriteRenderer frame = frameFront != null ? frameFront : frameBack;
        renderer.sortingLayerID = frame != null ? frame.sortingLayerID : 0;
        renderer.sortingOrder = frameFront != null ? frameFront.sortingOrder + 1 : 6;
    }

    private void LateUpdate()
    {
        if (door == null) return;
        float dt = door.IsPresentationControlled ? Time.unscaledDeltaTime : Time.deltaTime;
        clock += dt;
        impactRemaining = Mathf.Max(0f, impactRemaining - dt);
        float flow = AdvancePowerFlow(dt, out float power, out float surge);
        float opening = door.OpeningProgress;
        float unlock = door.UnlockProgress;
        bool moving = opening > 0f && opening < 1f;
        if (steam != null)
        {
            var main = steam.main;
            main.useUnscaledTime = door.IsPresentationControlled;
        }
        if (moving && !wasMoving) EmitSteam(4);
        wasMoving = moving;
        if (chargeSegments != null)
            for (int i = 0; i < chargeSegments.Length; i++)
                if (chargeSegments[i] != null)
                    chargeSegments[i].color = Color.Lerp(new Color(0.07f, 0.045f, 0.015f), new Color(1f, 0.9f, 0.32f), Mathf.Clamp01(power * chargeSegments.Length - i));
        if (powerRenderers != null)
            foreach (SpriteRenderer renderer in powerRenderers)
            {
                if (renderer == null) continue;
                renderer.GetPropertyBlock(block);
                block.SetFloat(PowerId, power);
                block.SetFloat(PulseId, power > 0f && !door.IsFullyOpen ? (Mathf.Sin(clock * 15f) * 0.5f + 0.5f) * 0.16f + surge : 0f);
                block.SetFloat(FlowId, flow);
                renderer.SetPropertyBlock(block);
            }
        for (int i = 0; i < boltClosed.Length; i++)
            if (lockBolts[i] != null)
            {
                float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(i * 0.12f, 0.60f + i * 0.12f, unlock));
                Vector3 offset = boltRetractions != null && i < boltRetractions.Length ? boltRetractions[i] : Vector3.zero;
                lockBolts[i].localPosition = boltClosed[i] + offset * t;
            }
        int beat = Mathf.Min(4, Mathf.FloorToInt(unlock * 4.001f));
        if (beat > lockBeat)
        {
            if (mechanismAudio != null && lockSound != null) mechanismAudio.PlayOneShot(lockSound, 0.5f);
        }
        lockBeat = beat;
        UpdateRotorDrums(opening);
        UpdateMechanicalSparks(opening, dt);
        if (vibrationRoot != null)
        {
            float motor = opening > 0f && opening < 1f ? Mathf.Sin(clock * 47f) * 0.012f : 0f;
            float stop = Mathf.Sin((0.22f - impactRemaining) * 68f) * impactRemaining * 0.22f;
            vibrationRoot.localPosition = vibrationRest + Vector3.right * (motor + stop);
        }
        DrawPowerLead(hadPower ? 1f : power, flow);
    }

    private void UpdateRotorDrums(float opening)
    {
        if (rotorDrumFrames == null || rotorDrumFrames.Length == 0) return;
        // The axle is fixed. Stepping by door travel reverses the cylinder as soon as the door reverses.
        float phase = Mathf.Repeat(opening * rotorCyclesPerOpening, 1f);
        int frame = Mathf.Min(rotorDrumFrames.Length - 1, Mathf.FloorToInt(phase * rotorDrumFrames.Length));
        Sprite artwork = rotorDrumFrames[frame];
        foreach (SpriteRenderer drum in rotorDrums)
            if (drum != null && drum.sprite != artwork)
                drum.sprite = artwork;
    }

    private float AdvancePowerFlow(float deltaTime, out float power, out float surge)
    {
        bool staged = receiver != null && receiver.UsesConnectionLeadIn;
        power = staged && !receiver.IsPowered ? 0f : door.ChargeProgress;
        surge = 0f;
        if (power <= 0.01f || door.IsFullyOpen)
        {
            if (!float.IsPositiveInfinity(circuitAge) && inletStrike != null) inletStrike.Hide();
            hadPower = staged && receiver.IsPowered;
            circuitAge = float.PositiveInfinity;
            pulseClock = 0f;
            return -1f;
        }

        if (staged && !hadPower)
        {
            hadPower = true;
            circuitAge = 0f;
            if (mechanismAudio != null && connectionChime != null) mechanismAudio.PlayOneShot(connectionChime, 0.74f);
            if (inletStrike == null) inletStrike = gameObject.AddComponent<ElectricArcEffect>();
        }
        else if (circuitAge < CircuitTime + 0.30f)
        {
            float previous = circuitAge;
            circuitAge += deltaTime;
            if (previous < InletTime + 0.38f && circuitAge >= InletTime)
            {
                float age = (circuitAge - InletTime) / 0.38f;
                inletStrike.DrawCircuitStrike(transform.TransformPoint(powerInlet), age, receiver.EffectIntensity);
            }
        }

        // Focus takes 0.5s, then the bolts release over 0.55s. Reach the motor just before it turns.
        if (circuitAge < CircuitTime + 0.20f)
        {
            power = Mathf.SmoothStep(0f, 1f, (circuitAge - InletTime) / 0.26f);
            if (circuitAge < InletTime) return InletFlowPosition * circuitAge / InletTime;
            float age = circuitAge - InletTime;
            surge = Mathf.Clamp01(1f - Mathf.Abs(circuitAge - CircuitTime) / 0.20f);
            return Mathf.LerpUnclamped(InletFlowPosition, 1f, age / (CircuitTime - InletTime));
        }

        pulseClock = Mathf.Repeat(pulseClock + deltaTime, 1.2f / 0.9f);
        return Mathf.Floor(pulseClock * 30f) * (0.9f / 30f);
    }

    private void DrawPowerLead(float power, float flow)
    {
        if (cable == null || pulse == null) return;
        cable.enabled = receiver != null;
        pulse.enabled = receiver != null && flow >= 0f && flow < InletFlowPosition + 0.14f;
        if (!cable.enabled) return;

        Vector3 start = receiver.TipWorld;
        Vector3 inlet = transform.TransformPoint(powerInlet);
        cable.positionCount = 2;
        cable.SetPosition(0, start);
        cable.SetPosition(1, inlet);
        float live = Mathf.SmoothStep(0f, 1f, (circuitAge - InletTime) / 0.08f)
            * (1f - Mathf.SmoothStep(0f, 1f, (circuitAge - CircuitTime) / 0.30f));
        cable.startColor = cable.endColor = Color.Lerp(new Color(0.24f, 0.16f, 0.08f, 0.4f),
            new Color(0.95f, 0.52f, 0.18f, 0.68f), live);
        if (!pulse.enabled) return;

        float length = Vector3.Distance(start, inlet);
        if (length <= CurrentPixelSize)
        {
            pulse.enabled = false;
            return;
        }

        float head = Mathf.Max(CurrentPixelSize, flow / InletFlowPosition * length);
        float trailLength = Mathf.Max(CurrentPixelSize, 0.14f / InletFlowPosition * length);
        DrawCurrentPixels(start, inlet, Mathf.Max(0f, head - trailLength), Mathf.Min(head, length), head, trailLength, power);
    }

    private void DrawCurrentPixels(Vector3 start, Vector3 inlet, float tail, float end, float head, float trailLength, float power)
    {
        pulseVertices.Clear();
        pulseColors.Clear();
        pulseTriangles.Clear();
        pulseMesh.Clear();
        if (trailLength <= 0f || end <= tail) return;

        byte alpha = (byte)Mathf.RoundToInt(Mathf.Lerp(96f, 230f, power));
        var amber = new Color32(222, 103, 35, 0);
        var core = new Color32(255, 247, 195, alpha);
        Vector3 direction = (inlet - start).normalized;
        int steps = Mathf.CeilToInt((end - tail) / CurrentPixelSize);
        Vector2Int? previous = null;
        for (int i = 0; i <= steps; i++)
        {
            float distance = Mathf.Min(tail + i * CurrentPixelSize, end);
            float brightness = 1f - (head - distance) / trailLength;
            Vector3 point = start + direction * distance;
            var pixel = new Vector2Int(
                Mathf.FloorToInt(point.x / CurrentPixelSize),
                Mathf.FloorToInt(point.y / CurrentPixelSize));
            if (previous == pixel) continue;
            Color32 color = Color32.Lerp(amber, core, brightness);
            if (previous.HasValue)
            {
                Vector2Int bridge = previous.Value;
                while (bridge != pixel)
                {
                    if (bridge.x != pixel.x) bridge.x += bridge.x < pixel.x ? 1 : -1;
                    else bridge.y += bridge.y < pixel.y ? 1 : -1;
                    if (bridge != pixel) AddCurrentPixel(bridge, point.z, color);
                }

            }
            AddCurrentPixel(pixel, point.z, color);
            if (hadPower && brightness > 0.35f)
            {
                AddCurrentPixel(pixel + Vector2Int.up, point.z, color);
                AddCurrentPixel(pixel + Vector2Int.down, point.z, color);
            }
            previous = pixel;
        }

        pulseMesh.SetVertices(pulseVertices);
        pulseMesh.SetColors(pulseColors);
        pulseMesh.SetTriangles(pulseTriangles, 0);
    }

    private void AddCurrentPixel(Vector2Int pixel, float z, Color32 color)
    {
        Vector3 corner = new Vector3(pixel.x * CurrentPixelSize, pixel.y * CurrentPixelSize, z);
        Vector3 right = Vector3.right * CurrentPixelSize;
        Vector3 up = Vector3.up * CurrentPixelSize;
        int vertex = pulseVertices.Count;
        Transform space = pulse.transform;
        pulseVertices.Add(space.InverseTransformPoint(corner));
        pulseVertices.Add(space.InverseTransformPoint(corner + up));
        pulseVertices.Add(space.InverseTransformPoint(corner + up + right));
        pulseVertices.Add(space.InverseTransformPoint(corner + right));
        for (int i = 0; i < 4; i++) pulseColors.Add(color);
        pulseTriangles.Add(vertex);
        pulseTriangles.Add(vertex + 1);
        pulseTriangles.Add(vertex + 2);
        pulseTriangles.Add(vertex);
        pulseTriangles.Add(vertex + 2);
        pulseTriangles.Add(vertex + 3);
    }

    // Relay clicks and rising resonances, timed to the inlet, bolt bank and motor.
    private static AudioClip MakeConnectionChime()
    {
        const int rate = 24000;
        var samples = new float[rate * 3 / 2];
        var noise = new System.Random(81);
        void Strike(float time, float hz, float gain)
        {
            int start = Mathf.RoundToInt(time * rate);
            for (int i = start; i < samples.Length; i++)
            {
                float t = (i - start) / (float)rate;
                float phase = 2f * Mathf.PI * hz * t;
                float ring = Mathf.Sin(phase) + 0.28f * Mathf.Sin(phase * 2.012f) + 0.13f * Mathf.Sin(phase * 4.07f);
                float click = ((float)noise.NextDouble() * 2f - 1f) * Mathf.Exp(-t * 120f);
                samples[i] += gain * Mathf.Clamp01(500f * t) * (ring * Mathf.Exp(-t * 9f) + click);
            }
        }
        Strike(InletTime, 330f, 0.36f);
        Strike((InletTime + CircuitTime) * 0.5f, 495f, 0.34f);
        Strike(CircuitTime, 660f, 0.37f);
        Strike(CircuitTime, 165f, 0.30f);
        var clip = AudioClip.Create("Circuit closed", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    public void PlayStopImpact()
    {
        impactRemaining = 0.22f;
        EmitSteam(8);
        if (mechanismAudio != null && stopSound != null) mechanismAudio.PlayOneShot(stopSound, 0.7f);
    }

    private void OnDisable()
    {
        if (cable != null) cable.enabled = false;
        if (pulse != null) pulse.enabled = false;
        pulseClock = 0f;
        hadPower = false;
        circuitAge = float.PositiveInfinity;
        if (inletStrike != null) inletStrike.Hide();
        if (steam != null) steam.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (mechanicalSparks != null) mechanicalSparks.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        nextSparkBurst = 0f;
        if (vibrationRoot != null) vibrationRoot.localPosition = vibrationRest;
    }
    private void OnEnable()
    {
        if (cable != null) cable.enabled = true;
        if (door != null) previousSparkOpening = door.OpeningProgress;
    }
    private void OnDestroy()
    {
        if (pulseMesh != null) Destroy(pulseMesh);
        if (connectionChime != null) Destroy(connectionChime);
    }
}
