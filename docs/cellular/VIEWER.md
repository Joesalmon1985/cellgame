# Organic alien world viewer: plan, checklist and results

Owner brief, 7 Dec 2026: watch the cellular simulation in Unity as an entirely organic alien world of up to 3,000 small orc-like creatures. Nothing manufactured. The creatures are the real simulated cells. The Darwinian competition between lineages is the central spectacle. First session: V0, V1 and a simple evolutionary replay.

This is the only viewer document. Agents add results to the checklist and the Results section; they do not create other documents.

## 1. Decisions (coordinator, 7 Dec)

| # | Decision | Reason |
|---|---|---|
| W1 | **Live simulation, not recorded replay.** Unity runs the real `Cell.Sim` kernel and reads its state. | The kernel is C# 9, integer-only and builds for .NET Standard 2.1 with no changes (checked). Live gives true inspection, pause, step and speed with no recording format. |
| W2 | Unity gets the kernel as a DLL built from the same sources: `DotNet/Cell.Sim.Unity/` (netstandard2.1, includes `../Cell.Sim/**/*.cs`), copied to `Viewer/Assets/Plugins/CellSim/` by `AgentScripts/viewer-sync.ps1`. The DLL is not committed. | One source of truth; `DotNet/Cell.Sim` is not moved or polluted with `.meta` files. |
| W3 | Unity only reads. The kernel gets one optional observer (`World.Obs`, null by default) that the kernel writes and never reads. It is not hashed and not saved in checkpoints. | "Unity must not independently determine cellular actions." Hashes with and without the observer must be equal (test, no hash constants). |
| W4 | Experiment set-up (founder lineages, genes, mutation) moves from `Cell.Run/Evo.cs` and `Setup.cs` into `Cell.Sim` so `cell-run` and the viewer build identical worlds. | The viewer must show the same experiments the headless runs measured. |
| W5 | Unity project at `Viewer/`, editor 6000.3.28f1 (`C:\Users\joesa\UnityEditors\6000.3.28f1\Editor\Unity.exe`), built-in render pipeline, everything procedural in code: meshes, materials, landscape, UI. No imported art, no third-party assets, nothing from any existing game. | Proven on this machine; agents cannot paint, but they can generate. |
| W6 | One branch (`cellular-life`), one checkout (`RhytmDrama\cellgame`), one agent at a time. Each agent commits small steps; the coordinator verifies and pushes. | Owner: avoid multiple branches, conserve tokens. |
| W7 | Positions are cosmetic. The kernel has pools, not places: each cell is in a compartment's blood, tissue or exterior pool. The viewer lays the compartments out as a fixed, deterministic landscape and places each creature inside the region of its pool. | Brief section 2: "generate a deterministic visual landscape reflecting those relationships". |
| W8 | Six needs are live in the kernel and six are fixed. Panels show the six live values from state and list the other six as "not simulated". | No invented data. |
| W9 | First-session UI is IMGUI drawn in code with a dark organic skin. | Fastest route to working panels; revisit in V4. |

## 2. Architecture

```
DotNet/Cell.Sim            kernel (authoritative; unchanged behaviour)
  Core/Observe.cs          optional observer: uid, parent uid, children, last rule/function, events
  Scenarios/EvoSetup.cs    shared experiment presets (used by cell-run and the viewer)
DotNet/Cell.Sim.Unity      netstandard2.1 build of the same sources -> Cell.Sim.dll
Viewer/                    Unity project
  Assets/Plugins/CellSim/  synced DLL (ignored by git)
  Assets/CellView/         runtime: SimHost, WorldLayout, CreatureKit, CreatureRenderer, Landscape, Overlays, Ui
  Assets/CellView/Editor/  scene bootstrap, screenshots, build
  Assets/CellView/Tests/   EditMode tests
AgentScripts/viewer-sync.ps1    build the DLL and copy it into the Unity project
AgentScripts/viewer-check.ps1   sync, EditMode tests, batchmode screenshots to out/viewer/
```

Rules for all viewer code:

- The viewer never writes kernel state and never calls anything but `Simulation.StepTick()` (and set-up before tick 0). A static EditMode test greps the viewer sources for writes to `World` arrays.
- Every data-driven visual names the kernel field it reads, in a comment. Anything else is a cosmetic idle and is marked `// cosmetic`.
- Nothing manufactured in the look: no boxes, crates, flat-shaded UI props in the world, straight roads, or tools.
- Up to 3,000 creatures (kernel capacity may be higher): instanced drawing with a handful of shared procedural meshes and one or two shared materials; no GameObject per creature; no per-frame allocation in the draw loop.
- Never commit `Library/`, `Temp/`, `Logs/`, `UserSettings/`, `Builds/`, `out/`, `*.csproj`/`*.sln` outside `DotNet/`, or the synced DLL.

