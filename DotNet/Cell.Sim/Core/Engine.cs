using System;

namespace Cell.Sim
{
    /// <summary>A rule compiled for one type (quantum resolved, target compartment resolved to a local index).</summary>
    public struct CRule
    {
        public Fn Fn; public int NCond;
        public Op Op0, Op1; public byte I0, I1; public Cmp C0, C1; public int V0, V1;
        public int Slot, Quantum, AtpCost, Channel, TargetType, Burst, TargetLocal;
        public Target Target; public Recipe Recipe;
        public Recipe ByRecipe; public int ByQuantum;   // R32 (G25): by-product of own-pool Move work; null = none
        public int Id; public bool Spec;                 // V1: rule id; specialist work under evolution (EvoConfig.SpecialistRules)

        public static CRule Compile(Rule r, int quantum, World w)
        {
            if (r.Conds.Length > 2) throw new InvalidOperationException("rule " + r.Id + ": at most 2 conditions");
            var c = new CRule
            {
                Id = r.Id, Fn = r.Fn, NCond = r.Conds.Length, Slot = r.Slot, Quantum = quantum > 0 ? quantum : r.Quantum, AtpCost = r.AtpCost,
                Channel = r.Channel, TargetType = r.TargetType, Burst = r.Burst, Target = r.Target, TargetLocal = -1,
            };
            if (r.Conds.Length > 0) { c.Op0 = r.Conds[0].Op; c.I0 = r.Conds[0].Index; c.C0 = r.Conds[0].Cmp; c.V0 = r.Conds[0].Value; }
            if (r.Conds.Length > 1) { c.Op1 = r.Conds[1].Op; c.I1 = r.Conds[1].Index; c.C1 = r.Conds[1].Cmp; c.V1 = r.Conds[1].Value; }
            if (r.Fn == Fn.Metabolise || r.Fn == Fn.Synthesise || r.Fn == Fn.Store) c.Recipe = w.Reg.RecipeById[r.Recipe] ?? throw new InvalidOperationException("rule " + r.Id + ": no recipe " + r.Recipe);
            if (r.ByRecipe > 0)
            {
                if (r.Fn != Fn.Move || r.Target != Target.OwnPool) throw new InvalidOperationException("rule " + r.Id + ": a by-product recipe needs an own-pool Move");
                c.ByRecipe = w.Reg.RecipeById[r.ByRecipe] ?? throw new InvalidOperationException("rule " + r.Id + ": no recipe " + r.ByRecipe);
                c.ByQuantum = r.ByQuantum;
            }
            if (r.Target == Target.Compartment || r.Target == Target.CompartmentBlood)
                c.TargetLocal = r.TargetComp < w.LocalOfComp.Length ? w.LocalOfComp[r.TargetComp] : -1; // -1: compartment absent in this graph -> action unavailable
            if ((r.Fn == Fn.Absorb || r.Fn == Fn.Transport) && r.Slot >= S.PoolCount) throw new InvalidOperationException("rule " + r.Id + ": Absorb/Transport slot must be a pool substance");
            return c;
        }
    }

    public sealed partial class World
    {
        // ---- flow structures ----
        int[] sysLocal;            // local indices of systemic compartments
        long[] sysWeight;          // per tick flow weights
        long[] edgeFlow;           // per tick, per systemic comp
        long[] poolOutflow;        // per pool per tick (total over substeps)
        long[] delta;              // pool delta buffer
        int[] sigDelta;
        long sysWeightTotal;
        long[] capRateNow;         // per compartment, this tick: capillary-tissue rate after vessel scaling (A11)
        public long CardiacOutput; // volume per tick, this tick
        public int Substeps;

        void InitFlow()
        {
            int n = 0; for (int c = 0; c < NC; c++) if (Comps[c].Kind == CompKind.Systemic) n++;
            sysLocal = new int[n]; sysWeight = new long[n]; edgeFlow = new long[n];
            n = 0; for (int c = 0; c < NC; c++) if (Comps[c].Kind == CompKind.Systemic) sysLocal[n++] = c;
            // LC15 (Life world): the placenta is one more branch of the systemic circulation (umbilical arteries -> placental blood ->
            // umbilical vein), last in the list so the adult organs keep their order.
            placentaLocal = Graph == Graph.Life ? LocalOfCompSafe(Budget.CEmbryoOuter) : -1;
            liverLocal = placentaLocal >= 0 ? LocalOfCompSafe(Budget.CLiver) : -1;
            if (placentaLocal >= 0) { Array.Resize(ref sysLocal, n + 1); Array.Resize(ref sysWeight, n + 1); Array.Resize(ref edgeFlow, n + 1); sysLocal[n] = placentaLocal; }
            poolOutflow = new long[NP]; delta = new long[NP * PS]; sigDelta = new int[NP * NSig];
            capRateNow = new long[NC];
        }

        bool HasCirculation => PulmonaryLocal >= 0 && ArterialLocal >= 0 && VenousLocal >= 0;

        /// <summary>One tick (one simulated minute). Scenario events are applied by the caller before Step.</summary>
        public void Step()
        {
            for (int k = 0; k < TestBoundaries.Count; k++) TestBoundaries[k].Apply(this);
            var phys = Reg.Physiology;
            for (int k = 0; k < phys.Count; k++) phys[k].Value.Step(this);

            // cardiac and breathing drive = mean Move work over the last Budget.WorkWindow ticks (cells contract on some ticks, act otherwise on others)
            int slot = Tick % Budget.WorkWindow;
            PumpRing[slot] = PumpWork; BreathRing[slot] = BreathWork; PumpWork = 0; BreathWork = 0;
            int ps = 0, bs = 0; for (int k = 0; k < Budget.WorkWindow; k++) { ps += PumpRing[k]; bs += BreathRing[k]; }
            PumpWorkPrev = ps / Budget.WorkWindow; BreathWorkPrev = bs / Budget.WorkWindow;
            for (int c = 0; c < NC; c++) { WorkPrev[c] = Work[c]; Work[c] = 0; }

            if (HasCirculation) { BloodFlow(); if (Graph != Graph.Life || !CordOpen) AirExchange(); }   // LC16: the fetal lung is fluid-filled until birth
            CapillaryExchange();
            LinkExchange();
            if (Graph == Graph.Life) Umbilical();
            Signals();
            CellPass();
            Tick++;
            CheckOrganism();
        }

