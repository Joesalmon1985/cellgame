using System.Collections.Generic;

namespace Cell.Sim.Game
{
    /// <summary>K1: one pinch point of the laboratory (`cell-run lab`, docs/cellular/pinch_points.json). A stress built from an
    /// existing challenge kind, applied from a checkpoint of the healthy campaign (no challenges) at a fixed stage. Level is
    /// the varied scenario parameter: a magnitude (Challenge.Level) for a fixed duration, or, when UnitTicks &gt; 0, the
    /// duration in units of UnitTicks.</summary>
    public sealed class PinchDef
    {
        public string Id, Stage, Parameter;
        public ChallengeKind Kind;
        /// <summary>Checkpoint day of the healthy campaign the experiment branches from, and the absolute stress start.</summary>
        public int CkptDay, Start;
        /// <summary>Stress duration for magnitude levels; 0 for instantaneous insults (Infection, BloodLoss, KidneyLoss).</summary>
        public int Duration;
        /// <summary>When above 0 the level is a duration: End = Start + level * UnitTicks.</summary>
        public int UnitTicks;
        /// <summary>No stress at Healthy; Mild is expected to be survived; Severe expected fatal; Max the furthest tried.
        /// Tol: the search stops when survivor and casualty levels differ by no more.</summary>
        public int Healthy, Mild, Severe, Max, Tol;
        /// <summary>Observation after the stress ends, in ticks; or, when ObserveUntil &gt; 0, to that absolute tick.</summary>
        public int Observe, ObserveUntil;
        /// <summary>The indicator that moves first, and whether it falls (true) or rises under the stress.</summary>
        public Indicator Primary; public bool Falls;
        public Indicator[] Secondary = new Indicator[0];
        /// <summary>Excess probe: a few fixed levels above normal, no search (harmful or harmless accumulation).</summary>
        public bool Excess; public int[] ExcessLevels = new int[0];

        public bool HigherIsWorse => Excess || Severe > Healthy;

        /// <summary>The stress at this level (null at the healthy level). endOverride ends a lasting stress early (point of no return).</summary>
        public Challenge Make(int level, int endOverride = -1)
        {
            if (level == Healthy) return null;
            var c = new Challenge { Kind = Kind, Severity = 1, Start = Start, Warn = Start - ChallengeDirector.WarnTicks };
            if (UnitTicks > 0) c.End = Start + level * UnitTicks; else { c.Level = level; c.End = Start + (Duration > 0 ? Duration : 60); }
            if (endOverride > Start && endOverride < c.End) c.End = endOverride;
            return c;
        }

        public List<Challenge> Plan(int level, int endOverride = -1)
        {
            var l = new List<Challenge>(); var c = Make(level, endOverride); if (c != null) l.Add(c); return l;
        }

        public int StressEnd(int level) { var c = Make(level); return c == null ? Start : c.End; }
        public int RunEnd(int level) => ObserveUntil > 0 ? ObserveUntil : StressEnd(level) + Observe;
        public bool Instant => Duration == 0 && UnitTicks == 0;

        /// <summary>A game session on a copy of the checkpoint with this stress (laboratory and counterfactuals).</summary>
        public GameSession Branch(byte[] checkpoint, int level, int endOverride = -1, GameConfig cfg = null)
            => GameSession.Branch(cfg ?? new GameConfig { Challenges = false }, Checkpoint.Load(Registry.Default, checkpoint), Plan(level, endOverride));
    }

    /// <summary>The K1 pinch points. Stages: gestation (checkpoint day 10 or 22), birth (day 39), child (age 5, day 90) and
    /// young adult (age 20, day 240). One campaign year is 10 days (G1).</summary>
    public static class PinchPoints
    {
        const int D = Budget.TicksPerDay, H = 60;
        public const int ChildDay = 90, AdultDay = 240;
        static readonly int Birth = Budget.LifeBirthDay * D;

