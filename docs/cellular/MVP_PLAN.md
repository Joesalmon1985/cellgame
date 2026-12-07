# Cellular Life MVP: 12-hour plan for a master agent

> **Run amendment (owner, 7 Dec 2026, about 08:38):** the work moved to its own repository, `https://github.com/Joesalmon1985/cellgame.git`, cloned at `C:\Users\joesa\Documents\Cursor\RhytmDrama\cellgame`. The integration branch is `cellular-life`, cut from `main` (which holds only a README and `.gitignore`). Read section 4 with these substitutions: repository `logistics-rts-sim` → `cellgame`; `unity/cellular-life` → `cellular-life`; `unity/poc` (as base and guard base) → `main`; integration worktree `wt-cell` → the `cellgame` clone; agent worktrees are siblings `cellgame-k`, `cellgame-a`, … on branches `cell/<name>`. There is no prehistoric code in this repository, so the end-of-run prehistoric checks (`check-game-compile.ps1`, `God.sln`) do not apply; the guard still applies, with `README.md` and `.gitignore` also allowed. `CLAUDE.md` is a new file here. Never push `main` after its initial commit; never force-push.

Written 7 Dec 2026 from the owner's brief ("Cellular Life: Simulation of a Human Body") and sixteen design answers the owner gave the same day. This file is the authority for the run. Where it and the brief disagree, this file wins, because the owner chose to cut the brief down to something that fits in 12 hours and scales to 96,000 cells.

You are the master agent. You coordinate Opus sub-agents, merge and verify their work, and keep the run on schedule. You do not write the simulation yourself unless a sub-agent is blocked. Nobody is supervising you: do not ask the owner questions. Take the documented default, record the decision, and carry on.

## 1. What the owner wants at hour 12

One human body simulated as an economy of simple cells, headless, pure C#, deterministic.

1. **An adult body of 3,000 cells that stays alive for 30 simulated days** on regular meals, water and air, with every tracked substance conserved exactly.
2. **Proof that each organ matters:** remove it and the body fails in the documented way.
3. **Responses to challenges:** fasting and low oxygen (never cut), then bleeding with clotting, infection, dehydration and exertion.
4. **A small embryo:** one founding cell divides and differentiates into about 200 cells of several tissues on maternal supply. Conception to adult is not attempted.
5. **A benchmark of 1 to 32 independent bodies** (up to 96,000 cells).
6. **A static HTML report per run** that the owner can open: populations, substance levels, births and deaths with causes, challenge outcomes.

The research question behind it: can a working body come from simple cells that follow common genetic rules and see only local conditions?