        // ---------------- passive: blood flow ----------------
        void BloodFlow()
        {
            long q = (long)PumpWorkPrev * Budget.FlowPerHeartWork;
            CardiacOutput = q;
            Array.Clear(poolOutflow, 0, NP);
            sysWeightTotal = 0;
            for (int k = 0; k < sysLocal.Length; k++)
            {
                var b = Comps[sysLocal[k]].B;
                long w = b.VesselShare * 1000L;
                if (b.DesignVessels > 0) w = w * Math.Min(VesselCount[sysLocal[k]], 2 * b.DesignVessels) / b.DesignVessels;
                if (sysLocal[k] == placentaLocal) w = CordOpen ? Budget.PlacentaVesselShare * 1000L * CordVessels() / Budget.UmbilicalDesignVessels : 0;
                sysWeight[k] = w; sysWeightTotal += w;
            }
            if (q <= 0 || sysWeightTotal <= 0) return;   // LC6: no perfused organ (no vessel lining anywhere), no way out of the arteries
            int pv = 3 * VenousLocal, pl = 3 * PulmonaryLocal, pa = 3 * ArterialLocal;
            for (int k = 0; k < sysLocal.Length; k++) edgeFlow[k] = sysWeightTotal > 0 ? q * sysWeight[k] / sysWeightTotal : 0;
            poolOutflow[pv] = q; poolOutflow[pl] = q;
            long arterialOut = 0; for (int k = 0; k < sysLocal.Length; k++) { arterialOut += edgeFlow[k]; poolOutflow[3 * sysLocal[k]] = edgeFlow[k]; }
            // LC15: the umbilical vein drains into the liver (the placental branch returns through the liver's blood to the veins)
            int kPl = placentaLocal >= 0 ? sysLocal.Length - 1 : -1, pLiver = liverLocal >= 0 ? 3 * liverLocal : -1;
            if (kPl >= 0 && pLiver >= 0) poolOutflow[pLiver] += edgeFlow[kPl];
            poolOutflow[pa] = arterialOut;
            int steps = 1;
            for (int p = 0; p < NP; p += 3) if (poolOutflow[p] > 0 && PoolVol[p] > 0) steps = (int)Math.Max(steps, (poolOutflow[p] + PoolVol[p] - 1) / PoolVol[p]);
            Substeps = steps;
            for (int st = 0; st < steps; st++)
            {
                Array.Clear(delta, 0, delta.Length); Array.Clear(sigDelta, 0, sigDelta.Length);
                Move(pv, pl, q / steps + (st < q % steps ? 1 : 0));
                Move(pl, pa, q / steps + (st < q % steps ? 1 : 0));
                for (int k = 0; k < sysLocal.Length; k++)
                {
                    long f = edgeFlow[k] / steps + (st < edgeFlow[k] % steps ? 1 : 0);
                    Move(pa, 3 * sysLocal[k], f);
                    if (k == kPl && pLiver >= 0) { Move(3 * sysLocal[k], pLiver, f); Move(pLiver, pv, f); }
                    else Move(3 * sysLocal[k], pv, f);
                }
                for (int k = 0; k < delta.Length; k++) PoolAmt[k] += delta[k];
                for (int k = 0; k < sigDelta.Length; k++) PoolSig[k] += sigDelta[k];
            }
        }

        void Move(int from, int to, long flow)
        {
            long vol = PoolVol[from];
            if (flow <= 0 || vol <= 0) return;
            if (flow > vol) flow = vol;
            int fb = from * PS, tb = to * PS;
            for (int s = 0; s < PS; s++)
            {
                long m = PoolAmt[fb + s] * flow / vol;
                delta[fb + s] -= m; delta[tb + s] += m;
            }
            int fs = from * NSig, ts = to * NSig;
            for (int k = 0; k < NSig; k++)
            {
                if (!Sig.BloodBorne(k)) continue;
                int m = (int)(PoolSig[fs + k] * flow / vol);
                sigDelta[fs + k] -= m; sigDelta[ts + k] += m;
            }
        }

        /// <summary>Pick the next blood pool for a light cell leaving pool p.</summary>
        int NextBloodPool(int p)
        {
            int c = p / 3;
            if (c == VenousLocal) return 3 * PulmonaryLocal;
            if (c == PulmonaryLocal) return 3 * ArterialLocal;
            if (c == ArterialLocal)
            {
                if (sysWeightTotal <= 0) return p;
                long r = Rng.NextLong(sysWeightTotal);
                for (int k = 0; k < sysLocal.Length; k++) { r -= sysWeight[k]; if (r < 0) return 3 * sysLocal[k]; }
                return 3 * sysLocal[sysLocal.Length - 1];
            }
            if (c == placentaLocal) return liverLocal >= 0 ? 3 * liverLocal : 3 * VenousLocal;   // LC15: umbilical vein to the liver
            if (Comps[c].Kind == CompKind.Systemic) return 3 * VenousLocal;
            return p;
        }

