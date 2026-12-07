namespace Cell.Sim.Scenarios
{
    /// <summary>S02 fasting (owner B): day 0 fed as S01; no food on days 1, 2 and 3; refeeding from day 4 (first meal at tick
    /// 4 x 1440 + the first meal time); water throughout; 7 days so that 2 full days follow the first refeeding meal. ACCEPTANCE C2 is measured on this scenario.</summary>
    [Scenario(2)]
    public sealed class S02Fasting : IScenario
    {
        public const int FastStartDay = 1, RefeedDay = 4;
        public string Name => "S02 Fasting";
        public void Define(ScenarioBuilder b)
        {
            b.Name = Name; b.Days = 7;
            for (int k = 0; k < Budget.MealTicks.Length; k++)
            {
                int sh = Budget.MealSharePermille[k];
                long g = Budget.DailyGlucose * sh / 1000, aa = Budget.DailyAminoAcid * sh / 1000, fa = Budget.DailyFattyAcid * sh / 1000, m = Budget.DailyMineral * sh / 1000;
                b.Meal(Budget.MealTicks[k], Budget.TicksPerDay, g, aa, fa, 0, m, end: FastStartDay * Budget.TicksPerDay);
                b.Meal(RefeedDay * Budget.TicksPerDay + Budget.MealTicks[k], Budget.TicksPerDay, g, aa, fa, 0, m);
            }
            for (int k = 0; k < Budget.DrinkTicks.Length; k++)
                b.Water(Budget.DrinkTicks[k], Budget.TicksPerDay, Budget.DailyWater / Budget.DrinkTicks.Length);
        }
    }
}
