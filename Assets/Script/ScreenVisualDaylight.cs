using UnityEngine;

/// <summary>World-space sunlight and surface shading around the scene's trees.</summary>
internal sealed class ScreenVisualDaylight : System.IDisposable
{
    private static readonly int ColorId = Shader.PropertyToID("_LightColor");
    private static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    private static readonly int PatchesId = Shader.PropertyToID("_SV_DaylightPatches");
    private static readonly int GradeId = Shader.PropertyToID("_SV_DaylightGrade");
    private static readonly int GradeColorId = Shader.PropertyToID("_SV_DaylightColor");
    private static readonly int OpeningId = Shader.PropertyToID("_SV_DaylightOpening");
    private readonly Vector4[] patches = new Vector4[4];
    private readonly GameObject root;
    private readonly Material material;
    private readonly SpriteRenderer[] anchors;
    private readonly SpriteRenderer[] rays;

    internal ScreenVisualDaylight(Transform parent, SpriteRenderer[] anchors, Shader shader, Sprite quad)
    {
        this.anchors = anchors;
        material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        root = new GameObject("Screen Visual Daylight") { hideFlags = HideFlags.DontSave };
        root.transform.SetParent(parent, false);
        rays = new SpriteRenderer[anchors.Length];
        for (int i = 0; i < rays.Length; i++)
        {
            var beam = new GameObject("Sun Rays", typeof(SpriteRenderer));
            beam.transform.SetParent(root.transform, false);
            var renderer = beam.GetComponent<SpriteRenderer>();
            renderer.sprite = quad;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = -750;
            rays[i] = renderer;
        }
    }

    internal void Apply(ScreenVisualProfile.DioramaSettings settings, float master, bool lightingEnabled)
    {
        float opacity = settings.godRaysEnabled ? Mathf.Clamp01(settings.opacity * settings.intensity * master) : 0;
        float surface = lightingEnabled ? settings.daylightSurfaceStrength * master : 0;
        if (opacity <= 0 && surface <= 0)
        {
            Hide();
            return;
        }

        root.SetActive(opacity > 0);
        material.SetColor(ColorId, settings.lightColor);
        material.SetFloat(OpacityId, opacity);
        Quaternion rotation = Quaternion.Euler(0, 0, settings.direction);
        Vector3 down = rotation * Vector3.down;
        int count = 0;
        for (int i = 0; i < rays.Length; i++)
        {
            var anchor = anchors[i];
            var ray = rays[i];
            ray.enabled = anchor != null && anchor.enabled && anchor.gameObject.activeInHierarchy;
            if (!ray.enabled) continue;

            Bounds bounds = anchor.bounds;
            if (count < patches.Length)
                patches[count++] = new Vector4(bounds.center.x, bounds.min.y, bounds.extents.x, bounds.size.y);
            float length = Mathf.Clamp(bounds.size.y * 2.2f, 9, 24);
            Vector3 source = new Vector3(bounds.center.x + bounds.extents.x * settings.daylightOpening,
                bounds.max.y + 1 - bounds.size.y * settings.daylightCanopyInset, bounds.center.z);
            ray.transform.SetPositionAndRotation(source + down * (length * 0.5f), rotation);
            ray.transform.localScale = new Vector3(length * 0.72f, length, 1);
        }
        Shader.SetGlobalVector(GradeId, new Vector4(down.x, down.y, surface, count));
        Shader.SetGlobalVectorArray(PatchesId, patches);
        Shader.SetGlobalColor(GradeColorId, settings.lightColor);
        Shader.SetGlobalVector(OpeningId, new Vector4(settings.daylightOpening, settings.daylightCanopyInset, 0, 0));
    }

    internal void Hide()
    {
        root.SetActive(false);
        Shader.SetGlobalVector(GradeId, Vector4.zero);
    }

    public void Dispose()
    {
        Object.Destroy(root);
        Object.Destroy(material);
    }
}