        // ---------------- passive: breathing (driven by breathing work x gas surface x air O2) ----------------
        void AirExchange()
        {
            int c = PulmonaryLocal, p = 3 * c;
            long g = (long)BreathWorkPrev * GasSurfaceCount[c] * Budget.AirConductance / 1000;
            if (g > 1024) g = 1024;
            if (g <= 0) return;
            long target = PoolVol[p] * Budget.AirO2Conc * AirO2Percent / 100;
            long d = (target - PoolAmt[p * PS + S.O2]) * g / 1024;
            if (d > 0) ExternalIn(Iface.Air, p, S.O2, d); else if (d < 0) ExternalOut(Iface.Air, p, S.O2, -d);
            long co2 = PoolAmt[p * PS + S.CO2] * g / 1024;
            if (co2 > 0) ExternalOut(Iface.Air, p, S.CO2, co2);
        }

        // ---------------- passive: capillary <-> tissue (rate scaled by vessel-lining count) ----------------
        static long Grad(long a, long va, long b, long vb, long rate1024)
        {
            // flux into A toward equal concentration
            long eqA = (a + b) * va / (va + vb);
            return (eqA - a) * rate1024 / 1024;
        }

        void CapillaryExchange()
        {
            for (int c = 0; c < NC; c++)
            {
                var b = Comps[c].B;
                int pb = 3 * c, pt = pb + 1;
                long vb = PoolVol[pb], vt = PoolVol[pt];
                capRateNow[c] = 0;
                if (vb <= 0 || vt <= 0) continue;
                long rate = b.CapRate;
                if (b.DesignVessels > 0) rate = rate * Math.Min(VesselCount[c], 2 * b.DesignVessels) / b.DesignVessels;
                if (c == placentaLocal) rate = CordOpen ? Budget.PlacentaCapRate1024 : 0;   // LC15: villous exchange surface
                if (rate > 1024) rate = 1024;
                if (rate < 0) rate = 0;
                capRateNow[c] = rate;
                if (rate <= 0) continue;
                for (int s = 0; s < PS; s++)
                {
                    if (s == S.Glycogen || s == S.StoredFat) continue;
                    // A11 (R14, supersedes K4 in part): plasma carries little dissolved O2, so plasma-to-tissue O2 runs at a
                    // small share of the capillary rate; red cells unload O2 to the tissue directly (RedCellUnload).
                    long rs = s == S.O2 ? rate * Budget.PlasmaO2CapShare1024 / 1024 : rate;
                    long f = Grad(PoolAmt[pt * PS + s], vt, PoolAmt[pb * PS + s], vb, rs);
                    PoolAmt[pt * PS + s] += f; PoolAmt[pb * PS + s] -= f;
                    Ledger.CapToTissue[c * S.Count + s] += f;
                }
                for (int k = 0; k < NSig; k++)
                {
                    if (!Sig.BloodBorne(k)) continue;
                    long f = Grad(PoolSig[pt * NSig + k], vt, PoolSig[pb * NSig + k], vb, rate);
                    PoolSig[pt * NSig + k] += (int)f; PoolSig[pb * NSig + k] -= (int)f;
                }
            }
        }

        void LinkExchange()
        {
            for (int c = 0; c < NC; c++)
            {
                var links = Comps[c].Links;
                for (int k = 0; k < links.Count; k++)
                {
                    int o = links[k] < LocalOfComp.Length ? LocalOfComp[links[k]] : -1;
                    if (o < 0) continue;
                    int pa = 3 * c + 1, pb = 3 * o + 1;
                    long va = PoolVol[pa], vb = PoolVol[pb];
                    if (va <= 0 || vb <= 0) continue;
                    // LC1 (Life world): an organ primordium is dormant until a cell settles in it (its tissue held a cell on the last
                    // pass), and the embryo's Morphogen never crosses into an organ.
                    bool organ = Comps[c].Graph == Graph.Adult || Comps[o].Graph == Graph.Adult;
                    if (organ && CellsInPool[Comps[c].Graph == Graph.Adult ? pa : pb] == 0) continue;
                    long rate = Comps[c].B.LinkRate;
                    for (int s = 0; s < PS; s++)
                    {
                        if (s == S.Glycogen || s == S.StoredFat) continue;
                        long f = Grad(PoolAmt[pa * PS + s], va, PoolAmt[pb * PS + s], vb, rate);
                        PoolAmt[pa * PS + s] += f; PoolAmt[pb * PS + s] -= f;
                    }
                    if (organ) continue;
                    long m = Grad(PoolSig[pa * NSig + Sig.Morphogen], va, PoolSig[pb * NSig + Sig.Morphogen], vb, rate);
                    PoolSig[pa * NSig + Sig.Morphogen] += (int)m; PoolSig[pb * NSig + Sig.Morphogen] -= (int)m;
                }
            }
        }

