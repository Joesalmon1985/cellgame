# Cellular Life: DESIGN

Kernel agent K, phase P1, 7 Dec 2026. Refines `MVP_PLAN.md` section 5. Every refinement is a K row in `DECISIONS.md`. Interfaces: `INTERFACES.md` (frozen). Numbers: `BUDGET.md`.

## 1. Time and determinism

- One tick = one simulated minute; a day = 1,440 ticks (`Budget.TicksPerDay`).
- State is integers only (`int` in cells, `long` in pools and ledgers). No float or double anywhere in `Cell.Sim` (lint test).
- One RNG per world: xoshiro256** seeded by splitmix64 (`Core/Rng.cs`), used only for lifespan jitter, starting ages, the arterial branch a light cell takes, and which blood cells are lost in an injury.
- Iteration is by index: compartments sorted by id, pools by index, cells by slot `0..High-1`. No unordered collection in sim paths (lint test). The registry uses `SortedDictionary` and sorts discovered classes by id.
- `World.Hash()` is FNV-1a over the whole state (RNG, pools, signals, pathogen, every live cell, work rings, air, interface ledger). `Simulation` records it at every day end. Tests compare two runs; no test holds a hash constant.
- `Checkpoint.Save/Load` write every array and scalar; a loaded world continues with identical hashes (test). Scenario events are a pure function of the tick, so a scenario carries no state.

## 2. Space: pools

A world holds every compartment of one graph (`Graph.Adult`, `Graph.Embryo`, `Graph.Dish`). Each compartment (local index `c`, sorted by id) has three pools:

| Pool | Index | Use |
|---|---|---|
| blood / capillary | `3c` | trunks (Arterial, Venous) and organ capillaries; volume `CompBudget.BloodVol` |
| tissue fluid | `3c+1` | where fixed cells live; volume `TissueVol` (0 for trunks) |
| exterior | `3c+2` | only for GutLumen and Maternal: outside the body but inside the accounted world |

Each pool holds 11 substances (all but ATP), 7 signal levels and a pathogen load. Concentration = amount / fixed budget volume (water is a substance like any other; its concentration is hydration). Adult graph: Arterial 0, Venous 1, Lung 2, Brain 3, Heart 4, Gut 5, Liver 6, Kidney 7, Muscle 8, Fat 9, Skin 10, Marrow 11, Pancreas 12, Lymph 13. Lung is the `Pulmonary` compartment; the other eleven organs are `Systemic`. No portal vein.

Exterior interfaces: Air (Lung, no pool: an infinite reservoir accounted in the ledger), GutLumen (Gut, pool), Urine (Kidney, sink), BodySurface (Skin, sink: water loss, bleeding), Maternal (embryo, pool). Test fixtures also have TestDish and Clamp.

## 3. Cells: struct of arrays

Per slot: `CType` (short), `CPool`, `Inv[14]` (11 pool substances + ATP + BodyAA + BodyFA), `CDamage`, `CAge`, `CDeathAge` (lifespan with plus or minus 10 % jitter, 0 = never), `CProgress` (blood-flow accumulator), `CBornTick`, `CAlive`, `CLastCause`. Dead slots go on a LIFO free stack and are reused deterministically. Arrays are sized once (`capacity`); the tick loop allocates nothing at steady state (test: at most 1 KB over 600 ticks; the 30-day bench reports 40 bytes over 43,200 ticks).

A cell's own body is `BodyAA` and `BodyFA` (structural amino acids and fatty acids), counted under AminoAcid and FattyAcid in the matter ledger. Division needs twice the designed body; the daughter takes half of every slot. Death returns every slot and the body to the cell's pool; its ATP becomes heat.

Per-type numbers are cached in flat arrays at world creation (upkeep, body, lifespan, exchange volumes, need thresholds, compiled rules).

## 4. The tick

