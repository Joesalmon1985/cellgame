using System;
using System.Collections.Generic;
using System.IO;

namespace Cell.Sim
{
    /// <summary>Record taken at every day end.</summary>
    public sealed class DayEnd
    {
        public int Day, Tick, Live;
        public ulong Hash;
        public LedgerCheck Check;
        public int[] CountByType;
        public bool OrganismDead;
    }

    /// <summary>Deterministic scheduler: per tick, scenario events, then World.Step. Day ends: ledger check + hash.
    /// After organism death the run continues to the end of that day and stops.</summary>
    public sealed class Simulation
    {
        public readonly World W;
        public readonly ScenarioBuilder Scenario;
        public readonly List<DayEnd> Days = new List<DayEnd>();
        public bool RecordDays = true;
        public Action<Simulation> OnTick; // optional observer (runner/report); never mutates state

        public Simulation(World w, ScenarioBuilder scenario) { W = w; Scenario = scenario ?? new ScenarioBuilder(); }


        public void StepTick()
        {
            Scenario.Apply(W);
            W.Step();
            OnTick?.Invoke(this);
            if (W.Tick % Budget.TicksPerDay == 0 && RecordDays) RecordDay();
        }

        public DayEnd RecordDay()
        {
            var d = new DayEnd
            {
                Day = W.Tick / Budget.TicksPerDay, Tick = W.Tick, Live = W.Live, Hash = W.Hash(), Check = W.CheckLedgers(),
                CountByType = (int[])W.CountByType.Clone(), OrganismDead = W.OrganismDead,
            };
            Days.Add(d);
            return d;
        }

        /// <summary>Run until the given absolute tick, or until the end of the day in which the organism died.</summary>
        public void RunUntil(int tick)
        {
            while (W.Tick < tick)
            {
                StepTick();
                if (W.OrganismDead && W.Tick % Budget.TicksPerDay == 0) break;
            }
        }

        public void RunDays(int days) => RunUntil(W.Tick + days * Budget.TicksPerDay);
    }

    /// <summary>Checkpoint save/load. A world loaded from a checkpoint and run on gives the same hashes as the uninterrupted run
    /// (test-only boundaries are not saved; the caller re-adds them).</summary>
    public static class Checkpoint
    {
        const int Magic = 0x43454C4C; // "CELL"

        public static byte[] Save(World w)
        {
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(Magic); bw.Write((int)w.Graph); bw.Write(w.Cap);
                w.WriteState(bw);
                bw.Flush();
                return ms.ToArray();
            }
        }

