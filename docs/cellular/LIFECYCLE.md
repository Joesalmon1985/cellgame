# Cellular Life: complete organism lifecycle

Goal: one founding cell to death (conception, embryo, foetus, birth, childhood, adult, old age), one continuous world, at most 3,000 cell agents, observable in Unity. Evolution research stays in `EVOLUTION.md`.

## Checklist

- [x] L0 Baseline review (headless experiments at f8dbd25, see below)
- [ ] L1 Continuous, sustainable embryo (met on S08 for seeds 1-3, 30 and 120 days; S08 approved by the owner 7 Dec 2026 as the standard gestation, S00 kept as a restricted-supply experiment; liver turnover and fetal CO2 resolved by LC15)
- [x] L2 Foetal organ set (liver, kidney, fat, muscle, beta, circulation): all organs bud and persist on S08 to 120 days, seeds 1-3, no cap blocks (LC16); they carry the newborn through birth (LC17)
- [x] L3 Birth (S09, LC17): seeds 1-3 born on day 40 and alive at day 100 with every organ; nothing added at birth
- [ ] L4 Childhood growth (not capped by the agent limit, no quotas)
- [ ] L5 Timescale audit
- [ ] L6 Adult homeostasis (FA and AA accumulation, fat storage, phagocyte oscillation)
- [ ] L7 Mechanistic ageing (M0/M1/M2), lifetime scenario with challenges
- [ ] L8 Unity lifecycle view, checkpoints and continuation

## L0 evidence (f8dbd25, `cellgame-lifecycle/REPORT.md`, outside the repo)

Established (measured):
- Embryo (S00, 10 seeds) plateaus at about 450 cells; heart muscle and neurons die of Energy on day 1; gut lining lost by day 2, red cells by day 14.
- Amino-acid uptake stops because embryo fluid sits at the trophoblast import cap (8000), not from a fault. Glucose is supply-limited (all 800/tick taken).
- Germ-layer compartments run at 3,000 to 19,500 per-mille crowding; skin forms late in 7 of 10 seeds.
- Adult fixture: fat reserve falls linearly to 0 by about day 1,800 (fat cells never store); arterial FA and AA rise without bound; the 211 non-dividing fixture cells are immortal.
- M2 mut10 dies on days 161 to 230; with both genes, gut hyperplasia then collapse, death on days 27 to 34.
- Recurring fasts kill once fat is gone (days 1,813 and 1,933).

Hypotheses at L0, now tested: heart deaths came from overproduction and starvation (48 heart cells budded where the design has 2, with no circulation to feed them), confirmed. The red-cell excess was not Epo: it was constitutive marrow production at adult rate, made four times cheaper by LC3 juvenile scaling of stem-lineage bursts.

## Decisions

