namespace Cell.Sim
{
    /// <summary>EMBRYO budget (owner: agent E; BudgetFile 5). Embryo-only types 30-34, the embryo graph (compartments 20-24,
    /// Graph.Embryo), the maternal supply of S00 and the thresholds of the embryo genome (Rules/EmbryoRules.cs).
    /// Every number here is a design choice for a small embryo (about 200 cells), not a measured human value.
    /// See docs/cellular/EMBRYO.md.</summary>
    [BudgetFile(5)]
    public static partial class Budget
    {
        // ---- ids ----
        public const int TBlastomere = 30, TTrophoblast = 31, TEctoderm = 32, TMesoderm = 33, TEndoderm = 34;
        /// <summary>Outer (surface; Maternal interface), Inner (inner cell mass), and the three germ-layer compartments.</summary>
        public const int CEmbryoOuter = 20, CEmbryoInner = 21, CEmbryoEctoderm = 22, CEmbryoMesoderm = 23, CEmbryoEndoderm = 24;

        // ---- the zygote: the founding cell holds 16 designed bodies, so four rounds of cleavage halve it into 16
        //      blastomeres without growth (cleavage divisions do not grow the embryo) ----
        public const int EmbryoBodyAA = 500, EmbryoBodyFA = 150;
        public const int ZygoteBodies = 16;
        /// <summary>Extra structural amino acids in the zygote so body wear during cleavage cannot leave a cell a few units short of
        /// two bodies (Divide needs exactly two): about 10 per final blastomere.</summary>
        public const int ZygoteWearMargin = 160;

        // ---- the genome's numbers (rules in Rules/EmbryoRules.cs) ----
        /// <summary>A cell burns glucose while its ATP is below this (ATP buffer for division and growth).</summary>
        public const int EmbryoAtpBuffer = 2000;
        /// <summary>ATP cost of one division (Divide also needs two designed bodies and a roomy pool).</summary>
        public const int EmbryoDivideCost = 600;
        /// <summary>Blastomeres at least this old move inward when the outer compartment is full (compaction);
        /// younger blastomeres with a free outer surface become trophoblast.</summary>
        public const int InternaliseAge = 40;
        /// <summary>Inner blastomeres commit to a germ layer at this age, by the Morphogen level of their pool.</summary>
        public const int CommitAge = 240;
        /// <summary>Morphogen level (own pool) at or above which a committing blastomere becomes endoderm / mesoderm; below MesoMorph: ectoderm.</summary>
        public const int EndoMorph = 1500, MesoMorph = 400;
        /// <summary>Morphogen added per Signal action; young trophoblasts emit while their pool is below TrophoMorphCap, young
        /// endoderm progenitors while theirs is below EndoMorphCap (an induction cascade: high, then middle, then none).</summary>
        public const int MorphEmit = 40, TrophoMorphCap = 4000, EndoMorphCap = 1000;
        /// <summary>Endoderm progenitors emit while their own age is below this (their age counts from their blastomere's birth).</summary>
        public const int EndoEmitAge = 900;
        /// <summary>A trophoblast takes a maternal nutrient while it holds less than this and releases all it holds at or above it
        /// (the same threshold both ways, so a small share of a scarce supply is never stranded in the cell).</summary>
        public const int TrophoKeepGlucose = 60, TrophoKeepAmino = 60, TrophoKeepFatty = 20;
        /// <summary>Trophoblasts import a nutrient only while their own (outer) pool is below this concentration (amount*1000/volume):
        /// import follows the embryo's demand, so the embryo holds no large reserve.</summary>
        public const int FluidGlucoseConc = 15000, FluidAminoConc = 8000, FluidFattyConc = 3000;
        /// <summary>Maternal washout per 1024 per tick, by pool substance: the share of each substance in the Maternal pool that the
        /// mother's circulation carries away each tick, so what the embryo does not take does not pile up (CO2, urea and
        /// lactate: all of it). With the supply below, the unused Maternal pool settles near supply * 1024 / washout.</summary>
        public static readonly int[] MaternalWashout1024 = { 64, 1024, 10, 512, 512, 512, 0, 0, 1024, 1024, 512 };
        /// <summary>Only young trophoblasts (own age below this) emit Morphogen: the signal falls as the trophectoderm matures.</summary>
        public const int TrophoEmitAge = 450;
        /// <summary>Trophoblasts grow and divide while their pool's Crowding is below this (permille of Capacity).</summary>
        public const int TrophoCrowding = 3000;
        /// <summary>Body (permille of design) to which a crowded germ-layer progenitor grows to bud off adult daughters.</summary>
        public const int SpecialiseBodyPermille = 12000;
        /// <summary>Demand signal (Em10): progenitors bud only while their layer pool holds at least this much O2 and glucose
        /// (amount x 1000 / volume, as Op.PoolConc).</summary>
        public const int BudMinO2Conc = 15000, BudMinGlucoseConc = 10000;
        /// <summary>Age windows (ticks of the progenitor's own age) in which a germ-layer progenitor makes each adult type
        /// (temporal competence; the last type has no end). Ectoderm: neuron, glia, then skin. Mesoderm: red cell, blood stem
        /// cell, heart muscle (a long window: it needs the largest body), lymphocyte, fibroblast, then vessel lining. Endoderm: alveolar, then gut lining, then liver cell
        /// (if those types exist; otherwise alveolar again).</summary>
        public static readonly int[] EctoWindows = { 0, 1200, 1800 };
        public static readonly int[] MesoWindows = { 0, 600, 900, 1500, 1800, 2100 };
        public static readonly int[] EndoWindows = { 0, 900, 1400 };

