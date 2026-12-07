using System;
using System.Collections.Generic;

namespace Cell.Sim
{
    // ---------------- Recipes ----------------

    /// <summary>A balanced conversion inside one cell. Inputs and outputs are cell slots (0..13); ATP is separate.
    /// Applied n times: n*In consumed, n*Out produced, n*AtpIn spent, n*AtpOut made. Matter units must balance
    /// (static test <c>RecipeBalanceTests</c>).</summary>
    public sealed class Recipe
    {
        public int Id;
        public string Name;
        public int[] InSlot = Array.Empty<int>(), InAmt = Array.Empty<int>();
        public int[] OutSlot = Array.Empty<int>(), OutAmt = Array.Empty<int>();
        public int AtpIn, AtpOut;

        public Recipe(int id, string name, int atpIn, int atpOut, int[] input, int[] output)
        {
            Id = id; Name = name; AtpIn = atpIn; AtpOut = atpOut;
            Split(input, out InSlot, out InAmt);
            Split(output, out OutSlot, out OutAmt);
        }

        static void Split(int[] pairs, out int[] slots, out int[] amts)
        {
            pairs = pairs ?? Array.Empty<int>();
            if (pairs.Length % 2 != 0) throw new ArgumentException("recipe pairs must be (slot, amount)");
            slots = new int[pairs.Length / 2]; amts = new int[pairs.Length / 2];
            for (int i = 0; i < slots.Length; i++) { slots[i] = pairs[2 * i]; amts[i] = pairs[2 * i + 1]; }
        }

        public long MatterIn() { long m = 0; for (int i = 0; i < InSlot.Length; i++) m += (long)InAmt[i] * Budget.MatterUnit[S.SubstanceOfSlot(InSlot[i])]; return m; }
        public long MatterOut() { long m = 0; for (int i = 0; i < OutSlot.Length; i++) m += (long)OutAmt[i] * Budget.MatterUnit[S.SubstanceOfSlot(OutSlot[i])]; return m; }
    }

    // ---------------- Rules (the genome) ----------------

    public struct Cond
    {
        public Op Op; public byte Index; public Cmp Cmp; public int Value;
        public Cond(Op op, int index, Cmp cmp, int value) { Op = op; Index = (byte)index; Cmp = cmp; Value = value; }
        public static Cond Lt(Op op, int index, int value) => new Cond(op, index, Cmp.Lt, value);
        public static Cond Ge(Op op, int index, int value) => new Cond(op, index, Cmp.Ge, value);
    }

    /// <summary>One entry in the shared rule table. Fields used depend on <see cref="Fn"/>; see INTERFACES.md.</summary>
    public sealed class Rule
    {
        public int Id;
        public string Name;
        public Fn Fn;
        public Cond[] Conds = Array.Empty<Cond>();
        public int Slot;          // Absorb/Transport: cell slot moved
        public int Recipe;        // Metabolise/Synthesise/Store: recipe id
        public Target Target;     // Absorb source / Transport destination / Signal, Connect destination / Move: OwnPool = work, PairedPool = migrate
        public int TargetComp;    // for Target.Compartment / CompartmentBlood
        public int AtpCost;       // ATP per quantum (Absorb, Transport, Move, Signal, Connect, Defend, Repair) or per action (Divide, Differentiate)
        public int Quantum = 1;   // default per-action quantum (types may override)
        public int Channel;       // Signal/Connect: signal channel
        public int TargetType;    // Differentiate
        public int Burst;         // Differentiate: 0 = the cell itself changes type; n > 0 = n daughters of TargetType, cell keeps its type
        /// <summary>R32 (G25): optional by-product recipe run when a Move action on the own pool (work) succeeds: up to
        /// ByQuantum units, limited by the cell's inputs, no extra ATP cost, exactly conserved like any recipe. 0 = none.</summary>
        public int ByRecipe, ByQuantum;
    }

    /// <summary>A rule switched on in a type, with the type's own quantum (0 = rule default).</summary>
    public struct RuleRef
    {
        public int RuleId; public int Quantum;
        public RuleRef(int ruleId, int quantum = 0) { RuleId = ruleId; Quantum = quantum; }
    }

    /// <summary>Rule table: filled by every <see cref="IRuleSet"/> in id order. Duplicate ids fail.</summary>
    public sealed class RuleTable
    {
        readonly SortedDictionary<int, Rule> rules = new SortedDictionary<int, Rule>();
        public Rule Add(Rule r)
        {
            if (rules.ContainsKey(r.Id)) throw new InvalidOperationException("duplicate rule id " + r.Id);
            rules.Add(r.Id, r); return r;
        }
        public Rule Get(int id) { if (!rules.TryGetValue(id, out var r)) throw new KeyNotFoundException("rule " + id); return r; }
        public bool Has(int id) => rules.ContainsKey(id);
        public IEnumerable<Rule> All => rules.Values; // sorted by id
    }

