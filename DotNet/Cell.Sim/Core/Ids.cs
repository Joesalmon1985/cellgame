using System;

namespace Cell.Sim
{
    /// <summary>The 12 conserved substances, plus two cell-only body slots (structural amino acids and fatty acids).
    /// Body slots count as AminoAcid and FattyAcid in the matter ledger. ATP lives in cells only and carries no matter.</summary>
    public static class S
    {
        public const int O2 = 0, CO2 = 1, Water = 2, Glucose = 3, AminoAcid = 4, FattyAcid = 5,
            Glycogen = 6, StoredFat = 7, Urea = 8, Lactate = 9, Mineral = 10, ATP = 11;
        public const int Count = 12;
        public const int BodyAA = 12, BodyFA = 13;
        public const int CellSlots = 14;
        /// <summary>Pool-side substances (ATP never leaves a cell).</summary>
        public const int PoolCount = 11;

        public static readonly string[] Names =
        {
            "O2", "CO2", "Water", "Glucose", "AminoAcid", "FattyAcid", "Glycogen", "StoredFat", "Urea", "Lactate", "Mineral", "ATP",
            "BodyAA", "BodyFA"
        };

        /// <summary>Ledger substance a cell slot belongs to.</summary>
        public static int SubstanceOfSlot(int slot) => slot == BodyAA ? AminoAcid : slot == BodyFA ? FattyAcid : slot;

        public static int Parse(string name)
        {
            for (int i = 0; i < Names.Length; i++)
                if (string.Equals(Names[i], name, StringComparison.OrdinalIgnoreCase)) return i;
            throw new ArgumentException("unknown substance " + name);
        }
    }

    /// <summary>Signal channels: per-pool levels with decay. Not conserved.</summary>
    public static class Sig
    {
        public const int Insulin = 0, Epo = 1, Damage = 2, Crowding = 3, NeuralDrive = 4, Morphogen = 5, Demand = 6;
        public const int Count = 7;
        public static readonly string[] Names = { "Insulin", "Epo", "Damage", "Crowding", "NeuralDrive", "Morphogen", "Demand" };
        /// <summary>Channels carried by blood flow (hormones) and exchanged capillary-tissue.</summary>
        public static bool BloodBorne(int k) => k == Insulin || k == Epo;
    }

    /// <summary>The only places matter may enter or leave the accounted world. Every external flow goes through
    /// <see cref="World.ExternalIn"/>/<see cref="World.ExternalOut"/> with one of these. TestDish and Clamp exist only
    /// for labelled test fixtures; static tests forbid them in Cell.Sim sources outside this file. Divine (G2, MVP.md) carries
    /// matter a player miracle creates or removes (Game commands only).</summary>
    public enum Iface : byte { None = 0, Air = 1, GutLumen = 2, Urine = 3, BodySurface = 4, Maternal = 5, TestDish = 6, Clamp = 7, Divine = 8 }

    public static class IfaceInfo { public const int Count = 9; }

    /// <summary>The twelve active functions.</summary>
    public enum Fn : byte
    {
        None = 0, Absorb = 1, Transport = 2, Metabolise = 3, Synthesise = 4, Store = 5, Move = 6, Signal = 7,
        Connect = 8, Defend = 9, Repair = 10, Divide = 11, Differentiate = 12
    }

    /// <summary>Condition operands. Every operand reads only the cell's own state or its own pool
    /// (PairedConc reads the other pool of the same compartment, i.e. the other side of the cell's own vessel wall).</summary>
    public enum Op : byte
    {
        Always = 0,
        CellSlot = 1,      // own inventory slot amount
        PoolConc = 2,      // own pool: amount * 1000 / volume
        PoolSignal = 3,    // own pool signal level
        Damage = 4,        // own damage (0..Budget.DamageMax)
        Age = 5,           // own age in ticks
        BodyPermille = 6,  // Index 0: min(BodyAA/designAA, BodyFA/designFA) * 1000; Index 1: AA only; Index 2: FA only
        PoolPathogen = 7,  // own pool pathogen load
        PairedConc = 8,    // paired pool (capillary <-> tissue of the same compartment): amount * 1000 / volume
    }

    public enum Cmp : byte { Lt = 0, Ge = 1 }

    /// <summary>Where an action takes from / puts to.</summary>
    public enum Target : byte
    {
        OwnPool = 0,
        PairedPool = 1,   // capillary <-> tissue of the same compartment
        Exterior = 2,     // the compartment's exterior interface (GutLumen pool, Maternal pool, Urine / BodySurface sinks)
        Compartment = 3,  // tissue pool of Rule.TargetComp (nerve connection, hormone to a named compartment)
        CompartmentBlood = 4, // blood pool of Rule.TargetComp
    }

    [Flags]
    public enum Role : int
    {
        None = 0,
        VesselLining = 1,   // counted per compartment: scales capillary exchange and the organ's flow share
        GasSurface = 2,     // counted in the Pulmonary compartment: alveolar surface for Air exchange
        Neuron = 4,         // organism death: all neurons dead
        Pump = 8,           // organism death: all pump (heart muscle) cells dead
        Light = 16,         // light agent: evaluates no rules, rides blood flow (red cells, platelets in transit)
        Placeholder = 32,   // kernel placeholder type (bench / health run only)
        Circulating = 64,   // rule-evaluating cell that also rides blood flow while in a blood pool (phagocytes); leaves flow by Move to the paired (tissue) pool
    }

    /// <summary>Live needs (D8) and other death causes. Order = priority when several are critical.</summary>
    public enum Cause : byte
    {
        None = 0, Energy = 1, Oxygen = 2, Nutrition = 3, Hydration = 4, Waste = 5, Integrity = 6,
        Age = 7, Injury = 8, Removed = 9, Pathogen = 10
    }

    public static class CauseInfo
    {
        public const int Count = 11;
        public static readonly string[] Names = { "None", "Energy", "Oxygen", "Nutrition", "Hydration", "Waste", "Integrity", "Age", "Injury", "Removed", "Pathogen" };
    }

    /// <summary>Life (LC1): one continuous world holding the adult and the embryo compartments, from one founding cell to death.</summary>
    public enum Graph : byte { Adult = 1, Embryo = 2, Dish = 3, Life = 4 }

    public enum CompKind : byte
    {
        Standalone = 0,  // no blood flow (dish, embryo); exchanges via Links only
        ArterialTrunk = 1,
        VenousTrunk = 2,
        Pulmonary = 3,   // Venous -> here -> Arterial; Air exchange at its blood pool
        Systemic = 4,    // Arterial -> here -> Venous, by vessel share
    }
}
