using System;
using System.Collections.Generic;
using System.IO;
using Cell.Sim.Fixtures;

namespace Cell.Sim.Game
{
    /// <summary>Measured state of the organism, read from the kernel every <see cref="GameSession.MeasureEvery"/> ticks.</summary>
    public struct Vitals
    {
        public long ArtO2, ArtGlucose, ArtAmino, ArtFatty, BodyWater, StoredFat, Pathogen;
        public int FatFullPermille, Live, MeanDamagePermille, AgeingPermille, SenescentStemPermille;
        /// <summary>0 to 100: the weakest of oxygen, fuel, water, organs and integrity.</summary>
        public int Condition;
        public string Weakest;
    }

    public sealed class GameStats
    {
        public int Miracles, Rejected, PowerSpentMilli, ChallengesFaced, ChallengesSurvived, AutonomousYears, Smitten, Orders;
        public readonly int[] ByPower = new int[12];
        public int LastMiracleTick = -1;
        public int ReachedTargetTick = -1;

        public void Write(BinaryWriter b)
        {
            b.Write(Miracles); b.Write(Rejected); b.Write(PowerSpentMilli); b.Write(ChallengesFaced); b.Write(ChallengesSurvived); b.Write(AutonomousYears);
            b.Write(Smitten); b.Write(Orders); foreach (var v in ByPower) b.Write(v); b.Write(LastMiracleTick); b.Write(ReachedTargetTick);
        }
        public void Read(BinaryReader b)
        {
            Miracles = b.ReadInt32(); Rejected = b.ReadInt32(); PowerSpentMilli = b.ReadInt32(); ChallengesFaced = b.ReadInt32(); ChallengesSurvived = b.ReadInt32(); AutonomousYears = b.ReadInt32();
            Smitten = b.ReadInt32(); Orders = b.ReadInt32(); for (int k = 0; k < ByPower.Length; k++) ByPower[k] = b.ReadInt32(); LastMiracleTick = b.ReadInt32(); ReachedTargetTick = b.ReadInt32();
        }
    }

    /// <summary>G2-G4 (MVP.md): one game. Owns the Life simulation, the miracle meter, possession, the challenge plan, alerts,
    /// stages, statistics and the command history. Every change a player makes goes through <see cref="Submit"/> and is applied
    /// at the start of the next tick (before scenario events and World.Step), so a run is a pure function of its config and its
    /// command history: <see cref="Replay"/> rebuilds it. Integer arithmetic only.</summary>
    public sealed class GameSession
    {
        public const int MeasureEvery = 60;
        public readonly GameConfig Cfg;
        public readonly Simulation Sim;
        public World W => Sim.W;
        public readonly List<Challenge> Plan;
        public int PowerMilli;
        public int PossessedBorn = int.MinValue;
        /// <summary>Every command applied (done or rejected), in order. Replaying it reproduces the run.</summary>
        public readonly List<Command> History = new List<Command>();
        /// <summary>Alerts raised since the consumer last called <see cref="TakeAlerts"/> (the viewer drains it every frame).</summary>
        public readonly List<Alert> NewAlerts = new List<Alert>();
        /// <summary>The most recent alerts and milestones (bounded).</summary>
        public readonly List<Alert> Log = new List<Alert>();
        public const int LogMax = 400;
        public readonly GameStats Stats = new GameStats();
        public Vitals V;
        public Stage Stage;
        public bool Ended;
        readonly List<Command> pending = new List<Command>();
        Command pendingOrder;

        // alert state (saved)
        readonly int[] present;      // per type: 1 if the type had cells at the last measurement
        readonly int[] everSeen;     // per type: 1 once the type has had cells
        readonly SortedDictionary<string, int> cooldown = new SortedDictionary<string, int>(StringComparer.Ordinal);
        int liveDayAgo, nextChallenge, waterRefIdx;
        readonly long[] waterRing = new long[20];

        GameSession(GameConfig cfg, World w) : this(cfg, w, ChallengeDirector.Plan(cfg)) { }

        GameSession(GameConfig cfg, World w, List<Challenge> plan)
        {
            Cfg = cfg;
            Plan = plan;
            Sim = new Simulation(w, ChallengeDirector.Build(Plan, "Life game (" + cfg.Mode + ", seed " + cfg.Seed + ")"));
            PowerMilli = cfg.Mode == GameMode.Guardian ? cfg.StartPowerMilli : cfg.MaxPowerMilli;
            present = new int[w.CountByType.Length]; everSeen = new int[w.CountByType.Length];
        }

        /// <summary>A new game from one founding cell.</summary>
        public static GameSession New(GameConfig cfg)
        {
            var reg = Registry.Default;
            var w = new LifeFixture().Build(cfg.Seed, reg);
            w.WearOddsTicks = cfg.WearOddsTicks;
            // lineages on (M1 changes no behaviour: reference genes, no draws); somatic mutation (M2) when configured
            var evo = new EvoConfig { Mode = cfg.SomaticPermille > 0 ? EvoMode.M2 : EvoMode.M1, MutPermille = cfg.SomaticPermille, MutStep = 100, Seed = cfg.Seed };
            if (cfg.SomaticPermille > 0)
            {
                evo.MutableGenes.Add(Gene.CrowdSense);
                for (int t = 1; t < reg.TypeById.Length; t++) { var td = reg.TypeById[t]; if (td != null && td.B.Family != "Embryo") evo.MutableTypes.Add(t); }
            }
            w.EnableEvo(evo);
            var g = new GameSession(cfg, w);
            g.Measure();
            return g;
        }

