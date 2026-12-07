namespace Cell.Sim.Scenarios
{
    /// <summary>S06 infection (owner D): healthy-life meals and water (as S01), and at tick 120 a pathogen load of 50,000 put into the
    /// Skin tissue pool (an infected wound; Physiology/DefensePathogen.cs). 4 days.</summary>
    [Scenario(6)]
    public sealed class S06Infection : IScenario
    {
        public const int InfectTick = 120; public const long Load = 50000;
        public string Name => "S06 Infection";
        public void Define(ScenarioBuilder b)
        {
            new S01Healthy().Define(b);
            b.Name = Name; b.Days = 4;
            b.Pathogen(InfectTick, Budget.CSkin, Load);
        }
    }
}
