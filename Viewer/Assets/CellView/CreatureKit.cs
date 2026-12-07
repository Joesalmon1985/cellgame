using System;
using System.Collections.Generic;
using UnityEngine;

namespace CellView
{
    /// <summary>Per-vertex weights the creature shader animates with (CellViewCreature.shader). Channel layout:
    /// colour rgb = albedo, a = skin mask (overlay tint and pallor apply);
    /// uv0 = (leg swing, signed: + left, - right; arm swing, signed); uv1 = (sac radius, glow mask);
    /// uv2 = (tendril wave, head); uv3 = (belly radius, eye glow mask); uv4 = (jaw, droplet radius);
    /// uv5 = (brow, upper eyelid); uv6 = (mouth corner, chest heave); uv7 = (ear droop, reserved).</summary>
    public struct VA
    {
        public Color Col; public float Skin;
        public float Leg, Arm, Sac, Glow, Tendril, Head, Belly, Eye, Jaw, Drop, Brow, Lid, Corner, Chest, Ear;
        public static VA Of(Color c, float skin = 1f) => new VA { Col = c, Skin = skin };
        public static VA Lerp(VA a, VA b, float t)
        {
            return new VA
            {
                Col = Color.Lerp(a.Col, b.Col, t), Skin = Mathf.Lerp(a.Skin, b.Skin, t),
                Leg = Mathf.Lerp(a.Leg, b.Leg, t), Arm = Mathf.Lerp(a.Arm, b.Arm, t), Sac = Mathf.Lerp(a.Sac, b.Sac, t), Glow = Mathf.Lerp(a.Glow, b.Glow, t),
                Tendril = Mathf.Lerp(a.Tendril, b.Tendril, t), Head = Mathf.Lerp(a.Head, b.Head, t), Belly = Mathf.Lerp(a.Belly, b.Belly, t), Eye = Mathf.Lerp(a.Eye, b.Eye, t),
                Jaw = Mathf.Lerp(a.Jaw, b.Jaw, t), Drop = Mathf.Lerp(a.Drop, b.Drop, t), Brow = Mathf.Lerp(a.Brow, b.Brow, t), Lid = Mathf.Lerp(a.Lid, b.Lid, t),
                Corner = Mathf.Lerp(a.Corner, b.Corner, t), Chest = Mathf.Lerp(a.Chest, b.Chest, t), Ear = Mathf.Lerp(a.Ear, b.Ear, t),
            };
        }
    }

    /// <summary>Accumulates low-poly parts into one mesh with the <see cref="VA"/> channels. Build-time only (allocates).</summary>
    public sealed class MeshBuilder
    {
        readonly List<Vector3> v = new List<Vector3>(), n = new List<Vector3>();
        readonly List<Color> c = new List<Color>();
        readonly List<Vector2>[] uv = new List<Vector2>[8];
        readonly List<int> t = new List<int>();
        public uint Seed;
        public float Jitter = 0.08f;   // organic lumpiness of ellipsoids, fraction of radius (cosmetic)

        public MeshBuilder(uint seed) { Seed = seed; for (int i = 0; i < 8; i++) uv[i] = new List<Vector2>(); }
        public int VertexCount => v.Count;
        public Bounds Tight;   // bounds of the built mesh before the animation margin

        void Vert(Vector3 p, Vector3 nrm, in VA a)
        {
            v.Add(p); n.Add(nrm); c.Add(new Color(a.Col.r, a.Col.g, a.Col.b, a.Skin));
            uv[0].Add(new Vector2(a.Leg, a.Arm)); uv[1].Add(new Vector2(a.Sac, a.Glow)); uv[2].Add(new Vector2(a.Tendril, a.Head));
            uv[3].Add(new Vector2(a.Belly, a.Eye)); uv[4].Add(new Vector2(a.Jaw, a.Drop)); uv[5].Add(new Vector2(a.Brow, a.Lid));
            uv[6].Add(new Vector2(a.Corner, a.Chest)); uv[7].Add(new Vector2(a.Ear, 0f));
        }

        /// <summary>Low-poly ellipsoid. mod (optional) adjusts the weights from the unit direction of each vertex.</summary>
        public void Ellipsoid(Vector3 ctr, Vector3 r, Quaternion rot, int lon, int lat, VA a, Func<Vector3, VA, VA> mod = null, float jitter = -1f)
        {
            if (jitter < 0f) jitter = Jitter;
            int baseIdx = v.Count;
            for (int i = 0; i <= lat; i++)
            {
                float th = Mathf.PI * i / lat;
                for (int j = 0; j < lon; j++)
                {
                    float ph = 2f * Mathf.PI * (j + (i % 2) * 0.5f) / lon;
                    var d = new Vector3(Mathf.Sin(th) * Mathf.Cos(ph), Mathf.Cos(th), Mathf.Sin(th) * Mathf.Sin(ph));
                    float k = 1f + jitter * Noise.Fbm(d.x * 1.7f + d.z * 0.9f + 3.3f, d.y * 1.7f - d.z * 1.1f + 7.1f, Seed, 2);
                    var lp = Vector3.Scale(d, r) * k;
                    var nn = new Vector3(d.x / Mathf.Max(r.x, 1e-4f), d.y / Mathf.Max(r.y, 1e-4f), d.z / Mathf.Max(r.z, 1e-4f)).normalized;
                    Vert(ctr + rot * lp, rot * nn, mod != null ? mod(d, a) : a);
                }
            }
            for (int i = 0; i < lat; i++)
                for (int j = 0; j < lon; j++)
                {
                    int a0 = baseIdx + i * lon + j, a1 = baseIdx + i * lon + (j + 1) % lon;
                    int b0 = baseIdx + (i + 1) * lon + j, b1 = baseIdx + (i + 1) * lon + (j + 1) % lon;
                    if (i % 2 == 0) { t.Add(a0); t.Add(a1); t.Add(b0); t.Add(a1); t.Add(b1); t.Add(b0); }
                    else { t.Add(a0); t.Add(b1); t.Add(b0); t.Add(a0); t.Add(a1); t.Add(b1); }
                }
            Seed++;
        }

