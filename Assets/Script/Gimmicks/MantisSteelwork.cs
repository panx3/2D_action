using UnityEngine;

/// <summary>時計台の手前の鉄骨。切断前後で同じ画素を使い、支柱の根元は戦闘中も残す。</summary>
internal sealed class MantisSteelwork
{
    private const int Width = 80, Ppu = 32, CutMargin = Width / 4;
    // Extend by complete bays so the splice and the scale of the rivets stay fixed.
    private const int Joint = 144 + 8 * 78, Height = Joint + 12 * 78;
    private readonly bool foreground;
    private readonly int baseOrder;
    private readonly Sprite[] parts = new Sprite[6];
    private readonly SpriteRenderer[] bases = new SpriteRenderer[2], tops = new SpriteRenderer[2];
    private readonly SpriteRenderer[] seams = new SpriteRenderer[4], debris = new SpriteRenderer[24];
    private readonly SpriteRenderer[] slashes = new SpriteRenderer[2], steam = new SpriteRenderer[16];
    private readonly Transform root;
    private readonly Vector3[] joints = new Vector3[2];
    private readonly float parallaxX;

    public MantisSteelwork(Transform parent, Camera camera, bool foreground)
    {
        this.foreground = foreground;
        baseOrder = foreground ? 35 : -7; // Ground is -1. Keep even the rear flash behind it.
        root = new GameObject(foreground ? "Near steelwork" : "Rear steelwork").transform;
        root.SetParent(parent, false);
        float scale = foreground ? 1.34f : 0.82f;
        root.localScale = Vector3.one * scale;
        parallaxX = foreground ? -0.18f : 0.12f;
        // Anchor at the encounter, not the stage spawn hundreds of units to the left.
        // Move the whole assembly so the cut, fasteners and vent inherit the same offset.
        if (camera != null)
        {
            var layer = root.gameObject.AddComponent<ParallaxLayer2D>();
            layer.ParallaxX = parallaxX;
            layer.ParallaxY = 0f;
            root.position += Vector3.right * ((camera.transform.position.x - parent.position.x) * layer.ParallaxX);
            layer.Initialize(camera.transform);
        }
        BuildSprites();
        for (int i = 0; i < 2; i++)
        {
            slashes[i] = Part("Severing arc", parts[4], 4);
            slashes[i].flipX = i == 0;
            slashes[i].transform.localPosition = joints[i];
            bases[i] = Part("Riveted pier", parts[0], 0);
            tops[i] = Part("Sheared column", parts[1], 1);
            bases[i].flipX = tops[i].flipX = i == 0;
            bases[i].transform.localPosition = joints[i];
            for (int j = 0; j < 2; j++)
            {
                var seam = seams[2 * i + j] = Part("Hot steel", parts[2], 2);
                seam.transform.SetParent(j == 0 ? bases[i].transform : tops[i].transform, false);
                seam.flipX = i == 0;
                seam.transform.localPosition = Vector3.up * ((j == 0 ? -1f : 1f) / Ppu);
            }
        }
        for (int i = 0; i < debris.Length; i++)
            debris[i] = Part("Ejected rivet", parts[3], 3);
        for (int i = 0; i < steam.Length; i++)
            steam[i] = Part("Ruptured pipe", parts[5], 2);
        Reset();
    }

    private SpriteRenderer Part(string name, Sprite sprite, int offset)
    {
        var r = new GameObject(name).AddComponent<SpriteRenderer>();
        r.transform.SetParent(root, false);
        r.sprite = sprite;
        r.sortingOrder = baseOrder + offset;
        if (sprite == parts[0] || sprite == parts[1])
        {
            if (foreground)
                r.gameObject.AddComponent<ForegroundElement>().ConfigureFixed(baseOrder + offset, 0.28f, 0.12f,
                    new Color(0.76f, 0.74f, 0.82f));
            else
                r.color = new Color(0.93f, 0.8f, 0.76f, 0.92f);
        }
        return r;
    }