        /// <summary>LC6 (Life world): the umbilical cord. Passive gradient exchange of every pool substance between the placental
        /// fluid (the outer compartment's tissue pool, where trophoblasts release what they take from the mother) and the venous
        /// blood, at Budget.UmbilicalRate1024. It needs no heartbeat: before the heart pumps it equilibrates with the venous pool
        /// only; once the heart pumps (and vessel lining perfuses organs) venous blood carries it to the organs.</summary>
        /// <summary>LC10: a germ-layer bud is born the size of its parent (one embryo body, Budget.EmbryoBodyAA and EmbryoBodyFA, or the
        /// type's design if smaller): its birth size as permille of the type's design body (the smaller of the two, as BodyPermille).</summary>
        int JuvenileBirthPermille(int t) => (int)Math.Min(1000, Math.Min((long)Budget.EmbryoBodyAA * 1000 / tBodyAA[t], (long)Budget.EmbryoBodyFA * 1000 / tBodyFA[t]));
        public int UmbilicalRateNow;
        /// <summary>LC15: the cord. Open from conception; a scenario Birth event closes it for good (the cord is cut).</summary>
        public bool CordOpen = true;
        int placentaLocal = -1, liverLocal = -1;
        /// <summary>Vessel-lining cells in the body, up to Budget.UmbilicalDesignVessels: the cord is vessel lining.</summary>
        long CordVessels() { long v = 0; for (int c = 0; c < NC; c++) v += VesselCount[c]; return Math.Min(v, Budget.UmbilicalDesignVessels); }
        void Umbilical()
        {
            UmbilicalRateNow = 0;
            if (!CordOpen) return;
            int o = LocalOfCompSafe(Budget.CEmbryoOuter);
            if (o < 0 || VenousLocal < 0) return;
            int pa = 3 * o + 1, pb = 3 * VenousLocal;
            long va = PoolVol[pa], vb = PoolVol[pb];
            if (va <= 0 || vb <= 0) return;
            long rate = (long)Budget.UmbilicalRate1024 * CordVessels() / Budget.UmbilicalDesignVessels;
            UmbilicalRateNow = (int)rate;
            if (rate <= 0) return;
            for (int s = 0; s < PS; s++)
            {
                if (s == S.Glycogen || s == S.StoredFat) continue;
                long f = Grad(PoolAmt[pa * PS + s], va, PoolAmt[pb * PS + s], vb, rate);
                PoolAmt[pa * PS + s] += f; PoolAmt[pb * PS + s] -= f;
            }
        }

        void Signals()
        {
            var decay = Budget.SignalDecay1024;
            for (int p = 0; p < NP; p++)
            {
                int b = p * NSig;
                for (int k = 0; k < NSig; k++)
                {
                    int v = PoolSig[b + k];
                    if (v > 0) PoolSig[b + k] = v - (int)(((long)v * decay[k] + 1023) / 1024); // round the decay up so low signals reach 0 (R11)
                    else if (v != 0) PoolSig[b + k] = v - (int)((long)v * decay[k] / 1024);
                }
                var cb = Comps[p / 3].B;
                // tissue pools: cells against structural capacity; blood and exterior pools are never roomy (no growth in transit)
                PoolSig[b + Sig.Crowding] = p % 3 == 1 ? (cb.Capacity > 0 ? CellsInPool[p] * 1000 / cb.Capacity : 0) : 1000;
            }
        }

