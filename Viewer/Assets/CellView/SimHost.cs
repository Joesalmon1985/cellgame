using System.Collections.Generic;
using System.Diagnostics;
using Cell.Sim;
using Cell.Sim.Game;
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
        public enum Forward { None = 0, NextDay = 1, NextEvent = 2, NextAlert = 3, NextYear = 4 }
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
        public SimHost(GameSession game) { BuildGame(game); }

        /// <summary>The scientific preset this run was built from, or null for a game session.</summary>
        public EvoPreset PresetInfo { get; private set; }

        public void Build(string preset, ulong seed)
        {
            Preset = preset; Seed = seed;
            var pre = PresetOf(preset);
            PresetInfo = pre;
            Game = null;
            Attach(EvoSetup.Build(pre, seed), pre);
        }

        /// <summary>Hosts a game session (Guardian, Sandbox or Observer mode): stepping goes through GameSession.Step(), so
        /// submitted commands are applied at the start of the next tick and alerts are drained after every tick.</summary>
        public void BuildGame(GameSession game)
        {
            Game = game;
            PresetInfo = null;
            Preset = "Game: " + game.Cfg.Mode; Seed = game.Cfg.Seed;
            game.NewAlerts.Clear();   // alerts raised before hosting (New, Load) are already in Log
            Attach(game.Sim, null);
        }

        void Attach(Simulation sim, EvoPreset pre)
        {
            Sim = sim;
            W = Sim.W;
            Obs = Observer.Attach(W);
            Obs.ClearEvents();
            FrameEvents.Clear();
            Chron = new Chronicle(W, Obs, pre);
            tickDebt = 0; TotalTicksStepped = 0; FastForward = Forward.None; StepPending = false; SinceTick = 0f;
            Alerts.Clear(); Results.Clear(); tracked.Clear(); AlertStop = null; lastPause.Clear(); SuppressedPauses = 0;
        }

        // ------------------------------------------------------------------ game session (GAME_UI.md)

        /// <summary>The hosted game, or null for a scientific preset run.</summary>
        public GameSession Game { get; private set; }
        public bool IsGame => Game != null;

        /// <summary>What a pausing alert (Alert.Pause) does to playback: nothing, drop to x1 and end fast-forward, or pause.</summary>
        public enum AlertPolicy { Off = 0, Slow = 1, Pause = 2 }
        public AlertPolicy OnAlert = AlertPolicy.Pause;
        /// <summary>Wall-clock step budget per frame when running at max speed or fast-forwarding a game (ms).</summary>
        public float TurboStepMs = 40f;
        /// <summary>Every alert drained from the session since the consumer last cleared it (never dropped, also at max speed).</summary>
        public readonly List<Alert> Alerts = new List<Alert>();
        /// <summary>Submitted commands whose outcome (Done or Rejected) became known since the consumer last cleared it.</summary>
        public readonly List<Command> Results = new List<Command>();
        readonly List<Command> tracked = new List<Command>();
        readonly Dictionary<string, int> lastPause = new Dictionary<string, int>();
        /// <summary>A pausing alert whose key already stopped playback within this many ticks only goes to the feed (the kernel's
        /// chronic alerts, e.g. dehydration, repeat every half day). Default: one campaign year.</summary>
        public int RepeatPauseTicks = GameTime.TicksPerYear;
        public int SuppressedPauses { get; private set; }
        /// <summary>The alert that last stopped playback (pause or slow), null if none since the last resume.</summary>
        public Alert AlertStop { get; private set; }
        public void ClearAlertStop() { AlertStop = null; }

        /// <summary>Queues a player command for the start of the next tick (GameSession.Submit); its outcome arrives in
        /// <see cref="Results"/> after that tick. Returns the preview at submission.</summary>
        public Preview Submit(Command c)
        {
            if (Game == null) return new Preview { Valid = false, Reason = "not a game", Effect = "" };
            var p = Game.Submit(c);
            tracked.Add(c);
            return p;
        }

        public Preview PreviewOf(Command c) => Game != null ? Game.PreviewOf(c) : new Preview { Valid = false, Reason = "not a game", Effect = "" };
        public int PendingCommands => tracked.Count;

        /// <summary>Drains the session's new alerts and resolved commands after a tick. Returns true if an alert asks for a pause.</summary>
        bool DrainGame()
        {
            bool stop = false;
            var na = Game.NewAlerts;
            for (int i = 0; i < na.Count; i++)
            {
                var a = na[i];
                Alerts.Add(a);
                if (a.Pause)
                {
                    // the same alert key stops playback at most once per RepeatPauseTicks (chronic alerts still reach the feed)
                    bool repeat = lastPause.TryGetValue(a.Key, out int at) && a.Tick - at < RepeatPauseTicks;
                    if (!repeat || a.Level == AlertLevel.Critical && a.Key == "death") { lastPause[a.Key] = a.Tick; stop = true; AlertStop = a; }
                    else SuppressedPauses++;
                }
                else if (FastForward == Forward.NextAlert && na[i].Level != AlertLevel.Info) { stop = true; AlertStop = na[i]; }
            }
            na.Clear();
            int k = 0;
            for (int i = 0; i < tracked.Count; i++)
            {
                if (tracked[i].Status != CmdStatus.Pending) Results.Add(tracked[i]);
                else tracked[k++] = tracked[i];
            }
            tracked.RemoveRange(k, tracked.Count - k);
            return stop;
        }

        /// <summary>Viewer scenario presets on the adult body (kernel scenarios through EvoSetup, no evolution): they make the
        /// bleeding wound (platelet plug, phagocytes entering the skin, fibroblast repair) and the infection reachable.</summary>
        public static readonly EvoPreset[] ScenarioPresets =
        {
            new EvoPreset { Name = "S05-bleeding", Description = "Healthy adult, scenario 5: a skin wound at tick 120 (blood loss, platelet plug, repair).", Scenario = "5", Days = 11 },
            new EvoPreset { Name = "L2-birth", Fixture = "life", Scenario = "9", Description = "Life from one founding cell through gestation and birth on day 40 (S09), then independent life.", Days = 60 },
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
        public float SpeedTps => TpsOverride > 0f ? TpsOverride : Speeds[SpeedIndex];
        /// <summary>U1 campaign speed ladder: ticks per real second that replace the speed table's entry when above 0 (a step
        /// the table lacks, such as one tick every 5 s). SpeedIndex still sets the presentation tier's neighbour; 0 = unused.</summary>
        public float TpsOverride;
        /// <summary>U1: the hosted campaign waits for the player's decision (GameSession.WaitingForDecision): nothing is
        /// stepped at any speed until it is answered, while the cosmetic animation goes on.</summary>
        public bool WaitingForDecision => Game != null && Game.WaitingForDecision;
        /// <summary>Real seconds since the last tick was stepped (animation clock; the presentation of that tick runs across it).</summary>
        public float SinceTick { get; private set; }
        /// <summary>A single step was requested and waits until the previous step's transitions have finished (V6 P3).</summary>
        public bool StepPending { get; private set; }
        public void RequestStep() { Paused = true; StepPending = true; }
        public void CancelStep() { StepPending = false; }
        public bool IsMaxSpeed => TpsOverride <= 0f && Speeds[SpeedIndex] < 0;
        public bool Running => !Paused && !(PauseOnDeath && Dead);

        public string ClockText()
        {
            int m = MinuteOfDay;
            return "day " + Day + "  " + (m / 60).ToString("00") + ":" + (m % 60).ToString("00");
        }

        /// <summary>One tick. Returns true when a game alert asks for a pause (Alert.Pause).</summary>
        bool StepOne()
        {
            bool stop = false;
            if (Game != null) { Game.Step(); stop = DrainGame(); }
            else Sim.StepTick();
            var ev = Obs.Events;
            for (int i = 0; i < ev.Count; i++) FrameEvents.Add(ev[i]);
            Chron.OnTick(ev);
            Obs.ClearEvents();
            TotalTicksStepped++;
            SinceTick = 0f;
            return stop;
        }

        /// <summary>The game has ended (organism death) or, for presets, the organism is dead.</summary>
        public bool Over => Game != null ? Game.Ended : W.OrganismDead;

        /// <summary>Steps exactly n ticks (ignores pause and the time box). Returns ticks stepped.</summary>
        public int Advance(int n)
        {
            sw.Restart();
            int done = 0;
            for (int i = 0; i < n && !WaitingForDecision; i++) { StepOne(); done++; }   // a pending decision holds the clock
            sw.Stop();
            Record(done);
            return done;
        }

        /// <summary>Single step, also when paused.</summary>
        public void StepSingle() { StepPending = false; Advance(1); }   // does nothing while a decision is pending

        /// <summary>Starts a fast-forward (unpauses; pauses again when reached or when the organism dies).</summary>
        public void StartForward(Forward f)
        {
            FastForward = f;
            forwardTarget = f == Forward.NextDay ? (Day + 1) * TicksPerDay : f == Forward.NextYear ? W.Tick + GameTime.TicksPerYear : Chron.Events.Count;
            if (f != Forward.None) { Paused = false; AlertStop = null; }
        }

        bool ForwardReached()
        {
            if (FastForward == Forward.NextDay || FastForward == Forward.NextYear) return W.Tick >= forwardTarget;
            if (FastForward == Forward.NextEvent) return Chron.Events.Count > forwardTarget;
            return false;   // NextAlert: ends in DrainGame
        }

        /// <summary>Applies the alert policy to a pausing alert: pause, or slow to x1 (both end a fast-forward).</summary>
        void OnPauseAlert()
        {
            bool toAlert = FastForward == Forward.NextAlert;
            if (OnAlert == AlertPolicy.Off && !toAlert) return;
            FastForward = Forward.None;
            if (OnAlert == AlertPolicy.Slow && !toAlert) { int x1 = System.Array.IndexOf(Speeds, 1f); if (SpeedIndex > x1 && x1 >= 0) SpeedIndex = x1; }
            else Paused = true;
        }

        /// <summary>Per-frame stepping at the current speed, limited to MaxStepMs of wall time. Returns ticks stepped.</summary>
        public int Update(float dt)
        {
            SinceTick += dt;
            if (Paused || (PauseOnDeath && Over) || WaitingForDecision) { tickDebt = 0; LastTicksStepped = 0; LastTps = 0; if (Over) FastForward = Forward.None; return 0; }
            int want;
            bool turbo = IsMaxSpeed || FastForward != Forward.None;
            if (turbo) want = int.MaxValue;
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
            double budgetTicks = (turbo && Game != null ? TurboStepMs : MaxStepMs) * Stopwatch.Frequency / 1000.0;
            while (n < want)
            {
                bool alert = StepOne(); n++;
                if (PauseOnDeath && Over) { FastForward = Forward.None; break; }
                if (WaitingForDecision) { tickDebt = 0; break; }   // U1: a decision was raised this tick: stop here, at any speed
                if (alert) { OnPauseAlert(); if (Paused || !IsMaxSpeed && FastForward == Forward.None && turbo) break; }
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
