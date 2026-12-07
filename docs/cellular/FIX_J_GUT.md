# Fix J: gut lining renewal (adult S01 seed 3 death)

Agent J, branch `cell/fix-gut` from `cellular-life` 455ad07. Decisions J1 and J2 in `DECISIONS.md`.

## Cause (measured, adult fixture, S01, seed 3, before the fix)

The Gut tissue pool holds 30 gut lining cells plus 10 resident cells (5 vessel lining, 5 fibroblasts). Its Capacity is 80, so with all 30 lining cells present the crowding is 40 x 1000 / 80 = 500. That equals `CoreRules.RoomyCrowding`. `GrowBodyAA/FA` and `DivideWhenRoomy` need crowding below 500, so a gut at its design count cannot grow or divide. Lining cells live 720 ticks (plus or minus 10 %), and a mother keeps its age when it divides.

These numbers come from a trace every 30 ticks (crowding signal, body permille, age and death age of every lining cell, lumen and tissue pools):

- Ticks 810-930: the gut refilled from 24 to 30 cells in one burst. 30 births happened in this window (lining births 26 -> 56). After that, 26 of the 30 cells were under 135 ticks old.
- Ticks 930-1440: the count stayed at exactly 30, with crowding at 500 throughout. No cell had a body of 1500 permille or more, and no further birth happened in the run (births stayed at 56). Food was there: lumen amino acid reached 295,000 at tick 1170 and gut tissue amino acid was 22,000-55,000. Growth was blocked by crowding, not by a lack of food.
- Ticks 1450-1700: the cohort reached its lifespan. The count went 30 -> 27 (1470) -> 21 (1530) -> 9 (1590) -> 3 (1650) -> 0 (1710). Once crowding fell below 500 the survivors started to grow, but they reached only 1030-1760 permille before dying of Age, and none reached the 2000 needed to divide. Lumen amino acid was 0 from tick 1470 to the next meal at 1860.
- Afterwards there was no gut lining, so no food or water was absorbed. Meals piled up in the lumen (glucose 2.3 M by tick 2610), and the organism starved. All heart muscle was dead at tick 26823.

The master's reading was right, with one addition: the cohort forms because a full gut sits exactly on the roomy limit. Growth is all-or-nothing, so the body is never ready before the deaths start. The seed only decides whether the refill burst happens to be synchronous enough. Before the fix the other seeds came close too: hourly gut minimum 16-22.

## Change (J1)

Two fuel rules were added: `GutPrimeAA` (226) and `GutPrimeFA` (227). They synthesise body amino acid and fatty acid (quanta 20 and 10, the same recipes as `GrowBodyAA/FA`) while the body is under 2000 permille and the cell's age is at least `Budget.GutPrimeAge` = 540 ticks (3/4 of the design lifespan). There is no crowding condition. In `GutLining` they come after `GrowBodyAA/FA` and before `DivideWhenRoomy`. Division is still gated by crowding. The effect is that older lining cells hold a doubled body and divide as soon as a death opens room. The daughter is newborn, so each generation picks up fresh lifespan jitter.

Why this is robust: the shortest lifespan is 648 ticks, so every cell has at least 108 ticks after age 540 to prime, and longer-lived cells have up to 252. Seed 3 measured growth at about 200 ticks from 1000 to 2000 permille. In a fully synchronised cohort, the cells that live past about 740 ticks finish priming before they die, and with plus or minus 10 % jitter that is about a third of them. A collapse would need every cell in the cohort to die before 740, roughly 0.64^30.

No core file changed, no threshold changed, and no test changed.

Rejected settings (J2). All three attempts kept seeds 1-10 alive:
- Prime age 360: gut lining mean 34.4 and day-30 counts up to 43. `S01_DesignedAndMeasuredO2UseAgreePerFuelCompartment` failed: Gut O2 measured 1,714,454 against a design of 1,428,164, which is 120.04 % against a 120 % limit.
- Prime age 432: floor 23-27 and mean 32.5, but adult body water peaked at 110.9 %, so G2 seed 1 B4 body water was 910 permille.

