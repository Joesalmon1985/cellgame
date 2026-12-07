using R = Cell.Sim.Rules.WaterRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Progenitor (id 19, owner C). Lives 2 days in Marrow, gathers body and bursts into 8 blood cells of one
    /// line (Differentiate with Burst; abstraction of amplifying divisions): red cells while blood Epo is high (in place of
    /// phagocytes), otherwise by a one-day lineage cycle of its age (H2: phagocytes, then red cells, then platelets, twice). Targets are the type ids Budget.TRedCell,
    /// TPlatelet, TPhagocyte (owned by agents A and D). Daughters are released into marrow blood by Physiology/WaterMarrow.cs.</summary>
    [CellType(Budget.TProgenitor)]
    public sealed class Progenitor : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Progenitor";
            t.Rule(R.GlucoseOxLow, 40).Rule(R.FatOxLow, 5).Rule(R.ProgAbsorbGlucose).Rule(R.ProgAbsorbFatty).Rule(R.ProgAbsorbAmino).Rule(R.LactateOxLow).Rule(R.SmallAbsorbLactate)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA);
            // H2: platelet windows first (Epo never takes them), then red on Epo (takes the phagocyte windows), then the other windows
            for (int k = 0; k < Budget.ProgCycles; k++) t.Rule(R.ProgCycleRule(k, 2));
            t.Rule(R.ProgRedOnEpo);
            for (int k = 0; k < Budget.ProgCycles; k++) t.Rule(R.ProgCycleRule(k, 0)).Rule(R.ProgCycleRule(k, 1));
            t.Rule(R.ProgGrowFA).Rule(R.ProgGrowAAEpo).Rule(R.ProgGrowAA);
        }
    }
}
