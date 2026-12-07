namespace Cell.Sim.Scenarios
{
    /// <summary>S04 low oxygen (owner A): the S01 meals and water, air O2 at Budget.S04LowPercent of normal for 12 hours
    /// from Budget.S04Start, then normal again. The 0 % control is the same file with percent 0 (<see cref="Define(ScenarioBuilder, int)"/>).</summary>
    [Scenario(4)]
    public sealed class S04LowOxygen : IScenario
    {
        public string Name => "S04 Low oxygen";
        public void Define(ScenarioBuilder b) => Define(b, Budget.S04LowPercent);

        public static void Define(ScenarioBuilder b, int percent, bool food = true)
        {
            b.Name = "S04 Low oxygen " + percent + "%"; b.Days = 1;
            if (food)
            {
                for (int k = 0; k < Budget.MealTicks.Length; k++)
                {
                    int sh = Budget.MealSharePermille[k];
                    b.Meal(Budget.MealTicks[k], Budget.TicksPerDay, Budget.DailyGlucose * sh / 1000, Budget.DailyAminoAcid * sh / 1000,
                        Budget.DailyFattyAcid * sh / 1000, 0, Budget.DailyMineral * sh / 1000);
                }
                for (int k = 0; k < Budget.DrinkTicks.Length; k++)
                    b.Water(Budget.DrinkTicks[k], Budget.TicksPerDay, Budget.DailyWater / Budget.DrinkTicks.Length);
            }
            b.AirO2(Budget.S04Start, percent);
            if (percent > 0) b.AirO2(Budget.S04Start + Budget.S04Duration, Budget.NormalAirO2Percent);
        }
    }
}