        public void Ellipsoid(Vector3 ctr, Vector3 r, int lon, int lat, VA a, Func<Vector3, VA, VA> mod = null, float jitter = -1f) => Ellipsoid(ctr, r, Quaternion.identity, lon, lat, a, mod, jitter);

        /// <summary>Tapered tube from p0 (radius r0, weights a0) to p1 (r1, a1). flat &lt; 1 squashes the cross-section along
        /// flatAxis (made perpendicular to the tube). r1 = 0 gives a cone.</summary>
        public void Tube(Vector3 p0, Vector3 p1, float r0, float r1, int sides, VA a0, VA a1, float flat = 1f, Vector3 flatAxis = default, bool cap0 = true, bool cap1 = true)
        {
            var dir = p1 - p0; float len = dir.magnitude; if (len < 1e-5f) return; dir /= len;
            Vector3 w = flatAxis == default ? (Mathf.Abs(dir.y) < 0.9f ? Vector3.up : Vector3.forward) : flatAxis;
            w = (w - dir * Vector3.Dot(w, dir)).normalized;
            var u = Vector3.Cross(dir, w).normalized;
            int b = v.Count;
            for (int ring = 0; ring < 2; ring++)
            {
                var p = ring == 0 ? p0 : p1; float r = ring == 0 ? r0 : r1; var a = ring == 0 ? a0 : a1;
                for (int s = 0; s < sides; s++)
                {
                    float ang = 2f * Mathf.PI * s / sides;
                    var radial = u * Mathf.Cos(ang) + w * Mathf.Sin(ang) * flat;
                    var nrm = (u * Mathf.Cos(ang) + w * Mathf.Sin(ang) / Mathf.Max(flat, 0.05f)).normalized;
                    Vert(p + radial * r, nrm, a);
                }
            }
            for (int s = 0; s < sides; s++)
            {
                int s1 = (s + 1) % sides;
                t.Add(b + s); t.Add(b + sides + s); t.Add(b + s1);
                t.Add(b + s1); t.Add(b + sides + s); t.Add(b + sides + s1);
            }
            if (cap0 && r0 > 0f) { int ci = v.Count; Vert(p0 - dir * r0 * 0.4f, -dir, a0); for (int s = 0; s < sides; s++) { t.Add(ci); t.Add(b + (s + 1) % sides); t.Add(b + s); } }
            if (cap1 && r1 > 0f) { int ci = v.Count; Vert(p1 + dir * r1 * 0.6f, dir, a1); for (int s = 0; s < sides; s++) { t.Add(ci); t.Add(b + sides + s); t.Add(b + sides + (s + 1) % sides); } }
        }

        /// <summary>Curved horn/tusk/claw through three points, tapering to a point.</summary>
        public void Horn(Vector3 a, Vector3 m, Vector3 tip, float r, int sides, VA va)
        {
            Tube(a, m, r, r * 0.6f, sides, va, va, 1f, default, true, false);
            Tube(m, tip, r * 0.6f, 0f, sides, va, va, 1f, default, false, false);
        }

        /// <summary>Applies a transform to every vertex built so far (positions and normals).</summary>
        public void Deform(Func<Vector3, Vector3> f)
        {
            for (int i = 0; i < v.Count; i++)
            {
                var p = v[i]; var q = f(p);
                var pn = f(p + n[i] * 0.01f) - q;
                v[i] = q; n[i] = pn.sqrMagnitude > 1e-12f ? pn.normalized : n[i];
            }
        }

        public Mesh ToMesh(string name)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            if (v.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            m.SetVertices(v); m.SetNormals(n); m.SetColors(c);
            for (int i = 0; i < 8; i++) m.SetUVs(i, uv[i]);
            m.SetTriangles(t, 0);
            m.RecalculateBounds();
            Tight = m.bounds;
            var bb = m.bounds; bb.Expand(0.6f); m.bounds = bb;   // room for vertex animation
            return m;
        }
    }

    /// <summary>Builds one complete original low-poly creature per cell type from the shared parts kit, driven by the anatomy
    /// table: stocky torso, oversized head with brow ridges, lidded eyes with pupils, broad nose, mouth, under-bitten jaw,
    /// tusks and swept ears, long arms, short legs, plus the type's adaptations. Built at unit size (row.Size goes into the
    /// instance matrix) so animation amplitudes scale with the creature. far = cheap distant mesh (body, head, ears, eyes,
    /// big organs only).</summary>
    public static class CreatureKit
    {
        public const int NearVertexBudget = 6000, FarVertexBudget = 900;

        public struct Info { public float Height, Radius, MinY; }