        /// <summary>K1 laboratory and counterfactuals: a session on a world loaded from a checkpoint (the caller's copy) with an
        /// explicit challenge plan instead of the config's. Its scenario is ChallengeDirector.Build(plan), so a plan that equals
        /// the run's own up to the checkpoint continues it exactly. Not for saves: GameSession.Load rebuilds the config's plan.</summary>
        public static GameSession Branch(GameConfig cfg, World w, List<Challenge> plan)
        {
            var g = new GameSession(cfg, w, plan ?? new List<Challenge>());
            for (int t = 0; t < g.present.Length; t++) if (w.CountByType[t] > 0) { g.present[t] = 1; g.everSeen[t] = 1; }
            g.Measure();
            return g;
        }

        public Stage StageNow()
        {
            if (W.Tick < GameTime.BirthTick) return Stage.Genesis;
            int y = GameTime.AgeTenths(W) / 10;
            if (y < 2) return Stage.Independence;
            if (y < 18) return Stage.Growth;
            if (y >= 65 || (y >= 45 && V.AgeingPermille >= 450)) return Stage.Decline;
            if (y < 45) return Stage.Prosperity;
            return Stage.Adversity;
        }

        public static readonly string[] StageNames = { "Genesis", "Independence", "Growth", "Prosperity", "Adversity", "Decline" };

        // ------------------------------------------------------------------ commands

        /// <summary>Queues a command for the start of the next tick. Returns its preview at submission (cost, validity).</summary>
        public Preview Submit(Command c)
        {
            var p = Resolve(c, false);
            pending.Add(c);
            return p;
        }

        public Preview PreviewOf(Command c) => Resolve(c, false);

        public int PossessedCell => W.PossessedCell;

        int CostFor(int whole) => Cfg.Mode == GameMode.Sandbox ? 0 : whole;

        Preview Bad(string why) => new Preview { Valid = false, Reason = why, Effect = "" };

        bool CellOk(Command c, out string why)
        {
            why = "";
            if (c.Cell < 0 || c.Cell >= W.HighWater || !W.IsAlive(c.Cell)) { why = "that creature is not alive"; return false; }
            if (c.CellBorn != int.MinValue && W.BornTickOf(c.Cell) != c.CellBorn) { why = "that creature is gone"; return false; }
            return true;
        }

        bool CompOk(int comp) => comp >= 0 && W.LocalOfCompSafe(comp) >= 0;

