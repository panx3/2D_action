using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;
using UnityEngine.UI;

/// <summary>Scene単位の演出。共有アセットを書き換えず、OFF/破棄時は自分の変更だけを復元する。</summary>
[DisallowMultipleComponent, DefaultExecutionOrder(900)]
public sealed class ScreenVisualController : MonoBehaviour
{
    private static readonly int SunsetContrastId = Shader.PropertyToID("_SV_SunsetContrast");
    private static readonly int DirectSunlightId = Shader.PropertyToID("_SV_DirectSunlight");
    private static readonly int SunlightSheltersId = Shader.PropertyToID("_SV_SunlightShelters");
    private static readonly int SolidSilhouetteId = Shader.PropertyToID("_SolidSilhouette");
    private static readonly int SunId = Shader.PropertyToID("_SV_Sun");
    private static readonly int DepthId = Shader.PropertyToID("_SV_Depth");
    private static readonly int SpriteUvId = Shader.PropertyToID("_SV_SpriteUV");
    public bool visualsEnabled = true;
    public ScreenVisualProfile profile;
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Shader spriteLightingShader;
    [SerializeField] private Shader vignetteShader;
    [SerializeField] private Material particleMaterial;
    [SerializeField] private Shader localGlowShader;
    [SerializeField] private Material petalMaterial;
    [SerializeField] private Stage2IndustrialFixtures industrialFixtures;
    [SerializeField] private Renderer[] environmentLightReceivers = System.Array.Empty<Renderer>();
    [SerializeField] private SpriteRenderer sunsetPillar;
    [SerializeField] private SpriteRenderer sunsetAirship;
    [SerializeField] private Shader foregroundSoftShader;
    [SerializeField] private SpriteRenderer[] daylightAnchors = System.Array.Empty<SpriteRenderer>();

    private sealed class Binding
    {
        public Renderer renderer;
        public Material original, visual;
        public ParallaxBackgroundLayer parallax;
        public Stage2ChimneySmoke chimneySmoke;
        public bool background;
        public bool foreground;
    }
    private readonly List<Binding> bindings = new List<Binding>();
    private readonly Dictionary<(Material original, int layer, bool environmentReceiver, bool actor, bool playerBody), Material> litMaterials = new();
    private readonly HashSet<Renderer> registered = new HashSet<Renderer>();
    private readonly List<Renderer> scanBuffer = new List<Renderer>();
    private readonly List<GameObject> roots = new List<GameObject>();
    private readonly Vector4[] lightPositions = new Vector4[8];
    private readonly Vector4[] lightColors = new Vector4[8];
    private readonly Vector4[] lightMasks = new Vector4[8];
    private readonly ScreenLocalLight2D[] selectedLights = new ScreenLocalLight2D[8];
    private readonly float[] lightDistances = new float[8];
    private ScreenVisualProfile fallback;
    private Canvas vignetteCanvas;
    private Image vignetteImage;
    private Material vignetteMaterial;
    private Material frameLensMaterial;
    private ParticleSystem particles;
    private float nextScan;
    private bool ownsScene;
    private Gradient particleGradient;
    private float lastParticleOpacity = -1;
    private Color lastParticleColor;
    private Vector2 lastParticleArea;
    private Material localGlowMaterial;
    private Sprite localGlowSprite;
    private AmbientPetalField petalField;
    private AmbientPetalField foregroundPetalField;
    private AmbientPetalField farPetalField;
    private ScreenVisualDaylight daylight;
    private IndustrialAtmosphereField industrialField;
    private Stage2SunFlare sunFlare;
    private Stage2SunShadows sunShadows;
    private float shipCover;
    private float surfaceSunsetContrast;
    private Stage2FactorySequence factory;
    private Color districtTone = Color.white;
    private static readonly int DistrictId = Shader.PropertyToID("_SV_District");
    private static readonly int PowerId = Shader.PropertyToID("_SV_WindowPower");
    private float surfaceDirectSunlight;
    private float playerSunsetTint;
    private int sunlightShelterCount;
    private readonly Vector4[] sunlightShelters = new Vector4[6];

    public ScreenVisualProfile Settings
    {
        get
        {
            if (profile != null) return profile;
            if (fallback == null)
            {
                fallback = ScriptableObject.CreateInstance<ScreenVisualProfile>();
                fallback.hideFlags = HideFlags.HideAndDontSave;
            }
            return fallback;
        }
    }
    public int ActiveLightCount { get; private set; }
    public int ParticleCount => particles != null ? particles.particleCount : 0;
    public int BoundRendererCount => bindings.Count;
    public Camera TargetCamera => targetCamera;
    public int VisiblePetalCount => petalField != null ? petalField.VisibleCount : 0;
    public int VisibleForegroundPetalCount => foregroundPetalField != null ? foregroundPetalField.VisibleCount : 0;
    public bool IsDioramaActive => isActiveAndEnabled && visualsEnabled && Settings.diorama.enabled;

