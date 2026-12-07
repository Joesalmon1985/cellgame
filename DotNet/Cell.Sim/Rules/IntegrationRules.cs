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

        /// <summary>I4: glia burn lactate (the circulating ketone stand-in, B13) when short of ATP, and take it up when their
        /// own glucose is low, so the brain spares glucose in fasting.</summary>
        public const int GliaMetabLactate = 702, GliaAbsorbLactate = 703;

        /// <summary>I5: heart muscle burns lactate (blood lactate is also the ketone stand-in) when glucose and fat are short.</summary>
        public const int HeartMetabLactate = 704, HeartAbsorbLactate = 705;

        /// <summary>I7: skeletal muscle takes fatty acid while fed only when it holds no glucose (fed fat uptake is otherwise
        /// suppressed by insulin, MuscleTakeFatty).</summary>
        public const int MuscleTakeFattyShort = 706;

        /// <summary>I12: with Insulin low (fasting) the liver still turns its own lactate into glucose (Cori), but after its
        /// glucose export and glycogen release, so passive lactate cannot take every liver action (see I8).</summary>
        public const int LiverCoriFasting = 707;

        public void Define(RuleTable t)
        {
            t.Add(new Rule { Id = LiverCoriFasting, Name = "LiverCoriFasting", Fn = Fn.Store, Recipe = Budget.RGluconeoLactate, Quantum = 100,
                Conds = new[] { Cond.Ge(Op.CellSlot, S.Lactate, 200), Cond.Lt(Op.PoolSignal, Sig.Insulin, Budget.FuelInsulinBasal) } });
            t.Add(new Rule { Id = MuscleTakeFattyShort, Name = "MuscleTakeFattyShort", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 150, AtpCost = 4,
                Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 50), Cond.Lt(Op.CellSlot, S.FattyAcid, 50) } });
            t.Add(new Rule { Id = HeartMetabLactate, Name = "HeartMetabLactate", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = 300, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.MuscleAtpLow) } });
            t.Add(new Rule { Id = HeartAbsorbLactate, Name = "HeartAbsorbLactate", Fn = Fn.Absorb, Slot = S.Lactate, Target = Target.OwnPool, Quantum = 600, AtpCost = 4,
                Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.MuscleAtpLow), Cond.Ge(Op.PoolConc, S.Lactate, Budget.HeartLactatePoolMin) } });
            t.Add(new Rule { Id = GliaMetabLactate, Name = "GliaMetabLactate", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = 100, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.GliaAtpLow) } });
            t.Add(new Rule { Id = GliaAbsorbLactate, Name = "GliaAbsorbLactate", Fn = Fn.Absorb, Slot = S.Lactate, Target = Target.OwnPool, Quantum = 100, AtpCost = 2,
                Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 100), Cond.Lt(Op.CellSlot, S.Lactate, 300) } });
            t.Add(new Rule { Id = NeuronBreathTone, Name = "NeuronBreathTone", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = Budget.CLung, Channel = Sig.NeuralDrive,
                Quantum = Budget.NeuronToneDrive, AtpCost = 20, Conds = new[] { Cond.Ge(Op.CellSlot, S.ATP, Budget.NeuronAtpLow) } });
            t.Add(new Rule { Id = BreatheTone, Name = "BreatheTone", Fn = Fn.Move, Target = Target.OwnPool, Quantum = Budget.BreathWorkRest, AtpCost = Budget.BreathContractAtp,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.BreathToneLevel), Cond.Ge(Op.CellSlot, S.ATP, Budget.MuscleAtpReserve) } });
        }
    }
}
