using System.Collections.Generic;

namespace Cell.Sim.Game
{
    /// <summary>Guardian: the campaign with limited, rechargeable power. Sandbox: free powers. Observer: no intervention.</summary>
    public enum GameMode : byte { Guardian = 0, Sandbox = 1, Observer = 2 }

    /// <summary>Player commands (G2). Possess takes a creature; Order gives it one action; Release lets it go.</summary>
    public enum Power : byte { Nourish = 0, Hydrate = 1, Oxygenate = 2, Heal = 3, Cleanse = 4, Energise = 5, Inspire = 6, Smite = 7, Bless = 8, Possess = 9, Order = 10, Release = 11 }

    /// <summary>Which challenge plan a game uses: Classic is G4 (MVP.md: first challenge at age 3, random); Gameplay is the K1
    /// schedule (GAMEPLAY.md section 6: womb, birth and about ten problems to young adulthood, then G4's random challenges).</summary>
    public enum ChallengeSchedule : byte { Classic = 0, Gameplay = 1 }

    public enum CmdStatus : byte { Pending = 0, Done = 1, Rejected = 2 }

    /// <summary>One player command. The session sets Tick (applied before that tick's step), Cost, Status and Result.</summary>
    public sealed class Command
    {
        public Power Power;
        /// <summary>Target compartment id (an organ), or -1.</summary>
        public int Comp = -1;
        /// <summary>Target cell slot, or -1. CellBorn is the cell's born tick when it was picked (identity check: slots are reused).</summary>
        public int Cell = -1, CellBorn = int.MinValue;
        /// <summary>Substance (Nourish), signal channel (Inspire), gene (Bless), rule id (Order); 1 = pathogens for Smite on a compartment.</summary>
        public int Param;
        /// <summary>Bless: the new gene value. K2: for Nourish, Hydrate, Oxygenate and Smite on an organ, the magnitude (dose
        /// multiplier; 0 or 1 is the standard dose), with the cost multiplied alike.</summary>
        public int Value;
        /// <summary>K2: Oxygenate on an organ only: the dose is repeated every <see cref="GameSession.SustainEvery"/> ticks for
        /// this many hours (0: one dose). Paid in full when cast.</summary>
        public int Hours;
        /// <summary>K2: set by GameSession.Decide (a checkpoint answer). In a checkpoint campaign only these are accepted.</summary>
        public bool FromDecision;
        public int Tick = -1;
        public int Cost;
        public CmdStatus Status;
        public string Result = "";

        public Command Clone() => new Command { Power = Power, Comp = Comp, Cell = Cell, CellBorn = CellBorn, Param = Param, Value = Value, Hours = Hours, FromDecision = FromDecision, Tick = Tick };
        public override string ToString() => $"t{Tick} {Power} comp {Comp} cell {Cell} p {Param} v {Value}{(Hours > 0 ? " h " + Hours : "")}: {Status} cost {Cost} {Result}";
    }

    /// <summary>What a command would do now: validity, cost and a short description (shown before the player casts it).</summary>
    public struct Preview
    {
        public bool Valid; public int Cost; public string Reason, Effect;
    }

    public enum Stage : byte { Genesis = 0, Independence = 1, Growth = 2, Prosperity = 3, Adversity = 4, Decline = 5 }

    public enum AlertLevel : byte { Info = 0, Warning = 1, Critical = 2 }

    public sealed class Alert
    {
        public int Tick; public AlertLevel Level; public string Key, Text;
        /// <summary>True when the viewer should slow down or pause for it (an opportunity to intervene).</summary>
        public bool Pause;
        public override string ToString() => $"t{Tick} [{Level}] {Text}";
    }

