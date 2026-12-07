# Cellular Life: decisions

Owner decisions D1 to D16 are in `MVP_PLAN.md` section 3. This file records the decisions taken during the run (master = M, agents by letter), one line of reasoning each. Thresholds and frozen interfaces change only by an entry here that says why.

| # | When | By | Decision | Why |
|---|---|---|---|---|
| R1 | P0 | M | Run started 7 Dec 2026 08:34 local; hard stop 20:34 | 12-hour budget from the plan |
| R2 | P0 | M | Work first started on `unity/cellular-life` in logistics-rts-sim (worktree `wt-cell`, commits af57a0cb, c6388cad; never pushed) | Plan section 4 as written |
| R3 | P0 | M | No portal vein; digestive enzymes not modelled (food arrives as glucose, amino acids, fatty acids, water, mineral) | Plan section 5, recorded as required |
| R4 | P0 | M | First push attempt (to logistics-rts-sim) was refused by the session's permission classifier; not retried by workaround | Safety rules forbid working around a denial |
| R5 | P0 | owner | Work moved to new repo `cellgame` (github.com/Joesalmon1985/cellgame); branch `cellular-life` from `main`; amendment note added at the top of `MVP_PLAN.md` | Owner instruction at about 08:38 |
| R6 | P0 | M | `cellgame` was empty, so `main` got one initial commit (README, `.gitignore`) to branch from; guard base is `main` | A branch from `main` needs a commit on `main` |
| R7 | P0 | M | Kernel agent K, started in logistics-rts-sim worktree `wt-cell-k`, is moved to `cellgame-k` (branch `cell/kernel`) and carries its files over | Keep all cell work in the new repo from P1 on |
| R8 | P0 | M | Pushing to `cellgame` works; `main` and `cellular-life` pushed at 65f3075. Checkpoints are pushed after verification (D11) | Owner named this remote |
| R9 | P0 | M | Earlier log times 08:47 and 08:55 were estimates, not clock readings; corrected to 08:36 and about 08:38 | Log must be accurate |
