using System;
using System.Collections.Generic;
using System.Text;
using Cell.Sim;
using Cell.Sim.Scenarios;
using UnityEngine;

namespace CellView
{
    public enum TimelineKind : byte
    {
        Start = 0, FirstVariantBirth = 1, NewClone = 2, CloneSummary = 3, Fixation = 4, Loss = 5,
        PopulationLow = 6, PopulationRecovered = 7, FirstDistress = 8, DeathWave = 9, OrganismDeath = 10,
    }

    /// <summary>One significant event of a run (D4), detected from kernel state and observer events only.</summary>
    public struct TimelineEvent
    {
        public int AtTick;
        public TimelineKind Kind;
        public int Region;          // local compartment to jump the camera to, -1 = none
        public string Bio, Alien;   // text in both namings
        public string Text(bool alien) => alien ? Alien : Bio;
    }

    /// <summary>One region's resident snapshot at the last hourly sample.</summary>
    public sealed class RegionSnapshot
    {
        public int Residents, Distressed, Uneasy, Acted;
        public float MeanWellbeing;
        public readonly int[] WorstCount = new int[7];      // residents (not content) by worst need
        public readonly int[] ByType;                       // residents by type
        public RegionInputs Inputs;
        public RegionState State;
        public bool BelowHalf, DistressSeen; public int CalmHours;
        public RegionSnapshot(int nt) { ByType = new int[nt]; }
    }

    /// <summary>Clone share of the target tissue at the last sample.</summary>
    public struct CloneShare { public int Clone, Lineage, Count; }

    /// <summary>Run history for the panels, timeline, charts and the living landscape. Fed by <see cref="SimHost"/> after every
    /// kernel tick (observer events of that tick) and samples kernel state every simulated hour. Read only: World.CType, CPool,
    /// CAlive, CLineage, CClone, CGene, Clones, Inv, PoolAmt, PoolVol, PoolSig, CountByType, CountRole/Count0Role, Ledger
    /// (RecipeNetComp, Count0), OrganismDead/DeathTick/DeathCause, PumpWorkPrev, BreathWorkPrev; Observer events and LastTick.</summary>
    public sealed class Chronicle
    {
        public const int Hour = 60;
        public const int WindowHours = 6;
        public const int MaxSingleClones = 25;

        public readonly World W;
        readonly Observer O;
        public readonly EvoPreset Preset;
        public readonly int NC, NT;
        public readonly int[] Design;        // [comp * NT + type]: TypeBudget.Place counts
        public readonly int[] DesignTotal;   // per comp
        public readonly int TargetType = -1, TargetComp = -1;
        public readonly bool Evo;
        readonly int[] integrityCrit;        // per comp: max IntegrityCrit of resident types

        // cumulative tallies from observer events (since the start of the run)
        public readonly int[] Births, Deaths, DeathsByCause;   // per comp; [comp * CauseInfo.Count + cause]
        public int VariantBirths, MutationsSeen;

        // hourly series
        public readonly List<int> SampleTicks = new List<int>(4096);
        public readonly List<float> ArtO2 = new List<float>(4096), ArtGlucose = new List<float>(4096), ArtAmino = new List<float>(4096), ArtFatty = new List<float>(4096);
        public readonly List<long> BodyWater = new List<long>(4096), StoredFat = new List<long>(4096);
        public readonly List<int[]> TypeCounts = new List<int[]>(4096);       // copy of World.CountByType
        public readonly List<int[]> TargetLineage = new List<int[]>(4096);    // target type cells by lineage 0, 1, 2, other
        public readonly List<int[]> Residents = new List<int[]>(4096);        // per comp
        public readonly List<int[]> BirthsCum = new List<int[]>(4096), DeathsCum = new List<int[]>(4096);
        public readonly List<float> TargetMeanSpecialist = new List<float>(4096);
        readonly long[][] recipeRing = new long[WindowHours + 1][];
        readonly int[] ringTick = new int[WindowHours + 1];
        int ringCount;

        public readonly RegionSnapshot[] Regions;
        public readonly List<CloneShare> TargetClones = new List<CloneShare>(64);
        public readonly List<TimelineEvent> Events = new List<TimelineEvent>(256);
        public int Version { get; private set; }   // bumps at every sample

