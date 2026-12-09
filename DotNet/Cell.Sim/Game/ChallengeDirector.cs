using System;
using System.Collections.Generic;
using Cell.Sim.Scenarios;

namespace Cell.Sim.Game
{
    /// <summary>Challenge kinds. 0-7 are the G4 kinds; 8-12 (K1, GAMEPLAY.md) use the same scenario events with other
    /// parameters: the mother's blood during gestation (S08's MaternalLevel, O2 or fuels scaled), more food or water than the
    /// diet (LifePlan permille above 1000) and the removal of kidney tubules (the Removal event).</summary>
    public enum ChallengeKind : byte
    {
        Hunger = 0, Malnutrition = 1, Dehydration = 2, LowOxygen = 3, Infection = 4, Injury = 5, BloodLoss = 6, Exertion = 7,
        MaternalHypoxia = 8, MaternalShortage = 9, Feast = 10, Flood = 11, KidneyLoss = 12,
    }

    /// <summary>One scheduled environmental challenge (G4). Ticks are absolute. Severity is 1 to 3. Level, when above 0,
    /// sets the magnitude directly (laboratory and gameplay schedule): food permille (Malnutrition, Feast), water permille
    /// (Flood), air O2 percent (LowOxygen), pathogen load (Infection), blood permille (Injury, BloodLoss), maternal O2 or fuel
    /// permille (MaternalHypoxia, MaternalShortage), tubules removed (KidneyLoss), muscle Demand level (Exertion). Durations
    /// always come from Start and End.</summary>
    public sealed class Challenge
    {
        public ChallengeKind Kind; public int Severity, Start, End, Warn, Level;
        public string Name => ChallengeDirector.Names[(int)Kind];
        public string Describe()
        {
            int days = (End - Start) / Budget.TicksPerDay;
            switch (Kind)
            {
                case ChallengeKind.Hunger: return $"famine: no food for {days} days";
                case ChallengeKind.Malnutrition: return $"poor harvest: {ChallengeDirector.FoodPermilleOf(this) / 10} % of the usual food for {days} days";
                case ChallengeKind.Dehydration: return $"drought: no water for {days} days";
                case ChallengeKind.LowOxygen: return $"thin air: oxygen at {ChallengeDirector.AirPercentOf(this)} % for {(End - Start) / 60} hours";
                case ChallengeKind.Infection: return $"infection: {ChallengeDirector.InfectionLoadOf(this) / 1000}k pathogens enter the skin";
                case ChallengeKind.Injury: return $"injury: a wound kills {5 * Severity} skin cells and spills {ChallengeDirector.BloodPermilleOf(this) / 10} % of the blood";
                case ChallengeKind.BloodLoss: return $"haemorrhage: {ChallengeDirector.BloodPermilleOf(this) / 10} % of the blood is lost";
                case ChallengeKind.MaternalHypoxia: return $"the mother's blood carries {ChallengeDirector.MaternalPermilleOf(this) / 10} % of its oxygen for {(End - Start) / 60} hours";
                case ChallengeKind.MaternalShortage: return $"the mother's blood carries {ChallengeDirector.MaternalPermilleOf(this) / 10} % of its sugar, fat and protein for {days} days";
                case ChallengeKind.Feast: return $"feast: {ChallengeDirector.FoodPermilleOf(this) / 10} % of the usual food on offer for {days} days";
                case ChallengeKind.Flood: return $"flood: {ChallengeDirector.WaterPermilleOf(this) / 10} % of the usual water for {days} days";
                case ChallengeKind.KidneyLoss: return $"kidney wound: {ChallengeDirector.KidneyCellsOf(this)} kidney creatures are lost";
                default: return $"exertion: hard muscle work for {(End - Start) / 60} hours";
            }
        }
    }

