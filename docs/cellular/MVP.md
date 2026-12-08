# Cellular Life: playable MVP

This is the single checklist for the playable game, started 8 Dec 2026. Simulation detail lives in `LIFECYCLE.md`, the viewer in `VIEWER.md` and `VIEWER_V6.md`, and evolution in `EVOLUTION.md`.

The definition of done is brief §35: a Windows build in which the player starts from one founding creature and plays through development, birth, adulthood, challenges, miracles, possession and old age or early failure, then sees an end-of-life summary and can start again.

## Decisions

- **G1 Timescale (explicit).** The kernel is unchanged: one tick is one minute, and cell lifespans are compressed tenfold (MVP_PLAN). Ageing has one parameter, `World.WearOddsTicks`, the mean number of ticks between random wear steps (LC21).
  - **Campaign timescale:** one life-year is 10 simulated days (14,400 ticks), and the wear rate is set so that ageing failure falls in the eighties. Gestation is 40 simulated days, and the 80-year target is 800 days after birth, about 1.2 M ticks.
  - **Reference timescale:** one year is 365 days, and wear is 36.5 times slower. It is a headless option only.
  - Physiology is identical in both; only the ageing rate and the calendar label differ. Campaign years are gameplay years, not validated biological years.
- **G2 Command interface.** Player intervention reaches the kernel only through `Cell.Sim.Game.Command`, which holds target, action, parameters, tick, cost, validation and execution result.
  - Commands are applied at the start of a tick, before scenario events and `World.Step`.
  - Matter created or removed by a miracle passes through a new ledger interface, `Iface.Divine`. ATP added by Energise is booked as `Ledger.AtpDivine`. Ledgers stay balanced.
  - Commands are recorded in history; replaying the history from the same seed reproduces the run.
- **G3 Possession.** A possessed cell takes one ordered rule per tick, chosen from its own type's rule list.
  - The order skips the rule's trigger conditions (the cell's own decision) but must pass `Act`: ATP, stock, niche and space.
  - A rejected order costs nothing, and the cell acts autonomously in that tick. With no order, the cell acts autonomously.
- **G4 Challenge director.** The full challenge schedule is a pure function of seed and mode. It is built into the scenario at the start: food and water segments with gaps, air O2, pathogen, injury and removal, and exertion. Save files therefore store only the seed, the mode, the world checkpoint, god state and command history.

## Checklist

### Phase 1: simulation
- [x] One cell to functional organism, organs, birth, adulthood (LC1-LC20)
- [x] Adult challenges and injury recovery through the cell economy (LC20, S10-S15)
- [ ] G1 Ageing calibrated; at least one conception-to-ageing-death run with no intervention
- [ ] Save/load includes wear and evolution state; replay equivalence test
- [ ] Profiling numbers (ticks/s headless and in the viewer)

### Phase 3 kernel side: god game
- [ ] G2 commands, Divine ledger, miracle meter, ten powers, tests
- [ ] G3 possession, tests
- [ ] G4 challenge director, warnings, stages, alerts, scoring, end report, tests
- [ ] GameSession save/load (power, possession, director, history)

### Phase 2: viewer
- [ ] Grounded walking and route-following; no unexplained teleports
- [ ] Division, differentiation, death and decay transitions
- [ ] Specialist activity animations; organ personalities driven by state
- [ ] Resource particle vocabulary; slow playback (5-20 s per tick)

### Phase 3 Unity: game (branch `cell/game-ui`, `GAME_UI.md`)
- [x] Main menu: Guardian, Guardian (adult crisis), Sandbox, Observer
- [x] HUD: age, stage, condition, miracle meter, challenges, alerts, playback
- [x] Miracle toolbar and targeting; possession panel
- [x] Auto-slow and pause at events; end-of-life report; new game (natural-death presentation built but not seen in a real run)

### Phase 4: release
- [ ] Windows build tested as a built exe; screenshots
- [ ] Final report

## Progress log

- 8 Dec: merged LC21 ageing WIP (3aa110f); wear rate is now a world parameter; ageing sweeps running.
