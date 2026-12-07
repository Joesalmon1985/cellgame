using R = Cell.Sim.Rules.GasRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Heart muscle (id 14, owner A): the pump. Its Move work drives cardiac output (K6). Fuel rules first (K26; N11: lactate burn after glucose and fat),
    /// then the driven contraction (when Neural drive reaches Budget.DriveToMuscle) and the resting contraction.</summary>
    [CellType(Budget.THeartMuscle)]
    public sealed class HeartMuscle : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "HeartMuscle"; t.Roles = Role.Pump;
            t.Rule(R.MuscleMetabGlucose).Rule(R.MuscleMetabFat).Rule(R.HeartBurnLactate).Rule(R.MuscleAbsorbFatty).Rule(R.MuscleAbsorbGlucose).Rule(Cell.Sim.Rules.IntegrationRules.HeartAbsorbLactate).Rule(R.MuscleAbsorbAmino)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.HeartContractDriven).Rule(R.HeartContractRest);
        }
    }
}