    /// <summary>G4: the seeded challenge director. The whole schedule is a pure function of the seed (and mode), drawn from the
    /// existing scenario mechanics only: missing meals or drinks (S02, S03, LC19 diet), air O2 (S04), a pathogen load (S06), a
    /// wound (S05), and the muscle Demand signal (S07). Nothing lowers a cell statistic. Gaps between challenges shrink and
    /// overlaps start in the later stages of life; every challenge is announced one simulated day ahead.</summary>
    public static class ChallengeDirector
    {
        public static readonly string[] Names = { "Famine", "Poor harvest", "Drought", "Thin air", "Infection", "Injury", "Haemorrhage", "Exertion",
            "Mother short of breath", "Mother underfed", "Feast", "Flood", "Kidney wound" };
        public const int WarnTicks = Budget.TicksPerDay;
        public const ulong SeedOffset = 0xC4A11E;
        /// <summary>Planning horizon in simulated days after birth (120 campaign years).</summary>
        public const int HorizonDays = 1200;

        public static int MalnutritionPermille(int sev) => sev == 1 ? 500 : sev == 2 ? 400 : 350;
        public static int AirPercent(int sev) => sev == 1 ? 75 : sev == 2 ? 65 : 55;
        public static long InfectionLoad(int sev) => sev == 1 ? 50000 : sev == 2 ? 70000 : 100000;   // probes (MVP.md): 100k kills at age 50 but not at 20; 150k kills at any age
        public static int InjuryBlood(int sev) => 50 * sev;
        public static int BleedBlood(int sev) => 150 + 50 * sev;
        /// <summary>K1: the mother's blood O2 (MaternalHypoxia) or fuels (MaternalShortage), permille of S08's.</summary>
        public static int MaternalPermille(int sev) => sev == 1 ? 700 : sev == 2 ? 500 : 350;

        // magnitudes of one challenge: Level when set, else from the severity
        public static int FoodPermilleOf(Challenge c) => c.Kind == ChallengeKind.Hunger ? 0 : c.Level > 0 ? c.Level : c.Kind == ChallengeKind.Feast ? 1500 : MalnutritionPermille(c.Severity);
        public static int WaterPermilleOf(Challenge c) => c.Kind == ChallengeKind.Dehydration ? 0 : c.Level > 0 ? c.Level : 2000;
        public static int AirPercentOf(Challenge c) => c.Level > 0 ? c.Level : AirPercent(c.Severity);
        public static long InfectionLoadOf(Challenge c) => c.Level > 0 ? c.Level : InfectionLoad(c.Severity);
        public static int BloodPermilleOf(Challenge c) => c.Level > 0 ? c.Level : c.Kind == ChallengeKind.Injury ? InjuryBlood(c.Severity) : BleedBlood(c.Severity);
        public static int MaternalPermilleOf(Challenge c) => c.Level > 0 ? c.Level : MaternalPermille(c.Severity);
        public static int KidneyCellsOf(Challenge c) => c.Level > 0 ? c.Level : c.Severity;
        public static int ExertionLevelOf(Challenge c) => c.Level > 0 ? c.Level : S07Exertion.Level;

        /// <summary>The challenge plan of a game: the schedule chosen in the config (Classic G4 or the K1 Gameplay schedule).</summary>
        public static List<Challenge> Plan(GameConfig cfg)
        {
            if (cfg.Schedule == ChallengeSchedule.Gameplay && cfg.Challenges && cfg.Mode != GameMode.Observer) return GameplaySchedule.Plan(cfg.Seed);
            return ClassicPlan(cfg);
        }

        /// <summary>The G4 challenge plan. Empty when challenges are off or in Observer mode.</summary>
        public static List<Challenge> ClassicPlan(GameConfig cfg)
        {
            var list = new List<Challenge>();
            if (!cfg.Challenges || cfg.Mode == GameMode.Observer) return list;
            var rng = Rng.Create(cfg.Seed + SeedOffset);
            // first challenge at 3 years
            AddRandom(list, ref rng, Budget.LifeBirthDay + 3 * GameTime.YearDays);
            list.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : ((int)a.Kind).CompareTo((int)b.Kind));
            return list;
        }

