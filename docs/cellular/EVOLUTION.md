# Somatic evolution: checklist and results

Research question (owner, 7 Dec): under what conditions do self-interested cells evolve strategies that support the organism, and when does competition between cells undermine it? This file is the single checklist and results record for the Darwinian phase. Decisions are V1 and on, in `DECISIONS.md`.

## Checklist

| Stage | Status |
|---|---|
| 1. Review unfinished work | done. E (embryo Em10-12) merged after cell-check. G (C7) and H (B2 ripple, C5) stopped at the usage limit mid-attempt; their unverified edits are saved as WIP commits 825169d on `cell/fix-fuel` and 6113e92 on `cell/fix-blood`, not merged. |
| 2. Reference baseline (M0) | done. On f0c56ce: cell-check 108/108; S01 30 days alive, ledgers balanced; day-30 hashes fa401468a9ae8bfe, 3ec0bb8381a66bf3 and 6965f4ae3cc460bc on seeds 1-3. Unchanged after V1 (test `M0_ConfiguredIsIdenticalToNeverConfigured`; seed 1 re-run gives the same hash). |
| 3. Lineages and heritable genes | done (V1). Genes: `specialist` and `crowd_sense`. Mode M2 mutation is used in E06. |
| 4. E01 neutral drift | done |
| 5. Cost of specialist work | done: export is the cost (V2) |
| 6. E02 competition | done |
| 7. E03 rare-mutant invasion | done |
| 8. Mutation (E06) | done (specialist only), below |
| 9. Regulation and scarcity (E04, E05) | one probe (crowd_sense), below |
| 10. Into other adult tissues | not started |

## Method

**Tissue.** The gut lining in the full clamp-free adult, on S01 for 30 days.
- 30 cells, each living half a day.
- About 1,850 divisions in 30 days, so about 60 cell generations.

**Lineages.**
- A cell is in lineage A (reference genes) or lineage B (the strategy under test).
- B starts as half of the 30 cells, or as one cell. A seeded shuffle picks which cells.
- Lineage counts change only by the cells' own division and death.
- Nothing rewards organism health, and no cell can read it.

**Specialist work.** The four export rules move absorbed glucose, amino acid, fatty acid and water from the cell to the gut capillary.
- These exports feed every other cell, and the exporting cell gets nothing back.
- A cell with `specialist` = g carries out an export it would otherwise take with probability g/1000. A skipped export leaves the material in the cell, and the cell's one action that tick passes to its next rule.

**Crowding sensitivity.** `crowd_sense` scales the Crowding signal the cell perceives in its own rule conditions.

**Commands.**
- `cell-run evo --exp NAME [--gene specialist=500] [--mutants 1 | --frac 500] [--seeds 1-40] [--days 30]`
- It writes `out/cell/evo/NAME/summary.md`, `series.csv` (hourly per seed) and `clones.csv`.
- Each 20-seed, 30-day experiment takes about 19 s.

## Results

Fixed means the other lineage reached 0 cells within 30 days.

| Experiment | B strategy | B at start | Seeds | B fixed | B lost | Both present | Organism died |
|---|---|---|---:|---:|---:|---:|---:|
| E01 neutral | reference (marker only) | 15 of 30 | 20 | 7 | 6 | 7 | 0 |
| E02 | specialist 500 | 15 of 30 | 20 | **20** | 0 | 0 | 0 |
| E02 | specialist 0 | 15 of 30 | 20 | **20** | 0 | 0 | **20** |
| E03 neutral | reference | 1 of 30 | 40 | 0 | 37 | 3 | 0 |
| E03 | specialist 900 | 1 of 30 | 40 | 1 | 37 | 2 | 0 |
| E03 | specialist 500 | 1 of 30 | 40 | **7** | 31 | 2 | 0 |
| E03 | specialist 0 | 1 of 30 | 40 | **31** | 9 | 0 | **31** |
| E05 probe | crowd_sense 500 | 1 of 30 | 40 | **33** | 7 | 0 | 0 |

