# Cellular Life: interactive survival game (proof of concept)

The single gameplay development document for the owner's brief of 9 Dec 2026. It builds on the playable MVP (`MVP.md`, `GAME_UI.md`) and the viewer (`VIEWER.md`, `VIEWER_V6.md`). Agents tick the checklist and add short results here; no other new documents, except the machine-readable catalogue the laboratory writes.

**The game.** The player watches an entirely organic alien world of little orc-like creatures; the world is a developing human body. The creatures are autonomous. The player controls time, viewpoint and an occasional miracle. Loop: observe, meet a problem, choose a miracle or do nothing, watch the consequences, carry on through life. The complexity lives in the world, not the controls. It is a game, not another research project.

## 1. Owner decisions (9 Dec)

| # | Decision |
|---|---|
| O1 | The campaign uses only checkpoint decisions and seven buttons. The old free miracle toolbar and possession with orders stay reachable in Sandbox mode only. Scientific experiment presets and Observer mode stay. |
| O2 | During play the seven buttons are the only buttons. Age, stage, condition and the organ's message are text or the organ's face. Esc opens a small pause menu: save, load, new life, observer mode, quit. |
| O3 | A 15 to 30 minute session carries the player from one founding creature through birth and childhood to young adulthood with about 8 to 10 decisions. The life then continues to old age for anyone who keeps playing. Compressed campaign time is gameplay time, not validated biological time. |
| O4 | A checkpoint shows the problem (organ face and one short true message) and, per option, what the miracle does and its cost. No odds, no trial results, no good or bad labels. |
| O5 | One Opus agent at a time, in the `cellgame` checkout on `cellular-life`. No worktrees, no sub-agents of sub-agents. The coordinator verifies and pushes after each agent. |
| O6 | Agents verify with tests, the built exe's scripted capture and screenshots. Hand play through the real window happens once at the end, at a time the owner says the PC is free. |
| O7 | Cut order if usage runs short: the decision loop first (laboratory, detector, checkpoints, meter, seven buttons), then the world growing through its inhabitants' labour, then first-person view and names. |
| O8 | Death is final and the end screen shows. The end screen also offers "return to the last decision" so a playtester can try another choice. |

## 2. Coordinator decisions