    public void Place(Vector2 left, Vector2 right, float playerX, float cameraX, float blend)
    {
        float scale = root.localScale.x;
        float halfWidth = Width * 0.5f / Ppu * scale;
        for (int i = 0; i < 2; i++)
        {
            Vector2 point = i == 0 ? left : right;
            if (blend > 0f)
            {
                int side = i == 0 ? -1 : 1;
                float x = side * (point.x + cameraX * parallaxX);
                float actor = playerX * side;
                float minimum = (foreground ? 1.65f : 1.28f) + halfWidth;
                float gap = (foreground ? 1.38f : 1.16f) + halfWidth;
                // Keep the inner pair between the actors only if there is enough room.
                float clear = Mathf.Max(x, minimum);
                if (Mathf.Abs(clear - actor) < gap)
                    clear = !foreground && actor - gap >= minimum ? actor - gap : actor + gap;
                point.x += side * (clear - x) * blend;
            }
            joints[i] = point / scale;
            bases[i].transform.localPosition = tops[i].transform.localPosition =
                slashes[i].transform.localPosition = joints[i];
        }
    }

    public void Reset()
    {
        for (int i = 0; i < 2; i++)
        {
            tops[i].enabled = true;
            tops[i].transform.localPosition = joints[i];
            tops[i].transform.localRotation = Quaternion.identity;
        }
        foreach (var r in steam) r.enabled = false;
        foreach (var r in slashes) r.enabled = false;
        foreach (var r in seams) r.enabled = false;
        foreach (var r in debris) r.enabled = false;
    }

    public Vector3 JointPosition(int i) => root.TransformPoint(joints[i]);

    public void Collapse(int i, float t)
    {
        // First slip along the cut, then peel away from the last fastener and fall.
        int side = i == 0 ? -1 : 1;
        slashes[i].enabled = t < 0.32f;
        float flash = 1f - Mathf.SmoothStep(0f, 1f, t / 0.32f);
        slashes[i].color = new Color(1f, 1f, 1f, flash);
        slashes[i].transform.localScale = Vector3.one * Mathf.Lerp(0.52f, 1.12f, Mathf.Clamp01(t / 0.09f));
        VentPipe(i, side, t);
        float slip = Mathf.SmoothStep(0, 1, t / 0.21f);
        float fall = Mathf.Max(0, t - (foreground ? 0.29f : 0.22f));
        float tilt = 5f * slip + 76f * fall * fall;
        tops[i].transform.localRotation = Quaternion.Euler(0, 0, -side * tilt);
        tops[i].transform.localPosition = joints[i] + new Vector3(side * (0.44f * slip + 1.5f * fall),
            -0.18f * slip - 15f * fall * fall);
        tops[i].enabled = fall < 1.04f;
        float cooling = Mathf.Clamp01((t - 0.09f) / 1.25f);
        Color heat = Color.Lerp(new Color(1f, 0.72f, 0.12f), new Color(0.64f, 0.045f, 0f, 0f), cooling);
        for (int j = 0; j < 2; j++)
        {
            SpriteRenderer seam = seams[2 * i + j];
            seam.enabled = cooling < 1f && (j == 0 || tops[i].enabled);
            seam.color = Color.Lerp(Color.white, heat, Mathf.Clamp01(t / 0.32f));
        }
        for (int j = i; j < debris.Length; j += 2)
        {
            float age = t - j % 5 * 0.033f;
            var chip = debris[j];
            chip.enabled = age >= 0f && age < 1f;
            if (!chip.enabled) continue;
            float x = (j * 7 % 19 - 9) * 0.103f;
            chip.transform.localPosition = joints[i] + new Vector3(side * x * (1f + 5f * age),
                -x * 0.46f + age * (2f + j % 7 - age * 18f));
            chip.transform.localRotation = Quaternion.Euler(0, 0, side * (j * 23 + (420 + j * 31) * age));
            chip.transform.localScale = new Vector3(j % 3 == 0 ? 2.6f : 1f, 1f, 1f);
            chip.color = Color.Lerp(new Color(1f, 0.75f, 0.25f), Color.white, age * 3f);
        }
    }