        // organism baselines (tick 0)
        public readonly long Fat0, Water0; public readonly float Glucose0, O20, Amino0, Fatty0;
        public int Pump0 { get; private set; }
        public int Breath0 { get; private set; }   // first non-zero mean pump / breath work (the kernel's means start at 0)
        public OrganismInputs Organism; public WellbeingResult OrganismFace; public string OrganismWorst = "";
        readonly float[] crowd0;
        readonly int[] hourCause = new int[CauseInfo.Count];
        int[] hourCauseComp;
        readonly float[] causeRate = new float[CauseInfo.Count];
        readonly int[] waveQuiet = new int[CauseInfo.Count];
        bool deathLogged, firstVariantLogged, fixLogged; readonly bool[] lineageLost = new bool[3];
        int clonesToday, cloneDay = -1, cloneMin = int.MaxValue, cloneMax = int.MinValue;
        readonly Terms bio = new Terms { Alien = false }, alien = new Terms { Alien = true };
        readonly NeedLevels[] levels;
        readonly Dictionary<int, int> cloneCount = new Dictionary<int, int>();

        public Chronicle(World w, Observer o, EvoPreset preset)
        {
            W = w; O = o; Preset = preset;
            NC = w.NC; NT = w.Reg.TypeById.Length;
            Design = new int[NC * NT]; DesignTotal = new int[NC]; integrityCrit = new int[NC];
            levels = new NeedLevels[NT];
            for (int t = 0; t < NT; t++)
            {
                var td = w.Reg.TypeById[t];
                if (td == null || td.B == null) continue;
                levels[t] = NeedLevels.Of(td.B);
                var pl = td.B.Place;
                for (int i = 0; i + 1 < pl.Length; i += 2)
                {
                    int c = pl[i] >= 0 && pl[i] < w.LocalOfComp.Length ? w.LocalOfComp[pl[i]] : -1;
                    if (c < 0) continue;
                    Design[c * NT + t] += pl[i + 1]; DesignTotal[c] += pl[i + 1];
                    integrityCrit[c] = Math.Max(integrityCrit[c], td.B.IntegrityCrit);
                }
            }
            Births = new int[NC]; Deaths = new int[NC]; hourCauseComp = new int[NC * CauseInfo.Count]; DeathsByCause = new int[NC * CauseInfo.Count];
            Regions = new RegionSnapshot[NC];
            for (int c = 0; c < NC; c++) Regions[c] = new RegionSnapshot(NT);
            Evo = w.EvoOn;
            if (preset != null && preset.Evo != null)
            {
                TargetType = EvoSetup.TypeByName(w.Reg, preset.Evo.TypeName);
                int best = 0;
                for (int c = 0; c < NC && TargetType >= 0; c++) if (Design[c * NT + TargetType] > best) { best = Design[c * NT + TargetType]; TargetComp = c; }
            }
            crowd0 = new float[NC];
            for (int c = 0; c < NC; c++) crowd0[c] = w.PoolSig[(c * 3 + 1) * World.NSig + Sig.Crowding];   // tissue pool crowding at the start
            int ap = w.ArterialLocal * 3;
            Glucose0 = Conc(ap, S.Glucose); O20 = Conc(ap, S.O2); Amino0 = Conc(ap, S.AminoAcid); Fatty0 = Conc(ap, S.FattyAcid);
            Totals(out Fat0, out Water0);
            Pump0 = w.PumpWorkPrev; Breath0 = w.BreathWorkPrev;
            if (Evo && TargetType >= 0)
            {
                int founders = 0, all = 0;
                for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CType[i] == TargetType) { all++; if (w.CLineage[i] == 2) founders++; }
                string tb = bio.Type(w.Reg.TypeById[TargetType].Name), ta = alien.Type(w.Reg.TypeById[TargetType].Name);
                string rb = TargetComp >= 0 ? bio.Region(w.Comps[TargetComp].Name) : "?", ra = TargetComp >= 0 ? alien.Region(w.Comps[TargetComp].Name) : "?";
                string gb = founders > 0 ? GeneText(VariantGenes(), false) : "", ga = founders > 0 ? GeneText(VariantGenes(), true) : "";
                if (founders > 0)
                    Log(w.Tick, TimelineKind.Start, TargetComp,
                        "Experiment start: " + founders + " variant founder" + (founders == 1 ? "" : "s") + " (" + gb + ") among " + all + " " + tb + "s in the " + rb,
                        "The trial begins: " + founders + " odd " + ta + (founders == 1 ? "" : "s") + " (" + ga + ") among " + all + " in " + ra);
                else
                    Log(w.Tick, TimelineKind.Start, TargetComp,
                        "Experiment start: all " + all + " " + tb + "s start with reference genes; " + (preset.Evo.MutPermille / 10) + "% of their divisions mutate the specialist gene",
                        "The trial begins: all " + all + " " + ta + "s are alike; one birth in " + Math.Max(1, 1000 / Math.Max(1, preset.Evo.MutPermille)) + " brings a changed child");
            }
            Sample();
        }

