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

## Embryo growth (`Growth.cs`, owner request 8 Dec: "grow from a speck")

During gestation the body is drawn as it really is so far. Everything here is cosmetic and read-only on the kernel; after birth, and in worlds with no womb, it is all off and the adult game is unchanged.

- **Size.** s = sqrt(live cells / adult design count), from 0.05 to 1. It never shrinks in the womb.
- **The speck.** Only a disc around the founding cells exists. The disc holds 75 % of the cells and widens with s until it passes the whole outline. Beyond it, the flesh melts into the background and organ faces are hidden. A few early wandering cells can lie outside it.
- **Camera.** The drawn world is scaled through the camera's view matrix, so the disc is drawn at 0.4 + 0.6 s of the adult body's radius. The camera starts close on the speck and widens as it grows. Creatures are drawn 1 / s larger. Picking and screen positions stay exact.
- **Organs.** An organ forms as its residents reach 60 % of its design count. Until then it is flat plain tissue with no pattern, glow, face or capillary loop. Embryo regions (placenta, germ layers) are formed from the start.
- **Vessels.** The trunk channels and their regions form as red cells reach 80; gestation blood levels off near 90. Until then the channels are filled in, and the vessel lining cells show where they will run.
- **Tests.** `GrowthTests` (4 EditMode tests): the adult world is drawn unchanged, conception is a speck, growth never goes back, and after birth everything is full size.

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
| 02g_growth_t0000..t2880.png | embryo growth, Guardian seed 1 at ticks 0, 120, 480, 1440 and 2880: the speck, the widening disc, organs forming; `game_capture.txt` logs live cells, size, view, reach and formed organs for each |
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
