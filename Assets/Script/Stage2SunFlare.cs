using UnityEngine;
using UnityEngine.Rendering;

/// <summary>既存の夕日の手前にレンズ反射を描き、柱と気球船で太陽が隠れる量を反映する。</summary>
[DefaultExecutionOrder(1300)] // Sample the airship after its parallax and lens-size updates.
internal sealed class Stage2SunFlare : MonoBehaviour
{
    private const float SunViewportX = 0.857f;
    private const float SunViewportY = 0.53f;
    private const float SunRadiusInViewHeight = 0.065f;
    private const float FlareBandHeight = 0.24f;
    private const float SoftGlareBandHeight = 0.54f;
    private static readonly int SourceId = Shader.PropertyToID("_Source");
    private static readonly int BandId = Shader.PropertyToID("_Band");
    private static readonly Vector2[] Samples =
    {
        Vector2.zero, new(0.65f, 0), new(-0.65f, 0), new(0, 0.65f), new(0, -0.65f),
        new(0.46f, 0.46f), new(-0.46f, 0.46f), new(0.46f, -0.46f), new(-0.46f, -0.46f)
    };

    private Camera targetCamera;
    private SpriteRenderer pillar, airship;
    private MeshRenderer flareRenderer;
    private Mesh mesh;
    private MaterialPropertyBlock properties;
    private Vector4 sun;
    private float intensity;
    private float directSunlight;
    internal float AirshipCover { get; private set; }

