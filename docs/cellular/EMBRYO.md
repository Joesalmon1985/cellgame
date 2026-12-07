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

## Measured (seed 1, commit on `cell/embryo`)

- **End of S00 (tick 5760):** 463 live, 405 rule cells.
  - Adult cells: RedCell 58, Lymphocyte 179, Neuron 1, Glia 2, VesselLining 13, Skin 18, Fibroblast 50, Alveolar 28, BloodStem 15.
  - Embryonic cells: Blastomere 12, Trophoblast 14, Ectoderm 26, Mesoderm 23, Endoderm 24.
- **Adult types arisen:** 10. HeartMuscle arose and died.
- **Rule cells at day ends:** 195, 497, 389, 405.
- **Cut at 1440:** 195 at the cut, peak 195, 0 a day later; dead at tick 1915.
- **Seeds:** seeds 1-3 give identical counts. The seed drives only the RNG (adult lifespans), so only the hashes differ.

## Honest limits

- **Budding is unregulated, so many adult cells die of unmet needs.** Seed-1 deaths include VesselLining from Oxygen 699, Alveolar from Oxygen 898, Ectoderm from Energy 238 and Neuron from Energy 128. Adult budgets are adult-sized; for example, a cell holds about 250k water at VolWater 50.
  - Three tuning attempts failed:
    1. more glucose and O2 supply: hydration deaths took over;
    2. a hold-when-layer-full rule: E4 fell to 5 or 7 types;
    3. reordered windows plus more supply: the cut control kept growing to 150 %.
  - This is recorded as a blocker (Em9).
- **Gut and Liver never arise** until the fuel loop's types merge.
- **A zero-quantum Signal rule is used as an explicit "hold" action.** The kernel has no no-op rule action.
- **Morphogen link exchange equalises amount per volume,** so levels scale with pool volume. All embryo tissue pools are 1000 to keep thresholds comparable.
- **RedCells are counted in Live but are light cells.** Rule-cell counts are given separately.
- **The placenta is a physiology step, not cells.** Its exchange rate is set by the number of trophoblasts.