        /// <summary>Validates a command against the current state and, if execute is set, performs it.</summary>
        Preview Resolve(Command c, bool execute)
        {
            if (Ended) return Bad("the life has ended");
            if (Cfg.Mode == GameMode.Observer) return Bad("observer mode: no intervention");
            bool onCell = c.Cell >= 0;
            string why;
            int cost; string effect;
            var w = W;
            switch (c.Power)
            {
                case Power.Nourish:
                case Power.Hydrate:
                {
                    int s = c.Power == Power.Hydrate ? S.Water : c.Param;
                    if (s != S.Glucose && s != S.AminoAcid && s != S.FattyAcid && s != S.Water) return Bad("choose glucose, amino acids or fatty acids");
                    long dose = s == S.Water ? Budget.DailyWater / 6 : s == S.Glucose ? Budget.DailyGlucose / 3 : s == S.AminoAcid ? Budget.DailyAminoAcid / 3 : Budget.DailyFattyAcid / 3;
                    cost = CostFor(10);
                    if (onCell)
                    {
                        if (!CellOk(c, out why)) return Bad(why);
                        int amt = (int)(dose / 30);
                        effect = $"{amt} {S.Names[s]} straight into this creature";
                        if (execute) w.DivineIntoCell(c.Cell, s, amt);
                    }
                    else
                    {
                        if (!CompOk(c.Comp)) return Bad("choose an organ");
                        bool gut = c.Comp == Budget.CGut && w.FindExteriorPool(Iface.GutLumen) >= 0;
                        int pool = gut ? w.FindExteriorPool(Iface.GutLumen) : w.BloodPool(c.Comp);
                        effect = $"{dose} {S.Names[s]} into the {(gut ? "gut lumen" : CompName(c.Comp) + " blood")}";
                        if (execute) w.DivineIn(pool, s, dose);
                    }
                    break;
                }
                case Power.Oxygenate:
                {
                    cost = CostFor(10);
                    if (onCell)
                    {
                        if (!CellOk(c, out why)) return Bad(why);
                        effect = "5000 O2 straight into this creature";
                        if (execute) w.DivineIntoCell(c.Cell, S.O2, 5000);
                    }
                    else
                    {
                        if (!CompOk(c.Comp)) return Bad("choose an organ");
                        int bp = w.BloodPool(c.Comp), tp = w.TissuePool(c.Comp);
                        long a = w.PoolVol[bp] * 30, b2 = w.PoolVol[tp] * 30;
                        effect = $"{a + b2} O2 into the {CompName(c.Comp)}";
                        if (execute) { w.DivineIn(bp, S.O2, a); w.DivineIn(tp, S.O2, b2); }
                    }
                    break;
                }
                case Power.Heal:
                {
                    if (onCell)
                    {
                        if (!CellOk(c, out why)) return Bad(why);
                        int dmg = w.DamageOf(c.Cell) - w.WearOf(c.Cell);
                        if (dmg <= 0) return Bad("this creature has no damage that can heal (wear is permanent)");
                        cost = CostFor(5); effect = $"heals {dmg} damage";
                        if (execute) w.Heal(c.Cell, dmg);
                    }
                    else
                    {
                        if (!CompOk(c.Comp)) return Bad("choose an organ");
                        int n = 0;
                        ForCellsIn(c.Comp, i => { if (w.DamageOf(i) > w.WearOf(i)) n++; });
                        if (n == 0) return Bad("no damaged creature there");
                        cost = CostFor(15 + Math.Max(0, n - 20) / 4); effect = $"heals {n} damaged creatures";
                        if (execute) ForCellsIn(c.Comp, i => w.Heal(i, 600));
                    }
                    break;
                }
                case Power.Cleanse:
                {
                    if (onCell || !CompOk(c.Comp)) return Bad("choose an organ");
                    int bp = w.BloodPool(c.Comp), tp = w.TissuePool(c.Comp);
                    long waste = w.PoolAmt[bp * World.PS + S.Urea] + w.PoolAmt[tp * World.PS + S.Urea] + w.PoolAmt[bp * World.PS + S.Lactate] + w.PoolAmt[tp * World.PS + S.Lactate]
                        + (w.PoolAmt[bp * World.PS + S.CO2] + w.PoolAmt[tp * World.PS + S.CO2]) / 2;
                    if (waste <= 0) return Bad("no waste there");
                    cost = CostFor(15); effect = $"removes {waste} waste (urea, lactate, half the CO2)";
                    if (execute)
                        foreach (int p in new[] { bp, tp })
                        {
                            w.DivineOut(p, S.Urea, w.PoolAmt[p * World.PS + S.Urea]); w.DivineOut(p, S.Lactate, w.PoolAmt[p * World.PS + S.Lactate]);
                            w.DivineOut(p, S.CO2, w.PoolAmt[p * World.PS + S.CO2] / 2);
                        }
                    break;
                }
                case Power.Energise:
                {
                    if (onCell)
                    {
                        if (!CellOk(c, out why)) return Bad(why);
                        int amt = Math.Max(200, w.UpkeepOf(c.Cell) * 240);
                        cost = CostFor(5); effect = $"{amt} ATP for this creature";
                        if (execute) w.DivineAtp(c.Cell, amt);
                    }
                    else
                    {
                        if (!CompOk(c.Comp)) return Bad("choose an organ");
                        int n = 0; ForCellsIn(c.Comp, i => n++);
                        if (n == 0) return Bad("no creatures there");
                        cost = CostFor(20 + Math.Max(0, n - 20) / 2); effect = $"two hours of ATP for {n} creatures";
                        if (execute) ForCellsIn(c.Comp, i => w.DivineAtp(i, Math.Max(100, w.UpkeepOf(i) * 120)));
                    }
                    break;
                }
                case Power.Inspire:
                {
                    if (onCell || !CompOk(c.Comp)) return Bad("choose an organ");
                    int level = InspireLevel(c.Param);
                    if (level <= 0) return Bad("choose insulin, Epo, nerve drive or work demand");
                    cost = CostFor(5); effect = $"{Sig.Names[c.Param]} signal +{level} in the {CompName(c.Comp)}";
                    if (execute)
                    {
                        w.Inspire(w.TissuePool(c.Comp), c.Param, level);
                        if (Sig.BloodBorne(c.Param)) w.Inspire(w.BloodPool(c.Comp), c.Param, level);
                    }
                    break;
                }
                case Power.Smite:
                {
                    cost = CostFor(15);
                    if (onCell)
                    {
                        if (!CellOk(c, out why)) return Bad(why);
                        effect = "destroys this creature (its matter returns to the fluid)";
                        if (execute) { if (w.PossessedCell == c.Cell) ReleaseNow("the possessed creature was destroyed"); w.Smite(c.Cell); Stats.Smitten++; }
                    }
                    else
                    {
                        if (!CompOk(c.Comp)) return Bad("choose an organ or a creature");
                        int bp = w.BloodPool(c.Comp), tp = w.TissuePool(c.Comp);
                        long load = w.Pathogen[bp] + w.Pathogen[tp];
                        if (load <= 0) return Bad("no pathogens there");
                        long kill = Math.Max(25000, load / 2);
                        effect = $"destroys {Math.Min(kill, load)} of {load} pathogens there";
                        if (execute) { long r = w.SmitePathogen(tp, kill); w.SmitePathogen(bp, kill - r); }
                    }
                    break;
                }
                case Power.Bless:
                {
                    if (!onCell) return Bad("choose a creature");
                    if (!CellOk(c, out why)) return Bad(why);
                    if (!w.EvoOn) return Bad("heredity is not tracked in this world");
                    if (c.Param < 0 || c.Param >= Gene.Count) return Bad("choose a heritable trait");
                    cost = CostFor(30);
                    int v = Math.Max(Gene.Min[c.Param], Math.Min(Gene.Max[c.Param], c.Value));
                    effect = $"{Gene.Names[c.Param]} {w.CGene[c.Cell * Gene.Count + c.Param]} -> {v}, inherited by its daughters";
                    if (execute) w.SetGene(c.Cell, c.Param, v);
                    break;
                }
                case Power.Possess:
                {
                    if (!CellOk(c, out why)) return Bad(why);
                    if (w.RuleIdsOf(c.Cell).Length == 0) return Bad("this creature only drifts; it has no actions to command");
                    if (w.PossessedCell == c.Cell) return Bad("already possessed");
                    cost = CostFor(Cfg.PossessCost); effect = "take control of this creature";
                    if (execute) { if (w.PossessedCell >= 0) ReleaseNow("released for another creature"); w.PossessedCell = c.Cell; w.PossessOrder = -1; PossessedBorn = w.BornTickOf(c.Cell); }
                    break;
                }
                case Power.Order:
                {
                    if (w.PossessedCell < 0) return Bad("possess a creature first");
                    if (!w.IsAlive(w.PossessedCell) || w.BornTickOf(w.PossessedCell) != PossessedBorn) return Bad("the possessed creature is gone");
                    if (Array.IndexOf(w.RuleIdsOf(w.PossessedCell), c.Param) < 0) return Bad("this creature cannot do that");
                    cost = CostFor(Cfg.OrderCost); effect = "order: " + RuleName(c.Param);
                    if (execute) { w.PossessOrder = c.Param; pendingOrder = c; }
                    break;
                }
                case Power.Release:
                {
                    if (w.PossessedCell < 0) return Bad("no creature is possessed");
                    cost = 0; effect = "let the creature go";
                    if (execute) ReleaseNow("released");
                    break;
                }
                default: return Bad("unknown power");
            }
            if (cost * 1000 > PowerMilli) return new Preview { Valid = false, Cost = cost, Reason = "not enough power", Effect = effect };
            return new Preview { Valid = true, Cost = cost, Reason = "", Effect = effect };
        }

