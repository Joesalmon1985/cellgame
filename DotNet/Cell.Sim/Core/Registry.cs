using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace Cell.Sim
{
    /// <summary>Discovers every cell type, compartment, scenario, rule set, death criterion, physiology step and budget
    /// entry by attribute + numeric id, sorted by id. Adding a file never needs a shared list edited. Duplicate ids fail.
    /// Built once per process for a given assembly set (immutable afterwards).</summary>
    public sealed class Registry
    {
        public readonly RuleTable Rules = new RuleTable();
        public readonly Recipe[] RecipeById;
        public readonly TypeDef[] TypeById;          // dense by id; null = absent
        public readonly CompartmentDef[] CompById;   // dense by id
        public readonly SortedDictionary<int, Type> Scenarios = new SortedDictionary<int, Type>();
        public readonly List<KeyValuePair<int, IDeathCriterion>> Criteria = new List<KeyValuePair<int, IDeathCriterion>>();
        public readonly List<KeyValuePair<int, IPhysiology>> Physiology = new List<KeyValuePair<int, IPhysiology>>();
        public readonly SortedDictionary<int, TypeBudget> TypeBudgets = new SortedDictionary<int, TypeBudget>();
        public readonly SortedDictionary<int, CompBudget> CompBudgets = new SortedDictionary<int, CompBudget>();
        public readonly SortedDictionary<int, Type> Fixtures = new SortedDictionary<int, Type>();

        static Registry defaultRegistry;
        static readonly object gate = new object();
        /// <summary>Registry over Cell.Sim alone (adult, bench, embryo files).</summary>
        public static Registry Default { get { lock (gate) return defaultRegistry ??= new Registry(); } }

        public Registry(params Assembly[] extra)
        {
            var asms = new List<Assembly> { typeof(Registry).Assembly };
            foreach (var a in extra) if (a != null && !asms.Contains(a)) asms.Add(a);
            var types = asms.SelectMany(a => a.GetTypes()).OrderBy(t => t.FullName, StringComparer.Ordinal).ToArray();

            int maxRecipe = Budget.Recipes.Max(r => r.Id);
            RecipeById = new Recipe[maxRecipe + 1];
            foreach (var r in Budget.Recipes) { if (RecipeById[r.Id] != null) throw new InvalidOperationException("duplicate recipe " + r.Id); RecipeById[r.Id] = r; }

            // Budget entries: static fields of TypeBudget / CompBudget in [BudgetFile] classes.
            foreach (var t in types.Where(t => t.GetCustomAttributes<BudgetFileAttribute>().Any()))
                foreach (var f in t.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).OrderBy(f => f.Name, StringComparer.Ordinal))
                {
                    if (f.FieldType == typeof(TypeBudget)) { var b = (TypeBudget)f.GetValue(null); if (TypeBudgets.ContainsKey(b.Id)) throw new InvalidOperationException("duplicate type budget " + b.Id); TypeBudgets.Add(b.Id, b); }
                    else if (f.FieldType == typeof(CompBudget)) { var b = (CompBudget)f.GetValue(null); if (CompBudgets.ContainsKey(b.Id)) throw new InvalidOperationException("duplicate compartment budget " + b.Id); CompBudgets.Add(b.Id, b); }
                }

            var ruleSets = Collect<RuleSetAttribute>(types, a => a.Id);
            foreach (var kv in ruleSets) ((IRuleSet)Activator.CreateInstance(kv.Value)).Define(Rules);

            var cellTypes = Collect<CellTypeAttribute>(types, a => a.Id);
            TypeById = new TypeDef[(cellTypes.Count == 0 ? 0 : cellTypes.Keys.Max()) + 1];
            foreach (var kv in cellTypes)
            {
                var d = new TypeDef { Id = kv.Key, Name = kv.Value.Name };
                ((ICellType)Activator.CreateInstance(kv.Value)).Define(d);
                d.Id = kv.Key;
                if (!TypeBudgets.TryGetValue(d.Id, out d.B)) throw new InvalidOperationException("cell type " + d.Id + " " + d.Name + " has no TypeBudget with the same id");
                foreach (var rr in d.Rules) Rules.Get(rr.RuleId); // validate
                TypeById[d.Id] = d;
            }

            var comps = Collect<CompartmentAttribute>(types, a => a.Id);
            CompById = new CompartmentDef[(comps.Count == 0 ? 0 : comps.Keys.Max()) + 1];
            foreach (var kv in comps)
            {
                var d = new CompartmentDef { Id = kv.Key, Name = kv.Value.Name };
                ((ICompartment)Activator.CreateInstance(kv.Value)).Define(d);
                d.Id = kv.Key;
                if (!CompBudgets.TryGetValue(d.Id, out d.B)) throw new InvalidOperationException("compartment " + d.Id + " " + d.Name + " has no CompBudget with the same id");
                CompById[d.Id] = d;
            }

            foreach (var kv in Collect<ScenarioAttribute>(types, a => a.Id)) Scenarios.Add(kv.Key, kv.Value);
            foreach (var kv in Collect<FixtureAttribute>(types, a => a.Id)) Fixtures.Add(kv.Key, kv.Value);
            foreach (var kv in Collect<DeathCriterionAttribute>(types, a => a.Id)) Criteria.Add(new KeyValuePair<int, IDeathCriterion>(kv.Key, (IDeathCriterion)Activator.CreateInstance(kv.Value)));
            foreach (var kv in Collect<PhysiologyAttribute>(types, a => a.Id)) Physiology.Add(new KeyValuePair<int, IPhysiology>(kv.Key, (IPhysiology)Activator.CreateInstance(kv.Value)));
        }

        static SortedDictionary<int, Type> Collect<TA>(Type[] types, Func<TA, int> id) where TA : Attribute
        {
            var map = new SortedDictionary<int, Type>();
            foreach (var t in types)
            {
                var a = t.GetCustomAttribute<TA>();
                if (a == null) continue;
                int k = id(a);
                if (map.ContainsKey(k)) throw new InvalidOperationException(typeof(TA).Name + " id " + k + " used by both " + map[k].FullName + " and " + t.FullName);
                map.Add(k, t);
            }
            return map;
        }

        public TypeDef Type(int id) => id >= 0 && id < TypeById.Length && TypeById[id] != null ? TypeById[id] : throw new KeyNotFoundException("cell type " + id);
        public CompartmentDef Comp(int id) => id >= 0 && id < CompById.Length && CompById[id] != null ? CompById[id] : throw new KeyNotFoundException("compartment " + id);

        public IScenario Scenario(int id)
        {
            if (!Scenarios.TryGetValue(id, out var t)) throw new KeyNotFoundException("scenario " + id);
            return (IScenario)Activator.CreateInstance(t);
        }

        public IEnumerable<CompartmentDef> CompsOf(Graph g) => CompById.Where(c => c != null && (c.Graph == g || (g == Graph.Life && (c.Graph == Graph.Adult || c.Graph == Graph.Embryo))));
    }
}

namespace Cell.Sim
{
    public static class RegistryExtensions
    {
        /// <summary>Find a fixture by name (case-insensitive) or numeric id.</summary>
        public static IFixture Fixture(this Registry reg, string nameOrId)
        {
            foreach (var kv in reg.Fixtures)
            {
                var f = (IFixture)System.Activator.CreateInstance(kv.Value);
                if (kv.Key.ToString() == nameOrId || string.Equals(f.Name, nameOrId, System.StringComparison.OrdinalIgnoreCase)) return f;
            }
            throw new System.Collections.Generic.KeyNotFoundException("fixture " + nameOrId);
        }
    }
}