| # | Decision |
|---|---|
| C1 | Everything goes through what exists: `GameSession`, `ChallengeDirector`, `Command`, `Iface.Divine`, checkpoints, `cell-run game`. No new cell types, substances, genes or organ systems. No new physiological behaviour in the detector. |
| C2 | A pending decision is kernel state in `GameSession` (deterministic, saved, replayable): pinch point id, affected region, message key, up to three miracle options plus Do Nothing, each with cost. In Guardian mode the session does not step while a decision is pending, so no speed can skip one. Observer mode never offers decisions. Bots answer through the same interface. |
| C3 | Miracles at a checkpoint need no aiming: each option carries its own target (the affected region or the organism). One decision per checkpoint. |
| C4 | Option order is shuffled by a generator separate from the world's, so the live organism's random numbers are never touched by presentation, detection or laboratory branches. Counterfactuals run on checkpoint copies only. |
| C5 | The detector uses thresholds from the laboratory catalogue: current values, rolling means, rate of change, persistence, estimated time to critical. It has persistence thresholds, cooldowns and recovery criteria, checks at developmental milestones as well as on an interval, ranks simultaneous problems, and includes cases that usually recover alone. |
| C6 | Creature names are a pure function of campaign seed and creature uid, in an original orc-like syllable style. Uids must therefore survive save and load (store the observer's uid arrays in the game save; they stay out of the world hash). |
| C7 | A wrong or needless miracle has real, accounted effects. Nothing scripts a recovery. |

## 3. Requirements by workstream (owner brief, condensed)

**B. Playable lifecycle.** Find which stages work today. Keep the continuous conception-to-adulthood run; never swap in an adult fixture. Using existing scenario parameters only, make a gameplay scenario with calm periods broken by meaningful, increasingly hard difficulties: maternal oxygen and nutrients, developmental shortages, birth readiness, childhood nutritional demand, hunger, malnutrition, dehydration, injury and blood loss, infection, existing ageing and mutation. The baseline organism must be able to survive; healthy reference scenarios stay separate from gameplay ones.

**C. Pinch point laboratory (headless).** Reuse runners, save/load and telemetry. About 6 to 12 pinch point types across development and adulthood. For each: a healthy control; the parameter varied over several levels by progressive search (not a big grid); a few matched seeds, more where needed; where deterioration starts; where failure occurs; warning indicators; time left to intervene; whether it recovers alone. Look at both too little and too much, and tell harmful excess from harmless accumulation; invent no harm the kernel lacks. Record commits, parameters, seeds, results. Output: a compact machine-readable catalogue with, per pinch point, healthy range, early warning range, critical range, failure condition, intervention window and chance of autonomous recovery.

**D. Real-time detection.** Per C5. Offer a decision when the live organism actually meets the conditions, before they are fatal where possible. No repeated nagging about the same unresolved problem. Measure false alarms, missed failures and advance warning.

**E. Evaluated miracles.** A small catalogue from existing mechanics or explicit accounted changes (candidates: create glucose, amino acids, fatty acids; supply oxygen, water; replenish ATP; restore reserves; repair damage; remove waste; emit existing signals; change heritable parameters; remove cells; support eligible reproduction or differentiation). Implement only what makes good, testable play; most of the ten existing powers probably serve. At laboratory pinch points save the endangered state and run matched counterfactuals (nothing, miracle A, B, C, magnitudes where useful) over a recovery period. Measure survival, functional recovery, resources, later cell deaths, whether the problem resolved or came back, continued unaided survival, side effects. Separate brief relief from lasting recovery. Classify each as beneficial, ineffective or harmful against doing nothing. Offline evaluation is enough; never claim a guarantee on an untested state.

**F. Decision checkpoints.** Up to three miracles plus Do Nothing: one to three potentially helpful, zero to two plausible but ineffective or harmful, never absurd. Varied order. Message from the affected organ, true to the detected condition (for example "The heart is becoming exhausted", "Food reserves are falling"). Draw attention to the region without seizing the camera. After the choice, apply it and resume at the previous speed. Consequences unfold over time; no instant verdict. Doing nothing is sometimes best.

**G. Miracle meter.** Maximum and start 100; typical cost 10 to 30, more for large ones; Do Nothing costs nothing. Recharge with simulated time at a configurable rate, never while paused, so fast-forwarding earns nothing without exposure. Invalid or unaffordable miracles cost nothing. Costs shown. Intervening every time must not be a winning strategy.

**H. Controls.** Seven buttons: top left Change View; top right Decrease Speed, Increase Speed; bottom Miracle 1, 2, 3 and a fourth that is normally Do Nothing, with the meter just above them. Miracle buttons large and clear; inactive or unobtrusive when nothing is pending. Change View cycles whole world and each developed region only, with smooth moves. Speed from about 5 to 20 real seconds per tick up to accelerated, with zero as pause; cosmetic life continues between ticks; high speeds aggregate events and stop for decisions. Click a creature: name and basic facts. Click it again: first-person view, observational only, following its movement and heading without shake, clipping or its own head in the way; Change View returns to the previous view; on its death show the death, then return to a sensible view. Basic mouse navigation stays.

**A. The world grows into existence.** At conception: a tiny lit patch of organic ground in darkness, one founding creature, no adult organs, silhouettes, paths or infrastructure. Terrain, membranes and connections appear only where populations and active connections really are, spreading outward from inhabited ground; established geography stays put. New creatures come from their real mother (splitting or budding) or, when she is off screen or the event cannot be shown, up out of the ground in inhabited territory. A newborn assigned to a distant compartment is born, turns, travels a proper organic route, arrives and starts work; a deliberate organic vanish-and-emerge only when no route can be shown. Differentiation transforms the same creature; death is collapse, decay or sinking. Organs go from nothing, to founders arriving, small growth, forming tissue, recognisable organ, mature expressive organ, and look built by their inhabitants' labour: fibroblasts weaving fibres, vessel cells laying living channels, heart cells gathering into a contracting knot, neurons branching, fat cells piling stores, lung cells making porous breathing surfaces. Drive these from real construction, repair, synthesis and connection events where they exist; otherwise cosmetic activity with gradual geometry, inventing no transactions. No organ simply scales up while its inhabitants stand idle. Movement stays grounded and follows the visible geography. Keep the organ faces and personalities. Nothing manufactured.

**I. Playtest and balance.** A short campaign on the continuous lifecycle showing: one founder, early reproduction, differentiation, growing terrain and organs, journeys, developmental problems, birth, childhood, adulthood, several challenges, consequences of decisions. Three strategies on matched seeds and schedules: no intervention; informed intervention that conserves power; frequent or poor intervention. Show that some problems resolve alone, some need help, some miracles miss the real problem, overuse drains power, good choices improve survival, and choices change later challenges. Tune existing parameters, detector settings, magnitudes, costs and recharge only. Say plainly what was tested by script or agent and what by a person.

## 4. Agents, in order (one at a time)

1. **K1 Laboratory.** Baseline of what works; the gameplay scenario (B); `cell-run lab` (C); the catalogue file; results here.
2. **K2 Decisions in the kernel.** Miracle set and counterfactual evaluation (E); detector with measured accuracy (D); pending-decision state, option choice and ordering, cooldowns (F, C2 to C5); meter rules (G); uids in saves (C6); retry point (O8); three bot strategies on matched seeds (I, headless); tests.
3. **U1 Controls.** Seven buttons, checkpoint presentation, meter, speeds including zero, Change View over developed regions, Esc menu, Sandbox keeps the old tools, retry on the end screen, attention cue (H, F, G, O1, O2, O8). Scripted capture of a campaign with decisions.
4. **U2 Growing world.** Workstream A on top of `Growth.cs`, with names shown on selection.
5. **U3 First person and finish.** First-person view, polish, performance, Windows build, capture stills and a short video.
6. **Coordinator.** Integration checks, hand play with the owner's time slot, final report, push.

Every agent: small commits; `AgentScripts/cell-check.ps1` after kernel changes, `viewer-sync.ps1` then `viewer-check.ps1` after viewer or kernel changes; no push; never weaken a test or frozen threshold; reference control hashes for the adult and the plain life world must not change.

## 5. Checklist

- [x] K1 baseline  - [x] K1 gameplay scenario  - [x] K1 laboratory runner  - [x] K1 catalogue (6 to 12 pinch points)
- [x] K3 balance pass (headless)  - [x] K4 follow-up decisions, best helper offered
- [x] K2 miracles evaluated  - [x] K2 detector and accuracy  - [x] K2 decisions and meter  - [x] K2 saves keep uids, retry point  - [x] K2 three strategies
- [x] U1 seven buttons  - [x] U1 checkpoints on screen  - [x] U1 Change View and speeds  - [x] U1 Esc menu, Sandbox, retry  - [x] U1 capture (run by U2 and U3, 9 Dec)
- [x] U2 lit patch at conception  - [x] U2 terrain follows populations  - [x] U2 births, journeys, emergence (emergence staged by U3)  - [x] U2 organs built by labour  - [x] U2 names
- [x] U3 first person  - [x] U3 performance (measured; top speed kernel-bound, section 7)  - [x] U3 build and captures
- [ ] Hand play (not done by an agent; the owner reviews by hand with `REVIEW_PLAN.md`)  - [x] Final report (section 8)  - [x] Pushed

## 6. Results

(Agents: what was built, what was run and seen, figures, what is not done. Keep it short.)

### K1 (9 Dec): baseline, gameplay schedule, laboratory, catalogue

**Baseline (measured at 16584e6).** `cell-run game --days 300` seeds 1 and 2 (Classic, no intervention) and seed 1 with `--no-challenges`, three processes at once: 300 days (age 26) in 106 s each, about 4,060 ticks/s overall; gestation (days 0-40) about 1,050 ticks/s, after birth about 5,500.

| Stage | Works today? |
|---|---|
| Conception, gestation | Yes: one founder, 182 cells on day 1, every organ type by day 4, 2,630 cells on day 21 |
| Birth (day 40) | Yes: cord cut, the existing "oxygen running low" warning fires at birth; neurons fall from 8-12 to 7-9 in a normal birth |
| Childhood | Yes, but short: adult cell numbers (1,450-1,600) by about age 1; childhood and adult physiology barely differ |
| Adulthood | Yes: steady to age 26 in all runs |
| Old age | Yes (MVP.md, not rerun): deaths 58-79 unaided, 69-104+ with the reactive bot |

Classic (G4) gives 4 challenges between conception and age 25 (first at age 3, all severity 1, none in the womb); all were survived unaided. Machinery: `ChallengeDirector` (8 kinds, omen a day ahead, pause), `GameSession.Watch` alerts (arterial O2 below 30k/15k, glucose below 5k/2k, fat below 10 %, pathogens above 20k, water below 97/94 % of the median, a 20 % population crash in a day, condition below 25, organ lost or back), condition score, `--bot`.

**Gameplay schedule** (`GameConfig.Schedule = ChallengeSchedule.Gameplay`, `cell-run game --schedule gameplay`; Classic stays the default). Days move by a seeded jitter of 1-2 days. Magnitudes from the catalogue below.

| When | Problem | Magnitude | Lab position | Unaided (seeds 1-6) |
|---|---|---|---|---|
| gestation day 11 | mother short of breath | maternal O2 950 ‰, 24 h | below onset (900) | resolves alone |
| gestation day 24 | mother underfed | maternal fuels 300 ‰, 8 days | below onset (112-150) | resolves alone |
| birth (day 40) | the first breaths | none added (see section 7) | natural ArtO2 dip | resolves alone |
| age 1.5 | famine | 2 days | harm from 1 day, death 8-14 | survived |
| age 4 | drought | 2 days | harmless (section 7) | survived |
| age 6.5 | infection | 50k | below onset (81k) | survived |
| age 9 | poor harvest | 500 ‰, 20 days | harm from 887, death 362 (30 d) | survived, fat drained |
| age 15 | famine | 4 days | harmful | 1 of 6 dies (brain) |
| age 18 | infection, then famine 2 days later | 90k; 3 days | harm 81-106k | survived |
| age 21 | thin air | 50 %, 24 h | harm 87-90, death 43 | survived, brain down to 2 neurons |
| age 23.5 | infection | 105k | at the death boundary (106-123k) | 4 of 5 die (sepsis); bot: 1 of 5 |
| from age 27 | G4 random challenges to old age | | | |

11 problems before age 25, 2 in the womb. Unaided (`--schedule gameplay`, seeds 1-6, to day 300): 5 of 6 die, at 15.3 (brain, famine) and 23.4-23.6 (sepsis); seed 4 lives on with 2 neurons. Reactive bot (`--bot`, same seeds): 4 of 6 alive at 26 (1-23 miracles, power 15-240), seed 3 dies of sepsis at 23.7, seed 6 at 15.3 (the bot never sees the brain). Healthy reference (`--no-challenges`): alive at 26, seeds 1-3. Adult S1 (seeds 1, 2), Life S08 and S09 (3 days) and a Classic game to day 44: day hashes and vitals identical to 16584e6.

**Laboratory** (`cell-run lab`; 963 s for the whole catalogue including growth, 478 runs, 14 threads). The healthy campaign is grown once per seed and checkpointed at days 10, 22, 39, 90 (age 5) and 240 (age 20) in `out/cell/lab/grow`; every experiment branches a copy (`PinchDef.Branch`, `GameSession.Branch`). Seeds 1-3; seeds 4-5 added where they disagree (blood loss). Catalogue: `docs/cellular/pinch_points.json` (commit 9b6da6f). Windows: point of no return minus first warning (instant insults: death minus warning, an upper bound). "Recovers" counts harmed survivors back in range at the run end.

| id | indicator (`PinchIndicators`) | healthy | warning | critical | harm from | death at | window | recovers |
|---|---|---|---|---|---|---|---|---|
| maternal_o2 | ArtO2 (fetal) | 20.1-24.2k | < 18.1k | 13.7k | 900 ‰ | 800 ‰, 3 d (brain, days later) | 9-11 h | 6/6 |
| maternal_fuel | ArtGlucose (fetal) | 13.1-14.2k | < 11.8k | 1.2k | 112-150 ‰ | 38 ‰, 14 d (heart) | 195-203 h | 6/6 |
| birth_air | ArtO2 | 21.8-73k | < 19.6k | 25.3k | 40-51 % | 40 %: brain in 22 min | none | 2/2 |
| hunger_child | FatFullPermille | 798-805 | < 719 | 58 | 1 day | 8-14 days | 165-284 h | 3/13 |
| hunger_adult | FatFullPermille | 803-809 | < 723 | 50 | 1 day | 9-14 days | 187-307 h | 3/12 |
| malnutrition_child | FatFullPermille | 798-808 | < 719 | 49 | 887 ‰ | 362 ‰, 30 d (kidney) | 654 h | 6/12 |
| infection_child | Pathogen | 0 | > 1k | 516k | 81-106k | 106-123k (sepsis) | 25-26 h | 7/7 |
| infection_adult | Pathogen | 0 | > 1k | 529k | 81-89k | 106-123k (sepsis) | 22-25 h | 7/7 |
| low_air_adult | ArtO2 | 66-72k | < 59.4k | 28.5k | 87-90 % | 43 %, 24 h (brain) | 3.5 h | 14/14 |
| blood_loss_adult | RedCells | 454-672 | < 409 | 19 | 925 ‰ | 962 ‰ in 1 of 5 seeds | ≤ 3.5 h | 4/4 |
| kidney_loss_adult | VenUrea | 0.9-7.3k | > 8.1k | - | 3 of 3 | 3 of 3, instantly (criterion) | none | - |
| dehydration_child/adult | BodyWater | 160-172 M | < 144 M | - | none | none to 40 days | - | - |
| exertion_adult | ArtGlucose | 6.9-33.6k | < 6.3k | - | none | none to 480 h | - | - |

First movers in fatal runs: ArtO2 within 10-50 ticks (maternal_o2, low air); glucose and glycogen at about 1,000 ticks into a famine, fat at 1,700; arterial amino acids first in malnutrition (720-1,060); pathogens at once. Excess (fixed levels): food at 2,000-3,000 ‰ of the diet for 10 days is harmless accumulation (arterial fatty acid ten times normal, no deaths); at 5,000 ‰ every seed dies (lungs or brain, 26-64 extra cell deaths). Water at 3,000-10,000 ‰, air O2 at 200-500 % and maternal fuels at 2,000-4,000 ‰ are harmless. Urea after losing 1-2 of 3 kidney tubules rises up to about seven times normal with no cell deaths: harmless accumulation. 36 endangered-state checkpoints (seeds 1-2, the fatal level, at the first warning and midway to the point of no return) are in `out/cell/lab/ckpt` (13 MB, not committed; listed per seed in the catalogue).

Tests: `PinchTests` (7: indicator determinism and no side effect, a branch leaves its checkpoint bytes alone, an unstressed branch continues the healthy campaign exactly, maternal segments at 1000 ‰ equal no stress, Classic unchanged, gameplay schedule shape, save keeps the schedule). `cell-check.ps1`: 146/146 plus guards, before each commit. Unity was not run (viewer-sync only).

### K2 (9 Dec): miracles, detector, decisions, meter, saves, strategies

**Miracles** (`MiracleBook`, 26 fixed miracles from the existing powers; magnitude `Command.Value` ×1-6 and sustained Oxygenate `Command.Hours` ≤ 48 are new, all booked to `Iface.Divine`). `cell-run lab --miracles` branches K1's endangered checkpoints (seeds 1-2, first warning and midway; birth_air also at the omen, levels 40 and 45 %) once with nothing and once per miracle, to the run end plus 5 days (gestation: birth plus 6 days), about 360 counterfactuals in about 10 min. Classes against doing nothing: **B** beneficial (better on at least half, worse on at most half as many), P partial (better on at least 2, more than worse), i ineffective, H harmful (none found). Cells: class, lives saved of checkpoints, wN = latest saving cast after the first warning (ticks; instant insults: the real window). Written into `pinch_points.json` (`miracles` per pinch point) and compiled into `PinchCatalogue` (a test keeps them equal).

| miracle | cost | m_o2 | m_fuel | birth | hung_c | maln_c | inf_c | hung_a | air_a | inf_a |
|---|---|---|---|---|---|---|---|---|---|---|
| (nothing) | 0 | 0/4 | 0/4 | 2/8 | 0/4 | 0/4 | 0/4 | 0/4 | 0/4 | 0/4 |
| brain_air_day | 30 | **B** 2/4 w480 | | | | | | | **B** 4/4 w130 | |
| blood_air(_strong), brain_air, breath_long | 20-60 | i 0-1/4 | i | i 2/8 | | | i | | i 0-1/4 | i |
| sugar_big | 30 | i | i | | **B** 4/4 w7760 | i | | **B** 4/4 w11050 | | |
| vigour_brain | 70-123 | i | | i | **B** 2/4 w8500 | | | **B** 2/4 w7260 | i | |
| sugar, fat_big, insulin, water, amino_big | 5-30 | | i | | i 0-1/4 | i | | i 0-1/4 | | |
| fat_huge | 60 | | | | i 1/4 | **B** 2/4 | | i | | |
| purge | 15 | | | | | | **B** 2/4 w90 | | | **B** 2/4 w40 |
| purge_big | 45 | | | | | | **B** 4/4 w1560 | | | **B** 4/4 w1350 |
| heal_skin | 15-32 | | | | | | **B** 2/4 w70 | | | i 0/4 |
| vigour_heart | 55-98 | | i | | | | **B** 2/4 w20 | | | **B** 2/4 w0 |
| breath_day / breath_day_strong | 30 / 60 | | | i 2/8 | | | | | **B** 4/4 w190 | |
| brain_air_2d | 50 | | | P 2/8 (keeps neurons) | | | | | | |
| breath, breath_2d, drive, epo, cleanse_kidney, heal_brain | 0-50 | i | | i 2/8 | | | i | | i | i |

**Detector** (`Cell.Sim.Game.Detector`, saved with the session, reads `PinchIndicators` only): watches womb air and food, air, reserves (fat, falling over a day), infection (blood and water exist, off by default); every 30 ticks and at birth and challenge start/warn/end ticks; rolling mean of 4, rate, persistence 2 checks (infection 1, less when vulnerable), arming (4 healthy checks first), recovery 4 checks past the warning plus 25 %, cooldown 3 days, 12 h between decisions unless urgent, time to critical, priority = ETA bucket × vulnerability (neurons ≤ 5 and ≤ 3 shift the warning 25 % toward healthy) + 3 after a neuron loss, one problem at a time. Omen checkpoint: the LowOxygen challenge's warn tick when it covers birth. Accuracy: superseded by K3 (below).

**Decisions and meter.** `GameConfig.Campaign(seed)`: Guardian, gameplay schedule, `Checkpoints`, meter 100 (start 100), recharge 0.3 per day only as ticks pass and none while a decision waits. Options: 1-3 beneficial or partial plus 0-2 ineffective from the catalogue, never one costing more than the meter's maximum or with no target, shuffled by a presentation generator salted from the seed (the world's RNG is never drawn), Do Nothing last at cost 0. Costs 5-60, Energise 55-123. Free commands are refused in the campaign; Sandbox and Observer are unchanged.

