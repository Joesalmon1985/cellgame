namespace Cell.Sim.Rules
{
    /// <summary>Kernel rule set (rule ids 1-99, owner K, frozen at G1): the generic cell's genome and the placeholder roles.
    /// Rule id ranges for later agents: A 100-199, B 200-299, C 300-399, D 400-499, E 500-599, F 600-699.
    /// One RuleSet file per agent (RuleSet id = the range's hundreds digit), never edit another agent's file.</summary>
    [RuleSet(0)]
    public sealed class CoreRules : IRuleSet
    {
        public const int MetaboliseGlucose = 1, AbsorbGlucose = 2, AbsorbAmino = 3, MaintainBodyAA = 4, MaintainBodyFA = 5,
            AbsorbFatty = 6, GrowBodyAA = 7, GrowBodyFA = 8, DivideWhenRoomy = 9, Contract = 11,
            LumenGlucose = 12, LumenAmino = 13, LumenFatty = 14, LumenWater = 15, LumenMineral = 16,
            ExportGlucose = 17, ExportAmino = 18, ExportFatty = 19, ExportWater = 20, ExportMineral = 21;

        /// <summary>Crowding below which a generic cell grows and divides (permille of tissue capacity).</summary>
        public const int RoomyCrowding = 500;

        public void Define(RuleTable t)
        {
            t.Add(new Rule { Id = MetaboliseGlucose, Name = "MetaboliseGlucose", Fn = Fn.Metabolise, Recipe = Budget.RAerobicGlucose, Quantum = 10, Conds = new[] { Cond.Lt(Op.CellSlot, S.ATP, 300) } });
            t.Add(new Rule { Id = AbsorbGlucose, Name = "AbsorbGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.OwnPool, Quantum = 20, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 10) } });
            t.Add(new Rule { Id = AbsorbAmino, Name = "AbsorbAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.OwnPool, Quantum = 40, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 20) } });
            t.Add(new Rule { Id = MaintainBodyAA, Name = "MaintainBodyAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 1000) } });
            t.Add(new Rule { Id = MaintainBodyFA, Name = "MaintainBodyFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 10, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 1000) } });
            t.Add(new Rule { Id = AbsorbFatty, Name = "AbsorbFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.OwnPool, Quantum = 10, AtpCost = 2, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 5) } });
            t.Add(new Rule { Id = GrowBodyAA, Name = "GrowBodyAA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyAA, Quantum = 20, Conds = new[] { Cond.Lt(Op.BodyPermille, 1, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, RoomyCrowding) } });
            t.Add(new Rule { Id = GrowBodyFA, Name = "GrowBodyFA", Fn = Fn.Synthesise, Recipe = Budget.RBuildBodyFA, Quantum = 10, Conds = new[] { Cond.Lt(Op.BodyPermille, 2, 2000), Cond.Lt(Op.PoolSignal, Sig.Crowding, RoomyCrowding) } });
            t.Add(new Rule { Id = DivideWhenRoomy, Name = "DivideWhenRoomy", Fn = Fn.Divide, AtpCost = 50, Conds = new[] { Cond.Lt(Op.PoolSignal, Sig.Crowding, RoomyCrowding), Cond.Ge(Op.BodyPermille, 0, 2000) } });
            t.Add(new Rule { Id = Contract, Name = "Contract", Fn = Fn.Move, Target = Target.OwnPool, Quantum = 10, AtpCost = 30, Conds = new[] { Cond.Ge(Op.CellSlot, S.ATP, 100) } });
            t.Add(new Rule { Id = LumenGlucose, Name = "LumenGlucose", Fn = Fn.Absorb, Slot = S.Glucose, Target = Target.Exterior, Quantum = 400, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.Glucose, 100) } });
            t.Add(new Rule { Id = LumenAmino, Name = "LumenAmino", Fn = Fn.Absorb, Slot = S.AminoAcid, Target = Target.Exterior, Quantum = 200, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.AminoAcid, 100) } });
            t.Add(new Rule { Id = LumenFatty, Name = "LumenFatty", Fn = Fn.Absorb, Slot = S.FattyAcid, Target = Target.Exterior, Quantum = 100, AtpCost = 4, Conds = new[] { Cond.Lt(Op.CellSlot, S.FattyAcid, 50) } });
            t.Add(new Rule { Id = LumenWater, Name = "LumenWater", Fn = Fn.Absorb, Slot = S.Water, Target = Target.Exterior, Quantum = 25000, AtpCost = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.Water, 300000) } });
            t.Add(new Rule { Id = LumenMineral, Name = "LumenMineral", Fn = Fn.Absorb, Slot = S.Mineral, Target = Target.Exterior, Quantum = 100, AtpCost = 1, Conds = new[] { Cond.Lt(Op.CellSlot, S.Mineral, 50) } });
            t.Add(new Rule { Id = ExportGlucose, Name = "ExportGlucose", Fn = Fn.Transport, Slot = S.Glucose, Target = Target.PairedPool, Quantum = 400, AtpCost = 2, Conds = new[] { Cond.Ge(Op.CellSlot, S.Glucose, 100) } });
            t.Add(new Rule { Id = ExportAmino, Name = "ExportAmino", Fn = Fn.Transport, Slot = S.AminoAcid, Target = Target.PairedPool, Quantum = 200, AtpCost = 2, Conds = new[] { Cond.Ge(Op.CellSlot, S.AminoAcid, 100) } });
            t.Add(new Rule { Id = ExportFatty, Name = "ExportFatty", Fn = Fn.Transport, Slot = S.FattyAcid, Target = Target.PairedPool, Quantum = 100, AtpCost = 2, Conds = new[] { Cond.Ge(Op.CellSlot, S.FattyAcid, 50) } });
            t.Add(new Rule { Id = ExportWater, Name = "ExportWater", Fn = Fn.Transport, Slot = S.Water, Target = Target.PairedPool, Quantum = 25000, AtpCost = 1, Conds = new[] { Cond.Ge(Op.CellSlot, S.Water, 300000) } });
            t.Add(new Rule { Id = ExportMineral, Name = "ExportMineral", Fn = Fn.Transport, Slot = S.Mineral, Target = Target.PairedPool, Quantum = 100, AtpCost = 1, Conds = new[] { Cond.Ge(Op.CellSlot, S.Mineral, 50) } });
        }
    }
}
