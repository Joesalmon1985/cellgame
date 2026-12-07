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
            t.Rule(R.MuscleBurnGlucoseFed).Rule(R.MuscleBurnFat).Rule(R.MuscleBurnGlucose).Rule(R.MuscleGlycolysis).Rule(R.MuscleUseGlycogen)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA).Rule(C.AbsorbAmino)
             .Rule(R.MuscleContractDemand)
             .Rule(Cell.Sim.Rules.GasRules.BreatheDriven).Rule(Cell.Sim.Rules.IntegrationRules.BreatheTone)
             .Rule(R.MuscleTakeFatty).Rule(R.MuscleTakeGlucose).Rule(R.MuscleTakeGlucoseFed).Rule(Cell.Sim.Rules.IntegrationRules.MuscleTakeFattyShort).Rule(R.MuscleStoreGlycogen)
             .Rule(R.MuscleFastLactate).Rule(R.MuscleFastGlycogen)
             .Rule(R.MuscleContractDriven)
             .Rule(R.MuscleTopUpFat).Rule(R.MuscleTopUpGlucose)
             .Rule(Cell.Sim.Rules.GasRules.BreatheRest).Rule(R.MuscleContractRest);
            // LC16/LC17 (Life world): a growing (juvenile) muscle cell feeds and builds before it works. In the adult order it alternates
            // AbsorbAmino and MaintainBody, or (in the lung, under breathing drive) contracts every tick, and never reaches its glucose
            // and fat uptake, so it starves; an adult cell takes fuel only when low, so the order barely changes adult work.
            int[] build = { C.MaintainBodyAA, C.MaintainBodyFA, C.AbsorbAmino };
            int[] work = { R.MuscleContractDemand, Cell.Sim.Rules.GasRules.BreatheDriven, Cell.Sim.Rules.IntegrationRules.BreatheTone };
            foreach (var r in t.Rules)
            {
                if (System.Array.IndexOf(build, r.RuleId) >= 0 || System.Array.IndexOf(work, r.RuleId) >= 0) continue;
                t.LifeRules.Add(r);
                if (r.RuleId == R.MuscleStoreGlycogen) { foreach (var id in build) t.LifeRule(id); foreach (var id in work) t.LifeRule(id); }
            }
        }
    }
}
