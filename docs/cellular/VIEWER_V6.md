# Viewer V6: animation, movement and organic personality pass

Branch `cell/viewer-life-polish`, worktree `RhytmDrama\cellgame-viewer`. One viewer agent, no sub-agents. The simulation session works in `RhytmDrama\cellgame` on `cellular-life` at the same time: never touch that folder, never edit `DotNet/` here, keep the public kernel and observer interfaces as they are. Missing kernel data goes in section 5 for the simulation session; do not work around it by changing shared code. Small logical commits; no push; the coordinator merges at an agreed checkpoint. This is the only V6 document.

## 1. Owner feedback (8 Dec)

1. Cells and structures simply appear and disappear.
2. Creatures float across the landscape, ignoring terrain, paths and geography.
3. The organ faces are brilliant, but each organ needs its own distinctive appearance and personality reflecting its function.
4. Creatures appear to do little but move around. Specialist functions, activities, reproduction and interactions should be visible.
5. Even at one tick per second everything happens too fast to observe individuals.
6. Some cells appear to teleport.

Goal: turn the viewer from a representation of cellular state into an expressive, living, organic alien ecosystem. Keep the entirely organic look (nothing manufactured, no technological portals or devices). Keep the strongest existing assets, particularly the organ faces. No complete rewrite. Nothing invented: every activity shown is a kernel fact or is marked cosmetic idle. The viewer never changes simulation timing, transfers, decisions or state, and must always be able to reconcile what it shows with the kernel.

## 2. Requirements

### P. Playback and animation scheduling

- P1 Separate the simulation clock from the animation clock. Fractional speeds, configurable: x0.05 (one tick per 20 real seconds), x0.1, x0.25, x0.5, x1 (one tick per second), then the faster speeds for long runs.
- P2 At slow speeds creatures keep animating fluidly (breathing, faces, walking, feeding, secretion). Do not slow animations in proportion to simulation speed. Use the time between ticks to present what happened in that tick.
- P3 Single-step lets the step's visual transitions complete before another step is taken.
- P4 A lightweight animation-event queue separates recorded kernel events from their presentation. Priority: birth, division, differentiation, death, movement, resource acquisition, resource release, specialist activity, damage and repair. At slow speeds important transitions complete visibly. At high speeds shorten, aggregate or omit; the queue is bounded, no backlog. Timeline seeking or restart may rebuild the state directly.
- P5 Identity is preserved through movement and transformation. When a daughter is born and then at once appears in another compartment, show the birth, then the relocation, as two things.
- P6 The user can comfortably follow one creature, watch it do its work, interact and reproduce.

### M. Grounded movement and geography

- M1 Find out why creatures float and cross obstacles; replace straight interpolation with terrain-aware movement.
- M2 Walkers follow terrain height, plant their feet, move limbs in proportion to speed, turn towards their destination, follow available paths, go round obstacles, and stand still when stationary. No hovering, sliding or floating.
- M3 Circulating cells follow the vascular and compartment connections: routes generated from the real connection graph (curves or waypoints). A creature changing compartment travels through the proper channel, never across unrelated tissue. Passive riders swim, drift or paddle; they do not walk.
- M4 Fixed tissue cells stay attached to their tissue. They do not wander for the sake of activity; their life is breathing, feeding, secretion, contraction, gestures, appendage movement, communication, reproduction and local maintenance.
- M5 Teleport investigation: classify each instantaneous relocation by cause (real compartment change in the kernel, relocation at differentiation, birth or fragmentation, sparse observation, viewer position assignment, slot reuse or identity errors, wrong interpolation, layout changes). Fix viewer defects at the source. For real instantaneous kernel moves use this hierarchy: walk for short local journeys; run for longer ones; fast travel through connected channels for circulating agents; a biological migration animation for developmental relocation; and only where no route exists a deliberate organic effect (contract, dissolve into bioluminescent motes, reform at the destination).
- M6 No expensive per-frame pathfinding for thousands of agents: shared routes, cached paths, light controllers. Deterministic presentation positions inside the right compartment.

