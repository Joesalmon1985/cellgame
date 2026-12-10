# Cellular Life: review plan for the survival-game proof of concept

A hands-on review for the owner, about 45 minutes in four parts. Tick each line or note what you saw instead. Design background and measured results are in `GAMEPLAY.md`; this file is only the checklist.

## Start the game

Double-click `Viewer\Builds\Windows\CellularLife.exe` (inside the `cellgame` folder). No install, no Unity needed. Choose **Guardian** on the menu, seed **1**.

Controls in the campaign:

| Button | Key | What it does |
|---|---|---|
| Change View (top left) | Tab | Whole world, then each developed organ in turn. Leaves first person. |
| Slower / Faster (top right) | `-` / `=` | Paused, one moment every 20 s, 10 s, 5 s, then faster up to fastest. |
| Miracle 1, 2, 3, Do Nothing (bottom) | 1, 2, 3, 4 | Answer a decision. Dim when nothing is pending. |
| | Esc | Menu: resume, save, load, new life, observer mode, controls, quit. |
| | mouse | Drag to pan, wheel to zoom, right-drag to rotate. Click a creature for its name; click it again for its eyes. |

## Part 1: the world grows (about 10 minutes)

Stay in the womb for this part. Use Slower and Faster freely.

| # | Do | Expect | OK? |
|---|---|---|---|
| 1.1 | Start seed 1 and leave the speed alone for a minute. | A small lit patch in darkness with the founding creatures. No organ shapes, outlines, paths or vessels anywhere. | |
| 1.2 | Press Slower until it reads "one moment every 20 s". | Creatures still breathe, look about and shuffle between moments. Nothing freezes. | |
| 1.3 | Speed up and watch the first two days of gestation. | Ground appears only where creatures are or have walked; trails reach outward first and fill in behind. The edge of the world matches where creatures are. Nothing that has appeared ever vanishes or moves. | |
| 1.4 | Watch a division close up (zoom in on a busy patch at a slow speed). | The daughter buds from her mother's flank. One bound for a distant place turns, then walks there, laying a faint trail. No creature pops into existence in the dark. | |
| 1.5 | Watch an organ site between about day 2 and day 8. | First a few founders arrive, then a small growth, then forming tissue, then a recognisable organ with a face. While it grows its residents look busy (building particles, fibres), not idle. | |
| 1.6 | Watch the vessels. | A channel exists only where blood or vessel-lining creatures are. | |
| 1.7 | Press Change View several times early (day 1) and again late (day 12). | Early: only the overview and the one or two regions that exist. Late: every formed organ, with a smooth glide to each. | |
| 1.8 | Let it run to birth (day 40). | The world at birth looks like a finished body. The placenta withers. | |

Things to judge: does the world feel built by its inhabitants? Is anything visible before it should be? Is the pace of growth right, or over too soon? (Known: the body has its full cell count by about day 10, so days 12 to 40 show a finished world.)

## Part 2: decisions and the meter (about 15 minutes)

Seed 1 normally raises decisions at about these points. Times can shift a little.

