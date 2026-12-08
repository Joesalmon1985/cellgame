using System;
using System.Collections.Generic;
using Cell.Sim.Scenarios;

namespace Cell.Sim.Game
{
    public enum ChallengeKind : byte { Hunger = 0, Malnutrition = 1, Dehydration = 2, LowOxygen = 3, Infection = 4, Injury = 5, BloodLoss = 6, Exertion = 7 }

    /// <summary>One scheduled environmental challenge (G4). Ticks are absolute. Severity is 1 to 3.</summary>
    public sealed class Challenge
    {
        public ChallengeKind Kind; public int Severity, Start, End, Warn;
        public string Name => ChallengeDirector.Names[(int)Kind];
        public string Describe()
        {
            switch (Kind)
            {
                case ChallengeKind.Hunger: return $"famine: no food for {(End - Start) / Budget.TicksPerDay} days";
                case ChallengeKind.Malnutrition: return $"poor harvest: {ChallengeDirector.MalnutritionPermille(Severity) / 10} % of the usual food for {(End - Start) / Budget.TicksPerDay} days";
                case ChallengeKind.Dehydration: return $"drought: no water for {(End - Start) / Budget.TicksPerDay} days";
                case ChallengeKind.LowOxygen: return $"thin air: oxygen at {ChallengeDirector.AirPercent(Severity)} % for {(End - Start) / 60} hours";
                case ChallengeKind.Infection: return $"infection: {ChallengeDirector.InfectionLoad(Severity) / 1000}k pathogens enter the skin";
                case ChallengeKind.Injury: return $"injury: a wound kills {5 * Severity} skin cells and spills {ChallengeDirector.InjuryBlood(Severity) / 10} % of the blood";
                case ChallengeKind.BloodLoss: return $"haemorrhage: {ChallengeDirector.BleedBlood(Severity) / 10} % of the blood is lost";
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
        public static readonly string[] Names = { "Famine", "Poor harvest", "Drought", "Thin air", "Infection", "Injury", "Haemorrhage", "Exertion" };
        public const int WarnTicks = Budget.TicksPerDay;
        public const ulong SeedOffset = 0xC4A11E;
        /// <summary>Planning horizon in simulated days after birth (120 campaign years).</summary>
        public const int HorizonDays = 1200;

        public static int MalnutritionPermille(int sev) => sev == 1 ? 500 : sev == 2 ? 400 : 350;
        public static int AirPercent(int sev) => sev == 1 ? 75 : sev == 2 ? 65 : 55;
        public static long InfectionLoad(int sev) => sev == 1 ? 50000 : sev == 2 ? 70000 : 100000;   // probes (MVP.md): 100k kills at age 50 but not at 20; 150k kills at any age
        public static int InjuryBlood(int sev) => 50 * sev;
        public static int BleedBlood(int sev) => 150 + 50 * sev;

        /// <summary>The challenge plan. Empty when challenges are off or in Observer mode.</summary>
        public static List<Challenge> Plan(GameConfig cfg)
        {
            var list = new List<Challenge>();
            if (!cfg.Challenges || cfg.Mode == GameMode.Observer) return list;
            var rng = Rng.Create(cfg.Seed + SeedOffset);
            int birthDay = Budget.LifeBirthDay, y = GameTime.YearDays;
            // first challenge at 3 years; the gap (years) and overlap chance by stage
            int day = birthDay + 3 * y;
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
            list.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : ((int)a.Kind).CompareTo((int)b.Kind));
            return list;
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
            LifePlan.GestationAndBirth(b);
            int from = Budget.LifeBirthDay, to = Budget.LifeBirthDay + HorizonDays;
            var food = new int[to]; var water = new int[to];
            for (int d = from; d < to; d++) { food[d] = 1000; water[d] = 1000; }
            foreach (var c in plan)
            {
                int d0 = c.Start / Budget.TicksPerDay, d1 = Math.Min(to, (c.End + Budget.TicksPerDay - 1) / Budget.TicksPerDay);
                switch (c.Kind)
                {
                    case ChallengeKind.Hunger: for (int d = d0; d < d1; d++) food[d] = 0; break;
                    case ChallengeKind.Malnutrition: for (int d = d0; d < d1; d++) food[d] = Math.Min(food[d], MalnutritionPermille(c.Severity)); break;
                    case ChallengeKind.Dehydration: for (int d = d0; d < d1; d++) water[d] = 0; break;
                    case ChallengeKind.LowOxygen: b.AirO2(c.Start, AirPercent(c.Severity)); b.AirO2(c.End, Budget.NormalAirO2Percent); break;
                    case ChallengeKind.Infection: b.Pathogen(c.Start, Budget.CSkin, InfectionLoad(c.Severity)); break;
                    case ChallengeKind.Injury:
                        b.Removal(c.Start, Budget.TSkin, Budget.CSkin, 5 * c.Severity);
                        b.Injury(c.Start, Budget.CSkin, 0, InjuryBlood(c.Severity), S05Bleeding.Damage);
                        break;
                    case ChallengeKind.BloodLoss: b.Injury(c.Start, Budget.CSkin, 0, BleedBlood(c.Severity), S05Bleeding.Damage); break;
                    case ChallengeKind.Exertion: b.Exertion(c.Start, 60, Budget.CMuscle, S07Exertion.Level, S07Exertion.Duration, c.End); break;
                }
            }
            Segments(b, food, from, to, true);
            Segments(b, water, from, to, false);
            return b;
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
