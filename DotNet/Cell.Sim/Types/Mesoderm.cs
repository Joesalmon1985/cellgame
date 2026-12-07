using R = Cell.Sim.Rules.EmbryoRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Mesoderm progenitor (owner E): moves to its own layer compartment, grows and divides while the layer is roomy,
    /// then grows a large body and buds off adult daughters (Differentiate, Burst 1) by its own age: red cell, blood stem cell, heart muscle, lymphocyte, fibroblast, then vessel lining.
    /// The adult daughters then follow their own (adult) rules.</summary>
    [CellType(Budget.TMesoderm)]
    public sealed class Mesoderm : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Mesoderm";
            t.Rule(R.Metabolise).Rule(R.SortMesoderm).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.AbsorbFatty)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.Divide).Rule(R.GrowAA).Rule(R.GrowFA).Rule(R.HoldWhileRoomy).Rule(R.HoldLowO2).Rule(R.HoldLowGlucose)
             .Rule(R.MesoRedCell).Rule(R.MesoBloodStem).Rule(R.MesoHeart).Rule(R.MesoLymphocyte).Rule(R.MesoFibroblast).Rule(R.MesoVessel)
             .Rule(R.GrowBigAA).Rule(R.GrowBigFA);
            // LC5: the Life world runs the same program with its own budding order. LC18: the fat bud (open-ended, placed in the
            // fat organ) comes before the low-O2 hold: the layer's own pool stays below BudMinO2Conc from about day 3 for the rest of
            // gestation, and fat, budded after kidney and muscle, had formed only in a short gap before that. (Kidney and muscle buds
            // there too made juvenile muscle starve and re-bud all gestation.)
            foreach (var r in t.Rules) { int id = r.RuleId; if (id == R.HoldLowO2) t.LifeRule(R.LifeMesoFat).LifeRule(R.LifeAngioLowO2).LifeRule(R.LifeAngioLowGlucose).LifeRule(R.LifeCardioLowO2).LifeRule(R.LifeCardioLowGlucose); if (id == R.Divide) t.LifeRule(R.LifeGermDivide); else if (System.Array.IndexOf(Buds, id) < 0) t.LifeRules.Add(r); else if (id == Buds[0]) foreach (var l in Life) t.LifeRule(l); }
        }
        static readonly int[] Buds = { R.MesoRedCell, R.MesoBloodStem, R.MesoHeart, R.MesoLymphocyte, R.MesoFibroblast, R.MesoVessel };
        static readonly int[] Life = { R.LifeMesoVesselEarly, R.LifeMesoStem, R.LifeMesoHeart, R.LifeMesoLymph, R.LifeMesoFibro, R.LifeMesoVessel, R.LifeMesoKidney, R.LifeMesoMuscle };
    }
}