### L. Lifecycle animations

- L1 Division: use the real mother and daughter (observer uids). Mother swells or elongates, a visible constriction or bud, the two separate, the daughter settles into her place. Never "appears beside". Platelet production or other fragmentation (burst births) gets a budding or shedding animation.
- L2 Differentiation: gradual change of body shape, skin colour, size, appendages, face and adaptations, keeping identity through the change.
- L3 Growth: only from real data (structural material, maturity, age). No arbitrary size changes.
- L4 Death by cause, using the kernel's causes: ageing, starvation (nutrition), energy failure, oxygen lack, dehydration, waste, damage or injury, immune or pathogen destruction where it exists. Weakness, collapse, shrinking, loss of colour, decomposition or engulfment as fits. Brief cosmetic remains are allowed if clearly not alive.
- L5 Tissue and structures grow, expand, contract, deteriorate and vanish through organic transitions, never sudden geometry changes.

### A. Cellular activity vocabulary

- A1 Reusable procedural primitives combined per occupation, not a system per type: idle breathing, walking, crawling, swimming, absorbing, feeding, digesting, secreting, storing, releasing, signalling, contracting, extending tendrils, producing fibres, attacking, engulfing, repairing, growing, dividing, differentiating, dying.
- A2 Specialist activities tied to real kernel data, adapted to what is implemented: red cells visibly take up and deliver oxygen; platelets gather at real damage and attach to the membrane; phagocytes engulf debris or pathogens where the kernel does; neurons send visible pulses along their connections; glia support neighbouring neurons; fibroblasts produce organic fibres; gut cells absorb and release nutrient particles; heart muscle contracts; fat cells change size with reserves; stem cells and progenitors visibly reproduce and differentiate.
- A3 Cosmetic idle is clearly separated from simulation-driven activity (in code and, where useful, in the inspection panel).

### O. Organ personalities

Keep and improve the faces. Each organ gets its own silhouette, palette, expression style, surface texture, idle animation and functional activity, with expressions following measured condition. Starting points: heart muscular, determined, tirelessly contracting (with real pump work); lungs gentle, expansive, breathing twins (real breath work); gut hungry, wide-mouthed, covered in feeding appendages, absorbing nutrient particles; brain ancient, observant, covered in signalling tendrils with visible pulses; liver busy, complex, covered in metabolising nodules, visibly processing different resources; kidneys meticulous twin filterers; fat round, comfortable, expanding and shrinking with stored resources; marrow protective, nurturing, visibly producing new inhabitants; skin tough, layered, responsive to damage; placenta nurturing, branching, exchanging (only if the graph shown has one). Also pancreas, muscle and lymph, in the same spirit. Faces represent collective biological activity; no invented emotions or decisions.

### D. Darwinian visibility

Keep lineage colouring. Where suitable, distinguish specialist investment, resource retention, growth, reproductive activity, crowding sensitivity, damage and shortages on the creatures themselves. In the gut free-rider run a low-specialist creature visibly does less export work; its descendants take the district; as exports fall other regions visibly go short; fat structures shrink as reserves drain; the heart's activity and look reflect its energy failure. Use the real experiment; script nothing.

### F. Performance

Usable with 3,000 agents: shared meshes and materials, procedural animation, pooling, cached paths, distance-based animation detail, culling, aggregated resource effects. Close up: expressive individuals with recognisable activity. Far away: the organism looks alive through collective movement, pulsing organs, resource flows and population change. At accelerated speeds show representative activity only.

## 3. Phases (one agent, in order)

1. **Clock, queue, ground.** Investigate floating, teleports and abrupt changes and write the causes in section 4. P1 to P6 scaffolding, M1 to M6.
2. **Life and work.** L1 to L5, A1 to A3, D.
3. **Organs, speed, build.** O, F, updated Windows build, demonstration captures on the healthy body and the gut free-rider run, and a short video if practical (ffmpeg is installed).

