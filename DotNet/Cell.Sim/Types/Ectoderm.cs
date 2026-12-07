using R = Cell.Sim.Rules.EmbryoRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Ectoderm progenitor (owner E): moves to its own layer compartment, grows and divides while the layer is roomy,
    /// then grows a large body and buds off adult daughters (Differentiate, Burst 1) by its own age: neuron, then glia, then skin.
    /// The adult daughters then follow their own (adult) rules.</summary>
    [CellType(Budget.TEctoderm)]
    public sealed class Ectoderm : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Ectoderm";
            t.Rule(R.Metabolise).Rule(R.SortEctoderm).Rule(R.AbsorbGlucose).Rule(R.AbsorbAmino).Rule(R.AbsorbFatty)
             .Rule(C.MaintainBodyAA).Rule(C.MaintainBodyFA)
             .Rule(R.Divide).Rule(R.GrowAA).Rule(R.GrowFA).Rule(R.HoldWhileRoomy).Rule(R.HoldLowO2).Rule(R.HoldLowGlucose)
             .Rule(R.EctoNeuron).Rule(R.EctoGlia).Rule(R.EctoSkin)
             .Rule(R.GrowBigAA).Rule(R.GrowBigFA);
        }
    }
}