```
World.Step():
  1. test boundaries (clamps, dish feed; tests only)
  2. registered physiology steps (id order)
  3. work rings: cardiac drive = mean pump Move work over the last 4 ticks; breathing drive likewise
  4. blood flow (if the graph has Venous, Pulmonary, Arterial)          [passive]
  5. Air exchange at the Pulmonary blood pool                           [passive]
  6. capillary <-> tissue exchange per organ                            [passive]
  7. link exchange between Standalone tissue pools (embryo)              [passive]
  8. signal decay; Crowding recomputed                                  [passive]
  9. cell pass, slots in order:                                         
       light cell: ride flow, exchange gases, maybe activate, age, death by age
       rule cell:  (Circulating: ride flow) exchange; upkeep; ONE action; body wear; needs -> damage -> death; age
 10. Tick++, organism-death criteria
Simulation: scenario events before Step; day end: ledger check + hash.
```

Scenario events are applied by `ScenarioBuilder.Apply` before `World.Step`.

### Blood flow
Cardiac output `Q = mean pump work * Budget.FlowPerHeartWork` per tick. Venous -> Lung capillary (Q) -> Arterial (Q) -> each systemic capillary (Q x w_i / sum w) -> Venous, where `w_i = VesselShare_i x min(vesselCells_i, 2 x design_i) / design_i`. An organ without vessel lining gets no flow. Each substance moves as `amount x flow / volume` from a snapshot (deltas applied after all edges); if a pool's outflow exceeds its volume the step is split into substeps. Blood-borne signals (Insulin, Epo) move the same way. At rest (Q = 500, blood 5,000) the circuit takes about 10 ticks: circulation is compressed, not real-time (K7).

### Light cells and carriage
A cell in a blood pool accumulates the pool's outflow in `CProgress`; each time it passes the pool volume it moves to the next pool (up to 4 hops per tick). From Arterial the organ is drawn by the RNG weighted by the same flow weights. Red cells carry O2 and CO2 in their inventory by gradient exchange with their current pool (large O2 exchange volume = haemoglobin affinity), loading in the Lung capillary and unloading in organ capillaries. Light cells evaluate no rules, have no upkeep and no needs (D14; K8); they die by age or injury. A light type may turn into a rule type when a signal in its pool reaches a level (platelet at a wound; K9). Rule cells with `Role.Circulating` (phagocytes) ride flow the same way and leave it by a Move rule.

### Breathing
`G = min(1024, mean breathing work x gas-surface cells in the Pulmonary compartment x Budget.AirConductance / 1000)` per 1024. The Lung capillary O2 moves toward `volume x Budget.AirO2Conc x AirO2Percent / 100` by `G/1024` of the difference (in from Air, or out to Air at low air O2), and `G/1024` of its CO2 leaves to Air. Breathing work = Move(OwnPool) actions of cells in the Pulmonary compartment that are not pumps (breathing muscle). Without breathing cells or alveolar cells there is no exchange.

### Exchange by gradient
`Grad(a, va, b, vb, rate)`: the flux into A that moves A toward equal concentration with B, times `rate/1024`. Used cell <-> own pool (O2, CO2, water, urea, lactate, per-type cell-side volumes and rate) and capillary <-> tissue (all dissolved substances except glycogen and stored fat, rate `CapRate x vessel count / design`). Glucose, amino acids, fatty acids and minerals enter and leave cells only by actions (Absorb, Transport). Vessel lining is a conductance, not a per-molecule actor (K4).

### Signals
Insulin, Epo (blood-borne), Damage, Crowding, NeuralDrive, Morphogen, Demand (exertion; K15). Decay per tick by `Budget.SignalDecay1024`. Crowding = cells in the tissue pool x 1000 / `Capacity`, recomputed every tick; blood and exterior pools always read 1000, so nothing grows in transit (K14).

## 5. The rule engine (genome)