        public static Mesh Build(AnatomyRow row, bool far, out Info info)
        {
            var b = new MeshBuilder(row.Seed * 7919U + (far ? 1U : 0U));
            int lon = far ? 6 : 9, lat = far ? 4 : 6, sd = far ? 4 : 6;
            bool plain = (row.Parts & Parts.Plain) != 0;
            float H = row.Head, BW = row.BodyW, BH = row.BodyH, Lg = row.Leg, A = row.Arm;
            if (plain) b.Jitter = 0.03f;

            var skin = VA.Of(row.Skin);
            var dark = VA.Of(row.Skin * 0.72f + new Color(0.02f, 0f, 0.03f));
            var accent = VA.Of(row.Accent);
            var bone = VA.Of(row.Bone, 0f);

            // ---- body ----
            float hipY = 0.30f * Lg;
            float tcy = hipY + 0.21f * BH;
            float ttop = tcy + 0.23f * BH;
            var torsoR = new Vector3(0.25f * BW, 0.25f * BH, 0.2f * Mathf.Lerp(1f, BW, 0.6f));
            if (plain) torsoR = new Vector3(0.27f * BW, 0.29f * BH, 0.25f * BW);
            b.Ellipsoid(new Vector3(0, tcy, 0), torsoR, lon, lat, skin, (d, a) => { a.Chest = Mathf.Max(0f, d.z) * 0.6f + Mathf.Max(0f, d.y) * 0.2f; a.Belly = 0.04f; return a; });
            if (!plain)
            {
                // hunched shoulder mass
                float sh = (row.Parts & Parts.Brawn) != 0 ? 1.25f : 1f;
                b.Ellipsoid(new Vector3(0, ttop - 0.05f, -0.05f), new Vector3(0.29f * BW * sh, 0.11f * sh, 0.16f * sh), lon, lat - 1, dark, (d, a) => { a.Chest = 0.3f; return a; });
            }
            // belly (accent); the storage belly of the fat cell is much bigger
            bool bigBelly = (row.Parts & Parts.BellySac) != 0;
            var bellyC = bigBelly ? new Vector3(0, hipY + 0.17f, 0.11f) : new Vector3(0, hipY + 0.11f * BH, 0.085f);
            var bellyR = bigBelly ? new Vector3(0.37f * BW, 0.31f, 0.33f) : new Vector3(0.2f * BW, 0.17f * BH, 0.15f);
            float bellyGlow = row.Glow == GlowSource.Core ? 0.45f : 0.12f;
            b.Ellipsoid(bellyC, bellyR, lon, lat, accent, (d, a) => { a.Belly = (bellyR.x + bellyR.y + bellyR.z) / 3f; a.Glow = bellyGlow * Mathf.Max(0f, d.z); a.Chest = 0.2f; return a; });

            // ---- head ----
            var hc = new Vector3(0, ttop + 0.13f * H, 0.11f);
            var head = skin; head.Head = 1f;
            var headR = plain ? new Vector3(0.24f, 0.23f, 0.23f) * H : new Vector3(0.25f, 0.22f, 0.23f) * H;
            b.Ellipsoid(hc, headR, lon, lat, head);
            AddFace(b, row, hc, H, far, plain, lon, lat, sd);

            // ears
            if ((row.Parts & Parts.Ears) != 0)
                for (int s = -1; s <= 1; s += 2)
                {
                    float E = row.Ear;
                    var e0 = hc + new Vector3(s * 0.22f * H, 0.04f * H, -0.03f * H);
                    Vector3 e1;
                    if ((row.Parts & Parts.Fins) != 0) e1 = e0 + new Vector3(s * 0.12f * E, 0.02f, -0.26f * E);           // swept-back fin ears
                    else if (bigBelly) e1 = e0 + new Vector3(s * 0.26f * E, -0.12f * E, -0.04f);                     // heavy drooping ears
                    else if (plain) e1 = e0 + new Vector3(s * 0.10f * E, 0.08f * E, -0.02f);                          // ear nubs
                    else e1 = e0 + new Vector3(s * 0.30f * E, 0.10f * E, -0.12f * E);                                   // long swept points
                    var ea = head; ea.Ear = 0f; var eb = head; eb.Ear = 1f; eb.Col = Color.Lerp(row.Skin, row.Accent, 0.45f);
                    b.Tube(e0, e1, 0.075f * H * Mathf.Sqrt(E), 0f, far ? 3 : 4, ea, eb, 0.32f, new Vector3(0, 0.3f, 1f));
                }

            // ---- limbs ----
            if ((row.Parts & Parts.Arms) != 0) AddArms(b, row, hipY, ttop, BW, A, far, lon, lat, sd);
            if ((row.Parts & Parts.Legs) != 0) AddLegs(b, row, hipY, BW, far, lon, lat, sd);

            // ---- adaptations ----
            AddAdaptations(b, row, hc, H, hipY, tcy, ttop, BW, BH, far, lon, lat, sd);

            // droplet (expel / secrete gesture): a sphere in front of the mouth that the shader keeps at zero size unless acting
            if (!far)
            {
                var drop = VA.Of(Color.Lerp(row.GlowCol, Color.white, 0.4f), 0f); drop.Drop = 0.07f; drop.Glow = 0.8f;
                b.Ellipsoid(hc + new Vector3(0, -0.12f * H, 0.34f * H), Vector3.one * 0.07f, 6, 4, drop, null, 0f);
            }

            if ((row.Parts & Parts.Flat) != 0)
                b.Deform(p => new Vector3(p.x * 1.3f, p.y * 0.42f + 0.02f, p.z * 1.05f + p.y * 0.25f));   // flattened, leaning on its wall

            var mesh = b.ToMesh("CellView creature " + row.Type + (far ? " far" : ""));
            var bb = b.Tight;
            info = new Info { Height = Mathf.Max(0.2f, bb.max.y), Radius = Mathf.Max(bb.extents.x, bb.extents.z), MinY = bb.min.y };
            return mesh;
        }

