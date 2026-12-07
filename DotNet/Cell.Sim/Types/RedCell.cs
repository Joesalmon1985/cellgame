namespace Cell.Sim.Types
{
    /// <summary>Red cell (id 1, owner A): light agent (D14). Evaluates no rules; rides blood flow and carries O2 and CO2 by
    /// gradient exchange with the blood pool it is in. Its large O2 exchange volume (Budget.RedCell.VolO2) stands for
    /// haemoglobin affinity: it loads in the Lung capillary and unloads in organ capillaries.</summary>
    [CellType(Budget.TRedCell)]
    public sealed class RedCell : ICellType
    {
        public void Define(TypeDef t) { t.Name = "RedCell"; t.Roles = Role.Light; }
    }
}