**Strategies** (`cell-run game --bots`; informed = the catalogue's best affordable helper unless the catalogue says the problem resolves alone, keeps 30 in reserve unless urgent; spendthrift = a random affordable miracle at every decision): K2's figures (seeds 1-6) are superseded by K3's table below.

Controls against 4bd5754 (old commit built from `git archive` into `out/`): adult S1 seeds 1-2 day hashes, Life S08 and S09 (3 days) all output files, a Classic game to day 44 vitals and alerts: identical. Tests: `DecisionTests` (12: decision raised with Do Nothing last, stepping blocked, unaffordable costs nothing and stays pending, free commands refused / Sandbox and Observer free, replay with decisions, detection and presentation leave the world hash and RNG alone, save/load with a pending decision, uids and the retry point, meter recharge, magnitude and sustained dose, names, campaign config, compiled catalogue equals the JSON); `cell-check.ps1` 158/158 plus guards.

#### Kernel API for the UI

- `GameSession.New(GameConfig.Campaign(seed))` starts a campaign with decisions (`Cfg.DecisionsOn`). Classic `GameConfig` is unchanged.
- `bool WaitingForDecision`; `Step`/`RunUntil` do nothing while it is true. `event Action<Decision> DecisionRaised`; also an alert with key `decisionN`, `Pause = true`.
- `Decision PendingDecision`: `Number, Tick, PinchId, Comp, Region, MessageKey, Message, Value, EtaTicks, Options, NothingIndex`. `DecisionOption`: `Name, Effect, Cost, Comp, MiracleId (null for Do Nothing), DoNothing`.
- `Preview OptionPreview(int i)`, `bool CanAfford(int i)`, `bool Decide(int i)` (false: nothing spent, still pending). `int DecisionsRaised`, `List<DecisionRecord> Decisions`.
- `byte[] LastDecisionSave`, `GameSession ReturnToLastDecision()` (the decision pending as it was). `Save()`/`Load()` now CGM3 (CGM1/2 load); observer uids and `NextUid` travel in the save and `Observer.Attach` takes them over.
- `CreatureNames.Of(ulong seed, long uid)`: a stable orc-like name.

### K3 (9 Dec): balance pass (headless)

**Changed** (existing parameters only; no physiology, cell types, substances or scripted recovery; miracle magnitudes, costs and the recharge rate unchanged at 0.3 a day):

| parameter | old | new | why |
|---|---|---|---|
| `GameplaySchedule.Level.MaternalO2` (24 h) | 900 ‰ | 840 ‰ | 900 was raised on 1 of 12 seeds; 840 on 12 of 12, harmful unaided |
| `GameplaySchedule.Level.MaternalFuel` (8 days) | 150 ‰ | 80 ‰ | fetal sugar never crossed the warning at 150; at 80 it does on every seed, and the fetus rides it out |
| `GameplaySchedule.Level.InfectionAdult` (age 23.5) | 105k | 90k | at 105k sepsis killed bodies with a whole brain too, whatever the player did |
| `DetectorSettings.CooldownTicks` | 3 days | 10 days (a campaign year) | no repeated womb-food, hunger or weak-lung alarms (one seed had 14 decisions) |

Bots (tooling, `Cell.Run/Bots.cs`): informed now casts for the womb's air; ranks helpers by the campaign counterfactuals (below), then the laboratory class, then cost; treats infections from 81k (the laboratory's harm onset, was 95k) as needing help; lets a child with more than 5 neurons ride out hunger; casts a miracle dearer than 60 only within 6 h of critical. New tools: `--whatif` (at every never-intervene decision the world is branched and each catalogue miracle cast, 5 days, womb branches to 2 days after birth), `--whatif-into` (writes the per-pinch summary into the catalogue as `campaign_whatif`; the compiled `PinchCatalogue` classes are unchanged), `--tweak`, `--detect`, `--magnitude` (tuning only).

