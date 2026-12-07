using R = Cell.Sim.Rules.WaterRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Kidney tubule (id 16, owner C). Takes urea and mineral from the kidney capillary across its own wall and
    /// sends them to Urine; sheds water to Urine while blood water is at or above the set point and conserves it below;
    /// emits Epo into the capillary when kidney tissue O2 is low. Never dies of age.</summary>
    [CellType(Budget.TKidneyTubule)]
    public sealed class KidneyTubule : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "KidneyTubule";
            t.Rule(R.KidneyFatOx).Rule(R.KidneyGlucoseOx).Rule(R.KidneyAminoOx)
             .Rule(R.KidneyLactateOx)
             .Rule(R.KidneyAbsorbFatty).Rule(R.KidneyAbsorbGlucose).Rule(R.KidneyAbsorbAmino).Rule(R.KidneyAbsorbLactate)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.KidneyEpo).Rule(R.KidneyEpoMid).Rule(R.KidneyEpoMild)
             .Rule(R.ExcreteUrea).Rule(R.ExcreteMineral).Rule(R.ShedWater)
             .Rule(R.ReclaimUrea).Rule(R.ReclaimMineral);
            foreach (var r in t.Rules) t.LifeRule(r.RuleId == R.KidneyAbsorbFatty ? R.LifeKidneyAbsorbFatty : r.RuleId, r.Quantum);   // LC19
        }
    }
}