        /// <summary>A large face grown out of tissue, for organ regions and the organism (D5): a fleshy mound with the creature face
        /// parts (brow ridges, eye pits with glowing pupils and lids, nose, mouth fold, jaw; no tusks), cheek folds and forehead
        /// wrinkles, sunk into a flattened skirt that merges with the ground. Same vertex channels as the creatures, so the creature
        /// shader gives it the same mood vocabulary. Faces +Z, about 1 unit wide.</summary>
        public static Mesh BuildTissueFace()
        {
            var flesh = new Color(0.80f, 0.52f, 0.54f);
            var b = new MeshBuilder(4242U) { Jitter = 0.12f };
            var skirt = VA.Of(flesh * 0.82f); skirt.Chest = 0.5f;
            var skin = VA.Of(flesh); skin.Head = 0.3f;
            var fold = VA.Of(flesh * 0.7f); fold.Head = 0.3f;
            // a low wide swelling of tissue, and the raised face pushed out of it (z = out of the ground)
            b.Ellipsoid(new Vector3(0, -0.02f, -0.06f), new Vector3(0.42f, 0.36f, 0.1f), 18, 8, skirt);
            b.Ellipsoid(new Vector3(0, 0f, 0.0f), new Vector3(0.30f, 0.29f, 0.1f), 16, 9, skin);
            for (int s = -1; s <= 1; s += 2)
            {
                var ec = new Vector3(s * 0.105f, 0.045f, 0.095f);
                // eye pit: a dark wet hollow
                var pit = VA.Of(new Color(0.16f, 0.03f, 0.05f), 0f); pit.Head = 0.3f;
                b.Ellipsoid(ec, new Vector3(0.072f, 0.058f, 0.03f), 10, 6, pit, null, 0.05f);
                // glowing pupil deep in the pit (glows with the face's eye brightness)
                var pup = VA.Of(new Color(1.0f, 0.72f, 0.32f), 0f); pup.Head = 0.3f; pup.Eye = 1f;
                b.Ellipsoid(ec + new Vector3(0, -0.004f, 0.02f), new Vector3(0.026f, 0.03f, 0.016f), 8, 5, pup, null, 0f);
                // fleshy upper lid that droops over the pit
                var lid = skin; lid.Lid = 1f; lid.Col = flesh * 0.9f;
                b.Ellipsoid(ec + new Vector3(0, 0.066f, 0.0f), new Vector3(0.08f, 0.04f, 0.032f), 10, 5, lid);
                // heavy brow ridge
                var brow = fold; brow.Brow = 1f;
                b.Ellipsoid(ec + new Vector3(s * 0.008f, 0.118f, 0.012f), new Vector3(0.1f, 0.028f, 0.04f), Quaternion.Euler(0, 0, s * 4f), 10, 5, brow);
                // cheek swelling that lifts with the mouth corners
                var cheek = skin; cheek.Corner = 0.4f;
                b.Ellipsoid(new Vector3(s * 0.15f, -0.075f, 0.075f), new Vector3(0.075f, 0.06f, 0.045f), Quaternion.Euler(0, 0, s * 25f), 9, 5, cheek);
                // nostril pits
                b.Ellipsoid(new Vector3(s * 0.025f, -0.045f, 0.118f), new Vector3(0.014f, 0.01f, 0.01f), 6, 4, pit, null, 0f);
            }
            // forehead wrinkles that rise with the brows
            for (int k = 0; k < 3; k++)
            {
                var wr = fold; wr.Brow = 0.6f - 0.15f * k;
                b.Ellipsoid(new Vector3(0, 0.19f + k * 0.032f, 0.07f - k * 0.02f), new Vector3(0.14f - 0.025f * k, 0.011f, 0.035f), 10, 4, wr);
            }
            // nose ridge
            b.Ellipsoid(new Vector3(0, -0.01f, 0.11f), new Vector3(0.035f, 0.065f, 0.03f), 8, 5, fold);
            // mouth: a deep fold whose corners lift (content) or drop (distressed); the lower lip below opens with the jaw
            var mouth = VA.Of(new Color(0.14f, 0.02f, 0.05f), 0f); mouth.Head = 0.3f;
            b.Ellipsoid(new Vector3(0, -0.12f, 0.085f), new Vector3(0.13f, 0.018f, 0.03f), 12, 4, mouth, (d, a) => { a.Corner = Mathf.Abs(d.x); return a; }, 0f);
            var lip = skin; lip.Jaw = 1f; lip.Col = flesh * 0.85f;
            b.Ellipsoid(new Vector3(0, -0.155f, 0.075f), new Vector3(0.12f, 0.035f, 0.04f), 10, 5, lip);
            var chin = fold; chin.Jaw = 0.6f;
            b.Ellipsoid(new Vector3(0, -0.21f, 0.05f), new Vector3(0.1f, 0.035f, 0.04f), 9, 5, chin);
            return b.ToMesh("CellView tissue face");
        }