        int[] VariantGenes() => Preset != null && Preset.Evo != null ? Preset.Evo.VariantGenes : null;

        static string GeneText(int[] g, bool alienNames)
        {
            if (g == null) return alienNames ? "only a different colour" : "reference genes, a neutral marker";
            var sb = new StringBuilder();
            for (int k = 0; k < g.Length; k++)
            {
                if (g[k] == 1000) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(alienNames ? (k == Gene.Specialist ? "shares " : "heeds crowding ") : Gene.Names[k] + " ").Append(alienNames ? (g[k] / 10) + "%" : g[k].ToString());
            }
            return sb.Length > 0 ? sb.ToString() : (alienNames ? "only a different colour" : "reference genes");
        }

        float Conc(int pool, int s) { long v = W.PoolVol[pool]; return v > 0 ? W.PoolAmt[pool * World.PS + s] * 1000f / v : 0f; }   // PoolConc as the kernel defines it

        void Totals(out long fat, out long water)
        {
            fat = 0; water = 0;
            for (int p = 0; p < W.NP; p++) { fat += W.PoolAmt[p * World.PS + S.StoredFat]; water += W.PoolAmt[p * World.PS + S.Water]; }
            for (int i = 0; i < W.High; i++)
                if (W.CAlive[i] != 0) { fat += W.Inv[i * World.CS + S.StoredFat]; water += W.Inv[i * World.CS + S.Water]; }
        }

        void Log(int tick, TimelineKind kind, int region, string b, string a)
        {
            Events.Add(new TimelineEvent { AtTick = tick, Kind = kind, Region = region, Bio = b, Alien = a });
        }

        /// <summary>Called by SimHost after every kernel tick with that tick's observer events.</summary>
        public void OnTick(List<ObsEvent> ev)
        {
            for (int i = 0; i < ev.Count; i++)
            {
                var e = ev[i];
                int c = e.Pool >= 0 ? e.Pool / 3 : -1;
                if (c < 0 || c >= NC) continue;
                switch (e.Kind)
                {
                    case ObsKind.Birth:
                    case ObsKind.BurstBirth:
                        Births[c]++;
                        if (Evo && e.Slot >= 0 && W.CAlive[e.Slot] != 0 && W.CLineage[e.Slot] == 2)
                        {
                            VariantBirths++;
                            if (!firstVariantLogged)
                            {
                                firstVariantLogged = true;
                                Log(e.Tick, TimelineKind.FirstVariantBirth, c, "First birth in the variant lineage (" + bio.Type(TypeName(e.Type)) + ", " + bio.Region(W.Comps[c].Name) + ")",
                                    "The odd lineage has its first child (" + alien.Type(TypeName(e.Type)) + ", " + alien.Region(W.Comps[c].Name) + ")");
                            }
                        }
                        break;
                    case ObsKind.Death:
                        Deaths[c]++;
                        if (e.A >= 0 && e.A < CauseInfo.Count) { DeathsByCause[c * CauseInfo.Count + e.A]++; hourCause[e.A]++; hourCauseComp[c * CauseInfo.Count + e.A]++; }
                        break;
                    case ObsKind.Mutation:
                        MutationsSeen++;
                        OnMutation(e, c);
                        break;
                }
            }
            if (W.OrganismDead && !deathLogged)
            {
                deathLogged = true;
                int at = W.DeathTick >= 0 ? W.DeathTick : W.Tick;
                Log(at, TimelineKind.OrganismDeath, HeartOrBrain(W.DeathCause), "ORGANISM DIED: " + W.DeathCause, "THE WORLD-BODY DIED: " + AlienDeath(W.DeathCause));
                Sample();
                return;
            }
            if (W.Tick % Hour == 0) Sample();
        }

