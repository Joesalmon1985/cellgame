using R = Cell.Sim.Rules.GasRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Vessel lining (id 7, owner A): counted per compartment; sets that organ's share of cardiac output and its
    /// capillary-tissue exchange rate (K4, K5). Keeps itself alive on glucose or fat from its tissue pool.
    /// N9: in a working organ (Demand in its pool) it sends Neural drive to the Lung (exercise feed-forward).</summary>
    [CellType(Budget.TVesselLining)]
    public sealed class VesselLining : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "VesselLining"; t.Roles = Role.VesselLining;
            t.Rule(R.SmallMetabGlucose).Rule(R.SmallMetabFat).Rule(R.VesselExertionDrive).Rule(R.SmallAbsorbGlucose).Rule(R.SmallAbsorbFatty).Rule(R.SmallAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA);
        }
    }
}
