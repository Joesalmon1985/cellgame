namespace Cell.Sim.Rules
{
    /// <summary>Integration genome entries (rule ids 700-799, agent I). Each closes a gap that only shows when the four loops
    /// run together in the clamp-free adult. Thresholds are numbers in the loop budget files. See INTEGRATION.md.</summary>
    [RuleSet(7)]
    public sealed class IntegrationRules : IRuleSet
    {
        /// <summary>I2: an idle neuron sends a small resting drive (respiratory tone) to the Lung pool.</summary>
        public const int NeuronBreathTone = 700;
        /// <summary>I2: a muscle cell whose pool carries at least the tone level of Neural drive breathes at the resting rate
        /// before it stores or takes fuel (only the Lung pool receives drive, so limb muscle is unaffected).</summary>
        public const int BreatheTone = 701;

        public void Define(RuleTable t)
        {
            t.Add(new Rule { Id = NeuronBreathTone, Name = "NeuronBreathTone", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = Budget.CLung, Channel = Sig.NeuralDrive,
                Quantum = Budget.NeuronToneDrive, AtpCost = 20, Conds = new[] { Cond.Ge(Op.CellSlot, S.ATP, Budget.NeuronAtpLow) } });
            t.Add(new Rule { Id = BreatheTone, Name = "BreatheTone", Fn = Fn.Move, Target = Target.OwnPool, Quantum = Budget.BreathWorkRest, AtpCost = Budget.BreathContractAtp,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.BreathToneLevel), Cond.Ge(Op.CellSlot, S.ATP, Budget.MuscleAtpReserve) } });
        }
    }
}
