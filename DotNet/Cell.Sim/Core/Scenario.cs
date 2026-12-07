using System;
using System.Collections.Generic;
using System.Globalization;

namespace Cell.Sim
{
    public enum EvKind : byte { Meal = 1, Water = 2, AirO2 = 3, Injury = 4, Pathogen = 5, Exertion = 6, Maternal = 7, Removal = 8, MaternalLevel = 9, Birth = 10 }

    /// <summary>A timed event. Fires at Start, then every Period ticks (0 = once) while tick &lt; End (0 = no end).</summary>
    public sealed class ScenarioEvent
    {
        public EvKind Kind;
        public int Start, Period, End;
        public int Comp = -1, Type = -1, Count = -1, Value, Duration;
        public long[] Amounts = new long[S.PoolCount];

        public bool FiresAt(int tick, int offset)
        {
            int t = tick - offset - Start;
            if (t < 0 || (End > 0 && tick - offset >= End)) return false;
            return Period > 0 ? t % Period == 0 : t == 0;
        }
    }

    /// <summary>Builds a scenario's event list. Scenario files implement <see cref="IScenario"/> and call these methods,
    /// or load text with <see cref="ScenarioText.Parse"/>. Events are a pure function of the tick, so a scenario has no
    /// runtime state and checkpoints need not store it.</summary>
    public sealed class ScenarioBuilder
    {
        public string Name = "";
        public int Days = 1;
        public readonly List<ScenarioEvent> Events = new List<ScenarioEvent>();

        ScenarioEvent Add(EvKind k, int start, int period, int end) { var e = new ScenarioEvent { Kind = k, Start = start, Period = period, End = end }; Events.Add(e); return e; }

        /// <summary>Food into the GutLumen interface.</summary>
        public ScenarioEvent Meal(int start, int period, long glucose, long aminoAcid, long fattyAcid, long water, long mineral, int end = 0)
        {
            var e = Add(EvKind.Meal, start, period, end);
            e.Amounts[S.Glucose] = glucose; e.Amounts[S.AminoAcid] = aminoAcid; e.Amounts[S.FattyAcid] = fattyAcid; e.Amounts[S.Water] = water; e.Amounts[S.Mineral] = mineral;
            return e;
        }
        public ScenarioEvent Water(int start, int period, long water, int end = 0) { var e = Add(EvKind.Water, start, period, end); e.Amounts[S.Water] = water; return e; }
        /// <summary>Air O2 as percent of normal (100 = normal, 60 = low, 0 = none).</summary>
        public ScenarioEvent AirO2(int start, int percent) { var e = Add(EvKind.AirO2, start, 0, 0); e.Value = percent; return e; }
        /// <summary>Kill up to cellsKilled cells in the compartment's tissue pool (lowest slots first), lose bloodPermille of all blood
        /// (pools and blood cells) through BodySurface, and add a Damage signal to the compartment's tissue pool.</summary>
        public ScenarioEvent Injury(int start, int comp, int cellsKilled, int bloodPermille, int damageSignal)
        { var e = Add(EvKind.Injury, start, 0, 0); e.Comp = comp; e.Count = cellsKilled; e.Value = bloodPermille; e.Duration = damageSignal; return e; }
        public ScenarioEvent Pathogen(int start, int comp, long load) { var e = Add(EvKind.Pathogen, start, 0, 0); e.Comp = comp; e.Amounts[0] = load; return e; }
        /// <summary>Sets the Demand signal in the compartment's tissue pool to level for duration ticks.</summary>
        public ScenarioEvent Exertion(int start, int period, int comp, int level, int duration, int end = 0)
        { var e = Add(EvKind.Exertion, start, period, end); e.Comp = comp; e.Value = level; e.Duration = duration; return e; }
        /// <summary>Supply into the Maternal exterior pool of the compartment (embryo).</summary>
        public ScenarioEvent Maternal(int start, int period, int comp, long[] amountsBySubstance, int end = 0)
        { var e = Add(EvKind.Maternal, start, period, end); e.Comp = comp; Array.Copy(amountsBySubstance, e.Amounts, Math.Min(amountsBySubstance.Length, S.PoolCount)); return e; }
        /// <summary>LC12: the mother's blood as a reservoir: at each firing the Maternal exterior pool of the compartment is set to the
        /// given amounts per 1000 volume (added or carried away through the Maternal interface), so the placenta, not a ration,
        /// limits what the embryo takes.</summary>
        public ScenarioEvent MaternalLevel(int start, int period, int comp, long[] per1000BySubstance, int end = 0)
        { var e = Add(EvKind.MaternalLevel, start, period, end); e.Comp = comp; Array.Copy(per1000BySubstance, e.Amounts, Math.Min(per1000BySubstance.Length, S.PoolCount)); return e; }
        /// <summary>Remove cells of a type (comp -1 = anywhere; count -1 = all), lowest slots first. Matter returns to the pool.</summary>
        /// <summary>LC17 (Life world): birth. The cord is cut and the placenta delivered (see World.Birth).</summary>
        public ScenarioEvent Birth(int start) => Add(EvKind.Birth, start, 0, 0);
        public ScenarioEvent Removal(int start, int type, int comp = -1, int count = -1) { var e = Add(EvKind.Removal, start, 0, 0); e.Type = type; e.Comp = comp; e.Count = count; return e; }

