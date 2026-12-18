using UnityEngine;

/// <summary>Stage2 Comp の受電から時計塔まで。演出のみで装置の進行状態は変更しない。</summary>
[DisallowMultipleComponent, RequireComponent(typeof(ScreenVisualController))]
public sealed class Stage2FactorySequence : MonoBehaviour
{
    [SerializeField] private ElectricReceiverCable receiver;
    [SerializeField] private ClockTower tower;
    [SerializeField] private Transform[] gearAxles;
    [SerializeField] private ScreenLocalLight2D[] districtLights;
    [SerializeField] private FallingPressController[] presses;
    [SerializeField, Min(0.5f)] private float startupSeconds = 3.6f;
    [SerializeField, Range(0, 1)] private float districtStrength = 0.8f;
    [SerializeField, Range(0, 0.3f)] private float machineryVolume = 0.085f;

    private float[] intensity, glow;
    private Quaternion[] rest;
    private float startup, towerLight, angle, shakeStart = -10;
    private AudioSource motor;
    private AudioClip hum;
    private bool started;
    private Stage2PressFeedback[] feedback;
    internal Color Tone { get; private set; } = Color.white;
    internal float Smoke => Mathf.SmoothStep(0.12f, 1, (startup - 0.18f) / 0.82f);
    internal float Wind { get; private set; }
    internal float Heat { get; private set; }
    internal Vector4 WindowPower => new Vector4(1, startup, towerLight, 0);

    private void Awake()
    {
        intensity = new float[districtLights.Length];
        glow = new float[districtLights.Length];
        for (int i = 0; i < districtLights.Length; i++)
        {
            var light = districtLights[i];
            if (light == null) continue;
            intensity[i] = light.intensity;
            glow[i] = light.glowIntensity;
        }
        rest = new Quaternion[gearAxles.Length];
        for (int i = 0; i < gearAxles.Length; i++)
            if (gearAxles[i] != null) rest[i] = gearAxles[i].localRotation;
        feedback = new Stage2PressFeedback[presses.Length];
        for (int i = 0; i < presses.Length; i++)
            if (presses[i] != null) presses[i].Landed += OnLanded;
    }

    private void OnEnable()
    {
        if (receiver != null) receiver.PowerStarted += StartFactory;
        if (receiver == null || receiver.IsPowered) StartFactory();
    }

    private void StartFactory() => started = true;

    private void OnLanded(FallingPressController press)
    {
        if (!isActiveAndEnabled) return;
        shakeStart = Time.time;
        for (int i = 0; i < presses.Length; i++)
            if (presses[i] == press) feedback[i]?.Land();
    }

    private void Update()
    {
        if (started) startup = Mathf.MoveTowards(startup, 1, Time.deltaTime / startupSeconds);
        if (tower != null && tower.State != ClockTower.ClockState.Idle)
            towerLight = Mathf.MoveTowards(towerLight, 1, Time.deltaTime * 0.65f);
        angle = Mathf.Repeat(angle + 13 * Smoke * startup * Time.deltaTime, 360);
    }

