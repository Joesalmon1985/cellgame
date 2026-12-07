# Loop B: fuel (gut, liver, muscle, fat, pancreas)

Agent B, phase P2, branch `cell/fuel`. Decisions B1-B12 are in `DECISIONS.md`. Everything measured here is **fixture evidence**: the heart, lungs, red cells, kidney and the other organs' fuel use are replaced by labelled clamps.

## What is built

| Part | Files | What it does |
|---|---|---|
| Gut lining (type 11, Gut) | `Types/GutLining.cs`, `Rules/FuelRules.cs` (gut rules) | Takes glucose, amino acid, fatty acid, water and mineral from the lumen (GutLumen exterior pool) and exports them to the gut capillary. Burns amino acid when fed and fat or pool glucose otherwise. Renews by dividing, growing its body from the lumen when food is there (GutLumenAminoGrow, GutLumenFattyGrow). |
| Liver cell (type 13, Liver) | `Types/LiverCell.cs`, liver rules | Fed (Insulin >= 500): takes glucose, stores glycogen (cap 100,000 per cell), burns glucose first. Low (Insulin < 60): releases glycogen and exports glucose to its tissue pool, makes glucose from amino acids (urea) and from muscle lactate (Cori, LiverTakeLactate and LiverCori). Burns amino acid and fat for itself. |
| Skeletal muscle (type 10, Muscle and Lung) | `Types/SkeletalMuscle.cs`, muscle rules | Fed: takes glucose and stores glycogen (cap 24,000 per cell). Contracts (Move to own pool): hard on Demand >= 1 (q50, 600 ATP), driven on NeuralDrive >= 20 (q20), else at rest (q10). In fasting it releases a little glycogen as lactate for the liver (MuscleFastLactate, MuscleFastGlycogen). |
| Fat cell (type 15, Fat) | `Types/FatCell.cs`, fat rules | Fed: takes fatty acid and stores it (q100). Unfed: lipolysis and fatty acid export while its pool's fatty acid is below 30,000. |
| Beta cell (type 17, Pancreas) | `Types/BetaCell.cs`, beta rules | Secretes Insulin into the capillary in two tiers by its own glucose: 4,000 per action at >= 11,000, 400 at >= 9,000, none below. |
| S02 fasting | `Scenarios/S02Fasting.cs` | S01 meals on day 0, none on days 1-3, meals again from day 4; water throughout; 7 days. |

## Test fixture (Cell.Tests/Fuel)

`FuelFixture.Build` places the five fuel types by their budgets on the adult graph, plus a vessel stand-in (type 260, VesselLining role, BudgetFile 120) in Gut, Liver, Muscle, Fat, Pancreas and Lung at the vessel-lining design counts. Every blood and tissue pool starts at 60 O2 per volume. Clamps, all in Cell.Tests and all named `*Clamp`:

- `CardiacOutputClamp(20)`: sets pump work every tick (the heart).
- `PoolClamp` on Arterial O2 (60/vol), CO2 (10/vol), water (5,000/vol), urea (1/vol), mineral (5/vol): lungs, red cells, kidney, skin.
- `OtherOrgansFuelClamp`: draws the designed daily glucose (1,673,472), fatty acid (160,311) and amino acid (144,000) of every non-fuel type except vessel lining from Venous blood. **When Venous glucose is below 50 % of standard it draws the ATP-equivalent fatty acid instead** (a ketone stand-in, B9). This switch is what keeps glucose above the critical band in fasting; see "What the integration must know".

Explicit probes (not in the suite): `FuelProbe` (hourly trace of S01 3 days and S02 7 days), `FuelCellProbe`, `FuelGutProbe`, `FuelRemovalProbe`; they write to `out/cell/`.

## Pre-declared tolerances (my own tests, not frozen thresholds)

- Designed vs measured O2 use per fuel compartment: within 20 % (S01, 2 days, compartment totals from `BudgetModel.UseByComp`, which includes vessel lining design; the stand-in burns in its place).
- Meals absorbed: at most 5 % of eaten glucose, amino acid and fatty acid left in the lumen after 2 days.
- Glycogen rises at least 10 % after the first meal.

## Measured (FuelLoopTests, 8 tests, about 2 s, seed 1, 7 Dec)

