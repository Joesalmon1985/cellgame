using Cell.Sim;
using Cell.Sim.Fixtures;
using Cell.Tests.Fixtures;

namespace Cell.Tests.Water
{
    // =====================================================================================================================
    // TEST FIXTURE for loop C (water, waste, blood-cell line). Agent C's real types (skin, fibroblast, kidney tubule, blood
    // stem cell, progenitor) on the adult compartment graph. The other loops are replaced by labelled test stand-ins:
    //   - WaterTestVessel (type 280): a passive vessel-lining stand-in (conductance only, no upkeep, no needs), so organ flow
    //     shares and capillary exchange work without agent A's vessel lining.
    //   - Red cell, platelet and phagocyte: if Cell.Sim does not (yet) define them, light placeholders using their Cell.Sim
    //     budgets are installed in this fixture's private registry (no rules; they ride blood and die by age).
    //   - Clamps (test boundaries, ledger entry Clamp): heart output (PumpClamp), arterial gases and fuels (PoolClamp on the
    //     Arterial pool), urea made by the organs of loop B (UreaSourceClamp), water and mineral intake (WaterIntakeClamp).
    // Everything measured here is FIXTURE evidence.
    // =====================================================================================================================

    public static class WaterTestTypes { public const int Vessel = 280; }

    [CellType(WaterTestTypes.Vessel)]
    public sealed class WaterTestVesselType : ICellType { public void Define(TypeDef t) { t.Name = "WaterTestVessel"; t.Roles = Role.VesselLining; } }

    [BudgetFile(130)]
    public static class WaterTestBudget
    {
        public static readonly TypeBudget Vessel = new TypeBudget { Id = WaterTestTypes.Vessel, Name = "WaterTestVessel", Family = "Test", BodyAA = 1000, BodyFA = 300 };
    }

    /// <summary>TEST-ONLY CLAMP: drives cardiac output as if the heart did its resting work (stands in for loop A's heart).</summary>
    public sealed class PumpClamp : ITestBoundary
    {
        public readonly int Work;
        public PumpClamp(int work) { Work = work; }
        public void Apply(World w) { w.PumpWork = Work; }
    }

    /// <summary>TEST-ONLY CLAMP: adds the urea that loop B's organs (gut, liver) make, into the Venous pool through the Clamp
    /// interface, spread exactly over the day.</summary>
    public sealed class UreaSourceClamp : ITestBoundary
    {
        public readonly long PerDay;
        public UreaSourceClamp(long perDay) { PerDay = perDay; }
        public void Apply(World w)
        {
            long k = w.Tick % Budget.TicksPerDay;
            long u = PerDay * (k + 1) / Budget.TicksPerDay - PerDay * k / Budget.TicksPerDay;
            if (u > 0) w.ExternalIn(Iface.Clamp, w.BloodPool(Budget.CVenous), S.Urea, u);
        }
    }

    /// <summary>TEST-ONLY CLAMP: water and mineral intake into the Venous pool (stands in for drinking, gut absorption and
    /// the metabolic water of the other organs), through the Clamp interface, spread over the day; stops in [StopFrom, StopUntil).</summary>
    public sealed class WaterIntakeClamp : ITestBoundary
    {
        public readonly long WaterPerDay, MineralPerDay; public int StopFrom = -1, StopUntil = -1;
        public WaterIntakeClamp(long waterPerDay, long mineralPerDay) { WaterPerDay = waterPerDay; MineralPerDay = mineralPerDay; }
        public void Apply(World w)
        {
            if (w.Tick >= StopFrom && w.Tick < StopUntil) return;
            long k = w.Tick % Budget.TicksPerDay;
            int pool = w.BloodPool(Budget.CVenous);
            long a = WaterPerDay * (k + 1) / Budget.TicksPerDay - WaterPerDay * k / Budget.TicksPerDay;
            long m = MineralPerDay * (k + 1) / Budget.TicksPerDay - MineralPerDay * k / Budget.TicksPerDay;
            if (a > 0) w.ExternalIn(Iface.Clamp, pool, S.Water, a);
            if (m > 0) w.ExternalIn(Iface.Clamp, pool, S.Mineral, m);
        }
    }

    public static class WaterFixture
    {
        static Registry reg;
        static readonly object gate = new object();

        /// <summary>Private registry: Cell.Sim plus the test assembly, with light placeholders installed for any of red cell,
        /// platelet and phagocyte that Cell.Sim does not define (their budgets come from Cell.Sim).</summary>
        public static Registry Reg
        {
            get
            {
                lock (gate)
                {
                    if (reg != null) return reg;
                    var r = new Registry(typeof(WaterFixture).Assembly);
                    foreach (int id in new[] { Budget.TRedCell, Budget.TPlatelet, Budget.TPhagocyte })
                        if (r.TypeById[id] == null || id == Budget.TPhagocyte) // R17: placeholder phagocyte so loop C's fixture is independent of loop D
                            r.TypeById[id] = new TypeDef { Id = id, Name = r.TypeBudgets[id].Name + "Placeholder", Roles = Role.Light, B = LightCopy(r.TypeBudgets[id]) };
                    return reg = r;
                }
            }
        }

