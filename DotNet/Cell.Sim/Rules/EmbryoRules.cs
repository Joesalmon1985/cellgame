namespace Cell.Sim.Rules
{
    /// <summary>Embryo genome entries (owner: agent E; rule ids 500-599, RuleSet 5). A hand-written rule table, not learned
    /// or evolved. Every condition reads only the cell's own state, its own pool, or the paired pool across its own wall.
    /// Numbers live in Budget/BudgetEmbryo.cs. Types also reuse kernel rules (CoreRules: maintain body).</summary>
    [RuleSet(5)]
    public sealed class EmbryoRules : IRuleSet
    {
        // ---- fuel and building blocks from the own pool (every embryo cell) ----
        public const int Metabolise = 500, AbsorbGlucose = 501, AbsorbAmino = 502, AbsorbFatty = 503;
        // ---- cell cycle ----
        public const int Divide = 504, HoldToDivide = 505, TrophoDivide = 509, GrowAA = 506, GrowFA = 507, HoldWhileRoomy = 508;
        /// <summary>Demand signal (Em10): a layer progenitor holds (no bud, no growth) while its own layer pool is short of O2 or glucose,
        /// so budding follows what the placenta can supply instead of outrunning it.</summary>
        public const int HoldLowO2 = 516, HoldLowGlucose = 517;
        // ---- blastomere: position and germ-layer choice ----
        public const int MoveInward = 510, BecomeTrophoblast = 511, CommitEndoderm = 512, CommitMesoderm = 513, CommitEctoderm = 514;
        // ---- trophoblast: the maternal interface and the Morphogen source ----
        public const int MaternalGlucose = 520, MaternalAmino = 521, MaternalFatty = 522,
            ReleaseGlucose = 523, ReleaseAmino = 524, ReleaseFatty = 525, TrophoGrowAA = 526, TrophoGrowFA = 527, EmitMorphogen = 528, EndoEmitMorphogen = 529;
        // ---- germ layers: sort into the own layer, then bud off adult types ----
        public const int SortEctoderm = 530, SortMesoderm = 531, SortEndoderm = 532, GrowBigAA = 533, GrowBigFA = 534;
        public const int EctoSkin = 540, EctoNeuron = 541, EctoGlia = 542;
        public const int MesoVessel = 550, MesoRedCell = 551, MesoFibroblast = 552, MesoBloodStem = 553, MesoLymphocyte = 554, MesoHeart = 555;
        /// <summary>LC5 (Life world order): blood islands first (vessel lining with the blood stem cells, before the heart; red cells
        /// come from marrow progenitors, not from mesoderm), and glia before the neurons they feed with lactate.</summary>
        public const int LifeMesoVesselEarly = 556, LifeMesoStem = 557, LifeMesoHeart = 558, LifeMesoLymph = 559, LifeMesoFibro = 570, LifeMesoVessel = 571,
            LifeProgRedHypoxic = 579,
            LifeTrophoDivide = 576, LifeTrophoGrowAA = 577, LifeTrophoGrowFA = 578,
            LifeAngioLowO2 = 572, LifeAngioLowGlucose = 573, LifeCardioLowO2 = 574, LifeCardioLowGlucose = 575,
            LifeEctoGlia = 543, LifeEctoNeuron = 544, LifeEctoSkin = 545,
            LifeMesoKidney = 546, LifeMesoMuscle = 547, LifeMesoFat = 548, LifeEndoBeta = 564, LifeGermDivide = 549, LifeBodyFatty = 565;
        public const int EndoAlveolar = 560, EndoGut = 561, EndoLiver = 562, EndoAlveolarLate = 563;

        static Cond[] Window(int lo, int hi) => hi > 0 ? new[] { Cond.Ge(Op.Age, 0, lo), Cond.Lt(Op.Age, 0, hi) } : new[] { Cond.Ge(Op.Age, 0, lo) };
        static Rule Bud(int id, string name, int type, int lo, int hi) =>
            new Rule { Id = id, Name = name, Fn = Fn.Differentiate, TargetType = type, Burst = 1, AtpCost = 100, Conds = Window(lo, hi) };

        public void Define(RuleTable t)
        {
            int roomy = 1000;
            t.Add(new Rule { Id = Metabolise, Name = "EmbryoMetabolise", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 5, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.EmbryoAtpBuffer) } });
            t.Add(new Rule { Id = AbsorbGlucose, Name = "EmbryoAbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 30, AtpCost = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 10) } });
            t.Add(new Rule { Id = AbsorbAmino, Name = "EmbryoAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 150, AtpCost = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 50) } });
            t.Add(new Rule { Id = AbsorbFatty, Name = "EmbryoAbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 50, AtpCost = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 15) } });

            t.Add(new Rule { Id = Divide, Name = "EmbryoDivide", Fn = Fn.Divide, AtpCost = Budget.EmbryoDivideCost, Conds = new[] { Cond.Ge(Op.BodyPermille, 0, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, roomy) } });
            // LC17 (Life world): germ-layer progenitors divide only while young (Divide itself requires two bodies), so a layer cannot
            // re-expand once its founders age; with their finite lifespan (Budget.LifeGermLifespan) the layers end after organogenesis.
            t.Add(new Rule { Id = LifeGermDivide, Name = "LifeGermDivide", Fn = Fn.Divide, AtpCost = Budget.EmbryoDivideCost, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Crowding, roomy), Cond.Lt(Op.Age, 0, Budget.LifeGermDivideAge) } });
            // LC18 maturation (Life world): a cell born small takes fatty acid for its membranes until its body reaches design. Neurons,
            // glia and beta cells have no fatty-acid uptake of their own (adult fixture cells start at design and never need one).
            t.Add(new Rule { Id = LifeBodyFatty, Name = "LifeBodyFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 20, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 10), Cond.Lt(Op.BodyPermille, 2, 1000) } });
            t.Add(new Rule { Id = TrophoDivide, Name = "TrophoDivide", Fn = Fn.Divide, AtpCost = Budget.EmbryoDivideCost, Conds = new[] { Cond.Ge(Op.BodyPermille, 0, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.TrophoCrowding) } });
            // An explicit "do nothing this tick" (a zero Signal): a cell with two bodies waits for the ATP to divide instead of acting on later rules.
            t.Add(new Rule { Id = HoldToDivide, Name = "HoldToDivide", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = 0, Conds = new[] { Cond.Ge(Op.BodyPermille, 0, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, roomy) } });
            t.Add(new Rule { Id = GrowAA, Name = "EmbryoGrowAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 50, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, roomy) } });
            t.Add(new Rule { Id = GrowFA, Name = "EmbryoGrowFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, roomy) } });
            // A progenitor in a roomy layer waits (to grow and divide) instead of budding off adult cells.
            t.Add(new Rule { Id = HoldWhileRoomy, Name = "HoldWhileRoomy", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = 0, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Crowding, roomy) } });
            t.Add(new Rule { Id = HoldLowO2, Name = "HoldLowO2", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = 0, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.BudMinO2Conc) } });
            t.Add(new Rule { Id = HoldLowGlucose, Name = "HoldLowGlucose", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = 0, Conds = new[] { Cond.Lt(Op.PoolConc, S.Glucose, Budget.BudMinGlucoseConc) } });

            // Blastomere: compaction moves the older cells inward when the outer compartment is full; younger cells that still
            // face the outer fluid (the paired pool across their wall exists only in the outer compartment) become trophoblast.
            t.Add(new Rule { Id = MoveInward, Name = "MoveInward", Fn = Fn.Move, Target = Target.Compartment, TargetComp = Budget.CEmbryoInner, AtpCost = 5, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Crowding, 1000), Cond.Ge(Op.Age, 0, Budget.InternaliseAge) } });
            t.Add(new Rule { Id = BecomeTrophoblast, Name = "BecomeTrophoblast", Fn = Fn.Differentiate, TargetType = Budget.TTrophoblast, Burst = 0, AtpCost = 10, Conds = new[] { Cond.Ge(Op.PairedConc, S.Water, 1), Cond.Lt(Op.Age, 0, Budget.InternaliseAge) } });
            // Inner blastomeres commit by the Morphogen level of their own pool: high -> endoderm, middle -> mesoderm, low -> ectoderm.
            t.Add(new Rule { Id = CommitEndoderm, Name = "CommitEndoderm", Fn = Fn.Differentiate, TargetType = Budget.TEndoderm, AtpCost = 10, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.CommitAge), Cond.Ge(Op.PoolSignal, Sig.Morphogen, Budget.EndoMorph) } });
            t.Add(new Rule { Id = CommitMesoderm, Name = "CommitMesoderm", Fn = Fn.Differentiate, TargetType = Budget.TMesoderm, AtpCost = 10, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.CommitAge), Cond.Ge(Op.PoolSignal, Sig.Morphogen, Budget.MesoMorph) } });
            t.Add(new Rule { Id = CommitEctoderm, Name = "CommitEctoderm", Fn = Fn.Differentiate, TargetType = Budget.TEctoderm, AtpCost = 10, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.CommitAge), Cond.Lt(Op.PoolSignal, Sig.Morphogen, Budget.MesoMorph) } });

            // Trophoblast: absorbs the maternal supply from the Maternal exterior pool while the embryo's fluid (its own pool) is below a
            // set concentration, and releases it into that fluid.
            t.Add(new Rule { Id = MaternalGlucose, Name = "MaternalGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.Exterior, Quantum = 200, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, Budget.TrophoKeepGlucose), Cond.Lt(Op.PoolConc, S.Glucose, Budget.FluidGlucoseConc) } });
            t.Add(new Rule { Id = MaternalAmino, Name = "MaternalAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.Exterior, Quantum = 200, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, Budget.TrophoKeepAmino), Cond.Lt(Op.PoolConc, S.AminoAcid, Budget.FluidAminoConc) } });
            t.Add(new Rule { Id = MaternalFatty, Name = "MaternalFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.Exterior, Quantum = 60, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, Budget.TrophoKeepFatty), Cond.Lt(Op.PoolConc, S.FattyAcid, Budget.FluidFattyConc) } });
            t.Add(new Rule { Id = ReleaseGlucose, Name = "ReleaseGlucose", Fn = Fn.Transport, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 200, AtpCost = 1, Conds = new[] { Cond.Ge(Op.CellSlot, S.Glucose, Budget.TrophoKeepGlucose) } });
            t.Add(new Rule { Id = ReleaseAmino, Name = "ReleaseAmino", Fn = Fn.Transport, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 200, AtpCost = 1, Conds = new[] { Cond.Ge(Op.CellSlot, S.AminoAcid, Budget.TrophoKeepAmino) } });
            t.Add(new Rule { Id = ReleaseFatty, Name = "ReleaseFatty", Fn = Fn.Transport, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 60, AtpCost = 1, Conds = new[] { Cond.Ge(Op.CellSlot, S.FattyAcid, Budget.TrophoKeepFatty) } });
            t.Add(new Rule { Id = TrophoGrowAA, Name = "TrophoGrowAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 50, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 2000) } });
            t.Add(new Rule { Id = TrophoGrowFA, Name = "TrophoGrowFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 2000) } });
            t.Add(new Rule { Id = EmitMorphogen, Name = "EmitMorphogen", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = Budget.MorphEmit, AtpCost = 2, Conds = new[] { Cond.Lt(Op.Age, 0, Budget.TrophoEmitAge), Cond.Lt(Op.PoolSignal, Sig.Morphogen, Budget.TrophoMorphCap) } });
            // Young endoderm progenitors emit Morphogen too, to a lower level (induction: the first germ layer signals the next).
            t.Add(new Rule { Id = EndoEmitMorphogen, Name = "EndoEmitMorphogen", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.OwnPool, Quantum = Budget.MorphEmit, AtpCost = 2, Conds = new[] { Cond.Lt(Op.Age, 0, Budget.EndoEmitAge), Cond.Lt(Op.PoolSignal, Sig.Morphogen, Budget.EndoMorphCap) } });

            // Germ layers: each progenitor moves to its own layer compartment (cell sorting), expands while the layer is roomy,
            // then grows a large body and buds off adult daughters (Differentiate, Burst 1) by its own age (temporal competence).
            t.Add(new Rule { Id = SortEctoderm, Name = "SortEctoderm", Fn = Fn.Move, Target = Target.Compartment, TargetComp = Budget.CEmbryoEctoderm, AtpCost = 5 });
            t.Add(new Rule { Id = SortMesoderm, Name = "SortMesoderm", Fn = Fn.Move, Target = Target.Compartment, TargetComp = Budget.CEmbryoMesoderm, AtpCost = 5 });
            t.Add(new Rule { Id = SortEndoderm, Name = "SortEndoderm", Fn = Fn.Move, Target = Target.Compartment, TargetComp = Budget.CEmbryoEndoderm, AtpCost = 5 });
            t.Add(new Rule { Id = GrowBigAA, Name = "GrowBigAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 50, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, Budget.SpecialiseBodyPermille) } });
            t.Add(new Rule { Id = GrowBigFA, Name = "GrowBigFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, Budget.SpecialiseBodyPermille) } });

            var e = Budget.EctoWindows; var m = Budget.MesoWindows; var n = Budget.EndoWindows;
            t.Add(Bud(EctoNeuron, "EctoNeuron", Budget.TNeuron, e[0], e[1]));
            t.Add(Bud(EctoGlia, "EctoGlia", Budget.TGlia, e[1], e[2]));
            t.Add(Bud(EctoSkin, "EctoSkin", Budget.TSkin, e[2], 0));
            t.Add(Bud(MesoRedCell, "MesoRedCell", Budget.TRedCell, m[0], m[1]));
            t.Add(Bud(MesoBloodStem, "MesoBloodStem", Budget.TBloodStem, m[1], m[2]));
            t.Add(Bud(MesoHeart, "MesoHeart", Budget.THeartMuscle, m[2], m[3]));
            t.Add(Bud(MesoLymphocyte, "MesoLymphocyte", Budget.TLymphocyte, m[3], m[4]));
            t.Add(Bud(MesoFibroblast, "MesoFibroblast", Budget.TFibroblast, m[4], m[5]));
            t.Add(Bud(MesoVessel, "MesoVessel", Budget.TVesselLining, m[5], 0));
            var lm = Budget.LifeMesoWindows; var le = Budget.LifeEctoWindows;
            t.Add(Bud(LifeMesoVesselEarly, "LifeMesoVesselEarly", Budget.TVesselLining, lm[0], lm[1]));
            t.Add(Bud(LifeMesoStem, "LifeMesoStem", Budget.TBloodStem, lm[1], lm[2]));
            t.Add(Bud(LifeMesoHeart, "LifeMesoHeart", Budget.THeartMuscle, lm[2], lm[3]));
            t.Add(Bud(LifeMesoLymph, "LifeMesoLymph", Budget.TLymphocyte, lm[3], lm[4]));
            t.Add(Bud(LifeMesoFibro, "LifeMesoFibro", Budget.TFibroblast, lm[4], lm[5]));
            t.Add(Bud(LifeMesoVessel, "LifeMesoVessel", Budget.TVesselLining, lm[5], 0));
            // LC16 (L2): the late organs, open-ended after the vessel lining and tried in this order; a bud with no free niche
            // falls through to the next rule (Differentiate fails without cost), so each organ fills to its design bound.
            t.Add(Bud(LifeMesoKidney, "LifeMesoKidney", Budget.TKidneyTubule, lm[5], 0));
            t.Add(Bud(LifeMesoMuscle, "LifeMesoMuscle", Budget.TSkeletalMuscle, lm[5], 0));
            t.Add(Bud(LifeMesoFat, "LifeMesoFat", Budget.TFatCell, lm[5], 0));
            // LC9: shortage makes vessels (hypoxia-driven vasculogenesis): a mesoderm progenitor whose layer is short of O2 or glucose
            // buds vessel lining (before the shortage holds), placed only where an occupied organ's capillary bed is not saturated.
            t.Add(new Rule { Id = LifeAngioLowO2, Name = "LifeAngioLowO2", Fn = Fn.Differentiate, TargetType = Budget.TVesselLining, Burst = 1, AtpCost = 100, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.BudMinO2Conc) } });
            t.Add(new Rule { Id = LifeAngioLowGlucose, Name = "LifeAngioLowGlucose", Fn = Fn.Differentiate, TargetType = Budget.TVesselLining, Burst = 1, AtpCost = 100, Conds = new[] { Cond.Lt(Op.PoolConc, S.Glucose, Budget.BudMinGlucoseConc) } });
            // LC11: when the vessel bed is at its bound, the same shortage makes heart muscle (the pump that moves cord blood to the organs).
            t.Add(new Rule { Id = LifeCardioLowO2, Name = "LifeCardioLowO2", Fn = Fn.Differentiate, TargetType = Budget.THeartMuscle, Burst = 1, AtpCost = 100, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.BudMinO2Conc) } });
            t.Add(new Rule { Id = LifeCardioLowGlucose, Name = "LifeCardioLowGlucose", Fn = Fn.Differentiate, TargetType = Budget.THeartMuscle, Burst = 1, AtpCost = 100, Conds = new[] { Cond.Lt(Op.PoolConc, S.Glucose, Budget.BudMinGlucoseConc) } });
            // LC13: the placenta grows after gastrulation: from PlacentaGrowAge a trophoblast builds and divides before it shuttles.
            t.Add(new Rule { Id = LifeTrophoDivide, Name = "LifeTrophoDivide", Fn = Fn.Divide, AtpCost = Budget.EmbryoDivideCost, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.PlacentaGrowAge), Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.TrophoCrowding) } });   // Divide itself needs two bodies
            t.Add(new Rule { Id = LifeTrophoGrowAA, Name = "LifeTrophoGrowAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 50, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.PlacentaGrowAge), Cond.Lt(Op.BodyPermille, 1, 2000) } });
            t.Add(new Rule { Id = LifeTrophoGrowFA, Name = "LifeTrophoGrowFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 20, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.PlacentaGrowAge), Cond.Lt(Op.BodyPermille, 2, 2000) } });
            // LC14: in the Life world marrow progenitors make red cells on demand: while their own (marrow tissue) O2 is below
            // Budget.LifeRedO2Conc, instead of in a fixed window of every lineage cycle (Types/Progenitor.cs).
            t.Add(new Rule { Id = LifeProgRedHypoxic, Name = "LifeProgRedHypoxic", Fn = Fn.Differentiate, TargetType = Budget.TRedCell, Burst = Budget.ProgenitorBurst, AtpCost = 20, Conds = new[] { Cond.Lt(Op.PoolConc, S.O2, Budget.LifeRedO2Conc), Cond.Ge(Op.CellSlot, S.ATP, 200) } });
            t.Add(Bud(LifeEctoGlia, "LifeEctoGlia", Budget.TGlia, le[0], le[1]));
            t.Add(Bud(LifeEctoNeuron, "LifeEctoNeuron", Budget.TNeuron, le[1], le[2]));
            t.Add(Bud(LifeEctoSkin, "LifeEctoSkin", Budget.TSkin, le[2], 0));
            t.Add(Bud(EndoAlveolar, "EndoAlveolar", Budget.TAlveolar, n[0], n[1]));
            t.Add(Bud(EndoGut, "EndoGut", Budget.TGutLining, n[1], n[2]));
            t.Add(Bud(EndoLiver, "EndoLiver", Budget.TLiverCell, n[2], 0));
            t.Add(Bud(LifeEndoBeta, "LifeEndoBeta", Budget.TBetaCell, n[2], 0));   // LC16: pancreatic islets bud after the liver (Life world only)
            t.Add(Bud(EndoAlveolarLate, "EndoAlveolarLate", Budget.TAlveolar, n[1], 0));   // when gut lining or liver cell types are absent
        }
    }
}
