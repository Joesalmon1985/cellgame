namespace Cell.Sim.Rules
{
    /// <summary>Defence genome entries (owner: challenge agent D; rule ids 400-499, RuleSet 4). Numbers in Budget/BudgetDefense.cs.
    /// Platelets are light cells and evaluate no rules (their plugging is passive: Physiology/DefenseClot.cs).
    /// Types also reuse kernel rules (CoreRules: metabolise, absorb, maintain body).</summary>
    [RuleSet(4)]
    public sealed class DefenseRules : IRuleSet
    {
        public const int ImmuneGlucoseOx = 403, ImmuneFatOx = 404, ImmuneLactateOx = 405, ImmuneAbsorbLactate = 406;
        public const int KillPathogen = 400, PhagocyteEnterTissue = 401, PhagocyteLeaveTissue = 402,
            LymphKillPathogen = 410, LymphDivideActive = 411, LymphGrowAAActive = 412, LymphGrowFAActive = 413,
            LymphDivideHomeo = 414, LymphGrowAAHomeo = 415, LymphGrowFAHomeo = 416,
            LymphHelp = 417, KillPathogenHelped = 407;

        public void Define(RuleTable t)
        {
            // fuel for the small immune cells: burn only while holding O2 for the burn plus a margin over the O2 need threshold
            t.Add(new Rule { Id = ImmuneGlucoseOx, Name = "ImmuneGlucoseOx", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 3, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300), Cond.Ge(Op.CellSlot, S.O2, Budget.ImmuneO2Reserve) } });
            t.Add(new Rule { Id = ImmuneFatOx, Name = "ImmuneFatOx", Fn = Fn.Metabolise, Recipe = Budget.RFatOx, Quantum = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300), Cond.Ge(Op.CellSlot, S.O2, Budget.ImmuneO2Reserve) } });
            // H7 fasting fallback: lactate (ketone stand-in) when ATP is low
            t.Add(new Rule { Id = ImmuneLactateOx, Name = "ImmuneLactateOx", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300), Cond.Ge(Op.CellSlot, S.O2, Budget.ImmuneO2Reserve) } });
            t.Add(new Rule { Id = ImmuneAbsorbLactate, Name = "ImmuneAbsorbLactate", Fn = Fn.Absorb, Slot = S.Lactate, Target = Target.OwnPool, Quantum = 10, AtpCost = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.Lactate, 5), Cond.Lt(Op.PoolConc, S.Glucose, Budget.FastingGlucoseConc) } });

            // phagocyte: kill pathogen in its own pool; leave the blood where the capillary carries a Damage signal (blood pools always read
            // Crowding 1000); go back to blood when the tissue has no Damage left and is not crowded
            // H11: helped killing: where activated lymphocytes' help signal (Morphogen channel, unused in the adult) is present, a phagocyte
            // kills KillHelpedQuantum instead of 50 per action (opsonised pathogen). Lymphocytes never kill in the infected tissue themselves
            t.Add(new Rule { Id = KillPathogenHelped, Name = "KillPathogenHelped", Fn = Fn.Defend, Quantum = Budget.KillHelpedQuantum, AtpCost = 3, Conds = new[] { Cond.Ge(Op.PoolPathogen, 0, 1), Cond.Ge(Op.PoolSignal, Sig.Morphogen, Budget.PhagocyteHelpLevel) } });
            t.Add(new Rule { Id = KillPathogen, Name = "KillPathogen", Fn = Fn.Defend, Quantum = 50, AtpCost = 3, Conds = new[] { Cond.Ge(Op.PoolPathogen, 0, 1) } });
            t.Add(new Rule { Id = PhagocyteEnterTissue, Name = "PhagocyteEnterTissue", Fn = Fn.Move, Target = Target.PairedPool, AtpCost = 5, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Damage, Budget.PhagocyteRecruitDamage), Cond.Ge(Op.PoolSignal, Sig.Crowding, 1000) } });
            t.Add(new Rule { Id = PhagocyteLeaveTissue, Name = "PhagocyteLeaveTissue", Fn = Fn.Move, Target = Target.PairedPool, AtpCost = 5, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Damage, Budget.PhagocyteRecruitDamage), Cond.Lt(Op.PoolSignal, Sig.Crowding, 1000) } });

            // lymphocyte (Lymph): kill drained pathogen in its pool; while the Lymph is inflamed (Damage from the drained load, which outlasts
            // the load by its decay) grow and divide (clonal expansion, up to LymphActiveCrowding); at rest (H9) only old cells (Age >= LymphRenewAge) grow, and they divide only below the designed crowding, so a dip is answered by
            // the few near-end-of-life cells instead of every lymphocyte at once (the B2 +51 % burst)
            t.Add(new Rule { Id = LymphKillPathogen, Name = "LymphKillPathogen", Fn = Fn.Defend, Quantum = 3, AtpCost = 2, Conds = new[] { Cond.Ge(Op.PoolPathogen, 0, 1) } });
            // H11: activated lymphocytes (Lymph Damage at least LymphHelpDamage: antigen still arriving) send help to the Skin tissue, the body's only pathogen entry
            // (DefensePathogen: entry at the skin barrier; S06 wound): one unit each per tick on the Morphogen channel
            t.Add(new Rule { Id = LymphHelp, Name = "LymphHelp", Fn = Fn.Signal, Channel = Sig.Morphogen, Target = Target.Compartment, TargetComp = Budget.CSkin, Quantum = Budget.LymphHelpQuantum, AtpCost = 1, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Damage, Budget.LymphHelpDamage) } });
            t.Add(new Rule { Id = LymphDivideActive, Name = "LymphDivideActive", Fn = Fn.Divide, AtpCost = 30, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Damage, Budget.LymphActivateDamage), Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.LymphActiveCrowding) } });
            t.Add(new Rule { Id = LymphGrowAAActive, Name = "LymphGrowAAActive", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 20, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Damage, Budget.LymphActivateDamage), Cond.Lt(Op.BodyPermille, 1, 2000) } });
            t.Add(new Rule { Id = LymphGrowFAActive, Name = "LymphGrowFAActive", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 10, Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Damage, Budget.LymphActivateDamage), Cond.Lt(Op.BodyPermille, 2, 2000) } });
            t.Add(new Rule { Id = LymphDivideHomeo, Name = "LymphDivideHomeo", Fn = Fn.Divide, AtpCost = 30, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.LymphRenewAge), Cond.Lt(Op.PoolSignal, Sig.Crowding, Budget.LymphHomeoCrowding) } });
            t.Add(new Rule { Id = LymphGrowAAHomeo, Name = "LymphGrowAAHomeo", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 10, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.LymphRenewAge), Cond.Lt(Op.BodyPermille, 1, 2000) } });
            t.Add(new Rule { Id = LymphGrowFAHomeo, Name = "LymphGrowFAHomeo", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 5, Conds = new[] { Cond.Ge(Op.Age, 0, Budget.LymphRenewAge), Cond.Lt(Op.BodyPermille, 2, 2000) } });
        }
    }
}