Each phase ends with `AgentScripts/viewer-check.ps1` passing in this worktree, captures looked at, and a short entry in section 4.

## 4. Findings and results

### Phase 1: clock, queue, ground (7 Dec)

`viewer-check.ps1` passed: 26/26 EditMode tests, day-1 hash 3de855edbd31c7a0 (unchanged from the baseline), CAPTURE, DARWIN CAPTURE and V6 CAPTURE all PASS, mp4s made, 204.9 s.

**What the kernel actually moves** (M0-reference seed 1, day 2, measured with a console reading the synced DLL). Mean live 3859. Pool changes per tick: mean 1000.5, max 1438. All of them are blood flow (`Engine.Ride`, up to 4 hops a tick), plus Marrow.T to Marrow.B the tick after each burst birth (1672 a day, the same as the burst count). By type per tick: red cells 728, platelets 180, phagocytes 93. Busiest pairs per tick: Lung.B to Arterial 275, Venous to Lung.B 175, Arterial to Kidney.B 65. 36 distinct pairs. About 30% of organ exits reach Lung.B in one tick. A red cell changes pool every 3.6 ticks.

Other kernel counts:

- No `Move` action changes a pool. `Fn.Move` with `OwnPool` is pump, breath or muscle work, so tissue cells never relocate.
- Per day: 90 births, 1672 burst births, 803 deaths.
- A birth reused a slot freed by a death in the same tick 46 times a day.
- A daughter is never born and moved in the same tick.
- Differentiation events: 0 on day 1, on day 2 and in E03.

**Causes of floating, obstacle crossing and teleports in the old viewer.** Probe of 10 s at each speed (counts are over the 10 s):

| Speed | Pool changes | Snapped, target more than 70 u away | Snapped after a 2.5 s timeout | Mean jump | Rider-frames over dry ground | Ground walkers more than 0.6 above ground |
|---|---|---|---|---|---|---|
| 1 tick/s | 8473 | 3904 | 1790 | 98.7 u | 5868 | 0 |
| 15 tick/s | 127743 | 41281 | 12 | 122.8 u | 2360 | 121 |
| 60 tick/s | 580116 | 187169 | 29 | 123.2 u | 186752 | 155 |

What caused these, in the code:

- **Teleports**: straight 3D interpolation between compartment centres, with a far-distance snap and a timeout snap. Travel speed was 18 x sqrt(tick rate). Nearly every red-cell ride produced a snap or a straight line across tissue.
- **Obstacle crossing**: the interpolation was clamped only from below, so creatures crossed grooves and tissue.
- **Floating**: swimmers were placed at the fluid surface minus 0.03, so the whole body sat on the opaque surface, and a shader bob was added on top. Ground walkers interpolating between grooves rose above the ground.
- **Sliding feet**: the gait phase was driven by time, not by distance travelled.
- **Wandering tissue**: tissue cells had an idle wander offset of up to 0.45 and turned their heads while idle.
- **Slot reuse** was harmless: uid checks already respawned the creature.
- **Differentiation** never occurs in the runs measured.

**What was changed** (all in `Viewer/`):

- **Clock (P1–P3)**, `Playback.cs` and `SimHost`:
  - Speed table, configurable: x0.05, x0.1, x0.25, x0.5, x1, x4, x15, x60, x240, max. Default x0.25.
  - Fractional speeds accumulate.
  - The animation clock always runs in real time. Action durations come from the interval between ticks (`Playback.ActionSeconds`), never from the speed.
  - Single step (N or `.`) waits until the previous step's transitions have finished (`AnimQueue.TransitionsBusy`) and does not fast-forward them.
  - Under pause, transitions already playing finish and idle life continues. Nothing new starts, because no tick arrives.
  - Keys: 1–9 and 0 pick a speed; `-` and `=` step one speed slower or faster.
