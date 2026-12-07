# Embryo (agent E): one cell to about 400 on maternal supply

A headless, deterministic embryo: fixture `embryo` (id 2) places one Blastomere at tick 0 in `Graph.Embryo`; scenario S00 attaches the Maternal interface at tick 90. Behaviour comes from a **hand-written rule table** (`Rules/EmbryoRules.cs`, RuleSet 5). Nothing is learned or evolved. It reuses the frozen kernel, CoreRules.Maintain and the adult type budgets unchanged.

Run: `cell-run run --fixture embryo --scenario 0 --days 4 --seed 1 --check`. Tests: `DotNet/Cell.Tests/Embryo/EmbryoTests.cs` (7 tests). Summary output: `out/cell/embryo-tests-summary.txt`.

## Graph (compartments 20-24)

| Id | Compartment | Role |
|---|---|---|
| 20 | Outer | Standalone. Its exterior pool is the Maternal interface. It has a small blood pool, so a cell there "sees a free surface" (PairedConc water). Links to 21. |
| 21 | Inner | Inner cell mass. Links to 22, 23 and 24. |
| 22-24 | Ectoderm, Mesoderm, Endoderm layers | Each germ layer sorts itself into its own layer. |

## Stages

1. **Cleavage (E1).**
   - The zygote carries 16 designed bodies plus a wear margin of 160 amino acid.
   - Divide needs two bodies and halves every slot, so four rounds give 16 cells by about tick 45, with no outside supply.
2. **Position (E2).**
   - While young (Age < 40), a Blastomere that sees the free surface turns into a Trophoblast (Differentiate burst 0).
   - When crowded, the others move inward to Inner.
   - Trophoblasts:
     - absorb from the maternal pool, but only while the Outer pool is below a set concentration (demand-driven import);
     - release into their own pool down to a keep level;
     - set the placenta's passive gas and water exchange rate (`Physiology/EmbryoPlacenta.cs`, 500): min(1024, trophoblasts × 64);
     - also set a washout of the maternal pool by substance.
3. **Germ layers (E3)** form by an induction cascade on Morphogen. Cells emit it and others read it locally.
   - Young trophoblasts emit it up to level 4000, so Inner reaches about 2667 and the first committers (Age ≥ 240) become **endoderm** (threshold 1500).
   - Young endoderm emits it up to level 1000, so Inner sits at about 740 and later cells become **mesoderm** (threshold 400).
   - When emission stops, the level decays and the last cells become **ectoderm**.
   - Control: with Morphogen clamped to 0 on every tissue pool, only ectoderm forms.
4. **Adult types (E4).**
   - A layer progenitor that is crowded (≥ 1000 permille) buds one adult daughter (Differentiate burst 1), choosing the type by its own age window. Nothing spawns.
   - Ectoderm gives Neuron, Glia and Skin.
   - Mesoderm gives RedCell, BloodStem, HeartMuscle, Lymphocyte, Fibroblast and VesselLining.
   - Endoderm gives Alveolar. Gut and Liver are in the windows, but those types are absent in this branch, so Differentiate falls through.
5. **Growth and cut (E5).**
   - With supply, the embryo has 405 rule cells after 4 days (463 live).
   - With the supply cut at tick 1440, it stops growing at once. Every rule cell dies of oxygen, energy or nutrition, and criterion 3 records organism death at tick 1915.

## Demand signal (Em10-Em12, round 2)

Progenitors (Ectoderm, Mesoderm, Endoderm) hold, with no budding and no growth, while their own layer pool is short:
- O2 below `BudMinO2Conc` 15000, or
- glucose below `BudMinGlucoseConc` 10000 (both amount x 1000 / volume).

Blastomeres hold their germ-layer commitment on the same two levels. Budding therefore follows what the placenta delivers. The supply ceiling is the trophoblasts' one action per tick (import, then release), so glucose becomes the limit from day 2. The embryo then holds at about 406 rule cells.

## Measured (seed 1, after merging cellular-life 97f7d9f)

| | Before demand signal (Em9) | After (Em10-Em12) |
|---|---|---|
| Live / rule cells at tick 5760 | 525 / 467 | 497 / 406 |
| Rule cells at day ends | 207, 459, 430, 467 | 208, 407, 406, 406 |
| Adult types arisen | 11 (incl. Skin, VesselLining) | 9 (RedCell, Lymphocyte, Neuron, Glia, Fibroblast, GutLining, Alveolar, HeartMuscle, BloodStem) |
| Unmet-need deaths (O2, Energy, Hydration) | 1467 | 18 |
| Cut at 1440: at cut / peak / one day later / dead at | 207 / 212 / 0 / 1883 | 208 / 215 / 0 / 2502 |

Deaths by type and cause, before:
- Alveolar: Oxygen 596, Energy 166
- Glia: Energy 167, Oxygen 14
- Ectoderm: Oxygen 158, Energy 40
- VesselLining: Oxygen 102, Energy 60
- Neuron: Energy 71
- Mesoderm: Oxygen 40
- Skin: Energy 32
- Fibroblast: Energy 15
- HeartMuscle: Energy 6
- GutLining: Age 38 (not unmet need)

Deaths after:
- Neuron: Energy 9
- HeartMuscle: Energy 7
- Glia: Energy 1
- Endoderm: Energy 1
- GutLining: Age 40 (not unmet need)

End counts after: RedCell 91, Lymphocyte 147, Glia 3, Fibroblast 6, Alveolar 76, BloodStem 17, Blastomere 11, Trophoblast 14, Ectoderm 60, Mesoderm 51, Endoderm 21.

- **Seeds.** Seeds 2 and 3 end at 491 and 494 live, with ledgers balanced. The seed drives only the RNG for adult lifespans.
- **The adult is unchanged.** S01 over 30 days gives the same day-30 hashes as 97f7d9f on seeds 1, 2 and 3.

## Honest limits

- **Late adult types are lost.** Skin and VesselLining no longer arise: their age windows open after glucose has become the limit, so the progenitors are holding. Neuron and HeartMuscle still arise and then die of Energy, because their adult budgets are larger than the embryo's pools supply. Embryo-scaled budgets were not tried, because they would need new type ids or a change to the adult budgets.
- **The supply ceiling is the trophoblasts' actions, not the mother.** Up to day 2 the maternal pool has surplus glucose. After that the Outer glucose level stays near 2000 while 14 trophoblasts import and release.
- **GutLining arises now that the gut types have merged.** Liver is still missed, because its window opens later.
- **A zero-quantum Signal rule is used as an explicit "hold" action.** The kernel has no no-op rule action.
- **Morphogen link exchange equalises amount per volume,** so levels scale with pool volume. All embryo tissue pools are 1000 to keep thresholds comparable.
- **RedCells are counted in Live but are light cells.** Rule-cell counts are given separately.
- **The placenta is a physiology step, not cells.** Its exchange rate is set by the number of trophoblasts.
