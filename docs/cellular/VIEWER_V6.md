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

(Agent: causes found, what was changed, how it was verified, figures, what is not done.)

## 5. Telemetry wanted from the simulation session

(Agent: one line per item: what the viewer cannot show truthfully today, and the smallest kernel observation that would allow it.)

## 6. Acceptance (owner)

Walkers walk on the terrain. Circulating creatures follow connected channels. Nobody crosses unrelated terrain. Fixed tissue cells stay put. Division reads as reproduction. Death and differentiation have meaningful transitions. Specialist activities can be told apart. Every major organ has its own look and personality, and its activity follows real state. Lineage competition is understandable by watching. Playback can be slowed enough to watch individuals, with natural animation between ticks. Large relocations have understandable transitions; birth and differentiation are not mistaken for teleports; unexplained appearances and disappearances are gone. Pause, step and speed changes work. Animation queues stay bounded at high speed. Responsive at adult populations. The simulation is unchanged by the viewer. The Unity scene is actually opened and tested, with screenshots and, if practical, a short video of walking, division, specialist activities and organ animations.
