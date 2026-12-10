# Cellular Life: game UI (MVP Phase 3, Unity side)

Branch `cell/game-ui` (worktree `cellgame-game`), cut from `cellular-life` at 5daab8d. This file covers the game shell around the existing viewer:
- what was built and how to play;
- checks that were actually run;
- performance;
- captures;
- known issues and kernel requests.

The kernel API it uses is `Cell.Sim.Game` (MVP.md G1-G4). Unity changes kernel state only through `GameSession.Submit(Command)`, reached via `SimHost.Submit`. It never writes `World` fields.

## What was built

| Part | Where | What it does |
|---|---|---|
| Game host | `SimHost.cs` | `new SimHost(GameSession)` / `BuildGame`. In game mode each tick is `GameSession.Step()` (commands apply at the start of the next tick). After every tick the host drains `GameSession.NewAlerts` into `SimHost.Alerts` and resolved commands into `SimHost.Results`; none are dropped, even at max speed. Scientific presets are unchanged (`PresetInfo` is null for a game). |
| Alert policy | `SimHost.OnAlert` | `Pause` (default), `Slow` (drop to x1 and end fast-forward) or `Off`. It applies to alerts with `Pause == true`. A given alert key stops playback at most once per `RepeatPauseTicks` (default one campaign year); repeats still reach the feed (see Known issues). |
| Fast-forward | `SimHost.Forward` | `NextAlert` (K) stops at any Pause, Warning or Critical alert, whatever the policy. `NextDay` (J) and `NextYear` (Y) stop at pausing alerts under the policy. The existing `NextEvent` stays for presets. |
| Turbo budget | `SimHost.TurboStepMs` | The per-frame stepping budget at max speed or in fast-forward rises from 8 ms to 40 ms, for game sessions only, so observer presets and their tests behave as before. |
| Viewer | `ViewerApp.CreateGame`, `RestartGame`, `SameLayout` | A game world (the Life fixture) has more compartments than the adult presets. When the compartments differ, the shell builds a new `ViewerApp` instead of restarting into the old layout (that crashed in `RouteGraph.Home`). |
| Toolbar and panel model | `GameModel.cs` | `MiracleTarget` (creature slot plus born tick, or organ local index plus compartment id). `Miracles.Build` turns a power, target and option into the `Command`. `Possession.Actions` / `Order` / `Release`, `Stages` (names, mottos, tints) and `GameFeed` (toasts, cast bursts) are here too. This is plain code, and the tests drive exactly what the UI submits. |
| Saves | `GameSaves.cs` | Saves go to `Application.persistentDataPath/saves/*.cgsave` (`GameSession.Save` / `Load`). It also handles the bundled adult-crisis save, a runtime fallback generator for it, and the version line. |
| Shell | `ViewerBehaviour.Game.cs` (partial class) | Main menu, HUD, trials and messages card, selection and possession panel, playback bar, miracle toolbar and preview, stage title card and tint, alert banner, cast bursts, pause menu, load screen, end-of-life screen, help overlay. It uses IMGUI, as the viewer already does, drawn at a virtual height of 900 and scaled to the window. Panels and buttons are rounded and the colours are warm. |
| Captures | `GameCapture.cs` | `CellularLife.exe -cellgame-capture DIR` runs a scripted play-through and saves screenshots. |
| Build | `Editor/ViewerBuild.cs` | Builds `Viewer/Builds/Windows/CellularLife.exe` (product "Cellular Life", windowed 1600x900, resizable, opens on the main menu). It writes `StreamingAssets/version.txt` (git branch@commit) and the adult save, and writes `Viewer/Builds/README.txt`. |

`ViewerBehaviour.cs` itself got only hooks: it became `partial`, calls into the shell from `Awake`, `Update`, `HandleInput` and `OnGUI`, and got a "Main menu" button in the experiment UI. None of the files owned by the fx agent were edited.

