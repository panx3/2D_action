using System.Collections.Generic;
using UnityEngine;

/// <summary>既存の接地影を起点に、夕日の投影を床の端まで伸ばす。</summary>
[DefaultExecutionOrder(1350)]
internal sealed class Stage2SunShadows : MonoBehaviour
{
    private enum Shape { Girl, Ball, Lamp, Cargo }
    private readonly List<(SpriteRenderer sprite, Shape shape)> props = new();
    private readonly List<Vector3> vertices = new(384);
    private readonly List<Color32> colors = new(384);
    private readonly List<int> triangles = new(1400);
    private readonly RaycastHit2D[] hits = new RaycastHit2D[8];
    private ContactFilter2D filter;
    private GroundProjectedShadow girl, ball;
    private ScreenVisualController owner;
    private Camera view;
    private Mesh mesh;
    private MeshRenderer drawing;
    private float sun;

    internal static Stage2SunShadows Create(ScreenVisualController owner, Renderer[] receivers)
    {
        var go = new GameObject("Foundry cast shadows") { hideFlags = HideFlags.DontSave };
        go.transform.SetParent(owner.transform, false);
        var shadows = go.AddComponent<Stage2SunShadows>();
        shadows.owner = owner;
        shadows.mesh = new Mesh { name = "Sunset floor strips", hideFlags = HideFlags.HideAndDontSave };
        shadows.mesh.MarkDynamic();
        go.AddComponent<MeshFilter>().sharedMesh = shadows.mesh;
        shadows.drawing = go.AddComponent<MeshRenderer>();
        shadows.drawing.sortingOrder = 1;
        shadows.drawing.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        shadows.drawing.receiveShadows = false;
        shadows.filter = new ContactFilter2D { useTriggers = false };
        shadows.filter.SetLayerMask((1 << 0) | (1 << 6) | (1 << 10));
        foreach (var root in owner.gameObject.scene.GetRootGameObjects())
        foreach (var contact in root.GetComponentsInChildren<GroundProjectedShadow>(true))
        {
            if (contact.TryGetComponent<Player>(out _)) shadows.girl = contact;
            if (contact.TryGetComponent<MorningStarRollingVisual>(out _)) shadows.ball = contact;
        }
        // Grab the unlit sprite material before the controller applies scene lighting.
        if (shadows.girl && shadows.girl.Contact)
            shadows.drawing.sharedMaterial = shadows.girl.Contact.sharedMaterial;
        foreach (var receiver in receivers)
        {
            if (receiver is not SpriteRenderer sr || !sr || !sr.sprite) continue;
            if (sr.sprite.name == "IndustrialLamp") shadows.props.Add((sr, Shape.Lamp));
            if (sr.sprite.name == "CargoCrates") shadows.props.Add((sr, Shape.Cargo));
        }
        return shadows;
    }

    internal void SetSun(Camera camera, float amount)
    {
        view = camera;
        sun = amount;
        enabled = view != null && sun > 0.001f;
        if (!enabled) drawing.enabled = false;
    }

    private void LateUpdate()
    {
        vertices.Clear();
        colors.Clear();
        triangles.Clear();
        ProjectActor(girl, Shape.Girl);
        ProjectActor(ball, Shape.Ball);
        foreach (var (sprite, shape) in props)
        {
            if (!sprite || !sprite.enabled || !sprite.gameObject.activeInHierarchy) continue;
            var p = sprite.transform.position;
            if (Mathf.Abs(p.x - view.transform.position.x) > view.orthographicSize * view.aspect + 8 ||
                Mathf.Abs(p.y - view.transform.position.y) > view.orthographicSize + 1) continue;
            if (Floor(p.x, p.y, out float y))
                Project(new Vector2(p.x, y), shape, 0, shape == Shape.Lamp ? 7.1f : 4.6f);
        }
        drawing.enabled = vertices.Count != 0;
        if (!drawing.enabled) return;
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
    }

    private void ProjectActor(GroundProjectedShadow actor, Shape shape)
    {
        if (!actor || !actor.isActiveAndEnabled || !actor.Contact || !actor.Contact.enabled ||
            !actor.Body || !actor.Body.enabled) return;
        Vector2 p = actor.Contact.transform.position;
        p.y -= 0.025f;
        float height = Mathf.Max(0, actor.Body.bounds.min.y - p.y);
        Project(p, shape, height, shape == Shape.Girl ? 4.05f : 2.65f);
    }

    private float Exposure(Vector2 p)
    {
        float light = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-13, -3, p.y));
        var areas = owner.Settings.industrialAir.sunlightShelters;
        for (int i = 0; areas != null && i < Mathf.Min(6, areas.Length); i++)
        {
            var a = areas[i];
            float edge = Mathf.Min(Mathf.Min(p.x - a.x, a.z - p.x), Mathf.Min(p.y - a.y, a.w - p.y));
            light = Mathf.Min(light, 1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(-0.55f, 1.1f, edge)));
        }
        return light;
    }

    private void Project(Vector2 foot, Shape shape, float height, float length)
    {
        float opacity = sun * Exposure(foot) * Mathf.Clamp01(1 - height / 4.5f);
        if (opacity < 0.01f) return;
        int steps = Mathf.CeilToInt(length / 0.32f);
        float y = foot.y;
        for (int j = 0; j <= steps; j++)
        {
            float t = (float)j / steps;
            float x = foot.x - height * 0.8f - t * length;
            if (!Floor(x, y, out float floor)) break;
            y = floor;
            float width = shape switch
            {
                Shape.Lamp => t < 0.16f ? 0.19f : t > 0.8f ? 0.17f : 0.075f,
                Shape.Ball => 0.24f * Mathf.Sqrt(1 - Mathf.Pow(2 * t - 1, 2)),
                Shape.Cargo => 0.23f,
                _ => t < 0.35f ? 0.12f : t < 0.65f ? 0.16f : 0.22f
            };
            float shade = opacity * (0.63f - t * 0.26f) * Mathf.Clamp01((1 - t) * 7);
            int k = vertices.Count;
            float center = y - 0.055f - 0.09f * t;
            Add(x, center + width, 0);
            Add(x, center + width * 0.58f, shade);
            Add(x, center - width * 0.58f, shade);
            Add(x, center - width, 0);
            if (j == 0) continue;
            for (int a = k; a < k + 3; a++)
            {
                triangles.Add(a - 4); triangles.Add(a); triangles.Add(a + 1);
                triangles.Add(a - 4); triangles.Add(a + 1); triangles.Add(a - 3);
            }
        }
    }

    private void Add(float x, float y, float alpha)
    {
        vertices.Add(transform.InverseTransformPoint(new Vector3(x, y, 0)));
        colors.Add(new Color(0.075f, 0.039f, 0.115f, alpha));
    }

    private bool Floor(float x, float y, out float surface)
    {
        int count = Physics2D.Raycast(new Vector2(x, y + 0.32f), Vector2.down, filter, hits, 0.68f);
        for (int i = 0; i < count; i++)
        {
            if (hits[i].distance <= 0 || hits[i].normal.y < 0.65f) continue;
            surface = hits[i].point.y;
            return true;
        }
        surface = 0;
        return false;
    }

    private void OnDestroy()
    {
        if (mesh != null) Destroy(mesh);
    }
}