        // ---------------- the cell pass ----------------
        void CellPass()
        {
            Array.Clear(VesselCount, 0, NC); Array.Clear(GasSurfaceCount, 0, NC); Array.Clear(CellsInPool, 0, NP);
            int high = High;
            for (int i = 0; i < high; i++)
            {
                if (CAlive[i] == 0) continue;
                int t = CType[i];
                int role = tRole[t];
                if ((role & (int)Role.Light) != 0)
                {
                    LightCell(i, t);
                    continue;
                }
                int p = (role & (int)Role.Circulating) != 0 ? Ride(i) : CPool[i];
                Exchange(i, t, p);
                if (CBornTick[i] == Tick) { Count(i, t, role); continue; }
                int b = i * CS;

                // upkeep (passive)
                bool energyCrit = false;
                int up = tUpkeep[t];
                if (Graph == Graph.Life && Inv[b + S.BodyAA] < tBodyAA[t]) up = (int)((long)up * Inv[b + S.BodyAA] / tBodyAA[t]);   // LC3
                if (Inv[b + S.ATP] >= up) { Inv[b + S.ATP] -= up; Ledger.AtpUpkeep += up; }
                else { Ledger.AtpUpkeep += Inv[b + S.ATP]; Inv[b + S.ATP] = 0; energyCrit = up > 0; }

                // one active action: the first rule whose condition holds and whose cost can be paid
                var rules = tRules[t];
                // G3 possession: an ordered rule of the cell's own type is tried first, without its trigger conditions (the
                // cell's own decision) but with every check of Act (ATP, stock, niche, space); refused, the cell acts autonomously
                bool ordered = false;
                if (i == PossessedCell && PossessOrder >= 0)
                {
                    PossessResult = PossessNotOwnRule;
                    for (int r = 0; r < rules.Length; r++)
                    {
                        if (rules[r].Id != PossessOrder) continue;
                        if (Act(i, t, p, ref rules[r])) { ordered = true; PossessResult = PossessAccepted; if (Obs != null) Obs.Acted(i, rules[r].Id, rules[r].Fn, Tick); }
                        else PossessResult = PossessRefused;
                        break;
                    }
                    PossessOrder = -1;
                }
                if (!ordered)
                for (int r = 0; r < rules.Length; r++)
                {
                    if (!Holds(i, p, ref rules[r])) continue;
                    if (rules[r].Spec && EvoOn && SkipSpecialist(i)) { if (Obs != null) Obs.SkippedSpecialist(i, Tick); continue; }   // V1: heritable specialist investment
                    if (Act(i, t, p, ref rules[r])) { if (Obs != null) Obs.Acted(i, rules[r].Id, rules[r].Fn, Tick); break; }
                }
                if (CAlive[i] == 0) continue; // (an action never kills, but stay safe)
                t = CType[i]; p = CPool[i];

                // maintenance: body wear
                int per = tTurnPeriod[t];
                if (per > 0 && (Tick + i) % per == 0 && Inv[b + S.BodyAA] > 0) { Inv[b + S.BodyAA]--; Inv[b + S.AminoAcid]++; }

                // needs -> damage -> death
                Cause first = Cause.None; int dmg = 0;
                int cb = t * 8;
                if (energyCrit || (tCrit[cb] > 0 && Inv[b + S.ATP] < tCrit[cb])) { first = Cause.Energy; dmg += Budget.DamagePerTick[(int)Cause.Energy]; }
                int o2Crit = tCrit[cb + 1];
                if (Graph == Graph.Life && (CMature[i] == 0 || CordOpen)) o2Crit = (int)((long)o2Crit * JuvenileBirthPermille(t) / 1000);   // LC10: a small cell needs less O2; LC18: so does every foetal cell (foetal O2 tension is low)
                if (o2Crit > 0 && Inv[b + S.O2] < o2Crit) { if (first == 0) first = Cause.Oxygen; dmg += Budget.DamagePerTick[(int)Cause.Oxygen]; }
                // LC10 (replaces LC3's blanket scaling): a juvenile is small, not wasting: until it first reaches its design body it
                // starves only below NutCrit of its birth size; from then on, below NutCrit of the design, as in every other world.
                int nutCrit = tCrit[cb + 6];
                if (Graph == Graph.Life) { if (CMature[i] == 0 && BodyPermille(i) >= 1000) CMature[i] = 1; if (CMature[i] == 0) nutCrit = (int)((long)nutCrit * JuvenileBirthPermille(t) / 1000); }
                if (nutCrit > 0 && BodyPermille(i) < nutCrit) { if (first == 0) first = Cause.Nutrition; dmg += Budget.DamagePerTick[(int)Cause.Nutrition]; }
                if (tCrit[cb + 2] > 0 && Inv[b + S.Water] < tCrit[cb + 2]) { if (first == 0) first = Cause.Hydration; dmg += Budget.DamagePerTick[(int)Cause.Hydration]; }
                if ((tCrit[cb + 3] > 0 && Inv[b + S.CO2] > tCrit[cb + 3]) || (tCrit[cb + 4] > 0 && Inv[b + S.Lactate] > tCrit[cb + 4]) || (tCrit[cb + 5] > 0 && Inv[b + S.Urea] > tCrit[cb + 5]))
                { if (first == 0) first = Cause.Waste; dmg += Budget.DamagePerTick[(int)Cause.Waste]; }
                if (tCrit[cb + 7] > 0 && PoolSig[p * NSig + Sig.Damage] > tCrit[cb + 7]) { if (first == 0) first = Cause.Integrity; dmg += Budget.DamagePerTick[(int)Cause.Integrity]; }
                if (first != Cause.None) { CDamage[i] += dmg; CLastCause[i] = (byte)first; }
                else if (CDamage[i] > 0) CDamage[i] = Math.Max(0, CDamage[i] - Budget.RecoveryPerTick);
                if (CWear != null)
                {
                    // LC21 ageing: a share of every injury to the cell stays, and wear arrives in random steps (on average one
                    // per LifeWearOddsTicks); damage never recovers below the wear, so a worn cell dies of a smaller stress
                    CWear[i] += dmg * Budget.LifeWearFromDamagePermille / 1000;
                    if (AgeRng.NextInt(WearOddsTicks) == 0) CWear[i] += Budget.LifeWearStep;
                    if (CDamage[i] < CWear[i]) CDamage[i] = CWear[i];
                }

                CAge[i]++;
                if (CDamage[i] >= Budget.DamageMax) { Kill(i, first != Cause.None ? first : CWear != null && CWear[i] >= Budget.DamageMax ? Cause.Age : (Cause)CLastCause[i]); continue; }
                if (CDeathAge[i] > 0 && CAge[i] >= CDeathAge[i]) { Kill(i, Cause.Age); continue; }
                Count(i, t, role);
            }
        }

        void Count(int i, int t, int role)
        {
            int p = CPool[i];
            CellsInPool[p]++;
            int c = p / 3;
            if ((role & (int)Role.VesselLining) != 0) VesselCount[c]++;
            if ((role & (int)Role.GasSurface) != 0) GasSurfaceCount[c]++;
        }

        /// <summary>Carriage by blood flow: a cell in a blood pool accumulates the pool's outflow and moves on each time it reaches the pool volume.</summary>
        int Ride(int i)
        {
            int p = CPool[i];
            if (p % 3 == 0 && HasCirculation && CBornTick[i] != Tick)
            {
                long vol = PoolVol[p];
                long prog = CProgress[i] + poolOutflow[p];
                int hops = 0;
                // I1: the progress left over after leaving a pool is the unused part of this tick's flow; rescale it to the
                // next pool's outflow, so a small capillary (volume below the arterial outflow) is not skipped in the same tick.
                while (vol > 0 && prog >= vol && hops < 4)
                {
                    long left = prog - vol, outOld = poolOutflow[p];
                    p = NextBloodPool(p); vol = PoolVol[p]; hops++;
                    prog = outOld > 0 ? left * poolOutflow[p] / outOld : 0;
                }
                if (prog > int.MaxValue) prog = 0;
                CProgress[i] = (int)prog; CPool[i] = p;
            }
            return p;
        }

        void LightCell(int i, int t)
        {
            int p = Ride(i);
            Exchange(i, t, p);
            if (t == Budget.TRedCell) RedCellUnload(i, t, p);
            int act = tActivate[t * 3];
            if (act > 0 && PoolSig[p * NSig + act - 1] >= tActivate[t * 3 + 1])
            {
                int tt = tActivate[t * 3 + 2];
                CType[i] = (short)tt; CountByType[t]--; CountByType[tt]++; Ledger.DiffOut[t]++; Ledger.DiffIn[tt]++;
                if (Obs != null) Obs.Differentiated(i, t, tt);
                CellsInPool[p]++;
                return;
            }
            CAge[i]++;
            if (CDeathAge[i] > 0 && CAge[i] >= CDeathAge[i]) { Kill(i, Cause.Age); return; }
            CellsInPool[p]++;
        }

