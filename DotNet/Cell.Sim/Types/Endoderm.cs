using R = Cell.Sim.Rules.EmbryoRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Endoderm progenitor (owner E): moves to its own layer compartment, grows and divides while the layer is roomy,
    /// then grows a large body and buds off adult daughters (Differentiate, Burst 1) by its own age: alveolar, then gut lining, then liver cell (alveolar again while those types are absent).
    /// The adult daughters then follow their own (adult) rules.</summary>
    [CellType(Budget.TEndoderm)]
    public sealed class Endoderm : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Endoderm";
            t.Rule(R.Metabolise).Rule(R.SortEndoderm).Rule(R.EndoEmitMorphogen).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.AbsorbFatty)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.Divide).Rule(R.GrowAA).Rule(R.GrowFA).Rule(R.HoldWhileRoomy).Rule(R.HoldLowO2).Rule(R.HoldLowGlucose)
             .Rule(R.EndoAlveolar).Rule(R.EndoGut).Rule(R.EndoLiver).Rule(R.EndoAlveolarLate)
             .Rule(R.GrowBigAA).Rule(R.GrowBigFA);
            // LC16: the Life world adds pancreatic beta cells after the liver
            foreach (var r in t.Rules) { if (r.RuleId == R.Divide) t.LifeRule(R.LifeGermDivide); else t.LifeRules.Add(r); if (r.RuleId == R.EndoLiver) t.LifeRule(R.LifeEndoBeta); }
        }
    }
}