        /// <summary>G4's random challenges from the given day to the horizon: the gap (years) and overlap chance by stage.</summary>
        internal static void AddRandom(List<Challenge> list, ref Rng rng, int day)
        {
            int birthDay = Budget.LifeBirthDay, y = GameTime.YearDays;
            while (day < birthDay + HorizonDays)
            {
                int age = (day - birthDay) / y;
                int gapMin, gapMax, sevMax, overlapPct;
                if (age < 18) { gapMin = 5; gapMax = 8; sevMax = 1; overlapPct = 0; }
                else if (age < 45) { gapMin = 3; gapMax = 6; sevMax = 2; overlapPct = 10; }
                else if (age < 65) { gapMin = 2; gapMax = 4; sevMax = 2; overlapPct = 35; }
                else { gapMin = 2; gapMax = 3; sevMax = 3; overlapPct = 45; }
                var c = Make(ref rng, day, age, sevMax);
                list.Add(c);
                if (rng.NextInt(100) < overlapPct)
                {
                    // a second challenge starts while the first is still running (competing demands)
                    int d2 = day + rng.NextInt(Math.Max(1, (c.End - c.Start) / Budget.TicksPerDay + 1));
                    list.Add(Make(ref rng, d2, age, sevMax));
                }
                day += y * (gapMin + rng.NextInt(gapMax - gapMin + 1));
            }
        }

        static Challenge Make(ref Rng rng, int day, int age, int sevMax)
        {
            // weights: early life sees hunger, drought and infection; injuries and haemorrhage join in adulthood
            int[] w = age < 18 ? new[] { 3, 1, 3, 1, 3, 1, 0, 2 } : new[] { 3, 2, 3, 2, 3, 3, 2, 2 };
            int total = 0; foreach (var x in w) total += x;
            int pick = rng.NextInt(total), k = 0;
            while (pick >= w[k]) { pick -= w[k]; k++; }
            int sev = 1 + rng.NextInt(sevMax);
            var c = new Challenge { Kind = (ChallengeKind)k, Severity = sev };
            int t0 = day * Budget.TicksPerDay;
            switch (c.Kind)
            {
                case ChallengeKind.Hunger: c.Start = t0; c.End = t0 + (1 + sev) * Budget.TicksPerDay; break;
                case ChallengeKind.Malnutrition: c.Start = t0; c.End = t0 + (10 + 5 * sev) * Budget.TicksPerDay; break;
                case ChallengeKind.Dehydration: c.Start = t0; c.End = t0 + sev * Budget.TicksPerDay; break;
                case ChallengeKind.LowOxygen: c.Start = t0 + 480; c.End = c.Start + 720 * sev; break;
                case ChallengeKind.Exertion: c.Start = t0 + 480; c.End = c.Start + 360 * sev; break;
                default: c.Start = t0 + 600; c.End = c.Start + Budget.TicksPerDay; break;   // infection, injury, haemorrhage: one event, then a day to fight it off
            }
            c.Warn = c.Start - WarnTicks;
            return c;
        }

        /// <summary>The Life scenario of a game: S08 gestation and birth, then the Life diet (meals to appetite, drinks) with
        /// the gaps and cuts of the challenge plan, and the challenge events.</summary>
        public static ScenarioBuilder Build(List<Challenge> plan, string name)
        {
            var b = new ScenarioBuilder { Name = name, Days = Budget.LifeBirthDay + HorizonDays };
            Gestation(b, plan);
            int from = Budget.LifeBirthDay, to = Budget.LifeBirthDay + HorizonDays;
            var food = new int[to]; var water = new int[to];
            for (int d = from; d < to; d++) { food[d] = 1000; water[d] = 1000; }
            foreach (var c in plan)
            {
                int d0 = c.Start / Budget.TicksPerDay, d1 = Math.Min(to, (c.End + Budget.TicksPerDay - 1) / Budget.TicksPerDay);
                switch (c.Kind)
                {
                    case ChallengeKind.Hunger: for (int d = d0; d < d1; d++) food[d] = 0; break;
                    case ChallengeKind.Malnutrition: for (int d = d0; d < d1; d++) food[d] = Math.Min(food[d], FoodPermilleOf(c)); break;
                    case ChallengeKind.Feast: for (int d = d0; d < d1; d++) if (food[d] >= 1000) food[d] = Math.Max(food[d], FoodPermilleOf(c)); break;
                    case ChallengeKind.Dehydration: for (int d = d0; d < d1; d++) water[d] = 0; break;
                    case ChallengeKind.Flood: for (int d = d0; d < d1; d++) if (water[d] >= 1000) water[d] = Math.Max(water[d], WaterPermilleOf(c)); break;
                    case ChallengeKind.LowOxygen: b.AirO2(c.Start, AirPercentOf(c)); b.AirO2(c.End, Budget.NormalAirO2Percent); break;
                    case ChallengeKind.Infection: b.Pathogen(c.Start, Budget.CSkin, InfectionLoadOf(c)); break;
                    case ChallengeKind.Injury:
                        b.Removal(c.Start, Budget.TSkin, Budget.CSkin, 5 * c.Severity);
                        b.Injury(c.Start, Budget.CSkin, 0, BloodPermilleOf(c), S05Bleeding.Damage);
                        break;
                    case ChallengeKind.BloodLoss: b.Injury(c.Start, Budget.CSkin, 0, BloodPermilleOf(c), S05Bleeding.Damage); break;
                    case ChallengeKind.Exertion: b.Exertion(c.Start, 60, Budget.CMuscle, ExertionLevelOf(c), S07Exertion.Duration, c.End); break;
                    case ChallengeKind.KidneyLoss: b.Removal(c.Start, Budget.TKidneyTubule, Budget.CKidney, KidneyCellsOf(c)); break;
                }
            }
            Segments(b, food, from, to, true);
            Segments(b, water, from, to, false);
            return b;
        }