        static int InspireLevel(int ch) => ch == Sig.Insulin ? 500 : ch == Sig.Epo ? 400 : ch == Sig.NeuralDrive ? 100 : ch == Sig.Demand ? 5 : 0;

        void ForCellsIn(int comp, Action<int> f)
        {
            int l = W.LocalOfCompSafe(comp); if (l < 0) return;
            for (int i = 0; i < W.HighWater; i++)
                if (W.IsAlive(i) && W.PoolOf(i) / 3 == l && W.PoolOf(i) % 3 != 2) f(i);
        }

        public string CompName(int comp) { int l = W.LocalOfCompSafe(comp); return l >= 0 ? W.Comps[l].Name : "?"; }
        /// <summary>Player-facing action label: the primitive (Absorb, Transport, Divide, ...) and the rule name in words.</summary>
        public static string RuleName(int id)
        {
            if (!Registry.Default.Rules.Has(id)) return "rule " + id;
            var r = Registry.Default.Rules.Get(id);
            var sb = new System.Text.StringBuilder();
            string n = r.Name.StartsWith("Life") ? r.Name.Substring(4) : r.Name;
            for (int k = 0; k < n.Length; k++) { if (k > 0 && char.IsUpper(n[k]) && !char.IsUpper(n[k - 1])) sb.Append(' '); sb.Append(k == 0 ? n[k] : char.ToLowerInvariant(n[k])); }
            return r.Fn + ": " + sb;
        }

        void ReleaseNow(string why)
        {
            if (W.PossessedCell < 0) return;
            W.PossessedCell = -1; W.PossessOrder = -1; PossessedBorn = int.MinValue;
            Raise(AlertLevel.Info, "possession", "Possession ended: " + why, false, 0);
        }

        void ApplyPending()
        {
            for (int k = 0; k < pending.Count; k++)
            {
                var c = pending[k];
                c.Tick = W.Tick;
                var p = Resolve(c, false);
                if (!p.Valid) { c.Status = CmdStatus.Rejected; c.Result = p.Reason; c.Cost = 0; Stats.Rejected++; History.Add(c); continue; }
                Resolve(c, true);
                c.Cost = p.Cost; c.Result = p.Effect;
                if (c.Power == Power.Order) { c.Status = CmdStatus.Pending; PowerMilli -= p.Cost * 1000; }   // reserved; refunded if refused
                else
                {
                    c.Status = CmdStatus.Done; PowerMilli -= p.Cost * 1000; Stats.PowerSpentMilli += p.Cost * 1000;
                    if (c.Power != Power.Release) { Stats.Miracles++; Stats.ByPower[(int)c.Power]++; Stats.LastMiracleTick = W.Tick; }
                }
                History.Add(c);
            }
            pending.Clear();
        }

        // ------------------------------------------------------------------ stepping

        /// <summary>One tick: commands, then the simulation tick, then possession, power, challenges, alerts and the end check.</summary>
        public void Step()
        {
            if (Ended) return;
            ApplyPending();
            W.PossessResult = World.PossessNone;
            Sim.StepTick();
            AfterTick();
        }

        /// <summary>Steps until the given tick, the end of the life, or (stopOnPause) the first alert that asks for a pause.</summary>
        public int RunUntil(int tick, bool stopOnPause)
        {
            int n = 0;
            while (W.Tick < tick && !Ended)
            {
                int before = NewAlerts.Count;
                Step(); n++;
                if (stopOnPause) for (int k = before; k < NewAlerts.Count; k++) if (NewAlerts[k].Pause) return n;
            }
            return n;
        }