        static void AddFace(MeshBuilder b, AnatomyRow row, Vector3 hc, float H, bool far, bool plain, int lon, int lat, int sd)
        {
            float Ey = row.Eye;
            var skin = VA.Of(row.Skin); skin.Head = 1f;
            var dark = VA.Of(row.Skin * 0.68f); dark.Head = 1f;
            // eyes: glowing whites (ATP), dark pupils, heavy upper lids
            for (int s = -1; s <= 1; s += 2)
            {
                var ec = hc + new Vector3(s * 0.088f * H, 0.03f * H, 0.175f * H);
                float er = 0.05f * H * Ey;
                var eye = VA.Of(row.EyeCol, 0f); eye.Head = 1f; eye.Eye = 1f;
                b.Ellipsoid(ec, Vector3.one * er, far ? 5 : 7, far ? 3 : 5, eye, null, 0f);
                if (!far)
                {
                    var pup = VA.Of(new Color(0.06f, 0.02f, 0.05f), 0f); pup.Head = 1f;
                    b.Ellipsoid(ec + new Vector3(0, -0.004f, er * 0.82f), new Vector3(er * 0.48f, er * 0.55f, er * 0.3f), 6, 4, pup, null, 0f);
                }
                var lid = skin; lid.Lid = 1f; lid.Col = row.Skin * 0.9f;
                b.Ellipsoid(ec + new Vector3(0, er * 1.05f, -er * 0.05f), new Vector3(er * 1.14f, er * 1.12f, er * 1.14f), far ? 5 : 7, far ? 3 : 4, lid, null, 0f);
                // brow ridge (one per side so they can furrow or lift independently of the head)
                if (!plain)
                {
                    var brow = dark; brow.Brow = 1f;
                    b.Ellipsoid(ec + new Vector3(s * 0.006f, er * 1.95f + 0.012f * H, 0.012f * H), new Vector3(0.085f * H * Mathf.Max(1f, Ey * 0.8f), 0.03f * H, 0.05f * H),
                        Quaternion.Euler(0, 0, -s * 8f), far ? 5 : 7, 4, brow);
                }
            }
            if (far) return;
            // broad nose
            b.Ellipsoid(hc + new Vector3(0, -0.035f * H, 0.215f * H), new Vector3(0.068f, 0.05f, 0.055f) * H, 7, 4, dark);
            // mouth: a dark line whose corners lift (content) or drop (distressed); the jaw below it opens
            var mouth = VA.Of(new Color(0.16f, 0.03f, 0.05f), 0f); mouth.Head = 1f;
            b.Ellipsoid(hc + new Vector3(0, -0.098f * H, 0.198f * H), new Vector3(0.115f, 0.022f, 0.045f) * H, 8, 4, mouth, (d, a) => { a.Corner = Mathf.Abs(d.x); return a; }, 0f);
            var gullet = VA.Of(new Color(0.22f, 0.02f, 0.06f), 0f); gullet.Head = 1f;
            b.Ellipsoid(hc + new Vector3(0, -0.125f * H, 0.12f * H), new Vector3(0.1f, 0.05f, 0.08f) * H, 7, 4, gullet, null, 0f);
            // under-bitten jaw
            var jaw = skin; jaw.Jaw = 1f;
            float jw = (row.Parts & Parts.Teeth) != 0 ? 1.2f : 1f;
            b.Ellipsoid(hc + new Vector3(0, -0.155f * H, 0.1f * H), new Vector3(0.19f * jw, 0.062f, 0.17f) * H, lon, lat - 1, jaw);
            // tusks rise from the jaw past the mouth corners
            if ((row.Parts & Parts.Tusks) != 0)
            {
                float T = row.Tusk;
                var tusk = VA.Of(row.Bone, 0f); tusk.Head = 1f; tusk.Jaw = 1f;
                for (int s = -1; s <= 1; s += 2)
                {
                    var t0 = hc + new Vector3(s * 0.095f * H, -0.13f * H, 0.235f * H);
                    b.Horn(t0, t0 + new Vector3(s * 0.012f, 0.06f * T, 0.025f) * H, t0 + new Vector3(s * 0.04f, 0.11f * T, 0.0f) * H, 0.026f * H * Mathf.Sqrt(T), 5, tusk);
                }
            }
            if ((row.Parts & Parts.Teeth) != 0)
            {
                var tooth = VA.Of(row.Bone, 0f); tooth.Head = 1f; tooth.Jaw = 1f;
                for (int i = 0; i < 6; i++)
                {
                    float x = (i - 2.5f) * 0.032f * H;
                    var t0 = hc + new Vector3(x, -0.115f * H, 0.255f * H - Mathf.Abs(x) * 0.5f);
                    b.Tube(t0, t0 + new Vector3(0, 0.045f * H, 0.004f), 0.013f * H, 0f, 4, tooth, tooth);
                }
            }
        }

        static void AddArms(MeshBuilder b, AnatomyRow row, float hipY, float ttop, float BW, float A, bool far, int lon, int lat, int sd)
        {
            bool brawn = (row.Parts & Parts.Brawn) != 0, fins = (row.Parts & Parts.Fins) != 0, flat = (row.Parts & Parts.Flat) != 0;
            for (int s = -1; s <= 1; s += 2)
            {
                var S = new Vector3(s * (0.25f * BW + 0.03f), ttop - 0.07f, -0.01f);
                var E = new Vector3(s * (0.34f * BW + 0.04f), hipY + 0.14f, 0.05f);
                var W = new Vector3(s * (0.34f * BW + 0.03f), Mathf.Max(0.12f, hipY - 0.07f), 0.13f);
                if (flat) { E.x += s * 0.12f; W.x += s * 0.28f; W.y = 0.08f; }
                VA a0 = VA.Of(row.Skin), a1 = a0, a2 = a0;
                a0.Arm = 0f; a1.Arm = 0.5f * s; a2.Arm = 1f * s;
                float r = 0.07f * A, fr = (brawn ? 0.095f : 0.078f) * A;
                if (!far) b.Ellipsoid(S, Vector3.one * (brawn ? 0.11f : 0.085f) * A, lon - 2, lat - 2, a0);
                b.Tube(S, E, r, r * 0.85f, sd, a0, a1);
                b.Tube(E, W, fr * 0.8f, fr, sd, a1, a2);
                if (far) continue;
                var hand = a2; hand.Col = row.Skin * 0.9f;
                var hp = W + new Vector3(0, -0.05f, 0.03f);
                if (fins) b.Ellipsoid(hp, new Vector3(0.03f, 0.09f, 0.08f) * Mathf.Max(1f, A), Quaternion.Euler(0, 0, s * 20f), 7, 4, hand);   // paddle hands
                else b.Ellipsoid(hp, new Vector3(0.068f, 0.062f, 0.078f) * Mathf.Sqrt(A), 7, 5, hand);
                if ((row.Parts & Parts.Pads) != 0)
                {
                    var pad = VA.Of(row.Accent, 0.5f); pad.Arm = s; pad.Glow = 0.5f;
                    b.Ellipsoid(hp + new Vector3(0, -0.05f, 0.03f), new Vector3(0.06f, 0.02f, 0.06f), 7, 3, pad);
                }
                if ((row.Parts & Parts.Claws) != 0)
                {
                    var claw = VA.Of(row.Bone, 0f); claw.Arm = s;
                    for (int k = -1; k <= 1; k++)
                    {
                        var c0 = hp + new Vector3(k * 0.035f, -0.03f, 0.06f);
                        b.Horn(c0, c0 + new Vector3(k * 0.01f, -0.02f, 0.09f), c0 + new Vector3(k * 0.015f, -0.1f, 0.14f), 0.022f, 5, claw);
                    }
                }
                else if (!fins)
                {
                    for (int k = -1; k <= 1; k++)
                    {
                        var f0 = hp + new Vector3(k * 0.03f, -0.035f, 0.05f);
                        b.Tube(f0, f0 + new Vector3(k * 0.008f, -0.04f, 0.03f), 0.018f * Mathf.Sqrt(A), 0.012f, 4, hand, hand);
                    }
                }
                if ((row.Parts & Parts.Spinnerets) != 0)
                {
                    // spinneret tubercles on the forearm, and the fibre they pay out trailing to the floor
                    var spin = VA.Of(row.Accent, 0.4f); spin.Arm = 0.9f * s;
                    b.Ellipsoid(Vector3.Lerp(E, W, 0.75f) + new Vector3(s * 0.05f, 0.0f, -0.02f), new Vector3(0.04f, 0.04f, 0.05f), 6, 4, spin);
                    var f0 = Vector3.Lerp(E, W, 0.8f) + new Vector3(s * 0.07f, -0.02f, -0.03f);
                    VA fa = VA.Of(row.Accent, 0f), fb = fa; fa.Arm = 0.9f * s; fb.Tendril = 1f; fb.Arm = 0.3f * s; fa.Glow = 0.2f; fb.Glow = 0.4f;
                    var f1 = f0 + new Vector3(s * 0.18f, -0.1f, -0.25f); var f2 = new Vector3(f0.x + s * 0.3f, 0.02f, -0.6f);
                    b.Tube(f0, f1, 0.012f, 0.01f, 4, fa, VA.Lerp(fa, fb, 0.5f));
                    b.Tube(f1, f2, 0.01f, 0.008f, 4, VA.Lerp(fa, fb, 0.5f), fb);
                }
            }
        }