        string TypeName(int t) => t >= 0 && t < NT && W.Reg.TypeById[t] != null ? W.Reg.TypeById[t].Name : "?";

        int HeartOrBrain(string cause)
        {
            string n = cause != null && cause.Contains("neuron") ? "Brain" : cause != null && cause.Contains("heart") ? "Heart" : null;
            if (n == null) return -1;
            for (int c = 0; c < NC; c++) if (W.Comps[c].Name == n) return c;
            return -1;
        }

        static string AlienDeath(string cause)
        {
            if (cause == null) return "?";
            if (cause.Contains("heart")) return "the last Drumheart fell silent";
            if (cause.Contains("neuron")) return "the last Whisperroot withered";
            return cause;
        }

        void OnMutation(in ObsEvent e, int c)
        {
            if (e.A < 0 || e.A >= W.Clones.Count || e.B < 0 || e.B >= W.Clones.Count) return;
            var nw = W.Clones[e.A].Genes; var old = W.Clones[e.B].Genes;
            int day = e.Tick / SimHost.TicksPerDay;
            if (MutationsSeen <= MaxSingleClones)
            {
                string chb = "", cha = "";
                for (int g = 0; g < Gene.Count; g++)
                    if (nw[g] != old[g])
                    {
                        chb += Gene.Names[g] + " " + old[g] + " -> " + nw[g];
                        cha += (g == Gene.Specialist ? "sharing " : "crowd-heeding ") + (old[g] / 10) + "% -> " + (nw[g] / 10) + "%";
                    }
                Log(e.Tick, TimelineKind.NewClone, c, "New mutant clone " + e.A + " from clone " + e.B + ": " + chb + (MutationsSeen == MaxSingleClones ? " (further clones summarised per day)" : ""),
                    "A changed child founds kin-line " + e.A + " (from " + e.B + "): " + cha);
                return;
            }
            if (day != cloneDay) { FlushClones(); cloneDay = day; }
            clonesToday++;
            for (int g = 0; g < Gene.Count; g++) if (nw[g] != old[g]) { cloneMin = Math.Min(cloneMin, nw[g]); cloneMax = Math.Max(cloneMax, nw[g]); }
        }

        void FlushClones()
        {
            if (clonesToday <= 0) return;
            int tick = (cloneDay + 1) * SimHost.TicksPerDay - 1;
            Log(Math.Min(tick, W.Tick), TimelineKind.CloneSummary, TargetComp, "Day " + cloneDay + ": " + clonesToday + " new mutant clones (new gene values " + cloneMin + " to " + cloneMax + ")",
                "Day " + cloneDay + ": " + clonesToday + " new kin-lines (sharing " + (cloneMin / 10) + "% to " + (cloneMax / 10) + "%)");
            clonesToday = 0; cloneMin = int.MaxValue; cloneMax = int.MinValue;
        }

