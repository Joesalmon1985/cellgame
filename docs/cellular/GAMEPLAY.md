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

- [ ] K1 baseline  - [ ] K1 gameplay scenario  - [ ] K1 laboratory runner  - [ ] K1 catalogue (6 to 12 pinch points)
- [ ] K2 miracles evaluated  - [ ] K2 detector and accuracy  - [ ] K2 decisions and meter  - [ ] K2 saves keep uids, retry point  - [ ] K2 three strategies
- [ ] U1 seven buttons  - [ ] U1 checkpoints on screen  - [ ] U1 Change View and speeds  - [ ] U1 Esc menu, Sandbox, retry  - [ ] U1 capture
- [ ] U2 lit patch at conception  - [ ] U2 terrain follows populations  - [ ] U2 births, journeys, emergence  - [ ] U2 organs built by labour  - [ ] U2 names
- [ ] U3 first person  - [ ] U3 performance  - [ ] U3 build and captures
- [ ] Hand play  - [ ] Final report  - [ ] Pushed

## 6. Results

(Agents: what was built, what was run and seen, figures, what is not done. Keep it short.)

## 7. Limitations and open questions

(Agents and coordinator.)