    // ---------------- Cell types ----------------

    /// <summary>A cell type: an ordered list of enabled rules plus its numbers from the budget (<see cref="TypeBudget"/> of the same id).</summary>
    public sealed class TypeDef
    {
        public int Id;
        public string Name;
        public Role Roles;
        public readonly List<RuleRef> Rules = new List<RuleRef>();
        public TypeBudget B;                // filled by the registry
        public bool Light => (Roles & Role.Light) != 0;
        public TypeDef Rule(int ruleId, int quantum = 0) { Rules.Add(new RuleRef(ruleId, quantum)); return this; }
        /// <summary>LC5: an optional rule list used instead of <see cref="Rules"/> in the Life world (Graph.Life) only, for the
        /// developmental program of a continuous organism; empty = the same rules everywhere. Adult and embryo fixtures never read it.</summary>
        public readonly List<RuleRef> LifeRules = new List<RuleRef>();
        public TypeDef LifeRule(int ruleId, int quantum = 0) { LifeRules.Add(new RuleRef(ruleId, quantum)); return this; }
    }

    // ---------------- Compartments ----------------

    public sealed class CompartmentDef
    {
        public int Id;
        public string Name;
        public Graph Graph;
        public CompKind Kind;
        public Iface Exterior;                 // None, Air (Pulmonary), GutLumen, Urine, BodySurface, Maternal, TestDish
        public readonly List<int> Links = new List<int>(); // Standalone graphs: tissue<->tissue passive exchange partners (higher id side owns the link)
        public CompBudget B;                   // filled by the registry
        /// <summary>True when the exterior interface keeps a pool inside the accounted world (gut lumen, maternal supply).</summary>
        public bool HasExteriorPool => Exterior == Iface.GutLumen || Exterior == Iface.Maternal;
    }

    // ---------------- Registration attributes and file interfaces ----------------

    [AttributeUsage(AttributeTargets.Class)] public sealed class CellTypeAttribute : Attribute { public readonly int Id; public CellTypeAttribute(int id) { Id = id; } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class CompartmentAttribute : Attribute { public readonly int Id; public CompartmentAttribute(int id) { Id = id; } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class ScenarioAttribute : Attribute { public readonly int Id; public ScenarioAttribute(int id) { Id = id; } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class RuleSetAttribute : Attribute { public readonly int Id; public RuleSetAttribute(int id) { Id = id; } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class DeathCriterionAttribute : Attribute { public readonly int Id; public DeathCriterionAttribute(int id) { Id = id; } }
    [AttributeUsage(AttributeTargets.Class)] public sealed class PhysiologyAttribute : Attribute { public readonly int Id; public PhysiologyAttribute(int id) { Id = id; } }
    /// <summary>Marks a static class holding budget entries (fields of type TypeBudget / CompBudget). Id = file id.</summary>
    [AttributeUsage(AttributeTargets.Class, AllowMultiple = true)] public sealed class BudgetFileAttribute : Attribute { public readonly int Id; public BudgetFileAttribute(int id) { Id = id; } }

    public interface ICellType { void Define(TypeDef t); }
    public interface ICompartment { void Define(CompartmentDef c); }
    public interface IScenario { string Name { get; } void Define(ScenarioBuilder b); }
    public interface IRuleSet { void Define(RuleTable t); }

    /// <summary>Organism death criterion. Checked after every tick. Return a non-null cause to declare death.</summary>
    public interface IDeathCriterion { string Check(World w); }

    /// <summary>A passive organ-physiology step run every tick after blood flow, in id order. It may move matter between
    /// pools and cells, and across the compartment's own exterior interface only through World.ExternalIn/Out.</summary>
    public interface IPhysiology { void Step(World w); }

    /// <summary>Test-only boundary condition (clamps, dish feeds). Never registered; added by test fixtures to World.TestBoundaries.</summary>
    public interface ITestBoundary { void Apply(World w); }
}

namespace Cell.Sim
{
    /// <summary>A named world builder (adult fixture, placeholder body, embryo...). Discovered by id; the runner selects by name or id.
    /// Fixtures in Cell.Sim must not add test boundaries (clamps).</summary>
    [System.AttributeUsage(System.AttributeTargets.Class)] public sealed class FixtureAttribute : System.Attribute { public readonly int Id; public FixtureAttribute(int id) { Id = id; } }
    public interface IFixture { string Name { get; } World Build(ulong seed, Registry reg); }
}