        static void AddLegs(MeshBuilder b, AnatomyRow row, float hipY, float BW, bool far, int lon, int lat, int sd)
        {
            bool flat = (row.Parts & Parts.Flat) != 0;
            for (int s = -1; s <= 1; s += 2)
            {
                var hip = new Vector3(s * 0.13f * BW, hipY + 0.02f, -0.01f);
                var knee = new Vector3(s * 0.155f * BW, hipY * 0.52f, 0.05f);
                var ankle = new Vector3(s * 0.155f * BW, 0.075f, 0.0f);
                if (flat) { knee.x += s * 0.12f; ankle.x += s * 0.3f; ankle.z -= 0.1f; }
                VA a0 = VA.Of(row.Skin), a1 = a0, a2 = a0;
                a0.Leg = 0f; a1.Leg = 0.5f * s; a2.Leg = 1f * s;
                b.Tube(hip, knee, 0.105f, 0.085f, sd, a0, a1);
                b.Tube(knee, ankle, 0.085f, 0.07f, sd, a1, a2);
                var foot = a2; foot.Col = row.Skin * 0.85f;
                b.Ellipsoid(ankle + new Vector3(0, -0.035f, 0.055f), new Vector3(0.08f, 0.045f, 0.12f), far ? 5 : 7, far ? 3 : 4, foot);
                if (!far && (row.Parts & Parts.Pads) != 0)
                {
                    var pad = VA.Of(row.Accent, 0.5f); pad.Leg = s; pad.Glow = 0.5f;
                    b.Ellipsoid(ankle + new Vector3(0, -0.07f, 0.06f), new Vector3(0.09f, 0.02f, 0.12f), 7, 3, pad);
                }
            }
        }

