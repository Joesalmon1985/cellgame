# Cellular Life: results

Run of 7 Dec 2026, 08:34 to 20:34, master agent plus Opus sub-agents, on branch `cellular-life` of `cellgame`. Authority: `MVP_PLAN.md`. Every number below comes from a run or test that actually happened on the final head; where one did not run, this file says so.

<!-- FINAL-SECTIONS -->

## Outstanding cell types

The model has 19 working adult types (MVP_PLAN section 5) and 5 embryo-only types. The owner's brief is not in the repository, so this list is reconstructed from the brief's families, not copied from it. Each is absent, with no stub:

- **Bone and cartilage:** osteoblast, osteoclast, osteocyte, chondrocyte.
- **Muscle:** smooth muscle (gut, vessel, airway), cardiac pacemaker and conduction cells, muscle satellite (stem) cells.
- **Endocrine:** pancreatic alpha cell (glucagon), thyroid follicular cell, adrenal cortex and medulla cells, pituitary cells, enteroendocrine cells.
- **Liver and gut detail:** Kupffer cell, stellate cell, bile duct cell, goblet cell, Paneth cell, intestinal crypt stem cell, gastric parietal and chief cells.
- **Kidney detail:** podocyte, collecting duct cell, juxtaglomerular (renin) cell.
- **Lung detail:** type II pneumocyte (surfactant), ciliated airway cell, club cell.
- **Skin detail:** basal (stem) keratinocyte, melanocyte, Langerhans cell, sweat gland and sebaceous cells.
- **Immune detail:** the B / T / NK split of lymphocytes, plasma cell, dendritic cell, mast cell, eosinophil, basophil, resident macrophage, megakaryocyte.
- **Nerve detail:** the astrocyte / oligodendrocyte / microglia split of glia, Schwann cell, sensory receptor cells.
- **Other:** pericyte, lymphatic endothelium, mesenchymal stem cell, fat progenitor, germ cells and their supporting cells.

## Needs that are not live

Six needs exist in the data model but are held in range rather than computed: **temperature, acidity, minerals, construction materials, attachment, regulatory signalling.**
- Mineral is conserved as one lumped substance, but no cell dies of its lack or excess.
- Heat is the sink of the energy ledger, not a body temperature.

The live needs are energy, oxygen, nutrition, hydration, waste and integrity.

## Abstractions and compressions

- **Time:** 1 tick is 1 minute. Lifespans are compressed about tenfold: red cell 12 days, platelet and phagocyte 1 day, gut lining half a day, skin 3 days.
- **Space:** 2 blood trunks and 12 organs, each with a blood pool, a tissue pool and, where relevant, an outside pool. There is no portal vein, and digestion is not modelled: food arrives as glucose, amino acids, fatty acids, water and mineral (R3).
- **Scale:** 3,000 cells stand for a body. Throughput per cell is set by a per-type quantum in the budget, not by the count.
- **Bursts:** one differentiation can make n daughters, standing for amplifying divisions in the marrow (K13, C5).
- **Ketone bodies:** these are not a substance. Fat burnt to "ketone" makes lactate, which then stands for ketone bodies (B13, R15, G3, G16).
- **Exertion lactate:** a muscle contraction on Demand also runs glycolysis as a by-product recipe, using the one core change allowed for this (R32, G25, G26).
- **Behaviour is a fixed, hand-written rule table per type.** Nothing in this run is learned or evolved.
- **Signals:** 7 channels with decay; they are not conserved.
  - The adult reuses the Morphogen channel for the lymphocyte help signal (H11). The help signal is sent to Skin directly, because Skin is the only pathogen entry.
- **Infection:** pathogen load is a number in a pool, not a set of cells.
- **Neural control:**
  - The heart's motor neuron sits in the Lung compartment (R23).
  - The vessel lining sends the exertion drive (R26).
