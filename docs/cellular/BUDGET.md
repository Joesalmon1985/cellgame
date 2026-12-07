# Cellular Life: BUDGET

Kernel agent K, 7 Dec 2026. The designed steady state of the 3,000-cell adult at rest, balanced on paper across the three ledgers before any organ code exists. Numbers live **only** in the budget source files; this document explains them. Regenerate every table with `cell-run budget`. Test: `Cell.Tests/BudgetTests.cs`.

## 1. Files and owners

| File | Owner | Holds |
|---|---|---|
| `DotNet/Cell.Sim/Budget/BudgetCore.cs` | K, **frozen at G1** | matter units, the 14 recipes, time, damage, signal decay, organism-death share, standard pool mixes, placeholder types (90-96) |
| `Budget/BudgetGas.cs` | A | type and compartment ids; red cell, neuron, glia, vessel lining, alveolar, heart muscle; Arterial, Venous, Lung, Brain, Heart; circulation and breathing constants |
| `Budget/BudgetFuel.cs` | B | fat cell, gut lining, skeletal muscle, liver cell, beta cell; Gut, Liver, Muscle, Fat, Pancreas; diet and meal times |
| `Budget/BudgetWater.cs` | C | skin, fibroblast, kidney tubule, blood stem cell, progenitor; Kidney, Skin, Marrow; excretion |
| `Budget/BudgetDefense.cs` | D | platelet, phagocyte, lymphocyte; Lymph |
| `Budget/BudgetModel.cs`, `BudgetTypes.cs` | K, frozen | the paper model and the record types |

