# Loop A: gas and circulation

Owner: agent A, branch `cell/gas2` (A11-A14 under master decision R14; `cell/gas` holds the pre-R14 state). Status as of 7 Dec 2026. The measured numbers come from `Cell.Tests/Gas` (seed 1 unless stated; seeds 1-3 match).

## Design

- **Circulation.** Heart muscle cells (type 14, Heart tissue) contract by Move work into their own pool. Cardiac output equals the 4-tick mean of that work times `FlowPerHeartWork`.
- **Breathing.** Breathing cells in Lung tissue do the same. Air exchange G = breathing work × alveolar count (type 12) × `AirConductance` / 1000, capped at 1024. Lung capillary plasma is pulled toward vol × `AirO2Conc` × air%, and G of its CO2 leaves.
  - Skeletal muscle (type 13) belongs to B. The gas tests use the stand-in `BreatherStandIn` (test type 213) with B's budget numbers.
- **Carriage.** Red cells (type 1) are light cells that ride flow. They exchange O2 and CO2 with their pool by volume (VolO2 6, VolCO2 30).
- **Delivery (A11, supersedes K4 in part).** A red cell in an organ capillary pool exchanges O2 with that organ's tissue pool by gradient, at the compartment's capillary rate (vessel-lining scaled). Plasma-to-tissue O2 runs at only `PlasmaO2CapShare1024` = 64/1024 of that rate. Every other substance keeps K4. So red cells carry the O2; without them, almost none reaches tissue.
- **Reflex.**
  1. Brain neurons sense low O2 or high CO2 in their paired blood (`PairedConc`). They write Neural drive into the Lung tissue pool (rules 123 and 124).
  2. The Lung neuron relays the drive to the Heart pool when the Lung drive is at least `RelayLevel` (rule 122). Its own relay of 4 × 64 stays under 260, so it cannot sustain itself.
  3. Breathing and heart cells switch to their driven quantum (16 and 24 instead of 10 and 15) when Neural drive is at least 60.
  4. Without neurons, nothing writes drive, so both stay at the resting rate.
- **Neuron fuel.** Glia (type 6; Brain 5, plus 1 satellite each in Heart and Lung) take up glucose and export lactate (rules 140-144). Neurons take up and burn lactate (rules 120 and 121). Neuron VolLactate is 0, so absorbed lactate does not leak back out.
- **S04 (scenario 4).** Air O2 drops to `S04LowPercent` from tick 240 for 720 ticks, then returns to 100 %. `S04LowOxygen.Define(b, percent)` also runs the 0 % control.

## Measured results

| Line | Measured | Status |
|---|---|---|
| C4a: 60 % air for 12 h | breathing 24.6 → 38.9 (+58 %); heart 17.2 → 25.8 (+50 %); no neuron death. Other cells: 3-7 need deaths (seeds 1-3), not asserted | met |
| C4b: 0 % air | all neurons dead at tick 268-269, 28-29 ticks after the change (seeds 1-3); organism death recorded ("all neurons dead") | met |
| Reflex without neurons | rates flat (breathing 24.4 → 24.5, heart 25.0 → 25.9) | met |
| Brain flows | O2 designed 5.00 M/day, used 4.29 M (86 %) | met (±20 %) |
| Heart flows | O2 designed 3.08 M/day, used 2.97 M | met |
| Lung flows | O2 designed 2.41 M/day, used 2.22 M | met |
| Whole body | O2 in from Air 21.7 M/day against 28.6 M designed; cardiac output mean 421 (designed 500) | see below |
| Removal: alveolar | arterial O2 below 50 % 41 ticks after removal; Air O2 in = 0; organism dead at tick 143 | met |
| Removal: breathing muscle (Lung) | Air O2 in = 0; arterial O2 below 50 % after 41 ticks; dead at tick 152 | met |
| Removal: heart muscle | organism death at tick 61 ("all heart muscle dead"); cardiac output 0 | met |
| Removal: neuron | rates flat; death at tick 61 | met |
| Removal: glia | 12 neurons dead of Energy; organism dead at tick 220 | met |
| Removal: vessel lining (Brain) | brain tissue cells all dead (15 Energy/Oxygen deaths); brain flow weight 0 | met |
| Removal: red cell, arterial O2 falls | below 50 % 5 ticks after removal | met |
| Removal: red cell, O2 deaths follow | 90 Oxygen deaths; organism dead at tick 118 ("all neurons dead") | met (after A11) |
| Removal: red cell, O2 to other organs falls (< 90 % of control) | 1 % of control (0.61 M vs 33.2 M over 3 days) | met (after A11) |
| Control | arterial O2 never below 56 % of day 0; no deaths by need | met |

