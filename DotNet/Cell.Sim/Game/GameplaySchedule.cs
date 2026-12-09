using System.Collections.Generic;
using Cell.Sim.Scenarios;

namespace Cell.Sim.Game
{
    /// <summary>K1 gameplay challenge schedule (GAMEPLAY.md section 6, owner decision O3): calm periods broken by problems that
    /// grow harder from conception to young adulthood, then G4's random challenges to old age. Only existing scenario events
    /// with existing parameters (ChallengeDirector.Build). Magnitudes come from the laboratory catalogue
    /// (docs/cellular/pinch_points.json): early problems sit below the measured deterioration onset or just past it (they
    /// resolve alone), later ones between onset and failure (they hurt, and some lives are lost without help). The whole plan
    /// is a pure function of the seed: each problem's day moves by a small seeded jitter.</summary>
    public static class GameplaySchedule
    {
        public const ulong SeedOffset = 0x6A3E91;
        const int D = Budget.TicksPerDay, H = 60, Y = GameTime.YearDays;
        /// <summary>The G4 random challenges take over from this age (years).</summary>
        public const int RandomFromYears = 27;

        public static List<Challenge> Plan(ulong seed)
        {
            var list = new List<Challenge>();
            var rng = Rng.Create(seed + SeedOffset);
            int B = Budget.LifeBirthDay;
            int Jit(int maxDays) => maxDays <= 0 ? 0 : rng.NextInt(2 * maxDays + 1) - maxDays;
            Challenge Add(ChallengeKind k, int sev, int level, int start, int end)
            {
                var c = new Challenge { Kind = k, Severity = sev, Level = level, Start = start, End = end, Warn = start - ChallengeDirector.WarnTicks };
                list.Add(c); return c;
            }
            int Day(int years10, int jitterDays) => (B * 10 + years10 * Y) / 10 + Jit(jitterDays);   // years10: age in tenths of a year

            // womb: the mother's breath and food (gestation days, before birth on day 40)
            int t = (11 + Jit(1)) * D + 8 * H; Add(ChallengeKind.MaternalHypoxia, 1, Level.MaternalO2, t, t + Level.MaternalO2Hours * H);
            t = (24 + Jit(1)) * D + 8 * H; Add(ChallengeKind.MaternalShortage, 2, Level.MaternalFuel, t, t + Level.MaternalFuelDays * D);
            // birth readiness is birth itself: the first breaths always dip arterial O2 (birth_air control); thin air at birth is
            // left out, because every neuron lost then is lost for life (7 of about 10 survive a normal birth) and a later
            // two-day famine then empties the brain (GAMEPLAY.md section 6)
            // childhood and youth: calm years broken by problems that grow harder
            t = Day(15, 1) * D; Add(ChallengeKind.Hunger, 1, 0, t, t + Level.HungerChildDays * D);
            t = Day(40, 2) * D; Add(ChallengeKind.Dehydration, 1, 0, t, t + Level.DryChildDays * D);
            t = Day(65, 2) * D + 10 * H; Add(ChallengeKind.Infection, 1, Level.InfectionChild, t, t + D);
            t = Day(90, 2) * D; Add(ChallengeKind.Malnutrition, 2, Level.MalnutritionFood, t, t + Level.MalnutritionDays * D);
            t = Day(150, 2) * D; Add(ChallengeKind.Hunger, 2, 0, t, t + Level.HungerYouthDays * D);
            t = Day(180, 2) * D + 10 * H; Add(ChallengeKind.Infection, 2, Level.InfectionYouth, t, t + D);
            int h = t - 10 * H + 2 * D; Add(ChallengeKind.Hunger, 2, 0, h, h + Level.HungerOverlapDays * D);
            t = Day(210, 2) * D + 8 * H; Add(ChallengeKind.LowOxygen, 2, Level.AirYouth, t, t + Level.AirYouthHours * H);
            t = Day(235, 2) * D + 10 * H; Add(ChallengeKind.Infection, 3, Level.InfectionAdult, t, t + D);
            // then G4's random challenges to old age
            ChallengeDirector.AddRandom(list, ref rng, B + RandomFromYears * Y);
            list.Sort((a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : ((int)a.Kind).CompareTo((int)b.Kind));
            return list;
        }

        /// <summary>The magnitudes (set from the laboratory; see GAMEPLAY.md section 6).</summary>
        public static class Level
        {
            // pinch_points.json: maternal_o2 harm from 900, death at 800 (3 days; point of no return 10-14 hours in);
            // maternal_fuel: no death even at 150 for 14 days. K2: 900 and 150 (were 950 and 300, which never crossed the early
            // warning): the arterial O2 and sugar cross the catalogue's early warning, so the detector raises them, and the fetus
            // rides both out alone (laboratory: 0-4 extra cell deaths, back in range).
            // K3: 840 and 80 (were 900 and 150, which the detector raised on 1-3 of 12 seeds: the fetal sugar stayed above the
            // warning and the O2 dipped below it only briefly). At 840 for a day the womb's air is raised on 12 of 12 seeds and
            // costs neurons on about a third unaided (2 of 12 lose the whole brain before birth); Clear Mind, a whole day keeps
            // them (campaign what-if, GAMEPLAY.md section 6). At 80 the food is raised on 12 of 12 and the fetus rides it out
            // alone; no miracle changes that (every candidate ineffective)
            public const int MaternalO2 = 840, MaternalO2Hours = 24;
            public const int MaternalFuel = 80, MaternalFuelDays = 8;
            // birth_air: death at 40 % or less within half an hour, harm from about 50 %; not scheduled (see Plan)
            public const int BirthAir = 85;
            // hunger_child / hunger_adult: death after 8-14 days; malnutrition_child: harm from 887, death at 362 (30 days)
            public const int HungerChildDays = 2, DryChildDays = 2, MalnutritionFood = 500, MalnutritionDays = 20;
            public const int HungerYouthDays = 4, HungerOverlapDays = 3;
            // infection_child / infection_adult: harm from 80-106k, death from 106-123k. 105k at 23.5 kills 4 of 5 unaided lives
            // that reach it and 1 of 5 with the reactive bot (120k: the bot's Smites could not save any).
            // K3: 90k at 23.5 (was 105k, which killed bodies with a whole brain as well: in the K3 campaign one infection at
            // the death boundary decided most lives whatever the player did). At 90k it is the size of the age-18 one, which a
            // brain of 6-8 neurons rides out, but most bodies that lost their neurons to the thin air at 21 die of it unaided
            public const int InfectionChild = 50000, InfectionYouth = 90000, InfectionAdult = 90000;
            // low_air_adult: harm from 87-90 %, death at 43 % for 24 hours
            public const int AirYouth = 50, AirYouthHours = 24;
        }
    }
}