| Check | Measured | Line |
|---|---|---|
| C2 glycogen -50 % before fat -10 % | glycogen at 50 % of day 0 (740,000) at tick 2,940; fat at 90 % of day 0 (20 M) at tick 4,140 | met (fixture) |
| C2 fat falls over the fast | 19.86 M at fast start, 16.67 M at refeed | met (fixture) |
| C2 glucose never critical | minimum about 39 % of day 0 (hourly sample, tick 7,440); the per-tick test asserts >= 25 % | met (fixture, depends on B9 switch) |
| C2 glycogen back to 80 % within 2 days | 619,725 (84 %) at tick 7,260, 1,500 ticks after the first refeed meal; 1.08 M (146 %) by refeed + 2 days | met (fixture) |
| Beta-cell removal | Insulin max 0 after tick 120; glycogen never above its tick-60 value (control: Insulin 23,000, glycogen 1.1 M) | met (fixture, needs R11) |
| Liver removal (S02) | glucose critical at tick 2,180 (fast starts 1,440); control never critical in 4 days | glucose part met; urea part not reproducible (B11) |
| Fat-cell removal (S02) | glucose critical at tick 3,014; control never | met (fixture) |
| Gut-lining removal | meals stay in the lumen, glycogen falls to 77,000 by day 3; glucose minimum 46 %, not critical; body water clamped | signature **not met** in this fixture (B11) |
| Skeletal muscle | muscle work 3,330 -> 12,110 per 60 ticks with Demand 5; breathing work 955 -> 1,942 with NeuralDrive 50; Lung muscle removal -> BreathWorkPrev 0 | met (fixture) |
| O2 design vs measured, per day | Gut 1.43 M / 1.45 M, Liver 6.07 M / 5.66 M, Muscle 4.74 M / 4.31 M, Fat 358 k / 351 k; **Pancreas 154 k / 115 k (74 %, not asserted)** | 4 of 5 within 20 % |
| Liver urea | made 207 k/day against a 288 k design (72 %); gut lining makes 139 k (design 108 k) | reported |
| Ledgers and determinism | every day end balanced and two runs equal in every test | met |

## Known faults (fixture)

- **Post-meal glucose peaks are high** (up to about 8x day 0) and S01 Arterial glucose dips to about 29 % of day 0 before breakfast (below the 50 % normal band; B4 is judged on the integrated body). There is no glucose-to-fat recipe, and liver glycogen fills to its cap.
- **Gut lining is fragile**: about 8 Energy deaths per day in S01 (of 30), replaced by division (about 75 births per day with age deaths). Its count overshoots to about 35 after refeeding.
- **Stored fat drifts down in S01** (about 63 k/day of 20 M): lipolysis between meals exceeds storage after meals.
- **Pancreas O2** is 74 % of design: two beta cells plus stand-ins burn less than the vessel-lining design.

## What the integration must know

1. **Fasting needs a non-glucose fuel for the brain.** The frozen chemistry has no glycerol-to-glucose and no ketone recipe. The brain's designed use (about 618 glucose per tick) cannot be met through a 3-day fast from glycogen and amino acids. In the fixture, the other-organs clamp switches to fatty acid below 50 % Venous glucose. In the integrated body, C2 needs one of: a ketone or glycerol recipe (core change), or neurons that burn fatty acid when glucose is low (agent A).
2. **Blood volume layout (B1) moves agent C's platelet test.** With my compartment volumes merged with `cellular-life` (c68c7d2), `WaterLoopTests.BloodLinesAreReplacedAsTheyAgeAtTheBudgetedRate` sees 420 platelets against a 221-412 band (passes with the original volumes; fails with mine). I have not changed C's test. My loop fails without the new volumes (liver O2 and fat release).
3. **Tissue O2**: liver and muscle need tissue O2 of about 20 per volume or more to keep their burn quanta; agent A's lung and red cells set this.
4. **Breathing muscle** contracts on about half of ticks (one action per tick, ATP top-ups compete), so breathing gains must allow for it. NeuralDrive >= 20 in the Lung tissue pool doubles breathing work.
5. **Insulin thresholds**: Fed >= 500, low < 60 in a tissue pool. Any other agent reading Insulin should use these.

## P2 follow-up (branch `cell/fuel2`, R15): ketone stand-in, and loop A merged

### Ketone stand-in (frozen-core item under R15)

- **Recipe `KetoStandIn` (id 15, `BudgetCore.cs`)**: palmitate + 8 O2 -> 5 lactate + CO2 + water, ATP 26. It balances C, H and O as well as mass (256 + 256 = 450 + 44 + 18). The master's draft (+17 O2 -> 2 lactate + 10 CO2 + 10 water) also balances. I chose the 5-lactate form because the draft passed only 30 of fat's 106 ATP to the brain and needed 17 O2 per fatty acid in the liver. That is more O2 than the liver compartment can receive. ATP 26 is beta-oxidation of palmitate to acetyl units. The 5 lactate carry 75 more, so 101 of 106 is kept.
- **The abstraction**: blood lactate stands for circulating ketone bodies (acetoacetate and beta-hydroxybutyrate). The frozen chemistry has no ketone substance. **Fasting blood lactate therefore rises**: Venous blood sits at about 3,600-4,000 per volume during S02 days 1-3, against a standard of 1,000. S07's lactate line ("rises and returns within 2 hours") must be read with this in mind.
- **Liver rules** (`FuelRules.cs` 284-288):
  - **When ketone-making starts.** Once a liver cell's glycogen is below `FuelKetoGlycogen` (1,000), it takes fatty acid (`LiverTakeFattyKeto`, q 800). While Insulin is low it runs `LiverKeto` (q 400) as long as its tissue lactate is below `FuelKetoTarget` (12,000), and exports the lactate (`LiverExportKetone`).
  - **No path from fat back to glucose.** The liver takes lactate for gluconeogenesis (Cori) only at or above `FuelCoriLactate` = 2 x the ketone target. Muscle's fasting lactate release stops above that level.
  - **Counter-regulation** (`LiverExportGlucoseLow` and `LiverReleaseGlycogenLow`). The liver releases glycogen when its tissue glucose is below 7,000, even while Insulin is still decaying after a meal. Without this, post-meal dips reached the critical band once A's flows were in.

