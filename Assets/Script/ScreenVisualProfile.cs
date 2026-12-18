using System;
using UnityEngine;

[CreateAssetMenu(menuName = "鉄球少女/Screen Visual Profile")]
public sealed class ScreenVisualProfile : ScriptableObject
{
    public enum Quality { Low, Medium, High }
    public Quality quality = Quality.High;
    public DioramaSettings diorama = new DioramaSettings();
    public VignetteSettings vignette = new VignetteSettings();
    public BlurSettings blur = new BlurSettings();
    public AtmosphereSettings atmosphere = new AtmosphereSettings();
    [InspectorName("工場街の空気")] public IndustrialAirSettings industrialAir = new IndustrialAirSettings();
    [InspectorName("Background Petals")] public PetalSettings petals = new PetalSettings();
    public PetalSettings foregroundPetals = new PetalSettings
    {
        count = 4, sizePixels = 46, opacity = 0.35f, windSpeed = 1.3f, fallSpeed = 0.42f
    };
    public LightingSettings lighting = new LightingSettings();
    public bool parallaxEnabled = true;
    public LayerSettings[] layers = new LayerSettings[0];

    [Serializable] public sealed class DioramaSettings
    {
        [InspectorName("HD-2D Effect Enabled")] public bool enabled;
        [Range(0, 1)] public float masterStrength = 1;
        [Range(0, 1)] public float farBackgroundBlur = 0.68f;
        [Range(0, 1)] public float midBackgroundBlur = 0.28f;
        [Range(0, 1)] public float foregroundBlur = 0.85f;
        [Range(0, 1)] public float farBackgroundSaturation = 0.94f;
        [Range(0, 1)] public float farBackgroundContrast = 0.97f;
        [Range(0.5f, 1.15f)] public float farBackgroundExposure = 1f;
        [Range(0, 1)] public float foregroundDarkening = 0.12f;
        [Range(0, 1)] public float shadowStrength = 0.4f;
        [Range(0, 1), Tooltip("Amount of sunlight and tree shade applied to world sprites around daylight anchors.")]
        public float daylightSurfaceStrength;
        public bool godRaysEnabled;
        public Shader godRayShader;
        public Color lightColor = new Color(1, 0.89f, 0.67f, 1);
        [Range(0, 2)] public float intensity = 1;
        [Range(-80, 80), Tooltip("Degrees from straight down. Positive angles lean right.")]
        public float direction = 28;
        [Range(-1, 1), Tooltip("Where sunlight enters relative to the canopy center and its half-width.")]
        public float daylightOpening = -0.5f;
        [Range(0, 0.7f), Tooltip("Move the light entrance down into the canopy by this fraction of the sprite height.")]
        public float daylightCanopyInset;
        [Range(0, 0.5f)] public float opacity = 0.23f;
        public bool bloomEnabled = true;
        [Range(0, 2)] public float bloomIntensity = 0.9f;
        [Range(0, 2), Tooltip("Minimum intensity of a registered local emitter, independent of screen color.")]
        public float bloomThreshold = 0.12f;
        public Shader frameLensShader;
        public bool frameLensEnabled;
        [Range(0, 1)] public float frameSoftness = 0.35f;
        [Range(0, 1)] public float frameFalloff = 0.19f;
        public PetalSettings farPetals = new PetalSettings
        {
            count = 10, sizePixels = 17, opacity = 0.42f, windSpeed = 0.52f, fallSpeed = 0.17f, flutter = 0.46f
        };
    }

