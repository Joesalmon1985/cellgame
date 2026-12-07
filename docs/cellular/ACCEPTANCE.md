# Cellular Life: ACCEPTANCE

**FROZEN at G1, 7 Dec 2026 (kernel agent K).** Refines `MVP_PLAN.md` section 6; refinements are K rows in `DECISIONS.md`. A threshold changes only by a recorded decision that says why, and never to make a failing run pass. Fixture evidence (anything run with a clamp or a test boundary) is always reported apart from autonomous evidence.

## Definitions

- **Adult fixture:** the registered `[Fixture(1)] "adult"` world (agent I), with no test boundaries; the S01 scenario file (id 1).
- **Day-0 reference:** the value at the end of tick 0 of the same run (after the fixture is built, before any event).
- **Designed normal bands** (checked on every tick after day 2; ratios against the day-0 reference of the same run):
  - blood glucose = Arterial pool glucose concentration: 50 % to 300 % of day 0;
  - arterial oxygen = Arterial pool O2 + O2 carried by red cells in the Arterial pool: at least 50 % of day 0;
  - blood urea = Venous pool urea concentration: at most 500 % of day 0;
  - body water = total water stock (all pools and cells): 90 % to 110 % of day 0.
- **Critical glucose band (S02):** Arterial glucose concentration below 25 % of day 0.
- **Death from an unmet need:** a death with cause Energy, Oxygen, Nutrition, Hydration, Waste or Integrity.
- Rates (breathing, heart): breathing = `World.BreathWorkPrev`, heart = `World.PumpWorkPrev` (mean Move work over 4 ticks); "rise by at least 20 %" compares the mean over the challenge window with the mean over the 60 ticks before it.

## Always (every test and run)

| # | Line | How checked |
|---|---|---|
| A1 | Matter: zero residual per substance at every day end; recipes create no mass | `DayEnd.Check.Balanced`; `KernelTests`, every run (`cell-run run` exits 1 otherwise) |
| A2 | Energy: ATP stock = made - spent exactly | same check |
| A3 | Cell numbers: count = start + births + bursts + diff in - out - deaths, per type | same check |
| A4 | Determinism: same seed and scenario twice give equal day-end hashes; tests compare two runs, no hash constant | `KernelTests`, `cell-run run --check` |
| A5 | A body alone and the same body among 32 in parallel give equal hashes | agent F |
| A6 | No cell appears except by Divide, Differentiate or the fixture builder at tick 0 | `StaticTests` (source) + `FixtureSpawnIsRefusedAfterBuild` |
| A7 | No Cell.Sim fixture contains a clamp or test boundary; clamps exist only in Cell.Tests | `StaticTests` |
| A8 | No matter source or sink outside Air, GutLumen, Urine, BodySurface, Maternal (tests also TestDish, Clamp) | `StaticTests` (source) + A1 at run time |
| A9 | Integers, own RNG, ordered iteration, no wall clock in Cell.Sim | `DeterminismLintTests` |
| A10 | Cell suite under 2 minutes; `cell-check.ps1` under 3 minutes | `cell-check.ps1` |

## Gate G1 (kernel)

