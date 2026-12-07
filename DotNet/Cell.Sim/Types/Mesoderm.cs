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
        }
    }
}
