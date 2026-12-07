namespace Cell.Sim.Scenarios
{
    /// <summary>S01 healthy life: three meals and water a day from the Fuel budget, normal air, 30 days.</summary>
    [Scenario(1)]
    public sealed class S01Healthy : IScenario
    {
        public string Name => "S01 Healthy life";
        public void Define(ScenarioBuilder b)
        {
            b.Name = Name; b.Days = 30;
            for (int k = 0; k < Budget.MealTicks.Length; k++)
            {
                int sh = Budget.MealSharePermille[k];
                b.Meal(Budget.MealTicks[k], Budget.TicksPerDay, Budget.DailyGlucose * sh / 1000, Budget.DailyAminoAcid * sh / 1000,
                    Budget.DailyFattyAcid * sh / 1000, 0, Budget.DailyMineral * sh / 1000);
            }
            for (int k = 0; k < Budget.DrinkTicks.Length; k++)
                b.Water(Budget.DrinkTicks[k], Budget.TicksPerDay, Budget.DailyWater / Budget.DrinkTicks.Length);
        }
    }
}