        void AfterTick()
        {
            var w = W;
            if (pendingOrder != null)
            {
                var c = pendingOrder; pendingOrder = null;
                if (w.PossessResult == World.PossessAccepted) { c.Status = CmdStatus.Done; Stats.Orders++; Stats.PowerSpentMilli += c.Cost * 1000; Stats.Miracles++; Stats.ByPower[(int)Power.Order]++; Stats.LastMiracleTick = c.Tick; }
                else { c.Status = CmdStatus.Rejected; PowerMilli += c.Cost * 1000; c.Result = "refused: the creature could not do that now (ATP, materials, space or niche)"; c.Cost = 0; Stats.Rejected++; }
            }
            if (w.PossessedCell >= 0 && (!w.IsAlive(w.PossessedCell) || w.BornTickOf(w.PossessedCell) != PossessedBorn)) ReleaseNow("the creature died");

            if (Cfg.Mode == GameMode.Guardian)
            {
                int day = Cfg.RechargeMilliPerDay;
                PowerMilli += day / Budget.TicksPerDay + (w.Tick % Budget.TicksPerDay < day % Budget.TicksPerDay ? 1 : 0);
                if (PowerMilli > Cfg.MaxPowerMilli) PowerMilli = Cfg.MaxPowerMilli;
            }

            // challenges: warning one day ahead, start, survived at the end
            foreach (var c in Plan)
            {
                if (c.Warn == w.Tick) Raise(AlertLevel.Warning, "warn" + c.Start, $"Omen: {c.Name} tomorrow ({c.Describe()})", true, 0);
                if (c.Start == w.Tick) { Stats.ChallengesFaced++; Raise(AlertLevel.Warning, "start" + c.Start, $"{c.Name} has begun: {c.Describe()}", true, 0); }
                if (c.End == w.Tick && !w.OrganismDead) { Stats.ChallengesSurvived++; Raise(AlertLevel.Info, "end" + c.Start, $"{c.Name} is over; the body survived it", false, 0); }
            }

            if (w.Tick == GameTime.BirthTick + 1) Raise(AlertLevel.Info, "birth", "Birth! The cord is cut: the body must now breathe, eat and drink for itself", true, 0);

            // autonomous years: a whole year after birth with no miracle
            int age = GameTime.AgeTicks(w);
            if (age > 0 && age % GameTime.TicksPerYear == 0 && (Stats.LastMiracleTick < 0 || Stats.LastMiracleTick < w.Tick - GameTime.TicksPerYear)) Stats.AutonomousYears++;
            if (age == GameTime.TargetYears * GameTime.TicksPerYear && !w.OrganismDead)
            {
                Stats.ReachedTargetTick = w.Tick;
                Raise(AlertLevel.Info, "target", $"{GameTime.TargetYears} years! The life has reached old age. It may live on.", true, 0);
            }

            if (w.Tick % MeasureEvery == 0) { Measure(); Watch(); }

            if (w.OrganismDead && !Ended)
            {
                Ended = true;
                Raise(AlertLevel.Critical, "death", "The organism has died: " + w.DeathCause, true, 0);
            }
        }

        // ------------------------------------------------------------------ measurement and alerts

        public void Measure()
        {
            var w = W; var v = new Vitals();
            int art = w.LocalOfCompSafe(Budget.CArterial) >= 0 ? w.BloodPool(Budget.CArterial) : -1;
            if (art >= 0 && w.PoolVol[art] > 0)
            {
                long vol = w.PoolVol[art];
                v.ArtO2 = w.PoolAmt[art * World.PS + S.O2] * 1000 / vol; v.ArtGlucose = w.PoolAmt[art * World.PS + S.Glucose] * 1000 / vol;
                v.ArtAmino = w.PoolAmt[art * World.PS + S.AminoAcid] * 1000 / vol; v.ArtFatty = w.PoolAmt[art * World.PS + S.FattyAcid] * 1000 / vol;
            }
            for (int p = 0; p < w.NP; p++) { v.BodyWater += w.PoolAmt[p * World.PS + S.Water]; v.Pathogen += w.Pathogen[p]; }
            long dmg = 0, wear = 0; int n = 0, stems = 0, senescent = 0, fatCells = 0;
            for (int i = 0; i < w.HighWater; i++)
            {
                if (!w.IsAlive(i)) continue;
                v.BodyWater += w.SlotOf(i, S.Water);
                int t = w.TypeIdOf(i);
                if (t == Budget.TFatCell) { v.StoredFat += w.SlotOf(i, S.StoredFat); fatCells++; }
                if (t == Budget.TRedCell || t == Budget.TPlatelet) continue;
                n++; dmg += w.DamageOf(i) - w.WearOf(i); wear += w.WearOf(i);   // damage above the irreversible wear (injury now), and the wear (age)
                if (t == Budget.TBloodStem) { stems++; if (w.WearOf(i) >= Budget.LifeSenescentWear) senescent++; }
            }
            v.Live = w.Live;
            v.MeanDamagePermille = n > 0 ? (int)(dmg * 1000 / n / Budget.DamageMax) : 0;
            v.AgeingPermille = n > 0 ? (int)(wear * 1000 / n / Budget.DamageMax) : 0;
            v.SenescentStemPermille = stems > 0 ? senescent * 1000 / stems : (w.Tick > GameTime.BirthTick ? 1000 : 0);
            v.FatFullPermille = fatCells > 0 ? (int)Math.Min(1000, v.StoredFat * 1000 / ((long)fatCells * Budget.LifeFatCellCap)) : 0;

            // condition: the weakest part, 0-100 (after birth; before birth, the share of organs formed)
            int best = 100; string weak = "";
            void Part(int score, string name) { score = Math.Max(0, Math.Min(100, score)); if (score < best) { best = score; weak = name; } }
            if (w.Tick >= GameTime.BirthTick)
            {
                Part((int)(v.ArtO2 * 100 / 55000), "oxygen");
                Part((int)(v.ArtGlucose * 100 / 12000), "blood sugar");
                Part(v.FatFullPermille * 100 / 300 + 20, "fat reserves");
                if (waterScore < 100) Part(waterScore, "water");
                Part(100 - v.MeanDamagePermille / 4, "injury");
                Part(100 - (int)Math.Min(100, v.Pathogen / 1000), "infection");
                foreach (var t in Essential) if (everSeen[t] == 1) Part(Math.Min(100, w.CountByType[t] * 100 / Math.Max(1, DesignOf(t))), TypeTitle(t));
            }
            else
            {
                int formed = 0; foreach (var t in Essential) if (w.CountByType[t] > 0) formed++;
                Part(40 + formed * 60 / Essential.Length, "development");
            }
            v.Condition = best; v.Weakest = weak;
            V = v;
            Stage = StageNow();
        }