### Main menu
- **Guardian** (seed field, Random). The checkpoint campaign (U1): a new life from one cell, decisions raised by the kernel.
- **Sandbox scenario: adult crisis** (under Sandbox; O1, 9 Dec). Loads `StreamingAssets/sandbox-adult-crisis-d290.cgsave`: Sandbox (free miracles), seed 1, no intervention, day 290, age 25. The campaign is the only Guardian entry.
  - `ViewerBuild` creates it with `cell-run game --mode sandbox --seed 1 --save-at 290 --days 290` (about 2 min) and checks that it loads in Unity. If `cell-run` is not built, it grows the save in the editor.
  - If a player has no bundled save (or the save does not load with its kernel), the game grows one on a worker thread, with a progress bar. It is kept in `persistentDataPath`.
- **Sandbox.** Miracles cost nothing; trials can be toggled on or off.
- **Observer.** "Watch a life" runs a `GameSession` in `GameMode.Observer` (HUD, no toolbar). "Scientific experiments" opens the existing preset menu.
- **Load game, Controls and help, Quit.**
- **Continue**, shown when a live game is hosted.
- The version line shows branch@commit, a +dirty flag and the build date.

### HUD (1600x900; the world stays visible in the middle)
- **Top left.** Age (`GameTime.AgeText`, or "Gestation, day d of 40"), a stage chip, clock, creature count, mode and seed. Below that: condition 0-100 with the weakest part and a bar, the miracle meter `PowerMilli/1000` of 100, and playback rate, ticks/s and frame ms.
- **Top right, Trials.** Active challenges with their time left. The next omen is named and described once its warning is out; before that the card shows "Next omen in N years". Below that, Messages: the five newest alerts and command results, with critical ones in red bold. Repeats collapse into one line with a count (for example `x31`).
- **Right.** The selected organ or creature panel (the existing panel lines) with Follow, Possess and Clear buttons, or the possession panel.
- **Bottom.**
  - Miracle toolbar: ten powers, F2-F11.
  - Playback bar: Play/Pause, Step, the ten speeds from x0.05 to max, Next alert, Day, Year, the alert policy, Help and Menu.
- **Stage.**
  - A title card with a motto fades in when the stage changes, and at the start of a game.
  - The camera background colour and a soft edge vignette take the stage's tint.
- **Alert banner.** When playback is paused by an alert, a top-centre banner shows its text and how to continue.

### Miracles
1. Arm a power: F2-F11, the toolbar, or P for Possess.
2. Aim by clicking a creature, or the organ under the cursor. This uses the existing selection.
3. The preview card shows the choices:
   - Nourish: glucose, amino acids or fatty acids.
   - Inspire: insulin, Epo, nerve drive or work demand.
   - Bless: the gene, plus a value slider that shows the current value.
4. The card also shows the target, and the effect, cost and validity from `GameSession.PreviewOf`. Tab cycles the choice.
5. Cast with Enter or the Cast button, or Shift+click in the world to aim and cast at once.
   - A cast that the preview marks invalid is not submitted; the reason is shown.
   - A valid cast is submitted, and a pulsing ring marks the target until the tick applies it. That can take a while, because a paused game applies it at the next step.
   - The outcome comes from `SimHost.Results`, which takes it from `GameSession.History`. Done gives a gold burst, Rejected a dull red one, and either way a message line with the result text and cost.

How a power meets a target:
- An organ-only power (Cleanse, Inspire) aimed at a creature goes to that creature's organ.
- A creature-only power (Bless, Possess) needs a creature.

### Possession
- Possess with P, F11 or the panel's "Possess" button.
- The camera follows the possessed creature, and the right panel becomes the possession panel:
  - the type name;
  - Release (Backspace) and Follow;
  - the order rule text;
  - the result of the last order (accepted or refused);
  - one button per legal action (`W.RuleIdsOf(cell)`, labelled from `GameSession.RuleName`). Clicking one submits `Power.Order` with `Param` = the rule id.
  - wear and damage, then the full creature inspector: type, age, lineage, clone, genes, needs, damage, inventory, current action from the observer.
- Possession ends automatically on death. The session raises the alert and the panel goes back to the selection.

### End of life
- About 1.5 s after `GameSession.Ended`, a modal shows `Report()`: header, lifespan, cause, natural or premature, stage, creatures, challenges, miracles, autonomous years, clones, ageing, milestones and the score formula.
- A natural death ("natural: old age") has a gold header and the text "lived out its span". A premature one has a crimson header and "failed before its time (kind)".
- Buttons: New game (same mode, seed + 1), Main menu, Keep looking.