        static void AddAdaptations(MeshBuilder b, AnatomyRow row, Vector3 hc, float H, float hipY, float tcy, float ttop, float BW, float BH, bool far, int lon, int lat, int sd)
        {
            var P = row.Parts;
            if ((P & Parts.BackSacs) != 0)
            {
                // oxygen sacs: inflate with the cell's O2 and glow blue when full (shader: sac radius in uv1.x, glow mask)
                var sac = VA.Of(new Color(0.55f, 0.16f, 0.3f), 0.2f); sac.Glow = 1f;
                foreach (var (c, r) in new[] { (new Vector3(-0.2f, ttop - 0.02f, -0.13f), 0.19f), (new Vector3(0.2f, ttop - 0.02f, -0.13f), 0.19f), (new Vector3(0f, ttop + 0.12f, -0.17f), 0.15f) })
                {
                    var a = sac; a.Sac = r;
                    b.Ellipsoid(c, new Vector3(r, r * 1.05f, r * 0.95f), lon, lat, a, null, 0.04f);
                }
            }
            if ((P & Parts.ChestOrgan) != 0)
            {
                bool heart = (P & Parts.Brawn) != 0;
                var org = VA.Of(Color.Lerp(row.Accent, row.GlowCol, 0.5f), 0.3f); org.Glow = 1f; org.Chest = 0.6f;
                if (heart)
                {
                    // a drum-like heart organ bulging from the chest; it beats (belly channel) and glows with ATP
                    org.Belly = 0.13f;
                    b.Ellipsoid(new Vector3(0.03f, tcy + 0.06f, 0.2f), new Vector3(0.13f, 0.14f, 0.09f), Quaternion.Euler(0, 0, -15f), lon, lat, org);
                    var vein = VA.Of(row.GlowCol * 0.8f, 0.2f); vein.Glow = 0.7f;
                    if (!far) b.Tube(new Vector3(0.06f, tcy + 0.16f, 0.22f), new Vector3(0.2f, ttop + 0.02f, 0.12f), 0.03f, 0.015f, 5, vein, vein);
                }
                else
                {
                    // the liver's lumpy brewing organ on the belly; glows amber with its glycogen
                    org.Belly = 0.12f;
                    b.Ellipsoid(new Vector3(-0.07f, hipY + 0.16f, 0.17f), new Vector3(0.13f, 0.11f, 0.08f), lon, lat, org);
                    b.Ellipsoid(new Vector3(0.09f, hipY + 0.12f, 0.15f), new Vector3(0.1f, 0.09f, 0.07f), lon, lat, org);
                    if (!far) b.Ellipsoid(new Vector3(0.0f, hipY + 0.26f, 0.15f), new Vector3(0.08f, 0.06f, 0.06f), 7, 4, org);
                }
            }
            if ((P & Parts.Snout) != 0)
            {
                // the sifter: a long drooping snout and a translucent bladder on the back that glows with what it sifts
                var sn = VA.Of(row.Skin * 0.95f); sn.Head = 1f;
                var s0 = hc + new Vector3(0, -0.03f * H, 0.2f * H); var s1 = s0 + new Vector3(0, -0.04f, 0.14f); var s2 = s1 + new Vector3(0, -0.14f, 0.07f);
                VA sa = sn, sb = sn, sc = sn; sb.Tendril = 0.3f; sc.Tendril = 0.6f;
                b.Tube(s0, s1, 0.06f * H, 0.045f * H, sd, sa, sb);
                b.Tube(s1, s2, 0.045f * H, 0.03f * H, sd, sb, sc);
                var bl = VA.Of(Color.Lerp(row.Accent, row.GlowCol, 0.4f), 0.2f); bl.Glow = 1f; bl.Sac = 0.13f;
                b.Ellipsoid(new Vector3(0, tcy + 0.02f, -0.2f), new Vector3(0.15f, 0.13f, 0.11f), lon, lat, bl);
            }
            if ((P & Parts.Frills) != 0)
            {
                // breathing frills fanned on the back: thin, translucent, they swell with each breath and glow with O2
                int n = Mathf.Max(3, row.Count);
                for (int i = 0; i < n; i++)
                {
                    float f = n == 1 ? 0f : i / (float)(n - 1) - 0.5f;
                    var fr = VA.Of(Color.Lerp(row.Accent, row.GlowCol, 0.25f), 0.3f); fr.Glow = 0.8f; fr.Sac = 0.06f; fr.Tendril = 0.25f;
                    var c = new Vector3(f * 0.5f, ttop + 0.12f - Mathf.Abs(f) * 0.18f, -0.2f);
                    b.Ellipsoid(c, new Vector3(0.04f, 0.3f, 0.16f), Quaternion.Euler(-20f, 0, -f * 100f), lon, lat - 1, fr, (d, a) => { a.Tendril = Mathf.Max(0f, d.y) * 0.4f; return a; });
                }
            }
            if ((P & Parts.Feelers) != 0 && !far)
            {
                // absorbing feelers on head, shoulders and back, swaying in the current (tendril channel), tips glow when feeding
                int n = Mathf.Max(4, row.Count);
                for (int i = 0; i < n; i++)
                {
                    float u = Noise.U01(Noise.Hash(row.Seed, (uint)i, 1U)), w = Noise.U01(Noise.Hash(row.Seed, (uint)i, 2U));
                    float ang = (i + 0.5f) / n * Mathf.PI * 2f;
                    bool onHead = i % 3 == 0;
                    Vector3 basePt, dir;
                    if (onHead) { basePt = hc + new Vector3(Mathf.Cos(ang) * 0.14f * H, 0.17f * H, -0.02f + Mathf.Sin(ang) * 0.1f * H); dir = new Vector3(Mathf.Cos(ang) * 0.4f, 1f, Mathf.Sin(ang) * 0.3f - 0.2f); }
                    else { basePt = new Vector3((u - 0.5f) * 0.4f * BW, ttop - 0.02f - w * 0.22f, -0.13f - w * 0.06f); dir = new Vector3((u - 0.5f) * 0.8f, 0.8f, -0.7f); }
                    dir.Normalize();
                    // soft finger-like villi: thick at the root, bent, with a swollen absorbing tip
                    float len = 0.09f + 0.06f * w;
                    VA fa = VA.Of(Color.Lerp(row.Skin, row.Accent, 0.4f), 0.8f), fm = fa, fb = VA.Of(row.Accent, 0.6f);
                    fa.Head = onHead ? 1f : 0f; fm.Head = fa.Head; fb.Head = fa.Head; fm.Tendril = 0.35f; fb.Tendril = 0.7f; fb.Glow = 0.55f;
                    var mid = basePt + dir * len + new Vector3(0, 0, -0.02f);
                    var tip = mid + (dir + new Vector3(Mathf.Cos(ang) * 0.5f, -0.2f, Mathf.Sin(ang) * 0.5f)).normalized * len * 0.8f;
                    b.Tube(basePt - dir * 0.02f, mid, 0.04f, 0.03f, 5, fa, fm, 1f, default, false, false);
                    b.Tube(mid, tip, 0.03f, 0.028f, 5, fm, fb, 1f, default, false, false);
                    b.Ellipsoid(tip, Vector3.one * 0.042f, 6, 4, fb, null, 0.05f);
                }
            }
            if ((P & Parts.Tendrils) != 0)
            {
                // branching glowing tendrils (dendrites) from the crown and back; short ones on glia
                bool neuron = row.Glow == GlowSource.Tendrils;
                int n = Mathf.Max(1, row.Count);
                for (int i = 0; i < n; i++)
                {
                    float f = n == 1 ? 0f : i / (float)(n - 1) - 0.5f;
                    Vector3 root, dir;
                    if (neuron) { root = i % 2 == 0 ? hc + new Vector3(f * 0.2f, 0.18f * H, -0.05f) : new Vector3(f * 0.3f, ttop, -0.16f); dir = new Vector3(f * 1.6f, 1.0f, -0.5f).normalized; }
                    else { root = new Vector3(f * 0.5f, ttop - 0.02f, -0.06f); dir = new Vector3(f * 1.3f, 0.9f, 0.35f).normalized; }
                    Tendril(b, row, root, dir, neuron ? 0.42f : 0.2f, neuron ? 0.035f : 0.04f, far ? 0 : (neuron ? 2 : 1), 0f, sd, (uint)i, neuron ? 1f : 0.5f);
                }
            }
            if ((P & Parts.Antennae) != 0)
            {
                int n = Mathf.Max(1, row.Count);
                for (int i = 0; i < n; i++)
                {
                    float f = n == 1 ? 0f : i / (float)(n - 1) - 0.5f;
                    var r0 = hc + new Vector3(f * 0.24f * H, 0.18f * H, -0.02f);
                    var r1 = r0 + new Vector3(f * 0.25f, 0.2f, 0.05f);
                    VA a0 = VA.Of(row.Skin), a1 = a0; a0.Head = 1f; a1.Head = 1f; a1.Tendril = 0.6f;
                    b.Tube(r0, r1, 0.022f, 0.014f, far ? 3 : 5, a0, a1);
                    var bulb = VA.Of(Color.Lerp(row.Accent, row.GlowCol, 0.5f), 0.2f); bulb.Head = 1f; bulb.Tendril = 0.6f; bulb.Glow = 1f;
                    b.Ellipsoid(r1, Vector3.one * 0.045f, 6, 4, bulb, null, 0f);
                }
            }
            if ((P & Parts.GlowPods) != 0)
            {
                // luminous pods that light when it calls the sweet signal
                var pod = VA.Of(Color.Lerp(row.Accent, row.GlowCol, 0.5f), 0.2f); pod.Glow = 1f;
                var pts = new[] { new Vector3(-0.24f * BW, ttop + 0.02f, -0.05f), new Vector3(0.24f * BW, ttop + 0.02f, -0.05f), hc + new Vector3(0, 0.2f * H, -0.04f), hc + new Vector3(-0.08f, 0.17f * H, -0.1f), hc + new Vector3(0.08f, 0.17f * H, -0.1f) };
                for (int i = 0; i < Mathf.Min(pts.Length, Mathf.Max(1, row.Count)); i++)
                {
                    var a = pod; if (i >= 2) a.Head = 1f;
                    b.Ellipsoid(pts[i], Vector3.one * (i < 2 ? 0.075f : 0.05f), 7, 5, a, null, 0.03f);
                }
            }
            if ((P & Parts.Knobs) != 0 && !far)
            {
                // horny knobs of thick living hide along the back and shoulders (skin), small sticky spikes (platelet)
                int n = Mathf.Max(3, row.Count);
                bool platelet = (P & Parts.Pads) != 0;
                for (int i = 0; i < n; i++)
                {
                    float u = Noise.U01(Noise.Hash(row.Seed, (uint)i, 5U)), w = Noise.U01(Noise.Hash(row.Seed, (uint)i, 6U));
                    float ang = Mathf.Lerp(-1.1f, 1.1f, (i + 0.5f) / n);
                    Vector3 c, dir;
                    if (platelet) { c = new Vector3(Mathf.Sin(ang * 2.5f) * 0.22f, tcy + 0.2f * Mathf.Cos(ang * 2f), -0.12f); dir = (c - new Vector3(0, tcy, 0)).normalized; }
                    else { c = new Vector3(Mathf.Sin(ang) * 0.24f * BW, ttop - 0.02f - Mathf.Abs(ang) * 0.12f + (i % 2) * 0.05f, -0.17f - w * 0.04f); dir = new Vector3(Mathf.Sin(ang) * 0.5f, 0.6f, -0.6f).normalized; }
                    var k = VA.Of(row.Accent, 0.6f);
                    float r = platelet ? 0.035f : 0.045f + 0.02f * u;
                    b.Tube(c - dir * 0.02f, c + dir * r * 1.4f, r, 0f, 5, k, k);
                }
            }
        }

