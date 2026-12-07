namespace Cell.Sim.Scenarios
{
    /// <summary>S03 dehydration (owner F): the S01 meals every day; the S01 drinks on days 0 and 1, none on days 2 and 3 (two
    /// full days without water), the S01 drinks again from day 4; 7 days so that 2 full days follow the first drink (at day 4 + DrinkTicks[0]).
    /// Meals carry no water. ACCEPTANCE C3 is measured on this scenario (urine water of each dry day against day 1).</summary>
    [Scenario(3)]
    public sealed class S03Dehydration : IScenario
    {
        public const int DryStartDay = 2, DrinkAgainDay = 4, RunDays = 7;
        public string Name => "S03 Dehydration";
        public void Define(ScenarioBuilder b)
        {
            b.Name = Name; b.Days = RunDays;
            for (int k = 0; k < Budget.MealTicks.Length; k++)
            {
                int sh = Budget.MealSharePermille[k];
                b.Meal(Budget.MealTicks[k], Budget.TicksPerDay, Budget.DailyGlucose * sh / 1000, Budget.DailyAminoAcid * sh / 1000,
                    Budget.DailyFattyAcid * sh / 1000, 0, Budget.DailyMineral * sh / 1000);
            }
            long drink = Budget.DailyWater / Budget.DrinkTicks.Length;
            for (int k = 0; k < Budget.DrinkTicks.Length; k++)
            {
                b.Water(Budget.DrinkTicks[k], Budget.TicksPerDay, drink, end: DryStartDay * Budget.TicksPerDay);
                b.Water(DrinkAgainDay * Budget.TicksPerDay + Budget.DrinkTicks[k], Budget.TicksPerDay, drink);
            }
        }
    }
}