### What the numbers show
1. **Drift is strong in a 30-cell tissue.** Under neutral drift one lineage fixes within 30 days in 13 of 20 seeds, about equally often either way (B fixed 7, lost 6). Any claim of selection has to beat this. A single neutral cell never fixed in 40 seeds (expected long-run chance 1/30).
2. **Cells that do less work for others win.** A free rider's chance of invading rises with how little it exports: 1, 7 and 31 of 40 for exporting 90 %, 50 % and 0 %, against 0 of 40 for the neutral cell.
   - At half export, B makes more births per cell (about 60) than A (about 55-58) in every seed.
   - All deaths are from age, so the advantage is reproduction, not survival.
   - The likely route: material the cell keeps lets it regrow its body and divide first when a neighbour dies. This is inferred from the birth rates; cell inventories were not traced.
3. **Selection inside the tissue can kill the organism.** A gut lining that exports nothing fixes and the body starves. All neurons or all heart muscle die between day 17 and day 25: in 20 of 20 seeds from a 50/50 start, and in 31 of 31 successful single-cell invasions.
   - Nothing in the tissue suppresses the cheater: no regulatory mechanism notices low export.
   - This is a tragedy of the commons, produced by the mechanics, not built in.
4. **Half export is a stable free rider that the body tolerates.** At specialist 500 the whole gut is taken over and the organism still lives.
   - Skipped exports are mostly carried out a tick later: exports per cell-hour fall only from about 14.0 to 12.9.
   - So the cost to the organism is small and the gain to the cell is decisive.
5. **Losing growth inhibition gives hyperplasia, not cancer.** A cell that perceives half the crowding takes over the gut in about one day (33 of 40 seeds). The tissue then settles at about 72 lining cells instead of 30.
   - It stops there because the mutant still reads crowding, at half gain.
   - The body lives, and no division was blocked by the computational cap (cap-blocked = 0 in every run).

### E06: spontaneous mutation
Setup: the whole gut lining starts with the reference genes (specialist 1000, the maximum). In M2 a gut division mutates `specialist` with the given chance, by a uniform step of up to the given size; `crowd_sense` is not mutated, so that one trait is measured at a time.

Because 1000 is the upper bound, mutation alone pushes the mean down. The control therefore runs the same mutation with the gene disconnected from behaviour (no specialist rules, `--spec 99999`): any decline there is drift plus the boundary, with no selection.

| Arm | Mutation per division | Step up to | Seeds | Mean specialist, day 30 (± s.e.) | Range | Exports per cell-hour, days 25-30 | Organism died |
|---|---:|---:|---:|---|---|---:|---:|
| E06 | 10 % | 100 | 20 | 888 ± 12 | 761-965 | 13.2 | 0 |
| control (gene disconnected) | 10 % | 100 | 20 | 901 ± 12 | 726-956 | - | 0 |
| E06 high | 30 % | 300 | 20 | **222 ± 14** | 129-375 | 10.1 | 0 |
| control (gene disconnected) | 30 % | 300 | 20 | 530 ± 40 | 128-834 | - | 0 |

6. **At low mutation, selection is invisible within 30 days.** The decline (1000 to 888) is the same as the control's (901). Small steps give a small advantage, and drift in 30 cells swamps it.
7. **At high mutation, selection drives export down.** Mean specialist falls to 222 against 530 in the control: 308 lower, more than 7 standard errors. It falls in every seed, and the spread between seeds is a third of the control's.
   - The decline slows after day 20 (292 at day 20, 222 at day 30), and no seed went below 93 at any sampled day.
   - The organism lives in all 20 seeds. Exports per cell-hour fall only about 25 %, because skipped exports are mostly done a tick later. Arterial glucose at day 30 averages 148 % of its starting value, against about 232 % at low mutation.
   - So mutation plus selection erodes cooperation steadily. In 30 days the body still copes, but the trend points towards the E02 outcome (export 0, death). The 120-day run below answers this.

**E06 long (120 days, high mutation, 20 seeds per arm).**

| Day | 15 | 30 | 60 | 90 | 120 |
|---|---:|---:|---:|---:|---:|
| Mean specialist, mutating (bodies alive) | 375 | 222 | 227 | 189 (13) | 240 (4) |
| Mean specialist, control | 629 | 530 | 542 | 519 | 513 |