    internal void Present(Camera view, Stage2IndustrialFixtures fixtures, Material atlas)
    {
        if (view == null) return;
        Vector3 p = view.transform.position;
        // Blend across the doorways. The last shaft and the roof share the same X.
        float gate = Ramp(p.x, 3, 14);
        float press = Ramp(p.x, 143, 161);
        float shaft = Ramp(p.x, 207, 230);
        float roof = Ramp(p.x, 333, 352) * Ramp(p.y, 32, 43);
        float clock = Ramp(p.x, 421, 450);
        Heat = press * (1 - shaft);
        Wind = roof * (1 - clock);
        Color tone = Color.Lerp(new Color(1.07f, 1, 0.91f), new Color(0.77f, 1.02f, 1.09f), gate);
        tone = Color.Lerp(tone, new Color(1.16f, 0.79f, 0.69f), press);
        tone = Color.Lerp(tone, new Color(0.77f, 1.06f, 0.93f), shaft);
        tone = Color.Lerp(tone, new Color(0.99f, 0.87f, 1.12f), roof);
        tone = Color.Lerp(tone, new Color(1.14f, 1.02f, 0.81f), clock);
        Tone = Color.Lerp(Color.white, tone, districtStrength);
        for (int i = 0; i < districtLights.Length; i++)
        {
            var light = districtLights[i];
            if (light == null) continue;
            float x = light.transform.position.x;
            float delay = Mathf.Lerp(0.03f, 0.77f, Mathf.Sqrt(Mathf.InverseLerp(17, 490, x)));
            float level = Mathf.Lerp(0.34f, 1, Ramp(startup, delay, delay + 0.16f));
            if (x > 450) level *= 0.8f + towerLight * 0.55f;
            light.intensity = intensity[i] * level;
            light.glowIntensity = glow[i] * level;
        }
        float t = Time.time - shakeStart;
        float kick = t < 0.32f ? Mathf.Sin(t * 66) * (1 - t / 0.32f) * 1.7f : 0;
        for (int i = 0; i < gearAxles.Length; i++)
            if (gearAxles[i] != null)
                gearAxles[i].localRotation = rest[i] * Quaternion.Euler(0, 0, (angle + kick) * (i % 2 == 0 ? 1 : -1));

        if (startup > 0 && motor == null) CreateMotor();
        if (motor != null)
        {
            motor.volume = machineryVolume * startup * (0.65f + Heat * 0.35f - Wind * 0.4f);
            motor.pitch = Mathf.Lerp(0.54f, 1, startup) + towerLight * 0.08f;
            if (Time.timeScale == 0) motor.Pause();
            else if (!motor.isPlaying) motor.UnPause();
        }
        for (int i = 0; i < presses.Length; i++)
        {
            var head = presses[i];
            if (head == null) continue;
            bool visible = head.isActiveAndEnabled && Mathf.Abs(head.transform.position.x - p.x)
                < view.orthographicSize * view.aspect + head.HeadWidth * 0.5f + 4;
            if (visible && feedback[i] == null && fixtures != null && atlas != null)
                feedback[i] = new Stage2PressFeedback(head, fixtures.ParticleMaterial(atlas, 7), fixtures.ParticleMaterial(atlas, 0));
            feedback[i]?.Tick(visible);
        }
    }

    private static float Ramp(float value, float from, float to) =>
        Mathf.SmoothStep(0, 1, Mathf.InverseLerp(from, to, value));

    private void CreateMotor()
    {
        // Integer cycles in two seconds keep the slow piston beat seamless.
        const int rate = 22050;
        var data = new float[rate * 2];
        for (int i = 0; i < data.Length; i++)
        {
            float phase = i * Mathf.PI * 2 / rate;
            float beat = 0.74f + 0.26f * Mathf.Sin(phase * 1.5f);
            data[i] = beat * (0.34f * Mathf.Sin(phase * 61) + 0.18f * Mathf.Sin(phase * 122)
                + 0.09f * Mathf.Sin(phase * 183.5f) + 0.035f * Mathf.Sin(phase * 366));
        }
        hum = AudioClip.Create("Foundry drive", data.Length, 1, rate, false);
        hum.SetData(data, 0);
        motor = gameObject.AddComponent<AudioSource>();
        motor.playOnAwake = false;
        motor.loop = true;
        motor.clip = hum;
        motor.volume = 0;
        motor.Play();
    }

    internal void Hide()
    {
        if (motor != null) motor.Pause();
        if (feedback == null) return;
        foreach (var effect in feedback) effect?.Tick(false);
        for (int i = 0; i < districtLights.Length; i++)
        {
            if (districtLights[i] == null) continue;
            districtLights[i].intensity = intensity[i];
            districtLights[i].glowIntensity = glow[i];
        }
        for (int i = 0; i < gearAxles.Length; i++)
            if (gearAxles[i] != null) gearAxles[i].localRotation = rest[i];
    }

    private void OnDisable()
    {
        if (receiver != null) receiver.PowerStarted -= StartFactory;
        Hide();
    }

    private void OnDestroy()
    {
        foreach (var press in presses) if (press != null) press.Landed -= OnLanded;
        if (feedback != null) foreach (var effect in feedback) effect?.Dispose();
        if (motor != null) Destroy(motor);
        if (hum != null) Destroy(hum);
    }
}