        /// <summary>Passive gradient exchange of O2, CO2, water, urea and lactate between a cell and its pool.</summary>
        void Exchange(int i, int t, int p)
        {
            long vp = PoolVol[p];
            if (vp <= 0) return;
            int b = i * CS, pb = p * PS, vt = t * 5;
            long rate = tExRate[t];
            for (int k = 0; k < 5; k++)
            {
                int vc = tVol[vt + k];
                if (vc == 0) continue;
                int s = ExSub[k];
                long f = Grad(Inv[b + s], vc, PoolAmt[pb + s], vp, rate);
                if (f == 0) continue;
                if (f > 0 && f > PoolAmt[pb + s]) f = PoolAmt[pb + s];
                if (f < 0 && -f > Inv[b + s]) f = -Inv[b + s];
                Inv[b + s] += (int)f; PoolAmt[pb + s] -= f;
            }
        }

        /// <summary>A11 (R14): a red cell in an organ capillary pool exchanges O2 with that organ's tissue pool by gradient,
        /// at the compartment's capillary rate this tick (vessel-lining scaled). Conserves exactly; counted in CapToTissue.</summary>
        void RedCellUnload(int i, int t, int p)
        {
            if (p % 3 != 0) return;
            int c = p / 3, pt = p + 1;
            long vt = PoolVol[pt], rate = capRateNow[c] * Comps[c].B.RedCellO2Rate1024 / 1024;   // H1: per-compartment red-cell O2 share
            int vc = tVol[t * 5];
            if (vt <= 0 || rate <= 0 || vc == 0) return;
            int b = i * CS + S.O2, q = pt * PS + S.O2;
            long f = Grad(Inv[b], vc, PoolAmt[q], vt, rate);      // into the cell
            if (f == 0) return;
            if (f > 0 && f > PoolAmt[q]) f = PoolAmt[q];
            if (f < 0 && -f > Inv[b]) f = -Inv[b];
            Inv[b] += (int)f; PoolAmt[q] -= f;
            Ledger.CapToTissue[c * S.Count + S.O2] -= f;
        }

        // ---------------- rule engine ----------------
        bool Holds(int i, int p, ref CRule r)
        {
            if (r.NCond == 0) return true;
            if (!Eval(i, p, r.Op0, r.I0, r.C0, r.V0)) return false;
            if (r.NCond == 1) return true;
            return Eval(i, p, r.Op1, r.I1, r.C1, r.V1);
        }

        bool Eval(int i, int p, Op op, int idx, Cmp cmp, int v)
        {
            long x;
            switch (op)
            {
                case Op.Always: return true;
                case Op.CellSlot: x = Inv[i * CS + idx]; break;
                case Op.PoolConc: x = PoolVol[p] > 0 ? PoolAmt[p * PS + idx] * 1000 / PoolVol[p] : 0; break;
                case Op.PoolSignal: x = PoolSig[p * NSig + idx]; if (EvoOn && idx == Sig.Crowding) x = x * CGene[i * Gene.Count + Gene.CrowdSense] / 1000; break;   // V1: heritable crowding sensitivity
                case Op.Damage: x = CDamage[i]; break;
                case Op.Age: x = CAge[i]; break;
                case Op.BodyPermille: x = idx == 1 ? (long)Inv[i * CS + S.BodyAA] * 1000 / tBodyAA[CType[i]] : idx == 2 ? (long)Inv[i * CS + S.BodyFA] * 1000 / tBodyFA[CType[i]] : BodyPermille(i); break;
                case Op.PoolPathogen: x = Pathogen[p]; break;
                case Op.PairedConc: { int q = Paired(p); x = PoolVol[q] > 0 ? PoolAmt[q * PS + idx] * 1000 / PoolVol[q] : 0; break; }
                default: return false;
            }
            return cmp == Cmp.Lt ? x < v : x >= v;
        }

        int ResolvePool(int p, Target target, int targetLocal)
        {
            switch (target)
            {
                case Target.OwnPool: return p;
                case Target.PairedPool: return Paired(p);
                case Target.Exterior: return Comps[p / 3].HasExteriorPool ? 3 * (p / 3) + 2 : -1;
                case Target.Compartment: return targetLocal >= 0 ? 3 * targetLocal + 1 : -1;
                case Target.CompartmentBlood: return targetLocal >= 0 ? 3 * targetLocal : -1;
            }
            return -1;
        }

        bool PayAtp(int b, int cost)
        {
            if (Inv[b + S.ATP] < cost) return false;
            Inv[b + S.ATP] -= cost; Ledger.AtpAction += cost; return true;
        }

