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
            // H5: the 5 cells killed are skin cells (a Removal of type Skin in Skin). Injury's own cell kill takes the lowest slots of the Skin
            // tissue pool, which in the adult are its 5 vessel-lining cells (placed first); with them gone the Skin got no blood flow, every
            // skin cell starved and the open barrier led to sepsis. The blood loss and the breach are unchanged.
            b.Removal(InjuryTick, Budget.TSkin, Budget.CSkin, SkinCellsKilled);
            b.Injury(InjuryTick, Budget.CSkin, 0, BloodPermille, Damage);
        }
    }
}