Every test checks the ledgers. Determinism is checked by running the same world twice and comparing state; there are no hash constants.

## Clamps (test fixtures only, `Cell.Tests/Gas/GasFixture.cs`)

- `TissueFuelClamp` holds glucose 10, amino acids 6 and fatty acids 2 per volume in every tissue pool. It stands in for loops B (fuel) and D.
- `OrganDemandClamp` takes the designed O2 and returns CO2 for every type not placed by loop A, per compartment. Blood types act on Venous. It takes O2 only above concentration 10.
  - The "other organs" got 65-69 % of their designed O2. Liver got about 1.4-1.8 M of 6.0 M: with B's Liver volumes, its capillary exchange cannot carry its designed need.
- `PoolClamp`s on Venous water (5000/vol) and lactate (1/vol).
- Blood cells start spread along their pool (random starting progress from the world generator). This was the gas fixture's `SpreadBloodCells`; it is now in `FixtureBuilder` (A12). Without it, the first circuit is synchronised and arterial O2 swings below 50 % on about a third of resting ticks.

So C4a, C4b, the reflex and every removal result depend on these clamps for fuel and for the other organs' gas load.

## Former blocker: red cells were not essential under K4 (resolved by A11)

Tissue delivery runs on plasma concentration, so the arterial plasma has to sit near the Air level for the brain and heart to get their designed O2. At that level, plasma alone carries almost as much O2 as plasma plus red cells:

- The other organs get 98 % of their control O2 without red cells.
- No cell dies of oxygen in 3 days.

I tried 3 fixes:

| Attempt | Result |
|---|---|
| Red-cell VolO2 30 | Red cells became essential, but at 0 % air the stored O2 delays neuron death beyond 30 ticks (C4b fails) |
| VolO2 12 | Same trade-off |
| VolO2 20 with AirO2Conc 53 | 0 % death at 38 ticks; still no oxygen deaths without red cells |

**Core fix, made under R14 as A11:** the first option below, plus a low plasma O2 share.

- Option 1: let capillary-to-tissue exchange count the O2 in the red cells currently in that capillary pool (for example, red cells unload to tissue directly by gradient).
- Option 2: cap plasma O2 solubility, so that Air equilibrates plasma low and red cells must carry most of the O2.

Either option makes red cells essential without slowing the 0 % death.

## Loop C after A11