        /// <summary>Apply every event that fires at the world's current tick (before World.Step). offset shifts the scenario start.</summary>
        public void Apply(World w, int offset = 0)
        {
            int tick = w.Tick;
            for (int k = 0; k < Events.Count; k++)
            {
                var e = Events[k];
                if (e.Kind == EvKind.Exertion && e.Duration > 0)
                {
                    int t = tick - offset - e.Start - e.Duration;
                    bool ends = t >= 0 && (e.Period > 0 ? t % e.Period == 0 : t == 0) && (e.End <= 0 || tick - offset - e.Duration < e.End);
                    if (ends && w.LocalOfCompSafe(e.Comp) >= 0) w.SetSignal(w.TissuePool(e.Comp), Sig.Demand, 0);
                }
                if (!e.FiresAt(tick, offset)) continue;
                Fire(w, e);
            }
        }

        static void Fire(World w, ScenarioEvent e)
        {
            switch (e.Kind)
            {
                case EvKind.Meal:
                case EvKind.Water:
                {
                    int lumen = w.FindExteriorPool(Iface.GutLumen);
                    if (lumen < 0) return;
                    // LC19: a meal eaten to appetite (Value 1, Life world) takes the fuels at the body's appetite (permille)
                    int app = e.Kind == EvKind.Meal && e.Value == 1 && w.Graph == Graph.Life ? w.AppetitePermille() : 1000;
                    for (int s = 0; s < S.PoolCount; s++)
                        if (e.Amounts[s] > 0) w.ExternalIn(Iface.GutLumen, lumen, s, app != 1000 && (s == S.Glucose || s == S.AminoAcid || s == S.FattyAcid) ? e.Amounts[s] * app / 1000 : e.Amounts[s]);
                    return;
                }
                case EvKind.Maternal:
                {
                    int pool = e.Comp >= 0 && w.LocalOfCompSafe(e.Comp) >= 0 ? w.ExteriorPool(e.Comp) : w.FindExteriorPool(Iface.Maternal);
                    if (pool < 0) return;
                    for (int s = 0; s < S.PoolCount; s++) if (e.Amounts[s] > 0) w.ExternalIn(Iface.Maternal, pool, s, e.Amounts[s]);
                    return;
                }
                case EvKind.MaternalLevel:
                {
                    int pool = e.Comp >= 0 && w.LocalOfCompSafe(e.Comp) >= 0 ? w.ExteriorPool(e.Comp) : w.FindExteriorPool(Iface.Maternal);
                    if (pool < 0) return;
                    long vol = w.PoolVol[pool];
                    for (int s = 0; s < S.PoolCount; s++)
                    {
                        long d = e.Amounts[s] * vol / 1000 - w.PoolAmt[pool * World.PS + s];
                        if (d > 0) w.ExternalIn(Iface.Maternal, pool, s, d); else if (d < 0) w.ExternalOut(Iface.Maternal, pool, s, -d);
                    }
                    return;
                }
                case EvKind.AirO2: w.AirO2Percent = e.Value; return;
                case EvKind.Pathogen: if (w.LocalOfCompSafe(e.Comp) >= 0) w.Pathogen[w.TissuePool(e.Comp)] += e.Amounts[0]; return;
                case EvKind.Exertion: if (w.LocalOfCompSafe(e.Comp) >= 0) w.SetSignal(w.TissuePool(e.Comp), Sig.Demand, e.Value); return;
                case EvKind.Removal: w.RemoveCells(e.Type, e.Comp, e.Count, Cause.Removed); return;
                case EvKind.Birth: w.Birth(); return;
                case EvKind.Injury: w.Injure(e.Comp, e.Count, e.Value, e.Duration); return;
            }
        }
    }