        /// <summary>Median body water at earlier midnights (0 until three exist): the hydration reference. A median, so that a
        /// day flooded by Hydrate miracles or drained by a challenge does not move it.</summary>
        long WaterRef()
        {
            int n = 0; foreach (var x in waterRing) if (x > 0) n++;
            if (n < 3) return 0;
            var a = new long[n]; int k = 0; foreach (var x in waterRing) if (x > 0) a[k++] = x;
            Array.Sort(a);
            return (n & 1) == 1 ? a[n / 2] : (a[n / 2 - 1] + a[n / 2]) / 2;
        }
        int waterScore = 100;

        /// <summary>Types whose loss is an organ failure, with a player-facing title.</summary>
        public static readonly int[] Essential = { Budget.TNeuron, Budget.THeartMuscle, Budget.TAlveolar, Budget.TKidneyTubule, Budget.TLiverCell, Budget.TGutLining, Budget.TSkin, Budget.TRedCell, Budget.TBloodStem, Budget.TFatCell, Budget.TBetaCell, Budget.TSkeletalMuscle };
        public static string TypeTitle(int t)
        {
            switch (t)
            {
                case Budget.TNeuron: return "brain"; case Budget.THeartMuscle: return "heart"; case Budget.TAlveolar: return "lungs"; case Budget.TKidneyTubule: return "kidneys";
                case Budget.TLiverCell: return "liver"; case Budget.TGutLining: return "gut"; case Budget.TSkin: return "skin"; case Budget.TRedCell: return "red blood cells";
                case Budget.TBloodStem: return "bone marrow"; case Budget.TFatCell: return "fat tissue"; case Budget.TBetaCell: return "pancreas"; case Budget.TSkeletalMuscle: return "muscle";
                default: return Registry.Default.TypeById[t]?.Name ?? "type " + t;
            }
        }
        static int DesignOf(int t)
        {
            var b = Registry.Default.TypeById[t]?.B;
            if (b == null || b.Place == null) return 1;
            int n = 0; for (int k = 1; k < b.Place.Length; k += 2) n += b.Place[k];
            return Math.Max(1, n * (t == Budget.TRedCell ? 1 : 1) / (t == Budget.TRedCell ? 6 : 2));   // half the design counts as healthy (red cells: a sixth)
        }

        void Watch()
        {
            var w = W; var v = V;
            int tick = w.Tick;
            // organs formed, lost, back
            for (int t = 0; t < w.CountByType.Length; t++)
            {
                if (Registry.Default.TypeById[t] == null) continue;
                bool now = w.CountByType[t] > 0;
                bool essential = Array.IndexOf(Essential, t) >= 0;
                if (now && everSeen[t] == 0) { everSeen[t] = 1; if (essential) Raise(AlertLevel.Info, "formed" + t, $"Milestone: the first {TypeTitle(t)} creatures appear", false, 0); }
                if (essential && everSeen[t] == 1 && present[t] == 1 && !now && tick > GameTime.BirthTick) Raise(AlertLevel.Critical, "lost" + t, $"Organ failure: no {TypeTitle(t)} creatures are left", true, Budget.TicksPerDay);
                if (essential && present[t] == 0 && now && everSeen[t] == 1 && tick > GameTime.BirthTick && Log.Exists(a => a.Key == "lost" + t)) Raise(AlertLevel.Info, "back" + t, $"The {TypeTitle(t)} has recovered", false, Budget.TicksPerDay);
                present[t] = now ? 1 : 0;
            }
            if (tick < GameTime.BirthTick) return;
            long reff = WaterRef();
            if (tick % Budget.TicksPerDay == 0 && tick > GameTime.BirthTick + Budget.TicksPerDay)
            {
                // hydration is judged once a day at the same hour, against the mean of earlier days (after the placenta has gone)
                // 100 down to 99 % of the median reference (normal days stay within about 0.6 % of it), 0 at 93 %
                waterScore = reff > 0 ? (int)Math.Max(0, Math.Min(100, (v.BodyWater * 100 - reff * 93) * 100 / (reff * 6))) : 100;
                if (reff > 0 && v.BodyWater * 100 < reff * 94) Raise(AlertLevel.Critical, "water", "Severe dehydration", true, 720);
                else if (reff > 0 && v.BodyWater * 100 < reff * 97) Raise(AlertLevel.Warning, "waterw", "The body is drying out", false, 720);
                // the reference learns from days that are not dry; a flooded day counts as at most 3 % above it, so it can follow a lasting rise slowly
                if (reff == 0 || v.BodyWater * 100 >= reff * 97) { waterRing[waterRefIdx] = reff == 0 ? v.BodyWater : Math.Min(v.BodyWater, reff * 103 / 100); waterRefIdx = (waterRefIdx + 1) % waterRing.Length; }
            }
            if (v.ArtO2 < 15000) Raise(AlertLevel.Critical, "o2", "Suffocation: arterial oxygen is critically low", true, 720);
            else if (v.ArtO2 < 30000) Raise(AlertLevel.Warning, "o2w", "Oxygen is running low in the blood", false, 720);
            if (v.ArtGlucose < 2000) Raise(AlertLevel.Critical, "glc", "Starvation: blood sugar is critically low", true, 720);
            else if (v.ArtGlucose < 5000) Raise(AlertLevel.Warning, "glcw", "Blood sugar is low", false, 720);
            if (v.FatFullPermille < 100 && tick > GameTime.BirthTick + GameTime.TicksPerYear) Raise(AlertLevel.Warning, "fat", "Fat reserves are nearly gone", true, Budget.TicksPerDay * 2);
            if (v.Pathogen > 20000) Raise(AlertLevel.Warning, "infect", $"Infection: {v.Pathogen / 1000}k pathogens in the body", true, 720);
            if (tick % Budget.TicksPerDay == 0)
            {
                if (liveDayAgo > 0 && v.Live * 10 < liveDayAgo * 8 && tick > GameTime.BirthTick + Budget.TicksPerDay) Raise(AlertLevel.Critical, "crash", $"Population crash: {liveDayAgo} -> {v.Live} creatures in a day", true, Budget.TicksPerDay);
                liveDayAgo = v.Live;
            }
            if (v.Condition < 25) Raise(AlertLevel.Critical, "cond", $"Critical condition ({v.Condition}%): {v.Weakest}", true, Budget.TicksPerDay);
            if (Stage == Stage.Decline && !Log.Exists(a => a.Key == "decline")) Raise(AlertLevel.Info, "decline", "Old age: the creatures are wearing out and repair is slowing", true, 0);
        }

