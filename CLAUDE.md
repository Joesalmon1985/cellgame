# Cell game: Cellular Life

Headless simulation of one human body as an economy of simple cells. Authority: `docs/cellular/MVP_PLAN.md` (read its run amendment first); resume from `docs/cellular/RUN_LOG.md` and `NEXT_RUN_PROMPT.md`.

Rules that always apply:

- Work happens on `cellular-life` and agent branches `cell/<name>` cut from it, each in its own sibling worktree (`cellgame-k`, `cellgame-a`, …). Use absolute paths or `git -C`. `main` holds only the initial commit; never push it again, never force-push.
- Files live under `DotNet/Cell.Sim/`, `DotNet/Cell.Run/`, `DotNet/Cell.Tests/`, `DotNet/Cell.sln`, `docs/cellular/`, `AgentScripts/cell-check.ps1`, plus this file, `README.md` and `.gitignore`. `cell-check.ps1` guards that.
- `Cell.Sim` is pure C#, no `UnityEngine`, deterministic: integers, its own seeded RNG, ordered iteration, no wall clock.
- Clamps exist only in test fixtures and carry `Clamp` in their names. No test contains a hash constant. Never weaken a test or change a frozen threshold without a recorded decision.
- Run outputs go to `out/cell/`. Never commit `bin/`, `obj/`, `out/` or anything derived from Sims 2. Run `git status` before each commit.
- Report which tests and runs actually happened, and say plainly what did not.