    /// <summary>Text scenario format, one event per line; '#' comments; first line may be "name ..." and "days N".
    /// Line: kind key=value ... with keys at, every, until, comp, type, count, percent, blood, damage, load, level, duration,
    /// and substance names (glucose=, aminoacid=, fattyacid=, water=, mineral=, o2=, ...).
    /// Example: <c>meal at=420 every=1440 glucose=660000 aminoacid=300000 fattyacid=114000 water=500000 mineral=9000</c></summary>
    public static class ScenarioText
    {
        public static ScenarioBuilder Parse(string text, ScenarioBuilder b = null)
        {
            b = b ?? new ScenarioBuilder();
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                int hash = line.IndexOf('#'); if (hash >= 0) line = line.Substring(0, hash).Trim();
                if (line.Length == 0) continue;
                var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                string kind = parts[0].ToLowerInvariant();
                if (kind == "name") { b.Name = string.Join(" ", parts, 1, parts.Length - 1); continue; }
                if (kind == "days") { b.Days = int.Parse(parts[1], CultureInfo.InvariantCulture); continue; }
                var kv = new SortedDictionary<string, long>(StringComparer.OrdinalIgnoreCase);
                for (int i = 1; i < parts.Length; i++)
                {
                    int eq = parts[i].IndexOf('=');
                    if (eq <= 0) throw new FormatException("bad token " + parts[i]);
                    kv[parts[i].Substring(0, eq)] = long.Parse(parts[i].Substring(eq + 1), CultureInfo.InvariantCulture);
                }
                int I(string k, int d = 0) => kv.TryGetValue(k, out var v) ? (int)v : d;
                ScenarioEvent e;
                switch (kind)
                {
                    case "meal": case "water": e = b.Water(I("at"), I("every"), 0, I("until")); e.Kind = kind == "meal" ? EvKind.Meal : EvKind.Water; break;
                    case "maternal": e = b.Maternal(I("at"), I("every"), I("comp", -1), new long[S.PoolCount], I("until")); break;
                    case "airo2": e = b.AirO2(I("at"), I("percent", 100)); break;
                    case "injury": e = b.Injury(I("at"), I("comp"), I("count"), I("blood"), I("damage")); break;
                    case "pathogen": e = b.Pathogen(I("at"), I("comp"), I("load")); break;
                    case "exertion": e = b.Exertion(I("at"), I("every"), I("comp"), I("level"), I("duration"), I("until")); break;
                    case "removal": e = b.Removal(I("at"), I("type"), I("comp", -1), I("count", -1)); break;
                    case "birth": e = b.Birth(I("at")); break;
                    default: throw new FormatException("unknown event " + kind);
                }
                if (kind == "meal" && kv.TryGetValue("adlib", out var adlib)) e.Value = (int)adlib;   // LC19: eaten to appetite
                if (kind == "meal" || kind == "water" || kind == "maternal")
                    for (int s = 0; s < S.PoolCount; s++) if (kv.TryGetValue(S.Names[s], out var amt)) e.Amounts[s] = amt;
            }
            return b;
        }
    }

    public sealed partial class World
    {
        /// <summary>LC19 appetite (Life world): the fat organ's fullness (stored fat over fat cells x Budget.LifeFatCellCap) sets how
        /// much of an ad-libitum meal the body eats, from Budget.LifeAppetiteEmptyPermille (no fat) down to
        /// Budget.LifeAppetiteFullPermille (full): the leptin signal of fat tissue, without a separate hormone.</summary>
        public int AppetitePermille()
        {
            long fat = 0; int cells = 0;
            for (int i = 0; i < High; i++) if (CAlive[i] != 0 && CType[i] == Budget.TFatCell) { cells++; fat += Inv[i * CS + S.StoredFat]; }
            long cap = (long)cells * Budget.LifeFatCellCap;
            long full = cap > 0 ? Math.Min(1000, fat * 1000 / cap) : 0;
            return (int)(Budget.LifeAppetiteEmptyPermille - (Budget.LifeAppetiteEmptyPermille - Budget.LifeAppetiteFullPermille) * full / 1000);
        }

        public int LocalOfCompSafe(int compId) => compId >= 0 && compId < LocalOfComp.Length ? LocalOfComp[compId] : -1;

        public int FindExteriorPool(Iface iface)
        {
            for (int c = 0; c < NC; c++) if (Comps[c].Exterior == iface && Comps[c].HasExteriorPool) return 3 * c + 2;
            return -1;
        }

        /// <summary>Removal (scenario / removal tests): kills cells of a type, lowest slots first; matter returns to the pool.</summary>
        public int RemoveCells(int type, int compId, int count, Cause cause)
        {
            int n = 0, local = compId >= 0 ? LocalOfCompSafe(compId) : -1;
            if (compId >= 0 && local < 0) return 0;
            for (int i = 0; i < High && (count < 0 || n < count); i++)
            {
                if (CAlive[i] == 0 || CType[i] != type) continue;
                if (local >= 0 && CPool[i] / 3 != local) continue;
                Kill(i, cause); n++;
            }
            return n;
        }

        /// <summary>LC17 (Life world): birth. The cord is cut (CordOpen false: no placental branch, no umbilical exchange, the lung
        /// starts exchanging with air, blood-cell niches take their adult bound) and the placenta is delivered: every cell in the
        /// outer (placental) compartment and everything in its blood and tissue pools leave through the Maternal interface. Nothing
        /// else changes: identities, lineages, inventories, mutations and history carry on. Other worlds: no effect.</summary>
        public void Birth()
        {
            if (Graph != Graph.Life || !CordOpen) return;
            CordOpen = false;
            int o = LocalOfCompSafe(Budget.CEmbryoOuter);
            if (o < 0) return;
            for (int i = 0; i < High; i++) if (CAlive[i] != 0 && CPool[i] / 3 == o && CPool[i] % 3 != 2) KillOutside(i, Cause.Removed, Iface.Maternal);
            for (int r = 0; r < 2; r++)
            {
                int p = 3 * o + r;
                for (int s = 0; s < PS; s++) { long m = PoolAmt[p * PS + s]; if (m > 0) ExternalOut(Iface.Maternal, p, s, m); }
            }
        }

        /// <summary>Injury: kills tissue cells in the compartment, loses a share of all blood through BodySurface, raises Damage.</summary>
        public void Injure(int compId, int cellsKilled, int bloodPermille, int damageSignal)
        {
            int local = LocalOfCompSafe(compId);
            if (local >= 0)
            {
                int pt = 3 * local + 1, n = 0;
                for (int i = 0; i < High && n < cellsKilled; i++) if (CAlive[i] != 0 && CPool[i] == pt) { Kill(i, Cause.Injury); n++; }
                PoolSig[pt * NSig + Sig.Damage] += damageSignal;
                PoolSig[(3 * local) * NSig + Sig.Damage] += damageSignal;
            }
            if (bloodPermille <= 0) return;
            for (int c = 0; c < NC; c++)
            {
                int p = 3 * c;
                if (PoolVol[p] <= 0) continue;
                for (int s = 0; s < PS; s++)
                {
                    long m = PoolAmt[p * PS + s] * bloodPermille / 1000;
                    if (m > 0) ExternalOut(Iface.BodySurface, p, s, m);
                }
            }
            for (int i = 0; i < High; i++)
                if (CAlive[i] != 0 && CPool[i] % 3 == 0 && PoolVol[CPool[i]] > 0 && Rng.NextInt(1000) < bloodPermille) KillOutside(i, Cause.Injury, Iface.BodySurface);
        }
    }
}
