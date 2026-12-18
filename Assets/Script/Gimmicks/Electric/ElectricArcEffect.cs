using System.Collections.Generic;
using UnityEngine;

/// <summary>輪郭からの短いランダム放電と、鉄球→少女への疎な電流。表示専用。</summary>
public sealed class ElectricArcEffect : MonoBehaviour
{
    private static Sprite[] frames;
    private static Sprite sparkPixel;
    private static readonly Dictionary<Sprite, Vector2[][]> outlines = new Dictionary<Sprite, Vector2[][]>();
    private readonly List<SpriteRenderer> pool = new List<SpriteRenderer>();
    private readonly List<Vector2> path = new List<Vector2>();
    private readonly List<Edge> edges = new List<Edge>();
    private readonly List<SurfaceSpark> surfaceSparks = new List<SurfaceSpark>(2);
    private readonly List<FlowSpark> flowSparks = new List<FlowSpark>(3);
    private System.Random random;
    private int used, bridgeSeed;
    private float nextSurface = -1f, nextFlow = -1f, nextBridge = -1f, bridgeEnd, bridgeShape;
    private float opacity = 1f;
    internal Color Tint { get; set; } = Color.white;
    internal bool UseFilaments { get; set; }
    private struct Edge { public Vector2 a, b, normal; public float length; }
    private struct SurfaceSpark
    {
        public Vector2 localPoint, localNormal;
        public float born, life, length, tilt, shapeAt;
        public int seed;
        public bool fork;
    }
    private struct FlowSpark
    {
        public float born, speed, span, side, shapeAt;
        public int seed;
        public bool fork;
    }

    private void Awake()
    {
        // Keep visual randomness separate from gameplay's UnityEngine.Random state.
        random = new System.Random(unchecked(GetInstanceID() * 397 ^ System.Environment.TickCount));
        if (frames == null || frames.Length == 0)
        {
            frames = Resources.LoadAll<Sprite>("Feedback/ElectricPixelArcs");
            System.Array.Sort(frames, (a, b) => string.CompareOrdinal(a.name, b.name));
        }
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());
    private int Seed() => random.Next(1 << 20);
    private static Vector3 Pixel(Vector2 p) => new Vector3(Mathf.Round(p.x * 32f) / 32f, Mathf.Round(p.y * 32f) / 32f, -0.1f);

    private bool Begin(float intensity)
    {
        used = 0;
        opacity = 1f;
        if (intensity <= 0f || frames == null || frames.Length < 12) { Hide(); return false; }
        return true;
    }

    private void Place(int frame, Vector2 position, Vector2 scale, float angle)
        => Place(frames[frame % frames.Length], position, scale, angle, Tint);

    private void Place(Sprite artwork, Vector2 position, Vector2 scale, float angle, Color tint, bool snapToPixel = true)
    {
        if (used >= 128) return;
        if (used == pool.Count)
        {
            var visual = new GameObject("ElectricPixel");
            visual.transform.SetParent(transform, false);
            var renderer = visual.AddComponent<SpriteRenderer>();
            renderer.sortingOrder = 30;
            pool.Add(renderer);
        }
        var sprite = pool[used++];
        sprite.enabled = true;
        sprite.sprite = artwork;
        tint.a *= opacity;
        sprite.color = tint;
        Vector3 worldPosition = snapToPixel ? Pixel(position) : new Vector3(position.x, position.y, -0.1f);
        sprite.transform.SetPositionAndRotation(worldPosition, Quaternion.Euler(0f, 0f, angle));
        Vector3 parentScale = transform.lossyScale;
        sprite.transform.localScale = new Vector3(scale.x / Mathf.Max(0.001f, Mathf.Abs(parentScale.x)),
            scale.y / Mathf.Max(0.001f, Mathf.Abs(parentScale.y)), 1f);
    }

    private void End()
    {
        for (int i = used; i < pool.Count; i++) pool[i].enabled = false;
    }

    public void Hide()
    {
        foreach (var sprite in pool) if (sprite != null) sprite.enabled = false;
        used = 0;
        surfaceSparks.Clear();
        flowSparks.Clear();
        nextSurface = nextFlow = nextBridge = -1f;
    }

