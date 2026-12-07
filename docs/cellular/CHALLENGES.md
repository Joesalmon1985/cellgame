# Challenges S03 (dehydration) and S07 (exertion) on the adult

Agent F, branch `cell/challenges` (from `cell/integration` d280a41), 7 Dec 2026. Decisions F8-F11 in `DECISIONS.md`.
Fixture: the clamp-free `adult` (`[Fixture(1)]`). Nothing in Cell.Sim was changed except the two new scenario files.

## Scenarios

- **S03** (`Scenarios/S03Dehydration.cs`, id 3): the S01 meals every day. The S01 drinks on days 0 and 1, none on days 2 and 3, drinks again from day 4. The run is 7 days, so 2 full days follow the first drink (tick 6180).
- **S07** (`Scenarios/S07Exertion.cs`, id 7): the S01 meals and water. At tick 600 the Demand signal in the Muscle tissue pool is set for 30 ticks. Demand >= 1 switches skeletal muscle to `MuscleContractDemand`: work 50 per action against 10 at rest, so five times rest. The run is 1 day.
- **No-neuron control:** `S07Exertion.Define(b, true)`, or `cell-run report --scenario 7 --no-neurons`. It removes every neuron at tick 600.
  - The organism death "all neurons dead" is recorded at tick 601.
  - The cells keep running to the day end, so muscle damage is still measured.

## Results (`cell-run report --fixture adult --scenario 3|7 [--no-neurons] --seed 1|2|3`)

| Line | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| A1-A3 ledgers | met | met | met |
| C3a urine water per day falls (day 1 -> dry days 2, 3, in M) | met: 36.75 -> 14.55, 7.95 | met: 36.90 -> 17.70, 7.20 | met: 37.35 -> 14.40, 8.10 |
| C3b organism survives (7 days) | met | met | met |
| C3c body water back in band within 2 days of drinking | met (lowest 95.4 %; 96.8 % at +2 days) | met (95.2 %; 97.7 %) | met (95.1 %; 97.5 %) |
| C7a breathing rise | **NOT met**: 17.7 -> 11.0 (-38 %) | **NOT met**: 10.7 -> 10.7 (0 %) | **NOT met**: 10.7 -> 10.2 (-5 %) |
| C7a heart rise | +2.5 % | +7.9 % | +2.7 % |
| C7b lactate rises (venous mean, 60 ticks before -> window) and returns | **NOT met**: -2.2 % | met by the measure (+2.6 %), but within tick noise | **NOT met**: -1.5 % |
| C7c no neurons: Muscle-compartment muscle damage | met: peak sum 652 at tick 750 | **NOT met**: 0 | met: 14 at tick 748 |

### Notes on the results

- **C3 holds, but body water never left its band.** The kidney cuts urine water to about 40 % of normal on the first dry day and about 20 % on the second. Body water bottoms at 95 % (band 90-110 %). So C3c is met trivially: body water is "back in band" from the first drink.
- **The heart rise is not a response.** It is the same in the no-neuron control (+3.3 %, +7.9 %, +2.7 %), so it is not caused by any reflex.
- **C7c damage does not come from exertion.**
  - With no neurons, breathing falls to 1.7: `BreatheTone` needs neurons. Muscle tissue O2 falls from about 40k to 13-15k.
  - The damage appears about 2 hours after the exertion. It comes from body-wide hypoxia, not from the exertion.
  - With neurons, muscle damage is 0 on every seed.
- `ChallengeAdultTests.C3_S03_Dehydration_Seeds(1-3)` pass. `C7_S07_Exertion_Seeds(1-3)` fail on the lines above. Both are Explicit, category AdultGate.
  - The tests' own body-water measure leaves out the exterior pools: minimum 973 / 974 / 944 permille.

## Why C7 fails (probe `ChallengeAdultTests.ExertionProbe`, seed 1)

1. **Muscle does work harder, but its O2 hardly falls.** Muscle work rises from about 50 to 200-350 per tick.
   - Muscle cell ATP falls from 9000 to 3400-5000, and cell glucose falls from 400 to about 15.
   - Cell O2 stays at about 7700, against the `MuscleGlycolysis` gate of O2 < 700.
   - So the muscle never goes anaerobic and makes no lactate. Muscle tissue lactate even falls (7319 -> 6572).
2. **The rise in blood CO2 is smaller than its daily swing.** Arterial CO2 goes from 7761 to about 8800 (+13 %), and the brain capillary from 8140 to 9036.
   - `SenseCO2High` is 20000, so the CO2 sense never fires.
   - In S01 (seeds 1-3, days 0-3) brain-capillary CO2 already ranges from 7330 to 10825 (1st-99th percentile 7531-10551) with meals.
   - The sense is a threshold, so no single threshold separates the exertion from rest.
3. **Nothing carries the exertion to the breathing or heart drive.** The lung and heart drive come only from the neurons' O2 and CO2 senses.

## What-if measurements (`ChallengeAdultTests.WhatIf`, in-memory registry edits, nothing committed)

