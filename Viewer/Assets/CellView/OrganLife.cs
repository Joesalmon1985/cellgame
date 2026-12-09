using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Organ personalities (V6 O). Which organ a region is (by its compartment name).</summary>
    public enum OrganKind { None = 0, Heart, Lung, Gut, Brain, Liver, Kidney, Fat, Marrow, Skin, Pancreas, Muscle, Lymph, Placenta, Nursery }

    /// <summary>Organ silhouettes (V6 O, cosmetic): the static relief of each organ's mound at u = offset from the region centre /
    /// radius, baked into the terrain by WorldLayout so creatures stand on it. CellViewFlesh.shader (organShape) draws the
    /// matching pattern and the activity-driven motion.</summary>
    public static class OrganShapes
    {
        static float Sat(float x) => Mathf.Clamp01(x);

        /// <summary>Branch mask 0..1 of the placental villous tree at polar (r, a): three trunks from the centre, each forking in two
        /// at r = 0.4 and again at r = 0.7 (ridge width constant in arc length), so the mound reads as branching and nourishing.</summary>
        /// <summary>GLSL smoothstep(e0, e1, x) (Mathf.SmoothStep is a different function).</summary>
        static float Edge(float e0, float e1, float x) { float t = Mathf.Clamp01((x - e0) / (e1 - e0)); return t * t * (3f - 2f * t); }

        public static float Villi(float r, float a)
        {
            float m = 0f;
            for (int level = 0; level < 3; level++)
            {
                int n = 3 << level;                                       // branches in this ring
                float lo = level == 0 ? 0.08f : level == 1 ? 0.36f : 0.66f, hi = level == 0 ? 0.46f : level == 1 ? 0.76f : 1.04f;
                float band = Edge(lo - 0.04f, lo + 0.04f, r) * (1f - Edge(hi - 0.06f, hi + 0.02f, r));
                float d = r * Mathf.Abs(Mathf.Sin(a * n * 0.5f)) / (n * 0.5f);   // distance to the nearest branch line
                float w = 0.075f - 0.02f * level;
                m = Mathf.Max(m, band * Mathf.Exp(-(d * d) / (w * w)));
            }
            return m;
        }
        public static float Static(OrganKind k, Vector2 u)
        {
            float r = u.magnitude, a = Mathf.Atan2(u.y, u.x), body = Sat(1.2f - r), r2 = r * r;
            switch (k)
            {
                case OrganKind.Heart:      // a clenched knot of spiral muscle bands
                    return body * (1.2f * (1f - r2) + 1.1f * (0.5f + 0.5f * Mathf.Sin(a * 3f + r * 10f)));
                case OrganKind.Lung:       // two soft lobes either side of a deep cleft
                {
                    float lobes = Mathf.Exp(-(u - new Vector2(-0.42f, 0f)).sqrMagnitude * 5f) + Mathf.Exp(-(u - new Vector2(0.42f, 0f)).sqrMagnitude * 5f);
                    return lobes * 2.6f - Mathf.Exp(-u.x * u.x * 40f) * body * 3.5f - (1f - Sat(lobes)) * body * 1.2f;
                }
                case OrganKind.Gut:        // ringed folds round a wide mouth pit
                    return body * 0.35f * (0.5f + 0.5f * Mathf.Sin(r * 16f)) - 2.4f * Mathf.Exp(-r2 * 22f) + 0.9f * Mathf.Exp(-(r - 0.32f) * (r - 0.32f) * 60f);
                case OrganKind.Brain:      // a high dome of deep folds
                {
                    float m = Mathf.Abs(Mathf.Sin(u.x * 13f + 2.2f * Mathf.Sin(u.y * 9f)) * Mathf.Sin(u.y * 11f + 2f * Mathf.Sin(u.x * 7f)));
                    return body * (1.6f * (1f - r2) + 1.6f * m);
                }
                case OrganKind.Liver:      // a broad low lobe covered in nodules
                {
                    float nod = Sat((0.5f + 0.5f * Mathf.Sin(u.x * 17f) * Mathf.Sin(u.y * 17f + 1.3f)) * 2.4f - 1.1f);
                    return body * (0.6f * (1f - r2) + 2.0f * nod) - 0.6f * body;
                }
                case OrganKind.Kidney:     // twin beans with pores
                {
                    Vector2 v1 = u - new Vector2(-0.38f, 0f), v2 = u - new Vector2(0.38f, 0f);
                    float bean = Mathf.Exp(-(v1.x * v1.x * 9f + v1.y * v1.y * 3.5f)) + Mathf.Exp(-(v2.x * v2.x * 9f + v2.y * v2.y * 3.5f));
                    float pore = Sat(Mathf.Sin(u.x * 40f) * Mathf.Sin(u.y * 40f) * 2f - 1f);
                    return bean * 3.6f - pore * bean * 0.5f - body * 2.6f;
                }
                case OrganKind.Fat:        // one round dome of soft sacs
                    return Mathf.Exp(-r2 * 2.2f) * 1.8f + 0.3f * Sat((0.5f + 0.5f * Mathf.Sin(u.x * 12f) * Mathf.Sin(u.y * 12f)) * 2f - 0.6f);
                case OrganKind.Marrow:     // calcified ridges round a sunken nest
                    return Mathf.Exp(-(r - 0.78f) * (r - 0.78f) * 45f) * (0.75f + 0.25f * Mathf.Sin(a * 9f)) * 4.5f - Mathf.Exp(-r2 * 6f) * 2.4f;
                case OrganKind.Pancreas:   // grape-like lobules
                    return body * (0.3f + 2.0f * Sat((0.5f + 0.5f * Mathf.Sin(u.x * 22f) * Mathf.Sin(u.y * 20f + 0.7f)) * 2.4f - 1f)) - 0.8f * body;
                case OrganKind.Muscle:     // a long band of parallel bundles
                    return body * (0.4f + 1.1f * (0.5f + 0.5f * Mathf.Sin(u.x * 26f))) - body * 1.5f * Sat(Mathf.Abs(u.y) * 1.6f - 0.4f);
                case OrganKind.Lymph:      // knotted nodes
                    return body * 2.4f * Sat((0.5f + 0.5f * Mathf.Sin(u.x * 9f + 0.4f) * Mathf.Sin(u.y * 9f)) * 2.8f - 1.3f) - 1.2f * body;
                case OrganKind.Placenta:   // a branching tree of villi: ridges that fork twice towards the rim, round a low central plate
                    return body * (0.5f * (1f - r2) + 2.2f * Villi(r, a)) - 0.5f * body;
                case OrganKind.Nursery:    // a primordial nursery: a soft dome blistered with round buds, no hard edges
                    return body * (0.9f * (1f - r2) + 0.9f * Sat((0.5f + 0.5f * Mathf.Sin(u.x * 8.5f + 0.3f) * Mathf.Sin(u.y * 8.5f + 1.1f)) * 2.2f - 0.9f));
            }
            return 0f;
        }
    }

    /// <summary>Organ activity (V6 O): per organ region up to three activity values, each a pure function of named kernel values
    /// (see <see cref="Of"/>), sampled once per kernel tick and eased on screen with a bounded change per second
    /// (<see cref="Ease"/>). Read only: World, Observer, registry definitions.</summary>
    public sealed class OrganLife
    {
        public static OrganKind KindOf(string name)
        {
            switch (name)
            {
                case "Heart": return OrganKind.Heart; case "Lung": return OrganKind.Lung; case "Gut": return OrganKind.Gut;
                case "Brain": return OrganKind.Brain; case "Liver": return OrganKind.Liver; case "Kidney": return OrganKind.Kidney;
                case "Fat": return OrganKind.Fat; case "Marrow": return OrganKind.Marrow; case "Skin": return OrganKind.Skin;
                case "Pancreas": return OrganKind.Pancreas; case "Muscle": return OrganKind.Muscle; case "Lymph": return OrganKind.Lymph;
                case "EmbryoOuter": return OrganKind.Placenta;
                case "EmbryoInner": case "EmbryoEctoderm": case "EmbryoMesoderm": case "EmbryoEndoderm": return OrganKind.Nursery;
            }
            return OrganKind.None;
        }

        /// <summary>The kernel values one organ's activity is computed from (one tick's sample of its region).</summary>
        public struct Inputs
        {
            public int Cells;          // live cells resident in the region's pools (World.CAlive, CPool)
            public int Fired;          // of those, cells that acted this tick (Observer.LastTick == World.Tick - 1)
            public int FiredA, FiredB, FiredC;   // per organ: acting cells by kind of rule (see Of)
            public long Amount, AmountRef;       // per organ: an amount and its reference (see Of)
            public int Born;           // cells born this tick in the region (World.CBornTick == World.Tick - 1)
            public long WearSum;       // sum of World.WearOf over the live cells resident in the region (mean wear = WearSum / Cells)
            public int Trophoblasts;   // placenta: World.CountByType[TTrophoblast]
            public bool CordOpen;      // placenta: World.CordOpen
            // U2 (embryo growth, Growth.cs): the organ's own residents
            public int Tissue;         // live cells in the region's tissue and exterior pools
            public int Blood;          // live cells in the region's blood pool
            public int Lining;         // vessel lining cells in its tissue pool (they lay the capillary loop)
            public int FirstBorn;      // earliest World.CBornTick of its tissue residents (int.MaxValue when none): the organ's age
        }

        /// <summary>Activity values (x main, y second, z third), each 0..1.5, as a pure function of the inputs:
        /// Heart x = World.PumpWorkPrev / reference (Amount / AmountRef), y = falter = share of heart muscle short of ATP (FiredA / Cells);
        /// Lung x = World.BreathWorkPrev / reference; Gut x = lumen glucose + amino acids + fatty acids (World.PoolAmt, Gut exterior pool)
        /// / reference, y = share of gut cells that exported (Transport) this tick; Brain x = share of neurons that fired Connect or Signal;
        /// Liver x = glycogen storing, y = glycogen release, z = urea making (rules by recipe), as shares of liver cells this tick;
        /// Kidney x = share of tubule cells transporting; Fat x = total World.Inv[StoredFat] / design total (Start x design count);
        /// Marrow x = births this tick (any) / 4; Skin x = Sig.Damage in the skin tissue pool / Budget.BreachDamageLevel;
        /// Pancreas x = Sig.Insulin in its blood pool / reference; Muscle x = World.WorkPrev (Move work) / reference;
        /// Lymph x = residents / design count;
        /// Placenta x = cord flow (World.UmbilicalRateNow / Budget.UmbilicalRate1024, i.e. the vessel lining that makes the cord),
        /// y = exchange surface (trophoblast count x Budget.PlacentaConductance / 1024, the share of the villous surface in use, as
        /// EmbryoPlacenta exchanges O2, CO2, water, urea and lactate), z = withering 1 once the cord is cut (World.CordOpen false);
        /// Nursery x = births this tick in the layer / 4.</summary>
        public static Vector3 Of(OrganKind k, in Inputs i)
        {
            int cells = i.Cells;
            float share(int n) => cells > 0 ? Mathf.Clamp01(n / (float)cells) : 0f;
            float ratio = i.AmountRef > 0 ? Mathf.Clamp(i.Amount / (float)i.AmountRef, 0f, 1.5f) : 0f;
            switch (k)
            {
                case OrganKind.Heart: return new Vector3(ratio, share(i.FiredA), 0f);
                case OrganKind.Lung: return new Vector3(ratio, 0f, 0f);
                case OrganKind.Gut: return new Vector3(ratio, Mathf.Clamp01(share(i.FiredA) * 4f), 0f);
                case OrganKind.Brain: return new Vector3(Mathf.Clamp01(share(i.FiredA) * 3f), 0f, 0f);
                case OrganKind.Liver: return new Vector3(Mathf.Clamp01(share(i.FiredA) * 3f), Mathf.Clamp01(share(i.FiredB) * 3f), Mathf.Clamp01(share(i.FiredC) * 3f));
                case OrganKind.Kidney: return new Vector3(Mathf.Clamp01(share(i.FiredA) * 2f), 0f, 0f);
                case OrganKind.Fat: return new Vector3(ratio, 0f, 0f);
                case OrganKind.Marrow: return new Vector3(Mathf.Clamp01(i.Born / 4f), 0f, 0f);
                case OrganKind.Skin: return new Vector3(ratio, 0f, 0f);
                case OrganKind.Pancreas: return new Vector3(ratio, 0f, 0f);
                case OrganKind.Muscle: return new Vector3(ratio, 0f, 0f);
                case OrganKind.Lymph: return new Vector3(ratio, 0f, 0f);
                case OrganKind.Placenta: return new Vector3(ratio, Mathf.Clamp01(i.Trophoblasts * (float)Budget.PlacentaConductance / 1024f), i.CordOpen ? 0f : 1f);
                case OrganKind.Nursery: return new Vector3(Mathf.Clamp01(i.Born / 4f), 0f, 0f);
            }
            return Vector3.zero;
        }

        /// <summary>Displayed value moves towards the target by at most `rate` per second (nothing pops).</summary>
        public static float Ease(float shown, float target, float dt, float rate)
        {
            float d = Mathf.Clamp(target - shown, -rate * dt, rate * dt);
            return shown + d;
        }
        public const float RiseRate = 2.5f, FallRate = 0.8f, WitherRate = 0.1f;    // per second: impulses (births, pulses) rise fast and fade slowly

        public readonly OrganKind[] Kind;
        public readonly Vector3[] Target, Shown;
        public readonly Inputs[] Last;
        /// <summary>Mean World.WearOf of the live cells resident in each region at the last sample (0 when empty): the organ faces age with it.</summary>
        public readonly float[] MeanWear;
        readonly long[] refAmt;
        readonly int n;
        int sampled = -1;
        byte[] liverKind;     // rule id -> 1 store glycogen, 2 release glycogen, 3 make urea

        public OrganLife(WorldLayout layout)
        {
            n = layout.Regions.Length;
            Kind = new OrganKind[n]; Target = new Vector3[n]; Shown = new Vector3[n]; Last = new Inputs[n]; MeanWear = new float[n]; refAmt = new long[n];
            for (int r = 0; r < n; r++) Kind[r] = KindOf(layout.Regions[r].Name);
        }

        /// <summary>Samples the kernel once per tick (World.Tick changed), then eases the shown values every frame.</summary>
        public void Update(World w, Observer o, float dt)
        {
            if (w.Tick != sampled) { Sample(w, o); sampled = w.Tick; }
            for (int r = 0; r < n; r++)
            {
                var s = Shown[r]; var t = Target[r];
                s.x = Ease(s.x, t.x, dt, t.x > s.x ? RiseRate : FallRate);
                s.y = Ease(s.y, t.y, dt, t.y > s.y ? RiseRate : FallRate);
                s.z = Ease(s.z, t.z, dt, Kind[r] == OrganKind.Placenta ? WitherRate : (t.z > s.z ? RiseRate : FallRate));
                Shown[r] = s;
            }
        }

        /// <summary>Samples the kernel now if the tick changed since the last sample (U2: the growth reads it before the frame's
        /// LivingLandscape update).</summary>
        public void SampleIfStale(World w, Observer o) { if (w.Tick != sampled) { Sample(w, o); sampled = w.Tick; } }

        public void Snap() { for (int r = 0; r < n; r++) Shown[r] = Target[r]; }

        void Sample(World w, Observer o)
        {
            var reg = w.Reg;
            if (liverKind == null) BuildLiverKinds(reg);
            var inp = new Inputs[n];
            for (int r = 0; r < n; r++) inp[r].FirstBorn = int.MaxValue;
            int now = w.Tick - 1;
            var types = reg.TypeById;
            int tFatDesign = 0;
            for (int s = 0; s < w.High; s++)
            {
                if (w.CAlive[s] == 0) continue;
                int pool = w.CPool[s]; if (pool < 0) continue;
                int r = pool / 3; if (r >= n) continue;
                var k = Kind[r];
                ref var i = ref inp[r];
                i.Cells++;
                i.WearSum += w.WearOf(s);
                bool fired = o != null && o.LastTick[s] == now;
                if (fired) i.Fired++;
                if (w.CBornTick[s] == now) i.Born++;
                int t = w.CType[s];
                if (pool % 3 == 0) i.Blood++;
                else
                {
                    i.Tissue++;
                    if (w.CBornTick[s] < i.FirstBorn) i.FirstBorn = w.CBornTick[s];
                    if (t == Budget.TVesselLining) i.Lining++;
                }
                switch (k)
                {
                    case OrganKind.Heart:
                        if (t == Budget.THeartMuscle && types[t] != null)
                        {
                            int a0 = NeedLevels.Start(types[t].B, S.ATP);
                            if (a0 > 0 && w.Inv[s * World.CS + S.ATP] * 2 < a0) i.FiredA++;     // World.Inv[ATP] below half the design
                        }
                        break;
                    case OrganKind.Gut: if (fired && t == Budget.TGutLining && o.LastFn[s] == Fn.Transport) i.FiredA++; break;
                    case OrganKind.Brain: if (fired && (o.LastFn[s] == Fn.Connect || o.LastFn[s] == Fn.Signal)) i.FiredA++; break;
                    case OrganKind.Kidney: if (fired && o.LastFn[s] == Fn.Transport) i.FiredA++; break;
                    case OrganKind.Liver:
                        if (fired) { int rl = o.LastRule[s]; byte lk = rl >= 0 && rl < liverKind.Length ? liverKind[rl] : (byte)0; if (lk == 1) i.FiredA++; else if (lk == 2) i.FiredB++; else if (lk == 3) i.FiredC++; }
                        break;
                    case OrganKind.Fat:
                        if (t == Budget.TFatCell && types[t] != null) { i.Amount += w.Inv[s * World.CS + S.StoredFat]; tFatDesign += NeedLevels.Start(types[t].B, S.StoredFat); }
                        break;
                }
            }
            for (int r = 0; r < n; r++)
            {
                ref var i = ref inp[r];
                switch (Kind[r])
                {
                    case OrganKind.Heart: i.Amount = w.PumpWorkPrev; i.AmountRef = Ref(r, w.PumpWorkPrev); break;
                    case OrganKind.Lung: i.Amount = w.BreathWorkPrev; i.AmountRef = Ref(r, w.BreathWorkPrev); break;
                    case OrganKind.Gut:
                    {
                        int e = r * 3 + 2; long a = 0;
                        if (e < w.NP) a = w.PoolAmt[e * World.PS + S.Glucose] + w.PoolAmt[e * World.PS + S.AminoAcid] + w.PoolAmt[e * World.PS + S.FattyAcid];
                        i.Amount = a; i.AmountRef = Ref(r, a);
                        break;
                    }
                    case OrganKind.Fat: i.AmountRef = Ref(r, Mathf.Max(1, tFatDesign)); break;   // the design total of the most fat cells seen
                    case OrganKind.Skin: i.Amount = w.Signal(r * 3 + 1, Sig.Damage); i.AmountRef = Budget.BreachDamageLevel; break;
                    case OrganKind.Pancreas: { long a = w.Signal(r * 3, Sig.Insulin); i.Amount = a; i.AmountRef = Ref(r, a); break; }
                    case OrganKind.Muscle: { long a = r < w.WorkPrev.Length ? w.WorkPrev[r] : 0; i.Amount = a; i.AmountRef = Ref(r, a); break; }
                    case OrganKind.Lymph: i.Amount = i.Cells; i.AmountRef = Mathf.Max(1, DesignOf(r)); break;
                    case OrganKind.Placenta:
                        i.Amount = w.UmbilicalRateNow; i.AmountRef = Budget.UmbilicalRate1024; i.CordOpen = w.CordOpen;
                        i.Trophoblasts = Budget.TTrophoblast < w.CountByType.Length ? w.CountByType[Budget.TTrophoblast] : 0;
                        break;
                }
                MeanWear[r] = i.Cells > 0 ? i.WearSum / (float)i.Cells : 0f;
                Last[r] = i;
                Target[r] = Of(Kind[r], i);
            }
        }

        int[] design;
        /// <summary>Design residents of a region (TypeBudget.Place), set by the caller from the layout.</summary>
        public void SetDesign(WorldLayout layout) { design = new int[n]; for (int r = 0; r < n; r++) design[r] = layout.Regions[r].DesignCells; }
        int DesignOf(int r) => design != null ? design[r] : 0;

        /// <summary>Reference amount: the first non-zero value seen, then the highest seen (so 1 = the best this body has done).</summary>
        long Ref(int r, long v) { if (v > refAmt[r]) refAmt[r] = v; return refAmt[r]; }

        void BuildLiverKinds(Registry reg)
        {
            var rows = ActivityTable.For(reg);
            liverKind = new byte[rows.Length];
            foreach (var r in reg.Rules.All)
            {
                var rec = r.Recipe >= 0 && r.Recipe < reg.RecipeById.Length ? reg.RecipeById[r.Recipe] : null;
                bool urea = false; if (rec != null) foreach (var x in rec.OutSlot) if (x == S.Urea) urea = true;
                var p = rows[r.Id].P;
                liverKind[r.Id] = urea ? (byte)3 : p == Prim.Store ? (byte)1 : p == Prim.Mobilise ? (byte)2 : (byte)0;
            }
        }
    }
}
