# Loop C: water, waste and the blood-cell line

Agent C, phase P2, branch `cell/water`. Decisions C1-C10 are in `DECISIONS.md`.

## What is built

| Part | Files | What it does |
|---|---|---|
| Kidney tubule (type 16, compartment Kidney) | `Types/KidneyTubule.cs`, `Rules/WaterRules.cs` 302-315 | Burns fat first, then glucose and amino acids. Excretes urea to Urine in batches, reclaims it while plasma urea is low, sheds water while plasma water is at or above set point (5,000 per volume), keeps water below it, does the same for minerals, and emits Epo when its own O2 is low. |
| Skin (type 8) | `Types/Skin.cs`, rules 320-322, `Physiology/WaterSkin.cs` | Passive water loss through BodySurface: 15 M/day at full skin, up to 3x with no skin, scaled by skin tissue hydration. Skin renews by dividing once at age 3800. `WaterSkin.BarrierPermille(World)` is the pathogen-entry hook for agent D. |
| Fibroblast (type 9) | `Types/Fibroblast.cs`, rule 325, `Physiology/WaterWound.cs` | Repairs while Damage >= 1. The wound hook keeps Damage from decaying by itself. |
| Blood stem cell (type 18, Marrow) | `Types/BloodStem.cs`, rules 330-333 | Asymmetric division into progenitors when marrow Crowding < 1000. The stem count stays constant. |
| Progenitor (type 19, Marrow) | `Types/Progenitor.cs`, rules 340-349, `Physiology/WaterMarrow.cs` | Grows, then bursts into 8 red cells, platelets or phagocytes (C4). Epo >= 200 forces red cells. The marrow hook releases light daughters into marrow blood. |

## Test fixture (Cell.Tests/Water)

`WaterFixture` builds my types, light placeholders for types 1-3 (C6) and vessel stubs (id 280). These clamps hold the rest of the body, all named `*Clamp` and all in Cell.Tests:

- `PumpClamp(20)` for the heart.
- `PoolClamp` on arterial O2, CO2, glucose, amino acids and fatty acids, for the lungs and gut.
- `UreaSourceClamp`: 396,000 urea per day into venous blood, standing in for the rest of the body's amino acid burning.
- `WaterIntakeClamp`: about 52.6 M water per day plus minerals, with an optional dry window.

`WaterProbe` ([Explicit]) writes `out/cell/water-probe.txt`. Set WATER_PROBE_DAYS and WATER_PROBE_O2 to change the run.

## Measured (WaterLoopTests, 14 tests, about 16 s, 7 Dec)

| Check | Measured | Designed / band |
|---|---|---|
| Urea in band | 100 % of ticks, max 336 % of day 0 | at most 500 % |
| Body water in band | 100 % of ticks | 90-110 % |
| Urine water | 40.4-41.3 M/day | 39.5 M/day |
| Urine urea, day 3 | 394 k | 468 k (the kidney burns little amino acid, so it adds little urea of its own) |
| Surface water, day 3 | 15.17 M | 15.0 M |
| Dry day | urine 450 k vs 39.45 M in the control; 27.9 M after drinking again; body water 87 % at the end | conserve, then shed |
| Red cell births | 165/day | 175 |
| Platelet births | 293/day | 317 |
| Phagocyte births | 157/day | 150 |
| Low kidney O2 (1 day) | marrow Epo 416 vs 146; red births 472 vs 160 on day 1 | Epo raises red production |
| Wound | Damage peak 4600; below 10 % at tick 73. With no fibroblasts it stays at 5000 | falls |
| O2 use: Kidney | 1.88 M measured vs 2.32 M designed | ±30 % |
| O2 use: Skin | 541 k measured vs 628 k designed | ±30 % |
| O2 use: Marrow | 810 k measured vs 832 k designed | ±30 % |
| No kidney | urea above 500 % at tick 191; no urine | fails |
| No skin | surface loss 35.8 M vs 15.1 M; barrier 0 vs 883 | rises |
| No stem cells | progenitors 0 by day 3; red cells 1828 vs 2124 | line dies out |
| No progenitors | no blood-line birth for 11 hours; platelets 158 vs 302; stems rebuild 29 progenitors | transient (C9) |

All runs balance their ledgers. Each test compares two runs for determinism.

## Known limits

- **Platelet and phagocyte counts oscillate** over about 2 days (8-day probe: platelets 228-422, phagocytes 120-189). Progenitor cohorts partly synchronise. The C5 fix cut the swing from 0-654, but did not remove it.
- **Kidney fuel mix is mostly fat**, not the designed fat/glucose/amino acid 300/500/200. CO2 made by the kidney is therefore 70 % of designed.
- **Progenitor ActionAtp is still 20.** Body building (absorb plus grow) costs more than that, so it is under-counted.

## Notes for other agents

- **Agent D:**
  - `WaterSkin.BarrierPermille(world)` is 1000 with full skin and 0 with no skin.
  - The phagocyte type must not hold large water stores: a count change then moves body water (C6).
- **Agent A:** progenitors make type 1 (red cell) and type 2 (platelet) by Burst; daughters get the designed body plus a share of free slots.
- **Integration:**
  - The hooks run in every world. Each is guarded by Count0 of its own type or compartment.
  - Kidney tubules need tissue O2 of about 0.7 per volume to burn; the small cells need about 0.75 per volume.
  - The marrow VesselShare change takes about 3 % of flow from other organs.
- **Frozen core:** integer signal decay never lowers Epo below 64 or Damage below 32 (C7). A rounding-up decay, `v - (v*decay+1023)/1024`, would let signals reach 0.