### Save and load
- Ctrl+S, or the pause menu's Save game, writes `saves/<mode>-s<seed>-<age>-<timestamp>.cgsave`.
- Load game, from the main menu or the pause menu, lists saves newest first and starts the loaded game paused.

### Campaign controls (U1, GAMEPLAY.md section 6)
Guardian is the checkpoint campaign. Seven buttons only: Change View (top left), Slower and Faster (top right), Miracle 1-3 and Do Nothing (bottom, the meter above them). Click a creature for its name and facts. Optional keys: 1-4 answer a decision, Space pause, - / = speed, Tab Change View, O overview, Ctrl+S save, Esc the menu (Resume, Save, Load, New life, Observer mode, Controls, Quit to menu), camera keys as below. The table below applies to Sandbox, Observer and the adult-crisis start.

U1 run results (9 Dec, built player 1600x900, kernel with `LastDecisionCommand` and `Decision.Place`):
- EditMode tests: all pass in Unity (66 before the last fixes; the final count is in the coordinator report).
- Campaign capture stills `out/viewer/game/c01`-`c13`: conception at x1; slowest step (0 ticks in 3 s); decision 1 (womb air, gestation day 11) paused with "Time waits for your choice", glow on the womb face, a bubble beside it and the text line above the meter; narrow 1100x800; after Miracle 1 (power 100 -> 80, speed restored); Change View glides to two developed regions; a creature named by `CreatureNames.Of` with wrapped facts; fastest step; decision 2 (womb food, day 27, one miracle plus Do Nothing); after Do Nothing; the Esc menu; the end screen with "Return to the last decision"; the restored pending decision.
- The capture runs until each decision with generous caps (day 200, then 300 more days) and never assumes a day. The end is a staged branch (the CampaignTests womb recipe, then the mother's air at 3 %), so it always has a last decision to return to.
- Fixed from the stills: text over the busy world got a soft dark backing; the organ's name is capitalised; the speech bubble is sized to its text and sits beside the glow; the meter fill is darker so its label reads; idle buttons are less faint; creature facts wrap onto four lines; the Esc menu is shorter.
- Performance: fastest campaign step in gestation about 300 ticks/s at 21 frames/s (frame 47 ms, 2600 creatures); viewer max at age 25 about 2600-4400 ticks/s at 21 frames/s; x15 at age 25 frame mean 17 ms.
- Still open: the stage title card still replays on "Return to the last decision" (the `lastStage` guard did not hold, c13); a retry restores the miracle power of the staged branch, not of the main life (capture artefact); with fewer than three miracles the empty slots show as blank dim panels.

### Controls (H or F1 in game; F1 in the experiment view)

| Keys | Action |
|---|---|
| Space | pause / resume |
| N or . | one tick |
| 1-9, 0 | x0.05, x0.1, x0.25, x0.5, x1, x4, x15, x60, x240, max |
| - / = | slower / faster |
| K | fast-forward to the next alert |
| J / Y | fast-forward a day / a life-year |
| T | alert policy (pause / slow / ignore) |
| WASD, arrows, left or middle drag | pan |
| Q/E, right drag | rotate |
| R/F | tilt |
| wheel, Z/X | zoom |
| O, Home | overview |
| C | follow the selected creature |
| left click | select or aim |
| F2-F11 | powers |
| Tab | next choice |
| Enter | cast |
| Shift+click | aim and cast |
| Esc | cancel, then clear, then pause menu |
| P | possess |
| Backspace | release |
| Ctrl+S | save |
| V/B | overlay |
| U | organ faces (H in the experiment view) |
| L | names |

## First person (U3, `FirstPerson.cs`)

Click a creature (its name and facts), click it again: the camera goes into its eyes. Observation only: nothing is sent to the kernel (a test steps a life with and without the view and compares the world hash).
- **Camera.** At the eye point just above where the creature's head is (`FirstPersonView.EyeHeightOf`), a little ahead of it, field of view 64°. Position follows quickly, the eye height and heading slowly, so steps, gait and uneven ground do not shake it; the horizon stays level (6° down). The creature's own body (and later its remains) are not drawn (`CreatureRenderer.HiddenSlot`/`HiddenUid`); the eye never goes below the ground under it or just ahead; near plane 8 % of the eye height. Fog moves in to about 30 eye heights. A 0.9 s blend in from the observer camera, 1.2 s back out.
- **Mouse.** A drag looks round (up to 55° sideways, 28° up or down) and springs back when let go; a click still selects, and a second click on another creature moves into its eyes. Pan, zoom and rotate are off: the observer camera stays exactly as it was left.
- **Text.** "Through the eyes of NAME" and one line of what it is doing (riding the blood to the liver, on the way to the gut lining, dividing in two, building the heart, or its last kernel action and where), "Change View to step back · drag to look round", and a soft dark eye-rim.
- **Leaving.** Change View (or Tab, or O for the overview) leaves first person for the view below it on the view stack, the observer camera untouched while it was away.
- **Death.** When the uid is no longer shown the view sinks to the ground, tips forward and rolls over 2.6 s while the screen darkens, then blends back to the previous view. Identity is the uid: a slot reused by a newborn is not followed (test).
- **Decisions.** The four buttons, the meter and the organ's message work as before; the attention cue (glow or edge beads) is computed from the first-person camera, so it points toward the organ.
- **Riding the current.** Blood cells (and any creature while it swims) are seen from their shoulders: the eye sits behind the head, at least 1.8 body heights above the fluid and raised (up to 4 heights) to see over the channel's banks, looking 10-18° down. The heading follows the route a few bodies ahead (`CreaturePopulation.AheadOnRoute`), or, when parked, the lowest ground ahead (the channel), turned at about 1.5/s so bends do not whip the view.
- **Nothing on the lens.** In first person the creature, mote and glass shaders shrink every instance near the eye about its centre so that it subtends at most about 6° in radius (particles and need symbols 2.6°); very close ones vanish (`cv_near` in `CellViewCommon.cginc`, global `_CV_Near`, off outside first person). Bodies whose feet are within half a body of the eye are not drawn at all. The selected creature's fact panel is hidden while in first person (the caption names who is seen through).
- **Title cards.** A stage title card (for example "Independence" at birth) waits while a death is shown from inside and while the view returns.
- **Capture.** `f01_fp_entering`, `f02_fp_walker_on_foot` (the creature that covered most ground on foot in a second at x4), `f03_fp_riding_blood` (a platelet in an open channel), `f03b_fp_rider_arrives` (the same rider as it reaches another region), `f04_fp_back`, `f05_fp_decision` (decision 2 seen from the womb), `f06_fp_death` (a placental cell removed at birth), `f07_fp_death_return`. A 40 s video of real play (conception, the first decision answered, two Change Views, a first-person stretch) is recorded as jpg frames into `video_play/`; viewer-check makes `play.mp4` with ffmpeg when it is installed.

### Other U3 changes
- **Retry.** "Return to the last decision" no longer replays the stage title card, and shows the restored session's own power and state (test `ReturnToLastDecision_RestoresTheSessionsOwnPowerAndState`; the capture checks power against the save).
- **Blank miracle slots.** When fewer than three miracles are offered, the empty slots draw only a faint "no other miracle offered", no button.
- **Overview framing.** In the campaign the overview leaves the top 17 % and bottom 12 % of the screen clear for the text and buttons (`ObserverCamera.ClearTop`/`ClearBottom`).
- **Performance** (built player, campaign seed 5, gestation day 11-12, about 2,620 creatures): x15 and x60 run at 60 fps (vsync bound; visual update 8.3-8.5 ms); the fastest step 213-218 ticks/s at 18 fps. In the editor the kernel alone steps 2.9-3.2 ms a tick (310-340 ticks/s with no drawing at all), so the fastest step reaches about two thirds of that and the rest is kernel time in Mono. A tried change (stamping the ground every other frame at the fastest steps) was reverted: it let a newborn stand in the dark for a frame. The way to a faster top speed is IL2CPP (module not installed) or kernel speed. `Editor/U3Perf.cs` (`-executeMethod CellView.EditorTools.U3Perf.Run`) profiles the parts.

## World growth (U2, `Growth.cs`, `Territory.cs`; replaces the 8 Dec "speck")

During gestation the world exists only where its inhabitants are and have been. Everything here is cosmetic and read-only on the kernel. After birth, and in worlds with no womb, it is all off and the adult game is drawn as before.

**What drives what**
- **Terrain.** A field on the layout grid (0.8 units) holds ground and vessel. It only rises in the womb. Inputs:
  - every shown creature reveals the ground round itself;
  - walkers leave a thin trail;
  - blood riders and vessel lining cells lay channels. A trunk channel or capillary loop exists only where blood or lining has been;
  - residents' ground widens as their organ's stage rises, and from stage 3.5 the organ's own shape fills in;
  - connective tissue spreads one cell per 900 kernel ticks, scaled by the fibroblast count against its design count;
  - after birth the rest fills in over a few seconds.
  Ground not there yet sinks 3.2 below plain tissue and melts into the background. The flesh shader samples the field per vertex and per pixel; `WorldLayout.HeightAt` mirrors it.
- **Organ stages 0 to 5.** The target is `StageTarget`: 0 with no tissue residents, else 1 + 4 x min(residents / (0.8 x design), age / 12 days). Age = tick minus the earliest `CBornTick` of the residents; embryo regions take 3 days. The shown stage rises at most 0.35 per second and never falls in the womb.
  - Relief and pattern form from 1.3 to 4.
  - The face appears at 4 and grows to full size by 5.
  - Activity glow and motion are faint until 5.
  - Change View lists organs from stage 4.
- **Labour.** Idle residents of an organ under construction play their type's work and carry material into it (about 10 a frame):
  - fibroblasts weave fibres;
  - lining cells build the channel wall;
  - heart cells gather to the centre;
  - neurons spark branches;
  - fat cells pile amber stores;
  - alveolar cells blow bubbles.
  This is cosmetic, labelled "(cosmetic: the organ is still forming)". Real Synthesise, Repair, Store, Connect, Move and Divide actions of residents also lay material. The organ shows a drifting fibre weave while it is built.
- **Creature origins.** All are real Birth and BurstBirth events.
  - A daughter buds from her shown mother, including a mother born in the same frame, in the mother's pool.
  - If her pool is elsewhere, she makes a journey on foot. A curved, meandering route walks there laying a trail (`RouteGraph.Trek`). Long developmental walks in the womb are journeys too, not dissolves.
  - With no shown mother she rises out of inhabited ground. Blood moves with no route still dissolve, as before.
- **Camera.** While the territory is on, the overview frames the ground grown so far, until the player moves the camera.

**Checks.**
- EditMode: 68 of 68 pass. `GrowthTests` has 6 tests:
  - the adult world is unchanged;
  - conception is a small patch with no adult shapes;
  - territory and stages never go back, and an organ is nothing before its founders;
  - stage is a pure function of kernel state and elapsed time;
  - newborns appear at their mother or on inhabited ground, and nobody stands in the dark;
  - everything is mature after birth.
- Build: OK.
- Game capture: `GAME CAPTURE PASS`, 584 s.

**Capture files** (section 1c of the game capture; campaign seed 5, played frames):
- `g01_conception` .. `g11_day40`, at conception, 2 h, 8 h and days 1, 2, 4, 8, 12, 20, 30 and 39.98;
- `g12a_birth_filling` and `g12_after_birth`;
- `o1..o3_gut_stageN`, the gut at stages 1.6, 2.7 and 5;
- `j1_born_turns`, `j2_journey` and `j3_arrived`;
- `e1/e2_emerg*`, only if a newborn rises from the ground.

`-cellgame-growth-only` runs this part alone. `game_capture.txt` logs the share of the body shown, the stages, journeys, labour and timings.

**Performance** (built player, day 12, about 2,600 creatures):

| | Before (U1 capture, a981a05) | After |
|---|---|---|
| Fastest step | 169 ticks/s, 19.2 fps, frame 51.5 ms | 278 to 283 ticks/s, 18.8 to 19.6 fps, frame 51.0 to 53.5 ms |

- Visual update at the fastest step: 8.4 ms, of which growth is 2.5 ms (stamping, labour, stages) and animation 3.3 ms.
- At x1 and when paused, growth takes 0.1 to 0.4 ms.
- The fill after birth peaks at about 3 ms for a few seconds.
- Adult x15 visual update: 2.72 ms (was 2.85).
- Costly stamps are skipped for travellers and riders on ground that is already grown, and only changed texels are converted. Removing the old world-scale camera also put culling back on during gestation.
- The rise in ticks/s comes at least partly from kernel commits made meanwhile (b5b4b0f, 7d9cd2c). It was not separated out.

**Limitations.**
- No natural emergence was seen in the capture: every mother was shown. U3 stages one (`e3_staged_emerging`, `e4_staged_emerged`; test `Emergence_NewbornWithNoShownMother_RisesOutOfGrownGround`): the birth event is handed over without its mother and the daughter rises out of grown ground.
- By day 1 a quarter of the body is shown, because the germ layers' residents are spread over large regions.
- Fluid channel edges: U3 smooths the vessel field over neighbours (`Territory.VesselSoft`, five taps in the shader) and clips the channel floor per pixel with a little noise, so the vertex-scale sawtooth is gone.
- Ground that rises after birth also fills in places no creature went.

## Checks that were run

- **EditMode tests (Unity 6, `viewer-check.ps1`).** 46 of 46 pass. 9 of them are new, in `Tests/GameHostTests.cs`:
  - the host drains every alert;
  - fast-forward stops at a synthetic Pause omen under each policy (Pause, Slow, Off);
  - NextAlert stops at warnings;
  - a repeated key does not pause twice within the window;
  - each toolbar power builds the expected `Command`, and preview and submit go through the session;
  - the possession panel lists legal rules and orders through `Power.Order`;
  - save/load round trip in `persistentDataPath`;
  - `ViewerApp` hosts a game, including the layout swap from an adult preset backdrop;
  - `GameFeed` collapses repeats and resolves bursts.
- The existing `Viewer_DoesNotWriteKernelState` scan still passes over the new files.
- **`viewer-check.ps1 -Build`.** Full run on fe8e9f2: `VIEWER CHECK PASSED in 661.9s`. It covers:
  - EditMode 46/46;
  - the V6 capture (`V6 FINAL CAPTURE PASS`);
  - the player build and `PLAYER SHOT PASS` (preset at 2,467 ticks/s, 74.6 fps);
  - `GAME CAPTURE PASS`.

  An earlier run on fd90cfe failed EditMode on the kernel-write scan, which renaming `Tick` to `AtTick` fixed. It also failed the V6 capture once; that passed on rerun.
- **Kernel tests (`DotNet/`).** Not run on this branch: the kernel was not edited.

### Game capture (`CellularLife.exe -cellgame-capture out/viewer/game`, step 8 of viewer-check)
This is a windowed player run, because batchmode cannot draw IMGUI. It scripts a play-through and writes `game_capture.txt`, which ends in `GAME CAPTURE PASS`. I opened the PNGs and checked them by eye during development.

| File | Shows |
|---|---|
| 01_menu.png | main menu with version line |
| 02_help.png | two-column controls overlay |
| g01..g12, o1..o3, j1..j3 (e1, e2), e3, e4 | U2 world growth, see "World growth (U2)"; e3/e4 the staged emergence (U3) |
| c01..c13, f01..f07 | U1 campaign controls; U3 first person (see "First person") |
| video_play/, play.mp4 | U3: 40 s of recorded play |
| 03_gestation_hud.png | Guardian seed 1 in gestation, stage card, HUD |
| 04_adult_hud.png | adult-crisis save loaded at day 290 (age 25), about 1,460 creatures |
| 05_pause_menu.png | pause menu (Esc) |
| 06_miracle_preview.png | Nourish armed on an organ, preview card with cost and validity |
| 07_miracle_cast.png | the cast resolved (glucose into the liver blood, cost 10): burst and result line |
| 08_possession.png | a possessed creature (gut lining in one run, vessel lining in the last), its action list, and an order carried out (-1 power) |
| 09_omen_alert.png | flat out to the next omen ("Injury tomorrow", age 28.9): one step raises the warning and playback pauses with the banner |
| 10_end_of_life.png | a Sandbox life smitten in the womb (281 smites): premature ("failed development") end screen with New game and Main menu |

## Performance (built player, Mono, D3D12, 1600x900, this machine)

| Measure | Result |
|---|---|
| Gestation, flat out (`AdvanceTicks`, no drawing) | about 1,630 ticks/s |
| x15 at age 25 (1,460 creatures) | frame 17.0 ms mean, 86.7 to 88.3 ms max; visual update 2.35 to 2.43 ms |
| Max speed in the adult game (turbo budget 40 ms) | 4,352 to 4,408 ticks/s at about 22 fps, so 80 years takes about 4.4 min |
| Adult, flat out (`AdvanceTicks`, no drawing) | 4,770 to 5,035 ticks/s |
| Same life headless in .NET (`cell-run`) after birth | about 9,500 ticks/s |

- With the old 8 ms budget, max speed ran at about 1,000 to 2,500 ticks/s.
- Unity uses Mono here because the IL2CPP module is not installed. The kernel steps about 2 to 3 times slower than in .NET.

## Known issues
- **Natural death not seen.** The end screen's natural branch (gold header) has not been seen in a real run. Seed 1 with no intervention dies at 66.1 years of sepsis (premature: infection), checked headless from the day-290 save. The capture shows the premature branch only.
- **Runtime adult-save generator not exercised.** The "Guardian: adult crisis" path that grows a save at runtime (used when no bundled save exists) was never run; the build always bundled the save.
- **No manual play-through.** Nobody has played the exe by hand. All play evidence comes from the scripted capture and the tests. Hover states, drag-aiming and long sessions are untested.
- **Chronic alerts.** Kernel alerts are noisy. In 25 unassisted years, "The body is drying out" fired 416 times and "Critical condition water" 143 times. The UI pauses at most once per key per year and collapses repeats in Messages, but the Messages card still shows mostly water.
- **The capture opens a visible window.** The game capture pops up on the desktop for about 1 to 2 minutes.
- **V6 capture is flaky.** The existing V6 capture failed once in this branch ("walker replay: no ground walk started") and passed on rerun with no change. It looks timing-dependent and is not caused by the game shell, but this is not proven.
- **Score line.** The kernel's score formula line always shows the +500 natural-death term, including after a premature death. This is kernel text, shown as is.
- **No audio.** Ambience is visual only: stage tint, vignette and title card.

## Kernel requests
1. **Calibrate the water alerts.** Water warnings are near-permanent in a healthy adult. Either the reference or the threshold is off, or the alert needs hysteresis or a cooldown.
2. **Fix the condition metric.** Condition sits at 0-20 ("injury") for decades in a life that goes on to live 66 years, so it does not track danger well.
3. **G1 calibration.** Seed 1 dies of sepsis at 66 with no intervention. If unaided lives are meant to reach old age, the infection balance needs work. If not, a natural death is only reachable through play and should be documented as such.
4. **Player-facing rule names.** The possession list shows rule names like "Gut burn amino" and "Maintain body AA", which the UI tidies only a little. A short player label per rule would help.
5. **Score text.** List only the terms that applied.
6. **Not kernel: IL2CPP.** Installing the Unity Windows IL2CPP module would probably close much of the Mono speed gap.

## Merge notes
- `ViewerBehaviour` is now `partial`. Its game hooks are small. Key changes:
  - In game mode, H opens help, so faces move to U.
  - K is "next alert" in game mode.
  - Escape and G belong to the shell in game mode.
- `SimHost` gains a constructor, alert and result feeds, alert policies, the `NextAlert` and `NextYear` forward modes, and the turbo budget. Preset behaviour is unchanged, and `StepOne` now returns a bool.
- `ViewerApp` gains `Create(SimHost)`, `CreateGame`, `RestartGame`, `Rebuild` and `SameLayout`.
- **Product name.** `ProjectSettings` productName is now "Cellular Life". This moves `persistentDataPath` to `.../DefaultCompany/Cellular Life`.
- **Exe name.** The exe is now `CellularLife.exe`, and `viewer-check.ps1` was updated to match.
- **StreamingAssets.** `Viewer/Assets/StreamingAssets/` (version.txt, adult save) is generated at build and gitignored.
- **Files not edited.** No fx-agent files were touched (CreaturePopulation, CreatureRenderer, CreatureKit, OrganLife, LivingLandscape, Activity, AnimQueue, RouteGraph, Landscape, shaders, Fx/), and nothing in `DotNet/`.