On `cell/gas2`, loop C's tests pass. Under R14 I changed only C's clamp setup; no assertion changed (A13):
- `WaterFixture.ArterialO2PerVol` 25 → 45 (loop A's arterial plasma level).
- `LowKidneyOxygenRaisesEpo…` now holds kidney *tissue* O2 at 2.5/vol, below `KidneyEpoO2Conc` (3/vol). The old clamp held kidney blood at 2/vol. Measured with A11: the blood clamp gives Epo 0, because red cells unload to tissue directly (diagnostic `Gas/GasProbeEpo.cs`). A tissue clamp at 2.5 gives marrow Epo 347 and 424 red-cell births against 144 in the control.
- The `LowKidney…` run sits at the tubules' limit: 2 of the 3 kidney tubules die of Energy at 2.5/vol or at 2.9/vol. The test does not check tubule survival.

## Integration conflict with loop C (historical, found on `cell/gas` after merging `cellular-life` at c68c7d2)

The merged tree fails 4 of C's tests in `Cell.Tests/Water`; all pass on `cellular-life` alone. The merge is kept on `cell/gas-wip` (4df46f3). `cell/gas` stays at the pre-merge head.

| Test | Measured |
|---|---|
| `SkinLosesTheDesignedSurfaceWater` | 19.8 M against 12-16.5 M |
| `RemoveSkin_SurfaceWaterLoss…` | barrier 651 against ≥ 800 |
| `BloodLinesAreReplaced…` | red-cell births 160/day against 175 ± 25 % |
| `LowKidneyOxygenRaisesEpo…` | red-cell births 1440 against ≥ 1872 |

**Cause, bisected in a scratch worktree:**

1. *Three failures (skin, skin removal, blood lines)* come from the RedCell gas numbers.
   - C's `WaterFixture` holds arterial O2 at 25/vol (`ArterialO2PerVol`, which stands in for red-cell carriage).
   - The real RedCell (VolO2 6) carries far less at that level than C's placeholder assumption (VolO2 30). Kidney and skin then run short of O2.
   - With `ArterialO2PerVol = 45`, matching loop A's arterial plasma, those three pass. I did not edit C's file.
2. *`LowKidneyOxygen…`* still fails, even with the old RedCell numbers. The likely cause is A's larger Brain and Heart flow shares (300 and 150, from 140 and 40), which cut the flow share of other compartments, Marrow included. This is not confirmed.

## What B's and D's clamps should hold after A11

B and D still run on the old K4.
- **Plasma O2 is no longer the delivery route.** A fixture that clamps arterial or capillary plasma O2 (for example `PoolClamp(art, O2, k × vol)`) without placing red cells now delivers only 1/16 of the old O2 to tissue.
- **Option 1: place red cells.** Use `fb.PlaceFromBudget(Budget.RedCell, Budget.TRedCell)` and hold arterial plasma O2 at 45/vol (CO2 15/vol). Red cells load from that plasma in the Arterial pool and unload in the organ.
- **Option 2: clamp the tissue pool.** Hold O2 in the tissue pool of each organ under test at the level its cells need. Loop A's organ tissue sits at 25-40/vol.
- **Any clamp that sets "low O2" for an organ** should act on that organ's tissue pool, not its blood (see A13).

## Interfaces for B, C, D and integration

- **Blood volume is now 5,300:**
  - Arterial 700
  - Venous 270
  - Lung capillary 2,000
  - Brain 600 (share 300)
  - Heart 500 (share 150)

  Arterial plasma sits near O2 45 and CO2 15 per volume. Fixtures that clamp arterial gas should use those values.
- **B (skeletal muscle, type 13):** add `GasRules.BreatheDriven` and `GasRules.BreatheRest` after the fuel rules (see `BreatherStandIn` in GasFixture). Keep O2-burning quanta small enough that a burn never empties the cell's O2 below its O2Crit. FatOx q300 killed breathing cells at 60 % air; q100 is safe.
- **B (Liver):** the Liver compartment cannot exchange its designed O2 (about 30 % reaches it).
- **Plasma lactate:** about 1/vol is expected, because glia export lactate into Brain tissue.
- **Neural drive** is written into the Lung and Heart tissue pools. Other loops should not write Neural drive there.
- **Core changes made under R14:**
  - A11: red-cell O2 unloading, `Core/Engine.cs` `RedCellUnload`, and the plasma O2 share in `CapillaryExchange`.
  - A12: `FixtureBuilder.Build` spreads blood cells along their pool with the seeded generator. This replaces the gas fixture's `SpreadBloodCells`, and it changes every fixture's random stream once.
  - Placeholder bench: 3.71 s per 30 days.