        bool Act(int i, int t, int p, ref CRule r)
        {
            int b = i * CS;
            int q = r.Quantum;
            switch (r.Fn)
            {
                case Fn.Absorb:
                {
                    int src = ResolvePool(p, r.Target, r.TargetLocal);
                    if (src < 0 || Inv[b + S.ATP] < r.AtpCost) return false;
                    long have = PoolAmt[src * PS + r.Slot];
                    int amt = (int)Math.Min(q, have);
                    if (amt <= 0) return false;
                    PayAtp(b, r.AtpCost);
                    PoolAmt[src * PS + r.Slot] -= amt; Inv[b + r.Slot] += amt;
                    return true;
                }
                case Fn.Transport:
                {
                    int amt = Math.Min(q, Inv[b + r.Slot]);
                    if (amt <= 0 || Inv[b + S.ATP] < r.AtpCost) return false;
                    var comp = Comps[p / 3];
                    if (r.Target == Target.Exterior && !comp.HasExteriorPool)
                    {
                        if (comp.Exterior == Iface.None) return false;
                        PayAtp(b, r.AtpCost);
                        ExternalOutFromCell(comp.Exterior, i, r.Slot, amt);
                        return true;
                    }
                    int dst = ResolvePool(p, r.Target, r.TargetLocal);
                    if (dst < 0) return false;
                    PayAtp(b, r.AtpCost);
                    Inv[b + r.Slot] -= amt; PoolAmt[dst * PS + r.Slot] += amt;
                    return true;
                }
                case Fn.Metabolise:
                case Fn.Synthesise:
                case Fn.Store:
                    return ApplyRecipe(i, b, p, r.Recipe, q, r.AtpCost);
                case Fn.Move:
                {
                    if (r.Target == Target.OwnPool)
                    {
                        if (!PayAtp(b, r.AtpCost)) return false;
                        if ((tRole[t] & (int)Role.Pump) != 0) PumpWork += q;
                        else if (p / 3 == PulmonaryLocal) BreathWork += q;
                        else Work[p / 3] += q;
                        if (r.ByRecipe != null && r.ByQuantum > 0) ApplyRecipe(i, b, p, r.ByRecipe, r.ByQuantum, 0);   // R32: by-product, if the cell holds the inputs
                        return true;
                    }
                    int dst = ResolvePool(p, r.Target, r.TargetLocal);
                    if (dst < 0 || dst == p || PoolVol[dst] <= 0 || !PayAtp(b, r.AtpCost)) return false;
                    CPool[i] = dst; CProgress[i] = 0;
                    return true;
                }
                case Fn.Signal:
                case Fn.Connect:
                {
                    int dst = ResolvePool(p, r.Target, r.TargetLocal);
                    if (dst < 0 || !PayAtp(b, r.AtpCost)) return false;
                    PoolSig[dst * NSig + r.Channel] += q;
                    return true;
                }
                case Fn.Defend:
                {
                    if (Pathogen[p] <= 0 || !PayAtp(b, r.AtpCost)) return false;
                    Pathogen[p] -= Math.Min(q, Pathogen[p]);
                    return true;
                }
                case Fn.Repair:
                {
                    if (CDamage[i] > 0) { if (!PayAtp(b, r.AtpCost)) return false; CDamage[i] -= Math.Min(q, CDamage[i]); return true; }
                    int k = p * NSig + Sig.Damage;
                    if (PoolSig[k] > 0) { if (!PayAtp(b, r.AtpCost)) return false; PoolSig[k] -= Math.Min(q, PoolSig[k]); return true; }
                    return false;
                }
                case Fn.Divide: return Divide(i, t, b, r.AtpCost);
                case Fn.Differentiate: return Differentiate(i, t, b, ref r);
            }
            return false;
        }

        bool ApplyRecipe(int i, int b, int p, Recipe rc, int q, int atpCost)
        {
            long n = q;
            for (int k = 0; k < rc.InSlot.Length; k++) n = Math.Min(n, Inv[b + rc.InSlot[k]] / rc.InAmt[k]);
            int atp = Inv[b + S.ATP] - atpCost;
            if (atp < 0) return false;
            if (rc.AtpIn > 0) n = Math.Min(n, atp / rc.AtpIn);
            if (n <= 0) return false;
            PayAtp(b, atpCost);
            int c = p / 3;
            for (int k = 0; k < rc.InSlot.Length; k++)
            {
                int amt = (int)(n * rc.InAmt[k]); Inv[b + rc.InSlot[k]] -= amt;
                int s = S.SubstanceOfSlot(rc.InSlot[k]); Ledger.RecipeNet[s] -= amt; Ledger.RecipeNetComp[c * S.Count + s] -= amt;
            }
            for (int k = 0; k < rc.OutSlot.Length; k++)
            {
                int amt = (int)(n * rc.OutAmt[k]); Inv[b + rc.OutSlot[k]] += amt;
                int s = S.SubstanceOfSlot(rc.OutSlot[k]); Ledger.RecipeNet[s] += amt; Ledger.RecipeNetComp[c * S.Count + s] += amt;
            }
            if (rc.AtpIn > 0) { int a = (int)(n * rc.AtpIn); Inv[b + S.ATP] -= a; Ledger.AtpAction += a; }
            if (rc.AtpOut > 0) { int a = (int)(n * rc.AtpOut); Inv[b + S.ATP] += a; Ledger.AtpMade += a; }
            return true;
        }

        bool Divide(int i, int t, int b, int cost)
        {
            if (CWear != null && CWear[i] >= Budget.LifeSenescentWear) return false;   // LC21: a worn cell no longer divides
            if (Inv[b + S.BodyAA] < 2 * tBodyAA[t] || Inv[b + S.BodyFA] < 2 * tBodyFA[t] || Inv[b + S.ATP] < cost) return false;
            if (FreeSlots == 0) { if (CapBlocked != null) CapBlocked[t]++; return false; }   // V1: computational cap, counted apart
            PayAtp(b, cost);
            int d = AllocCell(t, CPool[i]);
            if (Obs != null) Obs.Born(i, d, false);
            int db = d * CS;
            for (int s = 0; s < CS; s++) { int half = Inv[b + s] / 2; Inv[db + s] = half; Inv[b + s] -= half; }
            if (EvoOn) Inherit(i, d, true);
            if (CWear != null) CWear[d] = CWear[i];   // LC21: the daughter carries the lineage's wear
            Ledger.Births[t]++;
            return true;
        }