        public static World Load(Registry reg, byte[] data)
        {
            using (var ms = new MemoryStream(data))
            using (var br = new BinaryReader(ms))
            {
                if (br.ReadInt32() != Magic) throw new InvalidDataException("not a cell checkpoint");
                var g = (Graph)br.ReadInt32(); int cap = br.ReadInt32();
                var w = new World(reg, g, 0, cap);
                w.ReadState(br);
                return w;
            }
        }
    }

    public sealed partial class World
    {
        static void W(BinaryWriter b, long[] a) { b.Write(a.Length); foreach (var v in a) b.Write(v); }
        static void W(BinaryWriter b, int[] a) { b.Write(a.Length); foreach (var v in a) b.Write(v); }
        static void W(BinaryWriter b, short[] a) { b.Write(a.Length); foreach (var v in a) b.Write(v); }
        static void W(BinaryWriter b, byte[] a) { b.Write(a.Length); b.Write(a); }
        static void R(BinaryReader b, long[] a) { int n = b.ReadInt32(); if (n != a.Length) throw new InvalidDataException("size"); for (int i = 0; i < n; i++) a[i] = b.ReadInt64(); }
        static void R(BinaryReader b, int[] a) { int n = b.ReadInt32(); if (n != a.Length) throw new InvalidDataException("size"); for (int i = 0; i < n; i++) a[i] = b.ReadInt32(); }
        static void R(BinaryReader b, short[] a) { int n = b.ReadInt32(); if (n != a.Length) throw new InvalidDataException("size"); for (int i = 0; i < n; i++) a[i] = b.ReadInt16(); }
        static void R(BinaryReader b, byte[] a) { int n = b.ReadInt32(); if (n != a.Length) throw new InvalidDataException("size"); var x = b.ReadBytes(n); Array.Copy(x, a, n); }

        internal void WriteState(BinaryWriter b)
        {
            b.Write(Tick); b.Write(Rng.S0); b.Write(Rng.S1); b.Write(Rng.S2); b.Write(Rng.S3);
            W(b, PoolAmt); W(b, PoolSig); W(b, Pathogen);
            b.Write(High); b.Write(Live); b.Write(freeTop); W(b, freeStack);
            W(b, CType); W(b, CPool); W(b, Inv); W(b, CDamage); W(b, CAge); W(b, CDeathAge); W(b, CProgress); W(b, CBornTick); W(b, CAlive); W(b, CLastCause);
            W(b, CountByType); W(b, VesselCount); W(b, GasSurfaceCount); W(b, CellsInPool); W(b, Work); W(b, WorkPrev);
            b.Write(PumpWork); b.Write(BreathWork); b.Write(PumpWorkPrev); b.Write(BreathWorkPrev); b.Write(AirO2Percent); W(b, PumpRing); W(b, BreathRing);
            b.Write(Sealed); b.Write(OrganismDead); b.Write(DeathTick); b.Write(DeathCause ?? "");
            var L = Ledger;
            W(b, L.Stock0); W(b, L.Ext); W(b, L.RecipeNet); W(b, L.RecipeNetComp); W(b, L.CapToTissue);
            b.Write(L.AtpMade); b.Write(L.AtpUpkeep); b.Write(L.AtpAction); b.Write(L.AtpDeathHeat);
            W(b, L.Count0); W(b, L.Births); W(b, L.BurstBirths); W(b, L.DiffIn); W(b, L.DiffOut); W(b, L.Deaths);
            if (Graph == Graph.Life) { W(b, CMature); b.Write(CordOpen); W(b, CapBlocked); W(b, SpaceBlocked); W(b, PoolVol); W(b, CWear); b.Write(WearOddsTicks); b.Write(AgeRng.S0); b.Write(AgeRng.S1); b.Write(AgeRng.S2); b.Write(AgeRng.S3); b.Write(L.AtpDivine); b.Write(PossessedCell); b.Write(PossessOrder); b.Write(PossessResult); WriteEvo(b); }   // LC17: Life-only state, incl. fixture-set volumes (other formats unchanged)
        }

        internal void ReadState(BinaryReader b)
        {
            Tick = b.ReadInt32(); Rng.S0 = b.ReadUInt64(); Rng.S1 = b.ReadUInt64(); Rng.S2 = b.ReadUInt64(); Rng.S3 = b.ReadUInt64();
            R(b, PoolAmt); R(b, PoolSig); R(b, Pathogen);
            High = b.ReadInt32(); Live = b.ReadInt32(); freeTop = b.ReadInt32(); R(b, freeStack);
            R(b, CType); R(b, CPool); R(b, Inv); R(b, CDamage); R(b, CAge); R(b, CDeathAge); R(b, CProgress); R(b, CBornTick); R(b, CAlive); R(b, CLastCause);
            R(b, CountByType); R(b, VesselCount); R(b, GasSurfaceCount); R(b, CellsInPool); R(b, Work); R(b, WorkPrev);
            PumpWork = b.ReadInt32(); BreathWork = b.ReadInt32(); PumpWorkPrev = b.ReadInt32(); BreathWorkPrev = b.ReadInt32(); AirO2Percent = b.ReadInt32(); R(b, PumpRing); R(b, BreathRing);
            Sealed = b.ReadBoolean(); OrganismDead = b.ReadBoolean(); DeathTick = b.ReadInt32(); DeathCause = b.ReadString(); if (DeathCause.Length == 0) DeathCause = null;
            var L = Ledger;
            R(b, L.Stock0); R(b, L.Ext); R(b, L.RecipeNet); R(b, L.RecipeNetComp); R(b, L.CapToTissue);
            L.AtpMade = b.ReadInt64(); L.AtpUpkeep = b.ReadInt64(); L.AtpAction = b.ReadInt64(); L.AtpDeathHeat = b.ReadInt64();
            R(b, L.Count0); R(b, L.Births); R(b, L.BurstBirths); R(b, L.DiffIn); R(b, L.DiffOut); R(b, L.Deaths);
            if (Graph == Graph.Life) { R(b, CMature); CordOpen = b.ReadBoolean(); R(b, CapBlocked); R(b, SpaceBlocked); R(b, PoolVol); R(b, CWear); WearOddsTicks = b.ReadInt32(); AgeRng.S0 = b.ReadUInt64(); AgeRng.S1 = b.ReadUInt64(); AgeRng.S2 = b.ReadUInt64(); AgeRng.S3 = b.ReadUInt64(); L.AtpDivine = b.ReadInt64(); PossessedCell = b.ReadInt32(); PossessOrder = b.ReadInt32(); PossessResult = b.ReadInt32(); ReadEvo(b); }
        }
    }
}
