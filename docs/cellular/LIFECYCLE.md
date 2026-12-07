# Cellular Life: complete organism lifecycle

Goal: one founding cell to death (conception, embryo, foetus, birth, childhood, adult, old age), one continuous world, at most 3,000 cell agents, observable in Unity. Evolution research stays in `EVOLUTION.md`.

## Checklist

- [x] L0 Baseline review (headless experiments at f8dbd25, see below)
- [ ] L1 Continuous, sustainable embryo (in progress: continuous world done, sustainability not)
- [ ] L2 Foetal organ set (liver, kidney, fat, muscle, circulation)
- [ ] L3 Birth (scenario-controlled economic switch; readiness measured, never corrected)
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

Hypotheses (not yet tested): heart and neuron deaths come from empty circulation (no umbilical supply) and missing glia lactate; red-cell overproduction is Epo responding to hypoxia that red cells cannot relieve without flow.

## Decisions

- **LC1 Life graph.** `Graph.Life` holds adult and embryo compartments in one world (`LifeFixture`, fixture 4, cap 3000). Adult organs start empty of substances except water and mineral at embryo-fluid concentration. A germ-layer link to an organ is dormant until the organ holds a cell, and morphogen never crosses into organs (v1 without this diluted morphogen and reached only 128 cells). Embryo and adult fixtures are unchanged: hashes identical to f8dbd25 (adult S1 seeds 1 to 2, 3 days; embryo S0 seeds 1 and 3, 5 days).
- **LC2 Home-organ budding.** In the Life world a differentiating daughter is placed in its type's home compartment (`TypeBudget.Place`; the least-populated one per weight if several; all-blood types in marrow blood).
- **LC3 Juveniles (provisional).** In the Life world budded daughters start with 25 % of adult body AA and FA (`JuvenileBodyPermille`), upkeep scales with body AA, and the Nutrition death threshold is scaled by the same 25 %. Side effect: grown cells now starve only below 20 % body. Revisit with a growth-aware criterion.
- **LC4 Telemetry.** `cell-run life` streams series, population, pools, types, failure, milestones and differentiation CSVs plus a summary with commit, seed, scenario and ledger check. Exit code fails on any unbalanced day.

## L1 criteria (frozen 7 Dec 2026, before validation)

On seeds 1 to 3, Life fixture, S00, 30 days: ledgers balanced every day; at day 30 present and self-renewing: blood stem, red cell, gut lining, skin, alveolar, vessel lining; heart muscle and neurons alive at day 30; live cells below 3,000 at day 30 (the cap is not the growth control).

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

## Next (dependency order)

1. Umbilical connection: placenta/trophoblast to blood pools, so the heart pumps a supplied circuit.
2. Glia before neurons in ectoderm windows (neurons need glia lactate).
3. Red-cell runaway: Epo with no circulation fills the cap; re-check after 1.
4. Vessel lining and fibroblast loss in the Life world.
5. Life-world death criteria (current ones use initial counts and never fire).
6. ATP endowment at budding; growth-aware nutrition criterion (replaces LC3 scaling); maternal supply ramp.
