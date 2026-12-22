using UnityEngine;

/// <summary>Stage3 の遠景の雨幕と、足場まで降って跳ねる手前の雨。</summary>
[RequireComponent(typeof(Camera)), DisallowMultipleComponent, DefaultExecutionOrder(1100)]
public sealed class Stage3Storm : MonoBehaviour
{
    [SerializeField] private CompositeCollider2D ground;
    [SerializeField] private Material rainMaterial;
    [SerializeField] private AudioClip rain, thunder;
    [SerializeField, Range(0, 1)] private float rainVolume = 0.16f, thunderVolume = 0.49f;
    [SerializeField, Min(1)] private float minimumInterval = 10f, maximumInterval = 19f;

    private static readonly int Backlight = Shader.PropertyToID("_SV_Backlight");
    private readonly System.Random random = new System.Random();
    private readonly Drop[] distant = new Drop[1050], near = new Drop[375];
    private readonly RaycastHit2D[] hits = new RaycastHit2D[8];
    private ContactFilter2D filter;
    private Camera view;
    private Stage3Sanctum sanctum;
    private float roofX;
    private RainMesh curtain, spray;
    private AudioSource rainfall, rumble;
    private Vector2 center, extent;
    private float nextStrike, flash, strikeAge = 100f, thunderDelay;
    private bool primed;

    private struct Drop
    {
        public Vector2 origin, velocity, normal;
        public float age, travel, size;
        public float SplashTime => normal.y > 0 ? 0.16f * size : 0;
    }

    private float Range(float min, float max) => Mathf.Lerp(min, max, (float)random.NextDouble());

    private void Awake()
    {
        view = GetComponent<Camera>();
        sanctum = GetComponent<Stage3Sanctum>();
        filter.SetLayerMask(1 << ground.gameObject.layer);
        filter.useTriggers = false;
        // Moonlit Mist is at -61. Everything from the station to the chain draws over the flash.
        curtain = new RainMesh(transform, rainMaterial, "Rain curtain", -60, distant.Length + 1);
        spray = new RainMesh(transform, rainMaterial, "Rain and spray", 36, near.Length * 4);
        rainfall = AddSource(curtain, rain, rainVolume, true);
        rumble = AddSource(spray, thunder, thunderVolume, false);
        nextStrike = Range(4.5f, 7f);
    }

    private static AudioSource AddSource(RainMesh layer, AudioClip clip, float volume, bool loop)
    {
        var source = layer.root.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.clip = clip;
        source.volume = volume;
        source.loop = loop;
        return source;
    }

    private void OnEnable()
    {
        curtain.root.SetActive(true);
        spray.root.SetActive(true);
        rainfall.Play();
        primed = false;
    }

    private void OnDisable()
    {
        if (curtain != null) curtain.root.SetActive(false);
        if (spray != null) spray.root.SetActive(false);
        Shader.SetGlobalFloat(Backlight, 0);
    }

    private void OnDestroy()
    {
        curtain?.Dispose();
        spray?.Dispose();
    }

    // Scope the world lighting change to this camera, leaving UI and other scenes alone.
    private void OnPreRender() => Shader.SetGlobalFloat(Backlight, flash * 0.993f);
    private void OnPostRender() => Shader.SetGlobalFloat(Backlight, 0);

    private void LateUpdate()
    {
        float dt = Time.deltaTime;
        if (dt <= 0 && primed) return;
        strikeAge += dt;
        nextStrike -= dt;
        if (nextStrike <= 0)
        {
            strikeAge = 0;
            nextStrike = Range(minimumInterval, Mathf.Max(minimumInterval, maximumInterval));
            thunderDelay = Range(0.48f, 1.32f);
        }
        if (thunderDelay > 0 && strikeAge >= thunderDelay)
        {
            thunderDelay = 0;
            rumble.pitch = Range(0.87f, 1.08f);
            rumble.Play();
        }
        flash = 1 - Mathf.SmoothStep(0, 1, (strikeAge - 0.085f) / 0.32f);

        Vector2 previous = center;
        center = transform.position;
        roofX = sanctum != null ? sanctum.EntranceX - 1.25f : float.PositiveInfinity;
        float shelter = sanctum != null ? sanctum.Shelter : 0f;
        rainfall.volume = rainVolume * Mathf.Lerp(1f, 0.23f, shelter);
        rumble.volume = thunderVolume * Mathf.Lerp(1f, 0.45f, shelter);
        extent = new Vector2(view.aspect, 1) * view.orthographicSize;
        if ((center - previous).sqrMagnitude > extent.y * extent.y) primed = false;
        float wind = -0.24f + 0.065f * Mathf.Sin(Time.time * 0.87f) + 0.035f * Mathf.Sin(Time.time * 2.3f);
        Color sky = Color.Lerp(new Color(0.013f, 0.034f, 0.085f, 0.35f), Color.white, flash);
        Color haze = Color.Lerp(new Color(0.052f, 0.104f, 0.18f, 0.14f), new Color(0.87f, 0.94f, 1, 1), flash);
        Vector2 cover = extent * 1.1f;
        curtain.Quad(Vector2.down * cover.y, Vector2.up * cover.y, Vector2.right * cover.x, haze, sky);
        DrawRain(distant, curtain, wind, dt, false);
        DrawRain(near, spray, wind, dt, true);
        primed = true;
    }

