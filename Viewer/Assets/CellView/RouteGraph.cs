using System.Collections.Generic;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>Where a creature is on the route network: a fixed point (tissue anchor, pocket, channel wall), a parameter on an
    /// organ's capillary loop, or a parameter on a trunk branch (Region 0 = arterial channel, 1 = venous channel).</summary>
    public enum PlaceKind : byte { Point = 0, Loop = 1, Branch = 2 }

    public struct Place
    {
        public PlaceKind Kind;
        public int Region, Branch;
        public float Param;
        public Vector2 Point;
        public bool Fluid;
    }

    /// <summary>One piece of a route: a stretch of a cached curve (capillary loop or trunk branch, parameter A to B) or a straight
    /// connector (P to Q) inside one organ or the heart chamber. Lateral factor LatA to LatB scales the creature's sideways
    /// offset in the channel (0 on ground).</summary>
    public struct Leg
    {
        public Path2 Path;
        public float A, B;
        public Vector2 P, Q;
        public float LatA, LatB, Len;
        public bool Fluid;

        public Vector2 At(float d, out Vector2 tangent)
        {
            float f = Len > 1e-5f ? Mathf.Clamp01(d / Len) : 1f;
            if (Path != null) return Path.At(A + (B - A) * f, out tangent);
            var v = Q - P;
            tangent = v.sqrMagnitude > 1e-8f ? v.normalized : Vector2.up;
            return P + v * f;
        }

        public float Lat(float d) => Mathf.Lerp(LatA, LatB, Len > 1e-5f ? Mathf.Clamp01(d / Len) : 1f);
    }

    /// <summary>A canonical cached route between two pools the kernel connects (from the source pool's canonical place).</summary>
    public sealed class CachedRoute
    {
        public int From, To;
        public Leg[] Legs;
        public float Length;
        public int[] PoolPath;
    }

    /// <summary>Shared route network built once from the layout and the kernel's real connection graph (V6 M3, M6). Pool-level
    /// connections are the ones the kernel moves cells along: blood flow (Engine.NextBloodPool: venous trunk -> lung blood ->
    /// arterial trunk -> systemic organ blood -> venous trunk), the paired tissue and blood pools of one compartment and the
    /// exterior pool (Engine.ResolvePool PairedPool / Exterior; WaterMarrow releases marrow tissue cells into marrow blood).
    /// Geometry: the layout's capillary loops and trunk branches, the heart chamber joining the trunks, and straight connectors
    /// inside one organ. All ports, branch junctions and next-hop tables are computed here once; a relocation only assembles
    /// a few legs from them (no search per frame). Positions are cosmetic (W7); which pool a creature is in is kernel data.</summary>
    public sealed class RouteGraph
    {
        public readonly WorldLayout L;
        public readonly int PoolCount;
        public const int MaxLegs = 24;
        /// <summary>Farthest a newborn walks to settle at her own anchor.</summary>
        public const float SettleReach = 8f;
        readonly int[] next;                    // next pool on the shortest path a -> b, -1 none
        public readonly float[] ArtPortU, VenPortU;   // loop parameter where each organ's arterial / venous branch meets its loop
        public readonly Vector2 A0, V0;         // heart ends of the arterial and venous trunks
        public readonly int ArterialLocal = -1, VenousLocal = -1, LungLocal = -1;
        readonly bool[] systemic;
        readonly float[,] prefix;               // common main-line arc of two arterial branches
        readonly int[] spine = { -1, -1 };      // arterial branch carrying the longest main line, down (0) and up (1)
        readonly float[] holdArc = { 4f, 4f };  // arterial riders wait on the main line within this arc of the heart
        readonly float[] spineShare = { 0.5f, 0.5f };
        public readonly List<CachedRoute> Routes = new List<CachedRoute>();
        readonly Dictionary<int, CachedRoute> routeIndex = new Dictionary<int, CachedRoute>();
        readonly short vesselType;

        public RouteGraph(WorldLayout layout)
        {
            L = layout;
            PoolCount = L.PoolCount;
            int n = L.Regions.Length;
            systemic = new bool[n];
            ArtPortU = new float[n]; VenPortU = new float[n];
            vesselType = (short)Budget.TVesselLining;
            for (int l = 0; l < n; l++)
            {
                var r = L.Regions[l];
                if (r.Kind == CompKind.ArterialTrunk && ArterialLocal < 0) ArterialLocal = l;
                else if (r.Kind == CompKind.VenousTrunk && VenousLocal < 0) VenousLocal = l;
                else if (r.Kind == CompKind.Pulmonary && LungLocal < 0) LungLocal = l;
                systemic[l] = r.Kind == CompKind.Systemic;
            }
            var art = L.ArterialChannel; var ven = L.VenousChannel;
            bool circ = art != null && ven != null && art.Branches.Count > 0 && ven.Branches.Count > 0;
            if (circ)
            {
                A0 = art.Branches[0].P[0]; V0 = ven.Branches[0].P[0];
                for (int l = 0; l < n; l++)
                {
                    var r = L.Regions[l];
                    if (r.IsTrunk || r.CapLoop == null || r.Branch < 0) continue;
                    ArtPortU[l] = Nearest(r.CapLoop, End(art, r.Branch));
                    VenPortU[l] = Nearest(r.CapLoop, End(ven, r.Branch));
                }
                int nb = art.Branches.Count;
                prefix = new float[nb, nb];
                for (int i = 0; i < nb; i++)
                    for (int j = 0; j < nb; j++) prefix[i, j] = Prefix(art.Branches[i], art.Branches[j]);
                // spines: per direction the systemic branch with the longest shared main line; riders in the arterial pool wait
                // on it before the earliest divergence (so the next organ's branch is reached by going on, not back)
                int[] count = new int[2];
                for (int d = 0; d < 2; d++)
                {
                    float best = -1f;
                    for (int i = 0; i < nb; i++)
                    {
                        int reg = art.BranchRegion[i];
                        if (!systemic[reg] || Dir(art.Branches[i]) != d) continue;
                        count[d]++;
                        float m = 0f; for (int j = 0; j < nb; j++) if (j != i && Dir(art.Branches[j]) == d) m = Mathf.Max(m, prefix[i, j]);
                        if (m > best) { best = m; spine[d] = i; }
                    }
                    if (spine[d] >= 0)
                    {
                        // wait up to the median junction: most next organs are reached by going on; those branching earlier
                        // are reached by drifting back a few units to their junction (inside the same artery)
                        var divs = new List<float>();
                        for (int j = 0; j < nb; j++)
                            if (j != spine[d] && Dir(art.Branches[j]) == d && systemic[art.BranchRegion[j]]) divs.Add(prefix[spine[d], j]);
                        divs.Sort();
                        float hold = divs.Count > 0 ? divs[divs.Count / 2] : art.Branches[spine[d]].Length * 0.3f;
                        holdArc[d] = Mathf.Max(6f, hold * 0.9f);
                    }
                }
                int tot = count[0] + count[1];
                if (tot > 0) { spineShare[0] = count[0] / (float)tot; spineShare[1] = count[1] / (float)tot; }
                if (spine[0] < 0) spine[0] = spine[1];
                if (spine[1] < 0) spine[1] = spine[0];
            }
            // pool graph and next-hop table (BFS from every pool)
            var adj = new List<int>[PoolCount];
            for (int p = 0; p < PoolCount; p++) adj[p] = new List<int>();
            for (int l = 0; l < n; l++)
            {
                var r = L.Regions[l];
                int b = 3 * l, t = b + 1, e = b + 2;
                if (!r.IsTrunk && r.CapLoop != null)
                {
                    Link(adj, t, b); Link(adj, b, t);
                    if (L.HasPlace(e)) { Link(adj, t, e); Link(adj, e, t); Link(adj, b, e); Link(adj, e, b); }
                }
                if (circ && systemic[l] && r.Branch >= 0 && ArterialLocal >= 0 && VenousLocal >= 0)
                {
                    Link(adj, 3 * ArterialLocal, b);
                    Link(adj, b, 3 * VenousLocal);
                }
                if (r.IsTrunk && circ) { Link(adj, t, b); Link(adj, b, t); }
            }
            if (circ && LungLocal >= 0 && ArterialLocal >= 0 && VenousLocal >= 0)
            {
                Link(adj, 3 * VenousLocal, 3 * LungLocal);
                Link(adj, 3 * LungLocal, 3 * ArterialLocal);
            }
            next = new int[PoolCount * PoolCount];
            var q = new Queue<int>(); var prev = new int[PoolCount];
            for (int a = 0; a < PoolCount; a++)
            {
                for (int i = 0; i < PoolCount; i++) { prev[i] = -2; next[a * PoolCount + i] = -1; }
                prev[a] = a; q.Clear(); q.Enqueue(a);
                while (q.Count > 0)
                {
                    int u = q.Dequeue();
                    foreach (int v in adj[u]) if (prev[v] == -2) { prev[v] = u; q.Enqueue(v); }
                }
                for (int bb = 0; bb < PoolCount; bb++)
                {
                    if (bb == a || prev[bb] == -2) continue;
                    int c = bb; while (prev[c] != a) c = prev[c];
                    next[a * PoolCount + bb] = c;
                }
            }
            // canonical cached routes for every directly connected pair and every pair two hops apart
            var buf = new Leg[MaxLegs];
            for (int a = 0; a < PoolCount; a++)
                for (int bb = 0; bb < PoolCount; bb++)
                {
                    if (a == bb || next[a * PoolCount + bb] < 0) continue;
                    var path = PoolPath(a, bb);
                    if (path.Length > 3) continue;
                    var at = Home(12345, a, 0);
                    int k = Build(ref at, a, bb, 12345, 0, buf, 0, out float len);
                    if (k < 0) continue;
                    var cr = new CachedRoute { From = a, To = bb, Legs = new Leg[k], Length = len, PoolPath = path };
                    System.Array.Copy(buf, cr.Legs, k);
                    Routes.Add(cr); routeIndex[a * PoolCount + bb] = cr;
                }
        }

        static void Link(List<int>[] adj, int a, int b) { if (!adj[a].Contains(b)) adj[a].Add(b); }
        static Vector2 End(Channel ch, int b) { var p = ch.Branches[b].P; return p[p.Length - 1]; }
        static int Dir(Path2 b) => b.P.Length > 2 && b.P[2].y >= b.P[1].y ? 1 : 0;

        static float Prefix(Path2 a, Path2 b)
        {
            int k = 0, m = Mathf.Min(a.P.Length, b.P.Length);
            while (k < m && a.P[k] == b.P[k]) k++;
            return k > 0 ? a.Cum[k - 1] : 0f;
        }

        /// <summary>Loop (or open path) parameter of the point nearest to q.</summary>
        public static float Nearest(Path2 path, Vector2 q)
        {
            float best = float.MaxValue, at = 0f;
            for (int i = 1; i < path.P.Length; i++)
            {
                var a = path.P[i - 1]; var ab = path.P[i] - a;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(ab.sqrMagnitude, 1e-8f));
                float d = (a + ab * t - q).sqrMagnitude;
                if (d < best) { best = d; at = (path.Cum[i - 1] + t * (path.Cum[i] - path.Cum[i - 1])) / path.Length; }
            }
            return at;
        }

        public bool Connected(int a, int b) => a == b || (a >= 0 && b >= 0 && a < PoolCount && b < PoolCount && next[a * PoolCount + b] >= 0);
        public int NextPool(int a, int b) => next[a * PoolCount + b];
        public CachedRoute Cached(int a, int b) => routeIndex.TryGetValue(a * PoolCount + b, out var r) ? r : null;

        public int[] PoolPath(int a, int b)
        {
            var l = new List<int> { a };
            int c = a, guard = 0;
            while (c != b && guard++ < PoolCount) { c = next[c * PoolCount + b]; if (c < 0) return null; l.Add(c); }
            return l.ToArray();
        }

        Path2 Art(int b) => L.ArterialChannel.Branches[b];
        Path2 Ven(int b) => L.VenousChannel.Branches[b];
        Path2 BranchPath(int chan, int b) => chan == 0 ? Art(b) : Ven(b);
        Path2 Loop(int region) => L.Regions[region].CapLoop;

        // ---------------------------------------------------------------- places

        static float Half(PlaceKind k, float t) => k == PlaceKind.Branch ? Mathf.Lerp(3.6f, 2.4f, t) * 0.55f : 0.75f;

        /// <summary>Centre-line position of a place, the channel tangent there and the half width a rider may spread across.</summary>
        public Vector2 PosOf(in Place p, out Vector2 tangent, out float half)
        {
            half = 0f; tangent = Vector2.up;
            switch (p.Kind)
            {
                case PlaceKind.Loop: half = Half(p.Kind, 0f); return Loop(p.Region).At(p.Param, out tangent);
                case PlaceKind.Branch: half = Half(p.Kind, p.Param); return BranchPath(p.Region, p.Branch).At(p.Param, out tangent);
                default: return p.Point;
            }
        }

        public int SpineOf(long uid) => Noise.U01(uid, 41U) < spineShare[0] ? spine[0] : spine[1];
        public float HoldArc(int branch) { int d = Dir(Art(branch)); return branch == spine[d] ? holdArc[d] : Art(branch).Length * 0.8f; }

        /// <summary>Deterministic home place of a creature in a pool (spawn without a mother, reconciliation): tissue anchor,
        /// pocket, channel wall, a parameter on the organ's capillary loop, or on a trunk branch. From uid, pool and type only.</summary>
        public Place Home(long uid, int pool, short type)
        {
            var r = L.Regions[pool / 3];
            var kind = (AreaKind)(pool % 3);
            float a = Noise.U01(uid, 11U), b = Noise.U01(uid, 12U);
            if (r.IsTrunk)
            {
                var ch = L.ChannelOf(r);
                if (ch == null || ch.Branches.Count == 0) return new Place { Kind = PlaceKind.Point, Point = r.Center };
                int chan = ch.Arterial ? 0 : 1;
                if (kind == AreaKind.Blood)
                {
                    int br = SystemicBranch(ch, uid);
                    float t = ch.Arterial ? Mathf.Lerp(0.02f, 0.8f, b) : Mathf.Lerp(0.05f, 1f, b);
                    return new Place { Kind = PlaceKind.Branch, Region = chan, Branch = br, Param = t, Fluid = true };
                }
                // trunk wall (vessel lining, other trunk tissue): clings to a bank of a branch
                int wb = (int)(Noise.Hash((uint)uid, 17U) % (uint)ch.Branches.Count);
                float wt = 0.1f + 0.85f * b;
                var c = ch.Branches[wb].At(wt, out var tan);
                float side = Noise.U01(uid, 18U) < 0.5f ? -1f : 1f;
                return new Place { Kind = PlaceKind.Point, Point = c + new Vector2(-tan.y, tan.x) * side * (Mathf.Lerp(3.6f, 2.4f, wt) * 0.8f), Fluid = false };
            }
            switch (kind)
            {
                case AreaKind.Blood:
                    if (r.CapLoop == null) break;
                    return new Place { Kind = PlaceKind.Loop, Region = r.Local, Param = a, Fluid = true };
                case AreaKind.Tissue:
                    return new Place { Kind = PlaceKind.Point, Point = TissueAnchor(uid, r, type), Fluid = false };
                default:
                    return new Place { Kind = PlaceKind.Point, Point = L.SampleExterior(r, a, b), Fluid = true };
            }
            return new Place { Kind = PlaceKind.Point, Point = r.Center };
        }

        int SystemicBranch(Channel ch, long uid)
        {
            int nb = ch.Branches.Count, pick = (int)(Noise.Hash((uint)uid, 19U) % (uint)nb);
            for (int k = 0; k < nb; k++) { int i = (pick + k) % nb; if (systemic[ch.BranchRegion[i]]) return i; }
            return pick;
        }

        /// <summary>A tissue cell's fixed anchor: inside its organ, off the fluid grooves (vessel lining: on the capillary bank).</summary>
        public Vector2 TissueAnchor(long uid, Region r, short type)
        {
            float a = Noise.U01(uid, 11U), b = Noise.U01(uid, 12U);
            if (type == vesselType && r.CapLoop != null && !r.IsRim)
                return L.SampleLoop(r, a, (b < 0.5f ? -1f : 1f) * 2.55f);
            var p = L.SampleTissue(r, a, b);
            for (int k = 1; k < 8 && L.FluidKindAt(p.x, p.y) != 0; k++)
                p = L.SampleTissue(r, Noise.U01(uid, 11U + 100U * (uint)k), Noise.U01(uid, 12U + 100U * (uint)k));
            return p;
        }

        // ---------------------------------------------------------------- route assembly

        /// <summary>Assembles the route from place `at` in pool `from` to the creature's arrival in pool `to` (legs written to
        /// buf from index off). `at` becomes the arrival place. Returns the number of legs, or -1 when the kernel graph has no
        /// connection (the caller then dissolves and reforms). For tissue, pocket and wall destinations the arrival is the
        /// creature's own anchor (from uid and type).</summary>
        public int Build(ref Place at, int from, int to, long uid, short type, Leg[] buf, int off, out float length)
        {
            length = 0f;
            int n = off;
            if (from == to) return 0;
            if (!Connected(from, to)) return -1;
            int c = from, guard = 0;
            while (c != to && guard++ < 8)
            {
                int nx = next[c * PoolCount + to];
                if (nx < 0) return -1;
                if (!Edge(ref at, c, nx, uid, type, buf, ref n)) return -1;
                c = nx;
            }
            for (int i = off; i < n; i++) length += buf[i].Len;
            return n - off;
        }

        /// <summary>A local walk inside one pool's area: from `at` to the creature's home there (birth settling, differentiation).</summary>
        public int Settle(ref Place at, int pool, long uid, short type, Leg[] buf, int off, out float length)
        {
            var home = Home(uid, pool, type);
            int n = off;
            length = 0f;
            if (home.Kind == PlaceKind.Point)
            {
                var p0 = PosOf(at, out _, out _);
                // a daughter settles at her own hashed place in the region by a short walk: of a few hashed candidates the one
                // nearest the bud (large regions such as the skin rim run round the whole body)
                if (at.Kind == PlaceKind.Point && (home.Point - p0).sqrMagnitude > SettleReach * SettleReach)
                    for (int k = 1; k < 12; k++)
                    {
                        var h2 = Home(uid * 7919 + k, pool, type);
                        if ((h2.Point - p0).sqrMagnitude < (home.Point - p0).sqrMagnitude) home = h2;
                    }
                if ((home.Point - p0).sqrMagnitude < 0.01f) return 0;
                // a daughter far from her hashed anchor (the skin rim runs round the whole body) keeps the place where she was
                // budded off: it becomes her anchor until the next reconciliation
                if (at.Kind == PlaceKind.Point && (home.Point - p0).sqrMagnitude > SettleReach * SettleReach) return 0;
                if (!Room(buf, n, 1)) return -1;
                buf[n++] = Line(p0, home.Point, at.Fluid && at.Kind != PlaceKind.Point ? 1f : 0f, 0f, home.Fluid);
                at = home;
            }
            else if (at.Kind == PlaceKind.Point)
            {
                var p1 = PosOf(home, out _, out _);
                if (!Room(buf, n, 1)) return -1;
                buf[n++] = Line(at.Point, p1, 0f, 1f, true);
                at = home;
            }
            else return 0;   // already on the channel: the home drift carries on from here
            length = buf[off].Len;
            return n - off;
        }

        /// <summary>U2: a journey on foot over the ground from `at` to the creature's own place in pool `to`, for moves the
        /// kernel graph has no channel for (a developing cell leaving its germ layer for a distant organ). A gentle curve
        /// (bend and side from the uid) cut into straight legs; the last leg steps into the channel when the place is a
        /// blood pool. `at` becomes the arrival place. Returns the number of legs (0 when already there).</summary>
        public int Trek(ref Place at, int to, long uid, short type, Leg[] buf, int off, out float length)
        {
            length = 0f;
            var dest = Home(uid, to, type);
            var p0 = PosOf(at, out _, out _);
            var p1 = PosOf(dest, out _, out _);
            var d = p1 - p0; float dist = d.magnitude;
            if (dist < 0.05f) { at = dest; return 0; }
            int n = Mathf.Clamp(Mathf.CeilToInt(dist / 3f), 1, MaxLegs - 2);
            float wob = Mathf.Min(2.2f, 0.05f * dist), ph = Noise.U01(uid, 59U) * 6.2831853f, waves = 1f + Mathf.Floor(dist / 25f);
            var perp = new Vector2(-d.y, d.x) / dist;
            float bend = (Noise.U01(uid, 57U) < 0.5f ? -1f : 1f) * (0.08f + 0.14f * Noise.U01(uid, 58U)) * dist;
            var ctrl = (p0 + p1) * 0.5f + perp * bend;
            int k = off; var prev = p0;
            bool startOnChannel = at.Kind != PlaceKind.Point, endOnChannel = dest.Kind != PlaceKind.Point;
            for (int i = 1; i <= n; i++)
            {
                float t = i / (float)n;
                var b = (1 - t) * (1 - t) * p0 + 2 * (1 - t) * t * ctrl + t * t * p1;
                if (i < n) b += perp * (wob * Mathf.Sin(t * Mathf.PI * waves + ph) * Mathf.Sin(t * Mathf.PI));   // meandering, ends fixed
                float latA = i == 1 && startOnChannel ? 1f : 0f, latB = i == n && endOnChannel ? 1f : 0f;
                buf[k++] = Line(prev, b, latA, latB, i == n && dest.Fluid);
                prev = b;
            }
            for (int i = off; i < k; i++) length += buf[i].Len;
            at = dest;
            return k - off;
        }

        static bool Room(Leg[] buf, int n, int k) => n + k <= buf.Length;

        Leg OnPath(Path2 p, float a, float b, bool fluid)
        {
            return new Leg { Path = p, A = a, B = b, Len = Mathf.Abs(b - a) * p.Length, LatA = fluid ? 1f : 0f, LatB = fluid ? 1f : 0f, Fluid = fluid };
        }

        static Leg Line(Vector2 p, Vector2 q, float latA, float latB, bool fluid)
        {
            return new Leg { P = p, Q = q, Len = Vector2.Distance(p, q), LatA = latA, LatB = latB, Fluid = fluid };
        }

        /// <summary>Moves along the organ's own capillary loop to parameter u (shorter way round), entering it first if needed.</summary>
        bool ToLoop(ref Place at, int region, float u, Leg[] buf, ref int n)
        {
            var loop = Loop(region);
            if (at.Kind == PlaceKind.Loop && at.Region == region)
            {
                float du = u - at.Param; du -= Mathf.Round(du);
                if (Mathf.Abs(du) * loop.Length > 0.05f)
                {
                    if (!Room(buf, n, 1)) return false;
                    buf[n++] = OnPath(loop, at.Param, at.Param + du, true);
                }
            }
            else
            {
                var p0 = PosOf(at, out _, out _);
                var p1 = loop.At(u, out _);
                if (!Room(buf, n, 1)) return false;
                buf[n++] = Line(p0, p1, at.Kind == PlaceKind.Point ? 0f : 1f, 1f, true);
            }
            at = new Place { Kind = PlaceKind.Loop, Region = region, Param = u, Fluid = true };
            return true;
        }

        bool Edge(ref Place at, int a, int b, long uid, short type, Leg[] buf, ref int n)
        {
            int ra = a / 3, rb = b / 3;
            var ka = (AreaKind)(a % 3); var kb = (AreaKind)(b % 3);
            bool aTrunkBlood = ka == AreaKind.Blood && L.Regions[ra].IsTrunk, bTrunkBlood = kb == AreaKind.Blood && L.Regions[rb].IsTrunk;
            // ---- blood flow ----
            if (ka == AreaKind.Blood && !aTrunkBlood && rb == VenousLocal && kb == AreaKind.Blood)
            {
                // organ capillary -> venous trunk: round the loop to the venous end, out along the organ's venous branch
                var r = L.Regions[ra];
                if (!ToLoop(ref at, ra, VenPortU[ra], buf, ref n) || !Room(buf, n, 2)) return false;
                var vb = Ven(r.Branch);
                buf[n++] = Line(Loop(ra).At(VenPortU[ra], out _), End(L.VenousChannel, r.Branch), 1f, 1f, true);
                float t1 = 1f - Mathf.Min(6f, vb.Length * 0.15f) / vb.Length;
                buf[n++] = OnPath(vb, 1f, t1, true);
                at = new Place { Kind = PlaceKind.Branch, Region = 1, Branch = r.Branch, Param = t1, Fluid = true };
                return true;
            }
            if (aTrunkBlood && ra == VenousLocal && kb == AreaKind.Blood && rb == LungLocal)
            {
                // venous trunk -> lung: on to the heart, through the heart chamber, out along the lung's arterial branch
                var lung = L.Regions[LungLocal];
                if (!Room(buf, n, 5)) return false;
                if (at.Kind == PlaceKind.Branch && at.Region == 1) { if (at.Param > 1e-4f) buf[n++] = OnPath(Ven(at.Branch), at.Param, 0f, true); }
                else buf[n++] = Line(PosOf(at, out _, out _), V0, at.Kind == PlaceKind.Point ? 0f : 1f, 1f, true);
                buf[n++] = Line(V0, A0, 1f, 1f, true);
                buf[n++] = OnPath(Art(lung.Branch), 0f, 1f, true);
                buf[n++] = Line(End(L.ArterialChannel, lung.Branch), Loop(LungLocal).At(ArtPortU[LungLocal], out _), 1f, 1f, true);
                at = new Place { Kind = PlaceKind.Loop, Region = LungLocal, Param = ArtPortU[LungLocal], Fluid = true };
                return true;
            }
            if (ka == AreaKind.Blood && ra == LungLocal && bTrunkBlood && rb == ArterialLocal)
            {
                // lung -> arterial trunk: round the lung loop, back along the lung's venous branch, through the heart chamber
                var lung = L.Regions[LungLocal];
                if (!ToLoop(ref at, LungLocal, VenPortU[LungLocal], buf, ref n) || !Room(buf, n, 3)) return false;
                buf[n++] = Line(Loop(LungLocal).At(VenPortU[LungLocal], out _), End(L.VenousChannel, lung.Branch), 1f, 1f, true);
                buf[n++] = OnPath(Ven(lung.Branch), 1f, 0f, true);
                buf[n++] = Line(V0, A0, 1f, 1f, true);
                at = new Place { Kind = PlaceKind.Branch, Region = 0, Branch = SpineOf(uid), Param = 0f, Fluid = true };
                return true;
            }
            if (aTrunkBlood && ra == ArterialLocal && kb == AreaKind.Blood && !bTrunkBlood)
            {
                // arterial trunk -> organ capillary: on along the shared main line, into the organ's branch, onto its loop
                var r = L.Regions[rb];
                var z = Art(r.Branch);
                if (!Room(buf, n, 4)) return false;
                float s = 0f;
                if (at.Kind == PlaceKind.Branch && at.Region == 0)
                {
                    var y = Art(at.Branch);
                    float sy = at.Param * y.Length, c = prefix[at.Branch, r.Branch];
                    if (sy > c + 0.01f) { buf[n++] = OnPath(y, at.Param, c / y.Length, true); s = c; }
                    else s = sy;
                }
                else buf[n++] = Line(PosOf(at, out _, out _), A0, at.Kind == PlaceKind.Point ? 0f : 1f, 1f, true);
                buf[n++] = OnPath(z, s / z.Length, 1f, true);
                buf[n++] = Line(End(L.ArterialChannel, r.Branch), Loop(rb).At(ArtPortU[rb], out _), 1f, 1f, true);
                at = new Place { Kind = PlaceKind.Loop, Region = rb, Param = ArtPortU[rb], Fluid = true };
                return true;
            }
            // ---- within one compartment ----
            if (ra == rb)
            {
                var r = L.Regions[ra];
                if (r.IsTrunk)
                {
                    // trunk wall <-> trunk lumen: across the bank
                    var home = Home(uid, b, type);
                    var p0 = PosOf(at, out _, out _);
                    var p1 = PosOf(home, out _, out _);
                    if (!Room(buf, n, 1)) return false;
                    buf[n++] = Line(p0, p1, at.Kind == PlaceKind.Point ? 0f : 1f, home.Kind == PlaceKind.Point ? 0f : 1f, true);
                    at = home;
                    return true;
                }
                if (kb == AreaKind.Blood)
                {
                    // tissue or pocket -> the nearest point of the organ's own capillary loop
                    var p0 = PosOf(at, out _, out _);
                    float u = Nearest(r.CapLoop, p0);
                    if (!Room(buf, n, 1)) return false;
                    buf[n++] = Line(p0, r.CapLoop.At(u, out _), 0f, 1f, at.Fluid);
                    buf[n - 1].Fluid = false;   // leaves on foot (or swimming out of a pocket), enters the channel at the end
                    at = new Place { Kind = PlaceKind.Loop, Region = ra, Param = u, Fluid = true };
                    return true;
                }
                // -> tissue anchor or pocket
                var dest = Home(uid, b, type);
                if (ka == AreaKind.Blood)
                {
                    float u = Nearest(r.CapLoop, dest.Point);
                    if (!ToLoop(ref at, ra, u, buf, ref n)) return false;
                }
                var q0 = PosOf(at, out _, out _);
                if (!Room(buf, n, 1)) return false;
                buf[n++] = Line(q0, dest.Point, at.Kind == PlaceKind.Point ? 0f : 1f, 0f, dest.Fluid);
                at = dest;
                return true;
            }
            return false;
        }
    }
}