        bool Differentiate(int i, int t, int b, ref CRule r)
        {
            int tt = r.TargetType;
            if (tt <= 0 || tt >= nTypes || Reg.TypeById[tt] == null) return false;
            if (r.Burst <= 0)
            {
                if (!PayAtp(b, r.AtpCost)) return false;
                CType[i] = (short)tt; CountByType[t]--; CountByType[tt]++;
                Ledger.DiffOut[t]++; Ledger.DiffIn[tt]++;
                if (Obs != null) Obs.Differentiated(i, t, tt);
                int life = tLife[tt];
                CDeathAge[i] = life > 0 ? CAge[i] + life - life * Budget.LifespanJitterPermille / 1000 + Rng.NextInt(2 * life * Budget.LifespanJitterPermille / 1000 + 1) : 0;
                return true;
            }
            int n = r.Burst;
            if (CWear != null && CWear[i] >= Budget.LifeSenescentWear) return false;   // LC21: a worn stem or progenitor no longer makes cells
            // LC3/LC10: in the Life world a germ-layer primordium buds a juvenile (small) daughter that grows into its organ; adult
            // stem and progenitor lineages make cells at their design size, as in the adult fixture.
            bool juvenile = Graph == Graph.Life && Reg.TypeById[t].B.Family == "Embryo";
            int dAA = juvenile ? Math.Min(tBodyAA[tt], Budget.EmbryoBodyAA) : tBodyAA[tt], dFA = juvenile ? Math.Min(tBodyFA[tt], Budget.EmbryoBodyFA) : tBodyFA[tt];
            long needAA = (long)tBodyAA[t] + (long)n * dAA, needFA = (long)tBodyFA[t] + (long)n * dFA;
            if (Inv[b + S.BodyAA] < needAA || Inv[b + S.BodyFA] < needFA || Inv[b + S.ATP] < r.AtpCost) return false;
            if (FreeSlots < n) { if (CapBlocked != null) CapBlocked[t]++; return false; }   // V1
            int p = BudPool(tt, CPool[i]);
            if (p < 0) { if (SpaceBlocked != null) SpaceBlocked[t]++; return false; }   // LC8/LC9: no home with room for the daughter
            PayAtp(b, r.AtpCost);
            for (int k = 0; k < n; k++)
            {
                int d = AllocCell(tt, p);
                if (Obs != null) Obs.Born(i, d, true);
                int db = d * CS;
                if (juvenile) CMature[d] = 0;
                if (CWear != null) CWear[d] = CWear[i];   // LC21
                Inv[db + S.BodyAA] = dAA; Inv[b + S.BodyAA] -= dAA;
                Inv[db + S.BodyFA] = dFA; Inv[b + S.BodyFA] -= dFA;
                for (int s = 0; s < S.Count; s++) { int share = Inv[b + s] / (n + 1 - k); Inv[db + s] = share; Inv[b + s] -= share; }
                Ledger.BurstBirths[tt]++;
                if (EvoOn) Inherit(i, d, false);
            }
            return true;
        }

        /// <summary>LC2: in the Life world a budded daughter settles in its home compartment, its type's adult placement
        /// (TypeBudget.Place): of the places with room, the one holding the fewest cells of the type per placement weight (lowest
        /// listed first on ties); CAllBlood means the marrow's blood pool. LC8: a tissue place has room while its Crowding is below
        /// 1000 and it holds fewer than Budget.NicheBoundPermille of its placement weight of that type (the organ's niches for the
        /// type: a structural upper bound, never a target). LC9: vessel lining goes only to tissue that already holds cells.
        /// Returns -1 when no place has room (the bud is refused). Elsewhere (adult, embryo, dish) the daughter stays in its
        /// mother's pool, as before.</summary>
        int BudPool(int tt, int parentPool)
        {
            if (Graph != Graph.Life) return parentPool;
            var place = Reg.TypeById[tt].B.Place;
            if (place == null || place.Length < 2) return parentPool;
            bool vessel = tt == Budget.TVesselLining, circulating = (tRole[tt] & (int)(Role.Circulating | Role.Light)) != 0;   // LC16: light blood cells (red cells, platelets) too
            int best = -1; long bestN = 0, bestW = 1;
            for (int k = 0; k + 1 < place.Length; k += 2)
            {
                bool blood = place[k] == Budget.CAllBlood;
                int local = LocalOfCompSafe(blood ? Budget.CMarrow : place[k]);
                if (local < 0) continue;
                int pool = blood ? 3 * local : 3 * local + 1;
                if (PoolVol[pool] <= 0) continue;
                int crowd = PoolSig[pool * NSig + Sig.Crowding];
                if (!blood && crowd >= 1000) continue;
                if (vessel && crowd <= 0) continue;
                long n = 0; for (int c = 0; c < High; c++) if (CAlive[c] != 0 && CType[c] == tt && CPool[c] == pool) n++;
                long w = Math.Max(1, place[k + 1]);
                if (!blood && n * 1000 >= w * Budget.NicheBoundPermille) continue;
                // a circulating type leaves its home tissue: its niches are counted over the whole body against its total placement
                if (circulating && (long)CountByType[tt] * 1000 >= (long)Reg.TypeById[tt].B.Count * (CordOpen ? Budget.FetalBloodNichePermille : Budget.NicheBoundPermille)) return -1;
                if (best < 0 || n * bestW < bestN * w) { best = pool; bestN = n; bestW = w; }
            }
            return best;
        }

        // ---------------- organism death ----------------
        void CheckOrganism()
        {
            if (OrganismDead) return;
            var cr = Reg.Criteria;
            for (int k = 0; k < cr.Count; k++)
            {
                string cause = cr[k].Value.Check(this);
                if (cause != null) { OrganismDead = true; DeathTick = Tick; DeathCause = cause; return; }
            }
        }
    }
}