| # | Line | Status at G1 |
|---|---|---|
| K-a | Suite green in under 2 minutes | met: 36 tests, about 3 s |
| K-b | Conservation, determinism, checkpoint continuation tests pass | met |
| K-c | Recipe balance, source/sink, spawn and no-clamp static tests pass | met |
| K-d | Budget three-ledger test passes (diet = use within 0.5 %, ATP made = spent per type within 0.1 %, organ shares in band, marrow and self-renewal capacity cover births, 3,000 cells with the plan's family totals) | met |
| K-e | Single-cell life: absorb, metabolise, maintain, grow and divide, starve with cause, two-cell competition | met (dish fixture, TestDish feed) |
| K-f | First benchmark: 3,000 placeholder cells, full graph, 30 days, at most 20 s (aim at most 8 s) | met: about 4.2 s, 10,400 ticks/s, 40 bytes allocated in the timed loop |
| K-g | `INTERFACES.md` and this file frozen | met |

## Adult body, S01, 30 days, seeds 1, 2, 3 (gate G2)

| # | Line |
|---|---|
| B1 | The organism is alive at day 30 (no criterion fired) |
| B2 | Every type's population at day 30 is within 15 % of day 0 |
| B3 | No neuron and no heart muscle cell dies |
| B4 | Blood glucose, arterial oxygen, blood urea and body water are inside their designed normal bands on at least 95 % of ticks after day 2 |
| B5 | Deaths from an unmet need are at most 1 % of the population per day (30 cells per day at 3,000), every day |
| B6 | Matter, energy and cell ledgers balance at every day end (A1-A3) |

## Removal tests

For each row of the type table in `MVP_PLAN.md` section 5: remove every cell of the type at tick 60 (`ScenarioBuilder.Removal`); the stated failure appears within the stated time or within 3 days if none is stated, and the unmodified control run with the same seed does not show it. Failure signatures (measured, not inferred):

| Removed | Expected failure (signature) |
|---|---|
| Red cell | arterial oxygen below 50 % of day 0 within 60 ticks; deaths by Oxygen follow |
| Platelet | in S05, blood loss (BodySurface water outflow) does not stop within 1 day |
| Phagocyte | in S06, pathogen load not cleared, organism dies or load still rising at day 3 |
| Lymphocyte | in S06, clearance takes longer than in the control |
| Neuron | in S04 at 60 %, breathing and heart rates do not rise by 20 %; organism death (all neurons dead) is recorded |
| Glia | neurons die (Energy) within 3 days |
| Vessel lining (one organ) | that organ's cells die (Energy or Oxygen) within 3 days |
| Skin | BodySurface water loss rises at least 50 %; pathogen entry rises |
| Fibroblast | after an injury, the Damage signal in the wound pool does not fall below 10 % of its peak within 2 days |
| Fat cell | in S02, glucose falls below its critical band earlier than in the control |
| Gut lining | glucose falls below its critical band within 2 days; body water below band within 3 days |
| Alveolar | arterial oxygen below 50 % within 60 ticks |
| Skeletal muscle (Lung) | Air O2 inflow stops; arterial oxygen below 50 % within 60 ticks |
| Heart muscle | organism death (all heart muscle dead) at the removal tick; cardiac output 0 |
| Liver cell | in S02, glucose below critical band within 1 day of fasting; blood urea above band within 3 days of feeding |
| Kidney tubule | blood urea above band within 3 days |
| Beta cell | after meals, Insulin stays 0 and glycogen stores do not rise |
| Blood stem cell | progenitors run out within 3 days; red cells then fall without replacement |
| Progenitor | red cell, platelet and phagocyte counts fall at their death rates with no births |

## Challenges

| # | Scenario | Line |
|---|---|---|
| C2 | S02 fasting 3 days then refeeding | total glycogen falls by at least 50 % before total stored fat falls by 10 %; stored fat falls over the fast; Arterial glucose never in its critical band; total glycogen back to at least 80 % of day 0 within 2 days of refeeding |
| C4a | S04 air O2 60 % for 12 hours | breathing and heart rates rise by at least 20 %; no neuron dies |
| C4b | S04 air O2 0 % (control) | all brain neurons dead within 30 ticks of the change (plan: 10 minutes; refined by K27 because one circuit takes about 10 ticks), and the organism death is recorded with cause "all neurons dead" |
| C5 | S05 lose 20 % of blood from Skin | BodySurface outflow stops within 1 day; red cell count back within 10 % of day 0 inside 10 days |
| C6 | S06 pathogen in Skin or Lung | load cleared (0) and the organism survives; without phagocytes it does not |
| C3 | S03 no water for 2 days | urine water per day falls; the organism survives; body water back in band within 2 days of drinking |
| C7 | S07 muscle demand 5x for 30 minutes | breathing and heart rates rise; lactate rises and returns within 2 hours; without neurons muscle cells take damage |

## Embryo (S00)

E1 the first four divisions conserve matter with no outside supply (ledger balanced, no Maternal inflow); E2 outer-compartment cells become Trophoblast and absorb from the Maternal pool; E3 three germ-layer types arise from a Morphogen signal; E4 at least eight adult types arise by Differentiate, none by spawning (A6); E5 at least 200 cells on maternal supply, and with the supply cut the embryo stops growing and dies.

## Performance (reported honestly; never traded for correctness)

P1 one body 30 days at most 20 s; P2 32 bodies in parallel 30 days at most 120 s; P3 the 1-2-4-8-16-32 table (memory, ticks/s, simulated days/s, scaling efficiency); P4 no allocation in the tick loop at steady state (test: at most 1 KB in 600 ticks); P5 labelled as throughput on the named fixture, apart from biological results.
