using UnityEngine;

namespace CellView
{
    /// <summary>U2 (GAMEPLAY.md 3-A): the ground the developing body has so far. A coarse field over the layout grid with two
    /// channels, both 0..1 and only ever rising while the body grows in the womb:
    /// - Ground: where creatures are, walked or rode, and the tissue their organs have built round them;
    /// - Vessel: where blood has ridden or vessel lining cells sit (a trunk channel or capillary loop exists only there).
    /// Everything else is darkness: the flesh shader sinks it below the plain tissue and melts it into the background, and
    /// WorldLayout mirrors the same sinking on the CPU (creatures stand on what is drawn). Cosmetic and read-only on the kernel;
    /// written only by <see cref="EmbryoGrowth"/> from the shown creature positions and the organs' stages. Off (everything
    /// revealed) after birth and in worlds without a womb, so the adult world is drawn exactly as before.</summary>
    public sealed class Territory
    {
        public const float Step = 0.8f;   // the layout grid step: hidden edges follow the terrain vertices
        /// <summary>Reveal of a field value: hidden below Lo, shown above Hi (mirrored in CellViewFlesh.shader).</summary>
        public const float Lo = 0.3f, Hi = 0.62f;
        /// <summary>How far hidden ground sinks below the plain tissue (mirrored in the shader).</summary>
        public const float SinkDepth = 3.2f;
        public readonly int W, H;
        public readonly Vector2 Min;
        public readonly float[] Ground, Vessel;
        readonly float[] jag;        // fixed irregularity of each cell (-1..1): ragged organic edges, deterministic
        readonly byte[] inBody;      // 1 inside the body outline (connective spread stays inside it)
        readonly float[] bodyQ;      // radial position against the body outline (WorldLayout.BodyQ): below 1 inside
        float[] tmp;
        int fills;
        /// <summary>True while the territory limits what is drawn (gestation); false = everything shown.</summary>
        public bool On { get; private set; }
        /// <summary>Bounding box (cells) of the ground shown so far; empty when nothing.</summary>
        int bx0, by0, bx1, by1;
        public bool Dirty;
        int dx0, dy0, dx1 = -1, dy1 = -1;   // changed cells since the last upload (inclusive rectangle)
        void Touch(int i0, int j0, int i1, int j1)
        {
            if (dx1 < dx0) { dx0 = i0; dy0 = j0; dx1 = i1; dy1 = j1; }
            else { if (i0 < dx0) dx0 = i0; if (j0 < dy0) dy0 = j0; if (i1 > dx1) dx1 = i1; if (j1 > dy1) dy1 = j1; }
            Dirty = true;
        }
        void TouchAll() => Touch(0, 0, W - 1, H - 1);
        public long Stamps, CellsWritten;
        Texture2D tex;

        public Territory(WorldLayout L)
        {
            Min = L.GridMin;
            W = Mathf.CeilToInt((L.GridW - 1) * L.GridStep / Step) + 1;
            H = Mathf.CeilToInt((L.GridH - 1) * L.GridStep / Step) + 1;
            Ground = new float[W * H]; Vessel = new float[W * H]; jag = new float[W * H]; inBody = new byte[W * H]; bodyQ = new float[W * H];
            for (int j = 0; j < H; j++)
                for (int i = 0; i < W; i++)
                {
                    var p = Min + new Vector2(i, j) * Step;
                    int k = j * W + i;
                    jag[k] = Mathf.Clamp(Noise.Fbm(p.x * 0.16f, p.y * 0.16f, L.Seed + 71U, 3) * 2f - 1f, -1f, 1f);
                    bodyQ[k] = L.BodyQ(p, out _);
                    inBody[k] = (byte)(bodyQ[k] < 1.06f ? 1 : 0);
                }
            SetAll(1f); On = false;
        }

        void SetAll(float v)
        {
            for (int k = 0; k < Ground.Length; k++) { Ground[k] = v; Vessel[k] = v; }
            if (v > 0f) { bx0 = 0; by0 = 0; bx1 = W - 1; by1 = H - 1; } else { bx0 = W; by0 = H; bx1 = -1; by1 = -1; }
            TouchAll();
        }

        /// <summary>Gestation starts (or restarts): nothing is there yet.</summary>
        public void Begin() { SetAll(0f); On = true; }
        /// <summary>No womb, or after birth once the whole body is shown: everything is there and the field is off.</summary>
        public void End() { SetAll(1f); On = false; }

