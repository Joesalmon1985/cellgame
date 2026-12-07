# Fix G: glucose regulation and fasting on the adult

Agent G, branch `cell/fix-fuel` (from `cell/integration` eb019ad, merged with `cell/integration` d280a41 after fix N), 7 Dec 2026.
Decisions G1-G27 in `DECISIONS.md`. All rules are hand-written; nothing is learned.

## Result (clamp-free adult, merged with `cell/integration` 3b73982)

| Line | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| B4 S01 30 days: arterial glucose 50-300 % of day 0, permille of ticks after day 2 | 1000 (min 66 %, max 281 %) | 999 (73 %, 308 %) | 999 (73 %, 307 %) |
| Arterial O2 / urea / body water band (permille) | 1000 / 998 / 997 | 1000 / 999 / 999 | 1000 / 999 / 999 |
| S01 30 days: alive; neuron / heart deaths; need deaths per day | alive; 0 / 0; 0 | alive; 0 / 0; 0 | alive; 0 / 0; 0 |
| G2 30-day test | fails B2 only (Lymphocyte 240 permille) | fails B2 only (Phagocyte 180) | passes |
| C2: glycogen half (tick) before fat -10 % (tick) | 1992 before 3758 | 2021 before 3687 | 2064 before 3948 |
| C2: stored fat over the fast (days 1-4) | 19.44M -> 15.78M | 19.53M -> 15.81M | 19.27M -> 15.79M |
| C2: arterial glucose never critical (min after day 2) | yes (64 %) | yes (65 %) | yes (66 %) |
| C2: glycogen within 2 days of refeeding, % of day 0 | 105 % | 98 % | 97 % |
| S02 6 days: alive, need deaths | alive, none | alive, none | alive, none |

Before G (eb019ad): glucose band 591-601 permille, peaks above 1000 %, muscle and liver cells dying of Oxygen; C2 died about 13 h into the fast.
Tests: `Cell.Tests/Adult/FuelAdultTests.cs` (2-day smoke in the suite; 30-day B4 seeds 1-3, Explicit, category AdultGate);
`AdultTests.C2_S02_FastingAndRefeeding` (Explicit, seed 1) passes. C2 seeds 2-3 are from `FuelAdultProbe` (FA_SCEN=2, FA_DAYS=6).
Probes: `FuelAdultProbe`, `FuelAdultUseProbe` (glucose and lactate used per type and compartment), `FuelAdultBreathProbe`.

## What changed

1. **Graded insulin (G1).** Beta cells read capillary glucose (PairedConc), not their own tissue pool, which lagged and ran low.
   Four secretion tiers (trickle 7000, basal 8500, mid 10500, fed 13000) replace two. The pancreas tissue is smaller and
   exchanges faster (tissue 40, CapRate 1024, VesselShare 30; fat share 80 -> 60 keeps total flow unchanged).
2. **Liver output graded by insulin (G2, G8).** The liver's own sinusoid carries its output, so it cannot sense arterial
   glucose. Insulin is the arterial signal. Below 300 / 150 / 60 insulin the liver releases glycogen in quanta 250 / 500 / 900,
   each tier capped by the liver's tissue glucose (25k / 32k / 40k). Counter-regulation: release and export at low own glucose.
3. **Gut absorption paced (G4).** The gut lining takes lumen glucose only while its capillary glucose is below 100,000.
   Smaller quanta (250-300) left glucose and fat in the lumen and broke the loop B lumen test.
4. **No O2 deaths from one big burn (G5, G9).** A burn uses min(quantum, inputs), so it could take cell O2 to 0. Liver and
   muscle burns need O2 headroom for the full quantum. Keto quantum 400 -> 150.
5. **Liver self-fuel (G6)** and a ketone export threshold (G7) stop liver Energy deaths and futile lactate shuttling.
6. **Fasting (G13-G17).** Per-type use in the fast showed the liver exporting its ketone lactate and making only about
   200 glucose per tick once glycogen was gone, while 240k of muscle glycogen sat unused. Now:
   - the liver turns its own ketone lactate into glucose first (Cori q750) while its tissue glucose is below 32k;
   - a second ketone rule burns 300 fatty acid per action under low insulin, gated by O2 headroom;
   - muscle glycogen goes to lactate at 40 per action in a fast (was 10);
   - fat cells release fatty acid up to a 120k tissue level once insulin is low (overnight level unchanged);
   - beta cells burn fatty acid when short of glucose, so they survive the fast and insulin returns on refeeding.

## Not done

### Loop B fixture test `SkeletalMuscle_WorksMoreOnDemandAndOnNeuralDrive_AndLungRemovalStopsBreathingWork` (G12, G18)

Fails: breathing work at rest 921, on NeuralDrive 825 (needs at least 1381). Three attempts, all reverted.

- At eb019ad it passed only because the fixture's Lung muscle was starved at rest (rest breathing near 0).
- The fixture's NeuralDrive clamp of 50 reads 37 at the muscle. `BreatheDriven` needs 60; `BreatheTone` (q10) comes before
  `MuscleContractDriven` (q20), so drive adds no work over rest.
- Skeletal muscle upkeep is 1,350 ATP per tick. A 150-glucose burn makes 4,500, so the muscle has almost no ATP to spare for
  extra breathing work under drive.