    private void OnEnable()
    {
        // Additive scenes may each own a controller, but never duplicate an owner within a scene.
        foreach (ScreenVisualController other in FindObjectsByType<ScreenVisualController>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            if (other != this && other.isActiveAndEnabled && other.gameObject.scene == gameObject.scene)
            { enabled = false; return; }
        ownsScene = true;
        if (spriteLightingShader == null) spriteLightingShader = Shader.Find("IronBallGirl/Screen Visual Sprite");
        if (vignetteShader == null) vignetteShader = Shader.Find("IronBallGirl/Screen Visual Vignette");
        if (localGlowShader == null) localGlowShader = Shader.Find("IronBallGirl/Screen Visual Glow");
    }

    private void Start()
    {
        factory = GetComponent<Stage2FactorySequence>();
        if (factory != null)
            sunShadows = Stage2SunShadows.Create(this, environmentLightReceivers);
        RefreshBindings();
        CreateVignette();
        CreateParticles();
        if (petalMaterial != null)
        {
            petalField = new AmbientPetalField(transform, petalMaterial);
            foregroundPetalField = new AmbientPetalField(transform, petalMaterial, true);
        }
        if (localGlowShader != null && localGlowShader.isSupported)
        {
            localGlowMaterial = new Material(localGlowShader) { hideFlags = HideFlags.HideAndDontSave };
            localGlowSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.one * 0.5f, Texture2D.whiteTexture.width, 0, SpriteMeshType.FullRect);
            localGlowSprite.hideFlags = HideFlags.HideAndDontSave;
        }
        ApplyNow();
    }

    private void LateUpdate()
    {
        if (targetCamera == null || !targetCamera.isActiveAndEnabled)
        {
            Camera candidate = Camera.main;
            if (candidate != null && candidate.gameObject.scene == gameObject.scene) targetCamera = candidate;
        }
        // Reuse the lists; this also picks up spawned enemies/debris without per-frame scene searches.
        if (Time.unscaledTime >= nextScan)
        {
            nextScan = Time.unscaledTime + 2;
            RefreshBindings();
        }
        ApplyNow();
    }

    public void RefreshBindings()
    {
        if (!Application.isPlaying || !ownsScene) return;
        int playerLayer = LayerMask.NameToLayer("player");
        int enemyLayer = LayerMask.NameToLayer("Enemy");
        var industrialAir = Settings.industrialAir;
        bool directSunlight = industrialAir != null && industrialAir.enabled && industrialAir.directSunlight > 0;
        roots.Clear();
        gameObject.scene.GetRootGameObjects(roots);
        foreach (GameObject root in roots)
        {
            scanBuffer.Clear();
            root.GetComponentsInChildren(true, scanBuffer);
            foreach (Renderer r in scanBuffer)
            {
                if (r == null || registered.Contains(r) || !(r is SpriteRenderer || r is TilemapRenderer)) continue;
                Material original = r.sharedMaterial;
                if (original == null || original.shader == null) continue;
                if (r is SpriteRenderer foreground && foreground.GetComponent<ForegroundElement>() != null &&
                    foreground.sprite != null && !foreground.sprite.packed && foregroundSoftShader != null &&
                    foregroundSoftShader.isSupported && foreground.GetComponentInParent<Canvas>() == null &&
                    foreground.GetComponentInParent<Collider2D>() == null && foreground.GetComponentInChildren<Collider2D>(true) == null)
                {
                    var soft = new Material(original) { shader = foregroundSoftShader, hideFlags = HideFlags.HideAndDontSave };
                    SetSpriteUv(soft, foreground.sprite);
                    bindings.Add(new Binding { renderer = r, original = original, visual = soft, foreground = true });
                    registered.Add(r);
                    continue;
                }
                var parallax = r.GetComponent<ParallaxBackgroundLayer>();
                bool environmentReceiver = System.Array.IndexOf(environmentLightReceivers, r) >= 0;
                bool sunlitUnlitSprite = directSunlight && environmentReceiver && r is SpriteRenderer &&
                    original.shader.name == "Unlit/Transparent";
                bool solidSprite = original.shader == spriteLightingShader && original.HasProperty(SolidSilhouetteId) &&
                    original.GetFloat(SolidSilhouetteId) > 0.5f;
                if (parallax == null && original.shader.name != "Sprites/Default" &&
                    !sunlitUnlitSprite && !solidSprite &&
                    !(original.shader.name == "IronBallGirl/Ground Tile Seam" && r.GetComponent<GroundTileSeamBlender>() != null)) continue;
                if (parallax != null && original.shader.name != "IronBallGirl/Background Aerial Perspective") continue;
                if (r.GetComponentInParent<Canvas>() != null) continue;
                // Runtime copies inherit the source material; the source owner updates these itself.
                if (r.gameObject.hideFlags != HideFlags.None) continue;
                Material visual;
                if (parallax != null)
                {
                    visual = new Material(original) { hideFlags = HideFlags.HideAndDontSave, name = original.name + " (Screen Visual)" };
                    if (r is SpriteRenderer sprite && sprite.sprite != null && !sprite.sprite.packed)
                        SetSpriteUv(visual, sprite.sprite);
                }
                else
                {
                    if (spriteLightingShader == null || !spriteLightingShader.isSupported) continue;
                    int layer = r.gameObject.layer;
                    bool actor = r is SpriteRenderer && (layer == playerLayer || layer == enemyLayer ||
                        r.GetComponentInParent<Player>(true) != null || r.GetComponentInParent<EnemyHealth>(true) != null);
                    bool playerBody = actor && r.TryGetComponent<Player>(out var player) && r == player.BodySprite;
                    var key = (original, layer, environmentReceiver, actor, playerBody);
                    if (!litMaterials.TryGetValue(key, out visual))
                    {
                        visual = new Material(original) { shader = spriteLightingShader, hideFlags = HideFlags.HideAndDontSave, name = original.name + " (Screen Light)" };
                        visual.SetFloat("_SV_Layer", layer);
                        visual.SetFloat("_SV_ActorToneReceiver", actor ? 1 : 0);
                        visual.SetFloat("_SV_EnvironmentReceiver", environmentReceiver ? 1 : 0);
                        if (environmentReceiver || playerBody) ApplySurfaceSunset(visual, playerBody);
                        litMaterials.Add(key, visual);
                    }
                }
                bindings.Add(new Binding
                {
                    renderer = r, original = original, visual = visual, parallax = parallax, background = parallax != null,
                    chimneySmoke = parallax != null ? r.GetComponent<Stage2ChimneySmoke>() : null
                });
                registered.Add(r);
            }
        }
    }