        /// <summary>Hourly sample of kernel state; detects the state-based timeline events.</summary>
        public void Sample()
        {
            var w = W;
            int tick = w.Tick;
            if (SampleTicks.Count > 0 && SampleTicks[SampleTicks.Count - 1] == tick) return;
            if (cloneDay >= 0 && tick / SimHost.TicksPerDay != cloneDay) { FlushClones(); cloneDay = -1; }
            SampleTicks.Add(tick);
            if (Pump0 <= 0) Pump0 = w.PumpWorkPrev;
            if (Breath0 <= 0) Breath0 = w.BreathWorkPrev;
            int ap = w.ArterialLocal * 3;
            ArtO2.Add(Conc(ap, S.O2)); ArtGlucose.Add(Conc(ap, S.Glucose)); ArtAmino.Add(Conc(ap, S.AminoAcid)); ArtFatty.Add(Conc(ap, S.FattyAcid));
            Totals(out long fat, out long water);
            StoredFat.Add(fat); BodyWater.Add(water);
            TypeCounts.Add((int[])w.CountByType.Clone());
            BirthsCum.Add((int[])Births.Clone()); DeathsCum.Add((int[])Deaths.Clone());
            var rc = new long[w.Ledger.RecipeNetComp.Length];
            Array.Copy(w.Ledger.RecipeNetComp, rc, rc.Length);
            int slot = ringCount % recipeRing.Length; recipeRing[slot] = rc; ringTick[slot] = tick; ringCount++;

            // residents, wellbeing, lineages, clones
            foreach (var r in Regions)
            {
                r.Residents = 0; r.Distressed = 0; r.Uneasy = 0; r.Acted = 0; r.MeanWellbeing = 0f;
                Array.Clear(r.WorstCount, 0, 7); Array.Clear(r.ByType, 0, NT);
            }
            var lin = new int[4];
            cloneCount.Clear();
            long specSum = 0; int specN = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0) continue;
                int t = w.CType[i], c = w.CPool[i] / 3;
                if (t == TargetType && Evo)
                {
                    int l = w.CLineage[i]; lin[l >= 0 && l < 3 ? l : 3]++;
                    int cl = w.CClone[i]; cloneCount.TryGetValue(cl, out int n); cloneCount[cl] = n + 1;
                    specSum += w.CGene[i * Gene.Count + Gene.Specialist]; specN++;
                }
                if (c < 0 || c >= NC || Design[c * NT + t] <= 0) continue;
                var R = Regions[c];
                R.Residents++; R.ByType[t]++;
                var wb = Wellbeing.OfCellWith(w, i, levels[t]);
                R.MeanWellbeing += wb.Wellbeing;
                if (wb.Mood == Mood.Distressed) R.Distressed++; else if (wb.Mood == Mood.Uneasy) R.Uneasy++;
                if (wb.Mood != Mood.Content && wb.WorstComfort < Wellbeing.UneasyBelow) R.WorstCount[(int)wb.Worst]++;
                if (O != null && O.LastTick[i] >= tick - Hour && O.LastFn[i] != Fn.None) R.Acted++;
            }
            TargetLineage.Add(lin);
            TargetMeanSpecialist.Add(specN > 0 ? specSum / (float)specN : -1f);
            TargetClones.Clear();
            foreach (var kv in cloneCount)
                TargetClones.Add(new CloneShare { Clone = kv.Key, Lineage = kv.Key < w.Clones.Count ? w.Clones[kv.Key].Lineage : -1, Count = kv.Value });
            TargetClones.Sort((a, b) => a.Count != b.Count ? b.Count.CompareTo(a.Count) : a.Clone.CompareTo(b.Clone));
            var res = new int[NC];
            for (int c = 0; c < NC; c++)
            {
                var R = Regions[c];
                res[c] = R.Residents;
                if (R.Residents > 0) R.MeanWellbeing /= R.Residents;
                Need worst = Need.None; int wc = 0;
                for (int k = 1; k <= 6; k++) if (R.WorstCount[k] > wc) { wc = R.WorstCount[k]; worst = (Need)k; }
                int crit = integrityCrit[c] > 0 ? integrityCrit[c] : 100;
                float crowdNow = w.PoolSig[(c * 3 + 1) * World.NSig + Sig.Crowding];
                float minT = -1f;
                for (int t = 0; t < NT; t++)
                {
                    int dz = Design[c * NT + t];
                    if (dz > 0) { float q = R.ByType[t] / (float)dz; if (minT < 0f || q < minT) minT = q; }
                }
                R.Inputs = new RegionInputs
                {
                    MinTypeRatio = minT,
                    Population = R.Residents, Design = DesignTotal[c], MeanWellbeing = R.MeanWellbeing,
                    DistressedShare = R.Residents > 0 ? R.Distressed / (float)R.Residents : 0f,
                    UneasyShare = R.Residents > 0 ? R.Uneasy / (float)R.Residents : 0f,
                    Worst = worst, WorstShare = R.Residents > 0 ? wc / (float)R.Residents : 0f,
                    Damage = w.PoolSig[(c * 3 + 1) * World.NSig + Sig.Damage] / (float)crit,
                    CrowdRatio = crowd0[c] > 0 ? crowdNow / crowd0[c] : 1f,
                    Activity = R.Residents > 0 ? R.Acted / (float)R.Residents : 0f,
                };
                R.State = RegionCondition.Judge(R.Inputs);
            }
            Residents.Add(res);

            // organism
            int p0 = w.Count0Role(Role.Pump), n0 = w.Count0Role(Role.Neuron);
            Organism = new OrganismInputs
            {
                Dead = w.OrganismDead,
                HeartPermille = p0 > 0 ? w.CountRole(Role.Pump) * 1000 / p0 : 1000,
                NeuronPermille = n0 > 0 ? w.CountRole(Role.Neuron) * 1000 / n0 : 1000,
                FatPermille = Fat0 > 0 ? (int)(fat * 1000 / Fat0) : 1000,
                GlucosePermille = Glucose0 > 0 ? (int)(ArtGlucose[ArtGlucose.Count - 1] * 1000 / Glucose0) : 1000,
                O2Permille = O20 > 0 ? (int)(ArtO2[ArtO2.Count - 1] * 1000 / O20) : 1000,
                WaterPermille = Water0 > 0 ? (int)(water * 1000 / Water0) : 1000,
            };
            OrganismFace = OrganismCondition.Judge(Organism, out OrganismWorst);

            if (SampleTicks.Count > 1) DetectStateEvents(tick, lin);
            Array.Clear(hourCause, 0, hourCause.Length); Array.Clear(hourCauseComp, 0, hourCauseComp.Length);
            Version++;
        }

        void DetectStateEvents(int tick, int[] lin)
        {
            // fixation or loss of a founder lineage in the target tissue (lineages 1 and 2; only when both were present at the start)
            if (Evo && TargetType >= 0 && TargetLineage[0][1] > 0 && TargetLineage[0][2] > 0 && !fixLogged)
            {
                string tb = bio.Type(TypeName(TargetType)), ta = alien.Type(TypeName(TargetType));
                for (int l = 1; l <= 2; l++)
                {
                    if (lineageLost[l] || lin[l] > 0) continue;
                    lineageLost[l] = true;
                    int other = 3 - l;
                    string nb = l == 2 ? "variant" : "reference", na = l == 2 ? "odd" : "old";
                    Log(tick, TimelineKind.Loss, TargetComp, "The " + nb + " lineage is lost from the " + tb + "s", "The " + na + " lineage is gone from the " + ta + "s");
                    if (lin[other] > 0)
                    {
                        fixLogged = true;
                        string ob = other == 2 ? "variant" : "reference", oa = other == 2 ? "odd" : "old";
                        Log(tick, TimelineKind.Fixation, TargetComp, "Fixation: the " + ob + " lineage holds all " + lin[other] + " " + tb + "s", "The " + oa + " lineage now holds every " + ta + " (" + lin[other] + ")");
                    }
                }
            }
            for (int c = 0; c < NC; c++)
            {
                var R = Regions[c];
                string rb = bio.Region(W.Comps[c].Name), ra = alien.Region(W.Comps[c].Name);
                int d = DesignTotal[c];
                if (d >= 4)
                {
                    if (!R.BelowHalf && R.Residents * 2 < d)
                    {
                        R.BelowHalf = true;
                        Log(tick, TimelineKind.PopulationLow, c, "The " + rb + " falls below half its design population (" + R.Residents + " of " + d + ")", ra + " is half empty (" + R.Residents + " of " + d + ")");
                    }
                    else if (R.BelowHalf && R.Residents * 4 >= d * 3)
                    {
                        R.BelowHalf = false;
                        Log(tick, TimelineKind.PopulationRecovered, c, "The " + rb + " recovers to " + R.Residents + " of " + d, ra + " fills again (" + R.Residents + " of " + d + ")");
                    }
                }
                // distress: at least 3 residents and a tenth of the region; re-armed after two calm days
                if (R.Distressed >= 3 && R.Distressed * 10 >= R.Residents)
                {
                    if (!R.DistressSeen)
                    {
                        R.DistressSeen = true;
                        Need wn = Need.None; int wc = 0;
                        for (int k = 1; k <= 6; k++) if (R.WorstCount[k] > wc) { wc = R.WorstCount[k]; wn = (Need)k; }
                        Log(tick, TimelineKind.FirstDistress, c, "First distressed creatures in the " + rb + " (" + R.Distressed + ", worst need " + bio.NeedName(wn) + ")",
                            "Cries of distress in " + ra + " (" + R.Distressed + ", lacking " + alien.NeedName(wn) + ")");
                    }
                    R.CalmHours = 0;
                }
                else if (R.DistressSeen && R.Distressed == 0 && ++R.CalmHours >= 48) R.DistressSeen = false;
            }
            // a wave of deaths by one cause: at least 25 in the hour and four times the cause's recent hourly rate
            for (int k = 1; k < CauseInfo.Count; k++)
            {
                int n = hourCause[k];
                if (waveQuiet[k] > 0) waveQuiet[k]--;
                if (SampleTicks.Count > 24 && n >= 25 && n >= 4f * Mathf.Max(1f, causeRate[k]) && waveQuiet[k] == 0)
                {
                    waveQuiet[k] = 12;
                    int where = -1, most = 0;
                    for (int c = 0; c < NC; c++)
                    {
                        int dc = hourCauseComp[c * CauseInfo.Count + k];
                        if (dc > most) { most = dc; where = c; }
                    }
                    Log(tick, TimelineKind.DeathWave, where, "Wave of deaths: " + n + " cells died of " + CauseInfo.Names[k].ToLowerInvariant() + " in the last hour",
                        "A dying-wave: " + n + " creatures fell to " + alien.CauseName(k) + " in one hour");
                }
                causeRate[k] = causeRate[k] * (23f / 24f) + n / 24f;
            }
        }

        // ---------------- queries for panels ----------------

        public int Last => SampleTicks.Count - 1;

        /// <summary>Sample index at or before a number of hours back.</summary>
        public int Back(int hours) => Math.Max(0, Last - hours);

        public int RecentBirths(int comp, int hours = WindowHours) => Births[comp] - BirthsCum[Back(hours)][comp];
        public int RecentDeaths(int comp, int hours = WindowHours) => Deaths[comp] - DeathsCum[Back(hours)][comp];

        /// <summary>Net recipe production (+) or consumption (-) of a substance in a compartment over the recent window, from
        /// the ledger's RecipeNetComp, with the window's length in ticks. False before two samples exist.</summary>
        public bool RecipeWindow(int comp, int s, out long net, out int ticks)
        {
            net = 0; ticks = 0;
            if (ringCount < 2) return false;
            int newest = (ringCount - 1) % recipeRing.Length;
            int oldestIdx = ringCount >= recipeRing.Length ? ringCount % recipeRing.Length : 0;
            net = recipeRing[newest][comp * S.Count + s] - recipeRing[oldestIdx][comp * S.Count + s];
            ticks = ringTick[newest] - ringTick[oldestIdx];
            return true;
        }

        public float PulseRate => Pump0 > 0 ? W.PumpWorkPrev / (float)Pump0 : 1f;    // World.PumpWorkPrev against tick 0
        public float BreathRate => Breath0 > 0 ? W.BreathWorkPrev / (float)Breath0 : 1f; // World.BreathWorkPrev against tick 0

        /// <summary>Timeline as text (both namings).</summary>
        public string TimelineText(bool alienNames)
        {
            var sb = new StringBuilder();
            foreach (var e in Events) sb.Append(CreatureInspector.Clock(e.AtTick)).Append("  ").AppendLine(e.Text(alienNames));
            return sb.ToString();
        }
    }
}