    internal static Vector4 SunPosition(Camera camera)
    {
        if (camera == null || !camera.isActiveAndEnabled || !camera.orthographic) return Vector4.zero;
        // PixelPerfectCamera updates the view matrix in OnPreCull. Keep the disk in viewport units.
        float exposure = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-9, -2, camera.transform.position.y));
        return new Vector4(SunViewportX, SunViewportY, SunRadiusInViewHeight, exposure);
    }

    internal static Stage2SunFlare Create(Transform parent, SpriteRenderer pillar, SpriteRenderer airship)
    {
        var root = new GameObject("Stage2 Sun Flare") { layer = parent.gameObject.layer, hideFlags = HideFlags.DontSave };
        root.transform.SetParent(parent, false);
        var flare = root.AddComponent<Stage2SunFlare>();
        flare.pillar = pillar;
        flare.airship = airship;
        flare.flareRenderer = root.AddComponent<MeshRenderer>();
        flare.flareRenderer.sortingOrder = -980; // Draw in the sky, so the city silhouettes also cover the flare.
        flare.flareRenderer.shadowCastingMode = ShadowCastingMode.Off;
        flare.flareRenderer.receiveShadows = false;
        flare.flareRenderer.lightProbeUsage = LightProbeUsage.Off;
        flare.flareRenderer.enabled = false;
        flare.properties = new MaterialPropertyBlock();
        flare.mesh = new Mesh { name = "Stage2 Sun Flare", hideFlags = HideFlags.HideAndDontSave };
        flare.mesh.vertices = new Vector3[] { new(-0.5f, -0.5f), new(-0.5f, 0.5f), new(0.5f, 0.5f), new(0.5f, -0.5f) };
        flare.mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
        flare.mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        flare.mesh.RecalculateBounds();
        root.AddComponent<MeshFilter>().sharedMesh = flare.mesh;
        return flare;
    }

    internal void SetView(Camera camera, Vector4 position, Material material, float strength, float sunlight)
    {
        targetCamera = camera;
        sun = position;
        intensity = strength;
        directSunlight = sunlight;
        flareRenderer.sharedMaterial = material;
        enabled = true;
    }

    private void LateUpdate()
    {
        AirshipCover = 0;
        if (targetCamera == null || !targetCamera.isActiveAndEnabled)
        {
            flareRenderer.enabled = false;
            return;
        }

        // Match the upcoming pixel snap after camera shake, without using last frame's view matrix.
        Transform lens = targetCamera.transform;
        Vector3 origin = lens.position;
        if (targetCamera.TryGetComponent<UnityEngine.U2D.PixelPerfectCamera>(out var pixels) && pixels.isActiveAndEnabled)
            origin = pixels.RoundToPixel(origin);
        float height = targetCamera.orthographicSize * 2;
        float width = height * targetCamera.aspect;
        float depth = Vector3.Dot(transform.position - origin, lens.forward);
        Vector3 center = origin + lens.forward * depth + lens.up * ((sun.y - 0.5f) * height);
        Vector3 position = center + lens.right * ((sun.x - 0.5f) * width);
        float strength = sun.w * intensity;
        if (depth <= 0 || strength <= 0.001f)
        {
            flareRenderer.enabled = false;
            return;
        }

        var stone = new Silhouette(pillar, targetCamera, false);
        var ship = new Silhouette(airship, targetCamera, true);
        float coreVisible = Transmission(position, stone, ship);
        float visibility = coreVisible;
        float covered = ship.Coverage(position);
        for (int i = 1; i < Samples.Length; i++)
        {
            Vector2 point = (Vector2)position + Samples[i] * (sun.z * height);
            visibility += Transmission(point, stone, ship);
            covered += ship.Coverage(point);
        }
        AirshipCover = covered / Samples.Length * sun.w;
        strength *= visibility / Samples.Length * Mathf.Lerp(0.16f, 1, coreVisible);
        if (strength <= 0.001f)
        {
            flareRenderer.enabled = false;
            return;
        }

        // Sample the finished world silhouettes before drawing lens reflections under the HUD.
        float bandHeight = directSunlight > 0 ? SoftGlareBandHeight : FlareBandHeight;
        flareRenderer.sortingOrder = directSunlight > 0 ? 900 : -980;
        float bandY = sun.y - bandHeight * 0.5f;
        transform.SetPositionAndRotation(center, lens.rotation);
        Vector3 parentScale = transform.parent.lossyScale;
        transform.localScale = new Vector3(width / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
            height * bandHeight / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)), 1);
        properties.SetVector(SourceId, new Vector4(sun.x, sun.y, strength, targetCamera.aspect));
        properties.SetVector(BandId, new Vector4(bandY, bandHeight, directSunlight, sun.z));
        flareRenderer.SetPropertyBlock(properties);
        flareRenderer.enabled = true;
    }

    internal void Hide()
    {
        AirshipCover = 0;
        enabled = false;
        flareRenderer.enabled = false;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }

    private static float Transmission(Vector2 point, in Silhouette stone, in Silhouette ship) =>
        (1 - stone.Coverage(point)) * (1 - ship.Coverage(point));

    // Approximate the opaque profiles of two known sprites in local space, including the pillar's rotation.
    private readonly struct Silhouette
    {
        private readonly Matrix4x4 toLocal;
        private readonly Bounds bounds;
        private readonly float opacity;
        private readonly bool ship;
        private readonly bool flipX, flipY;

        internal Silhouette(SpriteRenderer sprite, Camera camera, bool isShip)
        {
            this = default;
            if (sprite == null || !sprite.enabled || !sprite.gameObject.activeInHierarchy || sprite.sprite == null ||
                sprite.forceRenderingOff || (camera.cullingMask & (1 << sprite.gameObject.layer)) == 0) return;

            toLocal = sprite.transform.worldToLocalMatrix;
            bounds = sprite.sprite.bounds;
            opacity = sprite.color.a;
            flipX = sprite.flipX;
            flipY = sprite.flipY;
            ship = isShip;
        }

        internal float Coverage(Vector2 world)
        {
            if (opacity <= 0 || bounds.size.x <= 0 || bounds.size.y <= 0) return 0;
            Vector3 p = toLocal.MultiplyPoint3x4(world);
            var uv = new Vector2(((flipX ? -p.x : p.x) - bounds.min.x) / bounds.size.x,
                ((flipY ? -p.y : p.y) - bounds.min.y) / bounds.size.y);
            if (!ship) return opacity * RectangularCoverage(uv, new Vector2(0.18f, 0.01f), new Vector2(0.81f, 0.985f));

            Vector2 envelope = new Vector2((uv.x - 0.51f) / 0.49f, (uv.y - 0.69f) / 0.31f);
            float balloon = 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(0.86f, 1.12f, envelope.sqrMagnitude));
            float gondola = RectangularCoverage(uv, new Vector2(0.14f, 0.045f), new Vector2(0.91f, 0.40f));
            return opacity * Mathf.Max(balloon, gondola);
        }

        private static float RectangularCoverage(Vector2 p, Vector2 min, Vector2 max)
        {
            float edge = Mathf.Min(Mathf.Min(p.x - min.x, max.x - p.x), Mathf.Min(p.y - min.y, max.y - p.y));
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.035f, 0.045f, edge));
        }
    }
}