    public void ApplyNow()
    {
        if (!Application.isPlaying || !ownsScene) return;
        var p = Settings;
        bool active = isActiveAndEnabled && visualsEnabled;
        bool diorama = active && p.diorama.enabled;
        float master = diorama ? p.diorama.masterStrength : 0;
        float depthQuality = p.quality == ScreenVisualProfile.Quality.Low ? 0 : p.quality == ScreenVisualProfile.Quality.Medium ? 0.65f : 1;
        float foregroundBlur = p.blur.backgroundBlurEnabled ? p.diorama.foregroundBlur * master * depthQuality : 0;
        float foregroundDarkening = p.diorama.foregroundDarkening * master;
        var air = p.industrialAir;
        bool industrial = active && air != null && air.enabled;
        Vector4 sun = industrial ? Stage2SunFlare.SunPosition(targetCamera) : Vector4.zero;
        float sunsetContrast = industrial ? Mathf.Clamp01(air.sunsetContrast) * Mathf.Clamp01(air.sunsetStrength) : 0;
        bool useDrift = industrial && air.driftMaterial != null && air.driftMaterial.shader.isSupported;
        if (industrialFixtures != null) industrialFixtures.Apply(useDrift, useDrift ? air.driftMaterial : null);
        bool running = industrial && factory != null && factory.isActiveAndEnabled;
        if (running) factory.Present(targetCamera, industrialFixtures, useDrift ? air.driftMaterial : null);
        else if (factory != null) factory.Hide();
        float cover = running && sunFlare != null ? sunFlare.AirshipCover : 0;
        SetSurfaceSunset(sunsetContrast, industrial ? air : null, running ? factory.Tone : Color.white, cover);
        if (sunShadows != null)
            sunShadows.SetSun(targetCamera, running ? sun.w * surfaceDirectSunlight * (1 - cover) : 0);
        bool background = active && (diorama || p.atmosphere.atmosphereEnabled || p.atmosphere.fogEnabled ||
            p.blur.backgroundBlurEnabled || p.blur.peripheralBlurEnabled || p.lighting.enabled || p.parallaxEnabled || industrial);
        for (int i = bindings.Count - 1; i >= 0; i--)
        {
            Binding b = bindings[i];
            if (b.renderer == null)
            {
                if (b.background || b.foreground) DestroyOwned(b.visual);
                registered.Remove(b.renderer);
                bindings.RemoveAt(i);
                continue;
            }
            bool use = b.foreground ? diorama : b.background ? background : active && p.lighting.enabled;
            // Feedback/animation may temporarily replace a material. Respect that owner.
            Material current = b.renderer.sharedMaterial;
            if (use && current == b.original) b.renderer.sharedMaterial = b.visual;
            else if (!use && current == b.visual) b.renderer.sharedMaterial = b.original;
            if (b.foreground && use)
                b.visual.SetVector(DepthId, new Vector4(1, foregroundBlur, foregroundDarkening, 0));
            else if (b.parallax != null)
            {
                if (b.chimneySmoke != null)
                    b.chimneySmoke.SetDrawing(industrial && b.renderer.sharedMaterial == b.visual, b.visual, running ? factory.Smoke : 1);
                var layer = FindLayer(p, b.parallax.name);
                b.visual.SetVector(PowerId, running && layer != null && !layer.sunsetSky ? factory.WindowPower : Vector4.zero);
                b.parallax.SetVisualScrollFactor(active && p.parallaxEnabled && layer != null && layer.overrideScrollFactor ? (float?)layer.scrollFactor : null);
                ConfigureBackground(b, p, layer, active, industrial, sunsetContrast, sun, diorama, master * depthQuality);
            }
        }
        ApplyLights(p, active);
        ApplyVignette(p, active);
        ApplyParticles(p, active && !useDrift);
        if (sun.z > 0 && air.lensFlare > 0 && air.sunsetStrength > 0 &&
            air.lensFlareMaterial != null && air.lensFlareMaterial.shader.isSupported)
        {
            if (sunFlare == null) sunFlare = Stage2SunFlare.Create(transform, sunsetPillar, sunsetAirship);
            sunFlare.SetView(targetCamera, sun, air.lensFlareMaterial, Mathf.Clamp01(air.lensFlare) * Mathf.Clamp01(air.sunsetStrength),
                Mathf.Clamp01(air.directSunlight));
        }
        else if (sunFlare != null) sunFlare.Hide();
        if (useDrift && industrialField == null) industrialField = new IndustrialAtmosphereField(transform);
        if (industrialField != null)
        {
            if (useDrift) industrialField.Tick(targetCamera, air, p.quality, sunsetContrast, running ? factory : null);
            else industrialField.Hide();
        }
        if (petalField != null) petalField.Tick(targetCamera, p.petals, p.quality, active, Time.deltaTime);
        if (foregroundPetalField != null)
            foregroundPetalField.Tick(targetCamera, p.foregroundPetals, p.quality, active, Time.deltaTime, foregroundBlur, foregroundDarkening);
        if (diorama && p.diorama.farPetals.enabled && petalMaterial != null && farPetalField == null)
            farPetalField = new AmbientPetalField(transform, petalMaterial, far: true);
        if (farPetalField != null)
            farPetalField.Tick(targetCamera, p.diorama.farPetals, p.quality, diorama && master > 0, Time.deltaTime,
                p.blur.backgroundBlurEnabled ? p.diorama.farBackgroundBlur * master * depthQuality * 0.3f : 0);
        if (diorama && (p.diorama.godRaysEnabled || p.diorama.daylightSurfaceStrength > 0) &&
            daylight == null && daylightAnchors.Length > 0 && localGlowSprite != null &&
            p.diorama.godRayShader != null && p.diorama.godRayShader.isSupported)
            daylight = new ScreenVisualDaylight(transform, daylightAnchors, p.diorama.godRayShader, localGlowSprite);
        daylight?.Apply(p.diorama, master, p.lighting.enabled);
        Shader.SetGlobalFloat("_SV_Time", Time.time);
    }

