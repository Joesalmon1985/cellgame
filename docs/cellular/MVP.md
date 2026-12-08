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
- [x] G1 Ageing calibrated (LC21): six conception-to-death runs with no intervention and no challenges, deaths by organ failure at campaign ages 80-134; ageing raises vulnerability (an infection survived at 20 kills at 50)
- [x] Save/load includes wear and evolution state; replay equivalence test (GameTests)
- [x] Profiling, headless: about 1,500 ticks/s in gestation (2,600 cells) and 5,000-8,000 ticks/s after birth (1,400-1,500 cells). A whole campaign life (about 1 M ticks) takes 4-6 minutes. Viewer: see GAME_UI.md

### Phase 3 kernel side: god game
- [x] G2 commands, Divine ledger, miracle meter, ten powers, tests
- [x] G3 possession, tests
- [x] G4 challenge director, warnings, stages, alerts, scoring, end report, tests
- [x] GameSession save/load (power, possession, director, history)

### Phase 2: viewer (V6 in `VIEWER_V6.md` sections 1-6, Phase 7 in section 7)
- [x] Grounded walking and route-following along the vessel graph; teleports and floating removed (V6)
- [x] Division, differentiation, death and decay transitions from observer events (V6); placenta withers at birth (P7)
- [x] Specialist activity animations; organ faces and personalities driven by kernel state, including placenta, nursery and ageing (V6, P7)
- [x] Resource particle vocabulary, need symbols, miracle and possession effects (P7); slow playback down to x0.05 (20 s per tick) with transitions completing (V6)

### Phase 3 Unity: game (branch `cell/game-ui`, `GAME_UI.md`)
- [x] Main menu: Guardian, Guardian (adult crisis), Sandbox, Observer
- [x] HUD: age, stage, condition, miracle meter, challenges, alerts, playback
- [x] Miracle toolbar and targeting; possession panel
- [x] Auto-slow and pause at events; end-of-life report; new game (natural-death presentation built but not seen in a real run)

### Phase 4: release
- [x] Integrated on `cellular-life` (29eaef3); `viewer-check.ps1 -Build` passed (kernel 139/139, EditMode, Windows build, GAME CAPTURE PASS)
- [x] Built exe driven by its scripted play-through (`CellularLife.exe -cellgame-capture`, D3D12 window 1600x900): menu, help, gestation, adult crisis, pause, miracle preview and cast, possession and order, omen auto-pause, end of life; 10 screenshots in `out/viewer/game/`
- [ ] Hand play of the built exe through a real window (computer-use access was not granted during the run)
- [ ] Natural-death end screen seen in the viewer (natural deaths reached headless by the bot only)

## Balance notes

- **Campaign without intervention** (`cell-run game`, seeds 1-4, with the first challenge loads): deaths at ages 52-73, all by sepsis from a late infection. Every earlier challenge was survived (14-21 per life). The game is therefore lost without miracles, as intended.
- **Reactive bot** (`--bot`, Smite at 25k per cast): it could not stop a 130k infection, because pathogens regrew faster than the meter recharged. Smite on an organ now destroys half the load (at least 25k). Infection loads are now 50k, 90k and 130k.

- **Final balance (4a2eea3):** wear 300,000, recharge 5 a day, infection 50k/70k/100k, Smite halving.
  - **Reactive bot, seeds 1-8:** 6 of 8 reach the 80-year target and die naturally at 83-115 (sepsis, kidney or neurons in old age). The other two die of kidney failure in old age at 69 and 73. Miracles per life: 13-154; power spent: 130-1,540.
  - **No intervention, seeds 1-4:** none reaches 80. Deaths at 58-79: three by sepsis, one by kidney failure at 73. Each life survives 16-22 challenges first.
  - Ledgers were balanced on every day of every run. One lifetime takes 4-6 minutes headless.

## Progress log

- 8 Dec: merged LC21 ageing WIP (3aa110f); the wear rate is now a world parameter.
- 8 Dec: kernel game layer committed (5daab8d, 139/139 tests, adult and embryo control hashes identical).
- 8 Dec: two Unity agents started:
  - Opus, game UI: worktree `cellgame-game`, branch `cell/game-ui`.
  - Sonnet, visuals: worktree `cellgame-fx`, branch `cell/viewer-p7`.
- 8 Dec: balance pass (4a2eea3): water condition by same-hour daily comparison, injury excludes wear, Smite halves an infection, DeathKind distinguishes natural, old-age and premature deaths.
- 8 Dec: merged both agent branches (7bfc18c) and integrated FX hooks, `L2-birth` preset, readable action labels, itemised score and wear-free Wellbeing (29eaef3).
