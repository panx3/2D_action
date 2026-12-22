using UnityEngine;
using UnityEngine.UI;

/// <summary>カマキリの登場中だけ、画面の幕、火花、衝撃波、名乗りを描く。</summary>
[DisallowMultipleComponent]
public sealed class ClockTowerMantisPresentation : MonoBehaviour
{
    [SerializeField] private Sprite titleSprite;
    [SerializeField] private Material sparkMaterial;

    [Header("鉄骨の切断点（着地点からの距離）")]
    [SerializeField, InspectorName("手前・左")] private Vector2 nearLeft = new Vector2(-6.65f, 2.35f);
    [SerializeField, InspectorName("手前・右")] private Vector2 nearRight = new Vector2(7.9f, 2.05f);
    [SerializeField, InspectorName("奥・左")] private Vector2 rearLeft = new Vector2(-3.2f, 4.45f);
    [SerializeField, InspectorName("奥・右")] private Vector2 rearRight = new Vector2(3.45f, 3.85f);
    [SerializeField, Tooltip("登場時にキャラと鉄骨が重なる場合のみ横位置を補正します。")]
    private bool keepActorsClear = true;

    private static readonly Color Brass = new Color(1f, 0.65f, 0.21f);
    private static readonly Color Blade = new Color(0.65f, 0.93f, 1f);
    private readonly System.Random visualRandom = new System.Random(417);
    private GameObject view;
    private Image shade;
    private RectTransform topBar, bottomBar;
    private CanvasGroup title;
    private ParticleSystem sparks;
    private ImpactWave wave;
    private BladeSweep sweep;
    private AudioSource rumble;
    [Header("Mantis audio")]
    [SerializeField] private AudioClip warningClip;
    [SerializeField] private AudioClip edgeClip;
    [SerializeField] private AudioClip shearClip;
    [SerializeField] private AudioClip crashClip;
    [SerializeField] private AudioClip ratchetClip;
    [SerializeField] private AudioClip duelClip;
    private GameBgmController bgm;
    private float elapsed;
    private float titleTime = -1f;
    private float windup;
    private float shockTime;
    private float shockWidth;
    private float trailDelay;
    private Vector3 shockCenter;
    private bool landingShock;
    private bool active;

    private MantisSteelwork nearSteel, rearSteel;
    private AudioSource effects;
    private RectTransform revealMask, titleRect, tear;
    private float strikeAge = -1f;
    private int leadingPier;
    private bool edgePlayed;

    internal void Prepare(Camera stageCamera)
    {
        nearSteel = new MantisSteelwork(transform, stageCamera, true);
        rearSteel = new MantisSteelwork(transform, stageCamera, false);
        PlaceSteel(0f, 0f, 0f);
    }

    internal void PlaceSteel(float playerX, float cameraX, float framing)
    {
        float shift = cameraX - transform.position.x;
        float actor = playerX - transform.position.x;
        float blend = keepActorsClear ? framing : 0f;
        nearSteel.Place(nearLeft, nearRight, actor, shift, blend);
        rearSteel.Place(rearLeft, rearRight, actor, shift, blend);
    }

    internal void RestoreSteel()
    {
        PlaceSteel(0f, 0f, 0f);
        nearSteel.Reset();
        rearSteel.Reset();
    }

    internal void StartBattle()
    {
        OneShotAudioUtility.Play2D(effects, ratchetClip, 0.85f, transform.position);
        if (bgm != null) bgm.PlayMantisBattle(duelClip);
    }

    internal void EndBattle()
    {
        if (bgm != null && bgm.CurrentState == GameBgmController.BgmState.MantisBattle)
            bgm.PlayStage();
    }

    private void AdvanceBreak(float dt)
    {
        if (strikeAge < 0f) return;
        float previous = strikeAge;
        strikeAge += dt;
        for (int i = 0; i < 2; i++)
        {
            float delay = i == leadingPier ? 0.105f : 0.19f;
            CutPier(rearSteel, i, delay - 0.045f, previous);
            CutPier(nearSteel, i, delay, previous);
        }
        if (previous < 1.05f && strikeAge >= 1.05f)
            OneShotAudioUtility.Play2D(effects, crashClip, 0.78f, transform.position);
    }

