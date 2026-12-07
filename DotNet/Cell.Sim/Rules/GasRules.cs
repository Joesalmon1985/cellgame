namespace Cell.Sim.Rules
{
    /// <summary>Gas and circulation genome entries (rule ids 100-199, owner A). Used by red cell (none: light), alveolar,
    /// vessel lining, heart muscle, neuron, glia, and the breathing muscle (skeletal muscle in the Lung compartment; agent B
    /// owns that type and switches on <see cref="BreatheDriven"/> and <see cref="BreatheRest"/> after its fuel rules).
    /// Conditions read only the cell, its own pool and the paired pool across its own vessel wall. Thresholds are numbers
    /// in the gas budget (BudgetGas.cs).</summary>
    [RuleSet(1)]
    public sealed class GasRules : IRuleSet
    {
        // small structural cells (vessel lining, alveolar)
        public const int SmallMetabGlucose = 100, SmallMetabFat = 101, SmallAbsorbGlucose = 102, SmallAbsorbFatty = 103, SmallAbsorbAmino = 104;
        /// <summary>N9: vessel lining in a working organ (Demand in its own pool) sends Neural drive to the Brain pool: the stand-in for the
        /// muscle afferent (ergoreceptor) signal of exercise. Brain neurons relay it to the Lung (<see cref="NeuronRelayToLung"/>), so
        /// without neurons the exertion does not reach breathing or the heart. Uses the existing, decaying NeuralDrive channel.</summary>
        public const int VesselExertionDrive = 105;
        // working muscle (heart muscle; breathing muscle stand-in)
        public const int MuscleMetabGlucose = 110, MuscleMetabFat = 111, MuscleAbsorbFatty = 112, MuscleAbsorbGlucose = 113, MuscleAbsorbAmino = 114;
        public const int HeartContractDriven = 115, HeartContractRest = 116;
        public const int BreatheDriven = 117, BreatheRest = 118, HeartBurnLactate = 119;
        // neurons: fuel is lactate supplied by glia; reflex
        public const int NeuronMetabLactate = 120, NeuronAbsorbLactate = 121, NeuronRelayToHeart = 122, NeuronSenseLowO2 = 123, NeuronSenseHighCO2 = 124, NeuronAbsorbAmino = 125;
        /// <summary>N9: a neuron whose own pool carries Neural drive (in the Brain: the exertion signal) relays it to the Lung.</summary>
        public const int NeuronRelayToLung = 126;
        // glia: take glucose, burn some, ferment the rest to lactate and hand it to the neurons' pool
        public const int GliaAbsorbGlucose = 140, GliaMetabGlucose = 141, GliaGlycolysis = 142, GliaExportLactate = 143, GliaAbsorbAmino = 144;

        public void Define(RuleTable t)
        {
            // ---- small structural cells: upkeep 40-60 ATP/tick ----
            t.Add(new Rule { Id = SmallMetabGlucose, Name = "SmallMetabGlucose", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 10, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.SmallAtpLow) } });
            t.Add(new Rule { Id = SmallMetabFat, Name = "SmallMetabFat", Fn = Fn.Metabolise, Recipe = Budget.RFatOx, Quantum = 3, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.SmallAtpLow) } });
            t.Add(new Rule { Id = VesselExertionDrive, Name = "VesselExertionDrive", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = CBrain, Channel = Sig.NeuralDrive, Quantum = Budget.ExertionDrive, AtpCost = 4,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.Demand, 1), Cond.Ge(Op.CellSlot, S.ATP, Budget.SmallAtpLow) } });
            t.Add(new Rule { Id = SmallAbsorbGlucose, Name = "SmallAbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 60, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 20) } });
            t.Add(new Rule { Id = SmallAbsorbFatty, Name = "SmallAbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 10, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 4) } });
            t.Add(new Rule { Id = SmallAbsorbAmino, Name = "SmallAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 40, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 10), Cond.Lt(Op.BodyPermille, 1, 1000) } });

            // ---- working muscle: upkeep 1350-3500 ATP/tick, fat first ----
            t.Add(new Rule { Id = MuscleMetabGlucose, Name = "MuscleMetabGlucose", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 300, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.MuscleAtpLow) } });
            t.Add(new Rule { Id = MuscleMetabFat, Name = "MuscleMetabFat", Fn = Fn.Metabolise, Recipe = Budget.RFatOx, Quantum = 100, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.MuscleAtpRefill), Cond.Ge(Op.CellSlot, S.FattyAcid, Budget.MuscleFatBurnMin) } });
            t.Add(new Rule { Id = MuscleAbsorbFatty, Name = "MuscleAbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 1200, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 300), Cond.Ge(Op.PoolConc, S.FattyAcid, Budget.MuscleFatPoolMin) } });
            t.Add(new Rule { Id = MuscleAbsorbGlucose, Name = "MuscleAbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 1200, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 300), Cond.Ge(Op.PoolConc, S.Glucose, Budget.HeartGlucosePoolMin) } }); // N11: no crumbs
            t.Add(new Rule { Id = MuscleAbsorbAmino, Name = "MuscleAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 200, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 20), Cond.Lt(Op.BodyPermille, 1, 1000) } });

            // ---- contraction: rest rate always; faster when Neural drive in the own pool reaches the level ----
            // N11: the heart burns lactate when glucose and fatty acid run short (as a real heart does). Its lactate enters by exchange
            // (HeartMuscle VolLactate); one burn covers about two ticks of upkeep plus a contraction.
            t.Add(new Rule { Id = HeartBurnLactate, Name = "HeartBurnLactate", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = Budget.HeartLactateBurn, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.MuscleAtpLow) } });
            t.Add(new Rule { Id = HeartContractDriven, Name = "HeartContractDriven", Fn = Fn.Move, Target = Target.OwnPool, Quantum = Budget.HeartWorkDriven, AtpCost = Budget.HeartContractAtp * Budget.HeartWorkDriven / Budget.HeartWorkRest,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.DriveToMuscle), Cond.Ge(Op.CellSlot, S.ATP, Budget.MuscleAtpReserve) } });
            t.Add(new Rule { Id = HeartContractRest, Name = "HeartContractRest", Fn = Fn.Move, Target = Target.OwnPool, Quantum = Budget.HeartWorkRest, AtpCost = Budget.HeartContractAtp,
                Conds = new[] { Cond.Ge(Op.CellSlot, S.ATP, Budget.MuscleAtpReserve) } });
            t.Add(new Rule { Id = BreatheDriven, Name = "BreatheDriven", Fn = Fn.Move, Target = Target.OwnPool, Quantum = Budget.BreathWorkDriven, AtpCost = Budget.BreathContractAtp * Budget.BreathWorkDriven / Budget.BreathWorkRest,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.DriveToMuscle), Cond.Ge(Op.CellSlot, S.ATP, Budget.MuscleAtpReserve) } });
            t.Add(new Rule { Id = BreatheRest, Name = "BreatheRest", Fn = Fn.Move, Target = Target.OwnPool, Quantum = Budget.BreathWorkRest, AtpCost = Budget.BreathContractAtp,
                Conds = new[] { Cond.Ge(Op.CellSlot, S.ATP, Budget.MuscleAtpReserve) } });

            // ---- neurons ----
            t.Add(new Rule { Id = NeuronMetabLactate, Name = "NeuronMetabLactate", Fn = Fn.Metabolise, Recipe = Budget.RLactateOx, Quantum = Budget.NeuronBurnLactate, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.NeuronAtpLow) } });
            t.Add(new Rule { Id = NeuronAbsorbLactate, Name = "NeuronAbsorbLactate", Fn = Fn.Absorb, Slot = S.Lactate, Target = Target.OwnPool, Quantum = Budget.NeuronTakeLactate, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.Lactate, 300) } });
            t.Add(new Rule { Id = NeuronAbsorbAmino, Name = "NeuronAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 100, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 20), Cond.Lt(Op.BodyPermille, 1, 1000) } });
            // motor relay: drive arriving in the neuron's own pool is passed on to the heart (the two Lung motor neurons -> Heart; N2: no Heart neuron)
            t.Add(new Rule { Id = NeuronRelayToHeart, Name = "NeuronRelayToHeart", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = CHeart, Channel = Sig.NeuralDrive, Quantum = Budget.RelayDrive, AtpCost = 20,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.RelayLevel) } });
            t.Add(new Rule { Id = NeuronRelayToLung, Name = "NeuronRelayToLung", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = CLung, Channel = Sig.NeuralDrive, Quantum = Budget.ExertionRelayDrive, AtpCost = 20,
                Conds = new[] { Cond.Ge(Op.PoolSignal, Sig.NeuralDrive, Budget.ExertionRelayLevel), Cond.Lt(Op.PoolSignal, Sig.NeuralDrive, Budget.RelayLevel) } });
            // sensing the blood across the neuron's own vessel wall: low O2 or high CO2 -> drive to the breathing muscle's pool (Lung)
            t.Add(new Rule { Id = NeuronSenseLowO2, Name = "NeuronSenseLowO2", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = CLung, Channel = Sig.NeuralDrive, Quantum = Budget.SenseDrive, AtpCost = 20,
                Conds = new[] { Cond.Lt(Op.PairedConc, S.O2, Budget.SenseO2Low) } });
            t.Add(new Rule { Id = NeuronSenseHighCO2, Name = "NeuronSenseHighCO2", Fn = Fn.Connect, Target = Target.Compartment, TargetComp = CLung, Channel = Sig.NeuralDrive, Quantum = Budget.SenseDrive, AtpCost = 20,
                Conds = new[] { Cond.Ge(Op.PairedConc, S.CO2, Budget.SenseCO2High) } });

            // ---- glia ----
            t.Add(new Rule { Id = GliaMetabGlucose, Name = "GliaMetabGlucose", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 100, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, Budget.GliaAtpLow) } });
            t.Add(new Rule { Id = GliaAbsorbGlucose, Name = "GliaAbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 1500, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 500) } });
            t.Add(new Rule { Id = GliaExportLactate, Name = "GliaExportLactate", Fn = Fn.Transport, Slot = S.Lactate, Target = Target.OwnPool, Quantum = 2000, AtpCost = 2, Conds = new[] { Cond.Ge(Op.CellSlot, S.Lactate, 400) } });
            t.Add(new Rule { Id = GliaGlycolysis, Name = "GliaGlycolysis", Fn = Fn.Metabolise, Recipe = Budget.RGlycolysis, Quantum = 800,
                Conds = new[] { Cond.Lt(Op.PoolConc, S.Lactate, Budget.GliaLactateTarget), Cond.Ge(Op.CellSlot, S.Glucose, 100) } });
            t.Add(new Rule { Id = GliaAbsorbAmino, Name = "GliaAbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 60, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 20), Cond.Lt(Op.BodyPermille, 1, 1000) } });
        }

        const int CHeart = Budget.CHeart, CLung = Budget.CLung, CBrain = Budget.CBrain;
    }
}