        static void Tendril(MeshBuilder b, AnatomyRow row, Vector3 p, Vector3 dir, float len, float r, int depth, float t0, int sd, uint salt, float glow)
        {
            var mid = p + dir * len * 0.5f + new Vector3(Mathf.Sin(salt * 1.7f), 0.2f, Mathf.Cos(salt * 2.3f)) * len * 0.15f;
            var end = p + dir * len;
            VA a0 = VA.Of(Color.Lerp(row.Skin, row.Accent, 0.4f + t0 * 0.4f), 0.4f), a1 = a0, a2 = a0;
            a0.Tendril = t0; a1.Tendril = t0 + 0.35f; a2.Tendril = t0 + 0.7f;
            a0.Glow = glow * (0.3f + t0); a1.Glow = glow * (0.5f + t0); a2.Glow = glow;
            b.Tube(p, mid, r, r * 0.75f, Mathf.Max(3, sd - 1), a0, a1, 1f, default, true, false);
            b.Tube(mid, end, r * 0.75f, depth == 0 ? 0f : r * 0.5f, Mathf.Max(3, sd - 1), a1, a2, 1f, default, false, false);
            if (depth <= 0) { var tip = a2; tip.Glow = glow; b.Ellipsoid(end, Vector3.one * r * 0.9f, 5, 3, tip, null, 0f); return; }
            for (int k = -1; k <= 1; k += 2)
            {
                var nd = (Quaternion.AngleAxis(32f * k, Vector3.Cross(dir, Vector3.forward).sqrMagnitude > 1e-4f ? Vector3.Cross(dir, Vector3.forward) : Vector3.right) * dir + Vector3.up * 0.15f).normalized;
                Tendril(b, row, end, nd, len * 0.62f, r * 0.55f, depth - 1, Mathf.Min(1f, t0 + 0.35f), sd, salt * 3U + (uint)(k + 2), glow);
            }
        }
    }
}
