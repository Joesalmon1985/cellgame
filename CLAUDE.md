# Cell game: Cellular Life

Headless simulation of one human body as an economy of simple cells. Authority: `docs/cellular/MVP_PLAN.md` (read its run amendment first). The playable game's checklist is `docs/cellular/MVP.md`; lifecycle work is in `docs/cellular/LIFECYCLE.md`.

Rules that always apply:

- Work happens on `cellular-life` and agent branches `cell/<name>` cut from it, each in its own sibling worktree (`cellgame-k`, `cellgame-a`, …). Use absolute paths or `git -C`. Push `main` only when the owner asks for it; never force-push.
- Files live under `DotNet/Cell.Sim/`, `DotNet/Cell.Run/`, `DotNet/Cell.Tests/`, `DotNet/Cell.sln`, `DotNet/Cell.Sim.Unity/`, `Viewer/`, `docs/cellular/`, `AgentScripts/cell-check.ps1`, `AgentScripts/viewer-sync.ps1`, `AgentScripts/viewer-check.ps1`, plus this file, `README.md` and `.gitignore`. `cell-check.ps1` guards that.
- `Cell.Sim` is pure C#, no `UnityEngine`, deterministic: integers, its own seeded RNG, ordered iteration, no wall clock.
- Clamps exist only in test fixtures and carry `Clamp` in their names. No test contains a hash constant. Never weaken a test or change a frozen threshold without a recorded decision.
- Run outputs go to `out/cell/`. Never commit `bin/`, `obj/`, `out/` or anything derived from Sims 2. Run `git status` before each commit.
- Report which tests and runs actually happened, and say plainly what did not.

Viewer (Unity, `Viewer/`): plan, checklist and results in `docs/cellular/VIEWER.md`.

- Viewer work happens on `cellular-life` in this checkout (`RhytmDrama\cellgame`). Concurrent viewer agents each get their own `cell/<name>` branch and worktree, and no two agents edit the same files.
- Unity reads kernel state (`World`, `World.Obs`) and steps it through `Simulation.StepTick()` or `GameSession`. The only way it changes kernel state is the player's commands through `Cell.Sim.Game.GameSession.Submit` (miracles, possession orders), which are recorded, costed and booked to `Iface.Divine`. It never decides cell actions itself.
- The game build is `Viewer/Builds/Windows/CellularLife.exe` (made by `AgentScripts/viewer-check.ps1 -Build`); see `docs/cellular/GAME_UI.md`.
- After any change to `DotNet/Cell.Sim`, run `AgentScripts/viewer-sync.ps1` (builds `DotNet/Cell.Sim.Unity`, copies `Cell.Sim.dll` to `Viewer/Assets/Plugins/CellSim/`; the DLL is not committed).
