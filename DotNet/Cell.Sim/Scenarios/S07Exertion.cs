namespace Cell.Sim.Scenarios
{
    /// <summary>S07 exertion (owner F): the S01 meals and water; at tick Start the Demand signal in the Muscle tissue pool is set
    /// for Duration ticks (30 minutes). Any Demand >= 1 switches skeletal muscle to MuscleContractDemand (work 50 per action
    /// against 10 at rest: five times rest); Level only labels it. 1 day. The no-neuron control is the same file with every
    /// neuron removed at the start of the exertion (<see cref="Define(ScenarioBuilder, bool)"/>); removing all neurons records
    /// the organism death "all neurons dead" at that tick, but the cells keep running to the day end, so muscle damage is measured.</summary>
    [Scenario(7)]
    public sealed class S07Exertion : IScenario
    {
        public const int Start = 600, Duration = 30, Level = 5;
        public string Name => "S07 Exertion";
        public void Define(ScenarioBuilder b) => Define(b, false);

        public static void Define(ScenarioBuilder b, bool removeNeurons)
        {
            b.Name = removeNeurons ? "S07 Exertion, no neurons (control)" : "S07 Exertion"; b.Days = 1;
            for (int k = 0; k < Budget.MealTicks.Length; k++)
            {
                int sh = Budget.MealSharePermille[k];
                b.Meal(Budget.MealTicks[k], Budget.TicksPerDay, Budget.DailyGlucose * sh / 1000, Budget.DailyAminoAcid * sh / 1000,
                    Budget.DailyFattyAcid * sh / 1000, 0, Budget.DailyMineral * sh / 1000);
            }
            for (int k = 0; k < Budget.DrinkTicks.Length; k++)
                b.Water(Budget.DrinkTicks[k], Budget.TicksPerDay, Budget.DailyWater / Budget.DrinkTicks.Length);
            b.Exertion(Start, 0, Budget.CMuscle, Level, Duration);
            if (removeNeurons) b.Removal(Start, Budget.TNeuron);
        }
    }
}
