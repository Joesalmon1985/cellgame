# Fix N: gas, brain and the low-oxygen challenge on the adult

Agent N, branch `cell/fix-gas` (from `cell/integration` eb019ad), 7 Dec 2026. Decisions N1-N7 in `DECISIONS.md`.

## Result (clamp-free adult, `[Fixture(1)] "adult"`)

| Line | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| C4a (60 % air, 12 h): breathing rise | 10 -> 19 (+90 %) | 10 -> 20 (+100 %) | 10 -> 21 (+110 %) |
| C4a: heart rise | 17 -> 25 (+47 %) | 16 -> 26 (+62 %) | 17 -> 25 (+47 %) |
| C4a: neuron deaths | 0 | 0 | 0 |
| C4b (0 % air): all neurons dead, ticks after the change | 27 | 28 | 28 |
| S01 30 days: alive, neuron / heart deaths, arterial O2 band | alive, 0 / 0, 1000 permille | alive, 0 / 0, 1000 | alive, 0 / 0, 1000 |

Before: C4a 3 of 12 neurons died (all seeds); C4b 35 ticks (all seeds).
Extra check (probe, not a test): seeds 4-6 give C4b 27 ticks and no C4a neuron death.
Tests: `Cell.Tests/Adult/GasAdultTests.cs` (Explicit, category AdultGate, seeds 1-3), and `AdultTests.C4_S04_LowOxygen` (seed 1) passes.
The G2 30-day test still fails on lines owned by G and H (glucose band 591-601 permille; B2 phagocyte/platelet counts).

## Diagnosis