    private void VentPipe(int i, int side, float t)
    {
        for (int j = i; j < steam.Length; j += 2)
        {
            float age = (t - 0.17f - (j / 2) * 0.092f) / 0.74f;
            var puff = steam[j];
            puff.enabled = age > 0 && age < 1f;
            if (!puff.enabled) continue;
            float drift = 0.45f + age * (0.85f + Mathf.Sin(j + age * 5f) * 0.56f);
            puff.transform.localPosition = joints[i] + new Vector3(side * drift, -0.2f + age * 2.9f);
            puff.transform.localRotation = Quaternion.Euler(0, 0, j * 70f + side * age * 90f);
            puff.transform.localScale = Vector3.one * (0.16f + age * 1.47f);
            puff.color = new Color(1f, 0.89f, 0.74f, 0.88f * (1f - age) * (1f - age));
        }
    }

    private void BuildSprites()
    {
        // Back braces, two flanged rails and a copper service pipe, sampled in local pixels.
        // Keep the transparent half out of each renderer's overlap bounds after the cut.
        const int topStart = Joint - CutMargin;
        var bottom = new Color32[Width * (Joint + CutMargin)];
        var top = new Color32[Width * (Height - topStart)];
        var glow = new Color32[Width * 64];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            int index = y * Width + x;
            int cut = Joint - (x - Width / 2) / 2;
            int dy = y - cut;
            int ink = Girder(x, y, foreground);
            if (ink == 0) continue;
            int grain = ((x * 71 ^ y * 137 ^ x * y * 17) & 15) - 8;
            if (Mathf.Abs(dy) <= 5)
            {
                int d = Mathf.Abs(dy);
                glow[(32 + y - Joint) * Width + x] = d <= 1 ? new Color32(255, 255, 211, 255) :
                    new Color32(255, 117, 13, (byte)(240 - d * 39));
            }
            var col = new Color32((byte)((ink >> 16) + grain), (byte)(((ink >> 8) & 255) + grain),
                (byte)((ink & 255) + grain), 255);
            if (dy < 0) bottom[index] = col;
            else top[index - topStart * Width] = col;
        }
        parts[0] = Make(bottom, Width, Joint + CutMargin, Joint);
        parts[1] = Make(top, Width, Height - topStart, CutMargin);
        parts[2] = Make(glow, Width, 64, 32);
        var bolt = new Color32[64];
        for (int i = 0; i < 64; i++)
        {
            int x = i % 8, y = i / 8;
            int d = Mathf.Max(Mathf.Abs(x - 4), Mathf.Abs(y - 4));
            bolt[i] = d >= 4 ? Color.clear : d == 3 ? new Color32(32, 17, 27, 255) :
                y > 4 ? new Color32(255, 209, 123, 255) : new Color32(116, 65, 48, 255);
        }
        parts[3] = Make(bolt, 8, 8, 4);

