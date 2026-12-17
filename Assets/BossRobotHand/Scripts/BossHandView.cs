using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace BossRobotHand
{
    public sealed class BossHandView : MonoBehaviour
    {
        public enum Signal { Normal, Telegraph, Attack, Damage, Enraged, Disabled, Custom }
        public enum RenderSize { Px64 = 64, Px128 = 128, Px256 = 256, Px512 = 512, Px1024 = 1024 }
        public enum Palette { Original, Colors16 = 16, Colors32 = 32, Colors64 = 64, Colors128 = 128 }

        [Serializable]
        public struct Style
        {
            public RenderSize resolution;
            [Range(0, 5)] public int shades;
            public Palette palette;
            public bool ambientOcclusion, steppedFaces;
            [Range(0, 1)] public float aoStrength, depthShade;

            public Style WithoutSurfaceEffects()
            {
                Style result = this;
                result.ambientOcclusion = result.steppedFaces = false;
                result.depthShade = 0;
                return result;
            }

            public bool UsesSurface => (ambientOcclusion && aoStrength > 0) || depthShade > 0 || steppedFaces;

            public static Style Standard => new Style { resolution = RenderSize.Px1024 };
        }

        [Serializable]
        public struct OutlineSettings
        {
            public const int MaxWidth = 8;

            public bool enabled, silhouette, occlusion;
            [ColorUsage(false)] public Color silhouetteColor, occlusionColor;
            [Range(0, MaxWidth)] public float silhouetteWidth, occlusionWidth;
            [Range(0, 1)] public float silhouetteOpacity, occlusionOpacity;
            [Tooltip("Minimum depth jump in capture-camera world units.")]
            [Range(.015f, .25f)] public float depthThreshold;
            [Range(0, 1)] public float sensitivity;

            public bool UsesOcclusion => enabled && occlusion && occlusionWidth > 0 && occlusionOpacity > 0;

        }

        public const string CaptureLayer = "BossHandCapture";
        private static readonly HashSet<int> Slots = new HashSet<int>();
        private static readonly int SignalColor = Shader.PropertyToID("_SignalColor");
        private static readonly int CoreSignalColor = Shader.PropertyToID("_CoreSignalColor");
        private static readonly int Strength = Shader.PropertyToID("_Strength");
        private static readonly int HandPart = Shader.PropertyToID("_HandPart");
        private static readonly int SilhouetteInk = Shader.PropertyToID("_SilhouetteInk");
        private static readonly int OcclusionInk = Shader.PropertyToID("_OcclusionInk");
        private static readonly int Shades = Shader.PropertyToID("_Shades");
        private static readonly int PaletteLevels = Shader.PropertyToID("_PaletteLevels");
        private static readonly int SurfaceData = Shader.PropertyToID("_SurfaceData");
        private static readonly int SurfaceControls = Shader.PropertyToID("_SurfaceControls");
        private static readonly int EdgeControls = Shader.PropertyToID("_EdgeControls");
        private static readonly Vector3 Center = new Vector3(0, 1.40f, 0);
        private const float CameraRadius = 2.2f;

        [SerializeField] private BossHandRig model;
        [SerializeField] private Shader stylize;
        [SerializeField] private Shader composite;
        public Style style;
        public OutlineSettings outline;
        public Camera PresentationCamera { private get; set; }
        public Vector3 orientation;
        public bool mirrored;
        public Signal signal;
        public Color customColor;
        [Range(0, 4)] public float intensity;
        [Range(0, 16)] public float blinkHz;
        [Range(0, 1)] public float wristEmission;
        [Range(0, 1)] public float palmEmission;
        [Range(0, 1)] public float fingerEmission;
        public string sortingLayer = "Default";
        public int orderInLayer;
        [Min(.1f)] public float displaySize = 4.4f;

        private struct Emitter { public MeshRenderer renderer; public int material, group, part; }
        private readonly List<Emitter> emitters = new List<Emitter>(17);
        private GameObject stage, card;
        private Camera capture;
        private RenderTexture raw, output, surfaceData;
        private Shader surfaceDataShader;
        private Material post, surface;
        private MaterialPropertyBlock signalBlock;
        private Vector3 lastSignalRgb = new Vector3(-1, -1, -1);
        private Vector3 lastPower = new Vector3(-1, -1, -1);
        private Color? lastCoreColor;
        public Color? CoreColorOverride { get; set; }
        private MeshRenderer cardRenderer;
        private int slot = -1;

        public BossHandRig Rig { get; private set; }
        public RenderTexture Output => output;

        public void Configure(BossHandRig source, Shader processor, Shader display)
        {
            model = source;
            stylize = processor;
            composite = display;
        }

        private void Awake() => ApplyRenderSettings(BossHandRenderPreset.LoadDefault());

        public void ApplyRenderSettings(BossHandRenderPreset.Settings settings)
        {
            style = settings.style;
            outline = settings.outline;
            signal = settings.signal;
            customColor = settings.customColor;
            intensity = settings.intensity;
            blinkHz = settings.blinkHz;
            wristEmission = settings.emissions.x;
            palmEmission = settings.emissions.y;
            fingerEmission = settings.emissions.z;
        }

        private void OnEnable()
        {
            if (!model)
            {
                var asset = Resources.Load<GameObject>("BossRobotHand");
                if (asset) model = asset.GetComponent<BossHandRig>();
            }
            int layer = LayerMask.NameToLayer(CaptureLayer);
            bool valid = RequireInitialization(model,
                "Rig is missing. Check the import of Resources/BossRobotHand.glb and its BossHandRig component.");
            if (model)
            {
                valid &= RequireInitialization(model.animator && model.openClip && model.gripClip,
                    "The Rig is missing its Animator, Open clip, or Grip clip.");
                valid &= RequireInitialization(model.joints != null && model.joints.Length == 15 &&
                    !Array.Exists(model.joints, joint => !joint.pivot),
                    $"The Rig requires 15 assigned joint pivots (found {model.joints?.Length ?? 0} entries).");
            }
            valid &= RequireInitialization(stylize && stylize.isSupported,
                stylize ? "Pixel shader is not supported." : "Pixel shader is missing.");
            valid &= RequireInitialization(composite && composite.isSupported,
                composite ? "Composite shader is not supported." : "Composite shader is missing.");
            valid &= RequireInitialization(layer >= 0, "BossHandCapture layer is not registered.");
            if (!valid)
            {
                enabled = false;
                return;
            }

            slot = 0;
            while (!Slots.Add(slot)) slot++;
            stage = new GameObject($"Boss Hand Capture {slot}");
            SceneManager.MoveGameObjectToScene(stage, gameObject.scene);
            stage.transform.position = new Vector3(4096 + 12 * slot, 4096, 0);
            Rig = Instantiate(model, stage.transform);
            foreach (Transform t in Rig.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
            var cameraObject = new GameObject("Capture Camera");
            cameraObject.transform.SetParent(stage.transform, false);
            cameraObject.transform.localPosition = new Vector3(0, 0, -5f);
            capture = cameraObject.AddComponent<Camera>();
            capture.enabled = false;
            capture.orthographic = true;
            capture.orthographicSize = CameraRadius;
            capture.clearFlags = CameraClearFlags.SolidColor;
            capture.backgroundColor = Color.clear;
            capture.cullingMask = 1 << layer;
            capture.nearClipPlane = .1f;
            capture.farClipPlane = 10f;
            capture.allowMSAA = false;
            capture.allowHDR = false;
            capture.useOcclusionCulling = false;
            capture.renderingPath = RenderingPath.Forward;

            surfaceDataShader = Resources.Load<Shader>("BossHandSurfaceData");
            post = new Material(stylize);
            surface = new Material(composite);
            card = GameObject.CreatePrimitive(PrimitiveType.Quad);
            card.name = "2D Hand";
            card.layer = gameObject.layer;
            card.transform.SetParent(transform, false);
            Destroy(card.GetComponent<Collider>());
            cardRenderer = card.GetComponent<MeshRenderer>();
            cardRenderer.sharedMaterial = surface;
            cardRenderer.shadowCastingMode = ShadowCastingMode.Off;
            cardRenderer.receiveShadows = false;

            signalBlock = new MaterialPropertyBlock();
            foreach (var render in Rig.GetComponentsInChildren<MeshRenderer>())
            {
                int part = PartId(render.name);
                signalBlock.Clear();
                signalBlock.SetFloat(HandPart, part);
                render.SetPropertyBlock(signalBlock);
                Material[] shared = render.sharedMaterials;
                for (int i = 0; i < shared.Length; i++)
                {
                    if (shared[i].name != "Signal Emission") continue;
                    int group = render.name == "Wrist" ? 0 : render.name == "Palm" ? 1 : 2;
                    emitters.Add(new Emitter { renderer = render, material = i, group = group, part = part });
                }
            }

            lastSignalRgb = lastPower = new Vector3(-1, -1, -1);
            lastCoreColor = null;
            Rig.Sample(Rig.openClip, 0);
        }

        private static int PartId(string meshName)
        {
            int separator = meshName.IndexOf('_');
            string part = separator >= 0 ? meshName.Substring(0, separator) : meshName;
            switch (part)
            {
                case "Thumb": return 2;
                case "Index": return 3;
                case "Middle": return 4;
                case "Ring": return 5;
                case "Little": return 6;
                default: return 1; // Palm and wrist share the base.
            }
        }

        private bool RequireInitialization(bool condition, string message)
        {
            if (!condition)
                Debug.LogError($"Boss Hand initialization failed: {message}", this);
            return condition;
        }

        private void LateUpdate() => RenderFrame(Time.unscaledTime);

        public void RenderFrame(float time)
        {
            if (!capture) return;
            ApplyCapturePose();
            card.transform.localScale = Vector3.one * displaySize;
            cardRenderer.sortingLayerName = sortingLayer;
            cardRenderer.sortingOrder = orderInLayer;
            RenderCapture(time);
        }

        public void ApplyCapturePose()
        {
            Quaternion rotation = Quaternion.Euler(orientation);
            Vector3 scale = new Vector3(mirrored ? -1 : 1, 1, 1);
            Rig.transform.SetLocalPositionAndRotation(-(rotation * Vector3.Scale(Center, scale)), rotation);
            Rig.transform.localScale = scale;
        }

        // X/Y are on the display card in local units. Z is depth from the capture camera.
        public Matrix4x4 CaptureProjection(Transform part) =>
            Matrix4x4.Scale(new Vector3(displaySize / (2 * CameraRadius), displaySize / (2 * CameraRadius), 1))
            * capture.transform.worldToLocalMatrix * part.localToWorldMatrix;

        private void RenderCapture(float time)
        {
            int size = Mathf.Clamp((int)style.resolution, 64, 1024);
            if (!raw || raw.width != size)
            {
                capture.targetTexture = null;
                Release(ref raw);
                Release(ref output);
                raw = CreateTarget(size, 24, "Hand Capture");
                output = CreateTarget(size, 0, "Hand Output");
                capture.targetTexture = raw;
                surface.mainTexture = output;
            }

            UpdateSignal(time);
            UpdateOutline(size);
            post.SetFloat(Shades, style.shades);
            post.SetFloat(PaletteLevels, (int)style.palette / 4);
            capture.Render();
            CaptureSurface(size);
            Graphics.Blit(raw, output, post);
        }

        private void UpdateOutline(int size)
        {
            float exterior = outline.enabled && outline.silhouette && outline.silhouetteOpacity > 0
                ? outline.silhouetteWidth : 0;
            float interior = outline.UsesOcclusion ? outline.occlusionWidth : 0;
            if (exterior <= 0 && interior <= 0)
            {
                post.SetVector(EdgeControls, Vector4.zero);
                return;
            }

            if (!PresentationCamera) PresentationCamera = Camera.main;
            float texelsPerReferencePixel = 1;
            if (PresentationCamera)
            {
                Vector3 center = card.transform.position;
                Vector3 halfHeight = card.transform.TransformVector(Vector3.up * .5f);
                Vector2 top = PresentationCamera.WorldToScreenPoint(center + halfHeight);
                Vector2 bottom = PresentationCamera.WorldToScreenPoint(center - halfHeight);
                texelsPerReferencePixel = size * (Screen.height / 1080f) /
                    Mathf.Max(1, Vector2.Distance(top, bottom));
            }

            post.SetColor(SilhouetteInk, new Color(outline.silhouetteColor.r, outline.silhouetteColor.g,
                outline.silhouetteColor.b, Mathf.Clamp01(outline.silhouetteOpacity)));
            post.SetColor(OcclusionInk, new Color(outline.occlusionColor.r, outline.occlusionColor.g,
                outline.occlusionColor.b, Mathf.Clamp01(outline.occlusionOpacity)));
            post.SetVector(EdgeControls, new Vector4(
                OutlineTexels(exterior, texelsPerReferencePixel, .5f), OutlineTexels(interior, texelsPerReferencePixel, .75f),
                Mathf.Max(.015f, outline.depthThreshold), Mathf.Clamp01(outline.sensitivity)));
        }

        private static float OutlineTexels(float width, float texelsPerReferencePixel, float minimumPerPixel) =>
            width > 0 ? Mathf.Clamp(width * texelsPerReferencePixel, Mathf.Min(1, width * minimumPerPixel), OutlineSettings.MaxWidth) : 0;

        private void CaptureSurface(int size)
        {
            bool needed = (style.UsesSurface || outline.UsesOcclusion) && surfaceDataShader && surfaceDataShader.isSupported &&
                          SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            if (surfaceData && (!needed || surfaceData.width != size))
                Release(ref surfaceData);
            if (needed && !surfaceData)
                surfaceData = CreateTarget(size, 24, "Hand Depth and Normals", RenderTextureFormat.ARGBHalf);

            if (!surfaceData || !surfaceData.IsCreated())
            {
                post.SetTexture(SurfaceData, null);
                post.SetVector(SurfaceControls, Vector4.zero);
                return;
            }

            capture.targetTexture = surfaceData;
            try { capture.RenderWithShader(surfaceDataShader, string.Empty); }
            finally { capture.targetTexture = raw; }
            post.SetTexture(SurfaceData, surfaceData);
            post.SetVector(SurfaceControls, new Vector4(1, style.ambientOcclusion ? style.aoStrength : 0,
                style.depthShade, style.steppedFaces ? 1 : 0));
        }

        private void UpdateSignal(float time)
        {
            Color color = customColor;
            float power = intensity;
            switch (signal)
            {
                case Signal.Normal: color = new Color(.369f, .965f, .980f); break;
                case Signal.Telegraph: color = new Color(1f, .84f, .14f); break;
                case Signal.Attack: color = new Color(1f, .19f, .13f); break;
                case Signal.Damage: color = Color.white; break;
                case Signal.Enraged: color = new Color(1f, .15f, .12f); break;
                case Signal.Disabled: power = 0; break;
            }

            if (signal == Signal.Damage || signal == Signal.Enraged)
                power *= .15f + .85f * Mathf.PingPong(time * blinkHz * 2f, 1f);
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) color = color.linear;
            var rgb = new Vector3(color.r, color.g, color.b);
            var groupPower = new Vector3(wristEmission, palmEmission, fingerEmission) * power;
            if (rgb == lastSignalRgb && groupPower == lastPower && lastCoreColor == CoreColorOverride) return;
            lastSignalRgb = rgb;
            lastPower = groupPower;
            lastCoreColor = CoreColorOverride;
            Color coreColor = CoreColorOverride ?? Color.clear;
            coreColor.a = CoreColorOverride.HasValue ? 1 : 0;
            if (QualitySettings.activeColorSpace == ColorSpace.Linear) coreColor = coreColor.linear;
            signalBlock.SetVector(SignalColor, (Vector4)color);
            foreach (Emitter emitter in emitters)
            {
                // Per-material blocks override the renderer block on emissive submeshes.
                signalBlock.SetFloat(HandPart, emitter.part);
                signalBlock.SetFloat(Strength, groupPower[emitter.group]);
                signalBlock.SetVector(CoreSignalColor, emitter.group == 1 ? (Vector4)coreColor : Vector4.zero);
                emitter.renderer.SetPropertyBlock(signalBlock, emitter.material);
            }
        }

        private static RenderTexture CreateTarget(int size, int depth, string name,
            RenderTextureFormat format = RenderTextureFormat.ARGB32)
        {
            var texture = new RenderTexture(size, size, depth, format,
                format == RenderTextureFormat.ARGBHalf ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.Default)
            {
                name = name, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
                useMipMap = false, autoGenerateMips = false, antiAliasing = 1
            };
            texture.Create();
            return texture;
        }

        private static void Release(ref RenderTexture target)
        {
            if (!target) return;
            target.Release();
            Destroy(target);
            target = null;
        }

        private void OnDisable()
        {
            if (capture) capture.targetTexture = null;
            Release(ref raw);
            Release(ref output);
            Release(ref surfaceData);
            if (stage)
            {
                stage.SetActive(false);
                Destroy(stage);
            }
            if (card)
            {
                card.SetActive(false);
                Destroy(card);
            }
            if (surface) Destroy(surface);
            if (post) Destroy(post);
            if (slot >= 0) Slots.Remove(slot);
            slot = -1;
            emitters.Clear();
            Rig = null;
        }
    }
}