Every `TypeBudget.Upkeep` and every recipe is a **core number, frozen at G1**: ask the master to change one. Everything else in a loop file belongs to its owner, provided `BudgetTests` stays green. (Naming quirk: the Skin type's budget field is `Budget.Skin_` because `Budget.Skin` is the compartment.)

## 2. Units

- **Matter unit = molar mass** (g/mol): O2 32, CO2 44, water 18, glucose 180, amino acid 89 (alanine), fatty acid 256 (palmitate), glycogen 162 (one glucosyl unit), stored fat 256 (one stored fatty acid; glycerol not modelled), urea 60, lactate 90, mineral 58 (NaCl), ATP 0. An amount of 1 is one abstract "molecule-unit"; recipes are real stoichiometry, so they balance exactly.
- **ATP** is energy only. 1 glucose aerobic = 30 ATP, anaerobic = 2, lactate = 15, fatty acid = 106, two amino acids = 30.
- **Volumes** are abstract volume units; blood totals 5,000. Concentration = amount / volume. Standard plasma per volume unit: O2 5, CO2 10, water 5,000, glucose 10, amino acid 6, fatty acid 2, urea 1, lactate 1, mineral 5 (interstitial: O2 4, CO2 12, rest the same).

## 3. Recipes (BudgetCore, frozen)

| Id | Recipe | In | Out | ATP |
|---|---|---|---|---|
| 1 | AerobicGlucose | glucose 1, O2 6 | CO2 6, water 6 | +30 |
| 2 | Glycolysis | glucose 1 | lactate 2 | +2 |
| 3 | LactateOx | lactate 1, O2 3 | CO2 3, water 3 | +15 |
| 4 | FatOx | fatty acid 1, O2 23 | CO2 16, water 16 | +106 |
| 5 | AminoOx | amino acid 2, O2 6 | CO2 5, water 5, urea 1 | +30 |
| 6 | GlycogenStore | glucose 1 | glycogen 1, water 1 | -2 |
| 7 | GlycogenRelease | glycogen 1, water 1 | glucose 1 | 0 |
| 8 | FatStore | fatty acid 1 | stored fat 1 | -1 |
| 9 | FatRelease | stored fat 1 | fatty acid 1 | 0 |
| 10 | GluconeoLactate | lactate 2 | glucose 1 | -6 |
| 11 | GluconeoAmino | amino acid 2, CO2 1, water 1 | glucose 1, urea 1 | -8 |
| 12 | BuildBodyAA | amino acid 1 | body AA 1 | -4 |
| 13 | BuildBodyFA | fatty acid 1 | body FA 1 | -2 |
| 14 | BreakBodyAA | body AA 1 | amino acid 1 | 0 |

## 4. Cell types (energy per type)

ATP per tick = passive `Upkeep` (paid every tick) + designed `ActionAtp` (the resting cost of the type's actions; paper only). Per day = count x (upkeep + action) x 1,440. Shares are of the whole body (138.2 million ATP per day; 95,985 per tick).

| Id | Type | Count | Placement | Upkeep + action /tick | Fuel mix (glucose/fat/amino, permille) | Lifespan | Body AA/FA | Share |
|---|---|---:|---|---:|---|---|---|---:|
| 1 | Red cell | 2,100 | all blood pools by volume | 0 (light) | none | 12 d | 200/50 | 0 |
| 2 | Platelet | 317 | all blood pools | 0 (light) | none | 1 d | 100/40 | 0 |
| 3 | Phagocyte | 150 | all blood pools | 18 + 2 | 1000/0/0 | 1 d | 400/100 | 3.1 % |
| 4 | Lymphocyte | 133 | Lymph | 14 + 1 | 800/200/0 | 30 d | 300/100 | 2.0 % |
| 5 | Neuron | 12 | Brain 10, Heart 1, Lung 1 | 1300 + 100 | 1000/0/0 | never | 3000/1500 | 17.5 % |
| 6 | Glia | 7 | Brain | 600 + 30 | 1000/0/0 | never | 1500/600 | 4.5 % |
| 7 | Vessel lining | 55 | 3-6 per organ | 40 + 4 | 600/400/0 | never | 1000/300 | 2.5 % |
| 8 | Skin | 43 | Skin | 27 + 3 | 600/400/0 | 3 d | 800/300 | 1.3 % |
| 9 | Fibroblast | 40 | Skin 20, Muscle 10, Gut 5, Heart 5 | 27 + 3 | 600/400/0 | never | 1000/300 | 1.2 % |
| 10 | Fat cell | 25 | Fat | 35 + 5 | 300/700/0 | never | 600/800 | 1.0 % |
| 11 | Gut lining | 30 | Gut | 130 + 20 | 300/200/500 | 0.5 d | 800/200 | 4.6 % |
| 12 | Alveolar | 20 | Lung | 60 + 6 | 700/300/0 | never | 800/300 | 1.3 % |
| 13 | Skeletal muscle | 13 | Muscle 10, Lung 3 (breathing) | 1350 + 150 | 300/700/0 | never | 6000/1500 | 20.3 % |
| 14 | Heart muscle | 2 | Heart | 3500 + 500 | 300/700/0 | never | 5000/1500 | 8.3 % |
| 15 | Liver cell | 8 | Liver | 2300 + 200 | 200/500/300 | never | 6000/2000 | 20.8 % |
| 16 | Kidney tubule | 3 | Kidney | 2000 + 500 | 300/500/200 | never | 5000/1500 | 7.8 % |
| 17 | Beta cell | 2 | Pancreas | 180 + 20 | 1000/0/0 | never | 1000/300 | 0.4 % |
| 18 | Blood stem cell | 27 | Marrow | 45 + 5 | 800/200/0 | never | 1000/300 | 1.4 % |
| 19 | Progenitor | 13 | Marrow | 80 + 20 | 700/300/0 | 2 d | 1000/300 | 1.3 % |

Family totals: blood and immune 2,700, nervous 19, structural 228, processing 13, maintenance 40 = 3,000 (test). Organ shares (by compartment): brain 19.4 %, liver 21.0 %, muscle 16.2 % (+ breathing muscle in Lung), heart 10.1 %, kidney 8.0 %, gut 5.0 %, lung 7.7 %, rest small. Human resting shares are about brain 20, liver 20, muscle 20, heart 10, kidney 7: test bands 15-25 % (brain, liver), 13-25 % (muscle), 5-12 % (heart, kidney). At rest no type has an anaerobic or lactate share, so lactate is 0 on paper; exertion (S07) adds glycolysis in muscle and lactate clearance in liver and heart.

Red cells and platelets are light agents (D14) with no metabolism (K8).

## 5. Matter per day (whole body, at rest)

| Substance | Enters | Used by cells (consumed - produced) | Leaves | Residual |
|---|---:|---:|---:|---:|
| Glucose | 2,314,364 (diet) | 2,314,364 | 0 | 0 |
| Amino acid | 936,000 (diet) | 936,000 (oxidised in gut, liver, kidney) | 0 | 0 |
| Fatty acid | 516,473 (diet) | 516,473 | 0 | 0 |
| O2 | 28,573,063 (Air) | 28,573,063 | 0 | 0 |
| CO2 | 0 | -24,489,752 (made) | 24,489,752 (Air) | 0 |
| Water | 30,000,000 (drink + food) | -24,489,752 (metabolic water) | 39,489,752 urine + 15,000,000 skin | 0 |
| Urea | 0 | -468,000 (made in gut, liver, kidney) | 468,000 (urine) | 0 |
| Mineral | 30,000 (diet) | 0 | 30,000 (urine) | 0 |
| Glycogen, stored fat | 0 | 0 net per day (stored after meals, released between) | 0 | 0 |
| Lactate | 0 | 0 at rest | 0 | 0 |

How to read it: the diet (`BudgetFuel.Daily*`) is set to exactly what the cells' fuel mixes use; O2, CO2 and urea are the targets the lung and kidney must deliver (the Air and Urine flows are derived from cell use, not chosen); water intake minus surface loss plus metabolic water equals urine. Body growth and death are matter-neutral on a day: a birth takes a designed body from the local pool and a death returns it.

Per tick at rest: O2 19,843, CO2 17,007, glucose 1,607, fatty acid 359, amino acid 650.

Per compartment the same table (cell use only; blood delivers it) comes from `cell-run budget`, for example: Brain O2 5.37 M/day, glucose 0.89 M/day; Liver O2 6.07 M, amino acids 0.58 M, urea made 0.29 M; Muscle O2 4.74 M, fatty acids 0.15 M; Blood (phagocytes) O2 0.86 M, glucose 0.14 M. `cell-run budget --compare --fixture <name> --days N` prints designed use against measured recipe use and capillary-to-tissue delivery per compartment.

## 6. Circulation and breathing (first-cut design for agent A)

- Resting cardiac output 500 volume units per tick from 2 heart cells x quantum 10 x `FlowPerHeartWork` 25 (mean over 4 ticks). Blood volume 5,000: Venous 2,000, Lung capillary 500, Arterial 1,000, organ capillaries 1,500 split by vessel share (brain 140, heart 40, gut 200, liver 70, kidney 200, muscle 180, fat 50, skin 60, marrow 30, pancreas 10, lymph 20 permille).
- O2 must reach 19,843 per tick. 2,100 red cells (O2 exchange volume 30) pass the lung about 210 per tick; at the Air equilibrium concentration `AirO2Conc` 60 a red cell holds up to 1,800, so carriage capacity is ample. The limiting step on the first-cut numbers is the Air step: at `G` = 512/1024 (3 breathing cells x work 10 x 20 alveolar x `AirConductance` 853 / 1000) the Lung capillary can take in at most about 15,000 per tick. **Agent A must raise the breathing drive (work, conductance or `AirO2Conc`) to cover 19,843 per tick with reserve**, and set neuron reflex gains.
- Each systemic organ's capillary-tissue exchange `CapRate` scales with its vessel-lining count; removing an organ's vessel lining stops both its flow share and its exchange.

## 7. Cell numbers per day

| Type | Births needed per day | Supplied by | Capacity per day |
|---|---:|---|---:|
| Red cell | 175 (2,100 / 12 d) | progenitor bursts | |
| Platelet | 317 (317 / 1 d) | progenitor bursts | |
| Phagocyte | 150 (150 / 1 d) | progenitor bursts | |
| (blood total) | 642 | 13 progenitors x 8 events x burst 8 | 832 |
| Progenitor | 6.5 (13 / 2 d) | blood stem divisions | 27 x 1 = 27 |
| Lymphocyte | 4.4 (133 / 30 d) | own division in Lymph | 133 x 2 = 266 |
| Gut lining | 60 (30 / 0.5 d) | own division | 30 x 4 = 120 |
| Skin | 14.3 (43 / 3 d) | own division | 43 x 1 = 43 |

Abstraction: a progenitor's differentiation event makes `Burst` (8) daughters of one blood type at once, out of its own gathered body (`Differentiate` with `Burst`); it stands for the amplifying divisions of a real progenitor. Which type it makes is chosen by its rules from signals (Epo for red cells, Damage for platelets, pathogen for phagocytes). Neurons, heart muscle, liver, fat, vessel lining, fibroblasts and stem cells do not die of age within the run.

## 8. What is placeholder

`PlaceholderBody` (fixture "placeholder", types 90-96, generic upkeep 10) is for the benchmark and the health run only. It is not this budget: it uses the adult placement with uniform small placeholder cells. Its survival is a throughput convenience, never evidence for the adult body.
