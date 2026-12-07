# Cellular Life: INTERFACES

**FROZEN at G1, 7 Dec 2026 (kernel agent K).** Changing anything in this file, or a signature it names, needs a row in `DECISIONS.md` written by the master. Adding files never needs a change here.

Code: `DotNet/Cell.Sim` (library, `net10.0`, C# 9, namespace `Cell.Sim`), `DotNet/Cell.Run` (`cell-run`), `DotNet/Cell.Tests` (NUnit). Model: `DESIGN.md`. Numbers: `BUDGET.md`.

## 1. The one rule for parallel agents

Everything is discovered by **attribute + numeric id**, sorted by id, by `Registry` (`Core/Registry.cs`). You add **new files**; you never edit a shared list. Duplicate ids fail at registry construction (every test fails loudly, so collisions are caught at once).

| Thing | Attribute | Interface | Where |
|---|---|---|---|
| Cell type | `[CellType(id)]` | `ICellType.Define(TypeDef)` | `Cell.Sim/Types/<Name>.cs` |
| Compartment | `[Compartment(id)]` | `ICompartment.Define(CompartmentDef)` | `Cell.Sim/Compartments/<Name>.cs` |
| Rules (genome entries) | `[RuleSet(id)]` | `IRuleSet.Define(RuleTable)` | `Cell.Sim/Rules/<Agent>Rules.cs` |
| Scenario | `[Scenario(id)]` | `IScenario { Name; Define(ScenarioBuilder) }` | `Cell.Sim/Scenarios/S0x<Name>.cs` |
| Budget entries | `[BudgetFile(id)]` on a static class | public static fields of type `TypeBudget` / `CompBudget` | `Cell.Sim/Budget/Budget<Loop>.cs` |
| Organism death criterion | `[DeathCriterion(id)]` | `IDeathCriterion.Check(World) -> string cause or null` | `Cell.Sim/Criteria/<Name>.cs` |
| Passive organ physiology step | `[Physiology(id)]` | `IPhysiology.Step(World)` | `Cell.Sim/Physiology/<Name>.cs` |
| World builder (fixture) | `[Fixture(id)]` | `IFixture { Name; Build(seed, Registry) }` | `Cell.Sim/Fixtures/<Name>.cs` |
| Clamp / dish feed (tests only) | none (never registered) | `ITestBoundary.Apply(World)` | `Cell.Tests/Fixtures/` |

`Registry.Default` scans `Cell.Sim` only. Tests that need test-only types/compartments use `new Registry(typeof(SomeTestClass).Assembly)` (see `Cell.Tests/Fixtures/Dish.cs`, `DishWorld.Reg`).

### Id ranges (one range per agent; stay inside yours)

| Owner | Type ids | Compartment ids | Rule ids | RuleSet id | Scenario ids | Criterion ids | Physiology ids | Fixture ids | BudgetFile id |
|---|---|---|---|---|---|---|---|---|---|
| K kernel | 90-99 (placeholders) | 0-13 (adult graph files) | 1-99 | 0 | 1 (S01 shell) | 1-3 | - | 90 (placeholder) | 0 (Core) |
| A gas & circulation | 1, 5, 6, 7, 12, 14 | (owns 0-4) | 100-199 | 1 | 4 | 10-19 | 100-199 | - | 1 (Gas) |
| B fuel | 10, 11, 13, 15, 17 | (owns 5, 6, 8, 9, 12) | 200-299 | 2 | 2 (S01 file is B's from P2) | 20-29 | 200-299 | - | 2 (Fuel) |
| C water, waste, blood line | 8, 9, 16, 18, 19 | (owns 7, 10, 11) | 300-399 | 3 | - | 30-39 | 300-399 | - | 3 (Water) |
| D defence | 2, 3, 4 | (owns 13) | 400-499 | 4 | 5, 6 | 40-49 | 400-499 | - | 4 (Defense) |
| E embryo | 30-49 | 20-39 (Graph.Embryo) | 500-599 | 5 | 0 (S00) | 50-59 | 500-599 | 2 (embryo) | 5 (Embryo, new file) |
| F bench/report/challenges | - | - | 600-699 | 6 | 3, 7 | 60-69 | 600-699 | - | 6 if needed |
| I integration | - | - | 700-799 | 7 | 8-19 | 70-79 | 700-799 | 1 (adult) | - |
| Tests | 200-299 | 40-49 (Graph.Dish) | 900-999 | 8-9 | 900+ | 900+ | 900+ | - | 100+ |

The adult type ids 1-19 and compartment ids 0-13 are constants in `Budget` (`Budget.TRedCell`, `Budget.CLung`, ...; defined in `BudgetGas.cs`). Use the constants.

## 2. File ownership for P2 (who edits what)

| Agent | Owns (may edit / add) |
|---|---|
| A | `Budget/BudgetGas.cs`; `Compartments/{Arterial,Venous,Lung,Brain,Heart}.cs`; new `Types/{RedCell,Neuron,Glia,VesselLining,Alveolar,HeartMuscle}.cs`; new `Rules/GasRules.cs`; new `Scenarios/S04LowOxygen.cs`; new `Physiology/Gas*.cs`; new `Cell.Tests/Gas/*.cs` |
| B | `Budget/BudgetFuel.cs`; `Compartments/{Gut,Liver,Muscle,Fat,Pancreas}.cs`; new `Types/{FatCell,GutLining,SkeletalMuscle,LiverCell,BetaCell}.cs`; new `Rules/FuelRules.cs`; `Scenarios/S01Healthy.cs`; new `Scenarios/S02Fasting.cs`; new `Physiology/Fuel*.cs`; new `Cell.Tests/Fuel/*.cs` |
| C | `Budget/BudgetWater.cs`; `Compartments/{Kidney,Skin,Marrow}.cs`; new `Types/{Skin,Fibroblast,KidneyTubule,BloodStem,Progenitor}.cs`; new `Rules/WaterRules.cs`; new `Physiology/Water*.cs`; new `Cell.Tests/Water/*.cs` |
| D | `Budget/BudgetDefense.cs`; `Compartments/Lymph.cs`; new `Types/{Platelet,Phagocyte,Lymphocyte}.cs`; new `Rules/DefenseRules.cs`; new `Scenarios/S05*.cs`, `S06*.cs`; new `Cell.Tests/Defense/*.cs` |

**Frozen core (master only):** everything in `Core/`, `Budget/BudgetCore.cs`, `Budget/BudgetModel.cs`, `Budget/BudgetTypes.cs`, `Rules/CoreRules.cs`, `Criteria/CoreCriteria.cs`, `Fixtures/FixtureBuilder.cs`, the `Upkeep` value of every `TypeBudget`, and `Budget.Recipes`. An agent that needs one of these changed says so in its report.

Inside a loop budget file an agent may change any number except `Upkeep`, may add fields' values (`ActionAtp`, mixes, volumes, thresholds, `Place`, compartment volumes and shares, diet, excretion) but must keep the budget tests green (`BudgetTests`: diet = designed use, energy made = spent, shares in band, marrow capacity, counts 3,000).

## 3. How to add a cell type

1. Make sure a `TypeBudget` with the same id exists in your budget file (it does for the 19 adult types). Fields: see `Budget/BudgetTypes.cs` (body, upkeep, lifespan, fuel mix, exchange volumes, need thresholds, starting inventory, `DivisionsPerDayCap`, `Burst`, light-cell activation).
2. Add `Cell.Sim/Types/<Name>.cs`:

```csharp
using R = Cell.Sim.Rules.GasRules;           // your rule ids
namespace Cell.Sim.Types
{
    [CellType(Budget.THeartMuscle)]
    public sealed class HeartMuscle : ICellType
    {
        public void Define(TypeDef t)
        {
            t.Name = "HeartMuscle";
            t.Roles = Role.Pump;                  // Role flags: VesselLining, GasSurface, Neuron, Pump, Light, Circulating
            t.Rule(R.ContractFast, 25)            // ordered: the first rule whose condition holds and whose cost is paid acts
             .Rule(R.MetaboliseFat)
             .Rule(Rules.CoreRules.MetaboliseGlucose)
             .Rule(R.ContractRest);               // second argument = this type's quantum (0 = the rule's default)
        }
    }
}
```

3. `Role.Light` types evaluate no rules (red cells, platelets in transit). `Role.Circulating` rule cells ride blood flow while in a blood pool (phagocytes). A light type can turn into a rule type when a signal in its pool reaches a level (`TypeBudget.ActivateOnSignal = channel + 1`, `ActivateLevel`, `ActivateType`), counted as differentiation.
4. Roles the kernel reads: `VesselLining` (counted per compartment: capillary exchange rate and organ flow share), `GasSurface` (counted in the Pulmonary compartment: Air exchange), `Pump` (Move work drives cardiac output; organism dies when all are dead), `Neuron` (organism dies when all are dead).

## 4. How to add a rule (genome entry)

In your `[RuleSet(n)]` file, `t.Add(new Rule { ... })` with an id in your range. Fields by function:

| Fn | Uses | Effect (one action) | Fails (falls through to next rule) when |
|---|---|---|---|
| Absorb | `Slot` (pool substance), `Target` = OwnPool / PairedPool / Exterior (lumen, maternal pool) / Compartment / CompartmentBlood, `Quantum`, `AtpCost` | moves min(Quantum, available) from the source pool into the cell | source empty, ATP < cost |
| Transport | `Slot`, `Target` (OwnPool, PairedPool, Compartment, CompartmentBlood; Exterior = lumen pool, or the Urine / BodySurface sink through the ledger) | moves min(Quantum, held) out of the cell | holds none, ATP < cost |
| Metabolise / Synthesise / Store | `Recipe` (id in `Budget.Recipes`), `Quantum` = max applications | applies the recipe n = min(Quantum, what inputs and ATP allow) times | n = 0 |
| Move | `Target` OwnPool = contraction work (`Pump` role -> cardiac output; in the Pulmonary compartment -> breathing; else `World.Work[comp]`), PairedPool / Compartment / CompartmentBlood = migrate | `Quantum` work units, or relocation | ATP < cost |
| Signal / Connect | `Channel`, `Target` (OwnPool, PairedPool, Compartment = tissue pool of `TargetComp`, CompartmentBlood) | adds `Quantum` to the signal | ATP < cost |
| Defend | - | removes min(Quantum, load) pathogen in own pool | no pathogen |
| Repair | - | lowers own damage by Quantum; if undamaged, lowers the pool's Damage signal | nothing to repair |
| Divide | `AtpCost` | needs body >= 2x designed body (AA and FA); daughter gets half of every slot | body short, ATP short, no free slot |
| Differentiate | `TargetType`, `Burst`, `AtpCost` | Burst 0: the cell becomes TargetType. Burst n: n daughters of TargetType, each given exactly the designed body of TargetType from the mother's body plus a share of her free slots; the mother keeps her type | body short, no slots |

Conditions: at most two `Cond` per rule, all must hold. Operands (`Op`): `CellSlot(slot)`, `PoolConc(s)` (= amount*1000/volume of own pool), `PairedConc(s)` (the other side of the own vessel wall), `PoolSignal(ch)`, `Damage`, `Age`, `BodyPermille(0 = min, 1 = AA, 2 = FA)`, `PoolPathogen`, `Always`. `Cond.Lt(op, index, value)` / `Cond.Ge(...)`. Conditions read only the cell and its own pool (plus the paired pool across its own wall). No memory, no planning.

`AtpCost` is per action (not per quantum). Recipe ATP (`AtpIn`) is per application and comes on top.

## 5. How to add a compartment

1. Add a `CompBudget` (same id) in your budget file: volumes (`BloodVol`, `TissueVol`, `ExteriorVol` for lumen/maternal), `VesselShare` (permille of cardiac output, systemic only), `CapRate` (capillary-tissue exchange per 1024 per tick at the designed vessel count), `DesignVessels`, `Capacity` (cells, for Crowding), starting amounts (`BloodStart`, `TissueStart`, `ExteriorStart`, pairs `(substance, amount)`; `Budget.Plasma(vol)` and `Budget.Interstitial(vol)` give the standard mix), `LinkRate` (embryo).
2. Add `Cell.Sim/Compartments/<Name>.cs`:

```csharp
[Compartment(21)]
public sealed class Inner : ICompartment
{
    public void Define(CompartmentDef c) { c.Name = "Inner"; c.Graph = Graph.Embryo; c.Kind = CompKind.Standalone; c.Exterior = Iface.None; c.Links.Add(20); }
}
```

Kinds: `ArterialTrunk`, `VenousTrunk`, `Pulmonary` (Air exchange happens at its blood pool), `Systemic` (gets cardiac output by vessel share), `Standalone` (no flow; tissue pools exchange with `Links` partners at `LinkRate`). A world contains every compartment of one `Graph` (Adult, Embryo, Dish). Pools: compartment local index `c` has blood pool `3c`, tissue pool `3c+1`, exterior pool `3c+2` (`World.BloodPool(id)`, `TissuePool(id)`, `ExteriorPool(id)`).

## 6. How to add a scenario

```csharp
[Scenario(2)]
public sealed class S02Fasting : IScenario
{
    public string Name => "S02 Fasting";
    public void Define(ScenarioBuilder b)
    {
        b.Name = Name; b.Days = 6;
        b.Meal(420, Budget.TicksPerDay, g, aa, fa, 0, min, end: 1440);   // start, period, amounts..., end tick (exclusive)
        b.Meal(420 + 4 * 1440, Budget.TicksPerDay, g, aa, fa, 0, min);
        b.Water(600, Budget.TicksPerDay, w);
    }
}
```

Events (`ScenarioBuilder`): `Meal`, `Water` (into GutLumen), `AirO2(tick, percent)`, `Injury(tick, comp, cellsKilled, bloodPermille, damageSignal)` (blood leaves through BodySurface), `Pathogen(tick, comp, load)`, `Exertion(start, period, comp, level, duration)` (sets the Demand signal in the tissue pool), `Maternal(start, period, comp, amounts[])`, `Removal(tick, type, comp = -1, count = -1)`. Events fire when `tick == start + k*period` and `tick < end`; they are applied before `World.Step`, so a scenario has no state. Text form: `ScenarioText.Parse` (format in `Core/Scenario.cs`; `cell-run run --scenario path.txt`).

## 7. How to add a budget entry

Add a `public static readonly TypeBudget X = new TypeBudget { Id = ..., ... }` (or `CompBudget`) to your `[BudgetFile]` class (all are `public static partial class Budget` except test files). The registry collects every such field. Then run `cell-run budget` and the `BudgetTests`. The paper model is `Budget/BudgetModel.cs` (adult ids 1-19 only).

## 8. How to add a clamp (tests only)

Clamps are `ITestBoundary` objects in `Cell.Tests` with `Clamp` in the class name; they are added to `world.TestBoundaries` after `FixtureBuilder.Build()` and run at the start of every tick. Existing: `PoolClamp(pool, substance, amount)` (adds/removes through `Iface.Clamp`, so the ledger still balances) and `SignalClamp(pool, channel, level)`. Static tests fail if any Cell.Sim source mentions `Clamp` or uses `Iface.Clamp` / `Iface.TestDish`, or if any registered Cell.Sim fixture returns a world with test boundaries. Report every result that depends on a clamp as fixture evidence.

## 9. How to add an organism-death criterion

```csharp
[DeathCriterion(11)]
public sealed class NoArterialOxygen : IDeathCriterion
{
    public string Check(World w) => /* condition */ false ? "arterial oxygen exhausted" : null;
}
```

Checked after every tick in id order; the first non-null cause sets `World.OrganismDead`, `DeathTick`, `DeathCause`; `Simulation` runs to the end of that day and stops. Kernel criteria: all neurons dead, all pumps dead (each only if the fixture had some at tick 0), living rule-evaluating cells below `Budget.MinLivingPermille` of tick 0.

## 10. How to add a fixture (world builder)

```csharp
[Fixture(1)]
public sealed class AdultFixture : IFixture
{
    public string Name => "adult";
    public World Build(ulong seed, Registry reg)
    {
        var fb = new FixtureBuilder(reg, Graph.Adult, seed, capacity: 6000);   // pools filled from CompBudgets
        foreach (var kv in reg.TypeBudgets) if (kv.Key >= 1 && kv.Key <= 19) fb.PlaceFromBudget(kv.Value, kv.Key);
        return fb.Build();                                                        // seals: no more spawns; fixes ledger stock 0
    }
}
```

`FixtureBuilder` is the only spawn point outside Divide/Differentiate and works only at tick 0. `SpawnMany(type, comp, n, inBlood)`, `SpawnAcrossBlood(type, n)`, `PlaceFromBudget`, `SetPool`. Cells with a lifespan get a random starting age. `cell-run ... --fixture adult` finds it by name.

## 11. Physiology steps (passive organ hooks)

`[Physiology(id)] IPhysiology.Step(World w)` runs every tick, in id order, before blood flow. Use it only for passive physics the rule engine cannot express (for example pathogen growth). It may move matter between pools and cells and may use `World.ExternalIn/ExternalOut/ExternalOutFromCell` with a named interface (`Iface.Air`, `GutLumen`, `Urine`, `BodySurface`, `Maternal`) only. It must not create cells (no API exists) and must not change counts directly; to kill use `World.Kill(i, cause)`. It must iterate in index order and use `World.Rng` for randomness.

## 12. World API used by agents and tests

- State (flat arrays, read freely): `PoolAmt[pool*World.PS + s]`, `PoolVol[pool]`, `PoolSig[pool*World.NSig + ch]`, `Pathogen[pool]`, `CType[i]`, `CPool[i]`, `Inv[i*World.CS + slot]`, `CDamage`, `CAge`, `CDeathAge`, `CAlive`, `CLastCause`, `CountByType[type]`, `VesselCount[c]`, `GasSurfaceCount[c]`, `CellsInPool[pool]`, `CardiacOutput`, `PumpWorkPrev`, `BreathWorkPrev`, `Work[c]`/`WorkPrev[c]`, `AirO2Percent`, `Tick`, `Live`, `High` (iterate `0..High-1`, skip dead).
- Helpers: `Amount(pool, s)`, `Signal(pool, ch)`, `SetSignal`, `AddSignal`, `CellSlot(i, slot)`, `BodyPermille(i)`, `CountRole(role)`, `Count0Role(role)`, `Paired(pool)`, `LocalOfComp[id]`, `FindExteriorPool(iface)`, `RemoveCells(type, comp, count, cause)`, `Injure(...)`, `Kill(i, cause)`, `KillOutside(i, cause, iface)`.
- Matter crosses the boundary only through `ExternalIn(iface, pool, s, amount)`, `ExternalOut(iface, pool, s, amount)`, `ExternalOutFromCell(iface, cell, slot, amount)`.
- Ledgers: `World.Ledger` (`Ext`, `RecipeNet`, `RecipeNetComp`, `CapToTissue`, ATP made/upkeep/action/death heat, `Count0`, `Births`, `BurstBirths`, `DiffIn`, `DiffOut`, `Deaths[type*CauseInfo.Count + cause]`); `World.CheckLedgers()` returns residuals (`Balanced`).
- `World.Hash()` (FNV-1a over the full state), `Checkpoint.Save(world) -> byte[]`, `Checkpoint.Load(registry, bytes) -> World` (re-add test boundaries yourself).
- `Simulation(world, scenario)`: `StepTick()`, `RunDays(n)`, `RunUntil(tick)`, `Days` (`DayEnd`: day, hash, ledger check, counts), `RecordDays`, `OnTick` (observer only).

## 13. Runner

`cell-run run [--fixture placeholder|adult|<id>] [--scenario <id>|<file>] [--days N] [--seed S] [--out dir] [--check] [--trace N]` (exit 1 on any ledger residual or, with `--check`, any hash difference between two runs); `cell-run bench [--fixture ...] [--days 30]`; `cell-run budget [--compare --fixture ... --days N]`; `report` and `ablate` exit 3 (not yet implemented). Output belongs under `out/cell/`.

## 14. Checks

`powershell -NoProfile -ExecutionPolicy Bypass -File AgentScripts/cell-check.ps1`: clean Release build, the full suite with output in `out/cell/check-tests.txt`, the guard (`git diff --name-only main...HEAD` plus uncommitted and untracked files must stay inside `DotNet/Cell.*`, `DotNet/Cell.sln`, `docs/cellular/`, `AgentScripts/cell-check.ps1`, `CLAUDE.md`, `README.md`, `.gitignore`), and a 1-day health run with ledgers and determinism. Exit 0 only if all pass.
