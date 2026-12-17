using System;
using System.Collections.Generic;
using BossRobotHand;
using UnityEngine;

/// <summary>Projects the capture rig into the same XY space as the pixel card.</summary>
[DisallowMultipleComponent]
public sealed class BossHandColliderProjection : MonoBehaviour
{
    private const int DirectionCount = 12;
    // Palm-local center of the illuminated disk in the imported GLB.
    private static readonly Vector3 CoreCenter = new Vector3(.065f, .765f, -.491f);
    private const float CoreRadius = .13f;
    private static readonly Vector2[] Directions = CreateDirections();

    private sealed class Part
    {
        public MeshFilter filter;
        public PolygonCollider2D collider;
        public Vector3[] vertices, projected;
        public int[] armorTriangles;
        public Vector2 min, max;
        public Matrix4x4 projection;
    }

    private sealed class PointOrder : IComparer<Vector2>
    {
        public int Compare(Vector2 a, Vector2 b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x);
    }

    private static readonly PointOrder SortPoints = new PointOrder();
    private readonly Vector2[] support = new Vector2[DirectionCount];
    private readonly float[] supportScores = new float[DirectionCount];
    private readonly List<Vector2> hull = new List<Vector2>(DirectionCount * 2);
    private Part[] parts;
    private Part palm;

    internal PolygonCollider2D PalmCollider => palm?.collider;
    public Vector2 CoreWorldPosition => palm == null ? (Vector2)transform.position :
        (Vector2)transform.TransformPoint((Vector2)palm.projection.MultiplyPoint3x4(CoreCenter));

    public void Initialize(BossHandView view, int allowedLayers)
    {
        var filters = view.Rig.GetComponentsInChildren<MeshFilter>();
        parts = new Part[filters.Length];
        for (int i = 0; i < parts.Length; i++)
        {
            MeshFilter filter = filters[i];
            var child = new GameObject(filter.name + " Collider");
            child.transform.SetParent(transform, false);
            child.layer = gameObject.layer;
            var collider = child.AddComponent<PolygonCollider2D>();
            collider.includeLayers = allowedLayers;
            collider.excludeLayers = ~allowedLayers;
            collider.layerOverridePriority = 10;
            // Player collision uses the normal solver; camera/chain/other hands are ignored.
            collider.contactCaptureLayers = allowedLayers;
            int[] armorTriangles = filter.sharedMesh.GetTriangles(0);
            Vector3[] vertices = UniqueVertices(filter.sharedMesh.vertices, armorTriangles);
            var part = new Part
            {
                filter = filter,
                collider = collider,
                vertices = vertices,
                projected = new Vector3[vertices.Length],
                armorTriangles = armorTriangles
            };
            parts[i] = part;
            if (filter.name == "Palm") palm = part;
        }
        UpdateShapes(view);
    }

    private static Vector3[] UniqueVertices(Vector3[] vertices, int[] triangles)
    {
        // The imported mesh splits vertices at UV and normal seams. The physics projection can share them.
        var unique = new List<Vector3>();
        var indexByVertex = new Dictionary<Vector3, int>();
        var lookup = new int[vertices.Length];
        for (int i = 0; i < vertices.Length; i++)
        {
            Vector3 vertex = vertices[i];
            if (!indexByVertex.TryGetValue(vertex, out int index))
            {
                index = unique.Count;
                indexByVertex.Add(vertex, index);
                unique.Add(vertex);
            }
            lookup[i] = index;
        }
        for (int i = 0; i < triangles.Length; i++) triangles[i] = lookup[triangles[i]];
        return unique.ToArray();
    }

    public void UpdateShapes(BossHandView view)
    {
        view.ApplyCapturePose();
        foreach (Part part in parts)
        {
            part.projection = view.CaptureProjection(part.filter.transform);
            for (int i = 0; i < DirectionCount; i++) supportScores[i] = float.NegativeInfinity;

            for (int i = 0; i < part.vertices.Length; i++)
            {
                Vector3 point = part.projection.MultiplyPoint3x4(part.vertices[i]);
                part.projected[i] = point;
                for (int d = 0; d < DirectionCount; d++)
                {
                    float score = Vector2.Dot(point, Directions[d]);
                    if (score <= supportScores[d]) continue;
                    supportScores[d] = score;
                    support[d] = point;
                }
            }
            part.min = new Vector2(-supportScores[6], -supportScores[9]);
            part.max = new Vector2(supportScores[0], supportScores[3]);
            BuildHull();
            if (hull.Count < 3)
            {
                part.collider.enabled = false;
                continue;
            }
            part.collider.enabled = true;
            part.collider.SetPath(0, hull);
        }
    }

