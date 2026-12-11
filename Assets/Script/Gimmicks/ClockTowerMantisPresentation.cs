using UnityEngine;
using UnityEngine.UI;

/// <summary>カマキリの登場中だけ、画面の幕、火花、衝撃波、名乗りを描く。</summary>
[DisallowMultipleComponent]
public sealed class ClockTowerMantisPresentation : MonoBehaviour
{
    [SerializeField] private Sprite titleSprite;
    [SerializeField] private Material sparkMaterial;

    private static readonly Color Brass = new Color(1f, 0.65f, 0.21f);
    private static readonly Color Blade = new Color(0.65f, 0.93f, 1f);
    private readonly System.Random visualRandom = new System.Random(417);
    private GameObject view;
    private Image shade;
    private RectTransform topBar, bottomBar;
    private CanvasGroup title;
    private ParticleSystem sparks;
    private PixelRing innerRing, outerRing;
    private AudioSource rumble;
    private AudioClip warningClip;
    private GameBgmController bgm;
    private float elapsed;
    private float titleTime = -1f;
    private float shockTime;
    private float shockWidth;
    private float trailDelay;
    private Vector3 shockCenter;
    private Color shockColor;
    private bool active;

    internal void Begin(AudioSource effectsSource, int sortingLayer)
    {
        if (view == null) CreateEffects(effectsSource, sortingLayer);
        active = true;
        elapsed = trailDelay = 0f;
        titleTime = -1f;
        view.SetActive(true);
        title.alpha = 0f;
        bgm = GameBgmController.Instance;
        if (bgm != null) bgm.BeginPresentationDuck(this);
        rumble.Play();
        Burst(transform.position + Vector3.up * 5.7f, 66, Brass, 1.2f, rain: true);
    }

    internal void ShowWarning(float progress)
    {
        float pulse = 0.55f + 0.45f * Mathf.Sin(progress * Mathf.PI * 3f);
        innerRing.Draw(transform.position + Vector3.up * 0.12f, 0.75f + 2.1f * progress, 0.12f, Brass, pulse);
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
        titleTime = 0f;
        innerRing.Hide();
        Vector3 impact = transform.position + Vector3.up * 0.2f;
        Shock(impact, 9.4f, Brass);
        Burst(impact, 132, Brass, 1.8f);
        Burst(impact + Vector3.up, 42, Blade, 1.1f);
    }

    internal void Strike(Vector3 tip)
    {
        Shock(tip, 6.8f, Blade);
        Burst(tip, 91, Blade, 1.6f);
        Burst(tip + Vector3.down * 0.75f, 34, Brass, 1.25f);
    }

    internal void Tick(float deltaTime, float opacity)
    {
        if (!active) return;
        elapsed += deltaTime;
        float curtain = Mathf.SmoothStep(0f, 1f, elapsed / 0.46f) * opacity;
        shade.color = new Color(0.05f, 0.025f, 0.055f, Mathf.Lerp(0.10f, 0.42f, curtain) * opacity);
        topBar.anchorMin = new Vector2(0f, 1f - 0.105f * curtain);
        bottomBar.anchorMax = new Vector2(1f, 0.105f * curtain);

        if (titleTime >= 0f)
        {
            titleTime += deltaTime;
            float reveal = Mathf.SmoothStep(0f, 1f, (titleTime - 0.14f) / 0.28f);
            title.alpha = reveal * opacity;
            title.transform.localScale = Vector3.one * Mathf.Lerp(1.11f, 1f, reveal);
        }

        if (shockTime >= 0.8f) return;
        shockTime += deltaTime;
        float t = Mathf.Clamp01(shockTime / 0.8f);
        float spread = 1f - (1f - t) * (1f - t);
        outerRing.Draw(shockCenter, Mathf.Lerp(0.7f, shockWidth, spread), 0.19f, shockColor, 1f - t);
        innerRing.Draw(shockCenter, Mathf.Lerp(0.3f, shockWidth * 0.72f, spread), 0.10f, shockColor, 0.86f * (1f - t));
    }

    internal void End()
    {
        if (!active) return;
        active = false;
        if (bgm != null) bgm.EndPresentationDuck(this);
        rumble.Stop();
        sparks.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        innerRing.Hide();
        outerRing.Hide();
        view.SetActive(false);
    }

    private void OnDisable() => End();

    private void OnDestroy()
    {
        if (warningClip != null) Destroy(warningClip);
        innerRing?.Dispose();
        outerRing?.Dispose();
    }