Probe: `Cell.Tests/Adult/GasAdultProbe.cs` (per-tick brain blood and tissue O2, red cells, drive, every neuron's O2/ATP/lactate/damage).

1. **C4a deaths were oxygen dips, not a low mean.**
   - All brain neurons burnt 300 lactate (900 O2) on the same tick. They then refilled from the shared brain tissue pool in cell order, so the last neurons in the order saw a drained pool.
   - Their O2 just after the burn fell below O2Crit (1900) on every third tick: 120 damage per dip, 2 recovery per tick. They died about 140 ticks into the challenge.
   - The Heart motor neuron sat in Heart tissue, which falls to about half its resting O2 at 60 % air. It was the lowest neuron.
2. **C4b was slow because of the Heart neuron and slow washout.**
   - Brain neurons died at 30-32 ticks. The Heart motor neuron died at 35: Heart tissue keeps O2 longest at 0 % air.
   - At rest, Air exchange was not full (adult breathing about 13 work: G about 500/1024). So at 0 % air the lung stripped blood O2 only as fast as breathing work allowed.
3. **These two pull against each other.**
   - With linear carriage, brain tissue O2 at 60 % air was about 52 % of rest.
   - At 0 % air, brain tissue still held about 60 % of rest 21 ticks after the change.
   - So no O2Crit separated "never below at 60 %" from "below by tick 21 at 0 %".

## Changes (BudgetGas.cs, GasRules.cs, Neuron/Glia type comments)

- **N1:** neuron lactate burn 300 -> 200 (`NeuronBurnLactate`). This halves the per-burn O2 dip.
  - 150 was tried: it left too few actions for uptake, and one neuron starved on the first S01 morning (seed 3).
- **N2:** the Heart motor neuron and its satellite glia moved to the Lung. Placement is now Neuron Brain 10, Lung 2; Glia Brain 5, Lung 2. The counts are unchanged (Nerve 19, total 3000).
  - The Lung neurons already relay drive to the Heart pool. The Heart neuron only re-excited its own pool.
- **N3:** Air and O2 levels.
  - `AirO2Conc` 60 -> 75, `AirConductance` 1900 -> 5000. Air exchange is near full at rest, and full when driven or at 0 % air.
  - Arterial O2 start 45 -> 55 and red-cell O2 start 300 -> 360 (the new steady state).
  - `SenseO2Low` 34000 -> 42000, scaled with `AirO2Conc`.
  - The lung plasma sits a fixed amount below the air target, so a higher target keeps more of the brain's O2 at 60 % air (about 57 % instead of 52 % of rest). Faster stripping clears the blood sooner at 0 %.
- **N4:** neuron `VolO2` 150 -> 100 and `O2Crit` 1900 -> 1950, so the brain's O2 reserve is smaller.
  - At 60 % air the lowest neuron O2 just after a burn is 2115-2209 (seeds 1-3). That is a margin of 165-260 above the need.
- **N5:** `RelayDrive` 64 -> 128. With no Heart neuron the relay cannot re-excite itself, and the Heart drive now stays above `DriveToMuscle` under the reflex (heart rise +23 % -> +47 %).
- **N6:** glia `O2Crit` 300 -> 1000 (5 per volume). After Brain vessel-lining removal, 2 glia died of Waste (CO2) before O2 and broke the loop A removal line (15 Energy/Oxygen deaths). Glia O2 at 60 % air is far above 1000.
- **N7:** brain `VesselShare` was **not** raised. 450 helped C4b but took flow from Skin and Lymph and broke `RemoveLymphocytes_ClearanceTakesLongerThanTheControl` (loop D, margin 2 ticks).

Not used, and why:
- A rule that stops a neuron oxidising below an O2 level, plus an ATP need: neurons that stop burning keep their O2, so they die later. It also turns C4b deaths into Energy deaths, and the gas fixture asserts Oxygen deaths.
- Brain blood volume 300-400: faster C4b, but the brain's lactate buffer shrank and neurons starved at 60 % air and in S01.

## Gas fixture (loop A tests, assertions unchanged, no clamp change)

All 18 pass. Measured on seeds 1-3:
- S04 0 %: 26-27 ticks.
- S04 60 %: breathing 24.6 -> 38.8, heart 16.9 -> 25.7, no deaths.
- Breathing-muscle removal: arterial O2 below 50 % at 55 ticks (limit 60).
- Alveolar removal: 49 ticks.
- Vessel-lining removal: 15 Energy/Oxygen deaths.

## Suite

`AgentScripts/cell-check.ps1`: 103 tests, 100 pass, about 29 s. The 3 failures are the known loop-D S05 red-cell recovery tests (agent H). Their values are the same as at the start:
- seed 1: 2670 against the limit 2100;
- seed 2: 2200;
- seed 3: 2450.

## For G and H

- **G (fuel):** brain tissue glucose reads 0 in the S01 mornings (probe, seeds 1 and 3; also before Fix N), so neurons live on blood lactate. The margin is thin: with a lactate burn of 150, one neuron starved on seed 3 at tick 391. If G lowers blood lactate or brain glucose further, B3 can fail. A steadier arterial glucose for the brain would make this robust.
- **H:** nothing needed. The 3 S05 failures are unchanged.

## Follow-up after merging `cell/integration` 0e80a0d (H's fix)

`VesselLiningRemovedFromBrainBrainCellsStarveWithin3Days` failed: 14 of 15 brain cells died of Energy or Oxygen, and 1 glia died of Waste.
- **Cause.** The probe `GasVesselRemovalCauseProbe` records per-tick glia state. With brain flow stopped, tissue CO2 climbs to 130 per volume, then to 360 per volume when the neurons die and release their inventory. Glia take Waste damage (CO2 above 60 per volume) alongside Oxygen damage. The dying neurons also release O2, which lifts the last glia back above their O2 need for their final ticks, so the killing cause is Waste.
- **Change (N8):** glia `CO2Crit` 12000 -> 80000.
- **Result:** the line now records 10 neuron and 5 glia Oxygen deaths. C4 is unchanged: C4a has no neuron deaths, with breathing +90-110 % and heart +47-62 %; C4b takes 28/28/27 ticks. S01 runs 30 days on seeds 1-3 with no neuron or heart deaths. `cell-check.ps1` passes 104 of 104.

## Second follow-up after merging `cell/integration` 3b73982

### S07 exertion, C7a (N9)
- **The graded CO2 sense is not viable.** S07 exertion produces no measurable CO2 rise in the blood, so a CO2 drive has nothing to grade on.
- **Change: a feed-forward on the existing NeuralDrive channel. No new channel and no core change.**
  - Vessel lining in a pool with a Demand signal adds drive 8 to the Brain (`VesselExertionDrive`).
  - Brain neurons relay Brain drive between 60 and 260 to the Lung at 24 (`NeuronRelayToLung`).
  - The upper bound keeps the relay off during the low-oxygen reflex, where the Heart relay already fires.
  - `BreathWorkDriven` 16 -> 24.
- **C7a (`ChallengeAdultTests`, Explicit):**

  | seed | breathing | heart | C7 overall |
  | --- | --- | --- | --- |
  | 1 | 18 -> 23 | 16 -> 24 | passed |
  | 2 | 10 -> 20 | 16 -> 24 | failed on C7b, C7c |
  | 3 | 10 -> 20 | 16 -> 25 | failed on C7b |

  The remaining C7 failures are:
  - lactate rise during exertion (C7b);
  - muscle damage without neurons (C7c).

  Both come from muscle glycolysis (G/F).
- **Unchanged:**
  - C4a: breathing +160/+180/+210 %, heart +52/+62/+52 %, no neuron deaths.
  - C4b: 27/27/27 ticks.
  - S01 runs 30 days on seeds 1-3 with no neuron or heart deaths.

### Brain lactate preference in a fast (N10, blocker)
- **Brain glucose use in S02.** Seed 1, recipe net per tick:
  - fed (ticks 1000-1300): 546;
  - early fast (1600-1900): 516;
  - glycogen gone (2000-2300): 272;
  - after that (2400-2700): 10.

  Glia are the user: without glia glucose uptake, all neurons die by tick 81.
- **Three gates on glia glucose uptake were tried.** All are reverted (see N10):

  | gate | early-fast brain glucose | other effect |
  | --- | --- | --- |
  | capillary lactate high | 514 | |
  | glucose low and lactate high, 8000/4500 | 493 | |
  | glucose low and lactate high, 9000/4000 | 461 | 8 neuron deaths in S01 seed 2 |
- **Cause.**
  - Arterial lactate stays at the fed 5400 for about 8 h into the fast.
  - The brain's own capillary lactate is drawn to 4500-7500 in both fed and fasting states.
  - Brain blood does not tell the brain it is fasting until arterial glucose is already falling.
- **Needs G:** more ketone stand-in in the blood early in the fast.

### Suite at 2328e4e
- 107 tests: 105 pass, 2 fail. Both failures also fail at `cell/integration` 3b73982 itself, measured with the same numbers.
  - `KidneyTissueO2FallsWhenRedCellMassFalls` (H) fails because its adult has no scenario (no meals) and the whole body starves by tick 1243 (`GasRestDriveProbe`).
  - `SkeletalMuscle_WorksMoreOnDemand...` (G12) fails with rest 992, drive 833.

## Third follow-up: heart fuel in a fast (N11), after merging `cellular-life` 0ce09da (fast-forward)
- **Cause:**
  - G measured that with fat cells removed in S02, both heart cells die of Energy at tick 1324. The heart tissue holds 5,400 lactate at the time. `GasHeartFuelProbe` reproduces this on seed 1.
  - Heart cells exchange lactate with a volume of 50, so a cell held about 270 lactate.
  - The integration burn (`HeartMetabLactate`, quantum 300) therefore yielded about 4,000 ATP per action. That is less than the 3,500 upkeep plus the 750 contraction, so the heart lost ATP on every cycle.
  - The gated uptake (`HeartAbsorbLactate`) was futile: the next tick's exchange (rate 1024) returned the load to the pool.
  - Once lactate burning worked, a second fault appeared. `MuscleAbsorbGlucose` fired on a few units of tissue glucose every tick. The heart used its one action on that and stopped contracting (tick 1968).
- **Change (N11):**
  - Heart `VolLactate` 50 -> 300.
  - Own `HeartBurnLactate`: quantum 800, fires when ATP is below `MuscleAtpLow`, after the glucose and fat burns.
  - The heart takes glucose only while its tissue holds at least 1000 per volume.
- **Outcome on seed 1:**

  | | before N11 | after N11 |
  | --- | --- | --- |
  | S02, fat cells removed: organism dies at tick | 1324 | 2044 (all heart muscle dead) |
  | S02 control | alive 6 days | alive 6 days |

  - At death in the removal run, arterial glucose is 33 %. The heart dies because the whole body runs out of fuel.
  - `cell-run ablate`, fat-cell row: **met**. Glucose < 25 % at tick 2083 in the removal run; never in the control. The run is still recorded after death.
- **Gates:**
  - C4a: breathing +170/+170/+200 %, heart +52 %, no neuron deaths.
  - C4b: 27/28/27 ticks.
  - S01 runs 30 days on seeds 1-3 with no neuron or heart deaths. All types are within 15 % of day 0.
  - C2 passes.
  - C7 breathing and heart rise on all seeds (15->38 / 10->20 / 10->22, heart 16->23 / 16->23 / 17->25).
  - The C7 lactate and no-neuron lines fail as they did before N11. Seed 1 lactate now rises.
  - `cell-check` passes 107 of 107.