    // The support vertices lie on the mesh silhouette. Taking their hull keeps individual finger gaps.
    private void BuildHull()
    {
        Array.Sort(support, SortPoints);
        hull.Clear();
        foreach (Vector2 point in support)
        {
            if (hull.Count > 0 && (hull[hull.Count - 1] - point).sqrMagnitude < 1e-8f) continue;
            AppendPoint(point, 2);
        }
        int upperStart = hull.Count + 1;
        for (int i = support.Length - 2; i >= 0; i--) AppendPoint(support[i], upperStart);
        if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
    }

    private void AppendPoint(Vector2 point, int limit)
    {
        while (hull.Count >= limit)
        {
            int last = hull.Count - 1;
            if (Cross(hull[last] - hull[last - 1], point - hull[last]) > 1e-6f) break;
            hull.RemoveAt(last);
        }
        hull.Add(point);
    }

    public bool HitsVisibleCore(Vector2 worldCenter, float radius)
    {
        if (palm == null || palm.projection.MultiplyVector(Vector3.back).z >= -.05f) return false;
        Vector2 sampleCenter = transform.InverseTransformPoint(worldCenter);
        float radiusSquared = radius * radius;
        if (TestCoreSample(CoreCenter, sampleCenter, radiusSquared)) return true;
        foreach (Vector2 direction in Directions)
        {
            Vector3 sample = CoreCenter + (Vector3)(direction * (CoreRadius * .8f));
            if (TestCoreSample(sample, sampleCenter, radiusSquared)) return true;
        }
        return false;
    }

    private bool TestCoreSample(Vector3 local, Vector2 center, float radiusSquared)
    {
        Vector3 sample = palm.projection.MultiplyPoint3x4(local);
        if (((Vector2)sample - center).sqrMagnitude > radiusSquared) return false;
        foreach (Part part in parts)
        {
            if (sample.x < part.min.x || sample.x > part.max.x ||
                sample.y < part.min.y || sample.y > part.max.y) continue;
            int[] triangles = part.armorTriangles;
            Vector3[] points = part.projected;
            for (int i = 0; i < triangles.Length; i += 3)
            {
                Vector3 a = points[triangles[i]], b = points[triangles[i + 1]], c = points[triangles[i + 2]];
                if (Occludes(sample, a, b, c)) return false;
            }
        }
        return true;
    }

    private static bool Occludes(Vector3 sample, Vector3 a, Vector3 b, Vector3 c)
    {
        float determinant = Cross(b - a, c - a);
        // Reject degenerate edge-on triangles. Double sided here is conservative at overlapping armor.
        if (Mathf.Abs(determinant) < 1e-7f) return false;
        float u = Cross(sample - a, c - a) / determinant;
        float v = Cross(b - a, sample - a) / determinant;
        if (u < 0 || v < 0 || u + v > 1) return false;
        return a.z + u * (b.z - a.z) + v * (c.z - a.z) < sample.z - .008f;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private static Vector2[] CreateDirections()
    {
        var directions = new Vector2[DirectionCount];
        for (int i = 0; i < directions.Length; i++)
        {
            float angle = i * 2f * Mathf.PI / directions.Length;
            directions[i] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
        }
        return directions;
    }

    private void OnDrawGizmosSelected()
    {
        if (parts == null) return;
        Gizmos.color = Color.cyan;
        foreach (Part part in parts)
        {
            if (!part.collider.enabled) continue;
            Vector2[] points = part.collider.GetPath(0);
            for (int i = 0; i < points.Length; i++)
                Gizmos.DrawLine(transform.TransformPoint(points[i]),
                    transform.TransformPoint(points[(i + 1) % points.Length]));
        }
        Gizmos.color = Color.yellow;
        if (palm != null)
            Gizmos.DrawWireSphere(CoreWorldPosition,
                palm.projection.MultiplyVector(Vector3.right * CoreRadius).magnitude);
    }
}
