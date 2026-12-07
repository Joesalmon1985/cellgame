using C = Cell.Sim.Rules.CoreRules;
using R = Cell.Sim.Rules.FuelRules;

namespace Cell.Sim.Types
{
    /// <summary>Skeletal muscle (id 13; Muscle tissue pool, and in the Lung as the breathing muscle; owner B). Work on demand:
    /// contracts hard on the Demand signal (exertion), harder on Neural drive (reflex), otherwise at a resting rate whenever it
    /// has ATP to spare. Move work in the Pulmonary compartment is breathing (kernel). Fed: burns glucose first and stores
    /// glycogen; unfed: burns fatty acids first, then glucose, then its own glycogen; anaerobic glycolysis (lactate) when O2 is short.</summary>
    [CellType(Budget.TSkeletalMuscle)]
    public sealed class SkeletalMuscle : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "SkeletalMuscle"; t.Roles = Role.None;
            t.Rule(R.MuscleBurnGlucoseFed).Rule(R.MuscleBurnFat).Rule(R.MuscleBurnGlucose).Rule(R.MuscleBurnSmall).Rule(R.MuscleGlycolysis).Rule(R.MuscleUseGlycogen)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA).Rule(C.AbsorbAmino)
             .Rule(R.MuscleContractDemand)
             .Rule(Cell.Sim.Rules.GasRules.BreatheDriven).Rule(Cell.Sim.Rules.IntegrationRules.BreatheTone)
             .Rule(R.MuscleTakeFatty).Rule(R.MuscleTakeGlucose).Rule(R.MuscleTakeGlucoseFed).Rule(Cell.Sim.Rules.IntegrationRules.MuscleTakeFattyShort).Rule(R.MuscleStoreGlycogen)
             .Rule(R.MuscleFastLactate).Rule(R.MuscleFastGlycogen)
             .Rule(R.MuscleContractDriven)
             .Rule(R.MuscleTopUpFat).Rule(R.MuscleTopUpGlucose)
             .Rule(Cell.Sim.Rules.GasRules.BreatheRest).Rule(R.MuscleContractRest);
        }
    }
}