    private static ScreenVisualProfile.LayerSettings FindLayer(ScreenVisualProfile p, string name)
    {
        if (p.layers == null) return null;
        foreach (var l in p.layers) if (l != null && l.layerName == name) return l;
        return null;
    }

    private void SetSurfaceSunset(float contrast, ScreenVisualProfile.IndustrialAirSettings air, Color tone, float cover)
    {
        float direct = air != null ? Mathf.Clamp01(air.directSunlight) : 0;
        float tint = air != null ? Mathf.Clamp01(air.playerSunsetTint) * direct : 0;
        var shelters = air?.sunlightShelters;
        int count = direct > 0 && shelters != null ? Mathf.Min(shelters.Length, sunlightShelters.Length) : 0;
        bool changed = surfaceSunsetContrast != contrast || surfaceDirectSunlight != direct ||
            playerSunsetTint != tint || sunlightShelterCount != count || districtTone != tone || shipCover != cover;
        shipCover = cover;
        for (int i = 0; i < count; i++)
        {
            if (sunlightShelters[i] == shelters[i]) continue;
            sunlightShelters[i] = shelters[i];
            changed = true;
        }
        if (!changed) return;
        surfaceSunsetContrast = contrast;
        districtTone = tone;
        surfaceDirectSunlight = direct;
        playerSunsetTint = tint;
        sunlightShelterCount = count;
        foreach (var binding in litMaterials)
            if (binding.Key.environmentReceiver || binding.Key.playerBody)
                ApplySurfaceSunset(binding.Value, binding.Key.playerBody);
    }