    private void Stroke(Vector2 from, Vector2 to, int seed, float thickness)
    {
        if (UseFilaments)
        {
            DrawFilament(from, to, seed, thickness);
            return;
        }
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.025f) return;
        int count = Mathf.Clamp(Mathf.CeilToInt(length / 1.5f), 1, 32);
        float angle = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        for (int i = 0; i < count; i++)
            Place(seed + i * 17, Vector2.Lerp(from, to, (i + 0.5f) / count),
                new Vector2(length / count * 1.15f, thickness), angle);
    }

    private static float Noise(int seed)
    {
        uint value = unchecked((uint)seed * 747796405u + 2891336453u);
        value = unchecked(((value >> (int)((value >> 28) + 4u)) ^ value) * 277803737u);
        return ((value ^ (value >> 22)) & 0xffffu) / 65535f;
    }

    private static Sprite SparkPixel
    {
        get
        {
            if (sparkPixel == null)
                sparkPixel = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 32f);
            return sparkPixel;
        }
    }

    private void DrawFilament(Vector2 from, Vector2 to, int seed, float strength)
    {
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.017f) return;
        Vector2 normal = new Vector2(-delta.y, delta.x) / length;
        int segments = Mathf.Clamp(Mathf.CeilToInt(length / 0.14f), 1, 13);
        float bend = Mathf.Min(length * 0.11f, 0.105f);
        Vector2 previous = from;
        for (int i = 1; i <= segments; i++)
        {
            float jitter = Noise(seed + i * 31);
            float t = i == segments ? 1f : (i + (jitter - 0.5f) * 0.62f) / segments;
            float offset = i == segments ? 0f : (2f * Noise(seed + i * 23) - 1f) * bend * Mathf.Sin(t * Mathf.PI);
            Vector2 point = Vector2.Lerp(from, to, t) + normal * offset;
            float width = Mathf.Lerp(0.82f, 1.98f, Mathf.Clamp01(strength)) * Mathf.Lerp(1f, 0.72f, t);
            Color color = Color.Lerp(Tint, new Color(1f, 0.66f, 0.33f), 0.07f + 0.25f * t);
            color.a *= Mathf.Lerp(0.84f, 1f, jitter);
            PlaceSegment(previous, point, width, color);
            previous = point;
        }
    }

    private void PlaceSegment(Vector2 from, Vector2 to, float width, Color tint)
    {
        Vector2 delta = to - from;
        if (UseFilaments)
        {
            // Equipment arcs use square steps on the same 32 PPU grid as the artwork.
            int size = Mathf.Max(2, Mathf.RoundToInt(width));
            int steps = Mathf.CeilToInt(Mathf.Max(Mathf.Abs(delta.x), Mathf.Abs(delta.y)) * 32f / size);
            for (int i = 0; i < steps && used < 128; i++)
                Place(SparkPixel, from + delta * ((i + 0.5f) / steps), Vector2.one * size, 0, tint);
            return;
        }
        float length = delta.magnitude;
        if (length < 0.004f) return;
        float twist = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;
        Place(SparkPixel, (from + to) * 0.5f, new Vector2(length * 32f + width * 0.5f, width), twist, tint, false);
    }

    private bool BridgeVisible()
    {
        float now = Time.time;
        if (nextBridge < 0f) nextBridge = now + Range(0.01f, 0.08f);
        if (now >= nextBridge)
        {
            bridgeSeed = Seed();
            bridgeEnd = now + Range(0.09f, 0.16f);
            bridgeShape = now + Range(0.035f, 0.07f);
            nextBridge = bridgeEnd + Range(0.04f, 0.18f);
        }
        if (now >= bridgeEnd) return false;
        if (now >= bridgeShape) { bridgeSeed = Seed(); bridgeShape = now + Range(0.035f, 0.07f); }
        return true;
    }

    public void DrawBolt(Vector2 from, Vector2 to, float intensity)
    {
        if (!Begin(intensity)) return;
        if (BridgeVisible()) Stroke(from, to, bridgeSeed, Mathf.Clamp(intensity * 0.6f, 0.5f, 0.9f));
        End();
    }

    internal void DrawPlayerShock(SpriteRenderer bones, int pulse, float cycle, float intensity)
    {
        float fade = 1f - Mathf.SmoothStep(0f, 1f, cycle / 2f);
        if (!Begin(intensity * fade)) return;
        opacity = Mathf.Clamp01(intensity) * fade;
        // Anchors on the 128px skeleton artwork, relative to its centre.
        Transform pose = bones.transform;
        float unit = 1f / bones.sprite.pixelsPerUnit;
        float reach = pulse == 0 ? 1f : pulse == 1 ? 0.76f : 0.53f;
        Color core = new Color(1f, 0.99f, 0.84f);
        Color rim = new Color(1f, 0.53f, 0.09f, 0.65f);
        for (int side = -1; side <= 1; side += 2)
        {
            int seed = pulse * 139 + side * 47 + (int)(cycle * 2f);
            float span = reach * (16f + 14f * Noise(seed));
            Vector2 Point(float x, float y) => pose.TransformPoint(new Vector3(side * x, y) * unit);
            bool high = (pulse % 2 == 0) == (side < 0);
            float y = high ? 11f : -8f;
            Vector2 a = Point(high ? 36f : 27f, high ? 26f : 4f);
            Vector2 b = Point(32f + span, y + 17f + 10f * Noise(seed + 1));
            Vector2 c = Point(31f + span * 0.29f, y - 6f);
            Vector2 d = Point(32f + span * 0.82f, y - 3f - 5f * Noise(seed + 2));
            bool rodSide = (side > 0) == bones.flipX;
            Vector2 e = rodSide ? Point(42.5f, -19.5f) : Point(22f, -44f);
            for (int pass = 0; pass < 2; pass++)
            {
                Color tint = pass == 0 ? rim : core;
                float width = (pass == 0 ? 3.6f : 1.55f) * Mathf.Lerp(0.7f, 1f, reach);
                PlaceSegment(a, b, width, tint);
                PlaceSegment(b, c, width, tint);
                PlaceSegment(c, d, width, tint);
                PlaceSegment(d, e, width, tint);
            }
            if (pulse == 0)
            {
                Vector2 fork = Point(33f + span, y + 7f);
                PlaceSegment(d, fork, 1.1f, core);
                PlaceSegment(fork, Point(41f + span, y + 3f), 0.9f, core);
            }
            // Detached sparks fly beyond the main bolt and taper as the body reappears.
            for (int i = 0; i < (pulse == 0 ? 4 : 2); i++)
            {
                float angle = (i * 1.1f - 1.5f) + Noise(pulse * 31 + i + side) * 0.4f;
                Vector2 ray = new Vector2(side * Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 start = Point(24f, -6f) + ray * ((32f + cycle * 19f) * unit * Mathf.Abs(pose.lossyScale.y));
                PlaceSegment(start, start + ray * (0.16f * fade), 1.4f, core);
            }
        }
        End();
    }

    // Compatibility for existing callers. No expanding rings or radial star textures.
    public void DrawBurst(Vector2 center, float radius, float intensity)
    {
        if (!Begin(intensity)) return;
        if (BridgeVisible())
        {
            float angle = (bridgeSeed % 360) * Mathf.Deg2Rad;
            Vector2 direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Stroke(center + direction * radius, center + direction * (radius + 0.8f), bridgeSeed, 0.5f);
        }
        End();
    }

    private static Vector2[][] Outline(Sprite sprite)
    {
        if (outlines.TryGetValue(sprite, out var cached)) return cached;
        int count = sprite.GetPhysicsShapeCount();
        var loops = new Vector2[Mathf.Max(1, count)][];
        var points = new List<Vector2>();
        for (int i = 0; i < count; i++) { sprite.GetPhysicsShape(i, points); loops[i] = points.ToArray(); }
        if (count == 0)
        {
            var min = sprite.bounds.min; var max = sprite.bounds.max;
            loops[0] = new[] { new Vector2(min.x, min.y), new Vector2(max.x, min.y), new Vector2(max.x, max.y), new Vector2(min.x, max.y) };
        }
        outlines[sprite] = loops;
        return loops;
    }

    private static Vector2 World(SpriteRenderer renderer, Vector2 point)
    {
        return renderer.transform.TransformPoint(Flip(renderer, point));
    }

    private static Vector2 Flip(SpriteRenderer renderer, Vector2 point)
    {
        if (renderer.flipX) point.x = -point.x;
        if (renderer.flipY) point.y = -point.y;
        return point;
    }

    public static SpriteRenderer BallVisual(Rigidbody2D ball)
    {
        if (ball == null) return null;
        var rolling = ball.GetComponent<MorningStarRollingVisual>();
        var renderer = rolling != null && rolling.Visual != null ? rolling.Visual.GetComponent<SpriteRenderer>() : null;
        return renderer != null ? renderer : ball.GetComponentInChildren<SpriteRenderer>();
    }

    private float BuildEdges(SpriteRenderer renderer)
    {
        edges.Clear();
        float perimeter = 0f;
        foreach (var loop in Outline(renderer.sprite))
        {
            float area = 0f;
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 a = World(renderer, loop[i]), b = World(renderer, loop[(i + 1) % loop.Length]);
                area += a.x * b.y - b.x * a.y;
            }
            for (int i = 0; i < loop.Length; i++)
            {
                Vector2 a = World(renderer, loop[i]), b = World(renderer, loop[(i + 1) % loop.Length]);
                Vector2 delta = b - a; float length = delta.magnitude;
                if (length < 0.001f) continue;
                Vector2 normal = (area >= 0f ? new Vector2(delta.y, -delta.x) : new Vector2(-delta.y, delta.x)) / length;
                edges.Add(new Edge { a = a, b = b, normal = normal, length = length });
                perimeter += length;
            }
        }
        return perimeter;
    }

    private Edge EdgeAt(float distance, out Vector2 surface)
    {
        Edge edge = edges[edges.Count - 1];
        foreach (var candidate in edges)
        {
            edge = candidate;
            if (distance <= edge.length) break;
            distance -= edge.length;
        }
        surface = Vector2.Lerp(edge.a, edge.b, Mathf.Clamp01(distance / edge.length));
        return edge;
    }

    private float PickSurface(SpriteRenderer renderer, float perimeter, Vector2? focus, float radius)
    {
        float bestRatio = 0f, bestWeight = -1f;
        for (int attempt = 0; attempt < 24; attempt++)
        {
            float ratio = Range(0f, 1f);
            Edge candidate = EdgeAt(ratio * perimeter, out var point);
            float weight;
            if (focus.HasValue)
                weight = Mathf.Clamp01(1f - Vector2.Distance(point, focus.Value) / Mathf.Max(0.05f, radius));
            else
            {
                Vector2 delta = point - (Vector2)renderer.bounds.center;
                Vector3 extents = renderer.bounds.extents;
                float extremity = new Vector2(delta.x / Mathf.Max(0.01f, extents.x), delta.y / Mathf.Max(0.01f, extents.y)).magnitude;
                weight = 0.08f + 0.92f * Mathf.Pow(Mathf.Clamp01(extremity / 1.1f), 3f);
            }
            Vector2 outward = (candidate.normal + (point - (Vector2)renderer.bounds.center).normalized).normalized;
            if (outward.sqrMagnitude < 0.1f) outward = candidate.normal;
            Vector2 airEnd = point + outward * 0.7f;
            if (!ClipToAir(point + candidate.normal * 0.04f, ref airEnd)) weight = 0f;
            if (weight > bestWeight) { bestWeight = weight; bestRatio = ratio; }
            if (Range(0f, 1f) < weight) return ratio;
        }
        return bestRatio;
    }

    private static bool ClipToAir(Vector2 from, ref Vector2 to)
    {
        // Visual only: ignore actors/triggers, and never draw a discharge through solid scenery.
        foreach (var hit in Physics2D.OverlapPointAll(from))
            if (!hit.isTrigger && (hit.attachedRigidbody == null || hit.attachedRigidbody.bodyType == RigidbodyType2D.Static)) return false;
        Vector2 delta = to - from;
        float length = delta.magnitude;
        if (length < 0.01f) return false;
        Vector2 direction = delta / length;
        foreach (var hit in Physics2D.RaycastAll(from, direction, length))
            if (hit.collider != null && !hit.collider.isTrigger && (hit.rigidbody == null || hit.rigidbody.bodyType == RigidbodyType2D.Static))
                length = Mathf.Min(length, Mathf.Max(0f, hit.distance - 0.03f));
        to = from + direction * length;
        return length >= 0.12f;
    }

    public void DrawOutline(SpriteRenderer renderer, float intensity, Vector2? focus = null, Vector2? secondaryFocus = null, float focusRadius = 0.6f)
    {
        if (!Begin(renderer != null && renderer.sprite != null ? intensity : 0f)) return;
        float perimeter = BuildEdges(renderer);
        if (edges.Count == 0) { End(); return; }
        float now = Time.time;
        for (int i = surfaceSparks.Count - 1; i >= 0; i--)
            if (now - surfaceSparks[i].born >= surfaceSparks[i].life) surfaceSparks.RemoveAt(i);
        if (nextSurface < 0f) nextSurface = now + Range(0.02f, 0.12f);
        if (now >= nextSurface)
        {
            const int limit = 2;
            if (surfaceSparks.Count < limit)
            {
                Vector2? selected = secondaryFocus.HasValue && Range(0f, 1f) < 0.35f ? secondaryFocus : focus;
                float ratio = PickSurface(renderer, perimeter, selected, focusRadius);
                Edge origin = EdgeAt(ratio * perimeter, out var point);
                surfaceSparks.Add(new SurfaceSpark {
                    localPoint = Flip(renderer, renderer.transform.InverseTransformPoint(point)),
                    localNormal = Flip(renderer, renderer.transform.InverseTransformVector(origin.normal)),
                    born = now, life = UseFilaments ? Range(0.08f, 0.14f) : Range(0.14f, 0.24f),
                    length = Range(0.7f, 1.1f) * Mathf.Sqrt(intensity) * (UseFilaments ? 0.53f : 1f),
                    tilt = Range(-0.22f, 0.22f), seed = Seed(), shapeAt = now + Range(0.035f, 0.075f), fork = Range(0f, 1f) < 0.4f
                });
            }
            // Different gaps per object, including occasional quiet beats. Never catch up missed bursts.
            nextSurface = now + Range(0.1f, 0.25f) + (Range(0f, 1f) < 0.12f ? Range(0.15f, 0.28f) : 0f);
        }
        for (int i = 0; i < surfaceSparks.Count; i++)
        {
            var spark = surfaceSparks[i];
            if (now >= spark.shapeAt)
            {
                spark.seed = Seed(); spark.tilt = Range(-0.22f, 0.22f);
                spark.shapeAt = now + Range(0.035f, 0.075f); surfaceSparks[i] = spark;
            }
            // Preserve the root through normal/bone sprite changes; follow the object's transform only.
            Vector2 surface = World(renderer, spark.localPoint);
            Vector2 normal = renderer.transform.TransformVector(Flip(renderer, spark.localNormal)).normalized;
            Vector2 tangent = new Vector2(-normal.y, normal.x);
            Vector2 radial = (surface - (Vector2)renderer.bounds.center).normalized;
            Vector2 outward = (normal + radial + tangent * spark.tilt).normalized;
            if (outward.sqrMagnitude < 0.1f) outward = normal;
            Vector2 start = surface + normal * 0.04f, end = start + outward * spark.length;
            if (!ClipToAir(start, ref end)) continue;
            float age = (now - spark.born) / spark.life;
            opacity = age < 0.7f ? 1f : Mathf.Clamp01((1f - age) / 0.3f);
            Stroke(start, end, spark.seed, Mathf.Clamp(0.75f * intensity, 0.65f, 1.05f));
            if (spark.fork)
            {
                Vector2 fork = Vector2.Lerp(start, end, 0.48f);
                Vector2 forkEnd = fork + (outward + tangent * 0.8f).normalized * spark.length * 0.45f;
                if (ClipToAir(fork, ref forkEnd)) Stroke(fork, forkEnd, spark.seed + 7, 0.45f);
            }
        }
        End();
    }

    public static Vector2 ClosestOutlinePoint(SpriteRenderer renderer, Vector2 target)
    {
        if (renderer == null || renderer.sprite == null) return target;
        Vector2 closest = renderer.bounds.center; float best = float.PositiveInfinity;
        foreach (var loop in Outline(renderer.sprite)) for (int i = 0; i < loop.Length; i++)
        {
            Vector2 a = World(renderer, loop[i]), delta = World(renderer, loop[(i + 1) % loop.Length]) - a;
            Vector2 point = a + delta * Mathf.Clamp01(Vector2.Dot(target - a, delta) / Mathf.Max(0.00001f, delta.sqrMagnitude));
            float distance = (point - target).sqrMagnitude;
            if (distance < best) { best = distance; closest = point; }
        }
        return closest;
    }

    public void DrawBetweenOutlines(SpriteRenderer from, SpriteRenderer to, float intensity)
    {
        if (from == null || to == null) { Hide(); return; }
        Vector2 a = ClosestOutlinePoint(from, to.bounds.center), b = ClosestOutlinePoint(to, a);
        a = ClosestOutlinePoint(from, b);
        DrawBolt(a, b, intensity);
    }

    public void DrawChain(MorningStarLauncher launcher, float intensity, float frequency = 1f, float reach = 0.65f,
        float? flowClock = null, bool towardBall = false)
    {
        if (!Begin(launcher != null && launcher.BallBody != null && frequency > 0f && reach > 0f ? intensity : 0f)) return;
        float length = BuildChainPath(launcher);
        float now = flowClock ?? Time.time;
        if (nextFlow < 0f) nextFlow = now + Range(0.03f, 0.17f) / frequency;
        if (now >= nextFlow)
        {
            if (flowSparks.Count < 3 && length > 0.1f)
                flowSparks.Add(new FlowSpark { born = now, speed = Range(3.1f, 5.2f),
                    span = Range(0.55f, 0.85f) * reach / 0.65f * (UseFilaments ? 1.18f : 1f),
                    side = Range(0.07f, 0.12f) * (Range(0f, 1f) < 0.5f ? -1f : 1f), seed = Seed(),
                    shapeAt = now + Range(0.04f, 0.09f), fork = Range(0f, 1f) < 0.35f });
            nextFlow = now + (Range(0.28f, 0.72f) + (Range(0f, 1f) < 0.2f ? 0.25f : 0f)) / frequency;
        }
        for (int i = flowSparks.Count - 1; i >= 0; i--)
        {
            var spark = flowSparks[i];
            float traveled = (now - spark.born) * spark.speed;
            if (traveled > length + spark.span) { flowSparks.RemoveAt(i); continue; }
            if (now >= spark.shapeAt) { spark.seed = Seed(); spark.shapeAt = now + Range(0.04f, 0.09f); flowSparks[i] = spark; }
            // The path is ordered from the player's hand to the ball.
            float distance = towardBall ? traveled : length - traveled;
            float lower = Mathf.Clamp(distance - spark.span * 0.5f, 0f, length);
            float upper = Mathf.Clamp(distance + spark.span * 0.5f, 0f, length);
            opacity = Mathf.Clamp01(intensity);
            if (UseFilaments)
            {
                DrawChainFilament(lower, upper, spark.seed, spark.side * 0.36f, 0.84f, towardBall);
                continue;
            }
            Vector2 from = PathPoint(towardBall ? lower : upper);
            Vector2 to = PathPoint(towardBall ? upper : lower);
            Vector2 tangent = (to - from).normalized, side = new Vector2(-tangent.y, tangent.x) * spark.side;
            Stroke(from + side, to + side, spark.seed, Mathf.Min(0.85f, 0.7f * intensity));
            if (spark.fork)
            {
                Vector2 fork = (from + to) * 0.5f + side;
                Vector2 forkEnd = fork + side.normalized * 0.35f - tangent * 0.12f;
                if (ClipToAir(fork, ref forkEnd)) Stroke(fork, forkEnd, spark.seed + 7, 0.45f);
            }
        }
        End();
    }

    internal void DrawChainPulse(MorningStarLauncher launcher, float progress, float intensity, float reach = 0.65f,
        bool towardBall = false, bool trace = false)
    {
        if (!Begin(launcher != null && launcher.BallBody != null ? intensity : 0f)) return;
        float length = BuildChainPath(launcher);
        float traveled = length * Mathf.Clamp01(progress);
        float span = 0.9f * reach / 0.65f;
        float lower = towardBall ? Mathf.Max(0f, traveled - span) : length - traveled;
        float upper = towardBall ? traveled : Mathf.Min(length, lower + span);
        const float strokeLength = 0.3f;
        int frame = Mathf.FloorToInt(progress * 12f);
        if (UseFilaments)
        {
            opacity = Mathf.Clamp01(intensity);
            if (trace)
            {
                // Light only the links the current has reached, including on a reverse connection.
                Vector2 head = PathPoint(towardBall ? upper : lower);
                Place(SparkPixel, head, new Vector2(6, 3), 0, Tint);
                Place(SparkPixel, head, new Vector2(2, 7), 0, Tint);
                // Reserve room in the pool for the bright leading edge even on long chains.
                float spacing = Mathf.Max(3f / 32f, length / 64f);
                for (float d = 0; d < traveled; d += spacing)
                {
                    Place(SparkPixel, PathPoint(towardBall ? d : length - d), Vector2.one * 3, 0,
                        progress >= 1f ? Tint : new Color(1f, 0.62f, 0.16f));
                }
            }
            DrawChainFilament(lower, upper, frame, 0.028f, 0.88f, towardBall);
            End();
            return;
        }
        for (float distance = lower; distance < upper; distance += strokeLength)
        {
            float next = Mathf.Min(distance + strokeLength, upper);
            float distanceToHead = towardBall ? upper - next : distance - lower;
            opacity = Mathf.Clamp01(intensity) * (distanceToHead < strokeLength ? 1f : 0.8f);
            Stroke(PathPoint(towardBall ? distance : next), PathPoint(towardBall ? next : distance), frame, 0.85f);
        }
        End();
    }

    private void DrawChainFilament(float lower, float upper, int seed, float side, float strength, bool towardBall)
    {
        float pulseOpacity = opacity;
        float along = 0f;
        for (int i = 1; i < path.Count && along < upper; i++)
        {
            Vector2 step = path[i] - path[i - 1];
            float length = step.magnitude;
            if (length > 0.001f && along + length > lower)
            {
                Vector2 edge = new Vector2(-step.y, step.x) * (side / length);
                float start = Mathf.Max(lower, along);
                float end = Mathf.Min(upper, along + length);
                Vector2 lowPoint = Vector2.Lerp(path[i - 1], path[i], (start - along) / length) + edge;
                Vector2 highPoint = Vector2.Lerp(path[i - 1], path[i], (end - along) / length) + edge;
                float alongPulse = Mathf.InverseLerp(lower, upper, (start + end) * 0.5f);
                opacity = pulseOpacity * Mathf.Lerp(0.66f, 1f, towardBall ? alongPulse : 1f - alongPulse);
                Stroke(towardBall ? highPoint : lowPoint, towardBall ? lowPoint : highPoint, seed + i * 11, strength);
            }
            along += length;
        }
        opacity = pulseOpacity;
    }

    internal void DrawConnectionPulse(Vector2 hand, Vector2 tip, float progress, float intensity)
    {
        if (!Begin(intensity)) return;
        opacity = Mathf.Clamp01(intensity);
        Stroke(hand, Vector2.Lerp(hand, tip, progress), Mathf.FloorToInt(progress * 9f), 0.8f);
        End();
    }

    // A short contact flash, then separate copper sparks with a falling tail.
    internal void DrawCircuitStrike(Vector2 tip, float age, float intensity)
    {
        if (!Begin(age < 1f ? intensity : 0f)) return;
        age = Mathf.Floor(age * 9f) / 9f;
        opacity = Mathf.Clamp01(intensity);
        float flash = Mathf.Clamp01(1f - age * 3.5f);
        if (flash > 0f)
        {
            Place(SparkPixel, tip, new Vector2(Mathf.Round(54f * flash), 4), 0, Tint);
            Place(SparkPixel, tip, new Vector2(4, Mathf.Round(32f * flash)), 0, Tint);
            Place(SparkPixel, tip, Vector2.one * Mathf.Round(14f * flash), 0, Tint);
        }
        for (int i = 0; i < 14; i++)
        {
            float angle = (i + Noise(i + 13) * 0.6f) * (Mathf.PI * 2f / 14);
            Vector2 ray = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            float reach = 0.52f + 0.72f * Noise(i + 9);
            Vector2 point = tip + ray * (reach * (0.12f + age * (1.5f - age * 0.6f)))
                + Vector2.down * (age * age * 0.55f);
            Vector2 tail = ray - Vector2.up * age;
            PlaceSegment(point - tail * (0.18f * (1f - age)), point, 2f - age,
                Color.Lerp(Tint, new Color(1f, 0.47f, 0.08f), age));
            if (age < 0.6f && i % 2 == 0)
                Place(SparkPixel, tip + ray * (0.3f + age * 1.6f), Vector2.one * 3, 0, new Color(0.3f, 1f, 0.77f));
        }
        End();
    }

    internal void DrawTerminalCharge(Vector2 tip, float strength)
    {
        if (!Begin(strength)) return;
        opacity = Mathf.Clamp01(strength);
        float reach = Mathf.Lerp(0.18f, 0.38f, opacity);
        Stroke(tip, tip + new Vector2(-reach, reach), 3, 0.5f);
        Stroke(tip, tip + new Vector2(reach, reach * 0.6f), 7, 0.5f);
        End();
    }

    internal void DrawCoilDischarge(Vector2 sphere, Vector2 winding, Vector2 right,
        float age, int seed, float reach, float sphereRadius, float intensity, bool conducting)
    {
        if (!Begin(age < 1f && reach > 0f ? intensity : 0f)) return;
        float direction = (seed & 1) == 0 ? -1f : 1f;
        Vector2 up = new Vector2(-right.y, right.x) * Mathf.Sign(transform.lossyScale.x);
        Vector2 outward = right * direction;
        Vector2 branch = (outward + up * Mathf.Lerp(0.24f, 0.86f, Noise(seed))).normalized;
        opacity = Mathf.Clamp01(intensity) * (1f - age * age);
        float originalOpacity = opacity;
        Vector2 root = sphere + branch * sphereRadius;
        Vector2 joint = root + branch * reach * Mathf.Lerp(0.42f, 0.62f, Noise(seed + 5));
        DrawOpenStroke(root, joint, seed, 0.83f);
        DrawOpenStroke(joint, root + branch * reach, seed + 5, 0.56f);
        opacity *= 0.58f;
        DrawOpenStroke(joint, joint + (outward + up * 1.6f).normalized * reach * 0.38f, seed + 7, 0.35f);
        if (conducting || (seed & 2) == 0)
        {
            Vector2 secondary = (-outward + up * 0.42f).normalized;
            DrawOpenStroke(sphere + secondary * sphereRadius,
                sphere + secondary * (sphereRadius + reach * (conducting ? 0.84f : 0.55f)), seed + 17, 0.56f);
        }
        opacity = originalOpacity;
        if (conducting || seed % 3 == 0)
            DrawOpenStroke(winding, winding + (right + up * 0.4f) * reach * 0.65f, seed + 11, 0.54f);
        End();
    }

    internal void DrawInsulatorArc(Vector2 from, Vector2 to, float age, int seed, float intensity)
    {
        if (!Begin(age < 1f ? intensity : 0f)) return;
        Vector2 delta = to - from;
        Vector2 up = new Vector2(-delta.y, delta.x).normalized;
        if (up.y < 0f) up = -up;
        Vector2 crest = Vector2.Lerp(from, to, Mathf.Lerp(0.28f, 0.67f, Noise(seed))) + up * Mathf.Lerp(0.09f, 0.19f, Noise(seed + 9));
        opacity = Mathf.Clamp01(intensity) * (1f - age * age);
        DrawOpenStroke(from, crest, seed + 2, 0.66f);
        DrawOpenStroke(crest, to, seed + 11, 0.66f);
        End();
    }

    internal void DrawCableDischarge(Vector2 tip, Vector2 direction, float sparkAge, int seed,
        float sparkSize, float intensity, float flow = 1f, float range = 0f, Transform receiverRoute = null,
        bool connectionBurst = false)
    {
        bool spark = sparkAge < 1f && sparkSize > 0f;
        bool traveling = flow < 1f && range > 0f && receiverRoute != null;
        if (!Begin(spark || traveling ? intensity : 0f)) return;
        Vector2 up = new Vector2(-direction.y, direction.x) * Mathf.Sign(transform.lossyScale.x);
        if (spark)
        {
            Vector2 outward = receiverRoute != null ? -direction : direction;
            float reach = sparkSize * Mathf.Lerp(0.85f, 1.15f, sparkAge);
            opacity = Mathf.Clamp01(intensity) * (1f - sparkAge * sparkAge);
            DrawOpenStroke(tip, tip + (outward + up * Mathf.Lerp(0.38f, 0.78f, Noise(seed))) * reach, seed + 1, 0.66f);
            if (connectionBurst || (seed & 3) == 0)
                DrawOpenStroke(tip + up * 0.03f, tip + (outward * 0.54f - up * 0.24f) * reach, seed + 8, 0.35f);
            if (connectionBurst)
                DrawOpenStroke(tip, tip + (outward * 0.14f + up) * reach * 0.60f, seed + 13, 0.48f);
            DrawCopperSparks(tip, outward, up, sparkAge, sparkSize, seed, intensity, connectionBurst);
        }
        if (traveling)
        {
            opacity = Mathf.Clamp01(intensity) * (1f - flow * 0.45f);
            DrawCableFlow(tip, receiverRoute, flow, range, seed + 4);
        }
        End();
    }

    private void DrawCopperSparks(Vector2 root, Vector2 outward, Vector2 up, float age, float reach,
        int seed, float intensity, bool burst)
    {
        int count = burst ? 6 : 2;
        for (int i = 0; i < count; i++)
        {
            float offset = Mathf.Repeat((seed % 127) * 0.19f + i * 0.618f, 1f);
            float angle = Mathf.Lerp(-0.55f, 2.1f, offset);
            Vector2 direction = outward * Mathf.Cos(angle) + up * Mathf.Sin(angle);
            float flight = Mathf.Lerp(0.45f, 1.25f, Mathf.Repeat(offset * 3.72f, 1f));
            Vector2 point = root + direction * (reach * (0.1f + age * flight)) - up * (reach * age * age * 0.38f);
            opacity = Mathf.Clamp01(intensity) * (1f - age * age);
            Color color = Color.Lerp(Tint, new Color(1f, 0.50f, 0.18f), Mathf.Clamp01(age + offset * 0.35f));
            Vector2 tangent = direction - up * age * 0.64f;
            PlaceSegment(point - tangent * Mathf.Lerp(0.018f, 0.065f, offset) * (1f - age),
                point, Mathf.Lerp(0.72f, 1.29f, offset), color);
        }
    }

    private void DrawCableFlow(Vector2 tip, Transform route, float flow, float range, int seed)
    {
        float length = 0f;
        Vector2 from = tip;
        for (int i = 0; i < route.childCount; i++)
        {
            Vector2 to = route.GetChild(i).position;
            length += Vector2.Distance(from, to);
            from = to;
        }

        float head = flow * length;
        float tail = Mathf.Max(0f, head - length * Mathf.Min(0.42f, range * 0.49f));
        float pulseOpacity = opacity;
        float distance = 0f;
        from = tip;
        for (int i = 0; i < route.childCount && distance < head; i++)
        {
            Vector2 to = route.GetChild(i).position;
            float segment = Vector2.Distance(from, to);
            if (segment > 0.001f && distance + segment > tail)
            {
                float start = Mathf.Max(tail, distance);
                float end = Mathf.Min(head, distance + segment);
                float forward = Mathf.InverseLerp(tail, head, (start + end) * 0.5f);
                opacity = pulseOpacity * Mathf.Lerp(0.66f, 1f, forward);
                Stroke(Vector2.Lerp(from, to, (end - distance) / segment),
                    Vector2.Lerp(from, to, (start - distance) / segment), seed + i, 0.76f);
            }
            distance += segment;
            from = to;
        }
        opacity = pulseOpacity;
    }

    private void DrawOpenStroke(Vector2 from, Vector2 to, int seed, float thickness)
    {
        if (ClipToAir(from, ref to)) Stroke(from, to, seed & 0x7fff, thickness);
    }

    private float BuildChainPath(MorningStarLauncher launcher)
    {
        path.Clear();
        path.Add(launcher.VisualRopeAnchorWorld);
        Transform root = launcher.ChainVisualRoot;
        var links = root != null ? root.GetComponent<ChainLinkVisualController>() : null;
        var line = root != null ? root.GetComponent<LineRenderer>() : null;
        if (links != null && links.IsDisplaying)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                Transform child = root.GetChild(i);
                if (child.gameObject.activeSelf && child.name.StartsWith("ChainLink_")) path.Add(child.position);
            }
        }
        else if (line != null && line.enabled && line.positionCount >= 2)
        {
            for (int i = 0; i < line.positionCount; i++)
            {
                Vector3 point = line.GetPosition(i);
                path.Add(line.useWorldSpace ? point : line.transform.TransformPoint(point));
            }
        }
        path.Add(launcher.BallBody.position);
        float length = 0f;
        for (int i = 1; i < path.Count; i++) length += Vector2.Distance(path[i - 1], path[i]);
        return length;
    }

    private Vector2 PathPoint(float distance)
    {
        for (int i = 1; i < path.Count; i++)
        {
            float segment = Vector2.Distance(path[i - 1], path[i]);
            if (distance <= segment) return Vector2.Lerp(path[i - 1], path[i], distance / Mathf.Max(0.00001f, segment));
            distance -= segment;
        }
        return path[path.Count - 1];
    }

    private void OnDisable() => Hide();
}