## 3. Milestones and agents (sequential)

### Agent A: kernel tap (no Unity)

- A1 `World.Obs` observer per W3: per cell `Uid` (birth counter), `ParentUid`, `Children`, `LastRule`, `LastFn`, `LastTick`, `SkippedSpec`; per tick an event list (birth, burst birth, death with cause, differentiation, mutation with clone id). Viewer drains events after each tick.
- A2 `EvoSetup` per W4 with named presets matching the commands in `EVOLUTION.md` (M0 reference, E01 neutral, E02/E03 free riders, crowd_sense probe, E06 mutation). `cell-run evo` and `cell-run run` call it.
- A3 `DotNet/Cell.Sim.Unity` project and `AgentScripts/viewer-sync.ps1`.
- A4 Tests: day-end hashes equal with and without the observer (M0 and one evo preset); observer parent/children counts agree with the ledger's births; `cell-run evo` CSV for two experiments, three seeds, byte-identical before and after the refactor (record the comparison in Results).
- A5 `cell-check.ps1` guard list gains `Viewer/`, `DotNet/Cell.Sim.Unity/`, `AgentScripts/viewer-*.ps1`; `.gitignore` gains the Unity folders under `Viewer/`; `CLAUDE.md` gains the viewer rules.

Done when `cell-check.ps1` passes and the netstandard2.1 DLL builds.

### Agent B: V0 foundation (Unity)

- B1 Create `Viewer/` (batchmode `-createProject`, built-in pipeline, test framework). Scene and all objects made in code.
- B2 `SimHost`: builds a world from an `EvoSetup` preset and seed, steps it with pause, single-step and speeds (1, 4, 15, 60, 240 ticks per second, and a time-boxed maximum), drains observer events.
- B3 `WorldLayout`: deterministic landscape of the adult graph: twelve organ regions placed roughly anatomically, two blood trunks as branching channels joining them, the four interfaces (air, gut lumen, urine, body surface) at the edges. Each region has a tissue floor and a capillary channel area. Sizes follow design cell counts.
- B4 `Landscape`: fleshy procedural terrain for the regions and channels (noise-displaced meshes, organic colours, no straight lines). Simple is fine; it must already read as tissue, not ground.
- B5 Population display: one instanced blob per living cell, coloured by type, placed in its pool's region, moving when its pool changes.
- B6 Observer camera: pan, zoom, rotate, whole-world overview.
- B7 `AgentScripts/viewer-check.ps1` and an editor method that runs N ticks and renders screenshots to `out/viewer/`; EditMode tests: layout is deterministic, creature count equals `World.Live`, viewer does not write kernel state, day-end hash in Unity equals the hash from `cell-run` for the same preset and seed (compared at run time, no constants).

Done when the screenshots show a living landscape with about 3,000 moving blobs and the tests pass.

### Agent C: V1 living creatures

- C1 `CreatureKit`: one original low-poly orc-like kit built in code: stocky torso, oversized head, tusks, ears, arms, legs, plus adaptations (back sacs, claws, tendrils, feeding appendages, flattened body, swollen belly, glow organs). An anatomy table gives every kernel cell type (19 adult, 5 embryo) proportions, parts, skin colour, gait and a thematic name. Function shows through anatomy, never equipment.
- C2 Instanced renderer with shader-driven life: breathing, pulsing, sway, gait bob, tendril wave. Level of detail: full kit near, body and head far.
- C3 State-driven anatomy: red cell sacs swell and glow blue with `Inv[O2]`; fat cell swells with `Inv[StoredFat]`; liver organ with `Inv[Glycogen]`; pallor and limp with `CDamage`; size with age; glow with ATP.
- C4 Action animation from the observer: absorb, secrete, metabolise, move, signal (bioluminescent flash), defend, repair, divide (budding, daughter emerges from mother), differentiate (morph), die and decompose (body sinks into the tissue, matching the kernel returning matter to the pool).
- C5 Selection and follow: click a creature, camera can follow it. Panel shows actual identity (uid), type, lineage and clone, parent uid, age and expected lifespan, current action (last rule and function), needs, full inventory, genes, children count, damage and last cause.
- C6 Terminology toggle: biological names or alien-world names for types, regions, substances and needs.

Done when a screenshot close-up shows distinguishable creature kinds and the selection panel shows real values that match the kernel in a test.

### Agent D: V3 slice, Darwinian spectacle