    private void ApplySurfaceSunset(Material visual, bool playerBody)
    {
        visual.SetFloat(SunsetContrastId, surfaceSunsetContrast);
        visual.SetVector(DistrictId, districtTone);
        visual.SetVector(DirectSunlightId, new Vector4(surfaceDirectSunlight, sunlightShelterCount, playerBody ? playerSunsetTint : 0, shipCover));
        if (sunlightShelterCount > 0) visual.SetVectorArray(SunlightSheltersId, sunlightShelters);
    }

    private void ConfigureBackground(Binding b, ScreenVisualProfile p, ScreenVisualProfile.LayerSettings l, bool active,
        bool industrial, float sunsetContrast, Vector4 sun, bool diorama, float depthStrength)
    {
        Material m = b.visual;
        bool known = l != null;
        float depth = known ? Mathf.Clamp01(l.depthFactor) : 0;
        bool tone = active && p.parallaxEnabled && known;
        float blur = active && known && p.quality != ScreenVisualProfile.Quality.Low ? 1 : 0;
        float quality = p.quality == ScreenVisualProfile.Quality.Medium ? 0.5f : 1;
        var a = p.atmosphere;
        float far = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.45f, 1, depth));
        float grade = diorama ? p.diorama.masterStrength * far : 0;
        m.SetFloat("_SV_Active", active ? 1 : 0);
        m.SetFloat("_SV_Layer", b.renderer.gameObject.layer);
        Color tint = tone ? l.colorTint : Color.white;
        m.SetColor("_SV_Tint", known && !l.sunsetSky ? tint * districtTone : tint);
        m.SetFloat("_SV_FarExposure", Mathf.Lerp(1, p.diorama.farBackgroundExposure, grade));
        m.SetVector("_SV_Tone", new Vector4((tone ? l.contrast : 1) * Mathf.Lerp(1, p.diorama.farBackgroundContrast, grade),
            (tone ? l.saturation : 1) * Mathf.Lerp(1, p.diorama.farBackgroundSaturation, grade),
            active && a.atmosphereEnabled ? a.distanceFade * depth : 0, known ? l.lightingInfluence : 0));
        m.SetVector("_SV_Blur", new Vector4(!diorama && p.blur.backgroundBlurEnabled && known ? p.blur.blurStrength * l.blurStrength * blur * quality : 0,
            p.blur.blurRadius, !diorama && p.blur.peripheralBlurEnabled && known ? p.blur.peripheralBlurStrength * l.blurStrength * blur * quality : 0, p.blur.peripheralBlurRange));
        m.SetFloat("_SV_DepthBlur", diorama && p.blur.backgroundBlurEnabled && known && b.renderer is SpriteRenderer sprite && sprite.sprite != null && !sprite.sprite.packed
            ? Mathf.Lerp(p.diorama.midBackgroundBlur, p.diorama.farBackgroundBlur, far) * l.blurStrength * depthStrength : 0);
        m.SetVector("_SV_Fog", new Vector4(active && a.fogEnabled && known ? a.fogOpacity * l.fogInfluence : 0,
            a.fogVariation, a.fogScrollSpeed.x, a.fogScrollSpeed.y));
        m.SetColor("_SV_Atmosphere", a.atmosphereColor);
        m.SetColor("_SV_FogColor", a.fogColor);
        m.SetVector("_SV_Sunset", industrial && known
            ? new Vector4(p.industrialAir.sunsetStrength * l.sunsetInfluence, l.sunsetSky ? 1 : 0, sunsetContrast,
                Mathf.Clamp01(p.industrialAir.directSunlight))
            : Vector4.zero);
        if (industrial && known) m.SetVector(SunId, sun);
    }

    private static void SetSpriteUv(Material material, Sprite sprite)
    {
        Rect rect = sprite.textureRect;
        Texture2D texture = sprite.texture;
        material.SetVector(SpriteUvId, new Vector4((rect.xMin + 0.5f) / texture.width, (rect.yMin + 0.5f) / texture.height,
            (rect.xMax - 0.5f) / texture.width, (rect.yMax - 0.5f) / texture.height));
    }

    private void ApplyLights(ScreenVisualProfile p, bool active)
    {
        bool use = active && p.lighting.enabled;
        bool diorama = active && p.diorama.enabled;
        bool localLights = use && p.lighting.localLightsEnabled;
        float bloom = diorama ? (p.diorama.bloomEnabled ? p.diorama.bloomIntensity * p.diorama.masterStrength : 0) : (localLights ? 1 : 0);
        Shader.SetGlobalFloat("_SV_ShadowStrength", use && diorama ? p.diorama.shadowStrength * p.diorama.masterStrength : 0);
        Shader.SetGlobalFloat("_SV_LightingEnabled", use ? 1 : 0);
        Color ambient = p.lighting.ambientColor * Mathf.Clamp(p.lighting.ambientIntensity, 0.5f, 1.5f);
        Shader.SetGlobalVector("_SV_Ambient", new Vector4(ambient.r, ambient.g, ambient.b, 1));
        Color tone = p.lighting.worldToneColor;
        float toneLuminance = Mathf.Max(0.001f, tone.r * 0.2126f + tone.g * 0.7152f + tone.b * 0.0722f);
        Shader.SetGlobalVector("_SV_WorldTone", new Vector4(tone.r / toneLuminance,
            tone.g / toneLuminance, tone.b / toneLuminance, Mathf.Clamp01(p.lighting.worldToneStrength)));
        Shader.SetGlobalFloat("_SV_WorldSaturation", Mathf.Clamp01(p.lighting.worldSaturation));
        Shader.SetGlobalFloat("_SV_ActorToneOnly", p.lighting.worldToneActorsOnly ? 1 : 0);
        int max = p.quality == ScreenVisualProfile.Quality.Low ? 2 : p.quality == ScreenVisualProfile.Quality.Medium ? 4 : 8;
        int count = 0;
        Vector2 cameraPosition = targetCamera != null ? (Vector2)targetCamera.transform.position : Vector2.zero;
        if (localLights || bloom > 0)
        foreach (ScreenLocalLight2D light in ScreenLocalLight2D.Active)
        {
            if (light == null || !light.EmitsLight || light.gameObject.scene != gameObject.scene || light.intensity <= 0) continue;
            if (!localLights && (!light.glowEnabled || light.glowIntensity <= 0 || light.Strength < p.diorama.bloomThreshold)) continue;
            float d = Mathf.Max(0, Vector2.Distance(cameraPosition, light.transform.position) - light.radius);
            if (targetCamera != null && d > targetCamera.orthographicSize * (1 + targetCamera.aspect)) continue;
            int slot = count;
            while (slot > 0 && lightDistances[slot - 1] > d) slot--;
            if (slot >= max) continue;
            int last = Mathf.Min(count, max - 1);
            for (int j = last; j > slot; j--) { selectedLights[j] = selectedLights[j - 1]; lightDistances[j] = lightDistances[j - 1]; }
            selectedLights[slot] = light; lightDistances[slot] = d; count = Mathf.Min(count + 1, max);
        }
        // Background sprites never receive environment-only lights. Keep the same indices
        // for mixed sets, but skip the entire loop when all selected lamps are scenery-only.
        int backgroundLightCount = 0;
        for (int i = 0; i < count; i++)
        {
            var light = selectedLights[i];
            if (!light.environmentOnly) backgroundLightCount = i + 1;
            Vector3 pos = light.transform.position;
            lightPositions[i] = new Vector4(pos.x, pos.y, Mathf.Max(0.01f, light.radius), Mathf.Max(0.25f, light.falloff));
            Color c = light.color * light.Strength;
            lightColors[i] = new Vector4(c.r, c.g, c.b, 1);
            uint mask = unchecked((uint)light.targetLayers.value);
            lightMasks[i] = new Vector4(mask & 65535, mask >> 16, light.environmentOnly ? 1 : 0, 0);
            light.UpdateGlow(localGlowMaterial, localGlowSprite,
                diorama && light.Strength < p.diorama.bloomThreshold ? 0 : bloom);
        }
        ActiveLightCount = localLights ? count : 0;
        foreach (ScreenLocalLight2D light in ScreenLocalLight2D.Active)
        {
            if (light == null || light.gameObject.scene != gameObject.scene) continue;
            bool selected = false;
            for (int i = 0; i < count; i++) if (selectedLights[i] == light) { selected = true; break; }
            if (!selected) light.SetGlowVisible(false);
        }
        Shader.SetGlobalInt("_SV_LightCount", ActiveLightCount);
        Shader.SetGlobalInt("_SV_BackgroundLightCount", localLights ? backgroundLightCount : 0);
        Shader.SetGlobalVectorArray("_SV_LightPositions", lightPositions);
        Shader.SetGlobalVectorArray("_SV_LightColors", lightColors);
        Shader.SetGlobalVectorArray("_SV_LightMasks", lightMasks);
    }

    private void CreateVignette()
    {
        if (vignetteShader == null || !vignetteShader.isSupported) return;
        var go = new GameObject("Screen Visual Vignette", typeof(RectTransform), typeof(Canvas));
        go.hideFlags = HideFlags.DontSave;
        go.transform.SetParent(transform, false);
        vignetteCanvas = go.GetComponent<Canvas>();
        vignetteCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        vignetteCanvas.sortingOrder = 50; // HP=100 / StageIntro=400. Also survives the existing CRT canvas conversion.
        var imageGo = new GameObject("Vignette", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageGo.transform.SetParent(go.transform, false);
        RectTransform rect = (RectTransform)imageGo.transform;
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one; rect.offsetMin = rect.offsetMax = Vector2.zero;
        vignetteImage = imageGo.GetComponent<Image>();
        vignetteImage.raycastTarget = false;
        vignetteMaterial = new Material(vignetteShader) { hideFlags = HideFlags.HideAndDontSave };
        vignetteImage.material = vignetteMaterial;
    }

    private void ApplyVignette(ScreenVisualProfile p, bool active)
    {
        if (vignetteCanvas == null) return;
        var lens = p.diorama;
        bool lensReady = targetCamera != null && lens.frameLensShader != null && lens.frameLensShader.isSupported;
        bool useLens = active && lens.enabled && lens.frameLensEnabled && lensReady && lens.masterStrength > 0 &&
            (lens.frameSoftness > 0 || lens.frameFalloff > 0);
        if (lensReady && (vignetteCanvas.renderMode != RenderMode.ScreenSpaceCamera || vignetteCanvas.worldCamera != targetCamera))
        {
            vignetteCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            vignetteCanvas.worldCamera = targetCamera;
            vignetteCanvas.planeDistance = targetCamera.nearClipPlane + 0.01f;
            vignetteCanvas.sortingLayerID = TiltShiftFilterController.ScreenSortingLayerId;
        }
        if (useLens)
        {
            if (frameLensMaterial == null || frameLensMaterial.shader != lens.frameLensShader)
            {
                DestroyOwned(frameLensMaterial);
                frameLensMaterial = new Material(lens.frameLensShader) { hideFlags = HideFlags.HideAndDontSave };
            }
            if (vignetteImage.material != frameLensMaterial) vignetteImage.material = frameLensMaterial;
            frameLensMaterial.SetVector("_Lens", new Vector4(lens.frameSoftness * lens.masterStrength,
                lens.frameFalloff * lens.masterStrength, targetCamera.aspect, 0));
            vignetteCanvas.enabled = true;
            return;
        }
        if (vignetteImage.material != vignetteMaterial) vignetteImage.material = vignetteMaterial;
        vignetteCanvas.enabled = active && p.vignette.enabled && p.vignette.intensity > 0;
        if (vignetteCanvas.renderMode == RenderMode.ScreenSpaceCamera && targetCamera != null)
            vignetteCanvas.worldCamera = targetCamera;
        vignetteMaterial.SetColor("_Color", p.vignette.color);
        vignetteMaterial.SetVector("_Vignette", new Vector4(p.vignette.intensity, p.vignette.smoothness, p.vignette.roundness,
            targetCamera != null ? targetCamera.aspect : (float)Screen.width / Mathf.Max(1, Screen.height)));
    }

    private void CreateParticles()
    {
        if (particleMaterial == null) return;
        var go = new GameObject("Screen Visual Ambient Dust") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(transform, false);
        particles = go.AddComponent<ParticleSystem>();
        particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = particles.main;
        main.playOnAwake = false; main.loop = true; main.maxParticles = 96;
        main.duration = 10; main.prewarm = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(7, 13);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        main.startSpeed = 0;
        var shape = particles.shape; shape.enabled = true; shape.shapeType = ParticleSystemShapeType.Box;
        var velocity = particles.velocityOverLifetime; velocity.enabled = true; velocity.space = ParticleSystemSimulationSpace.World;
        var noise = particles.noise; noise.enabled = true; noise.strength = 0.08f; noise.frequency = 0.2f; noise.scrollSpeed = 0.08f;
        var sheet = particles.textureSheetAnimation; sheet.enabled = true; sheet.numTilesX = 2; sheet.numTilesY = 2;
        sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0); sheet.startFrame = new ParticleSystem.MinMaxCurve(0, 1);
        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = particleMaterial; renderer.sortingOrder = -700;
        particleGradient = new Gradient();
    }

    private void ApplyParticles(ScreenVisualProfile p, bool active)
    {
        if (particles == null) return;
        var a = p.atmosphere;
        bool use = active && a.particleEnabled && targetCamera != null && a.particleDensity > 0 && a.particleOpacity > 0;
        if (!use)
        {
            if (particles.isPlaying || particles.particleCount > 0) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return;
        }
        Vector3 cameraPosition = targetCamera.transform.position;
        Vector3 center = new Vector3(cameraPosition.x, cameraPosition.y, 2);
        if ((particles.transform.position - center).sqrMagnitude > 1600) particles.Clear();
        particles.transform.position = center;
        var main = particles.main;
        // Atlas UVs now crop the transparent padding. Keep the visible fleck readable
        // at wide/portrait views without turning it into a large foreground sprite.
        float worldPerPixel = targetCamera.orthographicSize * 2 / Mathf.Max(1, targetCamera.pixelHeight);
        // The cropped cell still includes satellites and irregular edges: a 6-10px
        // quad gives the actual main fleck about 3-6px, rather than another 1px speck.
        float visibleSize = Mathf.Clamp(a.particleSize, worldPerPixel * 6, worldPerPixel * 10);
        main.startSize = new ParticleSystem.MinMaxCurve(visibleSize * 0.75f, visibleSize * 1.25f);
        var emission = particles.emission;
        float q = p.quality == ScreenVisualProfile.Quality.Low ? 0.2f : p.quality == ScreenVisualProfile.Quality.Medium ? 0.5f : 1;
        emission.rateOverTime = a.particleDensity * q;
        Vector2 area = new Vector2(targetCamera.orthographicSize * targetCamera.aspect * 2.4f, targetCamera.orthographicSize * 2.4f);
        if (area != lastParticleArea)
        { var shape = particles.shape; shape.scale = new Vector3(area.x, area.y, 0.1f); lastParticleArea = area; }
        var velocity = particles.velocityOverLifetime;
        velocity.x = new ParticleSystem.MinMaxCurve(a.particleSpeed * 0.2f, a.particleSpeed);
        velocity.y = new ParticleSystem.MinMaxCurve(-a.particleSpeed * 0.15f, a.particleSpeed * 0.4f);
        velocity.z = new ParticleSystem.MinMaxCurve(0, 0);
        if (lastParticleOpacity != a.particleOpacity || lastParticleColor != a.particleColor)
        {
            // Only allocate gradient keys when the Inspector values change.
            particleGradient.SetKeys(new[] { new GradientColorKey(a.particleColor, 0), new GradientColorKey(a.particleColor, 1) },
                new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(a.particleOpacity, 0.2f), new GradientAlphaKey(a.particleOpacity, 0.75f), new GradientAlphaKey(0, 1) });
            var colors = particles.colorOverLifetime; colors.enabled = true; colors.color = particleGradient;
            lastParticleColor = a.particleColor; lastParticleOpacity = a.particleOpacity;
        }
        if (!particles.isPlaying) particles.Play();
    }

    private void OnDisable()
    {
        if (!ownsScene) return;
        if (industrialFixtures != null) industrialFixtures.Apply(false, null);
        if (factory != null) factory.Hide();
        RestoreBindings();
        Shader.SetGlobalFloat("_SV_LightingEnabled", 0);
        Shader.SetGlobalFloat("_SV_ShadowStrength", 0);
        Shader.SetGlobalInt("_SV_LightCount", 0);
        Shader.SetGlobalInt("_SV_BackgroundLightCount", 0);
        foreach (ScreenLocalLight2D light in ScreenLocalLight2D.Active)
            if (light != null && light.gameObject.scene == gameObject.scene) light.SetGlowVisible(false);
        if (vignetteCanvas != null) vignetteCanvas.enabled = false;
        if (particles != null) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (petalField != null) petalField.Hide();
        if (foregroundPetalField != null) foregroundPetalField.Hide();
        farPetalField?.Hide();
        daylight?.Hide();
        if (industrialField != null) industrialField.Hide();
        if (sunFlare != null) sunFlare.Hide();
        if (sunShadows != null) sunShadows.SetSun(null, 0);
    }

    private void RestoreBindings()
    {
        foreach (Binding b in bindings)
        {
            if (b.renderer != null && b.renderer.sharedMaterial == b.visual) b.renderer.sharedMaterial = b.original;
            if (b.parallax != null) b.parallax.SetVisualScrollFactor(null);
            if (b.chimneySmoke != null) b.chimneySmoke.SetDrawing(false);
        }
    }
    private void OnDestroy()
    {
        RestoreBindings();
        foreach (Binding b in bindings) if (b.background || b.foreground) DestroyOwned(b.visual);
        foreach (Material m in litMaterials.Values) DestroyOwned(m);
        DestroyOwned(vignetteMaterial);
        DestroyOwned(frameLensMaterial);
        DestroyOwned(localGlowMaterial);
        DestroyOwned(localGlowSprite);
        if (vignetteCanvas != null) DestroyOwned(vignetteCanvas.gameObject);
        if (particles != null) DestroyOwned(particles.gameObject);
        DestroyOwned(fallback);
        if (petalField != null) petalField.Dispose();
        if (foregroundPetalField != null) foregroundPetalField.Dispose();
        farPetalField?.Dispose();
        daylight?.Dispose();
        if (industrialField != null) industrialField.Dispose();
        if (sunFlare != null) DestroyOwned(sunFlare.gameObject);
        if (sunShadows != null) DestroyOwned(sunShadows.gameObject);
    }
    private static void DestroyOwned(Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
    }
}