        /// <summary>Placeholder numbers: the owner's budget (placement, body, lifespan, gas exchange) without water exchange or a
        /// water store, so the placeholder light cells do not hold body water (a real phagocyte does; see LOOP_C_WATER.md).</summary>
        static TypeBudget LightCopy(TypeBudget b) => new TypeBudget
        {
            Id = b.Id, Name = b.Name, Family = b.Family, Place = b.Place, BodyAA = b.BodyAA, BodyFA = b.BodyFA, LifespanTicks = b.LifespanTicks,
            VolO2 = b.VolO2, VolCO2 = b.VolCO2, ExRate = b.ExRate, Start = new[] { S.O2, 10, S.CO2, 10 },
        };

        /// <summary>Urea the rest of the body makes per day (designed total minus what the kidney tubules make themselves).</summary>
        public static long OtherUreaPerDay
        {
            get
            {
                var m = new BudgetModel(Registry.Default);
                long total = -m.BodyUse[S.Urea];
                long kidney = m.UseByComp.TryGetValue(Budget.CKidney, out var k) ? -k[S.Urea] : 0;
                return total - kidney;
            }
        }

        /// <summary>Water intake the clamp gives per day: urine + surface loss as designed, minus the metabolic water of the
        /// cells present in this fixture (approximated by the kidney's designed metabolic water).</summary>
        public static long WaterInPerDay
        {
            get
            {
                var m = new BudgetModel(Registry.Default);
                long kidneyWater = m.UseByComp.TryGetValue(Budget.CKidney, out var k) ? -k[S.Water] : 0;
                return Budget.DailyUrineWater + Budget.DailySurfaceWater - kidneyWater;
            }
        }

        /// <summary>Arterial O2 per volume unit held by the gas clamp (stands in for red-cell carriage from the lung).</summary>
        public const long ArterialO2PerVol = 74;

        public static World Build(ulong seed, bool clamps = true, long arterialO2PerVol = ArterialO2PerVol)
        {
            var r = Reg;
            var fb = new FixtureBuilder(r, Graph.Adult, seed, 6000);
            foreach (int id in new[] { Budget.TSkin, Budget.TFibroblast, Budget.TKidneyTubule, Budget.TBloodStem, Budget.TProgenitor,
                                       Budget.TRedCell, Budget.TPlatelet, Budget.TPhagocyte })
                fb.PlaceFromBudget(r.TypeById[id].B, id);
            fb.PlaceFromBudget(r.TypeBudgets[Budget.TVesselLining], WaterTestTypes.Vessel);
            var w = fb.Build();
            if (clamps) AddClamps(w, arterialO2PerVol);
            return w;
        }

        public static void AddClamps(World w, long arterialO2PerVol = ArterialO2PerVol)
        {
            int art = w.BloodPool(Budget.CArterial);
            long vol = w.PoolVol[art];
            w.TestBoundaries.Add(new PumpClamp(20));
            w.TestBoundaries.Add(new PoolClamp(art, S.O2, arterialO2PerVol * vol));
            w.TestBoundaries.Add(new PoolClamp(art, S.CO2, 10 * vol));
            w.TestBoundaries.Add(new PoolClamp(art, S.Glucose, 10 * vol));
            w.TestBoundaries.Add(new PoolClamp(art, S.AminoAcid, 6 * vol));
            w.TestBoundaries.Add(new PoolClamp(art, S.FattyAcid, 2 * vol));
            w.TestBoundaries.Add(new UreaSourceClamp(OtherUreaPerDay));
            w.TestBoundaries.Add(new WaterIntakeClamp(WaterInPerDay, Budget.DailyMineral));
        }

        public static T Boundary<T>(World w) where T : class
        {
            foreach (var b in w.TestBoundaries) if (b is T t) return t;
            return null;
        }
    }

    /// <summary>Measurements taken on the water fixture (same definitions as ACCEPTANCE.md).</summary>
    public static class WaterMeasure
    {
        public static long BodyWater(World w)
        {
            var st = new long[S.Count]; w.ComputeStocks(st); return st[S.Water];
        }
        /// <summary>Venous urea concentration, amount*1000/volume.</summary>
        public static long VenousUrea(World w) { int p = w.BloodPool(Budget.CVenous); return w.Amount(p, S.Urea) * 1000 / w.PoolVol[p]; }
        public static long UrineOut(World w, int s) => -w.Ledger.ExtOf(Iface.Urine, s);
        public static long SurfaceOut(World w, int s) => -w.Ledger.ExtOf(Iface.BodySurface, s);
        public static int Births(World w, int t) => w.Ledger.Births[t] + w.Ledger.BurstBirths[t];
    }
}