## Evidence (prime age 540)

S01, adult, 30 days. Gut lining hourly samples from day 1:

| seed | organism | day ends balanced | GutLining day 30 | min-max | mean | births | before: organism | before: day 30 | before: min-max | before: births |
|---|---|---|---|---|---|---|---|---|---|---|
| 1 | alive | 30/30 | 30 | 13-41 | 30.9 | 1849 | alive | 26 | 18-35 | 1783 |
| 2 | alive | 30/30 | 33 | 21-43 | 30.9 | 1851 | alive | 30 | 22-33 | 1789 |
| 3 | alive | 30/30 | 32 | 18-42 | 31.0 | 1866 | dead tick 26823 | 0 | 0-30 | 56 |
| 4 | alive | 30/30 | 33 | 17-41 | 30.9 | 1859 | alive | 30 | 20-34 | 1778 |
| 5 | alive | 30/30 | 32 | 19-43 | 30.8 | 1849 | alive | 29 | 22-33 | 1784 |
| 6 | alive | 30/30 | 30 | 18-40 | 30.9 | 1854 | alive | 30 | 17-34 | 1783 |
| 7 | alive | 30/30 | 32 | 14-44 | 30.8 | 1851 | alive | 30 | 20-34 | 1799 |
| 8 | alive | 30/30 | 32 | 15-41 | 30.8 | 1854 | alive | 30 | 16-34 | 1786 |
| 9 | alive | 30/30 | 33 | 20-43 | 30.8 | 1852 | alive | 31 | 22-33 | 1782 |
| 10 | alive | 30/30 | 31 | 20-45 | 30.8 | 1846 | alive | 30 | 20-33 | 1788 |

What is not better: the gut now oscillates more widely, with brief overshoot. Each death sets off every primed cell in the same tick, because the crowding signal is computed once per tick. Its floor is not higher than before: the minima of 13-15 are single hourly samples, refilled within the next hour.

Checks run:
- `AgentScripts/cell-check.ps1`: PASSED, 108/108.
- `cell-run ablate --fixture adult --seed 1`: 18 met, 1 not met, both before and after. The Gut lining row is NOT met both times. Before: removal glucose min 65.3 %, water min 92.6 %, control 71.7 % / 96.9 %. After: removal 61.4 % / 92.7 %, control 59.0 % / 96.8 %, never below 25 % or 90 %.
- Adult gates, filter `TestCategory=AdultGate|FullyQualifiedName~C5_S05_Adult_Seeds|FullyQualifiedName~C6_S06_Adult_Seeds`, 27 tests. Before: 21 pass, 6 fail. After: 22 pass, 5 fail.
  - B4 30-day, seeds 1-3: pass (before: seed 3 failed, organism dead).
  - C2, C3 seeds 1-3, C4 (both tests, all cases), C6 seeds 1-3: pass, as before.
  - G2: seeds 1-2 now pass (before: B2 phagocyte 280 and 240 permille). Seed 3 fails B2 on phagocytes, 386 permille (before: dead).
  - C5 seed 1: NEW FAILURE. Red cells reach 2502 at injury + 10 days (119 %, limit 110 %). On S05 seeds 1-10 the red cells at injury + 10 days were, before: 2092 2124 2077 2118 2340 2022 1986 2035 2021 2428 (seeds 5 and 10 out of band). After: 2502 2109 2147 2068 2220 2057 2020 2082 2086 2307 (seed 1 out of band). Erythropoiesis overshoot was already seed-dependent before the fix, and this is a different random path, not a gut effect I can show.
  - C7 seeds 1-3: all fail on C7b, lactate rise against the 60 ticks before: -2.2 %, -2.2 %, -2.8 %. Before: seeds 1-2 failed (seed 1 on C7c, seed 2 on C7b -5.6 %) and seed 3 passed (C7b +0.25 %). C7b was already marginal (G26). C7c, muscle damage without neurons, now holds on all three seeds (before: seed 3 only).