        static float Smooth(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }
        /// <summary>How much of a field value is shown (0 hidden .. 1 shown); mirrored in the shader.</summary>
        public static float Shown(float v) => Smooth(Lo, Hi, v);

        /// <summary>Reveals ground (and vessel when vesselRadius > 0) round p: 1 within 40 % of the radius, fading to 0 at the
        /// radius, its edge made ragged by the fixed per-cell irregularity. Values only rise.</summary>
        public void Stamp(Vector2 p, float radius, float vesselRadius)
        {
            if (!On) return;
            float rmax = Mathf.Max(radius, vesselRadius) * 1.3f;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((p.x - rmax - Min.x) / Step)), i1 = Mathf.Min(W - 1, Mathf.CeilToInt((p.x + rmax - Min.x) / Step));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((p.y - rmax - Min.y) / Step)), j1 = Mathf.Min(H - 1, Mathf.CeilToInt((p.y + rmax - Min.y) / Step));
            if (i0 > i1 || j0 > j1) return;
            Stamps++;
            float ir = radius > 0f ? 1f / radius : 0f, iv = vesselRadius > 0f ? 1f / vesselRadius : 0f;
            bool any = false;
            for (int j = j0; j <= j1; j++)
            {
                float dz = Min.y + j * Step - p.y;
                int row = j * W;
                for (int i = i0; i <= i1; i++)
                {
                    float dx = Min.x + i * Step - p.x;
                    int k = row + i;
                    float d = Mathf.Sqrt(dx * dx + dz * dz) * (1f + 0.22f * jag[k]);
                    if (radius > 0f)
                    {
                        float g = 1f - Smooth(0.4f, 1f, d * ir);
                        if (g > Ground[k]) { if (Ground[k] < Hi && g >= Hi) Grow(i, j); Ground[k] = g; any = true; CellsWritten++; }
                    }
                    if (vesselRadius > 0f)
                    {
                        float v = 1f - Smooth(0.45f, 1f, d * iv);
                        if (v > Vessel[k]) { Vessel[k] = v; any = true; }
                    }
                }
            }
            if (any) Touch(i0, j0, i1, j1);
        }

        /// <summary>Reveals ground inside an organ's own shape: points whose distance from the centre, over the organ's radius at
        /// that angle, is below `extent` (ragged edge).</summary>
        public void RevealShape(WorldLayout L, Region r, float extent)
        {
            if (!On || extent <= 0f) return;
            float rmax = r.Radius * 1.3f * extent + Step;
            int i0 = Mathf.Max(0, Mathf.FloorToInt((r.Center.x - rmax - Min.x) / Step)), i1 = Mathf.Min(W - 1, Mathf.CeilToInt((r.Center.x + rmax - Min.x) / Step));
            int j0 = Mathf.Max(0, Mathf.FloorToInt((r.Center.y - rmax - Min.y) / Step)), j1 = Mathf.Min(H - 1, Mathf.CeilToInt((r.Center.y + rmax - Min.y) / Step));
            bool any = false;
            for (int j = j0; j <= j1; j++)
                for (int i = i0; i <= i1; i++)
                {
                    var v = Min + new Vector2(i, j) * Step - r.Center;
                    int k = j * W + i;
                    float d = v.magnitude / Mathf.Max(L.ShapeRadius(r, Mathf.Atan2(v.y, v.x)) * extent, 0.5f) * (1f + 0.18f * jag[k]);
                    float g = 1f - Smooth(0.75f, 1f, d);
                    if (g > Ground[k]) { if (Ground[k] < Hi && g >= Hi) Grow(i, j); Ground[k] = g; any = true; }
                }
            if (any) Touch(i0, j0, i1, j1);
        }

        /// <summary>The skin rim (a ring along the body outline): reveals the band round the outline, as wide as `extent` of the rim.</summary>
        public void RevealRim(float extent)
        {
            if (!On || extent <= 0f) return;
            bool any = false;
            for (int k = 0; k < Ground.Length; k++)
            {
                float d = Mathf.Abs(bodyQ[k] - 0.95f) / (0.09f * extent) * (1f + 0.25f * jag[k]);
                float g = 1f - Smooth(0.7f, 1f, d);
                if (g > Ground[k]) { if (Ground[k] < Hi && g >= Hi) Grow(k % W, k / W); Ground[k] = g; any = true; }
            }
            if (any) TouchAll();
        }

        /// <summary>Reveals a stretch of a channel (ground and vessel) along a path from fraction a to b.</summary>
        public void RevealPath(Path2 path, float a, float b, float radius)
        {
            if (!On || path == null) return;
            float len = Mathf.Abs(b - a) * path.Length;
            int n = Mathf.Max(1, Mathf.CeilToInt(len / (Step * 1.5f)));
            for (int s = 0; s <= n; s++) Stamp(path.At(Mathf.Lerp(a, b, s / (float)n), out _), radius, radius);
        }

        /// <summary>Connective tissue spreading from the ground already there by one cell (inside the body outline only). Returns
        /// the number of cells that came to be shown.</summary>
        public int Spread(float amount)
        {
            if (!On) return 0;
            if (tmp == null) tmp = new float[Ground.Length];
            System.Array.Copy(Ground, tmp, Ground.Length);
            int grew = 0;
            TouchAll();
            for (int j = 1; j < H - 1; j++)
                for (int i = 1; i < W - 1; i++)
                {
                    int k = j * W + i;
                    if (inBody[k] == 0) continue;
                    float m = Mathf.Max(Mathf.Max(tmp[k - 1], tmp[k + 1]), Mathf.Max(tmp[k - W], tmp[k + W]));
                    float g = Mathf.Min(m, Ground[k] + amount * (0.75f + 0.25f * jag[k]));
                    if (g > Ground[k]) { if (Ground[k] < Hi && g >= Hi) { Grow(i, j); grew++; } Ground[k] = g; Dirty = true; }
                }
            return grew;
        }

        /// <summary>After birth: the rest of the body fills in from what is there (ground and vessels), a little each call.
        /// Returns true once everything is shown.</summary>
        public bool FillStep(float amount)
        {
            if (!On) return true;
            if ((fills++ & 3) == 0) Spread(4f * amount);   // grows out from what is there (every fourth call: the costly part)
            bool done = true;
            for (int k = 0; k < Ground.Length; k++)
            {
                if (Ground[k] < 1f) { Ground[k] = Mathf.Min(1f, Ground[k] + amount * 0.25f); done = false; }
                if (Vessel[k] < 1f) { Vessel[k] = Mathf.Min(1f, Mathf.Max(Vessel[k] + amount * 0.5f, Ground[k] * 0.9f)); done = false; }
            }
            TouchAll();
            if (done) End();
            return done;
        }

        /// <summary>Share of the body outline shown so far (0..1; 1 when off).</summary>
        public float ShownShare()
        {
            if (!On) return 1f;
            int n = 0, s = 0;
            for (int k = 0; k < Ground.Length; k++) if (inBody[k] != 0) { n++; if (Ground[k] >= Hi) s++; }
            return s / (float)Mathf.Max(n, 1);
        }

        void Grow(int i, int j) { if (i < bx0) bx0 = i; if (i > bx1) bx1 = i; if (j < by0) by0 = j; if (j > by1) by1 = j; }

        /// <summary>World rectangle of the ground shown so far (cells at or above Hi); width 0 when there is none.</summary>
        public Rect ShownBounds => bx1 < bx0 ? new Rect(0f, 0f, 0f, 0f) : Rect.MinMaxRect(Min.x + (bx0 - 0.5f) * Step, Min.y + (by0 - 0.5f) * Step, Min.x + (bx1 + 0.5f) * Step, Min.y + (by1 + 0.5f) * Step);

        float Bilinear(float[] f, float x, float z)
        {
            float gx = Mathf.Clamp((x - Min.x) / Step, 0f, W - 1.001f), gz = Mathf.Clamp((z - Min.y) / Step, 0f, H - 1.001f);
            int i = (int)gx, j = (int)gz; float u = gx - i, v = gz - j;
            int k = j * W + i;
            float a = f[k], b = f[k + 1], c = f[k + W], d = f[k + W + 1];
            return (a + (b - a) * u) + ((c + (d - c) * u) - (a + (b - a) * u)) * v;
        }

        /// <summary>True when the nearest cell is fully grown (and its vessel laid, when asked).</summary>
        public bool Full(Vector2 p, bool vessel)
        {
            if (!On) return true;
            int i = Mathf.Clamp(Mathf.RoundToInt((p.x - Min.x) / Step), 0, W - 1), j = Mathf.Clamp(Mathf.RoundToInt((p.y - Min.y) / Step), 0, H - 1);
            int k = j * W + i;
            return Ground[k] >= 0.999f && (!vessel || Vessel[k] >= 0.999f);
        }

        /// <summary>Cell values at a layout grid vertex (the territory uses the layout grid: same origin and step).</summary>
        public float HiddenCell(int k) => On ? 1f - Shown(Ground[k]) : 0f;
        public float ChannelUnformedCell(int k) => On ? 1f - Shown(VesselSoft(k)) : 0f;

        /// <summary>U3: the vessel field at a vertex softened over its four neighbours (weights 2,1,1,1,1), so a channel's edge
        /// slopes over two vertices instead of stepping at one (the stair-step seen close up). The flesh shader does the same
        /// five taps (CellViewFlesh.shader, vessel at texel centres).</summary>
        public float VesselSoft(int k)
        {
            int i = k % W, j = k / W;
            float a = Vessel[k];
            float l = i > 0 ? Vessel[k - 1] : a, r = i < W - 1 ? Vessel[k + 1] : a, d = j > 0 ? Vessel[k - W] : a, u = j < H - 1 ? Vessel[k + W] : a;
            return (2f * Q(a) + Q(l) + Q(r) + Q(d) + Q(u)) / 6f;
        }
        static float Q(float v) => Mathf.Round(Mathf.Clamp01(v) * 255f) / 255f;   // as the texture stores it

        /// <summary>Ground field at a world point (1 when off).</summary>
        public float GroundAt(float x, float z) => On ? Bilinear(Ground, x, z) : 1f;
        public float VesselAt(float x, float z) => On ? Bilinear(Vessel, x, z) : 1f;
        /// <summary>How hidden the ground is at a point: 0 shown .. 1 darkness (sunk, melted into the background).</summary>
        public float HiddenAt(float x, float z) => On ? 1f - Shown(Bilinear(Ground, x, z)) : 0f;
        /// <summary>How unformed a channel is at a point: 0 where blood or lining cells have been, 1 where none has.</summary>
        public float ChannelUnformedAt(float x, float z) => On ? 1f - Shown(Bilinear(Vessel, x, z)) : 0f;

        // ---------------------------------------------------------------- shader

        static readonly int TexId = Shader.PropertyToID("_CV_Terr"), RectId = Shader.PropertyToID("_CV_TerrRect"), OnId = Shader.PropertyToID("_CV_TerrOn");

        /// <summary>Uploads the field (when changed) and sets the shader globals: _CV_Terr (r ground, g vessel), _CV_TerrRect
        /// (min x, min z, 1 / (W step), 1 / (H step)), _CV_TerrOn (x 1 while on).</summary>
        public void Apply()
        {
            if (tex == null)
            {
                tex = new Texture2D(W, H, TextureFormat.RGBA32, false, true) { name = "CellView territory", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.DontSave };
                TouchAll();
            }
            if (Dirty)
            {
                // only the changed rectangle is converted (the whole texture is uploaded: small)
                if (dx1 < dx0) TouchAll();
                var data = tex.GetPixelData<Color32>(0);
                for (int j = dy0; j <= dy1; j++)
                    for (int i = dx0, k = j * W + dx0; i <= dx1; i++, k++)
                        data[k] = new Color32((byte)(Ground[k] * 255f + 0.5f), (byte)(Vessel[k] * 255f + 0.5f), 0, 255);
                tex.Apply(false, false);
                Dirty = false; dx0 = 0; dy0 = 0; dx1 = -1; dy1 = -1;
            }
            Shader.SetGlobalTexture(TexId, tex);
            // texel centres: uv = ((x - min) / step + 0.5) / W
            Shader.SetGlobalVector(RectId, new Vector4(Min.x - 0.5f * Step, Min.y - 0.5f * Step, 1f / (W * Step), 1f / (H * Step)));
            Shader.SetGlobalVector(OnId, new Vector4(On ? 1f : 0f, 1f / W, 1f / H, 0f));   // y, z: one texel in uv (the vessel softening)
        }

        public void Dispose() { if (tex != null) Looks.Destroy(tex); tex = null; }
    }
}