    private void Spawn(ref Drop drop, float wind, bool foreground)
    {
        float height = 2 * extent.y + 2;
        float slope = wind + Range(-0.045f, 0.045f);
        float speed = foreground ? Range(22, 32) : Range(12, 21);
        float width = extent.x + 2.5f;
        drop.origin = center + new Vector2(Range(-width, width) - slope * height * 0.5f, extent.y + 1);
        drop.velocity = new Vector2(slope, -1) * speed;
        drop.travel = height / speed;
        drop.size = Range(0.65f, 1.25f);
        drop.normal = Vector2.zero;
        if (foreground)
        {
            // Static tilemap. Trace just once per drop, including the sloped viaduct.
            int count = Physics2D.Raycast(drop.origin, drop.velocity, filter, hits, drop.velocity.magnitude * drop.travel);
            for (int i = 0; i < count; ++i)
            {
                if (hits[i].collider != ground) continue;
                drop.travel *= hits[i].fraction;
                if (hits[i].fraction > 0) drop.normal = hits[i].normal;
                break;
            }
        }
        drop.age = primed ? 0 : Range(0, drop.travel + drop.SplashTime);
    }

    private void DrawRain(Drop[] drops, RainMesh mesh, float wind, float dt, bool foreground)
    {
        Color tint = Color.Lerp(new Color(0.45f, 0.69f, 0.94f), new Color(0.05f, 0.09f, 0.15f), flash);
        for (int i = 0; i < drops.Length; ++i)
        {
            ref Drop d = ref drops[i];
            d.age += dt;
            if (!primed || d.age >= d.travel + d.SplashTime) Spawn(ref d, wind, foreground);
            Vector2 p = d.origin + d.velocity * Mathf.Min(d.age, d.travel) - center;
            if (foreground && p.x + center.x > roofX) continue;
            if (d.age < d.travel)
            {
                tint.a = (foreground ? 0.41f : 0.19f) * d.size;
                Color tail = tint;
                tail.a *= 0.16f;
                mesh.Quad(p, p - d.velocity * (0.026f * d.size),
                    Vector2.right * (foreground ? 0.021f : 0.014f) * d.size, tint, tail);
            }
            else if (d.normal.y > 0)
            {
                float t = (d.age - d.travel) / d.SplashTime;
                Vector2 tangent = new Vector2(d.normal.y, -d.normal.x);
                tint.a = 0.84f * (1 - t * t);
                Vector2 spread = tangent * (0.04f + t * 0.22f) * d.size;
                mesh.Quad(p, p + d.normal * 0.04f, spread, tint, tint);
                for (int j = -1; j <= 1; ++j)
                {
                    float rise = j == 0 ? 0.24f : 0.14f;
                    Vector2 bead = p + d.normal * (rise * 4 * t * (1 - t) * d.size) + spread * (j - 0.24f);
                    mesh.Quad(bead, bead + d.normal * 0.062f, tangent * 0.028f, tint, tint);
                }
            }
        }
        mesh.Upload();
    }

    // Two dynamic meshes, no GameObject or managed allocation per raindrop.
    private sealed class RainMesh
    {
        public readonly GameObject root;
        private readonly Mesh mesh;
        private readonly Vector3[] vertices;
        private readonly Color32[] colors;
        private readonly int[] indices;
        private int count;

        public RainMesh(Transform camera, Material material, string name, int order, int capacity)
        {
            root = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            root.transform.SetParent(camera, false);
            root.transform.localPosition = Vector3.forward * 10;
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            mesh = new Mesh { name = name };
            mesh.MarkDynamic();
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            vertices = new Vector3[capacity * 4];
            colors = new Color32[vertices.Length];
            indices = new int[vertices.Length];
            for (int i = 0; i < indices.Length; ++i) indices[i] = i;
        }

        public void Quad(Vector2 a, Vector2 b, Vector2 halfWidth, Color start, Color end)
        {
            vertices[count] = a - halfWidth;
            vertices[count + 1] = a + halfWidth;
            vertices[count + 2] = b + halfWidth;
            vertices[count + 3] = b - halfWidth;
            colors[count] = colors[count + 1] = start;
            colors[count + 2] = colors[count + 3] = end;
            count += 4;
        }

        public void Upload()
        {
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetIndices(indices, 0, count, MeshTopology.Quads, 0);
            count = 0;
        }

        public void Dispose()
        {
            Destroy(mesh);
            Destroy(root);
        }
    }
}
