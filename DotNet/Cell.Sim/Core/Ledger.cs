using System;

namespace Cell.Sim
{
    /// <summary>The three ledgers. Flows are counted where they happen; stocks are summed from the state.
    /// Matter: stock(s) = stock0(s) + sum over interfaces Ext[i,s] + RecipeNet[s], exactly, for every substance.
    /// Energy: ATP stock = ATP0 + Made - SpentUpkeep - SpentAction - DeathHeat (every spent unit becomes heat).
    /// Cells: count(type) = count0 + Births + BurstBirths + DiffIn - DiffOut - Deaths.</summary>
    public sealed class Ledger
    {
        public readonly long[] Stock0 = new long[S.Count];
        /// <summary>Net external flow per interface and substance (+ in, - out): [iface * S.Count + s].</summary>
        public readonly long[] Ext = new long[IfaceInfo.Count * S.Count];
        /// <summary>Net production by recipes per substance (body slots folded into AminoAcid / FattyAcid).</summary>
        public readonly long[] RecipeNet = new long[S.Count];
        /// <summary>Per local compartment, recipe net per substance: [comp * S.Count + s] (for budget --compare).</summary>
        public long[] RecipeNetComp;
        /// <summary>Per local compartment, net delivery capillary -> tissue per substance (for budget --compare).</summary>
        public long[] CapToTissue;
        public long AtpMade, AtpUpkeep, AtpAction, AtpDeathHeat;
        /// <summary>G2: ATP a player miracle (Energise) put into cells.</summary>
        public long AtpDivine;
        public int[] Count0, Births, BurstBirths, DiffIn, DiffOut;
        /// <summary>Deaths: [type * CauseInfo.Count + cause].</summary>
        public int[] Deaths;

        public Ledger(int typeSlots, int comps)
        {
            Count0 = new int[typeSlots]; Births = new int[typeSlots]; BurstBirths = new int[typeSlots];
            DiffIn = new int[typeSlots]; DiffOut = new int[typeSlots]; Deaths = new int[typeSlots * CauseInfo.Count];
            RecipeNetComp = new long[comps * S.Count]; CapToTissue = new long[comps * S.Count];
        }

        public long ExtNet(int s) { long n = 0; for (int i = 0; i < IfaceInfo.Count; i++) n += Ext[i * S.Count + s]; return n; }
        public long ExtOf(Iface i, int s) => Ext[(int)i * S.Count + s];
        public int DeathsOf(int type) { int n = 0; for (int c = 0; c < CauseInfo.Count; c++) n += Deaths[type * CauseInfo.Count + c]; return n; }
        public int DeathsBy(Cause c) { int n = 0; for (int t = 0; t < Count0.Length; t++) n += Deaths[t * CauseInfo.Count + (int)c]; return n; }

        public void CopyTo(Ledger o)
        {
            Array.Copy(Stock0, o.Stock0, Stock0.Length); Array.Copy(Ext, o.Ext, Ext.Length); Array.Copy(RecipeNet, o.RecipeNet, RecipeNet.Length);
            Array.Copy(RecipeNetComp, o.RecipeNetComp, RecipeNetComp.Length); Array.Copy(CapToTissue, o.CapToTissue, CapToTissue.Length);
            o.AtpMade = AtpMade; o.AtpUpkeep = AtpUpkeep; o.AtpAction = AtpAction; o.AtpDeathHeat = AtpDeathHeat; o.AtpDivine = AtpDivine;
            Array.Copy(Count0, o.Count0, Count0.Length); Array.Copy(Births, o.Births, Births.Length); Array.Copy(BurstBirths, o.BurstBirths, BurstBirths.Length);
            Array.Copy(DiffIn, o.DiffIn, DiffIn.Length); Array.Copy(DiffOut, o.DiffOut, DiffOut.Length); Array.Copy(Deaths, o.Deaths, Deaths.Length);
        }
    }

    /// <summary>Residuals of the three ledgers at one moment. All zero = balanced.</summary>
    public struct LedgerCheck
    {
        public long[] MatterResidual;   // per substance (0..10), ATP excluded
        public long MassResidual;       // sum of matter units: recipes must not create mass
        public long AtpResidual;
        public int CellResidual;        // sum over types of |count - expected|
        public bool Balanced
        {
            get
            {
                if (MassResidual != 0 || AtpResidual != 0 || CellResidual != 0) return false;
                foreach (var r in MatterResidual) if (r != 0) return false;
                return true;
            }
        }
        public override string ToString()
        {
            var sb = new System.Text.StringBuilder();
            for (int s = 0; s < MatterResidual.Length; s++) if (MatterResidual[s] != 0) sb.Append(S.Names[s]).Append('=').Append(MatterResidual[s]).Append(' ');
            sb.Append("mass=").Append(MassResidual).Append(" atp=").Append(AtpResidual).Append(" cells=").Append(CellResidual);
            return sb.ToString();
        }
    }
}
