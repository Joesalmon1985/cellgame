using System.Collections.Generic;
using System.Diagnostics;
using Cell.Sim;
using Cell.Sim.Scenarios;
using UnityEngine;

namespace CellView
{
    /// <summary>Owns the live kernel run (decision W1): builds a world from an EvoSetup preset and seed, attaches the observer,
    /// and steps it with pause, single step and speeds. The only kernel calls are set-up, Simulation.StepTick(),
    /// Observer.Attach and Observer.ClearEvents; everything else is a read. One kernel tick = one simulated minute.</summary>
    public sealed class SimHost
    {
        /// <summary>Ticks per real second for each speed index (the table lives in <see cref="Playback.Speeds"/>); -1 = max.</summary>
        public static float[] Speeds => Playback.Speeds;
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
        public int SpeedIndex = Playback.DefaultIndex;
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
            var pre = PresetOf(preset);
            Sim = EvoSetup.Build(pre, seed);
            W = Sim.W;
            Obs = Observer.Attach(W);
            Obs.ClearEvents();
            FrameEvents.Clear();
            Chron = new Chronicle(W, Obs, pre);
            tickDebt = 0; TotalTicksStepped = 0; FastForward = Forward.None; StepPending = false; SinceTick = 0f;
        }

        /// <summary>Viewer scenario presets on the adult body (kernel scenarios through EvoSetup, no evolution): they make the
        /// bleeding wound (platelet plug, phagocytes entering the skin, fibroblast repair) and the infection reachable.</summary>
        public static readonly EvoPreset[] ScenarioPresets =
        {
            new EvoPreset { Name = "S05-bleeding", Description = "Healthy adult, scenario 5: a skin wound at tick 120 (blood loss, platelet plug, repair).", Scenario = "5", Days = 11 },
            new EvoPreset { Name = "S06-infection", Description = "Healthy adult, scenario 6: a pathogen load in the skin at tick 120 (phagocytes, lymphocytes, repair).", Scenario = "6", Days = 4 },
        };

        /// <summary>Kernel presets, then the viewer scenario presets.</summary>
        public static IEnumerable<EvoPreset> AllPresets { get { foreach (var p in EvoSetup.Presets) yield return p; foreach (var p in ScenarioPresets) yield return p; } }

        public static EvoPreset PresetOf(string name)
        {
            foreach (var p in ScenarioPresets) if (string.Equals(p.Name, name, System.StringComparison.OrdinalIgnoreCase)) return p;
            return EvoSetup.Preset(name);
        }

        public int Tick => W.Tick;                         // reads World.Tick
        public int Day => W.Tick / TicksPerDay;
        public int MinuteOfDay => W.Tick % TicksPerDay;
        public bool Dead => W.OrganismDead;                // reads World.OrganismDead
        public string DeathCause => W.DeathCause;          // reads World.DeathCause
        public float SpeedTps => Speeds[SpeedIndex];
        /// <summary>Real seconds since the last tick was stepped (animation clock; the presentation of that tick runs across it).</summary>
        public float SinceTick { get; private set; }
        /// <summary>A single step was requested and waits until the previous step's transitions have finished (V6 P3).</summary>
        public bool StepPending { get; private set; }
        public void RequestStep() { Paused = true; StepPending = true; }
        public void CancelStep() { StepPending = false; }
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
            SinceTick = 0f;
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
        public void StepSingle() { StepPending = false; Advance(1); }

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
            SinceTick += dt;
            if (Paused || (PauseOnDeath && Dead)) { tickDebt = 0; LastTicksStepped = 0; LastTps = 0; if (Dead) FastForward = Forward.None; return 0; }
            int want;
            if (IsMaxSpeed || FastForward != Forward.None) want = int.MaxValue;
            else
            {
                // fractional speeds: x0.25 accumulates a quarter tick per real second and steps when a whole tick is due
                tickDebt += SpeedTps * (double)dt;
                want = (int)tickDebt;
                tickDebt -= want;
                int most = System.Math.Max(1, (int)System.Math.Ceiling(SpeedTps));
                if (want > most) want = most;                  // never try to catch up more than one second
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