- **Queue (P4, P5)**, `AnimQueue.cs`:
  - Each creature holds at most one pending entry per kind (9 kinds, in the brief's priority order). A newer entry of the same kind merges into the old one, so the bound is 9 x slots.
  - Transitions (birth, division, differentiation, death, movement) play one after another for each creature. Gestures run in parallel with them.
  - At x0.05 to x1 every event plays in full.
  - Above x1, gestures that cannot start at once are dropped. Several relocations merge into one trip to the newest kernel pool, and durations shorten.
  - `Reconcile()` snaps the shown state to the kernel at any moment. It is used for advances, restarts and the end of a flat-out run.
  - Interface for phase 2: `IAnimPresenter.Present(slot, kind, data, tier, tps)`, implemented by `CreaturePopulation`.
  - Births, deaths, pool changes, actions and skipped specialist work all go through the queue. A daughter is shown being born at her mother's side, then relocates as a separate transition (P5). Deaths retire at once, as a corpse, so the shown set always equals the kernel's.
- **Ground (M1–M6)**, `RouteGraph.cs`:
  - One shared graph of next hops over the kernel's own connections: organ T, B and E; arterial to systemic organ B; systemic organ B to venous; venous to Lung.B, through the heart chamber; Lung.B to arterial.
  - Routes are made of legs along the real channel curves: capillary loops, arterial and venous branches, a chamber groove V0 to A0 baked into the layout, and short connectors. 196 canonical routes are cached. Building a route is an allocation-free walk over at most 24 legs.
  - Each creature has a deterministic home place in its pool:
    - blood: on a loop or branch
    - tissue: an anchor off the grooves
    - vessel lining: on the loop bank
    - exterior: in the pocket
  - Positioning:
    - Walkers stand on the terrain (foot offset from the mesh's lowest point), pitch to the slope, turn at up to 240 degrees a second, and take their gait phase from distance travelled.
    - Swimmers sit inside the fluid: body centre at the surface minus 0.55 x body height, never below the floor. They use the swim gait.
    - Fixed tissue cells do not wander.
  - Relocation hierarchy (`RelocKind`), chosen per move:
    - walk, at 2 u/s
    - run, at 5.5 to 9 u/s
    - channel ride, speed set by the time to the next tick and capped by tier
    - migrate (developmental, after a birth)
    - dissolve and reform as emissive motes, only when there is no route or the walk would take more than 3.5 s
  - Snaps are counted by cause (spawn, reconcile, dissolve, unexplained), with a detector for any frame jump the move speed cannot explain.

**Verification.** EditMode tests in `Tests/V6Tests.cs`:

- speed table
- animation clock independent of sim speed
- single step waits
- queue bounded after a max-speed burst, with the shown set equal to the kernel's
- a route exists for every kernel connection, and every route point lies in fluid or in an allowed region
- feet on the ground, swimmers in the fluid, fixed cells stay put, and no unexplained jumps at x0.25, x1, x15 and x60

`Editor/V6Capture.cs` (also step 6b of `viewer-check.ps1`) writes these to `out/viewer/v6/`:

- `follow_red_sheet.png` and `video_red/`
- `follow_walker_sheet.png` and `video_walker/`
- `side_channel.png`, `side_tissue.png` and `side_walker.png`
- `v6_figures.txt`
- mp4s, when ffmpeg is present

Figures from the final `viewer-check` run (a day-2 world, 3689 live). The max-speed numbers move by a few percent between runs, because max is limited by wall-clock time.

- **x1**: 836 pool changes per tick, all shown as channel rides. 0 unexplained jumps, 0 dissolves.
- **Max speed** (2806 ticks in 120 frames): 2.6 relocations started per tick. 112.8 pool changes per tick merged into a later trip. 32.6 gestures dropped per tick. 0 unexplained jumps, 0 dissolves.
- **Queue**: high-water mark 4805 entries against 3689 live (bound 9 x slots).
- **Visual update**: mean 5.29 ms, max 7.61 ms, at 3689 creatures.
- **Side views**: a tissue cell's lowest mesh point equals the ground (5.54). A red cell's centre is at 3.63, between the channel floor (3.29) and the fluid surface (4.06).
- **Follows at x0.25**:
  - The red cell goes from the venous trunk, through the heart chamber groove, into the lung loop over 4 ticks.
  - The walker is a burst-born phagocyte: it climbs over the marrow bank on foot (Migrate), then swims into the marrow capillary.

**Not done, or uncertain:**

- Ground walking is rare because the kernel never moves tissue cells. In this run the only walks are daughters settling after births or marrow releases, about 0.02 a tick. Most of what moves is blood.
- Burst siblings released together walk the same route and bunch up.
- At max speed, the stream of riders is representative, not complete: about 2.5 trips start per tick, against about 114 pool changes per tick. Merged riders lag the kernel until the next reconcile.
- Spawns at max speed (about 2700 over 2800 ticks) are births whose mother was not visible or had died. They appear at their home place and grow in.
- Differentiation could not be seen, because the kernel produced none.

### Phase 2: life and work (7 Dec)

**Entry points.** `Activity.cs` (`ActivityTable`: type and rule to primitive, substance and signal colours; `Effects`: the pooled particle ring, cap 2046), `CreaturePopulation` (births, bursts, deaths, emission), `CreatureRenderer.DeathLook` and the shader (`_P4`, per-cause death, divide waist, contraction strength), `CreatureInspector` ("animation" line), `Editor/V6LifeCapture.cs` (step 6c of `viewer-check.ps1`), `Tests/V6LifeTests.cs` (7 tests).

**Lifecycle.**

- L1 division: the daughter buds from the real mother (`Observer` Birth, `Other` = mother), the mother waists and elongates, the bud separates and walks or swims to her own hashed home in the same region (`RouteGraph.Settle`, nearest of 12 candidates). At x1 and below every birth shows its mother; at fast tiers spawn-at-home stays.
- L2 burst: BurstBirth litters bud at golden-angle offsets with staggered departures (0.55 s apart at x0.25); walkers on foot legs are spaced sideways.
- L3 growth: body size follows `BodyPermille` = min(BodyAA, BodyFA) against the design body, clamped 0.55 to 1.15. The age-based scale was removed.
- L4 differentiation: cross-blend morph keeping the same instance. Exercised only with a constructed event (test), because the kernel produces none.
- L5 death: a distinct collapse per kernel `Cause` (11 sequences, test), pallor and tint by cause, remains lifeless and unselectable, then dissolve (2.5 to 5.5 s at x1). A platelet that dies by Injury in the Skin blood pool stays as a flattened plug for 9 s.

**Activities (A1 to A3), all from the fired rule (`Obs.LastRule`) and its definition unless stated.**

- Absorb and Release: substance motes coloured by substance, from the rule's source to its target (own pool, paired pool, exterior or a named compartment). Count from the rule quantum.
- Red cells and platelets (no rules): O2 motes from the change of `World.Inv[O2]` between ticks (passive `Engine.Exchange`), in when it rises, out when it falls.
- Neuron: Connect rules send NeuralDrive sparks towards the target compartment (Lung or Heart).
- Heart: Move on its own pool is a contraction; its strength is `World.PumpWorkPrev` against the highest seen.
- Gut lining: export rules 230 to 233 send glucose, amino-acid and fat motes into the blood; the belly swells with Inv Glucose + AA + FA.
- Fat: Store with a glycogen or fat output is shown as storing, otherwise mobilising; body plumpness from StoredFat.
- Phagocytes: Defend with pathogen present in the pool draws dark motes in.
- Every rule of the adult types maps to a primitive (246 rules, 0 unmapped). The inspector says "simulated: <rule>" or "idle (cosmetic)".

**Darwinian visibility (D).** A free rider sends no export particles while reference neighbours do (test: 102 against 0). Hoarding shows as a swollen belly, reproduction as a brood glow (children / 6), damage and crowding through the existing mood.

**Captures** in `out/viewer/v6/life/`: a sheet, a frame folder and a text per sequence, mp4s at 15 fps (12 this run): division, burst, redcell_o2, heart, neuron, death_age, death_removed, wound_platelets, death_injury, infection_phagocyte, gut_pair, death_energy; stills fat_high, fat_low, gutrun_day01/08/16 (gut, heart, body); `life_figures.txt`.

Figures from the final `viewer-check` run (passed, 33/33 EditMode tests):

- Division: Skin mother uid 2785, daughter uid 4044, tick 1484. Burst: progenitor uid 2992 (ProgPlatelet1), 8 platelets, tick 1520.
- Deaths seen: Age (red cell), Removed (S05 skin), Injury (S05 bleed-out), Energy (E02 fat cell, tick 24802); the S05 platelet plug at tick 125.
- Visual update 4.55 ms at 3378 creatures (x0.25, particles alive 105); max speed 6.81 ms (v6), 4.27 ms at 3083 with the lineage overlay.
- Particles at max speed (test): emitted 74718, overwritten 37776, most drawn 2046.
- E02 free-rider run without the overlay: day 1 gut reference 9 / free 21, export bursts in 6 s 22, mean StoredFat 770457, PumpWorkPrev 15; day 8 0 / 31, exports 0, StoredFat 434863, pump 22; day 16 0 / 33, exports 0, StoredFat 130213 (13 fat cells left), pump 15, fat_low StoredFat 0; body dies at tick 25920.

**Not done, or uncertain:**

- The gut pair at tick 151 shows only 2 export bursts from the reference in 24 s at x0.25 (free rider 0). The difference is true but faint in the sheet; the day-1 versus day-8 export counts carry the story better.
- In the burst sheet the platelet daughters are small at the chosen distance; the shedding reads mainly from the sparks and the departing litter.
- Only 4 of 11 death causes occur in the reachable runs; the other 7 are shown only in the test.
- Plug and bleed-out are told apart by type and pool, not by cause.
- "Heart weakening": PumpWorkPrev goes 15, 22, 15 over the run, so the late heart beats weaker than its peak but not weaker than day 1.

### Phase 3: organs, speed, build (7 Dec)

**Phase-2 fixes.**

- Division: the mother no longer stretches or pinches her own mesh (that tore the head into a V). She swells smoothly; the flank facing the bud (`CreaturePopulation.BudDir`) rounds out, with the head and face masked out; the daughter grows there as a small creature and walks off.
- Gut pair: a per-creature record of specialist work (`CreaturePopulation.Generous`: each fired specialist rule counts 1, each `Observer.SkippedSpec` 0, running average) drives a posture: generous creatures stand tall, open-handed; free riders hunch with their arms round the belly. The belly itself swells with the creature's own Inv glucose + amino acids + fatty acids. The capture now picks a pair with a record (reference 1.00, free rider 0.00) and plays it at x1.
- Red cell: the capture scans flat out for a red cell that goes venous, lung, arterial, organ within 30 ticks, replays the world and follows it.

**Organs (O).** `OrganLife.cs`: each organ's activity is a pure function of named kernel values, sampled once a tick and eased (rise 2.5, fall 0.8 per second). `OrganShapes.Static` gives each organ its own relief, baked into the terrain (creatures stand on it); `CellViewFlesh.shader` adds the organ's palette, pattern and the activity motion and glow; `LivingLandscape.Character` gives each face its character.

| Organ | Look | Driven by |
|---|---|---|
| Heart | crimson knot of spiral bands, squeezes inward on each beat; clenched brow | `PumpWorkPrev` against the highest seen; falter (weaker, stuttering beat, tired lids) from the count of heart muscle cells below half their design ATP, as a share of the heart region's residents |
| Lungs | two pink lobes either side of a deep cleft, alveolar dimples; twin gentle faces | lobes inflate with `BreathWorkPrev` against the highest seen |
| Gut | ochre ringed folds round a wide mouth pit | mouth works with lumen glucose + amino acids + fatty acids (`PoolAmt`, Gut.E); folds glow inward with the share of gut cells exporting (Transport) this tick |
| Brain | lilac high dome of folds; heavy-lidded face | pulses run along the folds and the eyes brighten with the share of neurons firing Connect / Signal |
| Liver | dark brown lobe of nodules; busy brows | nodules light yellow (glycogen stored), green (released), violet (urea made), by the share of liver cells whose rule does each (from the rule's recipe) |
| Kidneys | plum twin beans with pores; twin focused faces | flow glow through the pores with the share of tubule cells transporting |
| Fat | buttery round dome of sacs; sleepy smile when full, smaller and worried when empty | dome height and colour from total `StoredFat` in fat cells against the design total |
| Marrow | bone ridges round a sunken nest; warm face | the nest glows on births in the marrow this tick (`CBornTick`) |
| Skin | layered rim; set brow, worried when damaged | inflamed flush with `Sig.Damage` in Skin.T against `Budget.BreachDamageLevel` |
| Pancreas | pale gold lobules | glow with `Sig.Insulin` in Pancreas.B against the highest seen |
| Muscle | red band of parallel bundles | bundles bunch with `World.WorkPrev` (Move work) of the region |
| Lymph | bluish knotted nodes; watchful face | brightness with residents against design count |

Placenta: not in the adult graph, skipped.

**Performance (F).** View-cone culling in `CreatureRenderer.Fill` (off-screen creatures skip look, matrix and parameter work; they still count as living), far-detail creatures (beyond `LodDistance` 55) get no face animation, particles only within 55 (`FxRange`). Pooling and caps as before. CPU time per frame (visual update + render submission) at x1, 3169 creatures, effects on: in the final `viewer-check` run, close view (gut at 26 units) 6.17 ms before, 5.63 ms after (678 culled, visual update 4.64 to 4.03 ms); overview 6.12 ms before, 5.87 ms after. An earlier run gave 8.98 to 6.47 ms close; the render-submission share varies between runs. All well within a 60 fps frame (16.7 ms). GPU time is not measured in batch mode.

**Captures** in `out/viewer/v6/final/`: `organ_<Name>.png` (12), `overview.png`, `organ_values.txt`; `heart_beat_sheet.png`, `lung_breath_sheet.png` (+ .txt); `fat_high.png`, `fat_low.png`, `heart_before.png`, `heart_failure.png`; the corrected `division`, `gut_pair`, `redcell_o2` sheets and mp4s; `tour.mp4` (about 57 s at x0.25 / x1: overview, a division and the daughter's walk home, brain, gut, heart, lungs, liver, kidneys, fat, marrow) and `freerider.mp4` (gut, fat and heart at days 1, 8 and 16, and the heart at death); `final_figures.txt`.

E02 free-rider figures: fat total 19.26 M of 20 M on day 1, 10.87 M on day 8, 1.69 M on day 16 (shown 0.96, 0.54, 0.08); `PumpWorkPrev` 15, 15, 18, then 11 at death (tick 25872, all neurons dead); no heart muscle below half its design ATP at any stage, so the heart never falters in this run.

**What changed for the watcher**

- Organs: each now has its own shape, colour and face; watch the heart squeeze, the lung lobes rise and fall, the gut mouth work, the brain folds pulse, liver nodules light in three colours.
- Fat mound: shrinks and greys as the body's fat drains (E02-spec0).
- Gut lining in E02: generous creatures stand open-handed, free riders hunch; bellies are fuller on creatures holding more.
- Division: the mother swells on one flank and the daughter steps out of it.
- Off-screen creatures are not animated; nothing to press. Keys are unchanged.

**Not done, or uncertain:**

- On the fat mound the capillary loop fluid can show jagged edges where the dome moves (motion capped at 0.8 units).
- Kidneys and marrow read less clearly than the others at gallery distance; twin faces and colour carry them.
- Heart falter never triggers in the reachable runs (the body dies of neurons first), so it is shown only by the formula and tests.
- Organ motion (lung inflation, fat dome, muscle bunching) moves the drawn ground by up to about 2 units, while creatures stand on the static relief; small floats or sinks are possible on those mounds.
- Frame time is CPU-side only.

## 5. Telemetry wanted from the simulation session

(Agent: one line per item: what the viewer cannot show truthfully today, and the smallest kernel observation that would allow it.)

- **Multi-hop rides.** The pools a cell passes through within one tick (up to 4 hops in `Engine.Ride`) are not observable; only the start and end pools are. The viewer infers the path from the graph. Smallest addition: a per-cell hop count, or the list of pools visited in the last tick.
- **Choice of organ.** The arterial-to-organ choice in `NextBloodPool` is random, so the viewer cannot know ahead of time which organ a rider is heading for. That is harmless now. A per-cell "next pool" would only be needed for anticipatory animation.
- **Ground locomotion.** Tissue cells never change pool through their own action. If walking between tissues is meant to exist (for example migrating immune cells), the kernel would need a locomotion action. The viewer shows none on its own.
- **Differentiation.** No `Differentiation` observer events occur in M0-reference or E03. The morph transition is implemented, but nothing triggers it in these runs. Platelet activation is not configured (`ActivateOnSignal` 0), so the platelet path that would differentiate never fires.
- **More than one action per tick.** `Observer` keeps only the last rule per cell per tick, so a cell that absorbs and then exports shows only the export. Smallest addition: a per-cell bitmask of the Fns fired this tick.
- **Amounts moved.** The amount an action moved is not observed; particle counts come from the rule quantum. Smallest addition: the amount of the last action.
- **Plug versus bleed-out.** `DefenseClot` (platelet used in the plug) and bleeding through the breach both record `Cause.Injury`. Smallest addition: a separate cause (for example `Clot`) for platelets consumed in a plug.
- **Death causes.** Oxygen, Nutrition, Hydration, Waste, Integrity and Pathogen deaths did not occur in M0, S05, S06 or E02; their sequences exist but have not been seen in a run.
- **Glia tending neurons.** Glia rules are metabolic; `GliaExportLactate` is rarely the last rule, so support to neurons cannot be told apart from glia metabolism.
- **Organ throughput.** Liver, kidney, gut-export and brain activity are shares of cells whose last rule this tick was of a kind, not amounts processed; a cell doing two kinds in a tick shows one. Smallest addition: per-compartment per-tick sums by Fn (or by rule) of the amounts moved.
- **Kidney filtration.** The urine side and the amounts filtered are not observed; the pores glow with tubule Transport only. Smallest addition: per-tick amounts moved to the kidney exterior pool.
- **Lymph traffic.** Lymphocyte arrivals and departures per tick are not summarised; the lymph node shows residents against design. Smallest addition: per-compartment arrivals and departures per tick.
- **Crowding.** The Crowding signal is read by rules but not observed per cell, so crowding pressure cannot be shown apart from general mood.

## 6. Acceptance (owner)

Walkers walk on the terrain. Circulating creatures follow connected channels. Nobody crosses unrelated terrain. Fixed tissue cells stay put. Division reads as reproduction. Death and differentiation have meaningful transitions. Specialist activities can be told apart. Every major organ has its own look and personality, and its activity follows real state. Lineage competition is understandable by watching. Playback can be slowed enough to watch individuals, with natural animation between ticks. Large relocations have understandable transitions; birth and differentiation are not mistaken for teleports; unexplained appearances and disappearances are gone. Pause, step and speed changes work. Animation queues stay bounded at high speed. Responsive at adult populations. The simulation is unchanged by the viewer. The Unity scene is actually opened and tested, with screenshots and, if practical, a short video of walking, division, specialist activities and organ animations.
