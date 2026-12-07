using System;
using System.Collections.Generic;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Sim.Physiology;
using Cell.Tests.Fixtures;
using Cell.Tests.Water;

namespace Cell.Tests.Defense
{
    // =====================================================================================================================
    // TEST FIXTURE for loop D (bleeding and clotting, infection). Agent D's real types (platelet, phagocyte, lymphocyte) and
    // agent C's real types (skin, fibroblast, kidney tubule, blood stem cell, progenitor: the blood line that replaces platelets,
    // phagocytes and red cells) on the adult compartment graph. Everything else is replaced by C's labelled test stand-ins
    // (WaterFixture, read-only reuse):
    //   - red cell: agent A's real type (merged); it loads O2 from the clamped arterial plasma and unloads it into organ tissue (A11);
    //     a light placeholder is installed only if Cell.Sim has no RedCell type;
    //   - vessel lining: WaterTestVessel (type 280);
    //   - clamps: PumpClamp (heart), PoolClamp on arterial O2/CO2/glucose/amino/fatty acids (lungs, gut), UreaSourceClamp,
    //     WaterIntakeClamp (WaterFixture.AddClamps); and a PoolClamp on Lymph tissue O2 (D5).
    // Everything measured here is FIXTURE evidence.
    // =====================================================================================================================
    public static class DefenseFixture
    {
        static Registry reg;
        static readonly object gate = new object();

        /// <summary>Private registry: Cell.Sim plus the test assembly (for WaterTestVessel), with a light red-cell placeholder while Cell.Sim
        /// has no RedCell type. Not WaterFixture.Reg: that one replaces the phagocyte by a placeholder (R17).</summary>
        public static Registry Reg
        {
            get
            {
                lock (gate)
                {
                    if (reg != null) return reg;
                    var r = new Registry(typeof(DefenseFixture).Assembly);
                    int id = Budget.TRedCell;
                    if (r.TypeById[id] == null)
                    {
                        var b = r.TypeBudgets[id];
                        r.TypeById[id] = new TypeDef { Id = id, Name = b.Name + "Placeholder", Roles = Role.Light, B = new TypeBudget
                        {
                            Id = b.Id, Name = b.Name, Family = b.Family, Place = b.Place, BodyAA = b.BodyAA, BodyFA = b.BodyFA, LifespanTicks = b.LifespanTicks,
                            VolO2 = b.VolO2, VolCO2 = b.VolCO2, ExRate = b.ExRate, Start = new[] { S.O2, 10, S.CO2, 10 },
                        } };
                    }
                    return reg = r;
                }
            }
        }

        /// <summary>Lymph tissue O2 held by a clamp (D5): with no lung in this fixture, red cells deliver too little O2 to the Lymph
        /// (295 per tick measured against about 400 needed). Loop A's organ tissue sits at 25-40 per volume.</summary>
        public const long LymphTissueO2PerVol = 25;

        public static World Build(ulong seed, bool clamps = true)
        {
            var r = Reg;
            var fb = new FixtureBuilder(r, Graph.Adult, seed, 8000);
            foreach (int id in new[] { Budget.TSkin, Budget.TFibroblast, Budget.TKidneyTubule, Budget.TBloodStem, Budget.TProgenitor,
                                       Budget.TRedCell, Budget.TPlatelet, Budget.TPhagocyte, Budget.TLymphocyte })
                fb.PlaceFromBudget(r.TypeById[id].B, id);
            fb.PlaceFromBudget(r.TypeBudgets[Budget.TVesselLining], WaterTestTypes.Vessel);
            var w = fb.Build();
            if (clamps)
            {
                WaterFixture.AddClamps(w);
                int lt = w.TissuePool(Budget.CLymph);
                w.TestBoundaries.Add(new PoolClamp(lt, S.O2, LymphTissueO2PerVol * w.PoolVol[lt]));
            }
            return w;
        }

        /// <summary>The scenario's events without its meals and drinks: this fixture has no gut, and WaterIntakeClamp and the arterial
        /// clamps stand in for eating and drinking (food left in the lumen would only pile up there).</summary>
        public static ScenarioBuilder Scenario(IScenario s)
        {
            var b = new ScenarioBuilder(); s.Define(b);
            b.Events.RemoveAll(e => e.Kind == EvKind.Meal || e.Kind == EvKind.Water);
            return b;
        }