        static bool IsMaternal(Challenge c) => c.Kind == ChallengeKind.MaternalHypoxia || c.Kind == ChallengeKind.MaternalShortage;

        /// <summary>S08 gestation and birth. With no maternal challenge exactly LifePlan.GestationAndBirth (so a G4 game is
        /// unchanged); otherwise the mother's blood is held in segments, O2 scaled during MaternalHypoxia, glucose, amino acids
        /// and fatty acids scaled during MaternalShortage (permille of S08's), at absolute ticks between implantation and birth.</summary>
        static void Gestation(ScenarioBuilder b, List<Challenge> plan)
        {
            var mat = new List<Challenge>();
            foreach (var c in plan) if (IsMaternal(c)) mat.Add(c);
            if (mat.Count == 0) { LifePlan.GestationAndBirth(b); return; }
            int t0 = Budget.ImplantTick, t1 = LifePlan.BirthTick;
            var cuts = new SortedSet<int> { t0, t1 };
            foreach (var c in mat) { cuts.Add(Math.Max(t0, Math.Min(t1, c.Start))); cuts.Add(Math.Max(t0, Math.Min(t1, c.End))); }
            var baseLevel = LifePlan.MaternalBlood();
            int prev = -1;
            foreach (int cut in cuts)
            {
                if (prev >= 0 && cut > prev)
                {
                    long o2 = 1000, fuel = 1000;
                    foreach (var c in mat)
                        if (c.Start <= prev && prev < c.End)
                        {
                            if (c.Kind == ChallengeKind.MaternalHypoxia) o2 = o2 * MaternalPermilleOf(c) / 1000;
                            else fuel = fuel * MaternalPermilleOf(c) / 1000;
                        }
                    var level = (long[])baseLevel.Clone();
                    level[S.O2] = level[S.O2] * o2 / 1000;
                    level[S.Glucose] = level[S.Glucose] * fuel / 1000; level[S.AminoAcid] = level[S.AminoAcid] * fuel / 1000; level[S.FattyAcid] = level[S.FattyAcid] * fuel / 1000;
                    b.MaternalLevel(prev, 1, Budget.CEmbryoOuter, level, cut);
                }
                prev = cut;
            }
            b.Birth(t1);
        }

        static void Segments(ScenarioBuilder b, int[] permille, int from, int to, bool food)
        {
            int s = from;
            for (int d = from + 1; d <= to; d++)
            {
                if (d < to && permille[d] == permille[s]) continue;
                int end = d >= to ? 0 : d;   // the last segment is open-ended
                if (food) LifePlan.Food(b, s, end, permille[s]); else LifePlan.Water(b, s, end, permille[s]);
                s = d;
            }
        }
    }
}
