namespace Cell.Sim.Scenarios
{
    /// <summary>S09 birth (LC17), for fixture "life" (id 4): S08 gestation until Budget.LifeBirthDay, then birth (the cord is cut,
    /// the placenta delivered, the mother's supply ends) and from then on the adult S01 day: three meals and water a day through
    /// the gut, normal air. Nothing is added or replaced at birth: the newborn must breathe, circulate, digest, drink and excrete
    /// with the cells it developed.</summary>
    [Scenario(9)]
    public sealed class S09Birth : IScenario
    {
        public string Name => "S09 Birth";
        public void Define(ScenarioBuilder b)
        {
            b.Name = Name; b.Days = 120;
            int birth = Budget.LifeBirthDay * Budget.TicksPerDay;
            var mix = Budget.GasBlood(1000, Budget.MaternalO2PerVol, Budget.MaternalCO2PerVol);
            var level = new long[S.PoolCount];
            for (int k = 0; k + 1 < mix.Length; k += 2) level[mix[k]] = mix[k + 1];
            level[S.CO2] = 1000L * Budget.MaternalCO2PerVol;
            b.MaternalLevel(Budget.ImplantTick, 1, Budget.CEmbryoOuter, level, birth);
            b.Birth(birth);
            for (int k = 0; k < Budget.MealTicks.Length; k++)
            {
                int sh = Budget.MealSharePermille[k];
                b.Meal(birth + Budget.MealTicks[k], Budget.TicksPerDay, Budget.DailyGlucose * sh / 1000, Budget.DailyAminoAcid * sh / 1000,
                    Budget.DailyFattyAcid * sh / 1000, 0, Budget.DailyMineral * sh / 1000);
            }
            for (int k = 0; k < Budget.DrinkTicks.Length; k++)
                b.Water(birth + Budget.DrinkTicks[k], Budget.TicksPerDay, Budget.DailyWater / Budget.DrinkTicks.Length);
        }
    }
}
