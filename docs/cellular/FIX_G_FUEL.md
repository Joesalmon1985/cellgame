# Fix G: glucose regulation and fasting on the adult

Agent G, branch `cell/fix-fuel` (from `cell/integration` eb019ad, merged with `cell/integration` d280a41 after fix N), 7 Dec 2026.
Decisions G1-G12 in `DECISIONS.md`. All rules are hand-written; nothing is learned.

## Result (clamp-free adult, merged tree)

| Line | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| B4 S01 30 days: arterial glucose 50-300 % of day 0, permille of ticks after day 2 | 1000 (min 59 %, max 253 %) | 999 (68 %, 311 %) | 1000 (66 %, 279 %) |
| Arterial O2 / urea / body water band (permille) | 1000 / 995 / 1000 | 1000 / 997 / 1000 | 1000 / 998 / 1000 |
| Alive at day 30; neuron / heart deaths; need deaths per day | alive; 0 / 0; 0 | alive; 0 / 0; 0 | alive; 0 / 0; 0 |
| G2 30-day test | fails B2 only (Platelet 429 permille) | fails B2 only (Phagocyte 320) | passes |
| C2 S02 (fast days 1-4) | fails: glucose critical tick 2149, dead 2735 | glucose critical 2222, dead 3015 | glucose critical 2239, dead 3029 |

Before (G2 at eb019ad): glucose band 591-601 permille, peaks above 1000 %, muscle and liver cells dying of Oxygen.
Tests: `Cell.Tests/Adult/FuelAdultTests.cs` (2-day smoke in the suite; 30-day B4 seeds 1-3, Explicit, category AdultGate).
Probes: `FuelAdultProbe` (per-hour glucose, insulin, glycogen, fat, lactate; band and C2 summary) and `FuelAdultBreathProbe`.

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

## Not done

### C2 (fasting) on the adult

Three tuning attempts were used (G3 keto after the release tiers, G10 keto target 30k, G11 fasting Cori). All fail the same way.

- Liver plus muscle glycogen is about 724k at fast start (seed 1); it halves at tick 1935, 8 h into the fast.
- Glycogen runs out about 13 h in. Fat release and the ketone stand-in (lactate) start, but too little glucose is made from lactate.
- Arterial glucose reaches its critical band at tick 2149-2239. The body then dies (heart, or live cells below half) at tick 2735-3029.
- Consumers that need glucose: brain glia/neurons (about 557 glucose per tick), marrow, kidney, lymph, gut lining, beta cells.

This needs other owners' cells to switch fuel. Requests:

- **N (brain):** glia and neurons should prefer blood lactate when it is high.
- **H (marrow, kidney, lymph):** lactate or fat fallbacks. Marrow is flow-starved (about 8 vol per tick for about 96 glucose
  per tick) and its stem cells die if arterial glucose stays below about 90 % or the liver takes more flow (liver share 300 tried, reverted).

### Loop B fixture test `SkeletalMuscle_WorksMoreOnDemandAndOnNeuralDrive_AndLungRemovalStopsBreathingWork`

Fails: breathing work at rest 992, on NeuralDrive 833 (needs at least 1488). 8 of 9 loop B fuel tests pass.

- At eb019ad it passed only because the fixture's Lung muscle was starved at tick 600: rest breathing was near 0.
  With G's changes that muscle is fed and breathes at rest.
- At drive 50, `BreatheDriven` (needs 60) does not fire. `BreatheTone` (q10, IntegrationRules) comes before
  `MuscleContractDriven` (q20) in the muscle's rule order, so drive adds no work over rest.
- Moving driven contraction before tone fixes the test at `MuscleDriveLevel` 20 or 30. At 20 the adult dies (all neurons by tick 1879).
  At 30 C4a fails (breathing rise below 20 %). At 40-45 the test still fails. All reverted.
- This needs a joint decision with N (owner of the breathing rules): for example, driven breathing at the fixture's drive level.
