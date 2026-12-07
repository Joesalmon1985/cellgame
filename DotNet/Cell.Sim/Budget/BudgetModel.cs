using System;
using System.Collections.Generic;
using System.Text;

namespace Cell.Sim
{
    /// <summary>The paper budget (CORE, owner K): derives daily designed flows from the budget files for the three ledgers.
    /// Matter per substance per compartment per day; energy per type; cell numbers per type. Read by the budget test and
    /// by <c>cell-run budget</c>. Only the 19 adult types (ids 1-19) are included.</summary>
    public sealed class BudgetModel
    {
        public const int Days = 1;
        public readonly SortedDictionary<int, long[]> UseByComp = new SortedDictionary<int, long[]>();   // comp id (-1 = blood) -> per substance: consumed - produced by cells, per day
        public readonly SortedDictionary<int, long> AtpByType = new SortedDictionary<int, long>();       // ATP spent per day (upkeep + actions)
        public readonly SortedDictionary<int, long> AtpMadeByType = new SortedDictionary<int, long>();   // ATP made per day by the fuel mix
        public readonly SortedDictionary<int, long> AtpByComp = new SortedDictionary<int, long>();
        public readonly SortedDictionary<int, long> BirthsPerDay = new SortedDictionary<int, long>();    // x1000 (milli-births per day)
        public readonly long[] BodyUse = new long[S.Count];      // whole body: consumed - produced per day
        public readonly long[] Interface = new long[S.Count];    // whole body: net interface inflow per day (designed)
        public long TotalAtp;

        public static IEnumerable<TypeBudget> AdultTypes(Registry reg)
        {
            foreach (var kv in reg.TypeBudgets) if (kv.Key >= 1 && kv.Key <= 19) yield return kv.Value;
        }

        public BudgetModel(Registry reg)
        {
            foreach (var tb in AdultTypes(reg))
            {
                long perTick = tb.Upkeep + tb.ActionAtp;
                long made = 0;
                for (int k = 0; k + 1 < tb.Place.Length; k += 2)
                {
                    int comp = tb.Place[k] == Budget.CAllBlood ? -1 : tb.Place[k];
                    long atpDay = perTick * tb.Place[k + 1] * Budget.TicksPerDay;
                    var use = Use(comp);
                    made += Fuel(tb, atpDay, use);
                    AtpByComp[comp] = (AtpByComp.TryGetValue(comp, out var a) ? a : 0) + atpDay;
                }
                AtpByType[tb.Id] = perTick * tb.Count * Budget.TicksPerDay;
                AtpMadeByType[tb.Id] = made;
                TotalAtp += AtpByType[tb.Id];
                BirthsPerDay[tb.Id] = tb.LifespanTicks > 0 ? (long)tb.Count * Budget.TicksPerDay * 1000 / tb.LifespanTicks : 0;
            }
            foreach (var kv in UseByComp) for (int s = 0; s < S.Count; s++) BodyUse[s] += kv.Value[s];
            // designed interfaces (+ in, - out)
            Interface[S.Glucose] = Budget.DailyGlucose; Interface[S.AminoAcid] = Budget.DailyAminoAcid; Interface[S.FattyAcid] = Budget.DailyFattyAcid;
            Interface[S.Mineral] = Budget.DailyMineral - Budget.DailyMineral; // all mineral eaten leaves in urine
            Interface[S.Water] = Budget.DailyWater - Budget.DailyUrineWater - Budget.DailySurfaceWater;
            Interface[S.O2] = BodyUse[S.O2];                 // Air supplies exactly what is used (breathing is the designed source)
            Interface[S.CO2] = BodyUse[S.CO2];               // Air removes what is produced (BodyUse is negative)
            Interface[S.Urea] = BodyUse[S.Urea];             // urine removes the urea made (negative)
        }

        long[] Use(int comp)
        {
            if (!UseByComp.TryGetValue(comp, out var u)) { u = new long[S.Count]; UseByComp[comp] = u; }
            return u;
        }

        /// <summary>Adds the fuel use of atpDay ATP with the type's mix into use (consumed positive, produced negative). Returns ATP made.</summary>
        static long Fuel(TypeBudget tb, long atpDay, long[] use)
        {
            long glu = atpDay * tb.MixGlucose / 1000 / Budget.AtpPerGlucose;
            long an = atpDay * tb.MixAnaerobic / 1000 / Budget.AtpPerGlucoseAnaerobic;
            long fa = atpDay * tb.MixFat / 1000 / Budget.AtpPerFattyAcid;
            long lac = atpDay * tb.MixLactate / 1000 / Budget.AtpPerLactate;
            long aa2 = atpDay * tb.MixAmino / 1000 / Budget.AtpPerAminoPair;
            use[S.Glucose] += glu + an; use[S.FattyAcid] += fa; use[S.Lactate] += lac - 2 * an; use[S.AminoAcid] += 2 * aa2;
            use[S.O2] += 6 * glu + 23 * fa + 3 * lac + 6 * aa2;
            use[S.CO2] -= 6 * glu + 16 * fa + 3 * lac + 5 * aa2;
            use[S.Water] -= 6 * glu + 16 * fa + 3 * lac + 5 * aa2;
            use[S.Urea] -= aa2;
            return glu * Budget.AtpPerGlucose + an * Budget.AtpPerGlucoseAnaerobic + fa * Budget.AtpPerFattyAcid + lac * Budget.AtpPerLactate + aa2 * Budget.AtpPerAminoPair;
        }

        /// <summary>Whole-body matter residual per substance per day: interface net inflow - net use. Zero (within rounding) = balanced.</summary>
        public long Residual(int s) => Interface[s] - BodyUse[s];

        public string Describe(Registry reg)
        {
            var sb = new StringBuilder();
            sb.AppendLine("PAPER BUDGET (per day, at rest)");
            sb.AppendLine("Matter, whole body: substance | interface net in | used by cells (consumed - produced) | residual");
            for (int s = 0; s < S.Count - 1; s++) sb.AppendLine($"  {S.Names[s],-10} {Interface[s],14} {BodyUse[s],14} {Residual(s),10}");
            sb.AppendLine("Matter by compartment (consumed - produced by resident cells; blood = -1):");
            foreach (var kv in UseByComp)
            {
                sb.Append($"  {(kv.Key < 0 ? "Blood" : reg.CompBudgets[kv.Key].Name),-9}");
                foreach (int s in new[] { S.O2, S.CO2, S.Water, S.Glucose, S.AminoAcid, S.FattyAcid, S.Urea }) sb.Append($" {S.Names[s]}={kv.Value[s]}");
                sb.AppendLine();
            }
            sb.AppendLine("Energy by type: ATP spent/day, ATP made/day by fuel mix, share of body");
            foreach (var kv in AtpByType) sb.AppendLine($"  {reg.TypeBudgets[kv.Key].Name,-15} {kv.Value,14} {AtpMadeByType[kv.Key],14} {kv.Value * 1000 / Math.Max(1, TotalAtp),5} permille");
            sb.AppendLine("Energy by compartment share (permille):");
            foreach (var kv in AtpByComp) sb.AppendLine($"  {(kv.Key < 0 ? "Blood" : reg.CompBudgets[kv.Key].Name),-9} {kv.Value * 1000 / Math.Max(1, TotalAtp),5}");
            sb.AppendLine("Cell numbers: births needed per day (x1000)");
            foreach (var kv in BirthsPerDay) if (kv.Value > 0) sb.AppendLine($"  {reg.TypeBudgets[kv.Key].Name,-15} {kv.Value,8}");
            return sb.ToString();
        }
    }
}