**Three strategies** (K4 rerun replaces K3's table: `cell-run game --bots --seeds 1-12`, `Campaign`, to age 26, 547 s, build 934c260; out/cell/k4/bots26. K3 had Informed 11/12, Spendthrift 5/12, Never 2/12):

| strategy | alive at 26 | deaths (age, cause) | decisions before 25 | miracles | power spent |
|---|---|---|---|---|---|
| Never | 2/12 (17 %) | womb ×2 (day 33, birth: brain), 15.4 famine (brain), 23.4-23.8 sepsis ×7 | 10,8,10,10,2,10,10,10,1,11,10,10 | 0 | 0 |
| Informed | 10/12 (83 %) | 19.5 (seed 8: gut lining lost in the famine at 18.4, then kidneys), 23.5 (seed 9: sepsis, 40 power, Great Purge 45) | 10,10,11,10,10,10,10,12,10,10,10,10 | 3-4 | 105-135 |
| Spendthrift | 5/12 (42 %) | 2.4 ×2, 2.6 (oil or honey in a toddler's famine, gut lost; kidney or heart), 15.6, 16.3 (water at a famine, gut lost), 18.7, 23.4 | 5,10,5,5,9,10,11,7,9,11,10,10 | 4-10 | 105-175 |

Whole life (`--seeds 1-4 --days 1300`, out/cell/k4/oldage, 280 s): nobody reaches 130. Never dies at 15.4, 23.6, 23.8 and 47.1 (sepsis); Informed at 38.1 (sepsis), 42.3 (brain), 69.1 and 89.1 (sepsis; 19-22 decisions, 6-9 miracles, the age-80+ infections at 106k come every 10-11 years and the meter cannot pay Great Purge each time); Spendthrift at 2.4, 2.4, 2.6, 23.4.

**Womb.** Every seed gets two womb decisions: the mother's air (gestation day 10-12, all 12 seeds) and her food (day 23-28, 11 of 12; seed 9 dies first when unaided). Air: unaided, 2 of 12 lose the whole brain (death at day 33 and at birth); Clear Mind, a whole day (30) is the informed choice, and no informed or spendthrift life was lost in the womb. To birth the what-if is noisy: other oxygen miracles and even Great Honey also averted those two deaths, and neuron counts at birth go both ways; over the 8 days after the stress (run E) only Clear Mind, a whole day kept neurons on every seed it changed (4 kept, 0 lost). Food: fine with no help on 11 of 11, and no miracle changes that (every candidate ineffective): a "do nothing or waste power" decision.

**What the decisions are** (campaign what-if, 12 seeds, out/cell/game/k3-wi2): doing nothing is right for a child's hunger (20 of 20 fine), a child's infection (10 of 10), adult hunger (18 of 19) and the womb's food; one miracle is needed for the thin air at 21 (Clear Mind, a whole day kept the brain on 9 of 12; Breath of the Sky and its strong form, classed beneficial by the laboratory at 43 % air, keep the life but lose the same 5-6 neurons as nothing) and the age-23.5 infection (Great Purge saved 7 of the lives nothing lost, Purge 2, Mend the Skin 1); plausible miracles that miss or harm: Builder's Bread at hunger (5 lives lost), Rich Oil in a toddler's hunger (kidney or heart failure a year later in 4 spendthrift lives; beyond the 5-day window, so the catalogue still says ineffective).

**Choices change later trouble** (seen, not scripted): the same 90k infection at 18 and at 23.5. At 18 every body (6-8 neurons) survives it unaided; at 23.5 it kills 7 of the 10 unaided bodies that reach it, all left with 2 neurons by the thin air at 21. All informed lives that kept the brain at 21 survive 23.5, mostly with only Purge (about 40 power left, Great Purge costs 45) and seed 2 with nothing. Neurons lost in the womb make the age-15 famine fatal (seed 2, 6 neurons).

**Two example timelines** (informed; decision: problem, options offered, *choice*):
- Seed 1 (alive, 8 neurons, 4 miracles, 120 spent): gestation day 10 womb air (*Clear Mind, a whole day*, Clear Mind, nothing); day 25 womb food (Spark the Heart, *nothing*); 1.4 hunger (Great Honey, Store the Sugar, Rich Oil, *nothing*); 6.4 infection 47k (Spark the Heart, Breath of the Sky, Great Purge, *nothing*); 8.9 hunger (Spring, Great Honey, Rich Oil, *nothing*); 15.1 famine (Spark the Brain, Great Honey, Great Rich Oil, *nothing*); 17.8 infection 84k (*Great Purge*, Purge, nothing); 18.0 famine (Spark the Brain, Great Honey, *nothing*); 20.8 thin air (*Clear Mind, a whole day*, Breath of the Sky a whole day, strong, nothing); 23.3 infection 89k (*Purge*, Great Purge, Spark the Heart, nothing; 41 power).
- Seed 4 (alive, 2 neurons, 3 miracles): womb air *Clear Mind, a whole day*; womb food, hunger at 1.6 and 9.2, infection at 6.4, famine at 15.1: *nothing* each time; 18.0 infection 82k *Great Purge*; 18.2 famine *nothing*; 21.1 thin air offered only Strong Breath of the Sky and Call for Blood: *Strong Breath* (60) keeps the life, the brain falls to 2; 23.7 infection 84k with 12 power: no purge offered (Wash the Kidneys, Spark the Heart, Breath of the Sky), *nothing*: survived.

**Detector accuracy** (the 12 never-intervene runs): 102 alarms; 31 followed by harm within 5 days, 71 fine with no help (hunger 38 of 39, child infection 10 of 10, womb food 11 of 11, womb air 8 of 12); adult infection 16 of 18 and thin air 10 of 12 followed by harm. Deaths 10: 8 had a decision within the 5 days before; the 2 womb deaths come 3-4 weeks after their womb-air decision (outside the window, not unwarned). Neuron losses after birth 23, none without an alarm. Warning before harm: median 90 ticks (30-4,966); before death 46-1,423 ticks from the last decision.

Controls against 127f059 (built from `git archive` into `out/k3base`): adult S1 seeds 1-2 (3 days) day hashes, Life S08 and S09 (3 days) all output files (but the run time), a Classic game to day 44 vitals, alerts, history and report: identical. Tests: `DecisionTests.LastDecisionCommandAndPlaceNameForTheViewer` (new); no test changed. `cell-check.ps1` 159/159 plus guards.

**Kernel API added for the viewer** (additive, no save change): `GameSession.LastDecisionCommand` (the `Command` the last `Decide` submitted, the object that goes into `History`; null after Do Nothing and after Load); `Decision.Place` and `Decision.PlaceOf(comp)` ("the heart", "the gut lining", "the womb", ...).

### K4 (10 Dec): follow-up decisions and fair options (headless)

**The toddler's oil trap** (`cell-run fork`: a campaign played to a decision, branched, miracles cast at set hours, traced). Great Rich Oil in the age-1.5 famine: each gut lining creature does one thing a tick and its oil rules come before taking amino acids from its pool, while the famine leaves no protein in the gut. No lining creature divides; they live half a day, so the lining empties 10-13 h after the oil (28 to 0) and, with no gut stem cells, never returns. The body lives on its fat for 8-14 days, then sugar fails and the kidney tubules or heart die (2.4-2.6). Rich Oil (half the dose) is carried across in about 5 h and the lining renews, unless a famine has thinned it first.

**Changed.** (1) A gut lining watch (`Indicator.GutCells`; new pinch `gut_overload`, warn 14, healthy 25-37, mean of 2, urgent), raised only while fat lies in the gut (`Indicator.LumenFat` ≥ 20,000): a famine alone thins the lining to 8-16 and it renews with the next meal. Builder's Bread puts protein in the gut and the lining divides again. (2) A blood sugar watch after birth (`low_sugar`, ArtGlucose warn 4,500; healthy never below 5,211): Builder's Bread in the age-9 poor harvest empties the blood's sugar within 5-6 h, so the neurons die 7-16 h later; Great Honey or Honey rescues. (3) Low arterial air with normal outside air is `air_demand`, not `low_air` (see below). (4) Each catalogue entry names a `best_miracle` (JSON) / `Entry.Best`; `BuildDecision` swaps it in for the first helper drawn when the draw missed it (same draws, so presentations elsewhere are unchanged). Saves are CGM4 (CGM3 loads with the new watches off). Catalogue JSON and compiled entries checked equal by test.

**Follow-up decisions** (forks, out/cell/k4/fork): oil detected on 9 of 9 (5 child, 4 adult at 18), 6-10 h after the oil, 2-13 h before the lining is gone; doing nothing there: 0 of 9 alive; Builder's Bread: 7 of 9 (the two others died at the first meal after the famine, below). Protein trap detected 4 of 4 at 4-5 h, 0-1 h before critical; Great Honey 4 of 4, nothing 1 of 4. In the 36 bot lives: 7 gut, 6 sugar and 11 air-demand decisions.

**Age 15.4** (never seed 2, K3's informed seed 3): not thin air. At the first meal after the 4-day famine the body refills its sugar stores in a burst and arterial air falls 66k to 24k in about an hour; a brain of 6 neurons dies with it. The message was "The lungs cannot find enough air"; it is now "The creatures are using up the air faster than the lungs can bring it in." The decision comes too late (eta 0-1 h; no miracle saved more than 1 of 4). The real choice is the famine decision before it: Great Honey there, now always offered, keeps informed seed 3 alive.

Controls against 52170fa (built from `git archive`): adult S1 seeds 1-2 day hashes, Life scenarios 8 and 9 (3 days) all output files, Classic game to day 44 vitals, alerts, history and report but the run time: identical. Tests added: `TheBestHelperIsAlwaysOffered`, `GutWatchAndAirMapping`; `CompiledCatalogueMatchesTheJson` also checks `best_miracle`; no existing test changed. `cell-check.ps1` 161/161 plus guards; `viewer-sync.ps1` OK.

### U1 (9 Dec): campaign controls

**Built** (`Viewer/Assets/CellView/Campaign.cs`, `ViewerBehaviour.Campaign.cs`; small hooks in `ViewerBehaviour.Game.cs`, `ViewerBehaviour.cs`, `SimHost.cs`, `ViewerApp.cs`). Guardian starts `GameConfig.Campaign(seed)`. The campaign screen has seven buttons: Change View (top left); Slower, Faster (top right); Miracle 1, 2, 3 and Do Nothing (bottom), the meter (0-100) just above them. Text only: age, stage, condition, speed, "Time waits for your choice", the organ's message (above the meter and in a bubble beside its face), a selected creature's name and facts. Alerts go to the log only (`OnAlert = Off`): only decisions stop the clock, and `SimHost` steps nothing while one waits, at any speed, while animation runs on. A decision fills the four buttons (name, one-line effect, cost; "not enough power" and disabled when `CanAfford` is false; blank when fewer than three miracles); the organ glows, or glowing beads at the screen edge point to it; the camera does not move. Choosing calls `Decide`, plays the cast ring and burst on the target, and resumes at the step in force when the decision came. Speed ladder: paused, one tick every 20, 10, 5 s, then 2 s, x1, x4, x15, x60, x240, fastest (the old aggregation tiers apply). Change View: overview, then each region that `Growth.cs` has formed, that has residents and is not a trunk, in layout order; a 1.4 s eased glide that gives way to any mouse or key move. Esc menu: Resume, Save, Load, New life, Observer mode (the observer menu), Controls, Quit to menu. The end screen adds "Return to the last decision" when `LastDecisionSave` exists. Sandbox, Observer, the experiment presets and the Classic "adult crisis" start keep the old HUD, toolbar, aiming and possession.

**Controls.** Mouse: the seven buttons; left click a creature (name `CreatureNames.Of(seed, uid)`, type, age, what it does, needs, as text beside it); drag pans or rotates, wheel zooms. Optional keys: 1-4 answer, Space pause, - / = speed, Tab Change View, O overview, Ctrl+S save, Esc menu, WASD/QE/RF/ZX camera, U faces, L names.

**Hooks for U2/U3.** `ViewStack` (`Views`, `CurrentView`), `EnterView(ViewEntry.OfCreature(slot, uid))`, `ReturnToPreviousView()`, event `CreatureClickedAgain(slot, uid)` (second click on the selected creature; nothing else happens yet), `CampaignViews.Developed`, `CampaignControl.Answer`, `CampaignSpeed`.

**Checks run.** Unity could not start (section 7), so no EditMode run, capture or build happened in Unity. Done instead: all of `Assets/CellView` (with tests and editor scripts) compiled with `dotnet build` against Unity 6000.3.28f1's managed DLLs and the synced `Cell.Sim.dll` (C# 9): clean. `CampaignTests` and `GameHostTests` compiled for .NET with NUnit 3.14 and run outside Unity: 14 of 14 pass (7 campaign, 7 host). Not runnable there, so not run: `ChangeView_ListsOnlyDevelopedRegions_AndGrowsOverTime` and the two host tests that need a `ViewerApp` or `persistentDataPath`. The `ViewerTests` kernel-write scan replicated in Python over `Assets/CellView`: no writes, only `SimHost.cs` steps. Capture probe (`cell-run game --strategy never --days 70`): campaign seed 5 raises maternal_o2 at gestation day 12 and hunger_child at age 1.6; seeds 1 and 3 only hunger at 1.4-1.5.

**Capture (written, not run).** `-cellgame-capture` now starts with campaign seed 5: `c01_conception`, `c02_speed_slowest`, `c03_decision_pending`, `c03n_decision_narrow` (1100x800), `c04_after_choice` (first affordable miracle), `c05_view_<region>`, `c06_view_<region>`, `c07_creature_selected`, `c08_speed_fast`, `c09_decision2_pending`, `c10_after_nothing`, `c11_esc_menu`, `c12_end_retry`, `c13_retry_pending`; then the old stills. The end comes from a staged lethal branch (thin air 15 % for 3 days through `GameSession.Branch`, the laboratory's API), answered with Do Nothing. No stills were seen and no performance figures measured.

### U2 (9 Dec): growing world (summary of GAME_UI.md "World growth")

During gestation the world exists only where creatures are and have been: a territory field (ground and vessel) raised by shown creatures, walkers' trails, blood riders' channels, organ stages 0-5 from residents and age (never falling in the womb), cosmetic labour by idle residents, daughters budding from shown mothers or walking curved journeys to their pools, and creature names on selection. Off after birth and in adult worlds. EditMode 68/68, build, game capture pass (584 s); fastest step 278-283 ticks/s at about 19 fps.

### U3 (9 Dec): first person and finish

**Built.** A second click on the selected creature enters its eyes (`FirstPerson.cs`; GAME_UI.md "First person"): smoothed eye camera, own body and nearby bodies hidden, level horizon, 64° view, drag to look round with spring-back, name and "what it is doing" as text, Change View back to the exact previous view, and on death a 2.6 s sink, tilt and fade then the glide back; it follows the uid. Decisions work as before inside it. Leftovers: the retry no longer replays the stage card and shows the restored power; blank miracle slots are a faint note, not buttons; channel edges smoothed; the campaign overview keeps clear of the top text and bottom buttons; ground emergence staged in a test and in the capture.

**Checks run** (by hand, not the full `viewer-check.ps1`, per the coordinator; kernel DLL as synced before K4): EditMode 75 tests: 74 pass in the full run, the one failure `V6Tests.SingleStep_WaitsForTheStepsTransitions` (6.7 s against 6.0) passed 6/6 when V6Tests was rerun alone; it had passed in the run before. `ViewerBuild.BuildBatch`: OK. Windowed `-cellgame-capture`: `GAME CAPTURE PASS` in 614 s (into `out/viewer/u3/game`; new stills `f01`-`f07`, `e3`, `e4`; 40 s video `play.mp4`).

**Performance** (built player, day 11-12, about 2,620 creatures): x15 and x60 at 60 fps (vsync), visual update 8.3-8.5 ms; fastest step 213-218 ticks/s at 18 fps, against 176-213 in U3's earlier runs and 278-283 in U2's (the machine was shared with K4's cell-run jobs). The kernel alone steps 2.9-3.2 ms a tick in the editor's Mono (310-340 ticks/s with no drawing), so the top speed is kernel-bound.

## 7. Limitations and open questions

(Agents and coordinator.)

K1:
- **Neurons decide most lives.** 8-12 neurons form, 7-9 survive a normal birth, none are replaced. Most deaths in the laboratory and the schedule are "all neurons dead", and every earlier loss lowers later thresholds: the catalogue's levels are from healthy checkpoints, so in play the same stress is worse after earlier harm (a 2-day famine at age 1.5 empties a brain of 5 neurons; thin air at birth was removed from the schedule for that reason). The detector should weigh `Neurons` as vulnerability.
- **Not harmful in the kernel at these time scales:** no drinking water (up to 40 days: metabolic water holds body water within 10 %), muscle exertion (480 h), blood loss short of 925 ‰ (it regrows), maternal fuel above about 100 ‰. Kidney loss kills only when all 3 tubules go, at once, by the organ criterion; urea is not toxic. Dehydration stays in the schedule as a problem that resolves alone.
- **Birth readiness** has no parameter other than air O2 at birth, and that kills within 22 minutes below about 40 % with no warning: only an anticipatory choice (at the omen) can help. Premature birth would move `World.Birth` earlier, but the game calendar fixes birth at day 40, so it was not tried.
- **Childhood nutritional demand** is not distinct: the body reaches adult cell numbers by about age 1 (compressed G1 time), and child and adult hunger thresholds match.
- **Points of no return** exist only for lasting stresses (ending the stress early). For instant insults (infection, blood loss) the window is death minus warning, an upper bound; K2's miracle counterfactuals on the saved checkpoints will give the real one.
- **The schedule is not the default.** `GameConfig.Schedule` stays Classic so that the viewer (not run by K1) is unchanged; K2 or U1 should switch the campaign to Gameplay. Saves are now CGM2 (CGM1 still loads as Classic).
- Recovery is judged at the run end (4-30 days after the stress); fat stores refill more slowly than that, so hunger shows "low" recovery although every survivor was refilling.

K2:
- **Malnutrition is detected as hunger**: both show as falling fat; the blood cannot tell them apart in time, so a malnutrition decision offers hunger miracles. Blood-loss and water watches exist but are off (K1: not harmful at these time scales).
- **No miracle saves birth_air** (40 %) **or maternal_fuel** (38 ‰): only brain_air_2d keeps neurons. The schedule's womb magnitudes became 900 ‰ (air) and 150 ‰ (food), the K1 onset, because 950/300 never crossed the warning; maternal food still is never detected (fetal glucose stays above the warning) and maternal air only on seeds 3 and 5.
- **Informed beats both on survival, but only 3 of 6**: the age-23.5 infection at the death boundary decides most lives, and the meter (0.3 a day) cannot pay purge_big (45) after an age-21 thin-air decision for every seed. Hunger alarms are almost all "resolves alone" (22 of 23): the cost of reserves, not lives.
- Energise (vigour_*) costs 55-123 from its population-based price, so it is often unaffordable.
- Classification rests on 4 checkpoints (8 for birth) per pinch point; 2 of 4 counts as beneficial.
- The viewer is not switched: U1 must create `GameConfig.Campaign(seed)` for a Guardian campaign and add the decision panel; Unity was not run.

K3:
- **Never-intervene deaths are still mostly one infection** (7 of 10 at 23.4-23.8), though they now follow the brain lost at 21 rather than the infection's size alone, and the womb and the age-15 famine add three more; spread over causes is thinner than the target.
- **Spendthrift dies mostly of its own early miracles** (oil in a toddler's hunger), not of running dry before a late problem; it is clearly worse than informed (5/12 against 11/12) but for a different reason than the brief imagined. Its survivors are dry at 21 and all lose the brain there.
- **Informed is above the target** (11/12, not about 75 %): it knows the campaign counterfactuals (pinch-level, gathered on the same 12 seeds; no held-out seeds were run). A player without that knowledge meets the thin air at 21 with three plausible air miracles of which only one keeps the brain.
- **Offers are random**: the best miracle is sometimes not among the three (seed 4 at 21 and 23.7); the brief says so, but it decides some lives.
- **Womb air is at a knife edge**: 840 ‰ for a day; 825 killed 2 of 12 and 850 harmed only 2 of 12. Any oxygen-ish miracle (and Great Honey) averted the two womb deaths in the what-if; only Clear Mind, a whole day kept neurons in the 8 days after. The laboratory's classes for maternal_o2 still come from 800 ‰ for 3 days.
- Decisions before 25: 10 on most seeds, 11-12 on two (a weak-lunged seed has extra thin-air alarms after the cooldown), fewer where the life ends early.
- Low-air classes in the catalogue (breath_day beneficial) are right for survival at 43 % air but miss the neurons at the campaign's 50 %; the campaign_whatif section records that, the classes were left as the laboratory measured them.
- Not done: no `lab --miracles` rerun (no miracle magnitude changed); old age (past 26) not run.

U1:
- **Unity would not start on 9 Dec**: "No valid Unity Editor license found" (exit 198), both from Git Bash and PowerShell. The offline entitlement file `%LOCALAPPDATA%\Unity\licenses\UnityEntitlementLicense.xml` was last updated 9 Nov and lapsed 9 Dec 10:07 UTC; the licensing server returns no entitlements. The owner must sign in to Unity Hub (or renew the licence) before anyone runs `viewer-check.ps1`. Until then nothing of U1 has been seen on screen: layout at 1600x900 and in narrow windows, the glow, the bubble, the glide and the capture are unverified, and the `.meta` files of the three new scripts do not exist yet (Unity makes them on the next import; commit them then).
- The Classic "Guardian: adult crisis" start (no decisions) keeps the old HUD and free toolbar, so the old capture stills 03-09 remain. Under a strict O1 it should go or become a campaign save: coordinator's call.
- "Observer mode" in the Esc menu opens the observer menu (watch a new life, or the experiments); the kernel cannot turn a running campaign into an observer session.
- At the slowest steps a chosen miracle acts at the next tick, up to 20 s later; its ring pulses on the target until then.
- Kernel API requests (worked around in the viewer): `Decide` could return the submitted `Command` (the viewer resolves the burst from `History`); a player-facing region name in `Decision` (the viewer maps `Region` through `Terms`).
- No existing test asserted old HUD content, so none was moved to Sandbox.

U3:
- **Inside a vessel the first-person view is poor**: a blood rider's eye sits in the channel, so the channel walls and floor fill most of the screen (`f03_fp_vessel`). Hiding nearby bodies helped with crowds, not with walls. A rider's eye should probably float higher or the channel be drawn from inside.
- **Top speed not raised**: it is kernel-bound in Mono (about two thirds of the no-drawing rate). IL2CPP (module not installed; owner's call) or a faster kernel is the way; no viewer change made a measurable difference.
- GPU time was not measured; x15/x60 are vsync-bound at 60 fps.
- A death seen from inside at birth shares the screen with the "Independence" title card (`f06`).
- Natural emergence is still never seen (every mother shown); only the staged one is.
- `V6Tests.SingleStep_WaitsForTheStepsTransitions` failed once in a full EditMode run and passed alone: timing-sensitive under load.
- Not done: the full `viewer-check.ps1` (left to the coordinator with K4's kernel), no hand play.

K4:
- **Not every gut loss is raised.** Rich Oil or water cast when a famine has already thinned the lining ends it within the hour (spendthrift seeds 1, 10): the alarm comes at 0, too late. A long famine alone ended informed seed 8's lining at 18.4 with an empty gut: Builder's Bread at 8-10 creatures would have saved it, but the same values recover in shorter famines (an empty-gut floor at 9 was tried: 4 false alarms, no life gained), so it is not raised. A famine harms the lining; the hunger entry still calls the famine itself fine with no help.
- **Informed is one life lower than K3's** (10/12 against 11/12): seed 8 above, and seed 9 meets the 23.5 infection with 40 power when Great Purge costs 45. The best-helper guarantee saved K3's 15.4 death.
- **Refeeding after a long famine** (air_demand) kills brains of 6 or fewer with no useful warning (eta 0-1 h).
- Follow-up classes rest on 4-9 forks per entry, all on the seeds they were tuned on.
- Not run: `viewer-check.ps1` (Unity licence), the 5-day `--whatif` campaign rerun with the new entries (the 12-day `campaign_whatif` predates them).

## 8. Final report (coordinator, 10 Dec)

- **Branch and commit:** `cellular-life`; the build is of 41dcb99 (the commit after it adds only this report and `REVIEW_PLAN.md`).
- **Build:** `Viewer/Builds/Windows/CellularLife.exe` (not committed). Double-click it; choose Guardian. Rebuild with `AgentScripts/viewer-check.ps1 -Build` (Unity must be licensed: the owner signs in and leaves Unity open).
- **Checks run by the coordinator on the final code (10 Dec):** `cell-check.ps1` passed (161 kernel tests plus guards). `viewer-check.ps1 -Build` passed: 76 of 76 Unity EditMode tests, the captures, the Windows build, PLAYER SHOT PASS and GAME CAPTURE PASS (a scripted campaign in the real player window through two decisions, Change View, first person, the Esc menu, a death and "Return to the last decision").
- **Pinch points and thresholds:** `pinch_points.json` (18 from the laboratory, plus `gut_overload`, `low_sugar` and `air_demand` from K4); summary tables in the K1 and K4 blocks above.
- **Miracles and outcomes:** K2 and K4 blocks. Helpful: Great Honey (famine), Great Purge and Purge (infection), brain air (thin air, womb air), Builder's Bread (gut overload). No miracle helps a maternal food shortage or thin air at birth. Harmful in context: oil in a famine (the gut lining stops dividing), protein in a lean year (blood sugar falls).
- **Detector:** K3 block: over 12 unaided lives 102 alarms, 71 cleared alone, every neuron loss preceded by an alarm; median warning before harm 90 ticks. Follow-ups (K4): oil overload detected 9 of 9, rescue 7 of 9; protein trap detected 4 of 4, rescue 4 of 4.
- **Strategies (bots, 12 matched seeds, to age 26):** never intervene 2 alive, informed 10, always intervene 5. Whole lives (4 seeds): nobody reaches old age; informed dies at 38 to 89.
- **Playtesting:** agent-driven and scripted only. No person has played this build; enjoyment is unjudged. The owner's hand review follows `REVIEW_PLAN.md`.
- **Captures:** `out/viewer/game/` (stills `c01`-`c13` campaign, `g01`-`g12` growth series, `j1`-`j3` journey, `o1`-`o3` organ stages, `e3`-`e4` emergence, `f01`-`f07` first person) and `play.mp4` (about 40 s). Regenerated by each check run; not committed.
- **Performance (built player, final check):** womb at about 2,600 creatures, fastest step 212 ticks/s at 14.5 frames/s; ordinary speeds are smooth; adult fastest about 3,200 ticks/s. The womb top speed is bound by the kernel under Mono (about 3 ms a tick); IL2CPP is not installed.
- **Main limitations:** section 7. In short: slow top speed in the womb; the world is complete by about day 12 of 40; childhood is not distinct; no decision at birth; a long famine can still kill with little warning; nobody reaches old age; informed-bot figures are flattered because its evidence comes from the same seeds.
