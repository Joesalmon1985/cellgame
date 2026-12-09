namespace Cell.Sim.Scenarios
{
    /// <summary>LC19: building blocks of the Life-world scenarios (fixture "life"). Gestation (S08's maternal supply until
    /// birth), the birth event, and the postnatal diet in day segments: meals (S01 times and shares, scaled to the Life body
    /// by Budget.LifeDietPermille and then by a segment's food permille, eaten to appetite: World.AppetitePermille) and drinks (S01 times, by its water permille). Every
    /// event fires at an absolute tick, so any scenario built from the same segments up to day D continues a checkpoint saved
    /// at day D exactly.</summary>
    public static class LifePlan
    {
        public static int BirthTick => Budget.LifeBirthDay * Budget.TicksPerDay;

        /// <summary>S08 maternal supply from implantation until birth, then birth (the cord is cut, the placenta delivered).</summary>
        public static void GestationAndBirth(ScenarioBuilder b)
        {
            b.MaternalLevel(Budget.ImplantTick, 1, Budget.CEmbryoOuter, MaternalBlood(), BirthTick);
            b.Birth(BirthTick);
        }

        /// <summary>The mother's blood held in the Maternal pool during gestation (S08), per 1000 volume units.</summary>
        public static long[] MaternalBlood()
        {
            var mix = Budget.GasBlood(1000, Budget.MaternalO2PerVol, Budget.MaternalCO2PerVol);
            var level = new long[S.PoolCount];
            for (int k = 0; k + 1 < mix.Length; k += 2) level[mix[k]] = mix[k + 1];
            level[S.CO2] = 1000L * Budget.MaternalCO2PerVol;
            return level;
        }

        /// <summary>Meals from fromDay (inclusive) to toDay (exclusive; 0 = open-ended) at foodPermille of the Life diet.</summary>
        public static void Food(ScenarioBuilder b, int fromDay, int toDay, int foodPermille)
        {
            if (foodPermille <= 0) return;
            int start = fromDay * Budget.TicksPerDay, end = toDay > 0 ? toDay * Budget.TicksPerDay : 0;
            long scale = (long)Budget.LifeDietPermille * foodPermille;   // permille x permille
            for (int k = 0; k < Budget.MealTicks.Length; k++)
            {
                int sh = Budget.MealSharePermille[k];
                b.Meal(start + Budget.MealTicks[k], Budget.TicksPerDay, Budget.DailyGlucose * sh / 1000 * scale / 1000000, Budget.DailyAminoAcid * sh / 1000 * scale / 1000000,
                    Budget.DailyFattyAcid * sh / 1000 * scale / 1000000, 0, Budget.DailyMineral * sh / 1000, end).Value = 1;   // eaten to appetite
            }
        }

        /// <summary>Drinks from fromDay to toDay (0 = open-ended) at waterPermille of the S01 water.</summary>
        public static void Water(ScenarioBuilder b, int fromDay, int toDay, int waterPermille)
        {
            if (waterPermille <= 0) return;
            int start = fromDay * Budget.TicksPerDay, end = toDay > 0 ? toDay * Budget.TicksPerDay : 0;
            long drink = Budget.DailyWater / Budget.DrinkTicks.Length * waterPermille / 1000;
            for (int k = 0; k < Budget.DrinkTicks.Length; k++) b.Water(start + Budget.DrinkTicks[k], Budget.TicksPerDay, drink, end);
        }
    }
}