| When | Problem | A sensible answer |
|---|---|---|
| Womb, day 10 | The mother's blood brings too little air | A brain-air miracle helps; doing nothing risks neurons |
| Womb, day 25 | The mother's blood brings too little food | Do Nothing (no miracle helps) |
| Age 1.5 | Food reserves are falling | Do Nothing (it usually clears) |
| Age 6.5 | Infection in the skin | Do Nothing (a child's body clears it) |
| Age 9 | Food reserves are falling | Do Nothing |
| Age 15 | Famine | Great Honey |
| Age 18 | Infection | Great Purge |
| Age 21 | Thin air | The brain-air miracle, not the breath ones |
| Age 23.5 | Infection | Purge or Great Purge |

| # | Do | Expect | OK? |
|---|---|---|---|
| 2.1 | Run at the fastest speed until the first decision. | The game stops by itself. "Time waits for your choice". Creatures keep moving. The speed buttons cannot get past it. | |
| 2.2 | Look at the screen during the decision. | The affected organ glows and speaks one short line. If it is off screen, beads at the screen edge point to it. The camera has not been moved for you. | |
| 2.3 | Read the four buttons. | Each miracle shows a name, one line on what it does, and its cost. Nothing says which is good. The meter sits just above them. | |
| 2.4 | Choose a miracle. | The meter drops by the cost, an effect plays on the target, and play resumes at the speed you had before. No "correct" or "wrong" message. | |
| 2.5 | At another decision choose Do Nothing. | Costs nothing. Play resumes. | |
| 2.6 | Watch the meter between decisions, then pause for a while. | It refills slowly while time runs and not at all while paused. | |
| 2.7 | Spend heavily early, then reach a later decision. | An option you cannot afford is marked and cannot be chosen. | |
| 2.8 | Play on to about age 25 answering sensibly. | The body is alive, with roughly ten decisions faced and a few miracles used. | |

**The traps, on purpose.** Start a new life (Esc, New life, seed 1) or use "Return to the last decision" after a death.

| # | Do | Expect | OK? |
|---|---|---|---|
| 2.9 | At the age 1.5 hunger decision choose Rich Oil or Great Rich Oil. | Within about half a day of game time a new decision appears about the gut lining. Builder's Bread there should save the child; Do Nothing loses it some days later. | |
| 2.10 | At the age 21 thin-air decision choose a breath miracle instead of brain air. | The body lives but loses brain creatures; later problems become more dangerous. | |
| 2.11 | Let the body die (Do Nothing everywhere usually ends by age 24). | An end-of-life screen with a summary and "Return to the last decision". Pressing it puts you back at that decision with the same options and the same power. | |

Things to judge: are the organ's messages enough to choose by? Do the wrong choices feel fair or like a cheat? Are there too many or too few decisions? Is Do Nothing right too often to be interesting (most hunger alarms clear by themselves)? Does the meter ever matter?

## Part 3: creatures and first person (about 10 minutes)

| # | Do | Expect | OK? |
|---|---|---|---|
| 3.1 | Click a creature once. | Its name (an orc-like made-up name) and a few facts as plain text. No panel of buttons. | |
| 3.2 | Save (Esc, Save), quit to menu, load, and find a named creature again. | Same name as before. | |
| 3.3 | Click a creature that walks (a gut-lining or skin creature), then click it again. | You see through its eyes: steady horizon, its own head not in the way, other creatures and the landscape readable. Dragging looks round and springs back. | |
| 3.4 | Do the same with a red blood creature. | A low riding view down the channel with banks either side and other riders ahead. You can tell when it reaches an organ. | |
| 3.5 | Press Change View while in first person. | You return to exactly the view you had before. | |
| 3.6 | Stay with one creature at a fast speed until it dies (red blood creatures are short-lived). | The view sinks and fades with the death, then glides back to your earlier view. | |
| 3.7 | Reach a decision while in first person. | The four buttons and the organ's message still work. | |

Things to judge: is first person pleasant or queasy? Can you tell what the creature is doing?

## Part 4: nothing lost (about 5 minutes)

| # | Do | Expect | OK? |
|---|---|---|---|
| 4.1 | Main menu, Sandbox. | The old miracle toolbar with aiming, and possession with orders, still work here and only here. | |
| 4.2 | Main menu, Observer, "Watch a life". | A life with no decisions and no miracles. | |
| 4.3 | Observer, "Scientific experiments". | The old experiment list (free riders, mutation runs, bleeding, infection) still opens and runs. | |

## Known limits: no need to report these

- **Top speed in the womb is slow**: about 215 ticks a second, so conception to birth takes four to five minutes flat out. After birth a year takes a few seconds.
- **The world is complete by about day 12** of 40 because the kernel's embryo reaches full size early.
- **Childhood is not distinct from adulthood** in the kernel; the body is adult-sized by about age 1.
- **Nobody reaches old age** in whole-life test runs; even careful play ends between about 40 and 90. This proof of concept targets conception to young adulthood.
- **A long famine can still kill with little warning** on some seeds (the first meal after it crashes the blood's air), and oil or water given to a gut already thinned by famine destroys it before the gut alarm can help.
- **First person**: where a vessel runs under tissue a rider sees tissue, busy trunks are crowded, and need symbols can overlap the caption.
- **Birth has no decision**: thin air at birth kills within minutes, so it was left out of the schedule.
- **No sound.**

## Reporting back

For anything not OK, the most useful note is: seed, age or gestation day, what you pressed, what you saw, and what you expected. A save made at the moment (Esc, Save) lets the exact state be reloaded.
