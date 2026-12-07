using System;

namespace Cell.Sim
{
    /// <summary>Designed numbers for one cell type (same id as its <see cref="ICellType"/> file). Lives only in budget files.</summary>
    public sealed class TypeBudget
    {
        public int Id;
        public string Name;
        public string Family;
        /// <summary>Adult placement: pairs (compartment id, count).</summary>
        public int[] Place = Array.Empty<int>();
        /// <summary>Passive ATP upkeep per tick (spent every tick before any action).</summary>
        public int Upkeep;
        /// <summary>Designed ATP per tick spent on actions at rest (paper budget only; actual costs come from rules).</summary>
        public int ActionAtp;
        /// <summary>Structural body: amino acids and fatty acids.</summary>
        public int BodyAA, BodyFA;
        /// <summary>Lifespan in ticks; 0 = no death by age. Each cell gets +-LifespanJitterPermille at birth.</summary>
        public int LifespanTicks;
        /// <summary>Resting fuel mix, permille of ATP made: aerobic glucose, fatty acid, lactate, amino acid, anaerobic glycolysis. Sum 1000 (or all 0).</summary>
        public int MixGlucose, MixFat, MixLactate, MixAmino, MixAnaerobic;
        /// <summary>Body amino acids worn per day (body AA -> free AA; the cell must rebuild).</summary>
        public int TurnoverAAPerDay;
        /// <summary>Passive cell-pool exchange: cell-side volumes per substance (0 = no exchange) and rate per 1024 per tick.</summary>
        public int VolO2, VolCO2, VolWater, VolUrea, VolLactate, ExRate = 512;
        /// <summary>Need thresholds (0 = need not checked). Nutrition: body permille below which nutrition is critical.</summary>
        public int AtpCrit, O2Crit, WaterCrit, CO2Crit, LactateCrit, UreaCrit, NutCritPermille, IntegrityCrit;
        /// <summary>Starting free inventory (slot, amount pairs) at fixture build; body is set from BodyAA/BodyFA.</summary>
        public int[] Start = Array.Empty<int>();
        /// <summary>Cell-number budget: max divisions (or differentiation events) per cell per day the type can sustain; burst size for Differentiate.</summary>
        public int DivisionsPerDayCap, Burst;
        /// <summary>Light types only: when the signal channel (ActivateOnSignal = channel + 1; 0 = never) in the cell's pool reaches
        /// ActivateLevel, the light cell turns into ActivateType (a rule-evaluating type), counted as differentiation (platelet at a wound).</summary>
        public int ActivateOnSignal, ActivateLevel, ActivateType;

        public int Count { get { int n = 0; for (int i = 1; i < Place.Length; i += 2) n += Place[i]; return n; } }
    }

    /// <summary>Designed numbers for one compartment (same id as its <see cref="ICompartment"/> file).</summary>
    public sealed class CompBudget
    {
        public int Id;
        public string Name;
        /// <summary>Pool volumes (volume units). Trunks have TissueVol 0. ExteriorVol for lumen/maternal/dish pools.</summary>
        public long BloodVol, TissueVol, ExteriorVol;
        /// <summary>Systemic organs: share of cardiac output, permille, at the designed vessel-lining count.</summary>
        public int VesselShare;
        /// <summary>Capillary-tissue exchange rate per 1024 per tick at the designed vessel-lining count.</summary>
        public int CapRate = 256;
        /// <summary>H1 (frozen-core change, fix agent H): share of this compartment's capillary rate, per 1024, at which red cells unload
        /// O2 to its tissue (A11). 1024 (default) = the full rate, as before. The kidney sets it low so its tissue O2 is limited by red-cell
        /// delivery (the Epo sensor) while CO2, fuel and water still exchange at the full CapRate.</summary>
        public int RedCellO2Rate1024 = 1024;
        /// <summary>Designed vessel-lining cells (0 = exchange not scaled by vessel count).</summary>
        public int DesignVessels;
        /// <summary>Structural capacity in cells for the Crowding signal (crowding = cells*1000/capacity).</summary>
        public int Capacity = 100;
        /// <summary>Starting amounts (substance, amount pairs) in the blood/capillary pool, the tissue pool and the exterior pool.</summary>
        public long[] BloodStart = Array.Empty<long>(), TissueStart = Array.Empty<long>(), ExteriorStart = Array.Empty<long>();
        /// <summary>Embryo/dish: tissue-tissue link exchange rate per 1024.</summary>
        public int LinkRate = 128;
    }
}
