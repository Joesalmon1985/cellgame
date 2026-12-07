using System;
using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Fixtures;

namespace Cell.Tests.Fuel
{
    /// <summary>TEST FIXTURE stand-in for agent A's vessel lining (type 260, tests only): counted as vessel lining so the fuel
    /// organs get blood flow and capillary exchange; burns fatty acid first, then glucose (the real vessel lining mix is 60/40); never divides.</summary>
    [CellType(FuelTestBudget.TVesselStandIn)]
    public sealed class FuelVesselStandIn : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "FuelVesselStandIn"; t.Roles = Role.VesselLining;
            t.Rule(Sim.Rules.FuelRules.FatBurnFat).Rule(Sim.Rules.CoreRules.MetaboliseGlucose).Rule(Sim.Rules.CoreRules.AbsorbFatty).Rule(Sim.Rules.CoreRules.AbsorbGlucose)
             .Rule(Sim.Rules.CoreRules.AbsorbAmino).Rule(Sim.Rules.CoreRules.MaintainBodyAA).Rule(Sim.Rules.CoreRules.MaintainBodyFA);
        }
    }

    [BudgetFile(120)]
    public static class FuelTestBudget
    {
        public const int TVesselStandIn = 260;
        public static readonly TypeBudget VesselStandIn = new TypeBudget
        {
            Id = TVesselStandIn, Name = "FuelVesselStandIn", Family = "TestStandIn",
            Upkeep = 10, ActionAtp = 1, BodyAA = 1000, BodyFA = 300, MixGlucose = 1000, TurnoverAAPerDay = 20,
            VolO2 = 30, VolCO2 = 20, VolWater = 50, VolUrea = 20, VolLactate = 20,
            O2Crit = 10, WaterCrit = 175000, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 300, S.Glucose, 20, S.O2, 120, S.Water, 250000, S.AminoAcid, 20 },
        };
    }

    /// <summary>TEST-ONLY CLAMP for agent A's heart: holds cardiac output by setting the pump work every tick (no matter moved).</summary>
    public sealed class CardiacOutputClamp : ITestBoundary
    {
        public readonly int Work;
        public CardiacOutputClamp(int work) { Work = work; }
        public void Apply(World w) { w.PumpWork = Work; }
    }

    /// <summary>TEST-ONLY CLAMP for the organs of the other loops (brain, heart, lung, kidney, skin, marrow, lymph, blood cells):
    /// draws their designed daily glucose, amino-acid and fatty-acid use (BudgetModel numbers of every non-fuel type except
    /// vessel lining) from the Venous pool through the Clamp interface, spread evenly over the day. Assumption stated for
    /// agent A and the integration: when Venous glucose is below GlucoseSwitchPermille of its standard concentration, those
    /// organs take the energy-equivalent fatty acid instead of glucose (a stand-in for ketone use by the brain in fasting;
    /// the frozen chemistry has no ketones).</summary>
    public sealed class OtherOrgansFuelClamp : ITestBoundary
    {
        public const int GlucoseSwitchPermille = 500;
        public readonly long GlucosePerDay, AminoPerDay, FattyPerDay;
        public long DrawnGlucose, DrawnAmino, DrawnFatty, SwitchedTicks;

        public OtherOrgansFuelClamp(Registry reg)
        {
            foreach (var tb in BudgetModel.AdultTypes(reg))
            {
                if (FuelFixture.IsFuelType(tb.Id) || tb.Id == Budget.TVesselLining) continue;
                long atpDay = (long)(tb.Upkeep + tb.ActionAtp) * tb.Count * Budget.TicksPerDay;
                GlucosePerDay += atpDay * tb.MixGlucose / 1000 / Budget.AtpPerGlucose;
                FattyPerDay += atpDay * tb.MixFat / 1000 / Budget.AtpPerFattyAcid;
                AminoPerDay += 2 * (atpDay * tb.MixAmino / 1000 / Budget.AtpPerAminoPair);
            }
        }

        static long Share(long perDay, int tick) => (tick % Budget.TicksPerDay + 1) * perDay / Budget.TicksPerDay - (tick % Budget.TicksPerDay) * perDay / Budget.TicksPerDay;

        public void Apply(World w)
        {
            int v = w.BloodPool(Budget.CVenous);
            long glu = Share(GlucosePerDay, w.Tick), fa = Share(FattyPerDay, w.Tick), aa = Share(AminoPerDay, w.Tick);
            long conc = w.Amount(v, S.Glucose) * 1000 / w.PoolVol[v];
            if (conc * 1000 < 10000L * GlucoseSwitchPermille) { fa += glu * Budget.AtpPerGlucose / Budget.AtpPerFattyAcid; glu = 0; SwitchedTicks++; }
            if (AminoFromOwnProtein(w, v)) { aa = 0; AminoSkippedTicks++; }
            DrawnGlucose += w.ExternalOut(Iface.Clamp, v, S.Glucose, glu);
            DrawnFatty += w.ExternalOut(Iface.Clamp, v, S.FattyAcid, fa);
            DrawnAmino += w.ExternalOut(Iface.Clamp, v, S.AminoAcid, aa);
        }

        /// <summary>B16: below AminoSwitchPermille of standard Venous amino acid (6 per volume), the other organs meet their
        /// amino-acid use from their own protein (fasting proteolysis; the fixture has no protein store for them), so the clamp
        /// draws none.</summary>
        public const int AminoSwitchPermille = 500;
        public long AminoSkippedTicks;
        public static bool AminoFromOwnProtein(World w, int venous) => w.Amount(venous, S.AminoAcid) * 1000 / w.PoolVol[venous] * 1000 < 6000L * AminoSwitchPermille;
    }

    /// <summary>TEST-ONLY CLAMP, brain-like variant of OtherOrgansFuelClamp (B15). Draws the same designed daily glucose,
    /// amino-acid and fatty-acid use of the other organs from Venous blood, split in two:
    /// - brain (neuron and glia designed glucose): met first from the Venous lactate above its standard 1 per volume
    ///   (2 lactate per glucose: the ketone stand-in, used in proportion to supply as a fasting brain uses ketones), the rest
    ///   as glucose. It never switches to fatty acid.
    /// - every other non-fuel organ: as OtherOrgansFuelClamp, glucose, switching to the ATP-equivalent fatty acid below 50 %
    ///   Venous glucose (heart, kidney and skeletal-type tissues burn fat in fasting).</summary>
    public sealed class BrainLikeFuelClamp : ITestBoundary
    {
        public readonly long BrainGlucosePerDay, GlucosePerDay, AminoPerDay, FattyPerDay;
        public long DrawnGlucose, DrawnAmino, DrawnFatty, DrawnLactate, BrainGlucose, LactateTicks, SwitchedTicks;

        public BrainLikeFuelClamp(Registry reg)
        {
            foreach (var tb in BudgetModel.AdultTypes(reg))
            {
                if (FuelFixture.IsFuelType(tb.Id) || tb.Id == Budget.TVesselLining) continue;
                long atpDay = (long)(tb.Upkeep + tb.ActionAtp) * tb.Count * Budget.TicksPerDay;
                long g = atpDay * tb.MixGlucose / 1000 / Budget.AtpPerGlucose;
                if (tb.Id == Budget.TNeuron || tb.Id == Budget.TGlia) BrainGlucosePerDay += g; else GlucosePerDay += g;
                FattyPerDay += atpDay * tb.MixFat / 1000 / Budget.AtpPerFattyAcid;
                AminoPerDay += 2 * (atpDay * tb.MixAmino / 1000 / Budget.AtpPerAminoPair);
            }
        }

        static long Share(long perDay, int tick) => (tick % Budget.TicksPerDay + 1) * perDay / Budget.TicksPerDay - (tick % Budget.TicksPerDay) * perDay / Budget.TicksPerDay;

        public void Apply(World w)
        {
            int v = w.BloodPool(Budget.CVenous);
            long brain = Share(BrainGlucosePerDay, w.Tick), glu = Share(GlucosePerDay, w.Tick), fa = Share(FattyPerDay, w.Tick), aa = Share(AminoPerDay, w.Tick);
            long conc = w.Amount(v, S.Glucose) * 1000 / w.PoolVol[v];
            if (conc * 1000 < 10000L * OtherOrgansFuelClamp.GlucoseSwitchPermille) { fa += glu * Budget.AtpPerGlucose / Budget.AtpPerFattyAcid; glu = 0; SwitchedTicks++; }
            long spare = w.Amount(v, S.Lactate) - w.PoolVol[v];   // above the standard 1 per volume
            long lac = Math.Min(Math.Max(0, spare), 2 * brain);
            if (lac > 0) { lac = w.ExternalOut(Iface.Clamp, v, S.Lactate, lac); DrawnLactate += lac; LactateTicks++; }
            long bg = w.ExternalOut(Iface.Clamp, v, S.Glucose, brain - lac / 2);
            BrainGlucose += bg; DrawnGlucose += bg;
            if (OtherOrgansFuelClamp.AminoFromOwnProtein(w, v)) aa = 0;
            DrawnGlucose += w.ExternalOut(Iface.Clamp, v, S.Glucose, glu);
            DrawnFatty += w.ExternalOut(Iface.Clamp, v, S.FattyAcid, fa);
            DrawnAmino += w.ExternalOut(Iface.Clamp, v, S.AminoAcid, aa);
        }
    }

    /// <summary>Partial fixture for the fuel loop (agent B): the adult compartment graph with only the fuel types placed by
    /// their budget (fat cell, gut lining, skeletal muscle in Muscle and Lung, liver cell, beta cell) plus the vessel stand-in
    /// in the six organs they live in. The other loops are replaced by labelled clamps: cardiac output (heart), Arterial O2,
    /// CO2, water, urea and mineral (lung, red cells, kidney, skin), and the other organs' fuel draw. Tests only.</summary>
    public static class FuelFixture
    {
        static Registry reg;
        public static Registry Reg => reg ??= new Registry(typeof(FuelFixture).Assembly);

        public static readonly int[] FuelTypes = { Budget.TFatCell, Budget.TGutLining, Budget.TSkeletalMuscle, Budget.TLiverCell, Budget.TBetaCell };
        public static readonly int[] FuelComps = { Budget.CGut, Budget.CLiver, Budget.CMuscle, Budget.CFat, Budget.CPancreas };
        public static bool IsFuelType(int id) => Array.IndexOf(FuelTypes, id) >= 0;

        /// <summary>Arterial O2 held at this concentration per volume unit (red cells and lungs are not in this fixture).</summary>
        public const long ArterialO2PerVol = 45, ArterialCO2PerVol = 10;   // O2 as loop A arterial plasma (LOOP_A_GAS.md); CO2 10 as before A (B17)
        /// <summary>Since A11 plasma barely delivers O2 to tissue (red cells do). This fixture has no red cells, so
        /// TissueO2Clamp holds O2 in the tissue pool of each organ with fuel cells at this level (loop A tissue sits at 25-40).</summary>
        public const long TissueO2PerVol = 40;
        public const int RestPumpWork = 2 * Budget.HeartWorkRest;   // loop A: 2 heart cells at rest work 15 each (after A merged)

        public sealed class Clamps
        {
            public OtherOrgansFuelClamp Other;
            public BrainLikeFuelClamp Brain;
        }

        public static World Build(ulong seed, out Clamps clamps, bool otherOrgans = true, bool brainLike = false)
        {
            var fb = new FixtureBuilder(Reg, Graph.Adult, seed, 1024);
            // initial condition of this fixture: every blood and tissue pool starts at the clamped arterial O2 concentration
            for (int p = 0; p < fb.W.NP; p++) if (p % 3 != 2 && fb.W.PoolVol[p] > 0) fb.SetPool(p, S.O2, ArterialO2PerVol * fb.W.PoolVol[p]);
            foreach (int t in FuelTypes) fb.PlaceFromBudget(Reg.TypeBudgets[t], t);
            var vessels = Reg.TypeBudgets[Budget.TVesselLining];
            for (int k = 0; k + 1 < vessels.Place.Length; k += 2)
            {
                int c = vessels.Place[k];
                if (Array.IndexOf(FuelComps, c) >= 0 || c == Budget.CLung) fb.SpawnMany(FuelTestBudget.TVesselStandIn, c, vessels.Place[k + 1]);
            }
            var w = fb.Build();
            int a = w.BloodPool(Budget.CArterial);
            long vol = w.PoolVol[a];
            w.TestBoundaries.Add(new CardiacOutputClamp(RestPumpWork));
            w.TestBoundaries.Add(new PoolClamp(a, S.O2, ArterialO2PerVol * vol));
            foreach (int c in new[] { Budget.CGut, Budget.CLiver, Budget.CMuscle, Budget.CFat, Budget.CPancreas, Budget.CLung })
            {
                int pt = w.TissuePool(c);
                w.TestBoundaries.Add(new PoolClamp(pt, S.O2, TissueO2PerVol * w.PoolVol[pt]));   // TissueO2Clamp (A11)
            }
            w.TestBoundaries.Add(new PoolClamp(a, S.CO2, ArterialCO2PerVol * vol));
            w.TestBoundaries.Add(new PoolClamp(a, S.Water, 5000 * vol));
            w.TestBoundaries.Add(new PoolClamp(a, S.Urea, 1 * vol));
            w.TestBoundaries.Add(new PoolClamp(a, S.Mineral, 5 * vol));
            clamps = new Clamps();
            if (otherOrgans && brainLike) { clamps.Brain = new BrainLikeFuelClamp(Reg); w.TestBoundaries.Add(clamps.Brain); }
            else if (otherOrgans) { clamps.Other = new OtherOrgansFuelClamp(Reg); w.TestBoundaries.Add(clamps.Other); }
            return w;
        }

        // ---- measurements ----
        public static long ArterialGlucoseConc(World w) { int a = w.BloodPool(Budget.CArterial); return w.Amount(a, S.Glucose) * 1000 / w.PoolVol[a]; }

        /// <summary>Total of a cell slot over live cells of a type (type -1 = all fuel types).</summary>
        public static long CellTotal(World w, int slot, int type = -1)
        {
            long n = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (!w.IsAlive(i)) continue;
                int t = w.CType[i];
                if (type >= 0 ? t != type : !IsFuelType(t)) continue;
                n += w.CellSlot(i, slot);
            }
            return n;
        }

        public static long Glycogen(World w) => CellTotal(w, S.Glycogen, Budget.TLiverCell) + CellTotal(w, S.Glycogen, Budget.TSkeletalMuscle);
        public static long StoredFat(World w) => CellTotal(w, S.StoredFat, Budget.TFatCell);
        public static int InsulinMax(World w) { int m = 0; for (int p = 0; p < w.NP; p++) m = Math.Max(m, w.Signal(p, Sig.Insulin)); return m; }
        public static int NeedDeaths(World w)
        {
            int n = 0;
            foreach (var c in new[] { Cause.Energy, Cause.Oxygen, Cause.Nutrition, Cause.Hydration, Cause.Waste, Cause.Integrity }) n += w.Ledger.DeathsBy(c);
            return n;
        }
    }
}
