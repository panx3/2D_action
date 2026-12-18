using UnityEngine;
using State = FallingPressController.CycleState;

/// <summary>Visuals follow the physics head. No extra colliders or movement of the press.</summary>
internal sealed class Stage2PressFeedback
{
    private readonly FallingPressController press;
    private readonly GameObject root;
    private readonly Mesh shade;
    private readonly Color32[] colors;
    private readonly float[] floor;
    private float lastWeight = -1;
    private readonly ParticleSystem clouds;
    private readonly AudioClip creak;
    private readonly AudioClip hiss;
    private readonly System.Random noise = new System.Random(813);
    private Vector3 restHead, restPistons;
    private float nextSpark, nextCreak, nextVent, since;
    private bool loaded;
    private bool visible;

    internal Stage2PressFeedback(FallingPressController press, Material mask, Material steam)
    {
        this.press = press;
        root = new GameObject("Press exhaust and floor shade") { hideFlags = HideFlags.DontSave };
        root.transform.SetParent(press.transform, false);
        root.SetActive(false);
        var strip = new GameObject("Contact shadow", typeof(MeshFilter), typeof(MeshRenderer));
        strip.transform.SetParent(root.transform, false);
        floor = new float[Mathf.CeilToInt(press.HeadWidth * 4) + 1];
        colors = new Color32[floor.Length * 2];
        shade = ProjectFloor();
        strip.GetComponent<MeshFilter>().sharedMesh = shade;
        strip.GetComponent<MeshRenderer>().sharedMaterial = mask;
        strip.GetComponent<MeshRenderer>().sortingOrder = 1;
        clouds = root.AddComponent<ParticleSystem>();
        var main = clouds.main;
        main.loop = false;
        main.playOnAwake = false;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 64;
        var emission = clouds.emission;
        emission.enabled = false;
        var shape = clouds.shape;
        shape.enabled = false;
        var fade = clouds.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(0.95f, 0), new GradientAlphaKey(0.6f, 0.36f), new GradientAlphaKey(0, 1) });
        fade.color = gradient;
        var size = clouds.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 0.45f, 1, 1.75f));
        var drag = clouds.limitVelocityOverLifetime;
        drag.enabled = true;
        drag.limit = 0.8f;
        drag.dampen = 0.065f;
        var renderer = clouds.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = steam;
        renderer.sortingOrder = 4;
        creak = Resources.Load<AudioClip>("EnemyMagnetChainCreak");
        var samples = new float[11025];
        float previous = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            float t = (float)i / samples.Length;
            float n = (float)noise.NextDouble() - 0.5f;
            samples[i] = (n - previous * 0.65f) * Mathf.Clamp01(t * 35) * (1 - t) * (1 - t);
            previous = n;
        }
        hiss = AudioClip.Create("Hydraulic relief", samples.Length, 1, 22050, false);
        hiss.SetData(samples, 0);
    }

    // Sample the static track once. The wide press spans a pit with two slopes and a raised stand.
    private Mesh ProjectFloor()
    {
        var vertices = new Vector3[colors.Length];
        var uv = new Vector2[colors.Length];
        var indices = new int[(floor.Length - 1) * 6];
        var hits = new RaycastHit2D[16];
        var filter = new ContactFilter2D { useTriggers = false };
        filter.SetLayerMask(press.SupportLayers);
        for (int i = 0; i < floor.Length; i++)
        {
            float u = (float)i / (floor.Length - 1);
            float x = (u - 0.5f) * press.HeadWidth;
            Vector2 origin = press.transform.position + new Vector3(x, 0.6f, 0);
            int count = Physics2D.Raycast(origin, Vector2.down, filter, hits, 5);
            for (int j = 0; j < count; j++)
            {
                var hit = hits[j];
                if (hit.rigidbody != null && hit.rigidbody.bodyType != RigidbodyType2D.Static) continue;
                if (hit.collider.GetComponentInParent<FallingPressController>() != null) continue;
                floor[i] = hit.point.y - press.transform.position.y;
                break;
            }
            int v = i * 2;
            vertices[v] = new Vector3(x, floor[i] - 0.52f, 0);
            vertices[v + 1] = new Vector3(x, floor[i] + 0.32f, 0);
            uv[v] = new Vector2(u, 0);
            uv[v + 1] = new Vector2(u, 1);
            if (i == 0) continue;
            int k = (i - 1) * 6;
            indices[k] = v - 2; indices[k + 1] = v - 1; indices[k + 2] = v;
            indices[k + 3] = v; indices[k + 4] = v - 1; indices[k + 5] = v + 1;
        }
        return new Mesh { name = "Press footprint", hideFlags = HideFlags.DontSave,
            vertices = vertices, uv = uv, triangles = indices };
    }

    internal void Tick(bool active)
    {
        if (root == null) return;
        if (active != visible)
        {
            visible = active;
            root.SetActive(active);
        }
        if (loaded && (!active || !press.BallContact.HasValue))
        {
            press.HeadVisual.localPosition = restHead;
            press.PistonVisual.localPosition = restPistons;
            press.VibrateBall(Vector2.zero);
            loaded = false;
            if (active && Time.time - since > 0.1f) Vent(true);
        }
        if (!active) return;
        float proximity = 1 - Mathf.Clamp01(press.CurrentClearance / press.Stroke);
        float warning = press.State == State.Descending ? 1 : press.WarningProgress;
        float weight = Mathf.Max(proximity, warning * 0.72f);
        if (!Mathf.Approximately(lastWeight, weight))
        {
            lastWeight = weight;
            for (int i = 0; i < floor.Length; i++)
            {
                float edge = Mathf.Abs(2f * i / (floor.Length - 1) - 1);
                float alpha = (0.18f + 0.78f * weight) * Mathf.Clamp01((0.62f + weight * 0.55f - edge) * 5);
                colors[i * 2] = colors[i * 2 + 1] = new Color(0.085f, 0.035f, 0.06f, alpha);
            }
            shade.colors32 = colors;
        }
        if (press.BallContact.HasValue && Time.timeScale > 0)
        {
            if (!loaded)
            {
                loaded = true;
                restHead = press.HeadVisual.localPosition;
                restPistons = press.PistonVisual.localPosition;
                since = Time.time;
                nextSpark = since + 0.08f;
                nextCreak = since + 0.12f;
                nextVent = since + 0.48f;
            }
            float t = Time.time - since;
            float force = 0.64f + 0.36f * Mathf.Sin(t * 13 + Mathf.Sin(t * 6));
            float stroke = force * Mathf.Sin(t * 93 + Mathf.Sin(t * 19));
            float lateral = force * Mathf.Cos(t * 74);
            press.HeadVisual.localPosition = restHead + new Vector3(lateral * 0.032f, stroke * 0.058f, 0);
            press.PistonVisual.localPosition = restPistons + Vector3.right * (0.045f * stroke);
            press.VibrateBall(new Vector2(-0.028f * lateral, 0.021f * stroke));
            if (Time.time >= nextSpark)
            {
                press.Strain(noise.Next(2, 6));
                nextSpark = Time.time + noise.Next(65, 170) * 0.001f;
            }
            if (Time.time >= nextCreak)
            {
                press.PlayPressureSound(creak, 0.44f + force * 0.32f);
                nextCreak = Time.time + Mathf.Max(0.32f, creak != null ? creak.length * 0.8f : 0.5f);
            }
            if (Time.time >= nextVent)
            {
                Vent(false);
                nextVent = Time.time + 0.68f;
            }
        }
    }

    private void Vent(bool release)
    {
        press.PlayPressureSound(hiss, release ? 0.44f : 0.18f);
        for (int side = -1; side <= 1; side += 2)
            for (int i = 0; i < (release ? 11 : 5); i++)
                Emit(side * press.HeadWidth * 0.30f, press.CurrentClearance + 2,
                    side * (2 + i * 0.65f), 1 + i % 3, 0.32f + i * 0.035f,
                    0.46f + i * 0.06f, new Color(0.89f, 0.95f, 1, 0.65f));
    }

    internal void Land()
    {
        if (!visible || root == null) return;
        float half = press.HeadWidth * 0.5f;
        // Dust rolls out across the full width. Two short jets vent at the head shoulders.
        int count = Mathf.Clamp(Mathf.CeilToInt(half * 2), 9, 23);
        for (int side = -1; side <= 1; side += 2)
        {
            for (int i = 0; i < count; i++)
            {
                float u = (i + 0.5f) / count;
                int sample = Mathf.RoundToInt((side * u + 1) * 0.5f * (floor.Length - 1));
                Emit(side * u * half, floor[sample] + 0.09f, side * (1 + 5 * u), 0.6f + (i % 4) * 0.38f,
                    0.55f + u * 0.35f, 0.55f + (i % 3) * 0.15f, new Color(0.95f, 0.66f, 0.43f, 0.7f));
            }
            for (int i = 0; i < 8; i++)
                Emit(side * (half - 0.1f), 1.47f, side * (3 + i), 0.7f + (i % 3) * 0.6f,
                    0.37f + i * 0.046f, 0.48f + i * 0.065f, new Color(0.88f, 0.91f, 1, 0.62f));
        }
    }

    private void Emit(float x, float y, float vx, float vy, float life, float size, Color color)
    {
        clouds.Emit(new ParticleSystem.EmitParams {
            position = root.transform.position + new Vector3(x, y, 0),
            velocity = new Vector3(vx, vy, 0), startLifetime = life, startSize = size,
            rotation = vx * 31, startColor = color
        }, 1);
    }

    internal void Dispose()
    {
        if (hiss != null) Object.Destroy(hiss);
        if (shade != null) Object.Destroy(shade);
        if (root != null) Object.Destroy(root);
    }
}