        /// <summary>Raises an alert unless the same key was raised within cooldown ticks (0: only once per key per tick).</summary>
        void Raise(AlertLevel level, string key, string text, bool pause, int cooldownTicks)
        {
            if (cooldown.TryGetValue(key, out int last) && (cooldownTicks == 0 ? last == W.Tick : W.Tick - last < cooldownTicks)) return;
            cooldown[key] = W.Tick;
            var a = new Alert { Tick = W.Tick, Level = level, Key = key, Text = text, Pause = pause };
            NewAlerts.Add(a); Log.Add(a);
            if (Log.Count > LogMax) Log.RemoveAt(0);
        }

        /// <summary>The viewer drains new alerts.</summary>
        public List<Alert> TakeAlerts() { var l = new List<Alert>(NewAlerts); NewAlerts.Clear(); return l; }

        /// <summary>The challenges that are active now, and the next one (warning window included).</summary>
        public IEnumerable<Challenge> Active() { foreach (var c in Plan) if (c.Start <= W.Tick && W.Tick < c.End) yield return c; }
        public Challenge Next() { foreach (var c in Plan) if (c.Start > W.Tick) return c; return null; }

        // ------------------------------------------------------------------ score and report

        public int Score()
        {
            int years = Math.Max(0, GameTime.AgeTenths(W)) / 10;
            return 10 * years + 25 * Stats.ChallengesSurvived + 5 * Stats.AutonomousYears + (Stats.ReachedTargetTick >= 0 ? 500 : 0) - Stats.PowerSpentMilli / 10000;
        }

        public string DeathKind()
        {
            if (!W.OrganismDead) return "alive";
            if (W.Tick < GameTime.BirthTick + 2 * GameTime.TicksPerYear) return "premature: failed development";
            string cause = (W.DeathCause ?? "").ToLowerInvariant();
            if (Stats.ReachedTargetTick >= 0) return "natural: old age";
            Challenge near = null;
            foreach (var c in Plan)
            {
                if (c.Start > W.DeathTick || W.DeathTick >= c.End + 2 * Budget.TicksPerDay) continue;
                bool match = (c.Kind == ChallengeKind.Infection && (cause.Contains("infection") || cause.Contains("sepsis"))) || ((c.Kind == ChallengeKind.Injury || c.Kind == ChallengeKind.BloodLoss) && (cause.Contains("blood") || cause.Contains("injur")));
                if (match || near == null) near = c;
                if (match) break;
            }
            bool organ = !(cause.Contains("infection") || cause.Contains("sepsis") || cause.Contains("blood"));
            if (organ && Stage == Stage.Decline) return "old age, before the target";
            if (near != null) return "premature: " + near.Name.ToLowerInvariant();
            return "premature: organ failure";
        }

        public List<string> Report()
        {
            var w = W; var r = new List<string>();
            bool natural = DeathKind().StartsWith("natural");
            r.Add(w.OrganismDead ? (natural ? "A LONG LIFE, NATURALLY ENDED" : "A LIFE CUT SHORT") : "THE LIFE GOES ON");
            r.Add($"Lifespan: {GameTime.AgeText(w)} (tick {w.Tick}, {w.Tick / Budget.TicksPerDay} simulated days)");
            r.Add($"Cause of death: {(w.OrganismDead ? w.DeathCause : "-")} ({DeathKind()})");
            r.Add($"Stage reached: {StageNames[(int)Stage]}");
            long births = 0; for (int t = 0; t < w.Ledger.Births.Length; t++) births += w.Ledger.Births[t] + w.Ledger.BurstBirths[t];
            r.Add($"Creatures born in this life: {births}; alive at the end: {w.Live}");
            r.Add($"Challenges survived: {Stats.ChallengesSurvived} of {Stats.ChallengesFaced}");
            r.Add($"Miracles performed: {Stats.Miracles} ({Stats.Rejected} refused); power spent: {Stats.PowerSpentMilli / 1000}");
            r.Add($"Years lived without intervention: {Stats.AutonomousYears}");
            int mutants = w.EvoOn ? w.Clones.Count - 1 : 0;
            r.Add($"Heritable variants (clones) that arose: {mutants}");
            r.Add($"Ageing at the end: mean wear {V.AgeingPermille / 10} %, senescent marrow stem cells {V.SenescentStemPermille / 10} %");
            r.Add("Milestones:");
            foreach (var a in Log) if (a.Key.StartsWith("formed") || a.Key == "birth" || a.Key == "target" || a.Key == "decline" || a.Key == "death") r.Add($"  {TickText(a.Tick)}: {a.Text}");
            int yrs = Math.Max(0, GameTime.AgeTenths(W)) / 10;
            r.Add($"SCORE {Score()} = {10 * yrs} for {yrs} years + {25 * Stats.ChallengesSurvived} for challenges + {5 * Stats.AutonomousYears} for years without miracles"
                + (Stats.ReachedTargetTick >= 0 ? $" + 500 for reaching {GameTime.TargetYears}" : "") + $" - {Stats.PowerSpentMilli / 10000} for power spent");
            return r;
        }

