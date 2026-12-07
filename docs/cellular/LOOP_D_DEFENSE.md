# Loop D: bleeding and clotting, infection

Agent D, phase P2 (started early, R13), branch `cell/defense`. Decisions D1-D8 in `DECISIONS.md`; R17 by the master.

## What is built

| Part | Files | What it does |
|---|---|---|
| Platelet (type 2) | `Types/Platelet.cs` | Light cell (D14). Rides blood, dies of age after about a day. Made by C's progenitors. |
| Clotting (physiology 400) | `Physiology/DefenseClot.cs` | The Skin capillary is breached while its Damage is at least 2000 (an injury adds its damage there). Each platelet in the breached capillary is used in the plug (death cause Injury) and lowers Damage by 100. While still breached, 3 % of the Skin capillary contents and its blood cells leave through BodySurface per tick, and Damage is held against decay. Only platelets close a breach (D6). |
| Pathogen (physiology 401) | `Physiology/DefensePathogen.cs` | A non-conserved load per pool (D1). Enters Skin tissue through an open barrier (C's `WaterSkin.BarrierPermille` below 800). Grows about 0.6 % per tick. Lymph drains 0.4 % per tick of each tissue load into the Lymph and raises an antigen signal (Lymph Damage). Inflames the pool and its capillary (Damage at least load/10). Harms rule cells at loads of 5,000 or more (death cause Pathogen). |
| Sepsis (criterion 40) | in `DefensePathogen.cs` | Total load of 1,000,000 or more kills the organism. |
| Phagocyte (type 3) | `Types/Phagocyte.cs`, rules 400-403 | Circulating rule cell. Leaves the blood where the capillary is inflamed, kills 50 pathogen per action, goes back to blood when the tissue has healed. |
| Lymphocyte (type 4, Lymph) | `Types/Lymphocyte.cs`, rules 403, 404, 410-416 | Kills drained pathogen in the Lymph. Grows and divides while the antigen signal lasts (clonal expansion). At rest it renews only below designed crowding. |
| Lymph (compartment 13) | `Budget/BudgetDefense.cs` | VesselShare 60 and CapRate 1024 (D3). |
| S05, S06 | `Scenarios/S05Bleeding.cs`, `S06Infection.cs` | S01 meals and water, plus: S05 Skin injury at tick 120 (5 skin cells, 20 % of blood, Damage 5,000), 11 days. S06 pathogen 50,000 into Skin tissue at tick 120, 4 days. |

## Test fixture (Cell.Tests/Defense)

`DefenseFixture` builds my three types, C's five types and A's real red cells. C's `WaterTestVessel` stands in for vessel lining. The other loops are replaced by C's clamps (`WaterFixture.AddClamps`):

- `PumpClamp`;
- arterial `PoolClamp`s for O2 (45/vol), CO2, glucose, amino acids and fatty acids;
- `UreaSourceClamp`;
- `WaterIntakeClamp`.

I add one clamp of my own: a `PoolClamp` holding Lymph tissue O2 at 25/vol (D5). The fixture drops the scenarios' meals and drinks, because it has no gut. Everything here is fixture evidence. `DefenseProbe` ([Explicit]) writes `out/cell/defense-probe-<scenario>.txt`.

## Measured (DefenseLoopTests, 14 tests, 7 Dec, after merging A)

| Line | Measured (seed 1) | Required |
|---|---|---|
| C5 bleed stops | BodySurface blood outflow ends 40 ticks after the injury. Seeds 2 and 3: 35 and 38 ticks | within 1 day |
| C5 red cells | 2100, falling to 1651, then 1923 at injury + 10 days (915 permille). Seed 2: 925. Seed 3: 900, which is exactly at the limit | within 10 % of day 0 |
| Platelet removal | still bleeding at the end of day 2. Glucose lost in the day after injury: 35,376 against 812 in the control | does not stop within 1 day |
| C6 infection | peak load 50,418, cleared (0 for good) 77 ticks after infection. Organism alive. Seeds 2 and 3: cleared 83 and 76 ticks after | cleared, survives |
| Phagocyte removal | organism dies at tick 1008. Total load 4.65 M at death. Deaths by pathogen: all skin cells, 20 fibroblasts, every lymphocyte, 9 vessel cells | dies or load rising at day 3 |
| Lymphocyte removal | cleared at tick 248 against 197 in the control. Peak lymph load 9,289 against 183 | takes longer |
| Lymphocytes multiply | peak 151 against 137 in the healthy run (day 0: 133) | multiply |
| Healthy, 2 days | no load, no bleeding. Lymphocytes 133 to 134, phagocytes 150 to 161. No immune-cell deaths from needs | |
| No skin (1 day) | barrier 0, load 513 at day end. Intact skin: 0 | entry rises |

Every run balances its ledgers. Each scenario is run twice with the same seed and the hashes are compared.

## Known limits

- **Red cells recover only through the age structure.** The arterial clamp keeps kidney O2 normal, so the kidney never makes Epo after the bleed. Recovery comes only from fewer old cells dying. Seed 3 lands exactly on the 10 % line. In the integrated body, Epo should help. Nobody has checked that.
- **Lymphocytes act only through the Lymph.** They clear drained antigen, which shortens clearance by about 50 ticks. They do not migrate to the infected tissue.
- **Lymph O2 is clamped in the fixture (D5).** Without the clamp, lymphocytes die of Energy, because they cannot burn fuel with too little O2.
- **Expanded lymphocytes stay.** They live 30 days, so the count stays raised after an infection.

## Notes for integration

- The clamp-free adult must deliver about 400 O2 per tick to the Lymph tissue. Measure it. If it falls short, raise Lymph VesselShare in `BudgetDefense.cs`.
- Hook 400 bleeds whenever Skin capillary Damage is at least 2000. Only injuries reach that; inflammation is capped at 1500.
- Hook 401 runs in every world. It does nothing while there is no load and the skin barrier is at least 800.
- C's fixture uses a light placeholder phagocyte (R17). So in C's no-skin run, entered pathogen grows unopposed. Entry is kept small (D2) so that the run survives day 1.
- S05 and S06 include S01's meals through `new S01Healthy().Define(b)`.