**Cut order if the run falls behind** (owner's choice):
- Never cut: the balanced adult body, fasting, low oxygen, the removal tests, the benchmark.
- Then the embryo.
- Then the extra challenges in this priority: bleeding, infection, dehydration, exertion. Exertion is dropped first, bleeding last.
- Anything cut is reported with its exact blocker. Nothing is silently dropped or faked.

## 2. Why the model is cut down (lessons from the prehistoric simulation)

These come from the 5 Dec run on `unity/poc`. Each one is a rule for this run.

| What went wrong | Rule here |
|---|---|
| Villagers that had to plan multi-step chains never became competent in groups | Cells never plan. One shared rule table, local thresholds, one action per tick, no memory |
| The existing agent is heavy: 225 people took about a minute for a few days | New lean kernel with flat arrays. No prehistoric code is reused except ideas |
| Numbers tuned by experiment never balanced; the economy never beat foraging | Every rate comes from a designed steady-state budget that is tested before any run |
| Seven parallel agents collided on shared files and hash pins, and hit the usage limit twice | One agent first, then at most three, each owning separate files. No golden hash constants in tests |
| The full suite took 45 minutes | The cell suite must run in under 2 minutes |
| Catalogue breadth outran what agents could use | 19 working cell types, 12 substances. Missing ones are listed as outstanding |
| A sound fix was rejected because a proxy metric moved; passes sometimes depended on defects | Acceptance thresholds are written before implementation and then frozen. Every claimed function needs a removal test |
| Agents wrote into the wrong worktree with relative paths | Every sub-agent works only in its own worktree and uses absolute paths or `git -C` |
| Long runs of known failures wasted hours | 2-day runs while iterating; 30-day runs only at gates; at most three tuning attempts per defect |

## 3. Decisions already taken by the owner

| # | Decision |
|---|---|
| D1 | MVP is the adult body plus a small embryo |
| D2 | Space is a compartment graph. No coordinates, no lattice |
| D3 | Cell policy is a shared rule table (the "genome"). A cell type is the set of rules switched on |
| D4 | New lean kernel beside the prehistoric code. No prehistoric file is edited |
| D5 | About 18 working cell types (19 in section 5). The adult keeps the brief's family proportions |
| D6 | About 12 conserved substances |
| D7 | One tick is one simulated minute. Heartbeat and breathing are rates. Cell lifespans are compressed about tenfold |
| D8 | Six needs are live: energy, oxygen, nutrition, hydration, waste, integrity. The other six exist in the data model, are held in range and are reported as not live |
| D9 | Challenges: fasting, low oxygen, bleeding and clotting, infection, dehydration, exertion |
| D10 | One sub-agent first, then at most three in parallel |
| D11 | You may push `unity/cellular-life` to the private remote after each verified checkpoint. Never push or merge `unity/poc` or `main`. Never force-push |
| D12 | Output is a static, self-contained HTML report plus CSV. No server, no Unity |
| D13 | Cut order as in section 1 |
| D14 | Red blood cells are individual light agents with no rule evaluation |
| D15 | Numbers come from a designed budget with human-like organ shares, held in budget files only |
| D16 | Nerve cells run a breathing and heart-rate reflex. No cognition |

Not in scope: neural training, Unity or any view beyond the HTML report, a second human, behaviour, the prehistoric simulation's intelligence work, conception to adulthood.

## 4. Repository, layout and guard

- Repository: `C:\Users\joesa\Documents\Cursor\RhytmDrama\wt-lrs` is the worktree for `unity/poc` (head `40ac90d5`, pushed). Do not work in it and do not touch its three untracked root files.
- Create the branch and the integration worktree:
  `git -C C:\Users\joesa\Documents\Cursor\RhytmDrama\wt-lrs worktree add ..\wt-cell -b unity/cellular-life unity/poc`
- Sub-agent worktrees are siblings: `wt-cell-k`, `wt-cell-a`, `wt-cell-b`, `wt-cell-c`, and so on, each on its own branch `cell/<name>` cut from `unity/cellular-life`.
- Machine: Windows 11, 16 logical cores, .NET 10, PowerShell and Git Bash.

New files only, in these places:

| Path | Content |
|---|---|
| `DotNet/Cell.Sim/` | The simulation library. Pure C#, no UnityEngine, integers only, no wall clock, no unordered enumeration |
| `DotNet/Cell.Run/` | Console runner `cell-run`: `run`, `bench`, `report`, `ablate`, `budget` |
| `DotNet/Cell.Tests/` | NUnit tests |
| `DotNet/Cell.sln` | Its own solution. Do not add projects to `God.sln` |
| `docs/cellular/` | `MVP_PLAN.md` (a copy of this file), `DESIGN.md`, `BUDGET.md`, `INTERFACES.md`, `ACCEPTANCE.md`, `DECISIONS.md`, `CHECKLIST.md`, `RUN_LOG.md`, `RESULTS.md`, `NEXT_RUN_PROMPT.md` |
| `AgentScripts/cell-check.ps1` | Clean build, full cell suite with output to a file, the guard, one short health run. Under 3 minutes |
| `CLAUDE.md` | Add a short "Cellular Life branch" section. This is the only existing file that may change |

Decision already made: sources live under `DotNet/Cell.Sim`, not `Assets/`, so no Unity `.meta` files are needed. They move under `Assets/` when a view is built.

**The guard** (part of `cell-check.ps1`): `git diff --name-only unity/poc...HEAD` lists only paths in the table above. If it lists anything else, the check fails. Because no prehistoric file changes, the 45-minute prehistoric suite is not run. At the end, prove the prehistoric code is intact with the guard, `AgentScripts/check-game-compile.ps1` (0 errors) and `dotnet build DotNet/God.sln -c Release`.

Never commit `bin/`, `obj/`, `out/`, `Library/`, `Temp/`, `Builds/`, `Logs/`, `UserSettings/`, `LocalData/`, recordings, or anything derived from Sims 2. Run outputs go under `out/cell/`. Run `git status` before each commit.

## 5. The reduced model

This is the starting specification. The kernel agent refines it in `DESIGN.md` during phase 1 and records every change in `DECISIONS.md`. After gate G1 the interfaces and the acceptance thresholds are frozen.

### Time
- One tick is one simulated minute; a day is 1,440 ticks; the reference run is 30 days.
- Lifespans compressed about tenfold: red cell 12 days, platelet 1 day, phagocyte 1 day, gut lining 0.5 day, skin 3 days. Liver, fat, vessel lining, connective and stem cells outlive the run. Nerve and heart muscle cells never die of age.

### Space: a compartment graph
- Two blood trunks: Arterial and Venous.
- Twelve organs, each with a capillary blood pool and a tissue fluid pool: Lung, Brain, Heart, Gut, Liver, Kidney, Muscle, Fat, Skin, Marrow, Pancreas, Lymph.
- Blood goes Venous → Lung capillary → Arterial → the other eleven organ capillaries in parallel → Venous. There is no portal vein in the MVP; record that.
- Four outside interfaces: Air (Lung), Gut lumen (Gut), Urine (Kidney, a sink) and Body surface (Skin: water loss, injury, pathogen entry). The embryo uses its own small graph with a Maternal interface.
- Blood is never a global inventory. A cell reads and changes only its own inventory and its own compartment's pool. Fixed cells use the tissue pool; blood cells use the blood pool they are in.

### Substances (12, all conserved)
Oxygen, carbon dioxide, water, glucose, amino acids, fatty acids, glycogen (stored in cells), stored fat (in fat cells), urea, lactate, one lumped mineral, and ATP (inside cells only).
- Food arrives in the gut lumen already as glucose, amino acids, fatty acids, water and mineral. Digestive enzymes are not modelled; record that.
- Every recipe balances a matter unit assigned to each substance; a static test checks every recipe. ATP carries no matter; it has its own energy ledger whose sink is heat.
- A cell's own body is an inventory of structural amino acids and fatty acids. Division needs the cell to have gathered a second body's worth. Death returns the body to the local pool. So growth and death conserve matter.
- The only places matter enters or leaves are the four interfaces and the Maternal interface, each through a named ledger entry. A static test fails on any other source or sink.

### Signals (not conserved)
About six channels, each a per-pool level with decay, carried in blood where it is a hormone: Insulin (fed state), Epo (low oxygen in the kidney raises red cell production), Damage (attracts platelets and phagocytes, triggers repair and division), Crowding (cells in a tissue pool against its structural capacity: the local stand-in for contact inhibition), Neural drive (along fixed nerve connections), and Morphogen (embryo only).

There are no population quotas. A cell divides because its local Crowding signal is low and it has the materials. Nothing replenishes a missing cell.

### Needs
- Live: energy (the cell's ATP), oxygen, nutrition, hydration, waste, integrity. Each is computed from real quantities in the cell or its pool. A need held past its critical threshold raises damage; full damage is death, with the cause recorded.
- Not live: temperature, acidity, minerals, construction materials, attachment, regulatory signalling. Present in the data model, held in range, listed in `RESULTS.md` as not live.

### The twelve functions and what is passive
- Passive, done by the environment each tick: blood flow, carriage of red cells, exchange of oxygen, carbon dioxide and water between a cell and its pool and between capillary and tissue pools by gradient, signal decay, ageing.
- Active, chosen by the rule table: Absorb, Transport, Metabolise, Synthesise, Store, Move, Signal, Connect, Defend, Repair, Divide, Differentiate. Each has an ATP cost, inputs, outputs and a per-type quantum that sets throughput.
- Each rule-evaluating cell performs at most one active action per tick: the first rule in its type's ordered list whose condition holds and whose costs it can pay. Conditions read only the cell's own state and its pool.
- Red cells and platelets in transit evaluate no rules.

### Circulation, breathing and control
- Heart muscle cells contract each tick at an intrinsic resting rate, spending ATP. Cardiac output is their contraction times blood volume. If they lack ATP or oxygen, output falls.
- Output splits across organs by fixed vessel shares scaled by each organ's count of vessel-lining cells.
- A few skeletal muscle cells in the Lung compartment are the breathing muscle. Air exchange is their contraction times the count of alveolar cells times the oxygen fraction of the Air interface.
- A sensory neuron reads carbon dioxide and oxygen in arterial blood; brain neurons turn it into Neural drive; motor neurons deliver it to the heart and the breathing muscle, which raise or lower their rate. Without nerve cells both stay at the resting rate.

### Cell types: 19 working types, 3,000 cells

| Family | Type | Adult count | Lives in | Tested function | Expected result of removing it |
|---|---|---:|---|---|---|
| Blood | Red cell | 2,100 | blood pools | carries oxygen from lung to tissue | tissue oxygen fails; death in minutes |
| Blood | Platelet | 317 | blood pools | plugs a breach on a Damage signal | a bleed does not stop |
| Blood | Phagocyte | 150 | blood, migrates to tissue | clears pathogen load | infection spreads and kills |
| Blood | Lymphocyte | 133 | Lymph | multiplies on pathogen signal and speeds clearance | infection clears more slowly |
| Nerve | Neuron | 12 | Brain, nerve ends | breathing and heart-rate reflex | no response to exertion or low oxygen |
| Nerve | Glia | 7 | Brain | supplies fuel to neurons | neurons starve |
| Structure | Vessel lining | 55 | every organ | sets capillary exchange capacity | that organ's cells starve |
| Structure | Skin | 43 | Skin | barrier to water loss and pathogen entry | water loss and infection rise |
| Structure | Fibroblast | 40 | Skin, Muscle, others | repairs structure after damage | wounds do not close |
| Structure | Fat cell | 25 | Fat | stores and releases fat | fasting reserves fail early |
| Structure | Gut lining | 30 | Gut | absorbs food and water from the lumen | starvation and dehydration |
| Structure | Alveolar | 20 | Lung | gas exchange surface | death in minutes |
| Structure | Skeletal muscle | 13 | Muscle, Lung | work on demand; breathing | no exertion; breathing fails |
| Structure | Heart muscle | 2 | Heart | pumps blood | death in minutes |
| Processing | Liver cell | 8 | Liver | stores and releases glucose; makes urea | glucose collapses in fasting; waste builds up |
| Processing | Kidney tubule | 3 | Kidney | excretes urea, conserves or sheds water; emits Epo | urea poisoning within days |
| Processing | Beta cell | 2 | Pancreas | emits Insulin when glucose is high | glucose is not stored after meals |
| Maintenance | Blood stem cell | 27 | Marrow | self-renews and makes progenitors | blood cells run out as they age |
| Maintenance | Progenitor | 13 | Marrow | becomes red cell, platelet, phagocyte or lymphocyte by signal | as above, per line |

Counts by family match the brief: 2,700 blood and immune, 19 nervous, 228 structural, 13 processing, 40 maintenance. Functional capacity is set per type in the budget, never by count alone.

Embryo-only types: Blastomere (the founding cell and its early daughters), Trophoblast (the maternal interface), and Ectoderm, Mesoderm and Endoderm progenitors.

The thirty-odd types in the brief that are missing here go into `RESULTS.md` as outstanding. Do not add stubs that only eat and age.

### The budget (three ledgers)
`BUDGET.md` and the budget source files are written before any organ code. They must balance on paper at rest:
- **Matter:** per day, intake equals use plus excretion, per substance, per compartment.
- **Energy:** per type, ATP made equals ATP spent on upkeep and actions. Organ shares are human-like (brain and liver large, for example).
- **Cell numbers:** per type, births needed per day equal population divided by lifespan, and the marrow line's capacity covers it. Example: 2,100 red cells at 12 days is 175 a day from 13 progenitors, so a burst size per differentiation will be needed. Record it as an abstraction.

A test checks the three ledgers balance. Agents change numbers only in budget files. When an integrated run does not balance, compare designed against measured flows per compartment (`cell-run budget --compare`) before changing any number.

### Scenarios (data-driven, deterministic)
A scenario is a file of timed events: meal, water, air oxygen fraction, injury (compartment, cells killed, blood lost), pathogen (compartment, load), exertion (muscle demand, duration), maternal supply, cell removal (for the removal tests).

| Id | Scenario | Starting form |
|---|---|---|
| S00 | Embryo | maternal supply at the Maternal interface |
| S01 | Healthy life | three meals and water a day, normal air |
| S02 | Fasting | no food for 3 days, then refeeding |
| S03 | Dehydration | no water for 2 days, then normal |
| S04 | Low oxygen | air oxygen at 60% for 12 hours; and 0% as a control |
| S05 | Bleeding | lose 20% of blood from Skin |
| S06 | Infection | pathogen load in Skin or Lung |
| S07 | Exertion | muscle demand five times rest for 30 minutes |

### Organism death
Documented criteria, recorded with the cause and tick: all brain neurons dead, or all heart muscle cells dead, or living cells below a set share. The run continues to the end of the day and stops.

## 6. Acceptance (starting thresholds)

The kernel agent may refine these in `ACCEPTANCE.md` during phase 1, before organ code exists. After gate G1 a threshold changes only by a recorded decision that says why, and never to make a failing run pass.

**Always:**
- Conservation: zero residual in the matter ledger at every day end, in every test and run.
- Determinism: the same seed and scenario twice give equal state hashes at every day end. Tests compare two runs with each other; no test contains a hash constant.
- A body run alone and the same body run among 32 in parallel give equal hashes.
- No cell appears except by Divide or Differentiate, or in the labelled fixture builder at tick 0. A static test checks this.
- The adult fixture contains no test clamps (see section 8). A static test checks this.

**Adult body, S01, 30 days, three seeds:**
- The organism is alive.
- Every type's population at day 30 is within 15% of day 0. No neuron or heart muscle cell dies.
- Blood glucose, arterial oxygen, blood urea and body water are inside their designed normal bands on at least 95% of ticks after day 2.
- Deaths from an unmet need (not age) are at most 1% of the population per day.

**Removal tests:** each row of the cell-type table fails in the stated way, and the unmodified control does not.

**Challenges:**
- S02: glycogen is used before fat; fat stores fall; glucose stays above its critical band; refeeding restores glycogen within 2 days.
- S04: at 60% breathing and heart rate rise by at least 20% and no neuron dies; at 0% brain neurons die within 10 simulated minutes and death is recorded with its cause.
- S05: blood loss stops; red cell count recovers to within 10% inside 10 days.
- S06: load is cleared and the body survives; without phagocytes it does not.
- S03: urine water falls; the body survives and recovers.
- S07: rates rise, lactate rises and clears; without neurons muscle cells are damaged.

**Embryo (S00):**
- E1: the first four divisions conserve matter with no outside supply.
- E2: outer cells become Trophoblast by position and begin absorbing maternal supply.
- E3: three germ layers form from a Morphogen signal.
- E4: at least eight adult types arise by Differentiate, with no spawning.
- E5: growth to at least 200 cells on maternal supply; the control with supply cut stops growing and dies.

**Performance (measured, reported honestly, never traded for correctness):**
- One body, 30 days: target 20 seconds or less.
- 32 bodies in parallel, 30 days: target 120 seconds or less.
- Table for 1, 2, 4, 8, 16, 32 bodies: memory, ticks per second, simulated days per second, scaling efficiency.
- No allocation inside the tick loop at steady state.
- The benchmark is labelled as throughput on the adult fixture, separate from biological results.

## 7. Phases and schedule

Times are wall-clock from the start of the run. Start a sub-agent with the Agent tool, model `opus`, in the background, with a brief built from section 8.

| Phase | Time | Agents | Work | Gate |
|---|---|---|---|---|
| P0 | 0:00 to 0:20 | you | Branch, worktree, `docs/cellular/` skeleton from this file, `CLAUDE.md` section, first commit, start `RUN_LOG.md` | |
| P1 | 0:20 to 2:30 | K (one) | Kernel and single-cell life | G1 |
| P2 | 2:30 to 6:00 | A, B, C | The three loops, each proved in a partial fixture | each agent's gate |
| P3 | 6:00 to 7:45 | I (one) | Integrated adult body with no clamps | G2 |
| P4 | 7:45 to 10:30 | D, E, F | Challenges, embryo, benchmark and report | per agent |
| P5 | 10:30 to 12:00 | you | Final verification, results, hand-over, push | G3 |

### P1: kernel (agent K, alone)
Owns everything under `DotNet/Cell.*` and `docs/cellular/DESIGN.md`, `BUDGET.md`, `INTERFACES.md`, `ACCEPTANCE.md`.
- Flat-array cell state, compartments and pools, the three ledgers, the rule engine, the passive exchange step, a deterministic scheduler, the seeded random-number generator (its own copy of the algorithm; no reference to `God.Sim`), state hashing, the scenario loader, checkpoint save and load.
- A registry that discovers one file per cell type, one per compartment and one per scenario by numeric id, so that later agents add files and never edit a shared list.
- The complete budget for the adult body, balanced on paper, with its test.
- Single-cell life: one cell in a dish absorbs, metabolises, maintains itself, grows, divides, and dies when starved; two cells that share a pool compete.
- A first `cell-run bench` on 3,000 placeholder cells, to catch a slow design now.
- `cell-check.ps1`.

**Gate G1:** cell suite green in under 2 minutes; conservation and determinism tests pass; the budget test passes; single-cell life is shown; the first benchmark meets the one-body target with room to spare; `INTERFACES.md` and `ACCEPTANCE.md` are frozen. Merge, verify, push.

### P2: three loops in parallel
Each agent adds files for its own types, compartments and scenarios, and proves its loop in a partial fixture where the other loops are replaced by labelled clamps.

| Agent | Loop | Owns | Proves |
|---|---|---|---|
| A | Gas and circulation | blood trunks, Lung, Heart, Brain; red cell, alveolar, heart muscle, vessel lining, neuron, glia, breathing muscle; S04 | oxygen reaches tissue, carbon dioxide leaves; the reflex changes the rates; removing heart, alveolar or red cells kills |
| B | Fuel | Gut, Liver, Fat, Muscle, Pancreas; gut lining, liver cell, fat cell, skeletal muscle, beta cell; S01 meals, S02 | meals are absorbed and stored, fasting draws on glycogen then fat; removing liver or beta cells fails as stated |
| C | Water, waste and blood-cell line | Kidney, Skin, Marrow; kidney tubule, skin, blood stem cell, progenitor, lifespans and ageing; fibroblast repair | urea and water balance; red cells are replaced as they age at the budgeted rate; removing the kidney or the stem cells fails as stated |

Core budget numbers (per-type upkeep, the metabolic recipes) are frozen at G1. An agent that needs one changed says so in its report; you make the change and tell the others.

Merge order A, then B, then C, one at a time, verifying after each.

### P3: integration (agent I, alone)
Builds the adult fixture with all three loops and no clamps and makes it live.
- Works from the flow comparison, not from guesswork. At most three tuning attempts per defect, then the blocker is recorded.
- 2-day runs while iterating; a 30-day run on three seeds for the gate.

**Gate G2:** the adult-body acceptance in section 6 holds, with S02 and S04. If it does not hold by 7:45, give I up to one more hour and take that hour from the embryo. A body that lives 30 days with named gaps is better than no body: report the gaps.

### P4: three in parallel

| Agent | Work | Notes |
|---|---|---|
| D | Bleeding and clotting (platelet, S05), then infection (phagocyte, lymphocyte, S06) | in that order |
| E | The embryo (S00, E1 to E5) on its own graph | reuses the kernel and the same rule table |
| F | The 1-to-32 benchmark, parallel equivalence, allocation test, the HTML report, then dehydration (S03), then exertion (S07) | benchmark and report first |

Apply the cut order from section 1 if any of these is not green at its time box.

### P5: close (you)
- Merge what is green. Run `cell-check.ps1`.
- Run and keep: S01 for 30 days on three seeds, every scenario that exists, the removal table, the benchmark table, an HTML report for each.
- Prove the prehistoric code is intact (section 4).
- Write `RESULTS.md`: what works with its evidence, fixture results kept apart from autonomous ones, what was cut and its exact blocker, the outstanding cell types and needs, the abstractions and compressions, final state hashes for the record.
- Update `CHECKLIST.md`, `DECISIONS.md` and `NEXT_RUN_PROMPT.md`.
- Push `unity/cellular-life`. Stop at 12:00 even if something is unfinished, and say what.

## 8. How to brief a sub-agent

Every brief states:
1. The goal in two sentences and where it sits in this plan.
2. Its worktree (absolute path) and branch. It runs every command there and never writes anywhere else.
3. The files it owns and the files it must not edit (everything outside its list, above all the frozen interfaces, the acceptance file and the core budget).
4. What to read first: `docs/cellular/INTERFACES.md`, `ACCEPTANCE.md`, `BUDGET.md`, and the sections of `DESIGN.md` that concern it.
5. The tests it must add and the acceptance lines it must meet.
6. Its time box, and what to do at the end of it: commit unfinished work to a side branch `cell/<name>-wip`, leave its main branch clean and green, report the blocker.
7. Rules:
   - Never push. Commit at least every 40 minutes with `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`.
   - Clean build (`--no-incremental`) before measuring anything. Test output goes to a file in full.
   - Never weaken or delete a test, never change a threshold, never add a hash constant to a test.
   - No clamp, spawn or resource source outside the labelled test fixtures.
   - Integers, the seeded generator, ordered iteration only.
8. The report format: head commit; tests run with counts; acceptance lines met and not met; anything that depends on a clamp; numbers it wants changed in the core budget; what is not done and why.

**Clamps:** a clamp is a test-only boundary condition that holds a pool at a value (for example blood glucose) so one loop can be tested without the others. Clamps live only in test fixtures, carry the word `Clamp` in their names, and are never used in the adult fixture or the embryo.

## 9. Your own protocol

- **Merging:** one branch at a time, in the stated order. Fast-forward when you can; otherwise `--no-ff` with a message ending `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. After each merge run `AgentScripts/cell-check.ps1` and read the saved output, not a tail. Push only when it is green.
- **A report is not proof.** Check the diff stays inside the agent's files, and re-run the acceptance lines it claims.
- **`RUN_LOG.md`:** after every merge and every agent start, add one line: time, head, what is merged, what is running, the next step. If a usage limit stops the run, this file and the worktrees are how you resume: read it, inspect each worktree's head and status, and continue each agent from where it stopped.
- **Usage:** never more than three sub-agents at once. Do not start a sub-agent for something you can check with one command. Do not re-run 30-day runs without a change to test.
- **Decisions:** when something is unclear, take the simplest choice consistent with sections 3 and 5, record it in `DECISIONS.md` with one line of reasoning, and move on. Questions for the owner go into `RESULTS.md`, not into the chat.
- **Honesty:** report which tests and runs actually happened. Keep fixture evidence apart from autonomous evidence. Do not describe rule-table behaviour as learned or evolved. A function with no removal test is not claimed.
- **Safety:** never touch `unity/poc`, `main`, the `wt-lrs` worktree or other `wt-lrs-*` worktrees. Never force-push. Never delete a branch or worktree that holds uncommitted or unmerged work.

## 10. What done looks like

At 12:00 the owner can:
- open `docs/cellular/RESULTS.md` and see, in plain words, what lives, what fails when removed, which challenges pass, what was cut and why;
- open the HTML reports under `out/cell/` for the 30-day healthy run and each challenge;
- read the benchmark table for 1 to 32 bodies;
- run `AgentScripts/cell-check.ps1` and see it pass in under 3 minutes;
- start the next session from `docs/cellular/NEXT_RUN_PROMPT.md`.