    private void Shock(Vector3 point, float width, Color color)
    {
        shockCenter = point;
        shockWidth = width;
        shockColor = color;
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
                startSize = visualRandom.Next(2, 5) * 0.10f,
                startColor = Color.Lerp(color, Color.white, Range(0f, 0.66f))
            };
            sparks.Emit(spark, 1);
        }
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, (float)visualRandom.NextDouble());

    private void CreateEffects(AudioSource effectsSource, int sortingLayer)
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

        innerRing = new PixelRing("Inner pixel shockwave", view.transform, sortingLayer, 10);
        outerRing = new PixelRing("Outer pixel shockwave", view.transform, sortingLayer, 9);
        shockTime = 1f;

        warningClip = CreateWarning();
        rumble = view.AddComponent<AudioSource>();
        rumble.playOnAwake = false;
        rumble.clip = warningClip;
        rumble.volume = 0.67f;
        if (effectsSource != null) rumble.outputAudioMixerGroup = effectsSource.outputAudioMixerGroup;
        CreateTitles();
    }

    private sealed class PixelRing
    {
        private const int PixelsPerUnit = 8;
        private const int HalfWidth = 76;
        private const int HalfHeight = 20;
        private const int Width = HalfWidth * 2 + 1;
        private const int Height = HalfHeight * 2 + 1;
        private readonly Color32[] pixels = new Color32[Width * Height];
        private readonly SpriteRenderer renderer;
        private readonly Texture2D texture;
        private readonly Sprite sprite;
        private int lastRadius, lastThickness;

        public PixelRing(string name, Transform parent, int layer, int order)
        {
            texture = new Texture2D(Width, Height, TextureFormat.RGBA32, false)
            {
                name = name,
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };
            sprite = Sprite.Create(texture, new Rect(0f, 0f, Width, Height), new Vector2(0.5f, 0.5f),
                PixelsPerUnit, 0, SpriteMeshType.FullRect);
            renderer = new GameObject(name).AddComponent<SpriteRenderer>();
            renderer.transform.SetParent(parent, false);
            renderer.sprite = sprite;
            renderer.sortingLayerID = layer;
            renderer.sortingOrder = order;
            renderer.enabled = false;
        }

        public void Draw(Vector3 position, float radius, float width, Color color, float opacity)
        {
            renderer.enabled = opacity > 0f;
            if (!renderer.enabled) return;

            renderer.transform.position = new Vector3(Snap(position.x), Snap(position.y), position.z);
            color.a = opacity;
            renderer.color = color;

            int horizontal = Mathf.Clamp(Mathf.RoundToInt(radius * PixelsPerUnit), 2, HalfWidth);
            int thickness = Mathf.Max(1, Mathf.RoundToInt(width * PixelsPerUnit));
            if (horizontal == lastRadius && thickness == lastThickness) return;

            lastRadius = horizontal;
            lastThickness = thickness;
            Rasterize(horizontal, thickness);
        }

        private static float Snap(float position) => Mathf.Round(position * PixelsPerUnit) / PixelsPerUnit;

        private void Rasterize(int horizontal, int thickness)
        {
            System.Array.Clear(pixels, 0, pixels.Length);
            int vertical = Mathf.Clamp(Mathf.RoundToInt(horizontal * 0.24f), 2, HalfHeight);
            int innerVertical = Mathf.Max(1, vertical - thickness);
            var shell = new Color32(255, 255, 255, 255);
            var shade = new Color32(180, 180, 180, 255);
            for (int y = -vertical; y <= vertical; y++)
            {
                int outside = ExtentAt(y, horizontal, vertical);
                int inside = Mathf.Abs(y) < innerVertical ? ExtentAt(y, horizontal - thickness, innerVertical) + 1 : 0;
                int center = (HalfHeight + y) * Width + HalfWidth;
                for (int x = inside; x <= outside; x++)
                {
                    Color32 pixel = y < 0 && x < outside ? shade : shell;
                    pixels[center + x] = pixel;
                    pixels[center - x] = pixel;
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false);
        }

        private static int ExtentAt(int row, int width, int height)
        {
            float normalized = row / (float)height;
            return Mathf.RoundToInt(width * Mathf.Sqrt(Mathf.Max(0f, 1f - normalized * normalized)));
        }

        public void Hide() => renderer.enabled = false;

        public void Dispose()
        {
            Destroy(sprite);
            Destroy(texture);
        }
    }

    private void CreateTitles()
    {
        var overlay = new BossIntroOverlay(view.transform, titleSprite, "Mantis cinematic overlay", "Blade Mantis nameplate");
        shade = overlay.Shade;
        topBar = overlay.TopBar;
        bottomBar = overlay.BottomBar;
        title = overlay.Title;
    }

    private static AudioClip CreateWarning()
    {
        const int rate = 24000;
        var samples = new float[rate];
        var random = new System.Random(171);
        float noise = 0f;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            noise = Mathf.Lerp(noise, (float)random.NextDouble() * 2f - 1f, 0.065f);
            float envelope = Mathf.SmoothStep(0f, 1f, t * 5f) * Mathf.SmoothStep(1f, 0f, (t - 0.72f) / 0.28f);
            float throb = 0.58f + 0.42f * Mathf.Sin(2f * Mathf.PI * (3f * t + 3f * t * t));
            float drone = 0.30f * Mathf.Sin(2f * Mathf.PI * (46f * t + 10f * t * t));
            float metal = 0.13f * Mathf.Sin(2f * Mathf.PI * (91f * t + 43f * t * t) + 2f * noise);
            samples[i] = (drone + metal * throb + 0.34f * noise) * envelope;
        }
        var clip = AudioClip.Create("Mantis incoming rumble", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }
}
