using System.Collections.Generic;
using System.Diagnostics;
using Cell.Sim;
using Cell.Sim.Scenarios;

namespace CellView
{
    /// <summary>Owns the live kernel run (decision W1): builds a world from an EvoSetup preset and seed, attaches the observer,
    /// and steps it with pause, single step and speeds. The only kernel calls are set-up, Simulation.StepTick(),
    /// Observer.Attach and Observer.ClearEvents; everything else is a read. One kernel tick = one simulated minute.</summary>
    public sealed class SimHost
    {
        /// <summary>Ticks per second for each speed index; the last entry (-1) is "max": step until the time box is used.</summary>
        public static readonly int[] Speeds = { 1, 4, 15, 60, 240, -1 };
        public const int TicksPerDay = 1440;

        public Simulation Sim { get; private set; }
        public World W { get; private set; }
        public Observer Obs { get; private set; }
        public string Preset { get; private set; }
        public ulong Seed { get; private set; }
        /// <summary>Run history (panels, timeline, charts, landscape condition); fed after every tick.</summary>
        public Chronicle Chron { get; private set; }

        /// <summary>Fast-forward: step at the time-boxed maximum until the next day starts or the next timeline event, then pause.</summary>
        public enum Forward { None = 0, NextDay = 1, NextEvent = 2 }
        public Forward FastForward { get; private set; }
        int forwardTarget;

        public bool Paused;
        public int SpeedIndex = 2;
        /// <summary>Wall-clock budget for stepping per frame, milliseconds.</summary>
        public float MaxStepMs = 8f;
        /// <summary>Stop stepping (pause) when the organism dies; single steps still work.</summary>
        public bool PauseOnDeath = true;

        /// <summary>Observer events of all ticks stepped since the consumer last cleared it (copied after each tick, then the
        /// observer's own list is cleared). The consumer (ViewerApp) clears this once per frame.</summary>
        public readonly List<ObsEvent> FrameEvents = new List<ObsEvent>(4096);

        public int LastTicksStepped { get; private set; }
        public double LastStepMs { get; private set; }
        /// <summary>Ticks per wall second over the last stepping frame (0 if nothing was stepped).</summary>
        public double LastTps { get; private set; }
        public long TotalTicksStepped { get; private set; }

        readonly Stopwatch sw = new Stopwatch();
        double tickDebt;

        public SimHost(string preset, ulong seed) { Build(preset, seed); }

        public void Build(string preset, ulong seed)
        {
            Preset = preset; Seed = seed;
            Sim = EvoSetup.Build(preset, seed);
            W = Sim.W;
            Obs = Observer.Attach(W);
            Obs.ClearEvents();
            FrameEvents.Clear();
            Chron = new Chronicle(W, Obs, EvoSetup.Preset(preset));
            tickDebt = 0; TotalTicksStepped = 0; FastForward = Forward.None;
        }

        public int Tick => W.Tick;                         // reads World.Tick
        public int Day => W.Tick / TicksPerDay;
        public int MinuteOfDay => W.Tick % TicksPerDay;
        public bool Dead => W.OrganismDead;                // reads World.OrganismDead
        public string DeathCause => W.DeathCause;          // reads World.DeathCause
        public int SpeedTps => Speeds[SpeedIndex];
        public bool IsMaxSpeed => Speeds[SpeedIndex] < 0;
        public bool Running => !Paused && !(PauseOnDeath && Dead);

        public string ClockText()
        {
            int m = MinuteOfDay;
            return "day " + Day + "  " + (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }

        void StepOne()
        {
            Sim.StepTick();
            var ev = Obs.Events;
            for (int i = 0; i < ev.Count; i++) FrameEvents.Add(ev[i]);
            Chron.OnTick(ev);
            Obs.ClearEvents();
            TotalTicksStepped++;
        }

        /// <summary>Steps exactly n ticks (ignores pause and the time box). Returns ticks stepped.</summary>
        public int Advance(int n)
        {
            sw.Restart();
            for (int i = 0; i < n; i++) StepOne();
            sw.Stop();
            Record(n);
            return n;
        }

        /// <summary>Single step, also when paused.</summary>
        public void StepSingle() { Advance(1); }

        /// <summary>Starts a fast-forward (unpauses; pauses again when reached or when the organism dies).</summary>
        public void StartForward(Forward f)
        {
            FastForward = f;
            forwardTarget = f == Forward.NextDay ? (Day + 1) * TicksPerDay : Chron.Events.Count;
            if (f != Forward.None) Paused = false;
        }

        bool ForwardReached()
        {
            if (FastForward == Forward.NextDay) return W.Tick >= forwardTarget;
            if (FastForward == Forward.NextEvent) return Chron.Events.Count > forwardTarget;
            return false;
        }

        /// <summary>Per-frame stepping at the current speed, limited to MaxStepMs of wall time. Returns ticks stepped.</summary>
        public int Update(float dt)
        {
            if (Paused || (PauseOnDeath && Dead)) { tickDebt = 0; LastTicksStepped = 0; LastTps = 0; if (Dead) FastForward = Forward.None; return 0; }
            int want;
            if (IsMaxSpeed || FastForward != Forward.None) want = int.MaxValue;
            else
            {
                tickDebt += SpeedTps * (double)dt;
                want = (int)tickDebt;
                tickDebt -= want;
                if (want > SpeedTps) want = SpeedTps;         // never try to catch up more than one second
            }
            sw.Restart();
            int n = 0;
            double budgetTicks = MaxStepMs * Stopwatch.Frequency / 1000.0;
            while (n < want)
            {
                StepOne(); n++;
                if (PauseOnDeath && Dead) break;
                if (FastForward != Forward.None && ForwardReached()) { FastForward = Forward.None; Paused = true; break; }
                if (sw.ElapsedTicks >= budgetTicks) { tickDebt = 0; break; }   // time box: drop the rest, run slower
            }
            sw.Stop();
            Record(n);
            return n;
        }

        void Record(int n)
        {
            LastTicksStepped = n;
            LastStepMs = sw.Elapsed.TotalMilliseconds;
            LastTps = n > 0 && LastStepMs > 0 ? n * 1000.0 / LastStepMs : 0;
        }
    }
}
