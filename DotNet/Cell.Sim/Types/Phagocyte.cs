using R = Cell.Sim.Rules.DefenseRules;
using C = Cell.Sim.Rules.CoreRules;

namespace Cell.Sim.Types
{
    /// <summary>Phagocyte (id 3, owner D). Circulating rule cell: rides blood, burns glucose, leaves the blood where the capillary
    /// carries a Damage signal, kills pathogen in its own pool, and goes back to blood when the tissue has healed. Lives about a day;
    /// made by progenitor bursts (owner C).</summary>
    [CellType(Budget.TPhagocyte)]
    public sealed class Phagocyte : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "Phagocyte";
            t.Roles = Role.Circulating;
            t.Rule(R.ImmuneGlucoseOx).Rule(R.ImmuneFatOx).Rule(R.ImmuneLactateOx).Rule(C.AbsorbGlucose).Rule(C.AbsorbFatty).Rule(R.ImmuneAbsorbLactate)
             .Rule(R.KillPathogenHelped).Rule(R.KillPathogen).Rule(R.PhagocyteLeaveTissue).Rule(R.PhagocyteEnterTissue);
        }
    }
}
