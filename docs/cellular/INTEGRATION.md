# Integration (agent I): the clamp-free adult

Fixture `adult` (`DotNet/Cell.Sim/Fixtures/AdultFixture.cs`, `[Fixture(1)]`): every adult type 1-19 placed from its
budget on `Graph.Adult`, seeded, 3,000 cells, no test boundaries. The static tests (`NoCellSimFixtureCarriesAClampOrTestBoundary`,
the spawn checks) cover it with the other registered fixtures.

Integration rules live in `Rules/IntegrationRules.cs` (RuleSet 7, ids 700-707). Every change to a loop's files is a row
I1-I13 in DECISIONS.md. I1 is the only frozen-core change (light-cell hop rescale in `Engine.Ride`).

## What made the adult live

| Defect seen in the adult | Fix |
|---|---|
| Red cells skipped small capillaries (Skin, Marrow, Pancreas, Lymph held 0-1) | I1 |
| Breathing work 0: lung muscle spent every action on fuel storage | I2 (neuron tone, `BreatheTone`) |
| Heart died with fuel in its pool (trickle fat burn; then fed starvation) | I3, I5 |
| Glia and neurons short in the overnight dip | I4 |
| Urea above 500 %; kidney fat-only | I6 |
| Glucose high after meals; liver action-starved | I7, I8, I9, I11 |
| Fuel loop fasting broke after I8 | I12 |
| Lymph start-up deaths | I13 |

## Results (seeds 1-3, S01, 30 days; `cell-run run --fixture adult --days 30` and Explicit `AdultTests.G2_S01_30Days`)

| Line | Seed 1 | Seed 2 | Seed 3 |
|---|---|---|---|
| A1-A3 balanced, deterministic | met | met | met |
| B1 alive at day 30 | met | met | met |
| B2 types within 15 % | NOT met (Phagocyte +20 %, RedCell -11 %, Skin -12 %, Liver 8->7) | NOT met (Platelet -20 %, Phagocyte +19 %, Muscle 13->11) | NOT met (Phagocyte +43 %, Platelet -42 %) |
| B3 no neuron / heart death | met | met | met |
| B4 bands >= 95 % after day 2 | glucose 59 %, others 100 % | glucose 59 %, others 100 % | glucose 59 %, others 100 % |
| B5 need deaths <= 1 %/day | met (worst 2) | met (worst 6) | met (worst 12, day 1) |

Wall time: 30 days, one body, about 7 s.

## Open gaps

- **Glucose band (B4).** Arterial glucose swings 40-580 % of day 0. Insulin works as a relay: beta cells stop below
  `FuelGlucoseBasal` (90 % of normal), Insulin falls to 0 and the liver releases glycogen at 1500 per action whatever the
  glucose is; then glucose overshoots and insulin returns. Three attempts (gut absorption step, liver release gated by
  its take level, earlier I7/I11) did not fix it; the last two were reverted.
- **C2 on the adult fails.** Liver glycogen (about 540k at fast start) is gone about 6 hours into the fast and arterial
  glucose reaches the critical band at about tick 2090; the organism dies. Red cells and the other obligate glucose
  users are not covered by the ketone stand-in or by Cori fast enough. Loop B's C2 passes only on its fixture.
  `AdultFuelUseProbe` (S02, ticks 1600-1900): brain 580 glucose/tick, lung muscle 130, muscle 120, kidney 120, marrow 100,
  gut 90; the liver releases about 1430/tick from glycogen. `LiverReleaseGlycogen` (Insulin low, no glucose gate) takes
  every liver action while glycogen lasts, so `LiverKeto` (later in the order) starts only when glycogen is gone. Moving
  `LiverKeto` ahead of the release (one attempt) broke loop B's tests and the adult's S01; reverted.
- **C4a on the adult:** breathing +38 %, heart +53 %, but 3 of 12 neurons die at 60 % air. **C4b:** all neurons dead
  35 ticks after the change (limit 30).
- **B2 blood lines:** platelets and phagocytes swing in progenitor cohorts (2-day period); red cells drift to about 90 %.
  Epo never fires: `KidneyEpoO2Conc` (3000) assumes kidney tissue O2 of about 4/vol, but with real red-cell delivery
  kidney tissue sits at 38-42/vol and barely moves when red cells fall by 25 %. Raising the threshold to 38500-41000 made
  Epo fire all the time (red cells doubled, phagocytes collapsed). A working sensor needs a loop C/A design decision.
- **Loop D S05 red-cell recovery** (`S05_Bleed...` and `S05AndS06HoldOnOtherSeeds(2, 3)`) fails: about 87-90 % of
  day 0 at injury + 10 days, needs 90 %. Seed 3 already failed before integration (881 permille). I1 makes red cells
  reach the bleeding Skin capillary, so more are lost (min 1598 vs 1674), and the missing Epo response (above) leaves
  recovery to the base production rate. Shifting progenitor stages (`ProgRedUntilAge` 2300) overshot to 111-116 % and
  broke loop C's blood-line test; not kept.

## Probes

Explicit diagnostics in `Cell.Tests/Adult/`: `AdultProbe.Probe` (per-compartment state), `AdultCellProbe.CellTrace`,
`AdultGlucoseProbe.GlucoseTrace`, `AdultEpoProbe.DefenseBleedEpo`, `AdultFuelUseProbe.FuelUse` (recipe net per compartment). Environment variables are listed in each file;
output goes to `out/cell/adult/`.
