# Cellular Life: decisions

Owner decisions D1 to D16 are in `MVP_PLAN.md` section 3. This file records the decisions taken during the run (master = M, agents by letter), one line of reasoning each. Thresholds and frozen interfaces change only by an entry here that says why.

| # | When | By | Decision | Why |
|---|---|---|---|---|
| R1 | P0 | M | Run started 7 Dec 2026 08:34 local; hard stop 20:34 | 12-hour budget from the plan |
| R2 | P0 | M | Work first started on `unity/cellular-life` in logistics-rts-sim (worktree `wt-cell`, commits af57a0cb, c6388cad; never pushed) | Plan section 4 as written |
| R3 | P0 | M | No portal vein; digestive enzymes not modelled (food arrives as glucose, amino acids, fatty acids, water, mineral) | Plan section 5, recorded as required |
| R4 | P0 | M | First push attempt (to logistics-rts-sim) was refused by the session's permission classifier; not retried by workaround | Safety rules forbid working around a denial |
| R5 | P0 | owner | Work moved to new repo `cellgame` (github.com/Joesalmon1985/cellgame); branch `cellular-life` from `main`; amendment note added at the top of `MVP_PLAN.md` | Owner instruction at about 08:38 |
| R6 | P0 | M | `cellgame` was empty, so `main` got one initial commit (README, `.gitignore`) to branch from; guard base is `main` | A branch from `main` needs a commit on `main` |
| R7 | P0 | M | Kernel agent K, started in logistics-rts-sim worktree `wt-cell-k`, is moved to `cellgame-k` (branch `cell/kernel`) and carries its files over | Keep all cell work in the new repo from P1 on |
| R8 | P0 | M | Pushing to `cellgame` works; `main` and `cellular-life` pushed at 65f3075. Checkpoints are pushed after verification (D11) | Owner named this remote |
| R9 | P0 | M | Earlier log times 08:47 and 08:55 were estimates, not clock readings; corrected to 08:36 and about 08:38 | Log must be accurate |
| K1 | P1 | K | Matter unit = molar mass; recipes are real stoichiometry (glucose, palmitate as fatty acid, alanine as amino acid); glycogen = one glucosyl unit (162); stored fat = one stored fatty acid (no glycerol) | Recipes then balance by construction and a static test can check them |
| K2 | P1 | K | A cell's body is two slots, BodyAA and BodyFA, counted under AminoAcid and FattyAcid in the ledger | Growth, division and death conserve matter with no special case |
| K3 | P1 | K | Three pools per compartment (blood, tissue, exterior); concentration = amount / fixed budget volume; water is a substance (its concentration is hydration) | Integer, flat, and lumen/maternal supply stay inside the accounted world |
| K4 | P1 | K | Passive exchange: cell-pool for O2, CO2, water, urea, lactate; capillary-tissue for every dissolved substance, rate scaled by vessel-lining count. Glucose, amino acids, fatty acids, mineral enter cells only by Absorb | Vessel lining acts as a conductance (cheap); the cell economy stays active where it matters |
| K5 | P1 | K | Organ flow share = VesselShare x vessel count / design (capped at 2x), normalised; an organ with no vessel lining gets no flow and no exchange | Makes "remove vessel lining -> that organ starves" mechanical |
| K6 | P1 | K | Cardiac output = mean pump Move work over 4 ticks x FlowPerHeartWork; ventilation G = mean breathing work x gas-surface cells x AirConductance; Air pulls Lung capillary O2 toward AirO2Conc x air O2 % | Cell-driven per plan; the 4-tick mean lets a pump spend some ticks metabolising (one action per tick) |
| K7 | P1 | K | Blood circuit about 10 ticks at rest (blood 5,000, output 500/tick); substeps when outflow exceeds a pool's volume | Real circuit is about 1 minute; per-pool residence below one tick is not representable without substeps; compression recorded |
| K8 | P1 | K | Light cells (red cells, platelets in transit) have no upkeep, no needs, no metabolism; they ride flow by an outflow accumulator; the arterial branch is drawn by the seeded RNG weighted by flow | D14; keeps 2,417 cells cheap (bench 4.2 s / 30 days) |
| K9 | P1 | K | Role.Circulating lets rule cells (phagocytes) ride flow; a light type can turn into a rule type when a pool signal reaches a level (platelet activation), counted as differentiation | Gives agent D a mechanism without breaking D14 |
| K10 | P1 | K | Needs: energy = upkeep unpaid; oxygen, hydration, waste by cell thresholds; nutrition = body below a share of design (body wears by TurnoverAAPerDay); integrity = pool Damage signal. Damage per critical need per tick; 2/tick recovery; 1,000 = death with the first critical need as cause | Every need computed from real quantities (plan section 5) |
| K11 | P1 | K | A dead cell's inventory and body return to its pool; its glycogen and stored fat stay in the pool as debris; its ATP becomes heat | Conserves matter without inventing recipes at death |
| K12 | P1 | K | Rule AtpCost is per action, not per quantum; recipe ATP is per application on top | Simple and predictable for budget authors |
| K13 | P1 | K | Differentiate Burst n makes n daughters of the target type from the mother's gathered body (stands for amplifying divisions); Burst 0 = the cell changes type | Needed: 642 blood cells per day from 13 progenitors (plan section 5 example) |
| K14 | P1 | K | Crowding = cells in a tissue pool / Capacity; blood and exterior pools always read 1000 | No growth in transit; local stand-in for contact inhibition |
| K15 | P1 | K | Seventh signal channel Demand (set by exertion events in a tissue pool); Insulin and Epo are blood-borne | Exertion needs a local signal; plan said "about six" |
| K16 | P1 | K | Water 5,000 per volume unit; diet water 30 M/day, skin loss 15 M/day, urine 39.5 M/day; metabolic water 24.5 M/day is large relative to intake | Energy scale fixes metabolic water; water turnover about 20 %/day is a compression |
| K17 | P1 | K | Diet constants equal the paper requirement of the fuel mixes; no anaerobic or lactate share at rest (lactate 0 on paper) | Budget balances exactly at rest; exertion adds lactate |
| K18 | P1 | K | Organism death criteria: all neurons dead, all pumps dead (only if present at tick 0), living rule cells below 50 % of tick 0; run stops at that day's end | Plan section 5, with a concrete share |
| K19 | P1 | K | Registry by attribute + reflection, sorted by id; per-agent id ranges in INTERFACES.md; duplicate ids fail | Parallel agents never edit a shared list |
| K20 | P1 | K | World builders are registry entries ([Fixture]); kernel placeholder fixture 90 for bench and health run only; adult fixture id 1 belongs to agent I | Runner selects fixtures without edits; placeholder never counts as biology |
| K21 | P1 | K | Scenario events are a pure function of the tick (start, period, end); a scenario has no state; checkpoints do not store it | Checkpoint continuation stays exact |
| K22 | P1 | K | Clamps (PoolClamp, SignalClamp) and the dish feed live only in Cell.Tests and move matter through ledger entries Clamp / TestDish | Static tests can forbid them in Cell.Sim; ledgers still balance in clamped tests |
| K23 | P1 | K | Acceptance normal bands are ratios to the same run's day-0 values (glucose 50-300 %, arterial O2 at least 50 %, urea at most 500 %, body water 90-110 %) | The plan named bands but no numbers; ratios survive budget tuning without becoming moving targets |
| K24 | P1 | K | Fixture cells act from the first tick (born tick -1); cells born by Divide/Differentiate start acting the next tick | Avoids a lost first tick and same-tick chains of births |
| K25 | P1 | K | Placeholder generic cell upkeep 10 ATP/tick, metabolising glucose only; placeholder light cells do not age | The bench keeps 3,000 cells working for 30 days; labelled throughput only |
| K26 | P1 | K | Rule order lesson: an always-true work rule (Contract) must come after rare upkeep rules (absorb when low, rebuild body) or the cell dies of nutrition | Observed in the placeholder pump; recorded for loop agents |
| K27 | P1 | K | S04 0 % control: neurons dead within 30 ticks (plan: 10 minutes) | One circuit takes about 10 ticks (K7), so arterial O2 takes several ticks to clear; intent (death in minutes) kept |
| A1 | P2 | A | Neurons burn lactate that glia make from glucose (glia rules 140-144, neuron rules 120-121); neuron VolLactate 0 | The paper energy route for the brain; a passive lactate volume leaked absorbed lactate back out and starved neurons |
| A2 | P2 | A | Satellite glia: Brain 5, Heart 1, Lung 1 | Heart and Lung blood bring about 40 lactate/tick against the 87 their neuron needs |
| A3 | P2 | A | Blood 5,300: Arterial 700, Venous 270, Lung 2,000, Brain 600 (share 300, CapRate 1024), Heart 500 (share 150, CapRate 1024) | Capillary-tissue exchange (K4) needs volume and flow share to carry the designed brain and heart O2; CO2 leaves the lung in proportion to its capillary volume |
| A4 | P2 | A | AirConductance 1900, AirO2Conc 60; red cell VolO2 6, VolCO2 30 | Brain/heart/lung O2 within 20 % of design, C4a met at 60 % air and C4b at 0 % within 30 ticks; larger red-cell VolO2 stores enough O2 to break C4b |
| A5 | P2 | A | Reflex path: brain neurons sense paired blood O2/CO2 and write Neural drive into the Lung pool; the Lung neuron relays to the Heart pool above RelayLevel 260 (relay 64 cannot self-sustain) | One rule action per tick and at most two conditions; drive must die out when sensing stops |
| A6 | P2 | A | Driven work quanta: heart 15 to 24, breathing 10 to 16 when Neural drive >= 60 | Gives at least 20 % rise under drive (C4a) |
| A7 | P2 | A | Neuron O2Crit 1750, CO2Crit 18000 | At 0 % air all neurons die within 30 ticks while 60 % air kills none |
| A8 | P2 | A | Gas tests use a breathing stand-in (test type 213, B's skeletal-muscle budget) until B adds GasRules.BreatheDriven/BreatheRest to type 13 | A must not edit B's files |
| A9 | P2 | A | Gas fixtures give blood cells a random start progress (SpreadBloodCells, world generator) | A synchronised first circuit drops arterial O2 below 50 % on a third of resting ticks; suggested for FixtureBuilder |
| A10 | P2 | A | Red-cell removal: arterial fall met; "oxygen deaths follow" and "other organs' O2 falls" recorded as blockers (ignored tests) | Plasma carries O2 at the concentration K4 delivery needs, so red cells are not essential (98 % of control); needs a core change, see LOOP_A_GAS.md |