- **LC1 Life graph.** `Graph.Life` holds adult and embryo compartments in one world (`LifeFixture`, fixture 4, cap 3000). Adult organs start empty of substances except water and mineral at embryo-fluid concentration. A germ-layer link to an organ is dormant until the organ holds a cell, and morphogen never crosses into organs (v1 without this diluted morphogen and reached only 128 cells). Embryo and adult fixtures are unchanged: hashes identical to f8dbd25 (adult S1 seeds 1 to 2, 3 days; embryo S0 seeds 1 and 3, 5 days).
- **LC2 Home-organ budding.** In the Life world a differentiating daughter is placed in its type's home compartment (`TypeBudget.Place`; the least-populated one per weight if several; all-blood types in marrow blood).
- **LC3 Juveniles.** Superseded by LC10. (It made budded daughters 25 % of design and scaled every cell's nutrition threshold by 25 %, so grown cells starved only below 20 % body.) Upkeep still scales with body AA below design in the Life world.
- **LC4 Telemetry.** `cell-run life` streams series, population, pools, types, failure, milestones and differentiation CSVs plus a summary with commit, seed, scenario and ledger check. Exit code fails on any unbalanced day.

- **LC5 Life rule lists.** `TypeDef.LifeRules` replaces a type's rules in the Life world only. Layer progenitors need 1,100 to 2,000 ticks of age to reach budding size there, so the Life program uses later windows (`LifeMesoWindows`, `LifeEctoWindows`) in dependency order: vessel lining, blood stem cell, heart, lymphocyte, fibroblast, vessel lining; glia before neurons, then skin. Mesoderm makes no red cells.
- **LC6 Cord.** Placental fluid (outer tissue pool) exchanges with venous blood at `UmbilicalRate1024` (1024, full equilibration), scaled by vessel-lining count up to 8, so there is no cord before vasculogenesis and no heartbeat is needed for it. With no perfused organ, blood does not leave the arteries (adult never reaches this).
- **LC7, LC12 Mother as a reservoir (S08 gestation).** `S08Gestation` holds the Maternal pool at adult design blood (`GasBlood`, O2 45, glucose 10, amino acids 6 per volume unit) from implantation. In the Life fixture that pool has 4,000 volume units (`UteroplacentalVol`, the mother's blood met per tick). The placenta limits intake, not a ration. A fixed-ration S08 at 8 times S00 was tried first: it over-hydrated the body (water times 9), so it was replaced.
- **LC8 Niches.** A bud settles only where its home tissue has room (Crowding below 1000) and a free niche: fewer cells of its type there than the type's design placement (`NicheBoundPermille` 1000; circulating types counted over the whole body). This is a structural upper bound and never a target. At 2000 permille the marrow filled with stem cells and made no progenitors. Without niches, early types packed every organ.
- **LC9, LC11 Shortage builds supply.** A mesoderm progenitor whose layer is short of O2 or glucose buds vessel lining (only into occupied tissue), then heart muscle once the vessel niches are full, before the old shortage holds. Without this the shortage hold blocked the only cells that could relieve it.
- **LC10 Size and maturity (replaces LC3).** A germ-layer bud is born at the size of its parent: one embryo body, `EmbryoBodyAA` and `EmbryoBodyFA`, or the design if smaller. Until its body first reaches the design (`World.CMature`), its O2 and nutrition thresholds are scaled by its birth size (the smaller of the AA and FA ratios). After that, it is held to full design thresholds, as in every other world. Upkeep scales with body. Adult stem and progenitor lineages make cells at design size.
- **LC13 Placenta grows.** From trophoblast age 1440 (after gastrulation) trophoblasts grow and divide before they shuttle, up to `TrophoCrowding` (48 cells). Ungated, it crowded out the inner cell mass and no germ layers formed.
- **LC14 Red cells on demand.** Life-world progenitors have no red-cell window. They burst into red cells while marrow tissue O2 is below `LifeRedO2Conc` (14,000 since LC15; adult marrow about 32,000), or on Epo. After birth, the cord's loss should drive production.
- **LC15 Placental branch.** The placenta (EmbryoOuter) is a systemic branch of the blood-flow loop: it takes `PlacentaVesselShare` (800 permille of an organ's weight) scaled by cord vessels up to 8, exchanges with the placental fluid at `PlacentaCapRate1024` (1024) and returns through liver blood (umbilical vein to portal route), so the liver sees maternally supplied blood first. Placental blood volume 1500. (Correction, LC16: the maternal CO2 setting had no effect; `GasBlood` sets CO2 only where the plasma mix lists it, so the maternal pool held 0 CO2 throughout L1 and LC15.) The branch exists only while `CordOpen` (hashed in Life); closing the cord removes it. Red-cell set point raised to 14,000 after a sweep (10,000: liver 540 births in 30 days, mostly Oxygen deaths; 14,000: about 50; 20,000: the body reaches the cap, 72,000 cap blocks).
- **LC16 Foetal organs (L2).** (a) Late organs bud from the germ layers with the existing adult types, open-ended after the vessel lining and tried in order: mesoderm kidney tubule, skeletal muscle, fat cell (rules 546-548); endoderm beta cell after the liver (564). A bud with no free niche falls through to the next rule. (b) Villous exchange: while the cord is open the placental blood pool also exchanges O2, CO2, water, urea and lactate with the Maternal pool across the trophoblast layer, at the same trophoblast-scaled rate as the intervillous fluid (red cells hold most of the blood's CO2 and never reach the fluid). (c) The Maternal pool's CO2 is set explicitly to the adult arterial value (9 per volume). (d) The fetal lung is fluid-filled: no air exchange in the Life world while the cord is open (the diaphragm muscle otherwise breathed air in utero, an external O2 source of adult size). (e) Juvenile skeletal muscle takes fuel before it builds body (Life rule order); in the adult order it alternated amino acid uptake and body building and starved (11,800 Energy deaths in 30 days). (f) The whole-body niche bound applies to light blood cells (red cells, platelets) too, and while the cord is open the bound for blood-cell types is `FetalBloodNichePermille` (800): with the lung closed, fetal Epo drives red cells to the bound, and the adult design plus the placenta and germ layers does not fit in 3,000 at 1000. Tried and withdrawn: a germ-layer lifespan with age inherited at division (the inner cell mass then never finished committing; ectoderm reached 1,250 cells by day 30).
- **LC17 Birth (L3) and the fuel fixes it needed.** (a) `EvKind.Birth` / `World.Birth()`: the cord is cut (`CordOpen` false: no placental branch or umbilical exchange, air exchange starts, blood-cell niches take the adult bound) and the placenta is delivered (every cell in the outer compartment and its blood and tissue pools leave through the Maternal interface). Nothing is added or replaced. (b) Scenario S09 Birth: S08 gestation, birth on day `LifeBirthDay` (40), then the S01 adult day (three meals, water, air). (c) Germ layers end after organogenesis (Life only): they divide only below `LifeGermDivideAge` (10 days; the rule replaces the body-size condition, which Divide checks itself) and live `LifeGermLifespan` (30 days); they had been linked to their organs (LC1) and kept replacing every lost organ cell. (d) Muscle in the Life order also feeds before it works (diaphragm cells under breathing drive contracted every tick and starved, so there was no breathing at birth). (e) Fat: fat tissue Insulin peaks at 330-430 after adult meals, so the adult Fed level (500) is never met; the adult fixture never stores fat (Experiment 2: stored fat 0 by year 10). Life fat cells read Fed/Unfed at `LifeFatInsulinFed` (200), take fatty acid only while holding under 300 free (the adult rule has no limit: the first cells in the pass took the whole pool), and store in steps of 20 up to `LifeFatCellCap` (800,000, the adult fixture's store). (f) Amino acids: the Life liver deaminates surplus amino acids (to glucose and urea) whenever its tissue holds more than `LifeAminoExcessConc` (20,000), not only in fasting. (g) Checkpoints of a Life world also save maturity, cord state, block counters and pool volumes. Before (e), the newborn had no fat, free fatty acid vanished within 2 hours of birth, the diaphragm fell below its ATP reserve and breathing stopped (seed 2 died 5 hours after birth).
- **Telemetry.** Per-type `CapBlocked` (no free agent slot) and `SpaceBlocked` (no home with room or a free niche) are counted separately in the Life world. `cell-run life` adds the cord rate, vessel count and both block counts. The viewer preset `L1-life` runs the Life world live.
- Controls: adult (S1, seeds 1 and 2, 3 days) and embryo (S0, seeds 1 and 3, 5 days) day hashes are identical to f8dbd25 after LC5 to LC14; after LC15, LC16 and LC17 adult S1 and embryo S0, seeds 1 and 2, 30 days, identical (the fat and amino-acid fixes are Life-world rule lists).

## L1 criteria (frozen 7 Dec 2026, before validation)

On seeds 1 to 3, Life fixture, S00, 30 days: ledgers balanced every day; at day 30 present and self-renewing: blood stem, red cell, gut lining, skin, alveolar, vessel lining; heart muscle and neurons alive at day 30; live cells below 3,000 at day 30 (the cap is not the growth control).

**L1 amendment (7 Dec 2026, recorded, not silent).** The frozen text names S00. With LC12 the Life fixture's Maternal pool is 4,000 volume units, and S00's fixed ration into it dehydrates the embryo: seed 1 dies at tick 190. S00's ration also cannot feed a full organ set: one designed heart cell needs about 700 O2 per tick, against 3,000 per tick for the whole embryo. L1 is therefore evaluated on S08 (the mother as a reservoir), with every other criterion unchanged. The owner should confirm this amendment.

## Results

30 days, seeds 1 to 3, commit 69466c3+wip (cells at day 30, or day lost):

| type | embryo fixture (s1/s2/s3) | life fixture (s1/s2/s3) |
|---|---|---|
| live cells | 461 / 456 / 366 | 2998 / 3000 / 2994 (cap) |
| blood stem | 17 / 17 / 17 | 30 / 30 / 30 |
| red cell | lost d14 (all) | 2318 / 2323 / 2317 |
| platelet, phagocyte | never | 200-215, 92-115 |
| gut lining | lost d2 (all) | 9 / 16 / 10 |
| skin | 82 / 83 / never | 70 / 72 / 71 |
| alveolar | 76 / 76 / 79 | 36 (all) |
| heart muscle | lost d1 | lost d12 |
| neuron | lost d1 | lost d1-2 |
| vessel lining | 18 / 19 / never | never |
| fibroblast | 4-6 | never |

Ledgers balanced on every day in all six runs. Blood and gut lineages now persist and the heart survives 12 days instead of 1; L1 is not met (heart, neurons, vessels, cap hit). Regressions: vessel lining and fibroblasts no longer appear.

### L1 validation: Life fixture, S08, commit 52df37e+wip (LC14 on top)

Cells at the end of the run (seeds 1 / 2 / 3). Ledgers were balanced on every day in all runs, and no division was cap-blocked in any run.

| | 30 days | 120 days |
|---|---|---|
| live cells | 1946 / 1806 / 1993 | 1810 / 1822 / 1931 |
| heart muscle (budded, died) | 2 (2,0) / 2 (3,1) / 2 (3,1) | 2 / 2 / 2, the same cells |
| neurons, glia | 10, 7 / 10, 7 / 11, 7 | 10, 7 / 10, 7 / 11, 7 |
| vessel lining, fibroblast | 43, 40 (all) | 43, 40 (all) |
| blood stem, progenitor | 27, 12-13 | 27, 13 |
| red cell (made) | 743 / 649 / 857 | 679 / 755 / 803 (7,200-8,500 made) |
| gut lining (made) | 32 / 32 / 30 (about 1,860) | 31 / 31 / 30 (about 7,430) |
| skin (made) | 66 / 54 / 48 (about 450) | 57 / 48 / 60 (about 1,890) |
| alveolar | 20 | 20 |
| liver cell (made, died) | 8 (about 540, 530) | 8 (about 2,200, 2,190) |
| trophoblast | 48 | 48 |

- **Circulation:** cardiac output is 450-900 (adult rest is 450). Fetal arterial O2 is about 15,000 to 20,000, glucose about 13,000 to 15,000 and amino acids about 8,000 (cord and S08), against adult tissue O2 of about 32,000 (marrow) and 57,000 (brain).
- **Deaths:** blood cells, gut lining and skin die of Age, which is renewal. Neurons lose 17 to 31 cells to Oxygen before day 4 (early buds, before the cord opens), then none. The liver turns over about 18 cells per day (Waste about 70 %, Oxygen about 28 %).
- **S00 on the Life fixture:** dead at tick 190 (see the amendment).
- **Tests:** `cell-check` passes 123 of 123 (Life tests: cord closed before vessels, circulation and heart at day 6, niche bounds, juveniles mature). `viewer-check` passes 21 of 21 Unity tests, including the Life preset from one cell to day 4.

L1 status: the essential populations emerge, persist and renew for 120 days, and the cap is never the regulator (on S08, pending confirmation of the amendment). Not yet functional: the liver (constant turnover), and fetal blood CO2 runs at about 36,000 to 46,000 against the adult's 12,000 to 15,000.

## Next (dependency order)

0. Done (LC17): birth. S09, seeds 1-3, 100 days: all born on day 40 and alive at day 100, ledgers balanced every day. At day 100: live 1,391-1,464; red cells 559-586 (Epo-regulated after birth; arterial O2 about 68,000), platelets 286-318, phagocytes 107-156, lymphocytes 131; fat cells 24-25 holding 19.2-20.0 M stored fat (15 M at birth); kidney 3, liver 8, beta 2, heart 2, alveolar 20, skeletal muscle 12, neurons 8-9 (of 12; 4-7 lost to Oxygen, mostly before birth), glia 7; arterial amino acids about 27,000 (bounded), glucose 33,000-39,000. Germ layers ended by day 30. LC16 120-day S08 runs (before LC17): alive, live 2,639-2,668, peak 2,722-2,750, no cap blocks.
0. Done (LC16): foetal organs. Seeds 1-3, 60 days, S08: alive, ledgers balanced every day, no cap blocks, peak live 2,722 to 2,750. At day 60: kidney 3, fat 25, beta 2, liver 8 (23-27 births in 60 days), skeletal muscle 10 (9-24 Nutrition deaths), heart 2, neurons 9-10, glia 7; red cells about 1,685 (at the fetal bound), platelets about 260, phagocytes about 122, lymphocytes 137-190. Arterial O2 about 25,000, CO2 about 18,000 (maternal 9,000). Germ layers persist (ectoderm 16, mesoderm 56, endoderm 18, all space-blocked: their bud attempts find no niche); the placenta (48) and germ layers (90) are embryonic and must end at birth.
1. Done (LC15): placental branch. Seeds 1-3, 30 days: live 2,797 to 2,864, red cells about 1,760, liver 8 cells with about 50 births in 30 days (was about 540), arterial O2 about 20,000, arterial CO2 about 25,000 (was about 40,000), ledgers balanced every day. Cap blocks are now small but non-zero (gut 300 to 420, skin 140 to 170, stem 30 to 75): lymphocytes (about 230, design 133) and platelets (about 350, design 317) overshoot and must be trimmed before L2 organs need the room.
2. Life-world organism death criteria (the Count0-based heart and neuron criteria never fire, and the living-fraction one fires on the founding cell's first deaths).
3. L2 organs: kidney, muscle, fat and beta cells are never budded.
4. Then L3 birth: a cord cut and lung switch in a scenario.