### Brain-like demand (test fixture)

`BrainLikeFuelClamp` (Cell.Tests) draws the brain's designed glucose: 1,018,080 per day for neurons and glia together. It meets this need first from Venous lactate above the standard, at 2 lactate per glucose, and takes only the rest as glucose. **The brain part never switches to fatty acid.** The other non-fuel organs still switch to fatty acid below 50 % Venous glucose; heart, kidney and muscle-type tissue burn fat in fasting.

Measured on S02 with this clamp (test `S02_C2_HoldsWithBrainLikeDemandFedByLiverKetoneStandIn`, seed 1, fixture evidence):

| C2 line | Measured |
|---|---|
| Glycogen falls 50 % before fat falls 10 % | glycogen at 50 % of day 0 (740,000) at tick 2,101; fat down 10 % at tick 4,016 |
| Stored fat falls over the fast | 19.94 M at fast start, 16.51 M at refeed |
| Arterial glucose never critical | minimum 39 % of day 0 (tick 4,179); fasting plateau about 44-46 % |
| Glycogen back to 80 % within 2 days | at tick 6,778, 1,018 ticks after refeeding; maximum 980,510 |
| Liver supplies the ketone stand-in | liver net lactate 3.15 M over 6 days; brain-like draw 3.62 M lactate, which is 1.81 M glucose equivalent, about 59 % of the brain's 3-day fasting need; no deaths from an unmet need |

With the original clamp (fatty-acid switch for all organs), C2 also holds: glycogen down 50 % at tick 2,355, fat down 10 % at 4,023, glucose minimum 41 %, glycogen back to 80 % at 6,809.

### A's neurons and glia (read only; not edited)

- **Neurons** (`NeuronMetabLactate`, `NeuronAbsorbLactate`) already burn lactate taken from their tissue pool. Brain tissue lactate follows the blood, so neurons use the ketone stand-in with no change.
- **Glia do not burn lactate.** They take glucose (`GliaAbsorbGlucose`) and burn it (`GliaMetabGlucose`). They ferment glucose to lactate for the neurons (`GliaGlycolysis`) while Brain tissue lactate is below `GliaLactateTarget` (6,000). Fasting blood lactate here is about 4,000, so **glia keep fermenting glucose in fasting, and the brain's glucose use is not spared.**
- **Changes A's types need:**
  1. Gate `GliaGlycolysis` so it does not run when tissue glucose is low, for example a second condition `PoolConc Glucose >= 7000`. Or lower `GliaLactateTarget` to at most the fasting lactate level, about 3,000.
  2. Add a glia lactate burn: `Metabolise RLactateOx` when `ATP < GliaAtpLow`, placed after `GliaMetabGlucose`. Add a lactate absorb from the own pool when cell glucose is below 100.

  Then the integrated brain's glucose use falls toward the glia's own upkeep in fasting.

### Adapting to loop A (merged `cellular-life` 312f7a9, A11 red-cell delivery)

These are fixture changes only:

- **Tissue O2 clamps.** Plasma no longer delivers O2 to tissue (A11), and the fuel fixture has no red cells. Placing them failed: red cells age out with no marrow, and beta cells died of Oxygen because the Pancreas got almost no red-cell O2. `TissueO2Clamp`s therefore hold O2 at 40 per volume in the tissue pools of Gut, Liver, Muscle, Fat, Pancreas and Lung; loop A's tissue sits at 25-40.
- **Arterial plasma** is held at O2 45 per volume, which is A's level.
- **Arterial CO2** is held at **10**, not A's 15 (B17). At 15, A's larger Brain and Heart flow shares leave the liver and muscle unable to clear CO2: cells reached CO2 above 10,000 and died of Waste.
- **Cardiac output clamp** is 2 x `HeartWorkRest` = 30, A's resting heart work.
- **Amino-acid draw (B16).** Both other-organ clamps stop drawing amino acid below 50 % of standard Venous amino acid, because fasting organs use their own protein. Otherwise plasma amino acid emptied in fasting and the gut lining could not renew.
- **Skeletal muscle** now has `GasRules.BreatheDriven` and `GasRules.BreatheRest` after its fuel rules, as A asked. Its O2 burns are at most q150 glucose (900 O2), against O2Crit 100.

Rule and number changes made while adapting:

- Liver glycogen release and glucose export: q600 -> 1,500.
- Muscle fed glucose uptake (`MuscleTakeGlucoseFed`) is now gated by pool glucose >= 9,000 instead of Insulin. Insulin-gated uptake caused reactive hypoglycaemia after refeeding.

### Status at the end of P2 follow-up

`cell-check.ps1` passed: 78 tests, 11.8 s suite, 15.0 s in all.

- C's platelet test passes on this branch after the loop A merge. The integration agent should still recheck it, because the merge changed the random stream (A12).
- The 9 fuel tests pass: the 8 old ones unchanged, plus the brain-like C2 test.
