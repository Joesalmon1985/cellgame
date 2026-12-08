using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>The six live needs (decision W8), numbered as the kernel's <see cref="Cause"/>.</summary>
    public enum Need : byte { None = 0, Energy = 1, Oxygen = 2, Nutrition = 3, Hydration = 4, Waste = 5, Integrity = 6 }

    public enum Mood : byte { Content = 0, Uneasy = 1, Distressed = 2 }

    /// <summary>Raw kernel values a creature's needs are judged on (one cell, or anything else with the same needs).</summary>
    public struct NeedValues
    {
        public int Atp, O2, BodyPermille, Water, CO2, Lactate, Urea, DamageSignal, Damage;
    }

    /// <summary>Critical and design ("normal") levels per need, from a type budget.</summary>
    public struct NeedLevels
    {
        public int AtpCrit, O2Crit, NutCrit, WaterCrit, CO2Crit, LactateCrit, UreaCrit, IntegrityCrit;
        public int AtpNorm, O2Norm, WaterNorm, CO2Norm, LactateNorm, UreaNorm;
        public bool AtpIsUpkeep;   // true when the type has no AtpCrit and the upkeep per tick stands in (see Of)

        /// <summary>Levels of a kernel type: the critical levels the kernel checks (TypeBudget.AtpCrit, O2Crit, NutCritPermille,
        /// WaterCrit, CO2Crit, LactateCrit, UreaCrit, IntegrityCrit) and the designed starting inventory (TypeBudget.Start) as the
        /// comfortable level. A type with no AtpCrit is energy-critical in the kernel when it cannot pay its upkeep, so its
        /// upkeep per tick (TypeBudget.Upkeep) stands in as the energy critical level.</summary>
        public static NeedLevels Of(TypeBudget B)
        {
            var l = new NeedLevels
            {
                AtpCrit = B.AtpCrit, O2Crit = B.O2Crit, NutCrit = B.NutCritPermille, WaterCrit = B.WaterCrit,
                CO2Crit = B.CO2Crit, LactateCrit = B.LactateCrit, UreaCrit = B.UreaCrit, IntegrityCrit = B.IntegrityCrit,
            };
            if (l.AtpCrit <= 0 && B.Upkeep > 0) { l.AtpCrit = B.Upkeep; l.AtpIsUpkeep = true; }
            l.AtpNorm = Start(B, S.ATP); l.O2Norm = Start(B, S.O2); l.WaterNorm = Start(B, S.Water);
            l.CO2Norm = Start(B, S.CO2); l.LactateNorm = Start(B, S.Lactate); l.UreaNorm = Start(B, S.Urea);
            return l;
        }

        public static int Start(TypeBudget B, int slot)
        {
            var s = B.Start;
            for (int i = 0; i + 1 < s.Length; i += 2) if (s[i] == slot) return s[i + 1];
            return 0;
        }
    }

    /// <summary>Result of judging one creature's needs. Comfort per need: 1 at or beyond the designed level, 0 at the critical
    /// level, negative past it (-1 = empty or double the critical waste level); needs the kernel does not check for the type
    /// stay at 1.</summary>
    public struct WellbeingResult
    {
        public float Energy, Oxygen, Nutrition, Hydration, Waste, Integrity;
        public float DamageTerm;      // 1 - 3 * CDamage / DamageMax (0 at a third of lethal damage)
        public float Wellbeing;       // min over the six comforts and the damage term, in [-1, 1]
        public Need Worst;            // need with the lowest comfort, None when all are at 1
        public float WorstComfort;
        public Mood Mood;
        public int Checked;           // number of needs the kernel checks for this type

        public float Comfort(Need n)
        {
            switch (n)
            {
                case Need.Energy: return Energy; case Need.Oxygen: return Oxygen; case Need.Nutrition: return Nutrition;
                case Need.Hydration: return Hydration; case Need.Waste: return Waste; case Need.Integrity: return Integrity;
                default: return 1f;
            }
        }
    }

    /// <summary>Wellbeing and mood as a plain function of kernel values (reusable for anything with the six needs, for example
    /// organs later). No invented state: every input is a kernel field, named in <see cref="Read"/>.</summary>
    public static class Wellbeing
    {
        /// <summary>Below this wellbeing a creature is uneasy; below 0 (a need past critical) or with damage it is distressed.</summary>
        public const float UneasyBelow = 0.3f;
        public const int DistressDamage = 100;   // CDamage at or above this (of Budget.DamageMax) = distressed

        /// <summary>Reads one cell's need values: World.Inv (ATP, O2, Water, CO2, Lactate, Urea), World.BodyPermille,
        /// World.PoolSig (Damage signal of the cell's pool, the integrity need) and World.CDamage.</summary>
        public static void Read(World w, int i, out NeedValues v)
        {
            int b = i * World.CS;
            v.Atp = w.Inv[b + S.ATP]; v.O2 = w.Inv[b + S.O2]; v.Water = w.Inv[b + S.Water];
            v.CO2 = w.Inv[b + S.CO2]; v.Lactate = w.Inv[b + S.Lactate]; v.Urea = w.Inv[b + S.Urea];
            var t = w.Reg.TypeById[w.CType[i]];
            v.BodyPermille = t != null && t.B != null && t.B.BodyAA > 0 && t.B.BodyFA > 0 ? w.BodyPermille(i) : 1000;
            v.DamageSignal = w.PoolSig[w.CPool[i] * World.NSig + Sig.Damage];
            v.Damage = w.CDamage[i] - w.WearOf(i);   // LC21: wear is age, not injury (shown by AgeLook)
        }

        /// <summary>Comfort of a need with a lower critical level (more is better).</summary>
        public static float Low(int v, int crit, int norm)
        {
            if (crit <= 0) return 1f;
            if (norm <= crit) norm = crit * 2;
            if (v >= crit) return Mathf.Min(1f, (v - crit) / (float)(norm - crit));
            return -1f + v / (float)crit;                       // 0 at crit, -1 when empty
        }

        /// <summary>Comfort of a need with an upper critical level (less is better: waste, damage signal).</summary>
        public static float High(int v, int crit, int norm)
        {
            if (crit <= 0) return 1f;
            if (norm >= crit) norm = 0;
            if (v <= crit) return Mathf.Min(1f, (crit - v) / (float)(crit - norm));
            return Mathf.Max(-1f, -(v - crit) / (float)crit);   // 0 at crit, -1 at double
        }

        public static WellbeingResult Judge(in NeedValues v, in NeedLevels l)
        {
            var r = new WellbeingResult
            {
                Energy = Low(v.Atp, l.AtpCrit, l.AtpNorm),
                Oxygen = Low(v.O2, l.O2Crit, l.O2Norm),
                Nutrition = Low(v.BodyPermille, l.NutCrit, 1000),
                Hydration = Low(v.Water, l.WaterCrit, l.WaterNorm),
                Waste = Mathf.Min(High(v.CO2, l.CO2Crit, l.CO2Norm), Mathf.Min(High(v.Lactate, l.LactateCrit, l.LactateNorm), High(v.Urea, l.UreaCrit, l.UreaNorm))),
                Integrity = High(v.DamageSignal, l.IntegrityCrit, 0),
                DamageTerm = 1f - 3f * v.Damage / Budget.DamageMax,
            };
            r.Checked = (l.AtpCrit > 0 ? 1 : 0) + (l.O2Crit > 0 ? 1 : 0) + (l.NutCrit > 0 ? 1 : 0) + (l.WaterCrit > 0 ? 1 : 0)
                + (l.CO2Crit > 0 || l.LactateCrit > 0 || l.UreaCrit > 0 ? 1 : 0) + (l.IntegrityCrit > 0 ? 1 : 0);
            r.Worst = Need.None; r.WorstComfort = 1f;
            for (int k = 1; k <= 6; k++)
            {
                float c = r.Comfort((Need)k);
                if (c < r.WorstComfort) { r.WorstComfort = c; r.Worst = (Need)k; }
            }
            r.Wellbeing = Mathf.Max(-1f, Mathf.Min(r.WorstComfort, Mathf.Max(-1f, r.DamageTerm)));
            r.Mood = r.WorstComfort < 0f || v.Damage >= DistressDamage ? Mood.Distressed : r.Wellbeing < UneasyBelow ? Mood.Uneasy : Mood.Content;
            return r;
        }

        /// <summary>Judges one live cell from the kernel (Read + the type's levels).</summary>
        public static WellbeingResult OfCell(World w, int i)
        {
            Read(w, i, out var v);
            var t = w.Reg.TypeById[w.CType[i]];
            var l = t != null && t.B != null ? NeedLevels.Of(t.B) : default;
            return Judge(v, l);
        }

        /// <summary>As <see cref="OfCell"/> with the type's levels already looked up (per-frame use).</summary>
        public static WellbeingResult OfCellWith(World w, int i, in NeedLevels l)
        {
            Read(w, i, out var v);
            return Judge(v, l);
        }
    }
}
