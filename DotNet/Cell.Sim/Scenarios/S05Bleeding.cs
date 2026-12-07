namespace Cell.Sim.Scenarios
{
    /// <summary>S05 bleeding (owner D): healthy-life meals and water (as S01), and at tick 120 an injury to the Skin that kills 5 skin
    /// cells, loses 20 % of all blood through BodySurface and breaches the Skin capillary (Damage 5,000; Physiology/DefenseClot.cs).
    /// 11 days, so the red cell count can be read 10 days after the injury.</summary>
    [Scenario(5)]
    public sealed class S05Bleeding : IScenario
    {
        public const int InjuryTick = 120, BloodPermille = 200, Damage = 5000, SkinCellsKilled = 5;
        public string Name => "S05 Bleeding";
        public void Define(ScenarioBuilder b)
        {
            new S01Healthy().Define(b);
            b.Name = Name; b.Days = 11;
            b.Injury(InjuryTick, Budget.CSkin, SkinCellsKilled, BloodPermille, Damage);
        }
    }
}