        var arc = new Color32[184 * 104];
        for (int x = -92; x < 92; x++)
        for (int y = -52; y < 52; y++)
        {
            float taper = 1f - Mathf.Abs(x) / 92f;
            float d = Mathf.Abs(y + x * 0.5f);
            float flare = Mathf.Abs(x - 14) * 7 + Mathf.Abs(y + 7);
            arc[(y + 52) * 184 + x + 92] = d < taper * 2.8f || flare < 23 ? new Color32(255, 255, 244, 255) :
                d < taper * 5f || flare < 38 ? new Color32(97, 244, 255, 245) :
                d < taper * 13f ? new Color32(18, 146, 255, 115) : default;
        }
        parts[4] = Make(arc, 184, 104, 52);
        var vapor = new Color32[32 * 32];
        for (int y = 0; y < 32; y++)
        for (int x = 0; x < 32; x++)
        {
            float d = Mathf.Min(Vector2.Distance(new Vector2(x, y), new Vector2(12, 13)),
                Mathf.Min(Vector2.Distance(new Vector2(x, y), new Vector2(18, 21)),
                    Vector2.Distance(new Vector2(x, y), new Vector2(22, 12)) + 2));
            vapor[y * 32 + x] = d < 7 ? new Color32(254, 248, 224, 224) :
                d < 10 ? new Color32(175, 185, 203, 167) : default;
        }
        parts[5] = Make(vapor, 32, 32, 16);
    }

    // Rolled metal, warm rim light and chipped enamel. Use the same lighting
    // across both layers, with copper pipework on the rear supports.
    private static int Bolt(int dx, int dy, int radius)
    {
        int d = dx * dx + dy * dy;
        if (d > radius * radius) return 0;
        if (d > (radius - 1) * (radius - 1)) return 0x140f21;
        if (dy < -1) return 0x522536;
        if (dx == -1 && dy == 1) return 0xfff9b4;
        return dy - dx > 0 ? 0xffcf63 : dy - dx == 0 ? 0xba742b : 0x694635;
    }

    private static int Enamel(int x, int y, bool front)
    {
        float wear = Mathf.PerlinNoise(x * 0.19f, y * 0.14f) + 0.4f * Mathf.PerlinNoise(x * 0.61f, y * 0.48f);
        if (wear > 1.04f) return 0xd67539;
        if (wear > 0.95f) return 0x874133;
        if (wear < 0.44f) return front ? 0x253531 : 0x492638;
        return front ? 0x47583c : 0x874539;
    }

    private static int Girder(int x, int y, bool front)
    {
        int pitch = front ? 100 : 86;
        int row = y % pitch;
        int rail = Mathf.Min(x, Width - 1 - x);
        int u = x < Width / 2 ? rail : 16 - rail;
        int ink = 0;
        // One brace passes behind the other, with a contact shadow at the crossing.
        int diagonal = (row - pitch / 2) * 64 / (pitch - 20);
        int upper = x - 40 - diagonal;
        int lower = x - 40 + diagonal;
        if (Mathf.Abs(lower) < 8)
            ink = Mathf.Abs(lower) >= 5 || Mathf.Abs(upper) < 11 ? 0x161427 :
                lower == -4 ? 0xaa8040 : Enamel(x, y, front);
        if (Mathf.Abs(upper) < 8)
            ink = Mathf.Abs(upper) >= 6 ? 0x171327 : upper == -5 ? 0xffbc67 :
                upper == -4 ? 0x995934 : upper >= 4 ? 0x23232c : Enamel(x, y, front);
        if (rail < 17)
        {
            ink = u < 2 || u >= 15 ? 0x130e20 : u == 2 ? 0xf39448 :
                u == 3 ? 0x996d42 : u < 12 ? Enamel(x, y, front) : u == 13 ? 0x43504c : 0x222337;
            int stud = Bolt(rail - 8, (row + 1) % 16 - 8, 3);
            if (stud != 0) ink = stud;
        }
        if (row < 19)
        {
            ink = row < 3 || row > 16 ? 0x150e1e : row == 16 ? 0xd58a45 :
                row == 15 ? 0x8d6f39 : row < 6 ? 0x252035 : Enamel(x, y, front);
            if (rail > 19 && rail < 24)
            {
                int stud = Bolt(rail - 21, row - 10, 3);
                if (stud != 0) ink = stud;
            }
        }
        if (rail <= 18 && row < 21)
        {
            ink = rail == 0 || rail == 18 || row < 2 || row == 20 ? 0x150f22 :
                row == 19 || u == 1 ? 0xac8049 : row < 4 ? 0x201829 : Enamel(x, y, front);
            int bolt = Bolt(rail - (rail < 10 ? 5 : 14), row - (row < 11 ? 6 : 15), 4);
            if (bolt != 0) ink = bolt;
        }
        // Clamped service pipe, narrow on the front truss and heavier at the rear.
        int pipe = x - (front ? 54 : 50);
        if (x <= 62 && pipe >= 0)
        {
            ink = pipe == 0 || x == 62 ? 0x171223 : pipe == 1 ? 0x73342e :
                pipe == 2 ? 0xffbd65 : pipe <= 4 ? 0xb96236 : x == 60 ? 0x834039 : 0x412130;
            if (row % 43 < 8) ink = row % 43 == 7 ? 0xe69250 : row % 43 < 2 ? 0x140f21 : 0x633136;
        }
        return ink;
    }

    private static Sprite Make(Color32[] pixels, int width, int height, int pivot)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        tex.SetPixels32(pixels);
        tex.Apply(false, true);
        return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, pivot / (float)height),
            Ppu, 0, SpriteMeshType.FullRect);
    }

    public void Dispose()
    {
        foreach (var sprite in parts)
        {
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }
    }
}
