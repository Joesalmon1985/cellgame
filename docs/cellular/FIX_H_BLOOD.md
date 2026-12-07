# Fix agent H: blood-cell line, Epo, populations

Branch `cell/fix-blood` (from `cell/integration` eb019ad; `cell/integration` d280a41 with agent N's gas fix merged in).
Decisions H1-H9 in `DECISIONS.md`. The follow-up (H5-H9, on `cell/integration` 3b73982) is at the end; it supersedes the S05, Epo-band and lymphocyte notes below. All numbers below are measured on the merged tree.

## What changed

| Row | Change | Files |
|---|---|---|
| H1 | Kidney Epo sensor. **Frozen-core change:** `CompBudget.RedCellO2Rate1024` (default 1024, unchanged elsewhere) scales A11 red-cell O2 unloading per compartment. The kidney uses 64, so its tissue O2 is limited by red-cell delivery. Kidney TissueVol is 200 -> 1000 so a tubule's reading does not depend on cell order within a tick. Tissue and tubule start O2 are set at the designed normal, `KidneyTissueO2Normal` = (AirO2Conc - 10 - 23) * 1000 = 42/vol. Graded Epo comes from 3 rules (315-317). The marrow's first response step is faster gathering from Epo 100. | `Core/Engine.cs` (1 line), `Budget/BudgetTypes.cs` (1 field), `Budget/BudgetWater.cs`, `Rules/WaterRules.cs`, `Types/KidneyTubule.cs` |
| H2 | Progenitor lineage cycle of one day, twice per life: phagocytes, then red cells, then platelets. Platelet windows sit before `ProgRedOnEpo`. Replaces C4's single age windows. | `Budget/BudgetWater.cs`, `Rules/WaterRules.cs` (rules 350-355), `Types/Progenitor.cs` |
| H3 | Skin gap filler. Below Skin Crowding 750, a skin cell grows a second body (rules 323-324) and divides when mature. Renewal needs Crowding < 800. | `Budget/BudgetWater.cs`, `Rules/WaterRules.cs`, `Types/Skin.cs` |
| H4 | Fixture clamp value only: `WaterFixture.ArterialO2PerVol` 45 -> 70, so the fixtures' kidney O2 matches the adult's after N3. No assertion changed. | `Cell.Tests/Water/WaterFixture.cs` |

Tests and probes: `Cell.Tests/Adult/BloodAdultTests.cs` (`KidneyTissueO2FallsWhenRedCellMassFalls`, in the suite). The explicit probes `BloodAdultProbe.BloodTrace`, `KidneyO2ByFixture` and `GasBrainVesselRemovalCauses` write to `out/cell/adult/`.

## Why each fix works

- **H2.** Platelets and phagocytes live 1 day, so their count equals the births of the last day. With a 1-day cycle, every progenitor contributes one whole cycle to that day whatever its age. Before H2, a cohort of progenitors born together pushed platelets through 150-480 and phagocytes through 40-230 every 2 days. The window shares follow the budget: births per day times body cost per burst (phagocyte 3,200 AA, red cell 1,600, platelet 800).
- **H3.** About 12 % of the skin cells start older than SkinRenewAge and died without dividing (43 -> 34-41). The gap filler alone overshot to 50; with the crowding gate the extra cells die back.
- **H1.** Before H1, red cells unloaded at the full capillary rate, so kidney tissue sat at the red cells' own O2 level and did not move with their number. Lowering the kidney CapRate (80) killed the tubules of Waste: CO2 left the tissue too slowly, because A11 uses one rate for O2, CO2 and fuel. A per-compartment red-cell O2 share needs the frozen-core field.

## Measured (merged tree)

Suite: 104 tests, 103 pass, about 30 s. The one failure is in loop A's file, not mine; see "Not done".

Fixture S05: bleed stops 30-37 ticks after the injury. Red cells at injury + 10 days: 990, 1017 and 974 permille (seeds 1-3). The loop C Epo test: marrow Epo 2,109 vs control 0; red births 368 vs 144.

Adult S01, 30 days, `cell-run run --fixture adult --scenario 1 --seed N --days 30`:

| Type | Day 0 | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|---|
| RedCell | 2100 | 1883 | 1828 | 1917 |
| Platelet | 317 | 311 | 314 | 342 |
| Phagocyte | 150 | 141 | **178** | 170 |
| Lymphocyte | 133 | 139 | 147 | 134 |
| Skin | 43 | 44 | 46 | 49 |
| Progenitor / BloodStem | 13 / 27 | 13 / 27 | 13 / 27 | 14 / 27 |
| Other types (not mine) | | Liver 7 | all at day 0 | BetaCell 1 |

All three runs alive and balanced. `G2_S01_30Days`: urea, water and arterial O2 bands 998-1000 permille. Glucose 539-640 permille is agent G's gap. B2 by seed:

- Seed 1: met (largest change Liver, 125 permille).
- Seed 2: fails on Phagocyte (+186 permille).
- Seed 3: fails on BetaCell (2 -> 1, G's area).

`GasAdultTests`: 6/6 pass.

Adult S05 (seeds 1-3): the bleed stops, but the organism dies of sepsis at ticks 2467-3928. All skin cells die of Energy or Waste after the injury, the barrier opens and the infection runs. The same happens on eb019ad before any H change (seed 1: sepsis at tick 2315), so this is not caused by H1-H4. C5 on the adult is therefore not met.

## Not done, and why

- **Epo in the adult (R22) is only in part.** Kidney tissue O2 now tracks red-cell mass: 25 % fewer red cells lower it 7.5 % (test). In S01 it also moves with kidney work (meals) and arterial O2, and those swings are as large as a 20 % red-cell loss. Bands near the normal (85-80 %) fired every day in S01 and pushed red cells to 2,500-2,800. They also fired in fixture controls. So the bands sit at 65/55/40 % and Epo acts only in deep hypoxia. Red cells are held by the production split, not by Epo: adult day 30 is 1,828-1,917 (-9 to -13 %).
  - Attempts: CapRate 80 killed the tubules; share 96 and 128 had the same confound; TissueVol 1000 removed the cell-order artefact but not the confound.
  - A working sensor needs a signal that does not move with kidney work. Options: kidney O2 use not tied to meals, or a sensor averaged over hours (for example a slow Epo decay in the kidney). Both are loop C/A design decisions.
- **Phagocyte daily ripple.** Phagocytes still swing about ±30 % within each day (104-213 on seed 2). Progenitors stay clumped in age. With a 1-day cycle, the clump's phagocyte births fall at the same time each day, and the ±10 % lifespan jitter turns that into a ripple. Shorter cycles starve phagocyte bursts: a burst needs 3,200 AA, more than one short window can gather. Bursts of 4 phagocytes were tried, and red-cell production swung from 210 to 107 a day. Not kept.
- **Loop A test `VesselLiningRemovedFromBrainBrainCellsStarveWithin3Days`** fails on the merged tree with H1: 14 of 15 brain cells die of Energy or Oxygen and 1 glia dies of Waste. It passes on d280a41 without H1. Kidney shares of 112-160 also fail, so the outcome flips on small O2 shifts. Request to N or A: the assertion counts only Energy and Oxygen deaths, so the Waste death of one glia (CO2 after flow stops) is the deciding cell.

## Follow-up (H5-H9, cell/integration 3b73982 merged)

| Row | Change |
|---|---|
| H5 | S05 kills its 10 skin cells by `Removal` (type Skin) before the `Injury`. Core `Injure` killed the lowest-slot cells, which in the adult were the Skin's 5 vessel cells; the Skin then starved and the organism died of sepsis. |
| H6 | Epo bands at 92/85/70 % of the kidney normal (150/400/1000 per action); the mild and mid bands wait for tubule age 720; water fixture clamp 70 -> 74. |
| H7 | Fasting fallbacks: lactate (ketone stand-in) burn and uptake for BloodStem, Progenitor, Phagocyte and Lymphocyte (rules 308/309, 405/406). Uptake only while pool glucose < 4000. |
| H8 | KidneyTubule lactate fallback (318/319), same gate. `KidneyTissueO2FallsWhenRedCellMassFalls` runs on S01 instead of no scenario; assertion unchanged. With no food and no water the whole adult runs out of glucose by tick 600 and the tubules die of Energy near tick 1000 (with or without the fallback), so that run measured kidney death, not red-cell mass. On S01: 42,274 vs 39,605 (936 permille). |
| H9 | Resting lymphocyte renewal only from age 26 days (lifespan 30 +- 10 %); division also needs Lymph crowding < 800. Before, a crowding dip made every lymphocyte grow and divide together (115 births in 12 h, 133 -> 245). |

Measured after H9:

- Suite (`cell-check.ps1`): 107 tests, 105 pass, about 32 s. Failures: `SkeletalMuscle_WorksMoreOnDemand...` (G12, loop B) and `VesselLiningRemovedFromBrain...` (loop A; see above).
- `G2_S01_30Days` seeds 1-3: alive, balanced; B2 largest change 120 / 113 / 105 permille (Phagocyte / Platelet / Lymphocyte); lymphocytes 144 / 139 / 147; red cells 1938 / 1895 / 1890; glucose, O2, urea and water bands 998-1000.
- Adult C5 seeds 1-3: breach closed 39 / 37 / 51 ticks after the injury; red cells 1001 / 1002 / 1022 permille at injury + 10 days; alive; balanced.
- Adult C6 seeds 1-3: load cleared for good by tick 208 / 214 / 215, alive; without phagocytes dead (1,096-1,167 cells lost), load still rising at day 3.
- `GasAdultTests` (C4) 6/6 pass.

## Round 3 (H10-H12, cellular-life 8b1301b merged)

- **H10 (removal row Skin):** Skin CapRate 256 -> 512. Water loss with no skin: +45 % -> +160 %; pathogen entry rises.
- **H11 (removal row Lymphocyte):** acutely activated lymphocytes (Lymph Damage >= 1000) send a help signal to the Skin tissue; phagocytes there kill twice as fast. Adult S06 seed 1: cleared at tick 178 with lymphocytes vs 192 without (before: 194 vs 190).
- **H12 (blocker): the phagocyte ripple.** Three attempts, none kept (see DECISIONS H12). Day-30 phagocytes on the head: 192 / 169 / 129 / 183 / 190 (seeds 1-5), so G2 seed 1 fails on Phagocyte (1280 permille).

Ablation (adult, seed 1, 3 days): 11 met -> 14 met (Skin and Lymphocyte now met). `cell-check` 107/107.