        /// <summary>Placenta: passive O2, CO2, water, urea and lactate exchange between the maternal pool and the outer
        /// tissue pool, per 1024 per tick per trophoblast (capped at 1024): trophoblast is the exchange surface.</summary>
        public const int PlacentaConductance = 64;

        // ---- S00 maternal supply: from implantation, every tick into the Maternal exterior pool of the outer compartment ----
        public const int ImplantTick = 90;
        /// <summary>LC3 (Life world): a budded specialist starts as a juvenile with this share (permille) of its type's designed body,
        /// and a cell's upkeep scales with its body below the design (a small cell costs less); it grows by its own maintenance rules.</summary>
        public const int JuvenileBodyPermille = 250;
        public static readonly long[] MaternalPerTick = { 3000, 0, 30000, 800, 400, 120, 0, 0, 0, 0, 2 };   // O2, CO2, Water, Glucose, AA, FA, Glycogen, StoredFat, Urea, Lactate, Mineral
        public const int S00Days = 4;

        /// <summary>Embryo fluid: like interstitial fluid with more O2 (the zygote's first hours run on it).</summary>
        public static long[] EmbryoFluid(long vol) => new long[] { S.O2, 20 * vol, S.CO2, 2 * vol, S.Water, 5000 * vol, S.Glucose, 10 * vol, S.AminoAcid, 6 * vol, S.FattyAcid, 2 * vol, S.Mineral, 5 * vol };

        // ---- compartments ----
        public static readonly CompBudget EmbryoOuter = new CompBudget
        {
            Id = CEmbryoOuter, Name = "EmbryoOuter", BloodVol = 100, TissueVol = 1000, ExteriorVol = 500, Capacity = 16, LinkRate = 512, CapRate = 256,
            BloodStart = new long[] { S.Water, 5000 * 100 }, TissueStart = EmbryoFluid(1000),   // the Maternal pool starts empty: the mother supplies it from implantation
        };
        public static readonly CompBudget EmbryoInner = new CompBudget { Id = CEmbryoInner, Name = "EmbryoInner", TissueVol = 1000, Capacity = 12, LinkRate = 512, TissueStart = EmbryoFluid(1000) };
        public static readonly CompBudget EmbryoEctoderm = new CompBudget { Id = CEmbryoEctoderm, Name = "EmbryoEctoderm", TissueVol = 1000, Capacity = 16, LinkRate = 512, TissueStart = EmbryoFluid(1000) };
        public static readonly CompBudget EmbryoMesoderm = new CompBudget { Id = CEmbryoMesoderm, Name = "EmbryoMesoderm", TissueVol = 1000, Capacity = 16, LinkRate = 512, TissueStart = EmbryoFluid(1000) };
        public static readonly CompBudget EmbryoEndoderm = new CompBudget { Id = CEmbryoEndoderm, Name = "EmbryoEndoderm", TissueVol = 1000, Capacity = 16, LinkRate = 512, TissueStart = EmbryoFluid(1000) };

        // ---- types ----
        static TypeBudget EmbryoCell(int id, string name) => new TypeBudget
        {
            Id = id, Name = name, Family = "Embryo",
            Upkeep = 4, ActionAtp = 2, BodyAA = EmbryoBodyAA, BodyFA = EmbryoBodyFA, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 10,
            VolO2 = 30, VolCO2 = 20, VolWater = 1, VolUrea = 20, VolLactate = 20, ExRate = 512,
            O2Crit = 5, WaterCrit = 2500, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.ATP, 600, S.Glucose, 20, S.O2, 300, S.Water, 5000 },
        };

        /// <summary>The founding cell (zygote) and its cleavage daughters. Start = the zygote: 16 bodies, an ATP and fuel store.</summary>
        public static readonly TypeBudget Blastomere = new TypeBudget
        {
            Id = TBlastomere, Name = "Blastomere", Family = "Embryo",
            Upkeep = 4, ActionAtp = 2, BodyAA = EmbryoBodyAA, BodyFA = EmbryoBodyFA, LifespanTicks = 0,
            MixGlucose = 1000, TurnoverAAPerDay = 10,
            VolO2 = 30, VolCO2 = 20, VolWater = 1, VolUrea = 20, VolLactate = 20, ExRate = 512,
            O2Crit = 5, WaterCrit = 2500, CO2Crit = 2000, LactateCrit = 4000, UreaCrit = 2000, NutCritPermille = 800,
            Start = new[] { S.BodyAA, (ZygoteBodies - 1) * EmbryoBodyAA + ZygoteWearMargin, S.BodyFA, (ZygoteBodies - 1) * EmbryoBodyFA,
                S.ATP, 2000, S.Glucose, 1200, S.O2, 600, S.Water, 5000 * ZygoteBodies, S.AminoAcid, 200, S.FattyAcid, 60 },
        };
        public static readonly TypeBudget Trophoblast = EmbryoCell(TTrophoblast, "Trophoblast");
        public static readonly TypeBudget Ectoderm = EmbryoCell(TEctoderm, "Ectoderm");
        public static readonly TypeBudget Mesoderm = EmbryoCell(TMesoderm, "Mesoderm");
        public static readonly TypeBudget Endoderm = EmbryoCell(TEndoderm, "Endoderm");
    }
}