8. **The organism dies in 16 of 20 mutating bodies, and in none of the 20 controls.** Deaths fall between day 72 and day 120 (median about day 91). In 15 of them all the heart muscle dies; in the other, too few cells are left alive.
   - The gene plateaus at about 200-250 from day 30. It does not run down to 0 before death: one to two days before death the mean is 57-252, the same range as the 4 survivors.
   - Exports per cell-hour in the last 5 days before death (5.8-11.0) overlap the survivors' (11.4-13.7) but are lower on average.
   - **Traced cause (rerun with fatty acids, fat stores and heart state recorded; same 16 deaths):** every heart muscle death is from Energy (31 cells, all seeds). The path is fat:
     - Body stored fat falls from 20.0 M to 15.5 M at day 30, 7.5 M at day 60 and 1.8 M at day 90 in the mutating arm. In the control it falls only to 17.5 M by day 90.
     - Arterial fatty acid in the mutating arm peaks near day 10, then falls (37 k at day 30, 13 k at day 90). In the control it keeps rising (241 k at day 90).
     - In the traced seeds (1, 2, 10, 13) stored fat reaches 0, then within a day or two arterial fatty acid drops to about 1 k and the heart's own fatty acid to near 0. Heart ATP falls and the heart dies, although glucose is still present.
     - So the gut's reduced fatty-acid export is covered for weeks by the fat reserve, and the body dies when the reserve runs out. The heart dies first because it runs on fatty acids.
   - In both arms arterial amino acid rises several hundredfold over the run, and in the control arterial fatty acid rises about 170-fold while stored fat still slowly falls. That is a property of the reference body, not of evolution, and should be looked at separately.

### Evidence for and against selection favouring cooperation
**Against, in this tissue:**
- Within the gut lining, selection favours less cooperation at every tested level.
- Nothing local pays a cell back for exporting.
- With an all-or-nothing cheater the organism dies.
- Under spontaneous mutation (E06 high) export declines faster than in the neutral control in every seed, and the organism dies in 16 of 20 bodies by day 120 against 0 of 20 controls.

**For:** only in the trivial sense that the reference behaviour holds when no variant arises. No tested mutant was resisted except by drift: specialist 900 fixed once, the neutral marker never.

Survival of cooperation will need either a local mechanism that ties a cell's reproduction to its contribution, or selection between organisms. Neither exists in the model yet. Which one to add is an open design question, not a result.

## Limitations
- One tissue (gut lining), one scenario (S01), 30 days, 20-40 seeds per arm.
- The rates in the summary table come from 20-40 Bernoulli trials per arm, so they carry wide intervals. For example, 7 of 40 is roughly 7-33 % at 95 %.
- The gut lining ages as a cohort and its mothers keep their age at division (J1). That shapes drift and may favour whichever lineage holds more material when a cohort dies.
- The cost of exporting arises from rule order and the one-action-per-tick rule. A different rule order could change its size.
- No immune surveillance or apoptosis acts on gut cells. E05 so far tests only the crowding gene.
- E06 mutates only `specialist`, and used two mutation settings (only the high one ran 120 days). The gut-to-heart path was traced in four seeds in detail and by arm means otherwise. The high setting (30 % of divisions, steps up to 300) is far above any biological rate; it compresses time, it is not realistic.
- The run summaries' "B lost in 20" line is an artefact for E06, where no B cells exist at the start; use the gene table above.

## Next three tasks
1. **E04:** repeat E02-E03 under scarcity (S02 fasting) and with a second dividing tissue (skin or marrow progenitors), to see whether conditions change which strategy wins.
2. **E05:** add one physically grounded local enforcement mechanism, and test whether it stops the specialist-0 invasion and the E06 decline without arbitrary penalties. Candidates are apoptosis on a cell's own hoarded stock, or phagocyte surveillance of cells over a body threshold.
3. **Reference body check:** find out why arterial amino and fatty acids accumulate in the healthy adult while fat cells do not refill (fat cells are not storing the surplus). This affects how long any body can survive an export shortfall.