        public static readonly PinchDef[] All =
        {
            new PinchDef { Id = "maternal_o2", Stage = "gestation", Parameter = "maternal blood O2, permille of S08 (3 days from gestation day 12)", Kind = ChallengeKind.MaternalHypoxia,
                CkptDay = 10, Start = 12 * D + 8 * H, Duration = 3 * D, Healthy = 1000, Mild = 800, Severe = 300, Max = 1, Tol = 50, ObserveUntil = Birth + 3 * D,
                Primary = Indicator.ArtO2, Falls = true, Secondary = new[] { Indicator.DeathsOxygen, Indicator.Neurons, Indicator.HeartCells, Indicator.Live } },
            new PinchDef { Id = "maternal_fuel", Stage = "gestation", Parameter = "maternal blood glucose, amino and fatty acids, permille of S08 (14 days from gestation day 24)", Kind = ChallengeKind.MaternalShortage,
                CkptDay = 22, Start = 24 * D + 8 * H, Duration = 14 * D, Healthy = 1000, Mild = 700, Severe = 150, Max = 1, Tol = 50, ObserveUntil = Birth + 3 * D,
                Primary = Indicator.ArtGlucose, Falls = true, Secondary = new[] { Indicator.ArtAmino, Indicator.StoredFat, Indicator.DeathsNutrition, Indicator.DeathsEnergy, Indicator.Live } },
            new PinchDef { Id = "birth_air", Stage = "birth", Parameter = "air O2 percent for the first 24 hours after birth", Kind = ChallengeKind.LowOxygen,
                CkptDay = 39, Start = Birth, Duration = D, Healthy = 100, Mild = 85, Severe = 40, Max = 5, Tol = 5, Observe = 4 * D,
                Primary = Indicator.ArtO2, Falls = true, Secondary = new[] { Indicator.DeathsOxygen, Indicator.Neurons, Indicator.HeartCells } },
            new PinchDef { Id = "hunger_child", Stage = "child", Parameter = "days without food from age 5", Kind = ChallengeKind.Hunger,
                CkptDay = ChildDay, Start = (ChildDay + 1) * D, UnitTicks = D, Healthy = 0, Mild = 2, Severe = 10, Max = 24, Tol = 1, Observe = 8 * D,
                Primary = Indicator.FatFullPermille, Falls = true, Secondary = new[] { Indicator.ArtGlucose, Indicator.Glycogen, Indicator.DeathsNutrition, Indicator.DeathsEnergy } },
            new PinchDef { Id = "malnutrition_child", Stage = "child", Parameter = "food permille of the diet for 30 days from age 5", Kind = ChallengeKind.Malnutrition,
                CkptDay = ChildDay, Start = (ChildDay + 1) * D, Duration = 30 * D, Healthy = 1000, Mild = 700, Severe = 100, Max = 1, Tol = 50, Observe = 30 * D,
                Primary = Indicator.FatFullPermille, Falls = true, Secondary = new[] { Indicator.ArtGlucose, Indicator.ArtAmino, Indicator.DeathsNutrition } },
            new PinchDef { Id = "dehydration_child", Stage = "child", Parameter = "days without water from age 5", Kind = ChallengeKind.Dehydration,
                CkptDay = ChildDay, Start = (ChildDay + 1) * D, UnitTicks = D, Healthy = 0, Mild = 2, Severe = 12, Max = 40, Tol = 1, Observe = 6 * D,
                Primary = Indicator.BodyWater, Falls = true, Secondary = new[] { Indicator.DeathsHydration, Indicator.VenUrea, Indicator.Live } },
            new PinchDef { Id = "infection_child", Stage = "child", Parameter = "pathogen load into the skin at age 5", Kind = ChallengeKind.Infection,
                CkptDay = ChildDay, Start = (ChildDay + 1) * D + 10 * H, Healthy = 0, Mild = 30000, Severe = 300000, Max = 3000000, Tol = 10000, Observe = 6 * D,
                Primary = Indicator.Pathogen, Falls = false, Secondary = new[] { Indicator.Live, Indicator.InjuryPermille } },
            new PinchDef { Id = "hunger_adult", Stage = "young adult", Parameter = "days without food from age 20", Kind = ChallengeKind.Hunger,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D, UnitTicks = D, Healthy = 0, Mild = 2, Severe = 10, Max = 24, Tol = 1, Observe = 8 * D,
                Primary = Indicator.FatFullPermille, Falls = true, Secondary = new[] { Indicator.ArtGlucose, Indicator.Glycogen, Indicator.DeathsNutrition, Indicator.DeathsEnergy } },
            new PinchDef { Id = "dehydration_adult", Stage = "young adult", Parameter = "days without water from age 20", Kind = ChallengeKind.Dehydration,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D, UnitTicks = D, Healthy = 0, Mild = 2, Severe = 12, Max = 40, Tol = 1, Observe = 6 * D,
                Primary = Indicator.BodyWater, Falls = true, Secondary = new[] { Indicator.DeathsHydration, Indicator.VenUrea, Indicator.Live } },
            new PinchDef { Id = "low_air_adult", Stage = "young adult", Parameter = "air O2 percent for 24 hours at age 20", Kind = ChallengeKind.LowOxygen,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D + 8 * H, Duration = D, Healthy = 100, Mild = 75, Severe = 25, Max = 1, Tol = 5, Observe = 4 * D,
                Primary = Indicator.ArtO2, Falls = true, Secondary = new[] { Indicator.DeathsOxygen, Indicator.Neurons, Indicator.HeartCells } },
            new PinchDef { Id = "blood_loss_adult", Stage = "young adult", Parameter = "permille of all blood lost at once at age 20", Kind = ChallengeKind.BloodLoss,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D + 10 * H, Healthy = 0, Mild = 150, Severe = 700, Max = 1000, Tol = 25, Observe = 6 * D,
                Primary = Indicator.RedCells, Falls = true, Secondary = new[] { Indicator.ArtO2, Indicator.DeathsOxygen, Indicator.Live } },
            new PinchDef { Id = "infection_adult", Stage = "young adult", Parameter = "pathogen load into the skin at age 20", Kind = ChallengeKind.Infection,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D + 10 * H, Healthy = 0, Mild = 30000, Severe = 300000, Max = 3000000, Tol = 10000, Observe = 6 * D,
                Primary = Indicator.Pathogen, Falls = false, Secondary = new[] { Indicator.Live, Indicator.InjuryPermille } },
            new PinchDef { Id = "kidney_loss_adult", Stage = "young adult", Parameter = "kidney tubules removed at age 20 (of 3)", Kind = ChallengeKind.KidneyLoss,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D + 10 * H, Healthy = 0, Mild = 1, Severe = 3, Max = 3, Tol = 1, Observe = 15 * D,
                Primary = Indicator.VenUrea, Falls = false, Secondary = new[] { Indicator.KidneyCells, Indicator.DeathsWaste, Indicator.BodyWater } },
            new PinchDef { Id = "exertion_adult", Stage = "young adult", Parameter = "hours of hard muscle work (S07 Demand) at age 20", Kind = ChallengeKind.Exertion,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D + 8 * H, UnitTicks = H, Healthy = 0, Mild = 6, Severe = 72, Max = 480, Tol = 4, Observe = 4 * D,
                Primary = Indicator.ArtGlucose, Falls = true, Secondary = new[] { Indicator.HeartAtp, Indicator.PumpWork, Indicator.DeathsEnergy, Indicator.FatFullPermille } },
            // excess probes (no search): harmful effect or harmless accumulation
            new PinchDef { Id = "feast_adult", Stage = "young adult", Parameter = "food on offer, permille of the diet, 10 days at age 20", Kind = ChallengeKind.Feast,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D, Duration = 10 * D, Healthy = 1000, Excess = true, ExcessLevels = new[] { 2000, 3000, 5000 }, Observe = 5 * D,
                Primary = Indicator.ArtFatty, Falls = false, Secondary = new[] { Indicator.FatFullPermille, Indicator.ArtGlucose, Indicator.Live } },
            new PinchDef { Id = "flood_adult", Stage = "young adult", Parameter = "water, permille of the S01 water, 5 days at age 20", Kind = ChallengeKind.Flood,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D, Duration = 5 * D, Healthy = 1000, Excess = true, ExcessLevels = new[] { 3000, 10000 }, Observe = 5 * D,
                Primary = Indicator.BodyWater, Falls = false, Secondary = new[] { Indicator.DeathsHydration, Indicator.Live } },
            new PinchDef { Id = "rich_air_adult", Stage = "young adult", Parameter = "air O2 percent for 24 hours at age 20", Kind = ChallengeKind.LowOxygen,
                CkptDay = AdultDay, Start = (AdultDay + 1) * D + 8 * H, Duration = D, Healthy = 100, Excess = true, ExcessLevels = new[] { 200, 500 }, Observe = 3 * D,
                Primary = Indicator.ArtO2, Falls = false, Secondary = new[] { Indicator.DeathsOxygen, Indicator.Live } },
            new PinchDef { Id = "maternal_rich", Stage = "gestation", Parameter = "maternal blood glucose, amino and fatty acids, permille of S08 (14 days from gestation day 24)", Kind = ChallengeKind.MaternalShortage,
                CkptDay = 22, Start = 24 * D + 8 * H, Duration = 14 * D, Healthy = 1000, Excess = true, ExcessLevels = new[] { 2000, 4000 }, ObserveUntil = Birth + 3 * D,
                Primary = Indicator.ArtGlucose, Falls = false, Secondary = new[] { Indicator.ArtAmino, Indicator.Live, Indicator.DeathsStress } },
        };

        public static PinchDef Find(string id)
        {
            foreach (var p in All) if (p.Id == id) return p;
            return null;
        }

        /// <summary>Checkpoint days the laboratory grows once per seed.</summary>
        public static int[] CheckpointDays()
        {
            var s = new SortedSet<int>(); foreach (var p in All) s.Add(p.CkptDay);
            return new List<int>(s).ToArray();
        }
    }
}