        public static string TickText(int tick)
        {
            if (tick < GameTime.BirthTick) return "gestation day " + tick / Budget.TicksPerDay;
            int t = (int)((long)(tick - GameTime.BirthTick) * 10 / GameTime.TicksPerYear);
            return "age " + t / 10 + "." + t % 10;
        }

        // ------------------------------------------------------------------ save, load, replay

        const int SaveMagic1 = 0x43474D31, SaveMagic = 0x43474D32; // "CGM1" (before K1), "CGM2" (+ challenge schedule)

        public byte[] Save()
        {
            using (var ms = new MemoryStream())
            using (var b = new BinaryWriter(ms))
            {
                b.Write(SaveMagic);
                Cfg.Write(b); b.Write((byte)Cfg.Schedule);
                var ck = Checkpoint.Save(W); b.Write(ck.Length); b.Write(ck);
                b.Write(PowerMilli); b.Write(PossessedBorn); b.Write(Ended);
                Stats.Write(b);
                foreach (var x in present) b.Write(x); foreach (var x in everSeen) b.Write(x);
                b.Write(liveDayAgo); b.Write(nextChallenge); b.Write(waterRefIdx); b.Write(waterScore); foreach (var x in waterRing) b.Write(x);
                b.Write(cooldown.Count); foreach (var kv in cooldown) { b.Write(kv.Key); b.Write(kv.Value); }
                b.Write(History.Count);
                foreach (var c in History) WriteCmd(b, c);
                b.Write(Log.Count);
                foreach (var a in Log) { b.Write(a.Tick); b.Write((byte)a.Level); b.Write(a.Key); b.Write(a.Text); b.Write(a.Pause); }
                b.Flush();
                return ms.ToArray();
            }
        }

        public static GameSession Load(byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var b = new BinaryReader(ms))
            {
                int magic = b.ReadInt32();
                if (magic != SaveMagic && magic != SaveMagic1) throw new InvalidDataException("not a Cellular Life save");
                var cfg = GameConfig.Read(b);
                if (magic == SaveMagic) cfg.Schedule = (ChallengeSchedule)b.ReadByte();
                var w = Checkpoint.Load(Registry.Default, b.ReadBytes(b.ReadInt32()));
                var g = new GameSession(cfg, w);
                g.PowerMilli = b.ReadInt32(); g.PossessedBorn = b.ReadInt32(); g.Ended = b.ReadBoolean();
                g.Stats.Read(b);
                for (int k = 0; k < g.present.Length; k++) g.present[k] = b.ReadInt32();
                for (int k = 0; k < g.everSeen.Length; k++) g.everSeen[k] = b.ReadInt32();
                g.liveDayAgo = b.ReadInt32(); g.nextChallenge = b.ReadInt32(); g.waterRefIdx = b.ReadInt32(); g.waterScore = b.ReadInt32();
                for (int k = 0; k < g.waterRing.Length; k++) g.waterRing[k] = b.ReadInt64();
                int nc = b.ReadInt32(); for (int k = 0; k < nc; k++) { string key = b.ReadString(); g.cooldown[key] = b.ReadInt32(); }
                int nh = b.ReadInt32(); for (int k = 0; k < nh; k++) g.History.Add(ReadCmd(b));
                int nl = b.ReadInt32();
                for (int k = 0; k < nl; k++) g.Log.Add(new Alert { Tick = b.ReadInt32(), Level = (AlertLevel)b.ReadByte(), Key = b.ReadString(), Text = b.ReadString(), Pause = b.ReadBoolean() });
                g.Measure();
                return g;
            }
        }

        static void WriteCmd(BinaryWriter b, Command c)
        {
            b.Write((byte)c.Power); b.Write(c.Comp); b.Write(c.Cell); b.Write(c.CellBorn); b.Write(c.Param); b.Write(c.Value); b.Write(c.Tick);
            b.Write(c.Cost); b.Write((byte)c.Status); b.Write(c.Result ?? "");
        }
        static Command ReadCmd(BinaryReader b) => new Command
        {
            Power = (Power)b.ReadByte(), Comp = b.ReadInt32(), Cell = b.ReadInt32(), CellBorn = b.ReadInt32(), Param = b.ReadInt32(), Value = b.ReadInt32(), Tick = b.ReadInt32(),
            Cost = b.ReadInt32(), Status = (CmdStatus)b.ReadByte(), Result = b.ReadString(),
        };

        /// <summary>Rebuilds a run from its config and command history, up to the given tick: the deterministic replay.</summary>
        public static GameSession Replay(GameConfig cfg, IList<Command> history, int untilTick)
        {
            var g = New(cfg);
            foreach (var c in history)
            {
                g.RunUntil(c.Tick, false);
                if (g.Ended) break;
                g.Submit(c.Clone());
            }
            g.RunUntil(untilTick, false);
            return g;
        }
    }
}
