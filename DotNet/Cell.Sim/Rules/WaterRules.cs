namespace Cell.Sim.Rules
{
    /// <summary>Water, waste and blood-cell line genome entries (owner: loop agent C; rule ids 300-399, RuleSet 3).
    /// Thresholds and quanta that are numbers of the design live in Budget/BudgetWater.cs.
    /// Types also reuse kernel rules (CoreRules: absorb, maintain body).</summary>
    [RuleSet(3)]
    public sealed class WaterRules : IRuleSet
    {
        // ---- fuel for small cells (skin, fibroblast, stem, progenitor): burn when ATP is low ----
        public const int FatOxLow = 300, GlucoseOxLow = 301, LactateOxLow = 308, SmallAbsorbLactate = 309;
        // ---- kidney tubule fuel (large ATP buffer) ----
        public const int KidneyFatOx = 302, KidneyGlucoseOx = 303, KidneyAminoOx = 304,
            KidneyAbsorbGlucose = 305, KidneyAbsorbFatty = 306, KidneyAbsorbAmino = 307, KidneyLactateOx = 318, KidneyAbsorbLactate = 319, LifeKidneyAbsorbFatty = 326;
        // ---- kidney work ----
        public const int ExcreteUrea = 310, ReclaimUrea = 311, ShedWater = 312, ReclaimMineral = 313, ExcreteMineral = 314, KidneyEpo = 315, KidneyEpoMid = 316, KidneyEpoMild = 317;
        // ---- skin and fibroblast ----
        public const int SkinRenew = 320, SkinGrowAA = 321, SkinGrowFA = 322, SkinGrowGapAA = 323, SkinGrowGapFA = 324, RepairWound = 325;
        // ---- blood stem cell ----
        public const int StemMakeProgenitor = 330, StemGrowAA = 331, StemGrowFA = 332, StemAbsorbAmino = 333;
        // ---- progenitor ----
        public const int ProgAbsorbGlucose = 340, ProgAbsorbAmino = 341, ProgAbsorbFatty = 342,
            ProgRedOnEpo = 343,
            ProgGrowFA = 347, ProgGrowAA = 348, ProgGrowAAEpo = 349;
        /// <summary>H2: lineage-cycle rules, id ProgCycleBase + 3 * cycle + line (line 0 phagocyte, 1 red cell, 2 platelet); ids 350-367.</summary>
        public const int ProgCycleBase = 350;
        public static int ProgCycleRule(int cycle, int line) => ProgCycleBase + 3 * cycle + line;

        public void Define(RuleTable t)
        {
            // fuel (small cells): quantum per type
            t.Add(new Rule { Id = FatOxLow, Name = "FatOxLow", Fn = Fn.Metabolise, Recipe = Budget.RFatOx, Quantum = 3, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300), Cond.Ge(Op.CellSlot, S.O2, Budget.SmallCellO2Reserve) } });
            t.Add(new Rule { Id = GlucoseOxLow, Name = "GlucoseOxLow", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 10, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300), Cond.Ge(Op.CellSlot, S.O2, Budget.SmallCellO2Reserve) } });
            // H7 fasting fallback (small cells): burn lactate (the circulating ketone stand-in, B13) when ATP is low; take it from the own pool
            t.Add(new Rule { Id = LactateOxLow, Name = "LactateOxLow", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = 20, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300), Cond.Ge(Op.CellSlot, S.O2, Budget.SmallCellO2Reserve) } });
            t.Add(new Rule { Id = SmallAbsorbLactate, Name = "SmallAbsorbLactate", Fn = Fn.Absorb, Slot = S.Lactate, Target = Target.OwnPool, Quantum = 40, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.Lactate, 20), Cond.Lt(Op.PoolConc, S.Glucose, Budget.FastingGlucoseConc) } });

            // kidney fuel: keep a large ATP buffer; never burn the cell's O2 below its need threshold
            t.Add(new Rule { Id = KidneyFatOx, Name = "KidneyFatOx", Fn = Fn.Metabolise, Recipe = Budget.RFatOx, Quantum = 50, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.KidneyAtpLow), Cond.Ge(Op.CellSlot, S.O2, Budget.KidneyO2Reserve) } });
            t.Add(new Rule { Id = KidneyGlucoseOx, Name = "KidneyGlucoseOx", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 150, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.KidneyAtpGlucose), Cond.Ge(Op.CellSlot, S.O2, Budget.KidneyO2Reserve) } });
            t.Add(new Rule { Id = KidneyAminoOx, Name = "KidneyAminoOx", Fn = Fn.Metabolise, Recipe = Budget.RAminoOx, Quantum = 150, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.KidneyAtpAmino), Cond.Ge(Op.CellSlot, S.O2, Budget.KidneyO2Reserve) } });
            t.Add(new Rule { Id = KidneyAbsorbGlucose, Name = "KidneyAbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 1000, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 300) } });
            t.Add(new Rule { Id = KidneyAbsorbFatty, Name = "KidneyAbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 400, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 100) } });
            // LC19 (Life world): fatty-acid uptake only from a pool that holds some (as the fat cells' uptake). Fed, with high insulin, the
            // fat cells strip the blood of fatty acid; the adult rule then succeeded on crumbs every tick, never reached glucose uptake,
            // and the tubules ran out of fuel (kidney failure after refeeding, and at glucose about 42,000).
            t.Add(new Rule { Id = LifeKidneyAbsorbFatty, Name = "LifeKidneyAbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 400, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 100), Cond.Ge(Op.PoolConc, S.FattyAcid, Budget.LifeFattyUptakeFloorConc) } });
            t.Add(new Rule { Id = KidneyAbsorbAmino, Name = "KidneyAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 1200, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 600) } });
            // H7 fasting fallback (kidney): lactate after fat, glucose and amino acids
            t.Add(new Rule { Id = KidneyLactateOx, Name = "KidneyLactateOx", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = 200, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.KidneyAtpAmino), Cond.Ge(Op.CellSlot, S.O2, Budget.KidneyO2Reserve) } });
            t.Add(new Rule { Id = KidneyAbsorbLactate, Name = "KidneyAbsorbLactate", Fn = Fn.Absorb, Slot = S.Lactate, Target = Target.OwnPool, Quantum = 600, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.Lactate, 300), Cond.Lt(Op.PoolConc, S.Glucose, Budget.FastingGlucoseConc) } });

            // kidney work: urea and mineral are taken from the capillary across the tubule's own wall and sent to Urine;
            // water is shed to Urine only while blood water (capillary side) is at or above the set point: conserve below it.
            t.Add(new Rule { Id = ExcreteUrea, Name = "ExcreteUrea", Fn = Fn.Transport, Slot = S.Urea, Target = Target.Exterior, Quantum = 4000, AtpCost = 10, Conds = new[] { Cond.Ge(Op.CellSlot, S.Urea, Budget.KidneyUreaBatch) } });
            t.Add(new Rule { Id = ReclaimUrea, Name = "ReclaimUrea", Fn = Fn.Absorb, Slot = S.Urea, Target = Target.PairedPool, Quantum = 4000, AtpCost = 10, Conds = new[] { Cond.Lt(Op.CellSlot, S.Urea, Budget.KidneyUreaBatch), Cond.Ge(Op.PairedConc, S.Urea, Budget.KidneyUreaFloorConc) } });
            t.Add(new Rule { Id = ShedWater, Name = "ShedWater", Fn = Fn.Transport, Slot = S.Water, Target = Target.Exterior, Quantum = 150000, AtpCost = 10, Conds = new[] { Cond.Ge(Op.PairedConc, S.Water, Budget.WaterSetPointConc), Cond.Ge(Op.CellSlot, S.Water, Budget.KidneyWaterFloor) } });
            t.Add(new Rule { Id = ReclaimMineral, Name = "ReclaimMineral", Fn = Fn.Absorb, Slot = S.Mineral, Target = Target.PairedPool, Quantum = 400, AtpCost = 4, Conds = new[] { Cond.Ge(Op.PairedConc, S.Mineral, Budget.MineralSetPointConc), Cond.Lt(Op.CellSlot, S.Mineral, 200) } });
            t.Add(new Rule { Id = ExcreteMineral, Name = "ExcreteMineral", Fn = Fn.Transport, Slot = S.Mineral, Target = Target.Exterior, Quantum = 400, AtpCost = 4, Conds = new[] { Cond.Ge(Op.CellSlot, S.Mineral, 200) } });
            // Epo graded by how far kidney tissue O2 is below its designed normal (H1): deepest band first
            t.Add(new Rule { Id = KidneyEpo, Name = "KidneyEpo", Fn = Fn.Signal, Channel = Sig.Epo, Target = Target.PairedPool, Quantum = Budget.EpoQHigh, AtpCost = 2, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.KidneyEpoHighConc) } });
            t.Add(new Rule { Id = KidneyEpoMid, Name = "KidneyEpoMid", Fn = Fn.Signal, Channel = Sig.Epo, Target = Target.PairedPool, Quantum = Budget.EpoQMid, AtpCost = 2, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.KidneyEpoMidConc), Cond.Ge(Op.Age, 0, Budget.EpoSettleAge) } });
            t.Add(new Rule { Id = KidneyEpoMild, Name = "KidneyEpoMild", Fn = Fn.Signal, Channel = Sig.Epo, Target = Target.PairedPool, Quantum = Budget.EpoQMild, AtpCost = 2, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.KidneyEpoMildConc), Cond.Ge(Op.Age, 0, Budget.EpoSettleAge) } });

            // skin: young cells grow a second body; a mature cell divides once (its daughter replaces it); no growth after maturity
            t.Add(new Rule { Id = SkinRenew, Name = "SkinRenew", Fn = Fn.Divide, AtpCost = 30, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.SkinRenewAge), Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.SkinCrowdedLevel) } });   // H3
            t.Add(new Rule { Id = SkinGrowAA, Name = "SkinGrowAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 40, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 2000), Cond.Lt(Op.Age, 0, Budget.SkinRenewAge) } });
            t.Add(new Rule { Id = SkinGrowFA, Name = "SkinGrowFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 2000), Cond.Lt(Op.Age, 0, Budget.SkinRenewAge) } });
            // H3: gap filler. While the skin is short of cells (Crowding below the design), a cell without a second body grows one; a cell
            // past SkinRenewAge then divides again by SkinRenew. Reads only its own pool's Crowding and its own body.
            t.Add(new Rule { Id = SkinGrowGapAA, Name = "SkinGrowGapAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 40, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.SkinGapCrowding), Cond.Lt(Op.BodyPermille, 1, 2000) } });
            t.Add(new Rule { Id = SkinGrowGapFA, Name = "SkinGrowGapFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 20, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.SkinGapCrowding), Cond.Lt(Op.BodyPermille, 2, 2000) } });

            // fibroblast: lowers the Damage signal of its pool (wound repair) while there is any
            t.Add(new Rule { Id = RepairWound, Name = "RepairWound", Fn = Fn.Repair, Quantum = 20, AtpCost = 5, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Damage, 1) } });

            // blood stem cell: when the marrow has a gap (a progenitor died), gather a second body and divide asymmetrically:
            // one progenitor daughter, the stem keeps its type (self-renewal)
            t.Add(new Rule { Id = StemMakeProgenitor, Name = "StemMakeProgenitor", Fn = Fn.Differentiate, TargetType = Budget.TProgenitor, Burst = 1, AtpCost = 20, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Crowding, 1000) } });
            // stems take amino acids from the marrow capillary across their own wall: a small, shared supply, so stems that
            // are earlier in the marrow's order gather first and the stems do not all become ready in the same tick
            t.Add(new Rule { Id = StemAbsorbAmino, Name = "StemAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.PairedPool, Quantum = 100, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 50) } });
            t.Add(new Rule { Id = StemGrowAA, Name = "StemGrowAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 10, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, 1000) } });
            t.Add(new Rule { Id = StemGrowFA, Name = "StemGrowFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 5, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, 1000) } });

            // progenitor: gather body, then burst into one blood line. Epo directs it to red cells and speeds gathering;
            // otherwise the line follows its maturation stage (age): phagocytes young, red cells middle, platelets old.
            t.Add(new Rule { Id = ProgAbsorbGlucose, Name = "ProgAbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 60, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 30) } });
            t.Add(new Rule { Id = ProgAbsorbAmino, Name = "ProgAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 120, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 60) } });
            t.Add(new Rule { Id = ProgAbsorbFatty, Name = "ProgAbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 30, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 15) } });
            t.Add(new Rule { Id = ProgRedOnEpo, Name = "ProgRedOnEpo", Fn = Fn.Differentiate, TargetType = Budget.TRedCell, Burst = Budget.ProgenitorBurst, AtpCost = 20, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Epo, Budget.EpoBurstLevel), Cond.Ge(Op.CellSlot, S.ATP, 200) } });
            // H2: lineage cycle (see Budget.ProgCycleTicks): each cycle phagocytes, then red cells, then platelets
            for (int k = 0; k < Budget.ProgCycles; k++)
            {
                int a = k * Budget.ProgCycleTicks;
                t.Add(new Rule { Id = ProgCycleRule(k, 0), Name = "ProgPhagocyte" + k, Fn = Fn.Differentiate, TargetType = Budget.TPhagocyte, Burst = Budget.ProgenitorBurst, AtpCost = 20, Conds = new[] { Cond.Ge(Op.Age, 0, a), Cond.Lt(Op.Age, 0, a + Budget.ProgPhagocyteUntil) } });
                t.Add(new Rule { Id = ProgCycleRule(k, 1), Name = "ProgRed" + k, Fn = Fn.Differentiate, TargetType = Budget.TRedCell, Burst = Budget.ProgenitorBurst, AtpCost = 20, Conds = new[] { Cond.Ge(Op.Age, 0, a + Budget.ProgPhagocyteUntil), Cond.Lt(Op.Age, 0, a + Budget.ProgRedUntil) } });
                int end = k == Budget.ProgCycles - 1 ? int.MaxValue : a + Budget.ProgCycleTicks;   // the last cycle runs to death (lifespan jitter)
                t.Add(new Rule { Id = ProgCycleRule(k, 2), Name = "ProgPlatelet" + k, Fn = Fn.Differentiate, TargetType = Budget.TPlatelet, Burst = Budget.ProgenitorBurst, AtpCost = 20, Conds = new[] { Cond.Ge(Op.Age, 0, a + Budget.ProgRedUntil), Cond.Lt(Op.Age, 0, end) } });
            }
            t.Add(new Rule { Id = ProgGrowFA, Name = "ProgGrowFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 5, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, Budget.ProgFaCapPermille) } });
            t.Add(new Rule { Id = ProgGrowAAEpo, Name = "ProgGrowAAEpo", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 40, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Epo, Budget.EpoGrowLevel), Cond.Lt(Op.BodyPermille, 1, Budget.ProgAaCapPermille) } });
            t.Add(new Rule { Id = ProgGrowAA, Name = "ProgGrowAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 27, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, Budget.ProgAaCapPermille) } });
        }
    }
}