    /// <summary>The session's settings. Everything that shapes the run is here, so a save stores it and rebuilds the same run.</summary>
    public sealed class GameConfig
    {
        public GameMode Mode = GameMode.Guardian;
        public ulong Seed = 1;
        /// <summary>LC21 ageing rate (G1 campaign timescale).</summary>
        public int WearOddsTicks = GameTime.CampaignWearOddsTicks;
        /// <summary>Somatic mutation per division, permille (0 = off); the gene is crowd_sense, as `cell-run life --somatic`.</summary>
        public int SomaticPermille = GameTime.CampaignSomaticPermille;
        /// <summary>Challenges on (Guardian and Sandbox) or off.</summary>
        public bool Challenges = true;
        /// <summary>K1: the challenge plan (saved after the other fields in a CGM2 save; a CGM1 save is Classic).</summary>
        public ChallengeSchedule Schedule = ChallengeSchedule.Classic;
        public int MaxPowerMilli = 100000, StartPowerMilli = 100000;
        /// <summary>Power regained per simulated day (milli-power). 10 days are one campaign year.</summary>
        public int RechargeMilliPerDay = 5000;
        public int PossessCost = 5, OrderCost = 1;
        /// <summary>K2: checkpoint decisions (Guardian only): the detector raises problems, the session waits for an answer
        /// (GameSession.PendingDecision, Decide) and free commands are refused (O1: Sandbox keeps them). Saved in CGM3.</summary>
        public bool Checkpoints;
        /// <summary>K2: seed of the presentation generator (option choice and order), separate from the world's (C4). 0: derived
        /// from Seed.</summary>
        public ulong PresentationSeed;
        /// <summary>K2: detector settings (checkpoint campaigns).</summary>
        public DetectorSettings Detect = new DetectorSettings();

        /// <summary>Meter of the checkpoint campaign (GAMEPLAY.md 3-G): power regained per simulated day, milli-power.</summary>
        public const int CampaignRechargeMilliPerDay = 300;

        /// <summary>K2: the Guardian campaign the game offers (GAMEPLAY.md O1-O3): the K1 Gameplay schedule, checkpoint decisions,
        /// meter 100 of 100 that recharges slowly with simulated time. Classic stays selectable through the plain constructor.</summary>
        public static GameConfig Campaign(ulong seed) => new GameConfig
        {
            Mode = GameMode.Guardian, Seed = seed, Schedule = ChallengeSchedule.Gameplay, Checkpoints = true,
            MaxPowerMilli = 100000, StartPowerMilli = 100000, RechargeMilliPerDay = CampaignRechargeMilliPerDay,
        };

        public bool DecisionsOn => Checkpoints && Mode == GameMode.Guardian;

        public void Write(System.IO.BinaryWriter b)
        {
            b.Write((byte)Mode); b.Write(Seed); b.Write(WearOddsTicks); b.Write(SomaticPermille); b.Write(Challenges);
            b.Write(MaxPowerMilli); b.Write(StartPowerMilli); b.Write(RechargeMilliPerDay); b.Write(PossessCost); b.Write(OrderCost);
        }
        public static GameConfig Read(System.IO.BinaryReader b) => new GameConfig
        {
            Mode = (GameMode)b.ReadByte(), Seed = b.ReadUInt64(), WearOddsTicks = b.ReadInt32(), SomaticPermille = b.ReadInt32(), Challenges = b.ReadBoolean(),
            MaxPowerMilli = b.ReadInt32(), StartPowerMilli = b.ReadInt32(), RechargeMilliPerDay = b.ReadInt32(), PossessCost = b.ReadInt32(), OrderCost = b.ReadInt32(),
        };
    }

    /// <summary>G1 campaign timescale: one life-year is 10 simulated days (MVP.md). Biology is unchanged; only the calendar
    /// label and the ageing rate (wear) belong to the campaign.</summary>
    public static class GameTime
    {
        public const int YearDays = 10;
        public const int TicksPerYear = YearDays * Budget.TicksPerDay;
        public const int TargetYears = 80;
        /// <summary>Set by the LC21 sweep (MVP.md, G1).</summary>
        public const int CampaignWearOddsTicks = 300000;
        public const int CampaignSomaticPermille = 0;
        /// <summary>Reference timescale: one year is 365 days, so wear is 36.5 times slower than in the campaign.</summary>
        public const int ReferenceWearOddsTicks = CampaignWearOddsTicks * 73 / 2;

        public static int BirthTick => Scenarios.LifePlan.BirthTick;
        /// <summary>Age since birth in whole ticks (negative before birth).</summary>
        public static int AgeTicks(World w) => w.Tick - BirthTick;
        /// <summary>Age in tenths of a year (integer).</summary>
        public static int AgeTenths(World w) => (int)((long)AgeTicks(w) * 10 / TicksPerYear);
        public static string AgeText(World w)
        {
            if (w.Tick < BirthTick) return "gestation day " + (w.Tick / Budget.TicksPerDay);
            int t = AgeTenths(w); return (t / 10) + "." + (t % 10) + " years";
        }
    }
}