- `MuscleContractDriven` before tone: level 20 kills the adult (all neurons by tick 1879); level 30 or 35 passes the fixture
  but C4a fails (breathing rise 80 %, 12 neuron deaths); level 40-45 does not pass the fixture.
- Needs an owner decision with N: bigger muscle burn quanta, cheaper breathing, or a different drive level in the test fixture.

### S07 muscle lactate (G19)

Agent F's rules (Demand-gated glycolysis and glycogen release, quantum 100) were tried in three placements. Each one breaks the
loop B Demand line (muscle work on Demand 900 / 4,850 / 4,350; needs 2 x rest = 6,380), so they are not adopted.
C7 also fails on breathing and heart rate (not G's lines).

### Requests

- **N (brain, breathing):** the brain already switches to lactate in a fast (brain lactate use 600-900 per tick), so C2 needs
  nothing more from N. The Lung glia use about 63 glucose per tick each against 25 per Brain glia (fueladult-use.txt); worth a look.
  The breathing-drive fixture test needs N (above).
- **H (kidney, marrow, lymph):** C2 holds without H's fallbacks. In the fast, kidney tubules still use about 110 glucose per tick
  and progenitors and lymphocytes about 30 each; lactate or fatty-acid fallbacks would add margin.
- **Not G's:** `GasRemovalTests.VesselLiningRemovedFromBrainBrainCellsStarveWithin3Days` fails at `cell/integration` 3b73982
  itself (13 Energy/Oxygen deaths, needs 15), before any G change in this round.

## Round 3: removal rows on the adult (G20-G24)

`cell-run ablate --fixture adult --seed 1 --days 3` (out/cell/ablate/ablate.md) after merging `cellular-life` 8b1301b; the
four fuel rows are unchanged by this round (no model change; numbers below from `FuelAdultAblateProbe`, seed 1, 6 days).

| Row | Table (before = after) | Measured | Why the signature does not show |
|---|---|---|---|
| Fat cell (S02) | NOT met: glucose never < 25 % in removal or control | organism dead at tick 1324 (all heart muscle, Energy), 3 h into the fast; arterial glucose 75 % | the heart loses its fatty acid (tissue 40,000 -> 600) and its tissue glucose runs to 0 although arterial glucose is 72-86 % (flow-limited); its lactate path does not use the 5,000 tissue lactate. Fat cells are necessary; the failure is cardiac |
| Liver cell (S02) | NOT met: never in the window | glucose < 25 % at tick 281 (fed, 3.7 h after removal); all neurons dead at tick 734 | the window starts at the fast (tick 1141), after death. Urea falls (85-87 %): the liver makes urea, so "urea above band" is the wrong sign |
| Gut lining (S01) | NOT met: glucose never critical, water never < 90 % | glucose 79-103 % for 6 days; glycogen 704k -> 9k; fat -38 %; body water 92 % | a total fast of 2 days without critical glucose is what C2 requires; water is held by the kidney (loop C) |
| Beta cell (S01) | NOT met: glycogen 673,850 -> max 697,080 | the rise is ticks 60-80 only, on residual insulin (4,248 at removal); glycogen then falls after every meal to 252,830; glucose 709 % | glycogen is measured from the removal tick, insulin from tick 300 |

No rule turns a dead cell's glycogen or stored fat into fuel: exchange skips both and no rule takes them from a pool.
With no liver no other cell makes glucose.

Requests:
- **Ablate.cs owner:** measure the beta-cell glycogen line from the same tick as insulin (or from the first meal after removal);
  start the liver line at removal (the body dies before the fast); replace "urea above band" for the liver.
- **Heart owner (A/N/I):** the heart cannot run on glucose and lactate when fatty acid is gone (fat-cell row).
- **Loop C owner:** body water without any intake holds at 92 % (gut row) and 95 % (C3).

C7b (G24): three placements of F's muscle lactate rules each trade the S07 lactate line against the loop B Demand line; not adopted.

## Round 4: S07 exertion lactate (G25-G27)

**Frozen-core change (R32, G25):** `Rule.ByRecipe` / `Rule.ByQuantum` in `Cell.Sim/Core/Defs.cs`, compiled into `CRule` and
applied in `Engine.cs` after a successful own-pool Move (work) action, through `ApplyRecipe` with no extra ATP cost and
n = min(ByQuantum, cell inputs). Unset changes nothing; other rule kinds are refused. Unit test:
`FuelAdultTests.ByProductRecipe_RunsWithDemandWork_Conserved`.

G26: Demand contraction of skeletal muscle runs glycolysis (up to 50 glucose -> 100 lactate) as its by-product.

| C7 line (`cell-run report --scenario 7`) | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| C7a breathing / heart rise | met (+154 % / +42 %) | met (+94 % / +40 %) | met (+105 % / +47 %) |
| C7b venous lactate during exertion vs 60 ticks before | met (+1.5 %, back at once) | NOT met (-1.9 %) | NOT met (-1.6 %) |
| C7c without neurons, muscle damage | NOT met (none; tissue O2 min 21,991) | NOT met (none; min 20,481) | met (peak at tick 750, 2.5 h later; tissue O2 min 10,830) |

C7b is limited by input: the working muscle cell seldom holds glucose when it contracts (glycogen is released 150 at a time and
burnt aerobically first), so the by-product makes about 40 lactate per tick across the muscle. C7c damage, where it occurs,
comes from body-wide hypoxia after the neurons are removed, not from exertion. One attempt only (S07 is first in the cut order).
