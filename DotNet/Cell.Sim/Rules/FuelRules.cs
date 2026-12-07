namespace Cell.Sim.Rules
{
    /// <summary>Fuel loop genome entries (owner: agent B; rule ids 200-299; RuleSet 2). Gut lining, liver cell, fat cell,
    /// skeletal muscle and beta cell. Every threshold is a constant in BudgetFuel.cs. Conditions read only the cell and
    /// its own pool. Each type file lists the order; LOOP_B_FUEL.md explains it.
    /// Pattern per type: energy first (burn when ATP is low), then body upkeep, then the organ's work, then a top-up burn.</summary>
    [RuleSet(2)]
    public sealed class FuelRules : IRuleSet
    {
        // ---- burning (one rule per type tier: the ATP threshold scales with the type's upkeep) ----
        public const int GutBurnAmino = 200, GutBurnGlucose = 201, GutBurnFat = 202, GutTopUp = 203;
        public const int LiverBurnGlucoseFed = 204, LiverBurnAmino = 205, LiverBurnFat = 206, LiverBurnGlucose = 207, LiverTopUpFat = 208, LiverTopUpGlucose = 209;
        public const int MuscleBurnGlucoseFed = 210, MuscleBurnFat = 211, MuscleBurnGlucose = 212, MuscleGlycolysis = 213, MuscleUseGlycogen = 214, MuscleTopUpFat = 215, MuscleTopUpGlucose = 216;
        public const int FatBurnFat = 218, FatBurnGlucose = 219, FatOwnLipolysis = 220;
        public const int BetaBurnGlucose = 222, BetaTopUp = 223;

        // ---- gut lining: lumen -> cell -> gut capillary ----
        public const int GutExportGlucose = 230, GutExportAmino = 231, GutExportFatty = 232, GutExportWater = 233,
            GutLumenWater = 234, GutLumenGlucose = 235, GutLumenAmino = 236, GutLumenFatty = 237,
            GutPoolAmino = 238, GutPoolFatty = 239, GutPoolGlucose = 240, GutFeedLumen = 241, GutFeedPool = 242, GutFeedFat = 243, GutLumenAminoGrow = 244, GutLumenFattyGrow = 225;
        /// <summary>J1: gut lining in the older part of its life (age >= Budget.GutPrimeAge) builds its body up to twice design
        /// whatever the crowding, so it is ready to divide the moment a neighbour dies. Division itself stays gated by crowding
        /// (CoreRules.DivideWhenRoomy).</summary>
        public const int GutPrimeAA = 226, GutPrimeFA = 227;

        // ---- liver ----
        public const int LiverExportGlucose = 245, LiverReleaseGlycogen = 246, LiverGluconeo = 247, LiverStoreGlycogen = 248,
            LiverTakeGlucose = 249, LiverTakeAmino = 250, LiverTakeFatty = 251, LiverTakeLactate = 252, LiverCori = 253, LiverUseGlycogen = 254;

        // ---- skeletal muscle ----
        public const int MuscleTakeFatty = 255, MuscleTakeGlucose = 256, MuscleTakeGlucoseFed = 257, MuscleStoreGlycogen = 258,
            MuscleContractDemand = 259, MuscleContractDriven = 260, MuscleContractRest = 261, MuscleFastLactate = 262, MuscleFastGlycogen = 263;

        // ---- fat cell ----
        public const int FatExportFatty = 265, FatLipolysis = 266, FatStore = 267, FatTakeFatty = 268, FatTakeGlucose = 269;

        // ---- beta cell ----
        public const int BetaTakeGlucose = 272, BetaSecreteInsulin = 273, BetaSecreteBasal = 274;
        public const int LiverBurnGlucoseSmall = 291, LiverFeedGlucose = 292, LiverCoriFast = 293, MuscleBurnSmall = 217;
        /// <summary>G13: fasting gluconeogenesis from the liver's own ketone lactate while its tissue glucose is below the second
        /// release ceiling (placed before ketone export, so the liver makes glucose first and exports the rest).</summary>
        public const int LiverCoriLowGlu = 294;
        /// <summary>G14: beta cells burn and take fatty acid when short of glucose (fasting), so insulin sensing survives a fast.</summary>
        public const int BetaBurnFat = 295, BetaTakeFatty = 296;
        /// <summary>G16: fasting ketone stand-in at twice the quantum, gated by O2 headroom for the full quantum (see G9).</summary>
        public const int LiverKetoBig = 297;
        /// <summary>G17: fat cells export fatty acid up to a higher tissue level once Insulin is low (a fast), so fat release is
        /// stronger in a fast than overnight.</summary>
        public const int FatExportFattyFast = 298;
        /// <summary>LC17 (Life world only): fat cells read Fed/Unfed against Budget.LifeFatInsulinFed (the adult threshold, 500, is never
        /// reached in fat tissue, so the adult fixture never stores fat); the liver deaminates surplus amino acids (to glucose and urea)
        /// whenever its tissue holds more than Budget.LifeAminoExcessConc, not only in fasting.</summary>
        public const int LifeFatLipolysis = 277, LifeFatExportFatty = 278, LifeFatStore = 279, LifeFatTakeFatty = 280, LifeLiverDeaminate = 281, LifeFatKeepReserve = 282;
        public const int LiverKeto = 284, LiverTakeFattyKeto = 285, LiverExportKetone = 286, LiverExportGlucoseLow = 287, LiverReleaseGlycogenLow = 288;
        public const int LiverReleaseGlycogenFast = 289, LiverReleaseGlycogenCounter = 290, BetaSecreteMid = 275, BetaSecreteTrickle = 276;

        static Cond AtpLt(int v) => Cond.Lt(Op.CellSlot, S.ATP, v);
        static Cond Fed => Cond.Ge(Op.PoolSignal, Sig.Insulin, Budget.FuelInsulinFed);
        static Cond Unfed => Cond.Lt(Op.PoolSignal, Sig.Insulin, Budget.FuelInsulinFed);
        static Cond GluAtLeast(int v) => Cond.Ge(Op.PoolConc, S.Glucose, v);
        static Cond GluBelow(int v) => Cond.Lt(Op.PoolConc, S.Glucose, v);
        static Cond Low => Cond.Lt(Op.PoolSignal, Sig.Insulin, Budget.FuelInsulinBasal);
        /// <summary>G1: beta cells read their capillary blood (PairedConc), not their tissue pool, which lags and runs low.</summary>
        static Cond BetaSense(int v) => Cond.Ge(Op.PairedConc, S.Glucose, v);
        static Cond InsBelow(int v) => Cond.Lt(Op.PoolSignal, Sig.Insulin, v);

        static Rule Burn(int id, string name, int recipe, int q, params Cond[] c) => new Rule { Id = id, Name = name, Fn = Fn.Metabolise, Recipe = recipe, Quantum = q, Conds = c };
        static Rule Recipe(int id, string name, int recipe, int q, params Cond[] c) => new Rule { Id = id, Name = name, Fn = Fn.Store, Recipe = recipe, Quantum = q, Conds = c };
        static Rule Take(int id, string name, int slot, Target from, int q, int cost, params Cond[] c) => new Rule { Id = id, Name = name, Fn = Fn.Absorb, Slot = slot, Target = from, Quantum = q, AtpCost = cost, Conds = c };
        static Rule Give(int id, string name, int slot, Target to, int q, int cost, params Cond[] c) => new Rule { Id = id, Name = name, Fn = Fn.Transport, Slot = slot, Target = to, Quantum = q, AtpCost = cost, Conds = c };
        static Rule Contract(int id, string name, int q, int cost, params Cond[] c) => new Rule { Id = id, Name = name, Fn = Fn.Move, Target = Target.OwnPool, Quantum = q, AtpCost = cost, Conds = c };

        public void Define(RuleTable t)
        {
            // ===== Gut lining (upkeep 130; mix amino 50 %, glucose 30 %, fat 20 %) =====
            t.Add(Burn(GutBurnAmino, "GutBurnAmino", Budget.RAminoOx, 20, AtpLt(400), Fed));
            t.Add(Burn(GutBurnGlucose, "GutBurnGlucose", Budget.RAerobicGlucose, 20, AtpLt(400)));
            t.Add(Burn(GutBurnFat, "GutBurnFat", Budget.RFatOx, 5, AtpLt(400)));
            t.Add(Burn(GutTopUp, "GutTopUp", Budget.RAminoOx, 20, AtpLt(900), Fed));
            t.Add(Take(GutFeedLumen, "GutFeedLumen", S.Glucose, Target.Exterior, 100, 1, AtpLt(400), Cond.Lt(Op.CellSlot, S.Glucose, 20)));
            t.Add(Take(GutFeedFat, "GutFeedFat", S.FattyAcid, Target.OwnPool, 30, 1, AtpLt(400), Cond.Lt(Op.CellSlot, S.FattyAcid, 5)));
            t.Add(Take(GutFeedPool, "GutFeedPool", S.Glucose, Target.OwnPool, 40, 1, AtpLt(400), GluAtLeast(Budget.GutGlucoseFloor)));
            t.Add(Give(GutExportGlucose, "GutExportGlucose", S.Glucose, Target.PairedPool, Budget.GutGlucoseQuantum, 2, Cond.Ge(Op.CellSlot, S.Glucose, Budget.GutGlucoseQuantum)));
            t.Add(Give(GutExportAmino, "GutExportAmino", S.AminoAcid, Target.PairedPool, 400, 2, Cond.Ge(Op.CellSlot, S.AminoAcid, 400)));
            t.Add(Give(GutExportFatty, "GutExportFatty", S.FattyAcid, Target.PairedPool, 200, 2, Cond.Ge(Op.CellSlot, S.FattyAcid, 200)));
            t.Add(Give(GutExportWater, "GutExportWater", S.Water, Target.PairedPool, 40000, 1, Cond.Ge(Op.CellSlot, S.Water, 290000)));
            t.Add(Take(GutLumenWater, "GutLumenWater", S.Water, Target.Exterior, 40000, 1, Cond.Lt(Op.CellSlot, S.Water, 290000)));
            t.Add(Take(GutLumenGlucose, "GutLumenGlucose", S.Glucose, Target.Exterior, Budget.GutGlucoseQuantum, 3, Cond.Lt(Op.CellSlot, S.Glucose, Budget.GutGlucoseQuantum), Cond.Lt(Op.PairedConc, S.Glucose, Budget.GutGlucoseBloodMax)));   // G4: absorption paced by the gut capillary
            t.Add(Take(GutLumenAmino, "GutLumenAmino", S.AminoAcid, Target.Exterior, 400, 3, Cond.Lt(Op.CellSlot, S.AminoAcid, 400)));
            t.Add(Take(GutLumenFatty, "GutLumenFatty", S.FattyAcid, Target.Exterior, 200, 3, Cond.Lt(Op.CellSlot, S.FattyAcid, 200)));
            t.Add(Take(GutLumenAminoGrow, "GutLumenAminoGrow", S.AminoAcid, Target.Exterior, 200, 3, Cond.Lt(Op.BodyPermille, 1, 2000), Cond.Lt(Op.CellSlot, S.AminoAcid, 100)));
            t.Add(Take(GutLumenFattyGrow, "GutLumenFattyGrow", S.FattyAcid, Target.Exterior, 100, 3, Cond.Lt(Op.BodyPermille, 2, 2000), Cond.Lt(Op.CellSlot, S.FattyAcid, 20)));
            t.Add(new Rule { Id = GutPrimeAA, Name = "GutPrimeAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 2000), Cond.Ge(Op.Age, 0, Budget.GutPrimeAge) } });
            t.Add(new Rule { Id = GutPrimeFA, Name = "GutPrimeFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 10, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 2000), Cond.Ge(Op.Age, 0, Budget.GutPrimeAge) } });
            t.Add(Take(GutPoolAmino, "GutPoolAmino", S.AminoAcid, Target.OwnPool, 100, 2, Cond.Lt(Op.CellSlot, S.AminoAcid, 200), Cond.Ge(Op.PoolConc, S.AminoAcid, 200)));
            t.Add(Take(GutPoolFatty, "GutPoolFatty", S.FattyAcid, Target.OwnPool, 30, 2, Cond.Lt(Op.CellSlot, S.FattyAcid, 10)));
            t.Add(Take(GutPoolGlucose, "GutPoolGlucose", S.Glucose, Target.OwnPool, 20, 2, Cond.Lt(Op.CellSlot, S.Glucose, 20), GluAtLeast(Budget.FuelGlucoseUptakeFloor)));

            // ===== Liver cell (upkeep 2300; mix fat 50 %, amino 30 %, glucose 20 %). A full burn yields about twice the upkeep;
            // a partial burn uses up the small stock and then falls through. Takes of fat and amino acids come before the
            // glucose work so a releasing liver still feeds itself. =====
            t.Add(Burn(LiverBurnGlucoseFed, "LiverBurnGlucoseFed", Budget.RAerobicGlucose, 300, AtpLt(7000), Fed));   // fed liver pool O2 is high; quantum 1800 O2
            // I9: liver burn and uptake quanta doubled so fuelling leaves ticks for glucose export (one action per tick)
            t.Add(Burn(LiverBurnAmino, "LiverBurnAmino", Budget.RAminoOx, 400, AtpLt(7000), Cond.Ge(Op.CellSlot, S.O2, 400 * 6 + 120)));   // G5: O2 headroom (n = min(q, AA/2) still skips an empty cell)
            t.Add(Recipe(LiverUseGlycogen, "LiverUseGlycogen", Budget.RGlycogenRelease, 600, AtpLt(6000), Cond.Lt(Op.CellSlot, S.Glucose, 300)));   // G6: 300 at ATP < 4000 starved a fed liver cell with no fat or amino acid
            t.Add(Burn(LiverBurnFat, "LiverBurnFat", Budget.RFatOx, 160, AtpLt(7000), Cond.Ge(Op.CellSlot, S.O2, 160 * 23 + 120)));
            t.Add(Burn(LiverBurnGlucose, "LiverBurnGlucose", Budget.RAerobicGlucose, 300, AtpLt(7000), Cond.Ge(Op.CellSlot, S.O2, 300 * 6 + 120)));
            t.Add(Burn(LiverBurnGlucoseSmall, "LiverBurnGlucoseSmall", Budget.RAerobicGlucose, 80, AtpLt(4000), Cond.Ge(Op.CellSlot, S.O2, 80 * 6 + 120)));
            t.Add(Burn(LiverTopUpFat, "LiverTopUpFat", Budget.RFatOx, 80, AtpLt(12000), Cond.Ge(Op.CellSlot, S.O2, 80 * 23 + 1000)));
            t.Add(Burn(LiverTopUpGlucose, "LiverTopUpGlucose", Budget.RAerobicGlucose, 300, AtpLt(12000), Cond.Ge(Op.CellSlot, S.O2, 300 * 6 + 1000)));
            t.Add(Take(LiverFeedGlucose, "LiverFeedGlucose", S.Glucose, Target.OwnPool, 600, 2, AtpLt(6000), Cond.Lt(Op.CellSlot, S.Glucose, 300)));   // G6: a liver cell without glycogen (LiverUseGlycogen failed) feeds on pool glucose below the take level
            t.Add(Take(LiverTakeAmino, "LiverTakeAmino", S.AminoAcid, Target.OwnPool, 1000, 4, Cond.Lt(Op.CellSlot, S.AminoAcid, 400), Cond.Ge(Op.PoolConc, S.AminoAcid, 2000)));
            t.Add(Take(LiverTakeFatty, "LiverTakeFatty", S.FattyAcid, Target.OwnPool, 400, 4, Cond.Lt(Op.CellSlot, S.FattyAcid, 160)));
            // Cori (exertion lactate -> glucose) only at or above FuelCoriLactate, above the ketone target; in fasting, lactate is the circulating ketone stand-in (B14)
            t.Add(Take(LiverTakeLactate, "LiverTakeLactate", S.Lactate, Target.OwnPool, 200, 2, Cond.Ge(Op.PoolConc, S.Lactate, Budget.FuelCoriLactate)));
            t.Add(Give(LiverExportKetone, "LiverExportKetone", S.Lactate, Target.OwnPool, 5 * Budget.FuelKetoQuantum, 2, Low, Cond.Ge(Op.CellSlot, S.Lactate, Budget.FuelKetoExportMin)));   // G7: not the lactate a liver cell takes up passively from its pool
            t.Add(Take(LiverTakeFattyKeto, "LiverTakeFattyKeto", S.FattyAcid, Target.OwnPool, 4 * Budget.FuelKetoQuantum, 4, Low, Cond.Lt(Op.CellSlot, S.FattyAcid, Budget.FuelKetoQuantum / 2)));   // G3: alongside glycogen release once Insulin is low
            t.Add(Burn(LiverKetoBig, "LiverKetoBig", Budget.RKetoStandIn, 2 * Budget.FuelKetoQuantum, Low, Cond.Ge(Op.CellSlot, S.O2, 2 * Budget.FuelKetoQuantum * 8 + 120)));   // G16
            t.Add(Burn(LiverKeto, "LiverKeto", Budget.RKetoStandIn, Budget.FuelKetoQuantum, Low, Cond.Lt(Op.PoolConc, S.Lactate, Budget.FuelKetoTarget)));
            t.Add(Recipe(LiverCori, "LiverCori", Budget.RGluconeoLactate, 100, Cond.Ge(Op.CellSlot, S.Lactate, 200), Cond.Ge(Op.PoolConc, S.Lactate, Budget.FuelCoriLactate)));   // I8: passive lactate no longer drives Cori
            // G2: release graded by how low Insulin is (three quanta), each up to a ceiling of the liver's own tissue glucose (its output
            // leaves with the liver blood flow, so the ceiling bounds the output rate and damps the insulin loop)
            t.Add(Give(LiverExportGlucose, "LiverExportGlucose", S.Glucose, Target.OwnPool, Budget.FuelLiverExportQ, 4, InsBelow(Budget.FuelInsulinRelease1), Cond.Ge(Op.CellSlot, S.Glucose, 200)));
            t.Add(Recipe(LiverReleaseGlycogenFast, "LiverReleaseGlycogenFast", Budget.RGlycogenRelease, Budget.FuelLiverReleaseQ3, InsBelow(Budget.FuelInsulinRelease3), GluBelow(Budget.FuelLiverCeiling3)));
            t.Add(Recipe(LiverReleaseGlycogen, "LiverReleaseGlycogen", Budget.RGlycogenRelease, Budget.FuelLiverReleaseQ2, InsBelow(Budget.FuelInsulinRelease2), GluBelow(Budget.FuelLiverCeiling2)));
            t.Add(Recipe(LiverReleaseGlycogenLow, "LiverReleaseGlycogenLow", Budget.RGlycogenRelease, Budget.FuelLiverReleaseQ1, InsBelow(Budget.FuelInsulinRelease1), GluBelow(Budget.FuelLiverCeiling1)));
            // counter-regulation (B18, G2): low own tissue glucose exports and releases (quantum Q2) even while Insulin is still decaying
            t.Add(Give(LiverExportGlucoseLow, "LiverExportGlucoseLow", S.Glucose, Target.OwnPool, Budget.FuelLiverExportQ, 4, GluBelow(Budget.FuelLiverCounterGlu), Cond.Ge(Op.CellSlot, S.Glucose, 200)));
            t.Add(Recipe(LiverReleaseGlycogenCounter, "LiverReleaseGlycogenCounter", Budget.RGlycogenRelease, Budget.FuelLiverReleaseQ2, GluBelow(Budget.FuelLiverCounterGlu)));
            // G11: fasting gluconeogenesis from lactate in larger actions; it runs only when no release tier acts (glycogen gone or
            // Insulin not low) and, through LiverKeto's target, only once the liver pool holds the ketone stand-in for the brain
            t.Add(Recipe(LiverCoriLowGlu, "LiverCoriLowGlu", Budget.RGluconeoLactate, Budget.FuelCoriFastQuantum, GluBelow(Budget.FuelLiverCeiling2), Cond.Ge(Op.CellSlot, S.Lactate, Budget.FuelCoriFastQuantum)));   // G13
            t.Add(Recipe(LiverCoriFast, "LiverCoriFast", Budget.RGluconeoLactate, Budget.FuelCoriFastQuantum, Low, Cond.Ge(Op.CellSlot, S.Lactate, 2 * Budget.FuelCoriFastQuantum)));
            t.Add(Recipe(LiverGluconeo, "LiverGluconeo", Budget.RGluconeoAmino, 100, Low, Cond.Ge(Op.CellSlot, S.AminoAcid, 100)));
            t.Add(Recipe(LiverStoreGlycogen, "LiverStoreGlycogen", Budget.RGlycogenStore, 1200, Fed, Cond.Lt(Op.CellSlot, S.Glycogen, Budget.LiverGlycogenCap)));
            t.Add(Take(LiverTakeGlucose, "LiverTakeGlucose", S.Glucose, Target.OwnPool, 1200, 4, GluAtLeast(Budget.FuelGlucoseTake), Cond.Lt(Op.CellSlot, S.Glucose, 1200)));

            // ===== Skeletal muscle (upkeep 1350; mix fat 70 %, glucose 30 %). Fed: glucose first; otherwise fat first. =====
            t.Add(Burn(MuscleBurnGlucoseFed, "MuscleBurnGlucoseFed", Budget.RAerobicGlucose, 150, AtpLt(4000), Fed));
            t.Add(Burn(MuscleBurnFat, "MuscleBurnFat", Budget.RFatOx, 50, AtpLt(4000), Cond.Ge(Op.CellSlot, S.O2, 50 * 23 + 100)));
            t.Add(Burn(MuscleBurnGlucose, "MuscleBurnGlucose", Budget.RAerobicGlucose, 150, AtpLt(4000), Cond.Ge(Op.CellSlot, S.O2, 150 * 6 + 100)));
            t.Add(Burn(MuscleBurnSmall, "MuscleBurnSmall", Budget.RAerobicGlucose, 40, AtpLt(2000), Cond.Ge(Op.CellSlot, S.O2, 40 * 6 + 100)));
            t.Add(Burn(MuscleGlycolysis, "MuscleGlycolysis", Budget.RGlycolysis, 100, AtpLt(4000), Cond.Lt(Op.CellSlot, S.O2, 700)));
            t.Add(Recipe(MuscleUseGlycogen, "MuscleUseGlycogen", Budget.RGlycogenRelease, 150, AtpLt(4000)));
            t.Add(Burn(MuscleTopUpFat, "MuscleTopUpFat", Budget.RFatOx, 50, AtpLt(7000), Cond.Ge(Op.CellSlot, S.O2, 50 * 23 + 600)));
            t.Add(Burn(MuscleTopUpGlucose, "MuscleTopUpGlucose", Budget.RAerobicGlucose, 150, AtpLt(7000), Cond.Ge(Op.CellSlot, S.O2, 150 * 6 + 600)));
            t.Add(Take(MuscleTakeFatty, "MuscleTakeFatty", S.FattyAcid, Target.OwnPool, 150, 4, Cond.Lt(Op.CellSlot, S.FattyAcid, 50), Cond.Lt(Op.PoolSignal, Sig.Insulin, Budget.FuelInsulinFed)));   // I7: insulin suppresses fat uptake
            t.Add(Take(MuscleTakeGlucose, "MuscleTakeGlucose", S.Glucose, Target.OwnPool, 150, 4, Cond.Lt(Op.CellSlot, S.Glucose, 150), GluAtLeast(Budget.FuelGlucoseUptakeFloor)));
            t.Add(Take(MuscleTakeGlucoseFed, "MuscleTakeGlucoseFed", S.Glucose, Target.OwnPool, 300, 4, GluAtLeast(Budget.FuelGlucoseBasal), Cond.Lt(Op.CellSlot, S.Glucose, 300)));
            t.Add(Recipe(MuscleStoreGlycogen, "MuscleStoreGlycogen", Budget.RGlycogenStore, 200, Fed, Cond.Lt(Op.CellSlot, S.Glycogen, Budget.MuscleGlycogenCap)));
            // Fasting (Insulin below basal): glycogen -> lactate for the liver's Cori recipe, throttled by the pool's lactate.
            t.Add(Burn(MuscleFastLactate, "MuscleFastLactate", Budget.RGlycolysis, Budget.MuscleFastQuantum, Low, Cond.Lt(Op.PoolConc, S.Lactate, Budget.FuelCoriLactate + 2000)));
            t.Add(Recipe(MuscleFastGlycogen, "MuscleFastGlycogen", Budget.RGlycogenRelease, Budget.MuscleFastQuantum, Low, Cond.Lt(Op.PoolConc, S.Lactate, Budget.FuelCoriLactate + 2000)));
            { var cd = Contract(MuscleContractDemand, "MuscleContractDemand", 50, 600, Cond.Ge(Op.PoolSignal, Sig.Demand, 1), Cond.Ge(Op.CellSlot, S.ATP, 1000)); cd.ByRecipe = Budget.RGlycolysis; cd.ByQuantum = Budget.MuscleWorkLactateQuantum; t.Add(cd); }   // G26: exertion makes lactate (R32 by-product)
            t.Add(Contract(MuscleContractDriven, "MuscleContractDriven", 20, 200, Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.MuscleDriveLevel), Cond.Ge(Op.CellSlot, S.ATP, 1000)));
            t.Add(Contract(MuscleContractRest, "MuscleContractRest", 10, 100, Cond.Ge(Op.CellSlot, S.ATP, 1000)));

            // ===== Fat cell (upkeep 35; mix fat 70 %, glucose 30 %). Fed (Insulin): take and store fat. Unfed: lipolysis
            // (up to 60 free fatty acids held) and export while the pool is short of fatty acid. =====
            t.Add(Burn(FatBurnFat, "FatBurnFat", Budget.RFatOx, 2, AtpLt(200)));
            t.Add(Burn(FatBurnGlucose, "FatBurnGlucose", Budget.RAerobicGlucose, 4, AtpLt(200)));
            t.Add(Recipe(FatLipolysis, "FatLipolysis", Budget.RFatRelease, Budget.FatReleaseQuantum, Unfed, Cond.Lt(Op.CellSlot, S.FattyAcid, Budget.FatReleaseQuantum)));
            t.Add(Recipe(FatOwnLipolysis, "FatOwnLipolysis", Budget.RFatRelease, 10, AtpLt(200), Cond.Lt(Op.CellSlot, S.FattyAcid, 2)));
            t.Add(Give(FatExportFattyFast, "FatExportFattyFast", S.FattyAcid, Target.OwnPool, Budget.FatReleaseQuantum, 1, Low, Cond.Lt(Op.PoolConc, S.FattyAcid, Budget.FuelFattyReleaseFast)));   // G17
            t.Add(Give(FatExportFatty, "FatExportFatty", S.FattyAcid, Target.OwnPool, Budget.FatReleaseQuantum, 1, Unfed, Cond.Lt(Op.PoolConc, S.FattyAcid, Budget.FuelFattyRelease)));
            t.Add(Recipe(FatStore, "FatStore", Budget.RFatStore, 100, Fed, Cond.Ge(Op.CellSlot, S.ATP, 250)));
            t.Add(Take(FatTakeFatty, "FatTakeFatty", S.FattyAcid, Target.OwnPool, 300, 2, Fed, Cond.Ge(Op.PoolConc, S.FattyAcid, 1000)));
            { var fed = Cond.Ge(Op.PoolSignal, Sig.Insulin, Budget.LifeFatInsulinFed); var unfed = Cond.Lt(Op.PoolSignal, Sig.Insulin, Budget.LifeFatInsulinFed);
              t.Add(Recipe(LifeFatLipolysis, "LifeFatLipolysis", Budget.RFatRelease, Budget.FatReleaseQuantum, unfed, Cond.Lt(Op.CellSlot, S.FattyAcid, Budget.FatReleaseQuantum)));
              t.Add(Give(LifeFatExportFatty, "LifeFatExportFatty", S.FattyAcid, Target.OwnPool, Budget.FatReleaseQuantum, 1, unfed, Cond.Lt(Op.PoolConc, S.FattyAcid, Budget.FuelFattyRelease)));
              // a fat cell stores up to its capacity (Budget.LifeFatCellCap), in steps small enough (1 ATP each) never to drain its ATP
              t.Add(Recipe(LifeFatStore, "LifeFatStore", Budget.RFatStore, 20, fed, Cond.Lt(Op.CellSlot, S.StoredFat, Budget.LifeFatCellCap)));
              // the uptake is limited by the cell's own free fatty acid (the adult rule has no limit: the first cells in the pass took
              // the whole pool every tick and a few cells held all the fat, the rest none)
              t.Add(Take(LifeFatTakeFatty, "LifeFatTakeFatty", S.FattyAcid, Target.OwnPool, 300, 2, fed, Cond.Lt(Op.CellSlot, S.FattyAcid, 300)));
              // LC19: unfed, a fat cell below its own reserve holds (no lipolysis, no export) and lives on that reserve (its own
              // lipolysis and burning come first); the next cells in the pass release instead. Without it the first cells in every
              // pass released until empty and starved (18-20 of 25 fat cells dead by day 500).
              t.Add(new Rule { Id = LifeFatKeepReserve, Name = "LifeFatKeepReserve", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = 0, Conds = new[] { unfed, Cond.Lt(Op.CellSlot, S.StoredFat, Budget.LifeFatCellReserve) } }); }
            t.Add(Recipe(LifeLiverDeaminate, "LifeLiverDeaminate", Budget.RGluconeoAmino, 100, Cond.Ge(Op.PoolConc, S.AminoAcid, Budget.LifeAminoExcessConc), Cond.Ge(Op.CellSlot, S.AminoAcid, 200)));
            t.Add(Take(FatTakeGlucose, "FatTakeGlucose", S.Glucose, Target.OwnPool, 10, 1, Cond.Lt(Op.CellSlot, S.Glucose, 5), GluAtLeast(Budget.FuelGlucoseUptakeFloor)));

            // ===== Beta cell (upkeep 180; glucose only): senses its own pool's glucose and secretes Insulin into the capillary. =====
            t.Add(Burn(BetaBurnGlucose, "BetaBurnGlucose", Budget.RAerobicGlucose, 20, AtpLt(500)));
            t.Add(Take(BetaTakeGlucose, "BetaTakeGlucose", S.Glucose, Target.OwnPool, 30, 1, Cond.Lt(Op.CellSlot, S.Glucose, 20)));
            t.Add(new Rule { Id = BetaSecreteInsulin, Name = "BetaSecreteInsulin", Fn = Fn.Signal, Channel = Sig.Insulin, Target = Target.PairedPool, Quantum = Budget.FuelInsulinPerAction, AtpCost = 10, Conds = new[] { BetaSense(Budget.FuelGlucoseHigh) } });
            t.Add(new Rule { Id = BetaSecreteMid, Name = "BetaSecreteMid", Fn = Fn.Signal, Channel = Sig.Insulin, Target = Target.PairedPool, Quantum = Budget.FuelInsulinMidPerAction, AtpCost = 8, Conds = new[] { BetaSense(Budget.FuelGlucoseMid) } });
            t.Add(new Rule { Id = BetaSecreteTrickle, Name = "BetaSecreteTrickle", Fn = Fn.Signal, Channel = Sig.Insulin, Target = Target.PairedPool, Quantum = Budget.FuelInsulinTricklePerAction, AtpCost = 3, Conds = new[] { BetaSense(Budget.FuelGlucoseTrickle) } });
            t.Add(new Rule { Id = BetaSecreteBasal, Name = "BetaSecreteBasal", Fn = Fn.Signal, Channel = Sig.Insulin, Target = Target.PairedPool, Quantum = Budget.FuelInsulinBasalPerAction, AtpCost = 5, Conds = new[] { BetaSense(Budget.FuelBetaBasal) } });
            t.Add(Burn(BetaBurnFat, "BetaBurnFat", Budget.RFatOx, 5, AtpLt(500)));   // G14
            t.Add(Take(BetaTakeFatty, "BetaTakeFatty", S.FattyAcid, Target.OwnPool, 10, 1, Cond.Lt(Op.CellSlot, S.FattyAcid, 5), Cond.Lt(Op.CellSlot, S.Glucose, 20)));   // G14
            t.Add(Burn(BetaTopUp, "BetaTopUp", Budget.RAerobicGlucose, 20, AtpLt(1000)));
        }
    }
}