- D1 Experiment and seed selection in the UI from the `EvoSetup` presets; restart.
- D2 Overlays: type, lineage (hue per lineage, shade per clone), specialist gene, crowd_sense gene, age, children, reserves, worst need, damage.
- D3 Tissue selection panel: population, lineage composition, births and deaths, specialist done and skipped, substance flows from the ledger, local shortages.
- D4 Organism panel and timeline: survival, key blood levels, populations; events such as first mutant, clone founding, lineage fixation or loss, organ population below half, organism death and cause.
- D5 Landscape responds to the kernel only: region vitality from population against design count and from damage signal (lush and pulsing, or pale, still and barren); crowding shown by growth.
- D6 Windows build to `Builds/` (not committed), performance figures at 3,000 creatures, and the Results section.

Done when the gut free-rider run can be watched from one purple founder among green neighbours to its outcome.

### Later (not this session)

V2 resource particles and fluid flow in the channels; V4 full observer interface; V5 polish, lighting, bloom, more creature variety; embryo landscape with the placenta.

## 4. Checklist

- [x] A1 observer  - [x] A2 EvoSetup  - [x] A3 Unity DLL project and sync  - [x] A4 tests  - [x] A5 guard, ignore, CLAUDE.md
- [x] B1 project  - [x] B2 SimHost  - [x] B3 layout  - [x] B4 landscape  - [x] B5 population  - [x] B6 camera  - [x] B7 check script and tests
- [ ] C1 kit and anatomy table  - [ ] C2 renderer  - [ ] C3 state-driven anatomy  - [ ] C4 action animation  - [ ] C5 selection and panel  - [ ] C6 terminology
- [ ] D1 experiment selection  - [ ] D2 overlays  - [ ] D3 tissue panel  - [ ] D4 organism panel and timeline  - [ ] D5 landscape vitality  - [ ] D6 build and figures

## 5. Results

(Agents record here what was built, what was verified and how, and what was not done.)

### Agent A: kernel tap (7 Dec)

- A1 `Core/Observe.cs`: `Observer.Attach(world)` (any tick; uids for live cells in slot order), per-slot `Uid`, `ParentUid` (-1 for fixture cells and cells alive at attach), `Children`, `LastRule`, `LastFn`, `LastTick`, `SkippedSpec`; `Events` (`ObsEvent`: Kind, Tick, Slot, Uid, OtherSlot, OtherUid, Type, Pool, A, B) for Birth, BurstBirth, Death (A = cause, B = lineage), Differentiation (A = from, B = to; simple form and light-cell activation in `LightCell`), Mutation (A = new clone, B = parent clone; follows its Birth event). Reader calls `ClearEvents()`. Hooks: `AllocCell`, `Retire` (covers `Kill` and `KillOutside`), `Divide`, both forms of `Differentiate`, `LightCell`, `Inherit`, the rule loop (acted / skipped specialist); each one `if (Obs != null)` call. Not hashed, not checkpointed, no RNG.
- A2 `Scenarios/EvoSetup.cs`: `BuildWorld`, `Scenario`, `Make` (moved from `Cell.Run/Setup.cs`, which now delegates), `EvoSpec` + `ApplyEvo` (moved from `Evo.Cmd`), `Build(preset, seed)`, `Presets`, `Preset(name)`. Presets: M0-reference, E01-neutral, E02-spec500, E02-spec0, E03-neutral-single, E03-spec500-single, E03-spec0-single, E05-crowd500-single, E06-mut10, E06-high, E06-high-control.
- A3 `DotNet/Cell.Sim.Unity/Cell.Sim.Unity.csproj` (netstandard2.1, not in `Cell.sln`) and `AgentScripts/viewer-sync.ps1`; sync run: `Cell.Sim.dll` (152,576 bytes) + pdb copied to `Viewer/Assets/Plugins/CellSim/` (ignored).
- A4 `Cell.Tests/Viewer/ObserverTests.cs` (5 tests, pass): day-end hashes over 2 days equal without observer, attached at tick 0 and attached at tick 700, for M0-reference and E06-high; observed Birth / BurstBirth / Death / Differentiation events equal the ledger's sums, Mutation events equal mutant clones, every parent uid existed, Children counts match; presets build (E03-spec0-single gives exactly one specialist-0 gut cell). Test (c) skipped: no old set-up path remains.
- Before/after refactor (`out/cell/viewer-a4/`): `cell-run evo` E03-type run (`--gene specialist=0 --mutants 1`) and E06-type run (`--frac 0 --mut 300 --mutstep 300 --mutgenes specialist`), seeds 1-3, 2 days: `series.csv` and `clones.csv` byte-identical for both; summaries identical apart from wall time. `cell-run run --fixture adult --scenario 1 --days 2 --seed 1`: output identical (day hashes 3de855edbd31c7a0, 4d4e3d9089fee238). The after run includes the A1 hooks (observer not attached).
- A5 guard list, `.gitignore`, `CLAUDE.md` viewer section. `cell-check.ps1`: CELL CHECK PASSED (117 of 117 tests).
- Not done: no `cell-run` verb for presets (front ends call `EvoSetup.Build`); E06 preset arms assume `--frac 0` as in the E06 description, the exact historical command line is not recorded in EVOLUTION.md.