    [Serializable] public sealed class VignetteSettings
    {
        public bool enabled = true;
        [Range(0, 1)] public float intensity = 0.15f;
        [Range(0.05f, 1)] public float smoothness = 0.65f;
        [Range(0, 1)] public float roundness = 0.65f;
        public Color color = new Color(0.055f, 0.07f, 0.14f, 1);
    }
    [Serializable] public sealed class BlurSettings
    {
        [InspectorName("Depth Blur Enabled")] public bool backgroundBlurEnabled = true;
        [Range(0, 1)] public float blurStrength = 0.18f;
        [Range(0, 3)] public float blurRadius = 1;
        public bool peripheralBlurEnabled = true;
        [Range(0, 1)] public float peripheralBlurStrength = 0.12f;
        [Range(0.1f, 0.95f)] public float peripheralBlurRange = 0.6f;
    }
    [Serializable] public sealed class AtmosphereSettings
    {
        public bool atmosphereEnabled = true;
        public Color atmosphereColor = new Color(0.70f, 0.83f, 0.96f, 1);
        [Range(0, 1)] public float distanceFade = 0.12f;
        public bool fogEnabled = true;
        public Color fogColor = new Color(0.73f, 0.84f, 0.95f, 1);
        [Range(0, 0.3f)] public float fogOpacity = 0.045f;
        public Vector2 fogScrollSpeed = new Vector2(0.025f, 0.006f);
        [Range(0, 1)] public float fogVariation = 0.55f;
        public bool particleEnabled = true;
        [Range(0, 40)] public float particleDensity = 5;
        [Range(0, 1)] public float particleSpeed = 0.12f;
        [Range(0, 1)] public float particleOpacity = 0.48f;
        [Range(0.01f, 0.3f), Tooltip("希望ワールドサイズ。余白除去後の描画面を6〜10画面ピクセルに補正し、中心の絵柄を約3〜6ピクセルに保ちます。")]
        public float particleSize = 0.09f;
        public Color particleColor = Color.white;
    }
    [Serializable] public sealed class LightingSettings
    {
        public bool enabled = true;
        public bool localLightsEnabled = true;
        public Color ambientColor = new Color(0.96f, 0.98f, 1, 1);
        [Range(0.5f, 1.5f)] public float ambientIntensity = 1;
        [Tooltip("ワールドのSpriteに重ねる色調。UI・背景画像には適用しません。強さ0なら従来の色を維持します。")]
        public Color worldToneColor = Color.white;
        [Range(0f, 1f)] public float worldToneStrength;
        [Range(0f, 1f), Tooltip("ワールドのSpriteの彩度。1なら元の彩度を維持します。")]
        public float worldSaturation = 1f;
        [Tooltip("色調と彩度の補正をプレイヤー・敵のスプライトだけに適用します。")]
        public bool worldToneActorsOnly;
    }
    [Serializable] public sealed class IndustrialAirSettings
    {
        public bool enabled;
        public Material driftMaterial;
        [Range(0, 1)] public float sunsetStrength = 0.8f;
        [InspectorName("夕日の明暗"), Range(0, 1), Tooltip("日向と日陰の明暗差。0でも橙色の夕景は残ります。")]
        public float sunsetContrast;
        [InspectorName("夕日の直射と反射"), Range(0, 1)]
        public float directSunlight;
        [InspectorName("主人公の夕焼け色"), Range(0, 1), Tooltip("主人公に夕日の暖色を重ねます。建物の日陰では弱まります。")]
        public float playerSunsetTint;
        [InspectorName("建物の日陰"), Tooltip("ワールド座標の左下 XY、右上 ZW。先頭6区画まで夕日の直射を遮ります。")]
        public Vector4[] sunlightShelters = Array.Empty<Vector4>();
        [InspectorName("レンズフレア"), Range(0, 1), Tooltip("太陽が見えるときの反射光の強さ。0で反射光を消します。")]
        public float lensFlare;
        public Material lensFlareMaterial;
        [Range(0, 1)] public float steamOpacity = 0.37f;
        [Range(0, 1.5f)] public float particleDensity = 1;
    }
    [Serializable] public sealed class PetalSettings
    {
        public bool enabled;
        [Range(0, 48)] public int count = 28;
        [Range(6, 80)] public float sizePixels = 38;
        [Range(0, 1)] public float opacity = 0.95f;
        [Range(-3, 3)] public float windSpeed = 1.15f;
        [Range(0, 2)] public float fallSpeed = 0.35f;
        [Range(0, 2)] public float flutter = 0.65f;
        public Color color = Color.white;
    }
    [Serializable] public sealed class LayerSettings
    {
        [Tooltip("SceneのParallaxBackgroundLayerと同名。未登録の層は元の設定を保持。")]
        public string layerName;
        [Range(0, 1)] public float depthFactor = 0.5f;
        public bool overrideScrollFactor;
        [Range(0, 0.5f)] public float scrollFactor = 0.14f;
        public Color colorTint = Color.white;
        [Range(0.5f, 1.5f)] public float contrast = 1;
        [Range(0, 1.5f)] public float saturation = 1;
        [Range(0, 1)] public float blurStrength = 1;
        [Range(0, 1)] public float fogInfluence = 1;
        [Range(0, 1)] public float lightingInfluence = 0.1f;
        [Range(0, 1)] public float sunsetInfluence;
        public bool sunsetSky;
    }
}
