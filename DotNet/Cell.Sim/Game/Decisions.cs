using System.IO;

namespace Cell.Sim.Game
{
    /// <summary>K2 (GAMEPLAY.md 3-F, C2-C4, O4): one option of a checkpoint decision. A miracle with its fixed target (no aiming),
    /// or Do Nothing. No odds, results or good/bad labels: name, one-line effect and cost only.</summary>
    public sealed class DecisionOption
    {
        /// <summary>MiracleBook id; null for Do Nothing.</summary>
        public string MiracleId;
        public string Name, Effect;
        /// <summary>Whole power units (0 for Do Nothing).</summary>
        public int Cost;
        /// <summary>Target organ (compartment id) of the miracle, -1 for Do Nothing.</summary>
        public int Comp = -1;
        /// <summary>The command Decide submits (FromDecision set); null for Do Nothing.</summary>
        public Command Command;
        public bool DoNothing => Command == null;

        internal void Write(BinaryWriter b)
        {
            b.Write(MiracleId ?? ""); b.Write(Name ?? ""); b.Write(Effect ?? ""); b.Write(Cost); b.Write(Comp); b.Write(Command != null);
            if (Command != null) GameSession.WriteCmd(b, Command, true);
        }
        internal static DecisionOption Read(BinaryReader b)
        {
            var o = new DecisionOption { MiracleId = b.ReadString(), Name = b.ReadString(), Effect = b.ReadString(), Cost = b.ReadInt32(), Comp = b.ReadInt32() };
            if (o.MiracleId.Length == 0) o.MiracleId = null;
            if (b.ReadBoolean()) o.Command = GameSession.ReadCmd(b, true);
            return o;
        }
    }

    /// <summary>K2: a pending checkpoint decision (kernel state, saved and replayed). Options are the miracles (up to three, in
    /// a shuffled order) followed by Do Nothing, always last.</summary>
    public sealed class Decision
    {
        /// <summary>1 for the first decision of the life, then counting up.</summary>
        public int Number;
        /// <summary>Tick at which the decision was raised (the session waits there).</summary>
        public int Tick;
        /// <summary>Catalogue pinch point (docs/cellular/pinch_points.json).</summary>
        public string PinchId;
        /// <summary>The organ that speaks: a compartment id as the kernel names them (Budget.CLung, ...), and its name.</summary>
        public int Comp;
        public string Region;
        /// <summary>Stable key of the message (localisation, organ face) and its plain English text.</summary>
        public string MessageKey, Message;
        /// <summary>The detected value of the catalogue indicator and the estimated ticks to its critical value (int.MaxValue: not heading there).</summary>
        public long Value; public int EtaTicks;
        public DecisionOption[] Options;
        public int NothingIndex => Options.Length - 1;
        /// <summary>K3: a short player-facing name of the organ that speaks, in plain English ("the heart", "the gut lining",
        /// "the womb"); derived from Comp (not saved separately).</summary>
        public string Place => PlaceOf(Comp);

        /// <summary>K3: the player-facing name of a compartment ("the lungs"); "the body" for an unknown id.</summary>
        public static string PlaceOf(int comp)
        {
            switch (comp)
            {
                case Budget.CArterial: return "the arteries";
                case Budget.CVenous: return "the veins";
                case Budget.CLung: return "the lungs";
                case Budget.CBrain: return "the brain";
                case Budget.CHeart: return "the heart";
                case Budget.CGut: return "the gut lining";
                case Budget.CLiver: return "the liver";
                case Budget.CKidney: return "the kidneys";
                case Budget.CMuscle: return "the muscles";
                case Budget.CFat: return "the fat stores";
                case Budget.CSkin: return "the skin";
                case Budget.CMarrow: return "the marrow";
                case Budget.CPancreas: return "the pancreas";
                case Budget.CLymph: return "the lymph nodes";
                case Budget.CEmbryoOuter: return "the womb";
                case Budget.CEmbryoInner: case Budget.CEmbryoEctoderm: case Budget.CEmbryoMesoderm: case Budget.CEmbryoEndoderm: return "the embryo";
                default: return "the body";
            }
        }

        internal void Write(BinaryWriter b)
        {
            b.Write(Number); b.Write(Tick); b.Write(PinchId); b.Write(Comp); b.Write(Region ?? ""); b.Write(MessageKey); b.Write(Message); b.Write(Value); b.Write(EtaTicks);
            b.Write(Options.Length); foreach (var o in Options) o.Write(b);
        }
        internal static Decision Read(BinaryReader b)
        {
            var d = new Decision { Number = b.ReadInt32(), Tick = b.ReadInt32(), PinchId = b.ReadString(), Comp = b.ReadInt32(), Region = b.ReadString(), MessageKey = b.ReadString(), Message = b.ReadString(), Value = b.ReadInt64(), EtaTicks = b.ReadInt32() };
            d.Options = new DecisionOption[b.ReadInt32()];
            for (int k = 0; k < d.Options.Length; k++) d.Options[k] = DecisionOption.Read(b);
            return d;
        }
    }

    /// <summary>K2: an answered decision (the replay log).</summary>
    public sealed class DecisionRecord
    {
        public int Number, Tick, Option, Cost;
        public string PinchId, MiracleId;

        internal void Write(BinaryWriter b) { b.Write(Number); b.Write(Tick); b.Write(Option); b.Write(Cost); b.Write(PinchId); b.Write(MiracleId ?? ""); }
        internal static DecisionRecord Read(BinaryReader b)
        {
            var r = new DecisionRecord { Number = b.ReadInt32(), Tick = b.ReadInt32(), Option = b.ReadInt32(), Cost = b.ReadInt32(), PinchId = b.ReadString(), MiracleId = b.ReadString() };
            if (r.MiracleId.Length == 0) r.MiracleId = null;
            return r;
        }
        public override string ToString() => $"#{Number} {GameSession.TickText(Tick)} {PinchId}: {(MiracleId ?? "nothing")} (cost {Cost})";
    }
}