### Agent B: V0 foundation (7 Dec)

- B1 `Viewer/`: Unity 6000.3.28f1, built-in pipeline, legacy `Input` (activeInputHandler 0), test framework 1.6.0; asmdefs `CellView`, `CellView.Editor`, `CellView.Tests` (EditMode); scene `Assets/CellView/Scenes/Viewer.unity` = one object with `ViewerBehaviour`, everything else built in code. Shaders `CellView/Flesh`, `CellView/Blob` (+ `CellViewCommon.cginc`) in `Assets/CellView/Resources/`; they light themselves from `_CV_*` globals, not Unity lights.
- Classes (all plain except the behaviour): `SimHost` (preset + seed -> `EvoSetup.Build`, `Observer.Attach`, pause, single step, speeds 1/4/15/60/240/max, `MaxStepMs` time box, auto-pause at organism death, copies observer events into `FrameEvents` after every tick then `ClearEvents`); `WorldLayout` (deterministic XZ layout from `World.Comps` + type-budget design counts + seed 1: organ discs placed from an anatomy table and relaxed apart, body outline, skin as rim, arterial/venous trunks as branching channels with one branch per organ, capillary loop per organ, exterior pockets, gut lumen; baked height / fluid fields; pool -> place samplers); `Landscape` (terrain + fluid meshes); `CreaturePopulation` (per-slot visual arrays keyed on observer uid: `SlotUid, SlotType, SlotPool, Active, Pos, Goal, Branch, PathT, HomeA/B, Lateral, Phase, Travel, Grow`; births spawn at the mother; capped travel speed, snap when far behind); `CreatureRenderer` (one blob mesh + material, per-instance colour by type, batches of 1023, CommandBuffer `DrawMeshInstanced`, no per-frame allocation); `ObserverCamera`; `ViewerApp` (composition; `AdvanceTicks`, `Frame`, `UpdateVisuals`, `Render(camera)`); `ViewerBehaviour` (input, IMGUI bar).
- Keys: Space pause, N or . step, 1-6 speed, WASD/arrows or left/middle drag pan, wheel or Z/X zoom, Q/E or right drag rotate, R/F tilt, Home or O overview.
- Verified by `AgentScripts/viewer-check.ps1` (PASSED, 7 Dec, also once from a deleted `Library/`): sync; `cell-run run --fixture adult --scenario 1 --days 1 --seed 1` (the M0-reference world) writes `out/viewer/cellrun/days.csv`; 7 EditMode tests pass (layout deterministic and independent of world seed; every one of `World.NP` pools has a place, organs separate and inside the outline, both trunks branch to every organ; instances = population = `World.Live` with uids and pools matching at ticks 0, 60, 460; SimHost speeds / pause / step / time box; day-1 hash in Unity = cell-run's (3de855edbd31c7a0, read from the file); static scan finds no kernel writes or mutating kernel calls and only `SimHost.cs` calls `StepTick`; scan patterns self-test); capture run with graphics (edit mode, CommandBuffer on a hidden camera, `Camera.Render` into a RenderTexture, D3D12, instancing) writes `overview_t0000/0120/1440.png`, `mid_t1440.png` (heart/lung), `close_t1440.png` (gut) and `figures.txt`; play-mode smoke enters Play mode on the scene for 150 frames at 60 ticks/s.
- Figures (editor, this machine): kernel stepping flat out about 4,100 ticks/s with the observer; visual update (Animate + Fill) about 1.5 ms per frame at 3,169 creatures; day 1: live 3169, instances 3169 in 4 batches; 2718 in blood pools (464 in trunks), 451 in tissue, 0 in exterior pools; terrain 93k vertices, fluid 24k.
- Not done or uncertain: no frame rate measured in a real Play-mode window or a player build (no build in this part); interactive input and the IMGUI bar were exercised only by the batch smoke run (no human looked at Play mode); travel between areas is a straight capped-speed move (can cut across tissue at high speed before snapping); embryo graph not laid out (adult anatomy table; unknown compartments fall back to a ring); commits use the `Claude Opus 5.5` co-author line (the model actually used).

