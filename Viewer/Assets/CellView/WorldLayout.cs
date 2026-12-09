using System;
using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Which pool of a compartment: kernel pool index = 3 * local + (int)AreaKind (World.BloodPool / TissuePool / ExteriorPool).</summary>
    public enum AreaKind { Blood = 0, Tissue = 1, Exterior = 2 }

    /// <summary>A polyline with arc-length parameterisation.</summary>
    public sealed class Path2
    {
        public readonly Vector2[] P;
        public readonly float[] Cum;
        public readonly float Length;
        public readonly bool Closed;

        public Path2(List<Vector2> pts, bool closed)
        {
            if (closed) pts.Add(pts[0]);
            P = pts.ToArray(); Closed = closed;
            Cum = new float[P.Length];
            for (int i = 1; i < P.Length; i++) Cum[i] = Cum[i - 1] + Vector2.Distance(P[i - 1], P[i]);
            Length = Mathf.Max(Cum[P.Length - 1], 1e-4f);
        }

        /// <summary>Point at fraction t of the length (wraps when closed, clamps otherwise) and the unit tangent.</summary>
        public Vector2 At(float t, out Vector2 tangent)
        {
            t = Closed ? t - Mathf.Floor(t) : Mathf.Clamp01(t);
            float s = t * Length;
            int lo = 0, hi = P.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (Cum[mid] <= s) lo = mid; else hi = mid; }
            float seg = Cum[hi] - Cum[lo];
            float f = seg > 1e-6f ? (s - Cum[lo]) / seg : 0f;
            var d = P[hi] - P[lo];
            tangent = d.sqrMagnitude > 1e-10f ? d.normalized : Vector2.up;
            return P[lo] + d * f;
        }
    }

    /// <summary>One compartment's place in the landscape. Trunks (arterial, venous) are channels, not discs.</summary>
    public sealed class Region
    {
        public int Local, CompId;
        public string Name;
        public CompKind Kind;
        public Iface Exterior;
        public bool IsTrunk, IsRim;
        /// <summary>Design cells placed here by the type budgets (TypeBudget.Place, blood-wide placements excluded).</summary>
        public int DesignCells;
        public Vector2 Anchor, Center;
        public float Radius, Mound;
        public Color Tint;
        public uint Seed;
        /// <summary>Capillary bed (blood pool area): closed winding loop inside the organ; for skin a loop inside the rim.</summary>
        public Path2 CapLoop;
        /// <summary>Exterior pool area (interface pocket at the organ edge; gut lumen at the gut centre).</summary>
        public Vector2 ExtCenter;
        public float ExtRadius;
        /// <summary>Index of this organ's branch in each trunk channel (-1 for trunks).</summary>
        public int Branch = -1;
    }

    /// <summary>A blood trunk drawn as a branching channel: one branch per organ, each starting at the heart end (t = 0) and
    /// ending at the organ's capillary bed (t = 1). Branches share the main line along the body axis.</summary>
    public sealed class Channel
    {
        public int Local;
        public bool Arterial;
        public readonly List<Path2> Branches = new List<Path2>();
        public readonly List<int> BranchRegion = new List<int>();
    }

    /// <summary>Deterministic landscape layout of the adult graph (decision W7: positions are cosmetic; the kernel has pools,
    /// not places). A pure function of the compartment list (World.Comps), their design cell counts (Registry.TypeBudgets) and
    /// a fixed seed. XZ plane, head towards +Z. Also bakes the height and fluid fields the landscape and creatures sit on.</summary>
    public sealed class WorldLayout
    {
        public readonly uint Seed;
        public readonly Region[] Regions;            // by local compartment index
        public readonly Channel ArterialChannel, VenousChannel;
        public Vector2 BodyCenter;
        public float[] OutlineR { get; private set; } // body outline radius by angle bin
        public const int OutlineBins = 128;
        public Vector2 HeartPoint;
        public Rect Bounds;                          // grid bounds (XZ)

        // Baked fields on a regular grid (row-major, x fastest).
        public readonly int GridW, GridH;
        public readonly float GridStep;
        public Vector2 GridMin;
        public readonly float[] Height;              // terrain height
        public readonly float[] FluidLevel;          // fluid surface height (only meaningful where FluidKind != 0)
        public readonly byte[] FluidKind;            // 0 none, see Fluid* constants
        public readonly float[] Groove;              // 0..1 channel strength
        public readonly float[] Uncut;               // the ground before the channels and pockets are cut (an unformed channel fills back to it)
        public readonly float[] Plain;               // plain tissue height: the body base with no organ mound and no channel (embryo growth flattens to it)
        public readonly float[] CapGroove;           // 0..1 strength of an organ's capillary loop, and that organ (CapRegion): it forms with the organ
        public readonly short[] CapRegion;
        public readonly float[] TrunkGroove;         // 0..1 strength of the arterial and venous trunk channels only (embryo growth)
        public const byte FluidArterial = 1, FluidVenous = 2, FluidCapillary = 3, FluidLumen = 4, FluidPocket = 5;

        /// <summary>Per grid vertex: (local region index, weight) of the two strongest organ regions, the weights scaled so that
        /// they saturate inside an organ (as the terrain mesh UVs carry them to the flesh shader).</summary>
        public readonly Vector2[] Reg1, Reg2;
        /// <summary>Embryo growth (EmbryoGrowth): how formed each organ region's relief is, 0 (not yet: plain tissue) .. 1 (its
        /// mound and pattern). All 1 outside gestation. The flesh shader mirrors <see cref="FlatAt(int)"/> through _CV_RegE.</summary>
        public readonly float[] Formed;
        /// <summary>U2: shown organ stage per region, 0 nothing, 1 founders arriving, 2 small organic growth, 3 forming tissue,
        /// 4 recognisable organ (its face appears), 5 mature (EmbryoGrowth). All 5 outside gestation.</summary>
        public readonly float[] Stage;
        /// <summary>U2: per region, how busily its residents are building it (0..1, the flesh shader's weaving glow) and how
        /// immature it still is (0 mature .. 1 just recognisable: activity glow and motion are fainter). 0 outside gestation.</summary>
        public readonly float[] Build, Immature;
        /// <summary>True while some region is not fully formed or the territory limits the body (HeightAt and FluidAt then flatten).</summary>
        public bool Growing;
        /// <summary>U2: the ground the developing body has so far (null or off = all of it). Hidden ground sinks below the plain
        /// tissue; channels exist only where its vessel field says blood or lining cells have been.</summary>
        public Territory Terr;
        /// <summary>Largest body outline radius (from BodyCenter).</summary>
        public float BodyExtent { get { float m = 0f; foreach (var r in OutlineR) m = Mathf.Max(m, r); return m; } }
        /// <summary>How far below the plain tissue (Plain) flattened fluid sinks.</summary>
        public const float FlatFluidBelow = 0.4f;
        /// <summary>Channel strength is scaled by this (then saturated) when an unformed vessel or capillary loop flattens.</summary>
        public const float ChannelFlat = 4f;

        public int PoolCount => Regions.Length * 3;

        public WorldLayout(CompartmentDef[] comps, Registry reg, uint seed = 1)
        {
            Seed = seed;
            Regions = new Region[comps.Length];
            for (int l = 0; l < comps.Length; l++) Regions[l] = MakeRegion(l, comps[l], reg);
            PlaceRegions();
            BuildOutline();
            foreach (var r in Regions) BuildAreas(r);
            HeartPoint = FindHeart() ?? BodyCenter + new Vector2(0, 20);
            for (int l = 0; l < Regions.Length; l++)
            {
                if (Regions[l].Kind == CompKind.ArterialTrunk && ArterialChannel == null) ArterialChannel = BuildChannel(l, true);
                else if (Regions[l].Kind == CompKind.VenousTrunk && VenousChannel == null) VenousChannel = BuildChannel(l, false);
            }

            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (int k = 0; k < OutlineBins; k++)
            {
                var p = OutlinePoint(k * Mathf.PI * 2f / OutlineBins, 1f);
                minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.y); maxZ = Mathf.Max(maxZ, p.y);
            }
            const float margin = 22f;
            Bounds = Rect.MinMaxRect(minX - margin, minZ - margin, maxX + margin, maxZ + margin);
            GridStep = 0.8f;
            GridMin = Bounds.min;
            GridW = Mathf.CeilToInt(Bounds.width / GridStep) + 1;
            GridH = Mathf.CeilToInt(Bounds.height / GridStep) + 1;
            Height = new float[GridW * GridH]; FluidLevel = new float[GridW * GridH]; FluidKind = new byte[GridW * GridH]; Groove = new float[GridW * GridH];
            TrunkGroove = new float[GridW * GridH]; Plain = new float[GridW * GridH]; Uncut = new float[GridW * GridH]; CapGroove = new float[GridW * GridH]; CapRegion = new short[GridW * GridH];
            BakeFields();
            Formed = new float[Regions.Length];
            for (int l = 0; l < Formed.Length; l++) Formed[l] = 1f;
            Stage = new float[Regions.Length]; Build = new float[Regions.Length]; Immature = new float[Regions.Length];
            for (int l = 0; l < Stage.Length; l++) Stage[l] = 5f;
            Reg1 = new Vector2[GridW * GridH]; Reg2 = new Vector2[GridW * GridH];
            var weights = new float[Regions.Length];
            for (int j = 0; j < GridH; j++)
                for (int i = 0; i < GridW; i++)
                {
                    int k = j * GridW + i;
                    float sum = RegionWeights(GridMin + new Vector2(i, j) * GridStep, weights);
                    int i1 = -1, i2 = -1;
                    for (int l = 0; l < weights.Length; l++)
                    {
                        if (weights[l] <= 0f) continue;
                        if (i1 < 0 || weights[l] > weights[i1]) { i2 = i1; i1 = l; }
                        else if (i2 < 0 || weights[l] > weights[i2]) i2 = l;
                    }
                    float infl = Mathf.Clamp01(sum * 1.6f) / Mathf.Max(sum, 1e-4f);
                    Reg1[k] = i1 >= 0 ? new Vector2(i1, weights[i1] * infl) : Vector2.zero;
                    Reg2[k] = i2 >= 0 ? new Vector2(i2, weights[i2] * infl) : Vector2.zero;
                }
        }

        /// <summary>How unformed grid vertex k is, 0 when everything is formed (the larger of OrganFlatAt and ChannelFlatAt).
        /// Mirrored in CellViewFlesh.shader.</summary>
        public float FlatAt(int k) => Mathf.Max(OrganFlatAt(k), ChannelFlatAt(k));

        /// <summary>Unformed organs: saturate(w1 + w2) x (1 - weighted Formed). The ground sinks to plain tissue (Plain).</summary>
        public float OrganFlatAt(int k)
        {
            var a = Reg1[k]; var b = Reg2[k];
            float ws = a.y + b.y;
            if (ws <= 0.001f) return 0f;
            float f = (Formed[(int)(a.x + 0.5f)] * a.y + Formed[(int)(b.x + 0.5f)] * b.y) / ws;
            return Mathf.Clamp01(ws) * (1f - f);
        }

        Vector2 VertexPos(int k) => GridMin + new Vector2(k % GridW, k / GridW) * GridStep;

        /// <summary>U2: a trunk channel or capillary loop where no blood has ridden and no vessel lining cell sits yet (the
        /// territory's vessel field): the groove fills back to the ground around it (Uncut). Walls count too (x ChannelFlat,
        /// saturated), so no half-filled groove outlines the vessel.</summary>
        public float ChannelFlatAt(int k)
        {
            if (Terr == null || !Terr.On) return 0f;
            float g = Mathf.Max(TrunkGroove[k], CapGroove[k]);
            if (g <= 0f) return 0f;
            return Mathf.Clamp01(g * ChannelFlat) * (Terr.W == GridW ? Terr.ChannelUnformedCell(k) : ChannelUnformedSampled(k));
        }

        float ChannelUnformedSampled(int k) { var p = VertexPos(k); return Terr.ChannelUnformedAt(p.x, p.y); }

        /// <summary>U2: how far a ground point is from existing yet (0 grown or adult .. 1 not there).</summary>
        public float HiddenAt(float x, float z) => Terr == null || !Terr.On ? 0f : Terr.HiddenAt(x, z);
        /// <summary>U2: how hidden vertex k is (ground the body does not have yet): it sinks Territory.SinkDepth below the plain tissue.</summary>
        public float HiddenAt(int k)
        {
            if (Terr == null || !Terr.On) return 0f;
            if (Terr.W == GridW) return Terr.HiddenCell(k);
            var p = VertexPos(k);
            return Terr.HiddenAt(p.x, p.y);
        }

        // ---------------------------------------------------------------- regions

        static readonly (string name, float x, float z, float r, float g, float b)[] Anatomy =
        {
            ("Brain",    0f, 112f, 0.78f, 0.52f, 0.58f),
            ("Lymph",   36f,  92f, 0.46f, 0.26f, 0.52f),
            ("Lung",   -26f,  68f, 0.86f, 0.42f, 0.50f),
            ("Heart",   20f,  62f, 0.52f, 0.05f, 0.09f),
            ("Liver",  -28f,  32f, 0.38f, 0.06f, 0.10f),
            ("Pancreas",26f,  32f, 0.82f, 0.58f, 0.46f),
            ("Kidney",  30f,   6f, 0.48f, 0.10f, 0.16f),
            ("Gut",    -24f,   2f, 0.72f, 0.36f, 0.36f),
            ("Fat",     30f, -24f, 0.90f, 0.72f, 0.46f),
            ("Marrow", -28f, -30f, 0.70f, 0.22f, 0.30f),
            ("Muscle",   0f, -60f, 0.58f, 0.08f, 0.12f),
            ("Skin",     0f,   0f, 0.62f, 0.30f, 0.33f),
        };

        Region MakeRegion(int local, CompartmentDef c, Registry reg)
        {
            var r = new Region { Local = local, CompId = c.Id, Name = c.Name, Kind = c.Kind, Exterior = c.Exterior, Seed = Noise.Hash((uint)c.Id + 101U, Seed) };
            r.IsTrunk = c.Kind == CompKind.ArterialTrunk || c.Kind == CompKind.VenousTrunk;
            r.IsRim = c.Exterior == Iface.BodySurface;
            int n = 0;
            if (reg != null)
                foreach (var kv in reg.TypeBudgets)
                {
                    var pl = kv.Value.Place;
                    for (int i = 0; i + 1 < pl.Length; i += 2) if (pl[i] == c.Id) n += pl[i + 1];
                }
            r.DesignCells = n;
            r.Radius = Mathf.Min(8f + 2.6f * Mathf.Sqrt(Mathf.Max(n, 12)), 26f);
            r.Mound = 2.6f + 0.12f * r.Radius;
            int a = Array.FindIndex(Anatomy, e => e.name == c.Name);
            if (a >= 0)
            {
                r.Anchor = new Vector2(Anatomy[a].x, Anatomy[a].z);
                r.Tint = new Color(Anatomy[a].r, Anatomy[a].g, Anatomy[a].b);
            }
            else
            {
                // Unknown compartment: a ring position by id, and a tint from the hash (cosmetic).
                float ang = (c.Id * 2.39996f) % (Mathf.PI * 2f);
                r.Anchor = new Vector2(70f * Mathf.Cos(ang), 30f + 70f * Mathf.Sin(ang));
                r.Tint = Color.HSVToRGB(0.92f + 0.1f * Noise.U01(r.Seed), 0.55f, 0.6f);
            }
            r.Center = r.Anchor;
            return r;
        }

        Vector2? FindHeart()
        {
            // The heart is the systemic compartment holding the pump cells; found by name first, then the first systemic organ.
            foreach (var r in Regions) if (r.Name == "Heart") return r.Center;
            foreach (var r in Regions) if (r.Kind == CompKind.Systemic) return r.Center;
            return null;
        }

        bool IsEndCap(Region r) => r.Name == "Brain" || r.Name == "Muscle";

        void PlaceRegions()
        {
            var list = new List<Region>();
            foreach (var r in Regions) if (!r.IsTrunk && !r.IsRim) list.Add(r);
            const float gap = 5f, corridor = 7f;
            for (int it = 0; it < 400; it++)
            {
                for (int i = 0; i < list.Count; i++)
                    for (int j = i + 1; j < list.Count; j++)
                    {
                        var a = list[i]; var b = list[j];
                        var d = b.Center - a.Center; float dist = d.magnitude, min = a.Radius + b.Radius + gap;
                        if (dist >= min) continue;
                        Vector2 dir = dist > 1e-4f ? d / dist : new Vector2(Mathf.Cos(i + j), Mathf.Sin(i + j));
                        float push = (min - dist) * 0.5f;
                        a.Center -= dir * push; b.Center += dir * push;
                    }
                foreach (var r in list)
                {
                    r.Center += (r.Anchor - r.Center) * 0.01f;
                    if (!IsEndCap(r))
                    {
                        float need = r.Radius + corridor;
                        if (Mathf.Abs(r.Center.x) < need) r.Center.x = (r.Anchor.x >= 0 ? 1f : -1f) * need;
                    }
                }
            }
        }

        void BuildOutline()
        {
            float minZ = float.MaxValue, maxZ = float.MinValue;
            foreach (var r in Regions) if (!r.IsTrunk && !r.IsRim) { minZ = Mathf.Min(minZ, r.Center.y - r.Radius); maxZ = Mathf.Max(maxZ, r.Center.y + r.Radius); }
            if (minZ > maxZ) { minZ = -50; maxZ = 50; }
            BodyCenter = new Vector2(0f, (minZ + maxZ) * 0.5f);
            var raw = new float[OutlineBins];
            const float margin = 11f;
            for (int k = 0; k < OutlineBins; k++)
            {
                float ang = k * Mathf.PI * 2f / OutlineBins;
                var dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
                float best = 30f;
                foreach (var r in Regions)
                {
                    if (r.IsTrunk || r.IsRim) continue;
                    var v = r.Center - BodyCenter;
                    float along = Vector2.Dot(v, dir), perp = Mathf.Abs(v.x * dir.y - v.y * dir.x), rr = r.Radius + margin;
                    if (perp < rr) best = Mathf.Max(best, along + Mathf.Sqrt(rr * rr - perp * perp));
                }
                raw[k] = best;
            }
            var tmp = new float[OutlineBins];
            for (int pass = 0; pass < 10; pass++)
            {
                for (int k = 0; k < OutlineBins; k++)
                    tmp[k] = (raw[(k + OutlineBins - 1) % OutlineBins] + 2f * raw[k] + raw[(k + 1) % OutlineBins]) * 0.25f;
                // smoothing may only grow the outline (keeps every organ inside)
                for (int k = 0; k < OutlineBins; k++) raw[k] = Mathf.Max(tmp[k], raw[k] * 0.985f);
            }
            for (int k = 0; k < OutlineBins; k++)
                raw[k] *= 1f + 0.035f * Noise.Ring(k * Mathf.PI * 2f / OutlineBins, 2.5f, Seed + 7U);
            OutlineR = raw;
        }

        /// <summary>Body outline radius at an angle (radians), interpolated.</summary>
        public float OutlineAt(float ang)
        {
            float f = ang / (Mathf.PI * 2f); f -= Mathf.Floor(f); f *= OutlineBins;
            int i = (int)f; float u = f - i;
            return Mathf.Lerp(OutlineR[i % OutlineBins], OutlineR[(i + 1) % OutlineBins], u);
        }

        public Vector2 OutlinePoint(float ang, float q) => BodyCenter + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (OutlineAt(ang) * q);

        /// <summary>Normalised radial position: below 1 inside the body outline.</summary>
        public float BodyQ(Vector2 p, out float ang)
        {
            var v = p - BodyCenter; ang = Mathf.Atan2(v.y, v.x); if (ang < 0) ang += Mathf.PI * 2f;
            return v.magnitude / Mathf.Max(OutlineAt(ang), 1f);
        }

        void BuildAreas(Region r)
        {
            if (r.IsTrunk) return;
            var pts = new List<Vector2>();
            if (r.IsRim)
            {
                r.Center = BodyCenter;
                float sum = 0; for (int k = 0; k < OutlineBins; k++) sum += OutlineR[k];
                r.Radius = sum / OutlineBins;
                for (int k = 0; k < 160; k++) { float a = k * Mathf.PI * 2f / 160; pts.Add(OutlinePoint(a, 0.885f + 0.012f * Noise.Ring(a, 6f, r.Seed))); }
                r.CapLoop = new Path2(pts, true);
                r.ExtCenter = BodyCenter; r.ExtRadius = r.Radius * 1.1f;
                return;
            }
            for (int k = 0; k < 56; k++)
            {
                float a = k * Mathf.PI * 2f / 56;
                float rad = r.Radius * (0.6f + 0.1f * Noise.Ring(a, 2.2f, r.Seed + 3U));
                pts.Add(r.Center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * rad);
            }
            r.CapLoop = new Path2(pts, true);
            if (r.Exterior == Iface.GutLumen || r.Exterior == Iface.Maternal)
            {
                r.ExtCenter = r.Center; r.ExtRadius = 0.3f * r.Radius;
            }
            else
            {
                var outDir = r.Center - BodyCenter;
                if (r.Exterior == Iface.Air) outDir = new Vector2(-0.35f, 1f);
                outDir = outDir.sqrMagnitude > 1e-4f ? outDir.normalized : Vector2.up;
                r.ExtCenter = r.Center + outDir * (r.Radius * 0.92f);
                r.ExtRadius = Mathf.Max(2.5f, 0.26f * r.Radius);
            }
        }

        public float ShapeRadius(Region r, float ang) => r.Radius * (1f + 0.2f * Noise.Ring(ang, 2.6f, r.Seed));

        // ---------------------------------------------------------------- channels

        Channel BuildChannel(int local, bool arterial)
        {
            var ch = new Channel { Local = local, Arterial = arterial };
            uint s = Seed + (arterial ? 501U : 907U);
            float xa = arterial ? 7.5f : -7.5f;
            float zH = HeartPoint.y;
            for (int i = 0; i < Regions.Length; i++)
            {
                var r = Regions[i];
                if (r.IsTrunk) continue;
                var pts = new List<Vector2>();
                // Entry point on the organ's capillary loop (arterial and venous enter at different points).
                Vector2 end;
                float zTarget;
                if (r.IsRim)
                {
                    float ang = arterial ? 1.75f * Mathf.PI : 1.25f * Mathf.PI;   // lower flanks
                    end = r.CapLoop.At(ang / (Mathf.PI * 2f), out _);
                    zTarget = end.y;
                }
                else
                {
                    var toMain = new Vector2(xa - r.Center.x, Mathf.Clamp(zH - r.Center.y, -1f, 1f) * 0.4f);
                    float ang = Mathf.Atan2(toMain.y, toMain.x) + (arterial ? 0.45f : -0.45f);
                    end = r.Center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (r.Radius * 0.6f);
                    zTarget = r.Center.y;
                    if (IsEndCap(r)) zTarget = end.y + (r.Center.y > zH ? -r.Radius * 0.2f : r.Radius * 0.2f);
                }
                // Main line from the heart level along the body axis towards the organ's level, wiggling; the branch leaves
                // it before that level so it runs diagonally outwards like a real vessel tree.
                float dirZ = zTarget >= zH ? 1f : -1f;
                float early = zTarget - dirZ * 0.45f * Mathf.Abs(end.x - xa);
                zTarget = (early - zH) * dirZ > 0f ? early : zH + dirZ * 2f;
                float z = zH;
                pts.Add(new Vector2(HeartPoint.x * 0.5f + xa * 0.5f, zH + 2f));
                while ((zTarget - z) * dirZ > 0f)
                {
                    pts.Add(new Vector2(xa + 9f * Noise.Fbm(0.5f, z * 0.025f, s, 2), z));
                    z += 2f * dirZ;
                }
                var from = new Vector2(xa + 9f * Noise.Fbm(0.5f, zTarget * 0.025f, s, 2), zTarget);
                pts.Add(from);
                // Curved branch from the main line to the organ.
                var mid = (from + end) * 0.5f;
                var d = end - from; var perp = new Vector2(-d.y, d.x);
                float bend = (Noise.U01(Noise.Hash((uint)i, s)) < 0.5f ? -1f : 1f) * (0.22f + 0.3f * Noise.U01(Noise.Hash((uint)i, s + 1U)));
                var ctrl = mid + perp * bend;
                int steps = Mathf.Max(6, Mathf.CeilToInt(d.magnitude / 2f));
                for (int k = 1; k <= steps; k++)
                {
                    float t = k / (float)steps;
                    var b = (1 - t) * (1 - t) * from + 2 * (1 - t) * t * ctrl + t * t * end;
                    var tn = d.sqrMagnitude > 1e-4f ? perp.normalized : Vector2.zero;
                    b += tn * (1.8f * Noise.Value(t * 4f, i * 3.1f, s + 11U) * Mathf.Sin(t * Mathf.PI));
                    pts.Add(b);
                }
                ch.Branches.Add(new Path2(pts, false));
                ch.BranchRegion.Add(i);
                if (r.Branch < 0) r.Branch = ch.Branches.Count - 1;
            }
            return ch;
        }

        public Channel ChannelOf(Region r) => r.Kind == CompKind.ArterialTrunk ? ArterialChannel : r.Kind == CompKind.VenousTrunk ? VenousChannel : null;

        // ---------------------------------------------------------------- pool places

        /// <summary>True when the pool has an area in the landscape (every pool of the layout's compartments should).</summary>
        public bool HasPlace(int pool)
        {
            if (pool < 0 || pool >= PoolCount) return false;
            var r = Regions[pool / 3];
            if (r.IsTrunk) { var ch = ChannelOf(r); return ch != null && ch.Branches.Count > 0; }
            return r.CapLoop != null && r.Radius > 0f && (pool % 3 != 2 || r.ExtRadius > 0f);
        }

        /// <summary>A point in a tissue area; a, b uniform in [0, 1).</summary>
        public Vector2 SampleTissue(Region r, float a, float b)
        {
            float ang = a * Mathf.PI * 2f;
            if (r.IsRim) return OutlinePoint(ang, 0.925f + 0.05f * b);
            float rad = ShapeRadius(r, ang);
            float q = r.Exterior == Iface.GutLumen ? 0.4f + 0.36f * b : 0.76f * Mathf.Sqrt(b);
            return r.Center + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (rad * q);
        }

        /// <summary>A point in an exterior (interface) area.</summary>
        public Vector2 SampleExterior(Region r, float a, float b)
        {
            float ang = a * Mathf.PI * 2f;
            if (r.IsRim) return OutlinePoint(ang, 1.05f + 0.06f * b);
            return r.ExtCenter + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * (r.ExtRadius * 0.85f * Mathf.Sqrt(b));
        }

        /// <summary>A point on a capillary bed: fraction u along the loop, lateral offset in units.</summary>
        public Vector2 SampleLoop(Region r, float u, float lateral)
        {
            var p = r.CapLoop.At(u, out var tan);
            return p + new Vector2(-tan.y, tan.x) * lateral;
        }

        public Vector2 SampleBranch(Channel ch, int branch, float t, float lateral)
        {
            var p = ch.Branches[branch].At(t, out var tan);
            return p + new Vector2(-tan.y, tan.x) * lateral;
        }

        // ---------------------------------------------------------------- baked fields

        struct Seg { public Vector2 A, B; public float Width, Depth; public byte Kind; public short Region; }

        void BakeFields()
        {
            int n = GridW * GridH;
            var pre = new float[n];
            // 1. body base, rim ridge, organ mounds, lumpy detail
            for (int j = 0; j < GridH; j++)
                for (int i = 0; i < GridW; i++)
                {
                    var p = GridMin + new Vector2(i, j) * GridStep;
                    float q = BodyQ(p, out float ang);
                    float h;
                    if (q < 1f) h = 1.0f + 1.8f * Noise.Fbm(p.x * 0.03f, p.y * 0.03f, Seed + 21U, 3);
                    else h = 1.0f - 16f * Mathf.SmoothStep(0f, 1f, (q - 1f) / 0.35f) + 1.6f * Noise.Fbm(p.x * 0.06f, p.y * 0.06f, Seed + 22U, 3);
                    float rq = (q - 0.975f) / 0.045f;
                    h += 2.8f * Mathf.Exp(-rq * rq) * (1f + 0.25f * Noise.Ring(ang, 9f, Seed + 23U));
                    Plain[j * GridW + i] = h + 0.25f * Noise.Fbm(p.x * 0.33f, p.y * 0.33f, Seed + 24U, 3) * (q < 1.05f ? 1f : 0.4f);   // no organ, no channel
                    float wsum = 0f;
                    foreach (var r in Regions)
                    {
                        if (r.IsTrunk || r.IsRim) continue;
                        var v = p - r.Center; float a2 = Mathf.Atan2(v.y, v.x);
                        float d = v.magnitude / ShapeRadius(r, a2);
                        if (d >= 1.05f) continue;
                        float w = 1f - Mathf.SmoothStep(0f, 1f, (d - 0.45f) / 0.6f);
                        h += r.Mound * w; wsum += w;
                        // V6 O: the organ's own silhouette on its mound (OrganShapes, cosmetic; the shader draws the matching pattern)
                        h += OrganShapes.Static(OrganLife.KindOf(r.Name), v / r.Radius) * w;
                    }
                    h += (0.25f + 0.55f * Mathf.Clamp01(wsum)) * Noise.Fbm(p.x * 0.33f, p.y * 0.33f, Seed + 24U, 3) * (q < 1.05f ? 1f : 0.4f);
                    pre[j * GridW + i] = h;
                }

            // 2. channel and capillary grooves, pockets
            var segs = new List<Seg>();
            void AddPath(Path2 path, float w0, float w1, float depth, byte kind, short region = -1)
            {
                for (int k = 1; k < path.P.Length; k++)
                {
                    float t = path.Cum[k] / path.Length;
                    segs.Add(new Seg { A = path.P[k - 1], B = path.P[k], Width = Mathf.Lerp(w0, w1, t), Depth = depth, Kind = kind, Region = region });
                }
            }
            foreach (var ch in new[] { ArterialChannel, VenousChannel })
            {
                if (ch == null) continue;
                foreach (var b in ch.Branches) AddPath(b, 3.6f, 2.4f, 3.2f, ch.Arterial ? FluidArterial : FluidVenous);
            }
            for (int l = 0; l < Regions.Length; l++)
                if (!Regions[l].IsTrunk && Regions[l].CapLoop != null) AddPath(Regions[l].CapLoop, 2.2f, 2.2f, 2.0f, FluidCapillary, (short)l);
            // V6: the heart chamber joining the venous and arterial trunks at their heart ends (the way blood passes from the
            // venous trunk to the lung branch and from the lung to the arterial trunk)
            if (ArterialChannel != null && VenousChannel != null && ArterialChannel.Branches.Count > 0 && VenousChannel.Branches.Count > 0)
                segs.Add(new Seg { A = VenousChannel.Branches[0].P[0], B = ArterialChannel.Branches[0].P[0], Width = 3.4f, Depth = 3.2f, Kind = FluidVenous, Region = -1 });

            for (int k = 0; k < n; k++) { Uncut[k] = pre[k]; Height[k] = pre[k]; FluidKind[k] = 0; Groove[k] = 0f; FluidLevel[k] = pre[k]; }
            var depthAt = new float[n];
            foreach (var s in segs)
            {
                float reach = s.Width;
                int i0 = Mathf.FloorToInt((Mathf.Min(s.A.x, s.B.x) - reach - GridMin.x) / GridStep), i1 = Mathf.CeilToInt((Mathf.Max(s.A.x, s.B.x) + reach - GridMin.x) / GridStep);
                int j0 = Mathf.FloorToInt((Mathf.Min(s.A.y, s.B.y) - reach - GridMin.y) / GridStep), j1 = Mathf.CeilToInt((Mathf.Max(s.A.y, s.B.y) + reach - GridMin.y) / GridStep);
                i0 = Mathf.Max(i0, 0); j0 = Mathf.Max(j0, 0); i1 = Mathf.Min(i1, GridW - 1); j1 = Mathf.Min(j1, GridH - 1);
                var ab = s.B - s.A; float len2 = Mathf.Max(ab.sqrMagnitude, 1e-6f);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        var p = GridMin + new Vector2(i, j) * GridStep;
                        float t = Mathf.Clamp01(Vector2.Dot(p - s.A, ab) / len2);
                        float dist = Vector2.Distance(p, s.A + ab * t);
                        if (dist >= reach) continue;
                        float g = 1f - dist / reach; g = g * g * (3f - 2f * g);
                        int idx = j * GridW + i;
                        float dep = g * s.Depth;
                        if (dep > depthAt[idx])
                        {
                            depthAt[idx] = dep;
                            if (g > Groove[idx] || FluidKind[idx] == 0) FluidKind[idx] = s.Kind;
                        }
                        if (g > Groove[idx]) Groove[idx] = g;
                        if ((s.Kind == FluidArterial || s.Kind == FluidVenous) && g > TrunkGroove[idx]) TrunkGroove[idx] = g;
                        if (s.Region >= 0 && g > CapGroove[idx]) { CapGroove[idx] = g; CapRegion[idx] = s.Region; }
                    }
            }
            // pockets: gut lumen and interface pockets
            foreach (var r in Regions)
            {
                if (r.IsTrunk || r.IsRim) continue;
                bool lumen = r.Exterior == Iface.GutLumen || r.Exterior == Iface.Maternal;
                float depth = lumen ? 3.2f : 2.0f;
                int i0 = Mathf.Max(0, Mathf.FloorToInt((r.ExtCenter.x - r.ExtRadius - GridMin.x) / GridStep)), i1 = Mathf.Min(GridW - 1, Mathf.CeilToInt((r.ExtCenter.x + r.ExtRadius - GridMin.x) / GridStep));
                int j0 = Mathf.Max(0, Mathf.FloorToInt((r.ExtCenter.y - r.ExtRadius - GridMin.y) / GridStep)), j1 = Mathf.Min(GridH - 1, Mathf.CeilToInt((r.ExtCenter.y + r.ExtRadius - GridMin.y) / GridStep));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        var p = GridMin + new Vector2(i, j) * GridStep;
                        var v = p - r.ExtCenter;
                        float d = v.magnitude / (r.ExtRadius * (1f + 0.15f * Noise.Ring(Mathf.Atan2(v.y, v.x), 2f, r.Seed + 9U)));
                        if (d >= 1f) continue;
                        float g = 1f - d; g = g * g * (3f - 2f * g);
                        int idx = j * GridW + i;
                        float dep = g * depth;
                        if (dep > depthAt[idx]) { depthAt[idx] = dep; FluidKind[idx] = lumen ? FluidLumen : FluidPocket; }
                        if (g > Groove[idx]) Groove[idx] = g;
                    }
            }
            for (int k = 0; k < n; k++)
            {
                Height[k] = pre[k] - depthAt[k];
                FluidLevel[k] = pre[k] - 0.55f * MaxDepthNear(k, depthAt);
            }
        }

        // The fluid surface sits a little over half way down the groove; use the local maximum depth so the surface is level across.
        float MaxDepthNear(int k, float[] depthAt)
        {
            int i = k % GridW, j = k / GridW; float m = depthAt[k];
            for (int dj = -2; dj <= 2; dj++)
                for (int di = -2; di <= 2; di++)
                {
                    int ii = i + di, jj = j + dj;
                    if (ii < 0 || jj < 0 || ii >= GridW || jj >= GridH) continue;
                    m = Mathf.Max(m, depthAt[jj * GridW + ii]);
                }
            return m;
        }

        float Sample(float[] f, float x, float z)
        {
            float gx = (x - GridMin.x) / GridStep, gz = (z - GridMin.y) / GridStep;
            gx = Mathf.Clamp(gx, 0f, GridW - 1.001f); gz = Mathf.Clamp(gz, 0f, GridH - 1.001f);
            int i = (int)gx, j = (int)gz; float u = gx - i, v = gz - j;
            int k = j * GridW + i;
            float a = f[k], b = f[k + 1], c = f[k + GridW], d = f[k + GridW + 1];
            return (a + (b - a) * u) + ((c + (d - c) * u) - (a + (b - a) * u)) * v;
        }

        public float HeightAt(float x, float z) => Growing ? SampleFlat(Height, 0f, x, z, true) : Sample(Height, x, z);

        /// <summary>U2: the ground where a creature stands. Every creature reveals the ground round itself (EmbryoGrowth stamps
        /// the territory after it moves), so its feet go by the ground as it is once revealed: organs and channels flatten as
        /// they form, but the territory's sinking does not apply (a walker at the edge of the known world does not dip into the
        /// darkness in front of it).</summary>
        public float StandAt(float x, float z) => Growing ? SampleFlat(Height, 0f, x, z, false) : Sample(Height, x, z);
        /// <summary>U2: fluid surface (else ground) where a swimming creature is, as <see cref="StandAt"/>.</summary>
        public float SwimAt(float x, float z) => Growing
            ? Mathf.Max(SampleFlat(FluidLevel, FlatFluidBelow, x, z, false), SampleFlat(Height, 0f, x, z, false))
            : Mathf.Max(Sample(FluidLevel, x, z), Sample(Height, x, z));

        // Sample with unformed organs pulled towards a floor level (embryo growth), as the shader does per vertex.
        /// <summary>Plain tissue height (no organ, no channel) at a world point.</summary>
        public float PlainAt(float x, float z) => Sample(Plain, x, z);

        /// <summary>Field value at vertex k after embryo flattening: channels fill to Uncut, unformed organs sink to Plain, and
        /// ground the body does not have yet sinks below it (mirrored in the shader).</summary>
        float Flat(float[] f, int k, float below, bool terr)
        {
            float v = Mathf.Lerp(f[k], Uncut[k] - below, ChannelFlatAt(k));
            v = Mathf.Lerp(v, Plain[k] - below, OrganFlatAt(k));
            float hid = terr ? HiddenAt(k) : 0f;
            return hid > 0f ? Mathf.Lerp(v, Plain[k] - below - Territory.SinkDepth, hid) : v;
        }

        float SampleFlat(float[] f, float below, float x, float z, bool terr)
        {
            float gx = (x - GridMin.x) / GridStep, gz = (z - GridMin.y) / GridStep;
            gx = Mathf.Clamp(gx, 0f, GridW - 1.001f); gz = Mathf.Clamp(gz, 0f, GridH - 1.001f);
            int i = (int)gx, j = (int)gz; float u = gx - i, v = gz - j;
            int k = j * GridW + i;
            float a = Flat(f, k, below, terr), b = Flat(f, k + 1, below, terr), c = Flat(f, k + GridW, below, terr), d = Flat(f, k + GridW + 1, below, terr);
            return (a + (b - a) * u) + ((c + (d - c) * u) - (a + (b - a) * u)) * v;
        }

        /// <summary>Fluid kind of the nearest grid cell (0 = dry ground).</summary>
        public byte FluidKindAt(float x, float z)
        {
            int i = Mathf.Clamp(Mathf.RoundToInt((x - GridMin.x) / GridStep), 0, GridW - 1), j = Mathf.Clamp(Mathf.RoundToInt((z - GridMin.y) / GridStep), 0, GridH - 1);
            return FluidKind[j * GridW + i];
        }

        /// <summary>Fluid surface height where there is fluid, else the terrain height.</summary>
        public float FluidAt(float x, float z) => Growing
            ? Mathf.Max(SampleFlat(FluidLevel, FlatFluidBelow, x, z, true), SampleFlat(Height, 0f, x, z, true))
            : Mathf.Max(Sample(FluidLevel, x, z), Sample(Height, x, z));

        /// <summary>Organ weights at a point (for colouring), into w (length Regions.Length). Returns the sum.</summary>
        public float RegionWeights(Vector2 p, float[] w)
        {
            float sum = 0f;
            for (int l = 0; l < Regions.Length; l++)
            {
                var r = Regions[l]; w[l] = 0f;
                if (r.IsTrunk) continue;
                if (r.IsRim)
                {
                    float q = BodyQ(p, out _);
                    float x = (q - 0.95f) / 0.08f;
                    w[l] = Mathf.Exp(-x * x);
                }
                else
                {
                    var v = p - r.Center;
                    float d = v.magnitude / ShapeRadius(r, Mathf.Atan2(v.y, v.x));
                    float t = Mathf.Clamp01(1.15f - d); w[l] = t * t;
                }
                sum += w[l];
            }
            return sum;
        }
    }
}