One shared `RuleTable` (all rule sets, ids sorted). A type is an ordered list of rule references with a per-type quantum. Each tick a rule-evaluating cell takes the first rule whose conditions hold (at most two, reading only own state, own pool, and the paired pool across its own vessel wall) and whose costs it can pay; that rule acts once; nothing else acts. Semantics per function: `INTERFACES.md` section 4. Recipes (`Budget.Recipes`) are real chemistry in molar masses, so matter balances by construction and a static test checks every recipe.

Rule order is the genome's priority. A rule that always holds starves the rules after it: put rare upkeep rules (absorb when low, rebuild body when worn) before the always-on work rule (lesson from the placeholder pump, K26).

## 6. Needs, damage, death

Per rule cell per tick: upkeep ATP is paid first (unpaid = energy need critical). Then critical needs from real quantities: energy (upkeep unpaid or ATP < `AtpCrit`), oxygen (cell O2 < `O2Crit`), nutrition (body below `NutCritPermille` of design; body wears by `TurnoverAAPerDay`), hydration (cell water < `WaterCrit`), waste (cell CO2, lactate or urea above threshold), integrity (pool Damage signal above `IntegrityCrit`). Each critical need adds `Budget.DamagePerTick[need]`; no critical need heals 2 per tick. Damage 1,000 = death with the first critical need as cause. Age death when `CAge >= CDeathAge`. Injury and removal are causes too. Not live (D8): temperature, acidity, minerals, construction materials, attachment, regulatory signalling.

Organism death: criteria in id order after every tick (`INTERFACES.md` section 9); the run continues to the end of that day and stops.

## 7. Ledgers

- **Matter:** for every substance, `stock now = stock at tick 0 + net flow through every interface + net recipe production`, exactly. Stocks are summed from pools and cells; flows are counted only at `ExternalIn/Out` and recipe application. Also `sum(matter unit x recipe net) = 0` (recipes create no mass).
- **Energy:** `ATP stock = ATP0 + made - upkeep - action costs - ATP lost at death`; every spent unit is heat.
- **Cells:** per type `count = count0 + births + burst births + differentiated in - out - deaths`, deaths by cause.
- Checked at every day end (`Simulation.Days[k].Check`). Per-compartment recipe net and capillary-to-tissue delivery are kept for `cell-run budget --compare`.

## 8. Fixtures, clamps, single-cell life

- `FixtureBuilder` (labelled, tick 0 only) fills pools from the budget, spawns cells, seals the world and fixes the stock-0 of the ledger. Static test: `AllocCell` appears only in `World.cs` (definition, fixture spawn) and in `Divide`/`Differentiate`.
- `PlaceholderBody` (fixture 90, "placeholder"): the 3,000-cell adult placement with every type replaced by a kernel placeholder (light carrier, pump, breather, gut absorber, vessel, alveolar, generic). For the benchmark and the health run only: throughput, not biology. It lives 30 days on S01 with 2,863 of 3,000 cells (133 generic stand-ins for lymphocytes die of oxygen in the small Lymph compartment on day 1).
- Dish (tests): compartments 40/41 in `Graph.Dish`, fed through `Iface.TestDish` by `DishFeed`. One generic cell absorbs, metabolises (6 O2 and 6 CO2 per glucose), keeps its body against wear, grows to two bodies and divides while the dish is roomy, stops at the crowding limit, starves to death with cause Energy when glucose runs out (body returned to the pool), and two cells sharing a pool starve sooner than one.
- Clamps: `Cell.Tests/Fixtures/PoolClamp.cs` (`PoolClamp`, `SignalClamp`), never in Cell.Sim.

## 9. Abstractions and compressions (also listed in DECISIONS)

No portal vein; no digestion (food arrives as glucose, amino acids, fatty acids, water, mineral); stored fat = one fatty acid (no glycerol); glycogen = one glucosyl unit; amino acid = alanine; circulation about 10 ticks per circuit; lifespans compressed about tenfold; progenitor bursts stand for amplifying divisions; red cells and platelets have no metabolism; vessel lining is a conductance; glycogen and stored fat of a dead cell stay in the pool as debris; Crowding replaces contact inhibition.