    private void CutPier(MantisSteelwork steel, int i, float delay, float previous)
    {
        float age = strikeAge - delay;
        if (age < 0f) return;
        bool near = steel == nearSteel;
        Vector3 point = steel.JointPosition(i);
        if (previous < delay)
        {
            // Each front/back pair shares one metal hit.
            if (near) OneShotAudioUtility.Play2D(effects, shearClip, i == leadingPier ? 0.48f : 0.26f, point);
            Burst(point, near ? 34 : 12, Blade, near ? 0.9f : 0.55f);
            Burst(point, near ? 44 : 16, Brass, near ? 0.75f : 0.48f);
        }
        if (previous < delay + 0.31f && age >= 0.31f)
            Burst(point, near ? 28 : 10, Brass, 0.52f);
        steel.Collapse(i, age);
    }

    private void CreateReveal(RectTransform banner)
    {
        // A fixed-size nameplate behind an opening slit. Only the mask changes height.
        var parent = banner.parent;
        titleRect = banner;
        revealMask = new GameObject("Name cut", typeof(RectTransform), typeof(RectMask2D)).GetComponent<RectTransform>();
        revealMask.SetParent(parent, false);
        revealMask.anchorMin = new Vector2(0.09f, 0.1565f);
        revealMask.anchorMax = new Vector2(0.91f, 0.1565f);
        revealMask.sizeDelta = Vector2.zero;
        banner.SetParent(revealMask, false);
        banner.anchorMin = new Vector2(0f, 0.5f);
        banner.anchorMax = new Vector2(1f, 0.5f);
        banner.anchoredPosition = Vector2.zero;
        var line = new GameObject("Cut flare", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
        line.raycastTarget = false;
        line.color = new Color(0.74f, 0.97f, 1f);
        tear = line.rectTransform;
        tear.SetParent(parent, false);
        tear.anchorMin = tear.anchorMax = new Vector2(0.5f, 0.1565f);
        tear.localRotation = Quaternion.Euler(0, 0, 3.5f);
    }

    internal void Begin(AudioSource effectsSource, SpriteRenderer body)
    {
        if (view == null) CreateEffects(effectsSource, body.sortingLayerID, body.sortingOrder);
        active = true;
        effects = effectsSource;
        edgePlayed = false;
        tear.sizeDelta = Vector2.zero;
        strikeAge = -1f;
        elapsed = trailDelay = windup = 0f;
        shockTime = 1f;
        landingShock = false;
        titleTime = -1f;
        view.SetActive(true);
        title.alpha = 0f;
        bgm = GameBgmController.Instance;
        if (bgm != null) bgm.BeginPresentationDuck(this, silence: true);
        rumble.volume = 0.38f;
        if (warningClip != null) rumble.Play();
        Burst(transform.position + Vector3.up * 5.7f, 66, Brass, 1.2f, rain: true);
    }

    internal void ShowWarning(float progress)
    {
        if (!edgePlayed && progress >= 0.32f)
        {
            edgePlayed = true;
            OneShotAudioUtility.Play2D(effects, edgeClip, 0.8f, transform.position);
        }
        float pulse = 0.55f + 0.45f * Mathf.Sin(progress * Mathf.PI * 3f);
        wave.Draw(transform.position + Vector3.up * 0.12f, 0.75f + 2.1f * progress, pulse, true, warning: true);
    }

    internal void Trail(Vector3 position, float deltaTime)
    {
        trailDelay -= deltaTime;
        if (trailDelay > 0f) return;
        trailDelay = 0.048f;
        Burst(position + Vector3.up * 0.75f, 7, Brass, 0.7f, rain: true);
    }

    internal void Land()
    {
        Vector3 impact = transform.position + Vector3.up * 0.2f;
        Shock(impact, 9.4f, true);
        Burst(impact, 132, Brass, 1.8f);
        Burst(impact + Vector3.up, 42, Blade, 1.1f);
    }

    internal void Sweep(SpriteRenderer body, float timeFromStrike)
    {
        windup = timeFromStrike < 0f ? Mathf.SmoothStep(0f, 1f, 1f + timeFromStrike / 0.42f) : 0f;
        sweep.Draw(body, timeFromStrike);
    }

    internal void Strike(Vector3 tip, int facing)
    {
        titleTime = strikeAge = 0f;
        leadingPier = facing > 0 ? 1 : 0;
        Shock(tip, 10f, false);
        if (sparkMaterial == null) return;
        if (!sparks.isPlaying) sparks.Play();
        for (int i = 0; i < 44; i++)
        {
            float angle = Range(0.08f, i % 4 == 0 ? 2.6f : 0.72f);
            sparks.Emit(new ParticleSystem.EmitParams
            {
                position = tip,
                velocity = new Vector3(facing * Mathf.Cos(angle), Mathf.Sin(angle)) * Range(3f, 13f),
                startLifetime = Range(0.1f, 0.38f),
                startSize = visualRandom.Next(1, 4) * BladeSweep.Step,
                startColor = i % 3 == 0 ? Brass : Blade
            }, 1);
        }
    }

    internal void Tick(float deltaTime, float opacity)
    {
        if (!active) return;
        elapsed += deltaTime;
        if (landingShock && rumble.isPlaying)
        {
            rumble.volume = Mathf.MoveTowards(rumble.volume, 0f, deltaTime * 1.25f);
            if (rumble.volume <= 0f) rumble.Stop();
        }
        AdvanceBreak(deltaTime);
        float impact = 1f - Mathf.SmoothStep(0f, 1f, shockTime / 0.18f);
        float curtain = Mathf.SmoothStep(0f, 1f, elapsed / 0.46f) * opacity;
        Color dim = new Color(0.05f, 0.025f, 0.055f, (Mathf.Lerp(0.10f, 0.42f, curtain) + windup * 0.24f) * opacity);
        Color flash = landingShock ? new Color(1f, 0.65f, 0.2f, 0.15f) : new Color(0.54f, 0.92f, 1f, 0.21f);
        shade.color = Color.Lerp(dim, flash, impact * opacity);
        topBar.anchorMin = new Vector2(0f, 1f - 0.105f * curtain);
        bottomBar.anchorMax = new Vector2(1f, 0.105f * curtain);

        if (titleTime >= 0f)
        {
            titleTime += deltaTime;
            float reveal = Mathf.SmoothStep(0f, 1f, (titleTime - 0.12f) / 0.24f);
            float height = ((RectTransform)revealMask.parent).rect.height * 0.195f;
            titleRect.sizeDelta = new Vector2(0f, height);
            revealMask.sizeDelta = new Vector2(0f, height * reveal);
            float cut = Mathf.Clamp01(titleTime / 0.24f);
            tear.sizeDelta = new Vector2(revealMask.rect.width * Mathf.Min(1f, cut * 1.8f), 8f * (1f - cut));
            tear.anchoredPosition = new Vector2((cut - 0.5f) * 125f, 0f);
            title.alpha = reveal * opacity;
            titleRect.localScale = Vector3.one * Mathf.Lerp(1.15f, 1f, reveal);
        }

        if (shockTime >= 0.8f) return;
        shockTime += deltaTime;
        float t = Mathf.Clamp01(shockTime / 0.8f);
        wave.Draw(shockCenter, shockWidth, t, landingShock);
    }

    internal void End()
    {
        if (!active) return;
        active = false;
        if (bgm != null) bgm.EndPresentationDuck(this);
        rumble.Stop();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        wave.Hide();
        sweep.Hide();
        view.SetActive(false);
    }

    private void OnDisable() => End();

    private void OnDestroy()
    {
        nearSteel?.Dispose();
        rearSteel?.Dispose();
        wave?.Dispose();
        sweep?.Dispose();
    }

    private void Shock(Vector3 point, float width, bool landing)
    {
        shockCenter = point;
        shockWidth = width;
        landingShock = landing;
        shockTime = 0f;
    }

    private void Burst(Vector3 origin, int count, Color color, float force, bool rain = false)
    {
        if (sparkMaterial == null) return;
        if (!sparks.isPlaying) sparks.Play();
        for (int i = 0; i < count; i++)
        {
            Vector3 velocity = rain
                ? new Vector3(Range(-1.9f, 1.9f), Range(-8.5f, -2.6f))
                : new Vector3(Range(-12f, 12f), Range(1f, 7.8f));
            Vector3 jitter = new Vector3(Range(-1.55f, 1.55f), Range(0f, rain ? 3.2f : 0.35f));
            var spark = new ParticleSystem.EmitParams
            {
                position = origin + jitter,
                velocity = velocity * force,
                startLifetime = Range(0.22f, 0.71f),
                startSize = visualRandom.Next(2, 5) * BladeSweep.Step,
                startColor = Color.Lerp(color, Color.white, Range(0f, 0.66f))
            };
            sparks.Emit(spark, 1);
        }
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, (float)visualRandom.NextDouble());

    private void CreateEffects(AudioSource effectsSource, int sortingLayer, int bodyOrder)
    {
        view = new GameObject("Mantis entrance presentation");
        view.transform.SetParent(transform, false);
        var particleObject = new GameObject("Mantis metal sparks");
        particleObject.transform.SetParent(view.transform, false);
        sparks = particleObject.AddComponent<ParticleSystem>();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = sparks.main;
        main.playOnAwake = false;
        main.loop = true;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 280;
        main.gravityModifier = 0.45f;
        var emission = sparks.emission;
        emission.enabled = false;
        var shape = sparks.shape;
        shape.enabled = false;
        var fade = sparks.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(new Color(0.68f, 0.35f, 0.19f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.9f, 0.35f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var renderer = sparks.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = sparkMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.sortingLayerID = sortingLayer;
        renderer.sortingOrder = 12;

        wave = new ImpactWave(view.transform, sortingLayer, bodyOrder);
        sweep = new BladeSweep(view.transform, sortingLayer);
        shockTime = 1f;

        rumble = view.AddComponent<AudioSource>();
        rumble.playOnAwake = false;
        rumble.clip = warningClip;
        if (effectsSource != null) rumble.outputAudioMixerGroup = effectsSource.outputAudioMixerGroup;
        CreateTitles();
    }

    private abstract class PixelEffect
    {
        protected readonly Color32[] pixels;
        protected readonly SpriteRenderer renderer;
        protected readonly Texture2D texture;
        private readonly Sprite sprite;

        protected PixelEffect(string name, Transform parent, int layer, int order,
            int width, int height, float ppu, Vector2 pivot)
        {
            pixels = new Color32[width * height];
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            sprite = Sprite.Create(texture, new Rect(0f, 0f, width, height), pivot,
                ppu, 0, SpriteMeshType.FullRect);
            renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.sprite = sprite;
            renderer.sortingLayerID = layer;
            renderer.sortingOrder = order;
            renderer.enabled = false;
        }

        public void Hide() => renderer.enabled = false;

        public void Dispose()
        {
            Destroy(sprite);
            Destroy(texture);
        }
    }

    private sealed class BladeSweep : PixelEffect
    {
        // Two source texels per effect pixel at the entrance sprite's 1.5 scale.
        public const float Step = 3f / 128f;
        private const int Size = 176;
        private static readonly Vector2 Pivot = new Vector2(0.08f, 0.06f);
        private int lastFrame = -1;

        public BladeSweep(Transform parent, int layer)
            : base("Twin blade trails", parent, layer, 0, Size, Size, 1f / Step, Pivot) { }

        public void Draw(SpriteRenderer body, float time)
        {
            if (time < -0.1f || time >= 0.35f)
            {
                Hide();
                return;
            }
            renderer.enabled = true;
            renderer.flipX = !body.flipX;
            renderer.sortingOrder = body.sortingOrder + 1;
            int frame = Mathf.FloorToInt((time + 0.1f) * 40f);
            if (lastFrame == frame) return;
            lastFrame = frame;
            System.Array.Clear(pixels, 0, pixels.Length);
            Ribbon(frame - 1, 2f, 0.68f);
            Ribbon(frame, 2.54f, 1f);
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private void Ribbon(int frame, float radius, float weight)
        {
            if (frame < 0 || frame >= 18) return;
            float head = Mathf.Min(1f, (frame + 1) / 5f);
            float tail = Mathf.SmoothStep(0f, 1f, (frame - 3) / 15f);
            float fade = 1f - Mathf.InverseLerp(6f, 18f, frame);
            // Sweep from the raised sickles to the floor, tapering both tips.
            for (int i = 0; i <= 400; i++)
            {
                float u = i / 400f;
                float angle = Mathf.Lerp(1.62f, -0.92f, Mathf.Lerp(tail, head, u));
                float dx = radius * Mathf.Cos(angle);
                float dy = 1.78f * Mathf.Sin(angle);
                float width = weight * fade * Mathf.Sin(Mathf.PI * u) * (0.08f + 0.33f * u);
                for (int j = -4; j * 0.005f <= width; j++)
                {
                    if (j < 0 && (j != -4 || u < 0.32f || u > 0.82f)) continue;
                    float r = 1f - j * 0.005f;
                    int x = Mathf.RoundToInt(Size * Pivot.x + (0.55f + dx * r) / Step);
                    int y = Mathf.RoundToInt(Size * Pivot.y + (1.52f + dy * r) / Step);
                    float band = (1f - r) / Mathf.Max(width, 0.001f);
                    Color32 color = j < 0 ? new Color32(132, 231, 255, 144)
                        : band < 0.21f ? new Color32(247, 255, 255, 255)
                        : band < 0.44f ? new Color32(122, 241, 255, 235)
                        : band < 0.72f ? new Color32(22, 170, 212, 165)
                        : new Color32(17, 82, 148, 85);
                    color.a = (byte)(color.a * fade);
                    int index = y * Size + x;
                    if (color.a > pixels[index].a) pixels[index] = color;
                }
            }
        }
    }

    private sealed class ImpactWave : PixelEffect
    {
        private const int Width = 896, Height = 448, Floor = 100;
        private const float Ppu = 1f / BladeSweep.Step;
        private static readonly Color32 White = new Color32(255, 255, 244, 255);
        private static readonly Color32 Gold = new Color32(255, 211, 76, 245);
        private static readonly Color32 Amber = new Color32(255, 90, 16, 175);
        private static readonly Color32 Ice = new Color32(105, 250, 255, 245);
        private static readonly Color32 Blue = new Color32(12, 144, 239, 175);
        private int lastFrame = -1;

        public ImpactWave(Transform parent, int layer, int bodyOrder)
            : base("Mantis impact", parent, layer, bodyOrder - 1, Width, Height, Ppu, new Vector2(0.5f, Floor / (float)Height)) { }

        public void Draw(Vector3 center, float radius, float time, bool landing, bool warning = false)
        {
            renderer.enabled = warning || time < 1f;
            if (!renderer.enabled) return;
            renderer.transform.position = center;
            int frame = warning ? -2 : Mathf.FloorToInt(time * 32f);
            if (!warning && lastFrame == frame) return;
            lastFrame = frame;
            System.Array.Clear(pixels, 0, pixels.Length);
            int reach = Mathf.RoundToInt(radius * Ppu);
            if (warning)
            {
                Ring(reach, 2, true, 0f);
            }
            else
            {
                float t = (frame + 0.5f) / 32f;
                float spread = 1f - Mathf.Pow(1f - t, 4f);
                int front = Mathf.RoundToInt(Mathf.Lerp(30f, reach, spread));
                int thickness = Mathf.RoundToInt((landing ? 12f : 15f) * (1f - t)) + 1;
                Ring(front, thickness, landing, t);
                if (t > 0.08f)
                {
                    float delay = Mathf.InverseLerp(0.08f, 1f, t);
                    int echo = Mathf.RoundToInt(reach * 0.79f * (1f - Mathf.Pow(1f - delay, 3f)));
                    Ring(Mathf.Max(12, echo), thickness / 2 + 1, !landing, delay);
                }
                if (!landing)
                {
                    BladeSurge(front, t);
                    SkyBlades(t);
                }
                Eruption(reach, t, landing);
                if (landing) Fracture(t);
            }
            renderer.color = new Color(1f, 1f, 1f, warning ? time : 1f - Mathf.SmoothStep(0f, 1f, (time - 0.38f) / 0.62f));
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        // Draw the near and far edges separately so the wave curls up on its outer lip.
        private void Ring(int radius, int thickness, bool warm, float t)
        {
            Color32 hot = warm ? Gold : Ice;
            Color32 glow = warm ? Amber : Blue;
            for (int x = -radius; x <= radius; x++)
            {
                float u = x / (float)radius;
                float arc = Mathf.Sqrt(1f - u * u);
                int h = Mathf.RoundToInt(radius * 0.18f * arc);
                float crest = Mathf.Sin(17f * u + 4f * t) + 0.6f * Mathf.Cos(39f * u - 7f * t);
                int band = Mathf.Max(1, Mathf.RoundToInt(thickness * Mathf.Min(1f, arc * 3f) * (0.74f + 0.28f * crest)));
                for (int side = -1; side <= 1; side += 2)
                {
                    int edge = side * h;
                    for (int j = -band; j <= 3 * band; j++)
                    {
                        float v = j / (float)band;
                        Color32 c = v < 0 ? glow : v < 0.24f ? White : v < 0.68f ? hot : glow;
                        if (v < 0) c.a = (byte)(95f * (1f + v));
                        if (v > 0.68f) c.a = (byte)(165f * (3f - v) / 2.32f);
                        Put(x, edge - side * j, c);
                    }
                    if (arc > 0.25f && crest * side > 0.35f)
                    {
                        Put(x, edge + side * (band + 2), hot);
                        Put(x, edge + side * (band + 3), glow);
                    }
                }
            }
        }

        // Two curved pressure fronts climb away from the strike. The trailing edge
        // lifts off the floor after the tips reach their full height.
        private void SkyBlades(float t)
        {
            float head = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 0.36f), 2f);
            float tail = Mathf.SmoothStep(0f, 1f, (t - 0.23f) / 0.68f);
            if (head <= tail) return;
            for (int blade = 0; blade < 2; blade++)
            {
                int height = blade == 0 ? 312 : 205;
                float reach = blade == 0 ? 244f : 338f;
                for (int y = Mathf.CeilToInt(height * tail); y <= height * head; y++)
                {
                    float u = y / (float)height;
                    float along = (u - tail) / (head - tail);
                    float taper = Mathf.Sin(Mathf.PI * along);
                    int edge = Mathf.RoundToInt(reach * (u + 0.31f * Mathf.Sin(Mathf.PI * u)) + 96f * t);
                    int width = 1 + Mathf.RoundToInt((blade == 0 ? 48f : 23f) * taper * (1f - t));
                    for (int j = -6; j <= width; j++)
                    {
                        float v = j / (float)width;
                        Color32 color = j < 0 ? Blue : v < 0.12f ? White : v < 0.32f ? Ice : Blue;
                        float alpha = j < 0 ? (7 + j) * 0.08f : 1f - v * v;
                        color.a = (byte)(color.a * alpha * (blade == 0 ? 1f : 0.72f));
                        Put(edge - j, y, color);
                        Put(j - edge, y, color);
                    }
                    if (taper > 0.45f)
                    {
                        int rim = edge + Mathf.RoundToInt(16f * taper);
                        Put(rim, y, Ice);
                        Put(-rim, y, Ice);
                    }
                }
            }
        }

        // A white-hot horizontal front splits into blue filaments as the blade hits.
        private void BladeSurge(int front, float t)
        {
            if (t >= 0.69f) return;
            float power = 1f - Mathf.SmoothStep(0f, 1f, (t - 0.18f) / 0.51f);
            for (int side = -1; side <= 1; side += 2)
            {
                for (int x = 0; x <= front; x++)
                {
                    float u = x / (float)front;
                    float taper = Mathf.Sin(u * Mathf.PI);
                    int h = Mathf.RoundToInt(power * (2f + 9f * taper));
                    for (int y = -h; y <= h; y++)
                    {
                        Color32 c = Mathf.Abs(y) <= 1 ? White : Mathf.Abs(y) <= h / 3 ? Ice : Blue;
                        c.a = (byte)(c.a * power * (1f - Mathf.Abs(y) / (h + 1f)));
                        Put(side * x, y + 2, c);
                    }

                    float crest = Mathf.Sin(11f * u + side * 2f - t * 13f) + 0.45f * Mathf.Sin(31f * u + t * 9f);
                    int arc = 2 + Mathf.RoundToInt(taper * (20f + 8f * crest) * power);
                    for (int j = -2; j <= 2; j++)
                    {
                        Color32 c = j == 0 ? White : Mathf.Abs(j) == 1 ? Ice : Blue;
                        c.a = (byte)(c.a * power);
                        Put(side * x, arc + j, c);
                    }
                }
            }
        }

        // Stable trajectories keep the shards attached to the same blast across frames.
        private void Eruption(int reach, float t, bool warm)
        {
            var random = new System.Random(213);
            Color32 hot = warm ? Gold : Ice;
            Color32 glow = warm ? Amber : Blue;
            float scale = warm ? 1f : 0.96f;
            for (int i = 0; i < 94; i++)
            {
                int side = i % 2 == 0 ? 1 : -1;
                float age = t * (1.3f + (float)random.NextDouble() * 1.5f);
                float distance = 0.28f + 0.72f * (float)random.NextDouble();
                float lift = random.Next(32, 195) * scale * (1.25f - distance);
                float length = i % 4 < 2 ? 0.66f : 0.25f;
                if (age >= 1f) continue;
                float travel = 1f - (1f - age) * (1f - age);
                float dx = reach * distance * travel;
                float dy = lift * (3.5f * age * (1f - age));
                float tail = length * (1f - age);
                int steps = Mathf.CeilToInt(Mathf.Max(dx, dy) * tail) + 1;
                for (int j = 0; j <= steps; j++)
                {
                    float u = j / (float)steps;
                    int x = side * Mathf.RoundToInt(36f * scale + dx * (1f - u * tail));
                    int y = Mathf.RoundToInt(dy * (1f - u * tail) - u * u * tail * 10f);
                    int width = Mathf.RoundToInt((i % 4 < 2 ? 7f : 2f) * scale * (1f - age) * u);
                    for (int k = -width; k <= width; k++)
                        Put(x, y + k, k == 0 && u < 0.7f ? White : k < 0 ? glow : hot);
                }
            }
        }

        // Surface fractures and fragments stay visual only, above the platform collider.
        private void Fracture(float t)
        {
            var shadow = new Color32(27, 14, 25, 255);
            var rust = new Color32(127, 61, 39, 255);
            var rim = new Color32(255, 183, 90, 255);
            int extent = Mathf.RoundToInt(Mathf.Min(1f, t * 5f) * 194);
            for (int side = -1; side <= 1; side += 2)
            {
                int depth = 0;
                for (int x = 0; x < extent; x++)
                {
                    depth += ((x / 9 + (side + 1)) % 5 < 2 ? 1 : -1);
                    depth = Mathf.Clamp(depth, 0, 16);
                    int y = -11 - depth;
                    for (int k = 0; k < 5; k++)
                        Put(side * x, y - k, k == 0 ? rim : shadow);
                    if (x % 37 == 19)
                        for (int k = 0; k < 21; k++)
                        {
                            int branch = side * (x + k / 2 + (k > 10 ? 10 - k : 0));
                            Put(branch, y - k, shadow);
                            Put(branch + 1, y - k, shadow);
                        }
                }
                for (int j = 0; j < 12; j++)
                {
                    float age = t * (1.15f + (j * 7 % 11) * 0.09f);
                    if (age >= 1f) continue;
                    float angle = (j + age * 11f) * side;
                    float c = Mathf.Cos(angle), s = Mathf.Sin(angle);
                    int x = side * Mathf.RoundToInt(20f + j * 4f + age * (60 + j * 17));
                    int y = Mathf.RoundToInt((55 + (j * 31 % 83)) * 3f * age * (1f - age)) - 8;
                    int size = 3 + j % 5;
                    for (int u = -size; u <= size; u++)
                    for (int v = -size; v <= size; v++)
                    {
                        float a = u * c - v * s, b = u * s + v * c;
                        if (Mathf.Abs(a) + Mathf.Abs(b) * 0.45f > size || Mathf.Abs(b) > size * 0.67f) continue;
                        Put(x + u, y + v, b > size * 0.34f ? rim : a < 0f ? rust : shadow);
                    }
                }
            }
        }

        private void Put(int x, int y, Color32 color)
        {
            x += Width / 2;
            y += Floor;
            if ((uint)x >= Width || (uint)y >= Height) return;
            int index = y * Width + x;
            if (color.a >= pixels[index].a) pixels[index] = color;
        }
    }

    private void CreateTitles()
    {
        var overlay = new BossIntroOverlay(view.transform, titleSprite, "Mantis cinematic overlay", "Blade Mantis nameplate");
        shade = overlay.Shade;
        topBar = overlay.TopBar;
        bottomBar = overlay.BottomBar;
        title = overlay.Title;
        CreateReveal((RectTransform)title.transform);
    }
}