        /// <summary>Removal every tick from start on (a type the marrow keeps making is removed as it appears; decision D4).</summary>
        public static void RemoveFrom(ScenarioBuilder b, int start, int type) { var e = b.Removal(start, type); e.Period = 1; }
        public static void RemoveOnce(ScenarioBuilder b, int start, int type) => b.Removal(start, type);
    }

    /// <summary>One run of the defence fixture with per-tick records.</summary>
    public sealed class DefenseRun
    {
        public readonly Simulation Sim;
        public World W => Sim.W;
        public readonly int Red0, Platelet0, Phagocyte0, Lymphocyte0;
        public readonly long Water0;
        /// <summary>Per tick: glucose and water leaving through BodySurface this tick (glucose leaves only with blood), Skin capillary Damage,
        /// total pathogen load, Lymph load, counts, phagocytes in the Skin tissue pool.</summary>
        public readonly List<long> SurfaceGlucose = new List<long>(), SurfaceWater = new List<long>(), BreachDamage = new List<long>(),
            Load = new List<long>(), LymphLoad = new List<long>(), Red = new List<long>(), Platelets = new List<long>(), Phagocytes = new List<long>(),
            Lymphocytes = new List<long>(), PhagocytesInSkin = new List<long>(), BodyWater = new List<long>();

        public DefenseRun(ulong seed, ScenarioBuilder sc, int days)
        {
            var w = DefenseFixture.Build(seed);
            Red0 = w.CountByType[Budget.TRedCell]; Platelet0 = w.CountByType[Budget.TPlatelet]; Phagocyte0 = w.CountByType[Budget.TPhagocyte]; Lymphocyte0 = w.CountByType[Budget.TLymphocyte];
            Water0 = WaterMeasure.BodyWater(w);
            Sim = new Simulation(w, sc);
            int skinB = w.BloodPool(Budget.CSkin), skinT = w.TissuePool(Budget.CSkin), lymphT = w.TissuePool(Budget.CLymph);
            long glu = 0, wat = 0;
            Sim.OnTick = s =>
            {
                var x = s.W;
                long g = WaterMeasure.SurfaceOut(x, S.Glucose), wa = WaterMeasure.SurfaceOut(x, S.Water);
                SurfaceGlucose.Add(g - glu); SurfaceWater.Add(wa - wat); glu = g; wat = wa;
                BreachDamage.Add(x.Signal(skinB, Sig.Damage)); Load.Add(DefensePathogen.TotalLoad(x)); LymphLoad.Add(x.Pathogen[lymphT]);
                Red.Add(x.CountByType[Budget.TRedCell]); Platelets.Add(x.CountByType[Budget.TPlatelet]); Phagocytes.Add(x.CountByType[Budget.TPhagocyte]);
                Lymphocytes.Add(x.CountByType[Budget.TLymphocyte]);
                int n = 0; for (int i = 0; i < x.High; i++) if (x.CAlive[i] != 0 && x.CPool[i] == skinT && x.CType[i] == Budget.TPhagocyte) n++;
                PhagocytesInSkin.Add(n);
                BodyWater.Add(WaterMeasure.BodyWater(x));
            };
            Sim.RunDays(days);
        }

        /// <summary>Last tick (1-based tick number) in [from, end) at which v was above zero; 0 if none.</summary>
        public static int LastPositive(List<long> v, int from) { int last = 0; for (int k = from; k < v.Count; k++) if (v[k] > 0) last = k + 1; return last; }
        /// <summary>First tick number in [from, end) at which v is zero and stays zero to the end; -1 if never.</summary>
        public static int ZeroFromThenOn(List<long> v, int from)
        {
            int last = LastPositive(v, from);
            return last >= v.Count ? -1 : Math.Max(last + 1, from + 1);
        }
        public static long Max(List<long> v, int from, int to = int.MaxValue) { long m = long.MinValue; for (int k = from; k < v.Count && k < to; k++) if (v[k] > m) m = v[k]; return m; }
        public static long Min(List<long> v, int from, int to = int.MaxValue) { long m = long.MaxValue; for (int k = from; k < v.Count && k < to; k++) if (v[k] < m) m = v[k]; return m; }
        public static long Sum(List<long> v, int from, int to) { long n = 0; for (int k = from; k < to && k < v.Count; k++) n += v[k]; return n; }
    }
}