| What-if | Breathing (seeds 1/2/3) | Venous lactate mean, window vs before | Side checks (seed 1: S01 2 days, S04 60 %) |
|---|---|---|---|
| none (as committed) | 17->11, 10->10, 10->10 | -2 %, +3 %, -1 % | alive, 0 neuron deaths; S04 +90 % breathing |
| `SenseCO2High` 9000 | 12->10, 15->13, 15->13 | ~0 | the sense now fires at rest; S04 baseline 13 |
| `SenseCO2High` 9500 / 10000 | no rise on any seed | ~0 | unchanged |
| Demand-gated glycolysis + glycogen release in skeletal muscle, quantum 100, first in order | unchanged | **+3.7 %, +8.6 %, +5.0 %**; peaks +17 to +23 %; back within 110 % 2-9 ticks after the end | S01 and S04 unchanged |
| same, quantum 200 | unchanged | +8 to +13 %; seeds 1 and 2 not back within 2 h | unchanged |
| Demand also in the Lung tissue pool (breathing muscles) | 17->15, 10->16, 10->15 | unchanged | unchanged |

## Changes needed in other agents' files (not made)

1. **Lactate (G, `Rules/FuelRules.cs` and `Types/SkeletalMuscle.cs`).**
   - Add two skeletal-muscle rules, first in the type's order:
     - glycolysis (`RGlycolysis`, quantum 100) gated by `PoolSignal Demand >= 1` and `ATP < 4000`;
     - glycogen release (`RGlycogenRelease`, quantum 100) gated by `Demand >= 1` and cell glucose < 100.
   - Why: working muscle makes lactate when glycolytic flux outruns oxidation, not only when O2 < 700. Measured above: C7b met on seeds 1-3, with no change to S01 or S04 on seed 1.
   - Check loop B's fasting tests, since lactate is the B13 ketone stand-in.
2. **Exercise drive (N, gas/brain; probably a kernel or `INTERFACES` decision).**
   - Changing the threshold alone cannot pass C7a (measured at 9000, 9500 and 10000). One of these is needed:
     - **(a)** a graded CO2 sense (drive proportional to how far CO2 is above a set point), so a 13 % rise adds drive on top of rest;
     - **(b)** a feed-forward path from working muscle to the Lung neurons. A blood-borne signal would need a channel that decays: `Demand` has decay 0, so in blood it would persist. That is a new `Sig` channel (kernel).
   - **(c)** Making the scenario set Demand in the Lung too raises breathing (seeds 2 and 3 +50-60 %, seed 1 -12 %). But that is the scenario commanding the response, so it is not adopted.
3. **C7c without neurons** shows damage only through the loss of `BreatheTone`, about 2 hours later, and not on seed 2. Exertion-specific damage would follow from change 1 together with an O2 cost of the demand work. Today the muscle's O2 stays at about 19x its gate during exertion.

## Reports

`out/cell/adult-s3-seed{1,2,3}/report.html`, `out/cell/adult-s7-seed{1,2,3}/report.html`, `out/cell/adult-s7-noneurons-seed{1,2,3}/report.html`.
- The S07 report has a per-tick exertion section: rates, venous and muscle lactate, muscle O2, muscle damage.
- The S03 report has urine and surface water per day.

## After merging `cellular-life` 8b1301b (fix rounds G, H, N merged), 7 Dec round 3

The same commands were rerun on seeds 1-3.

| Line | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| C3a urine water per day (M: day 1 -> dry days 2, 3) | met: 37.95 -> 16.65, 10.35 | met: 38.25 -> 17.25, 10.05 | met: 39.45 -> 16.05, 10.65 |
| C3b / C3c | met / met (lowest 97.9 %) | met / met (96.9 %) | met / met (97.5 %) |
| C7a breathing, heart | **met**: +222 %, +42 % | **met**: +94 %, +40 % | **met**: +105 %, +47 % |
| C7b venous lactate (window vs before) | NOT met: -1.1 % | NOT met: -1.0 % | NOT met: -2.2 % |
| C7c no neurons, muscle damage | NOT met: 0 | NOT met: 0 | met: peak 492 at tick 750 |

- **C7a** now passes, because of the merged gas/brain changes.
- **C7b** still needs the Demand-gated muscle glycolysis described above (G's files).
- **C7c:** without neurons, breathing falls to 2.2 (16.3 on seed 1). Muscle O2 bottoms at 25-26k on seeds 1-2, and at 11k on seed 3, where the cells take damage. That damage comes from the loss of breathing, not from the exertion.

## `cell-run all` and the removal table (round 3)

- `cell-run all --out out/cell/final` writes, under `out/cell/final/`:
  - the reports `s01-seed{1,2,3}`, `s02-seed1`, `s03-seed1`, `s04-60-seed1`, `s04-0-seed1`, `s05-seed1`, `s06-seed1`, `s07-seed1` and `s07-noneurons-seed1`;
  - `ablate/` and `bench/`;
  - `index.html`, which links them all.
- `ablate` runs every row with both one-time and sustained removal (F12, R29), with row lengths per F13 and row measures per F15 (R30).
