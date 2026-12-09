using System;
using System.Collections.Generic;
using System.IO;

namespace Cell.Sim.Game
{
    /// <summary>K2 (GAMEPLAY.md 3-D, C5): the live problem detector. A pure observer: it reads PinchIndicators values only (no
    /// physiology, no world write, no draw from any generator), integer arithmetic, and its whole state is saved with the
    /// session. It checks every <see cref="DetectorSettings.CheckEvery"/> ticks and at milestones (birth, scheduled challenge
    /// starts and ends), keeps a rolling mean, a rate of change and a persistence count per watched condition, uses the
    /// catalogue thresholds compiled into the kernel (<see cref="PinchCatalogue"/>), estimates the time to the critical value,
    /// weighs the neuron count as vulnerability (every neuron lost is lost for life), ranks simultaneous problems, raises at most
    /// one problem per condition until that condition has recovered (no nagging), and observes a cooldown after recovery.
    /// Anticipatory checks: where the catalogue shows no usable window (thin air at birth kills within half an hour with no
    /// warning), the omen of an actual scheduled challenge is the trigger.</summary>
    public sealed class Detector
    {
        /// <summary>A watched condition. Each maps to one or more catalogue pinch points by stage and rate.</summary>
        public enum Watch : byte { WombAir = 0, WombFood = 1, Air = 2, Reserves = 3, Infection = 4, Blood = 5, Water = 6, BirthAirOmen = 7, Gut = 8, Sugar = 9 }
        /// <summary>K4: 10 (the gut lining and blood sugar watches added after the omen); CGM3 saves hold 8.</summary>
        public const int WatchCount = 10;
        const int WatchCountV3 = 8;
        public const int Ring = 48;

        public readonly DetectorSettings S;
        // state (saved)
        readonly long[] ring = new long[WatchCount * Ring];
        readonly int[] raisedAt = new int[WatchCount], filled = new int[WatchCount], persist = new int[WatchCount], recoverChecks = new int[WatchCount], coolUntil = new int[WatchCount];
        readonly bool[] active = new bool[WatchCount], armed = new bool[WatchCount];
        int lastCheck = Never, lastRaise = Never, lastNeurons = -1, neuronDropTick = Never;
        const int Never = -1000000000;
        public int Checks, Raised;

        public Detector(DetectorSettings s) { S = s ?? new DetectorSettings(); }

        /// <summary>One detection: the condition, the catalogue pinch point it matches, and how urgent it is.</summary>
        public struct Finding
        {
            public Watch Watch; public string PinchId; public long Value, Mean, RatePerHour; public int EtaTicks, Priority;
        }

        /// <summary>True when a check is due at this tick: the interval, birth, a scheduled challenge's start or end, or an omen.</summary>
        public bool Due(int tick, List<Challenge> plan)
        {
            if (tick % S.CheckEvery == 0) return true;
            if (tick == GameTime.BirthTick + 1) return true;
            foreach (var c in plan) if (c.Start == tick || c.End == tick || c.Warn == tick) return true;
            return false;
        }

        static readonly Indicator[] Ind = { Indicator.ArtO2, Indicator.ArtGlucose, Indicator.ArtO2, Indicator.FatFullPermille, Indicator.Pathogen, Indicator.RedCells, Indicator.BodyWater, Indicator.ArtO2, Indicator.GutCells, Indicator.ArtGlucose };

        /// <summary>The catalogue pinch point that a watched condition stands for now (stage, age and rate decide).</summary>
        public static string PinchOf(Watch wa, int tick, long ratePerHour)
        {
            int ageY = (tick - GameTime.BirthTick) / GameTime.TicksPerYear;
            switch (wa)
            {
                case Watch.WombAir: return "maternal_o2";
                case Watch.WombFood: return "maternal_fuel";
                case Watch.Air: return "low_air_adult";
                case Watch.Reserves:
                    // a famine and a poor harvest look alike in the blood (sugar, amino acids and fat stores fall at about the
                    // same rate in the trace runs), so the reserves map to hunger; malnutrition_child stays in the catalogue
                    return ageY < 12 ? "hunger_child" : "hunger_adult";
                case Watch.Infection: return ageY < 12 ? "infection_child" : "infection_adult";
                case Watch.Blood: return "blood_loss_adult";
                case Watch.Water: return ageY < 12 ? "dehydration_child" : "dehydration_adult";
                case Watch.Gut: return "gut_overload";
                case Watch.Sugar: return "low_sugar";
                default: return "birth_air";
            }
        }

        /// <summary>K4: as <see cref="PinchOf(Watch, int, long)"/>, with the plan: low arterial air while the air outside is
        /// normal (no thin-air challenge in force or just over) is not "low air" but the body using air faster than the lungs
        /// bring it in (the first meal after a famine, a weak lung), pinch point air_demand.</summary>
        public static string PinchOf(Watch wa, int tick, long ratePerHour, List<Challenge> plan)
        {
            if (wa == Watch.Air && plan != null && !ThinAir(tick, plan)) return "air_demand";
            return PinchOf(wa, tick, ratePerHour);
        }

        /// <summary>K4: a thin-air challenge is in force at this tick, or ended less than ThinAirAfterTicks ago (its harm runs on).</summary>
        public static bool ThinAir(int tick, List<Challenge> plan)
        {
            foreach (var c in plan) if (c.Kind == ChallengeKind.LowOxygen && c.Start <= tick && tick < c.End + ThinAirAfterTicks) return true;
            return false;
        }
        public const int ThinAirAfterTicks = 12 * 60;

        bool Applies(Watch wa, int tick)
        {
            int b = GameTime.BirthTick;
            switch (wa)
            {
                case Watch.WombAir: case Watch.WombFood: return tick >= S.WombFrom && tick < b;
                // after birth, once the newborn's blood has settled (the first breaths always dip it: birth_air control)
                case Watch.Air: return tick >= b + S.SettleTicks;
                // harmless at campaign magnitudes (K1: blood regrows, metabolic water holds body water): off by default,
                // because they only drift around their edge
                case Watch.Blood: return S.WatchBlood && tick >= b + S.SettleTicks;
                case Watch.Water: return S.WatchWater && tick >= b + S.SettleTicks;
                // fat stores fill in the first year
                case Watch.Reserves: return tick >= b + S.ReservesFrom;
                case Watch.Infection: return tick >= b;
                // K4: the gut lining feeds the body from the first meal on
                case Watch.Gut: return S.WatchGut && tick >= b + S.SettleTicks;
                // K4: blood sugar after birth (a protein flood in a lean time empties it within hours)
                case Watch.Sugar: return S.WatchSugar && tick >= b + S.SettleTicks;
                default: return false;
            }
        }

        /// <summary>Observes the indicators at a due tick. Returns the most urgent new problem, or null. Plan supplies the
        /// scheduled events (anticipatory checks at an omen). Updates the detector's own state only.</summary>
        public Finding? Check(int tick, long[] ind, List<Challenge> plan)
        {
            Checks++;
            int neurons = (int)ind[(int)Indicator.Neurons];
            if (lastNeurons >= 0 && neurons < lastNeurons && tick > GameTime.BirthTick) neuronDropTick = tick;
            lastNeurons = neurons;
            int vul = neurons <= S.FragileNeurons ? 3 : neurons <= S.FewNeurons ? 2 : 1;
            bool interval = tick % S.CheckEvery == 0;
            Finding? best = null;
            for (int k = 0; k < WatchCount; k++)
            {
                var wa = (Watch)k;
                if (wa == Watch.BirthAirOmen) continue;
                if (!Applies(wa, tick)) { filled[k] = 0; persist[k] = 0; armed[k] = false; continue; }
                long v = ind[(int)Ind[k]];
                // rolling samples on the interval only (milestone checks read without pushing, so the rate keeps its time base)
                if (interval) { Array.Copy(ring, k * Ring, ring, k * Ring + 1, Ring - 1); ring[k * Ring] = v; if (filled[k] < Ring) filled[k]++; }
                int n = Math.Max(1, Math.Min(filled[k], Fast(wa) ? S.FastMeanOf : S.MeanOf));
                long mean = 0; for (int j = 0; j < n; j++) mean += j == 0 && !interval ? v : ring[k * Ring + j];
                mean /= n;
                int back = Math.Min(filled[k] - 1, wa == Watch.Reserves ? S.ReservesRateOver : S.RateOver);
                long rate = back > 0 ? (ring[k * Ring] - ring[k * Ring + back]) * 60 / (back * S.CheckEvery) : 0;
                var e = PinchCatalogue.Find(PinchOf(wa, tick, rate, plan));
                if (e == null) continue;
                // a fragile brain (few neurons) moves the warning edge toward the healthy edge, for the conditions that kill
                // neurons (air, food, infection); harmless drifts (water) and slow regrowth (red cells) keep the edge
                bool shifts = vul > 1 && wa != Watch.Water && wa != Watch.Blood && !Fast(wa);
                long warn = e.Warn + (shifts ? (e.HealthyEdge - e.Warn) * S.VulnerabilityShiftPermille / 1000 : 0);
                // both the rolling mean and the value now (a brief dip that is already over is not a problem)
                bool beyond = e.Falls ? mean < warn && v < warn : mean > warn && v > warn;
                // K4: a thin lining is a problem only while fat waits in the gut that it cannot carry; in a famine the empty
                // gut thins (to 10 in healthy campaigns) and renews with the next meal
                if (wa == Watch.Gut && ind[(int)Indicator.LumenFat] < DetectorSettings.GutLumenFatMin) beyond = false;
                long margin = Math.Abs(e.HealthyEdge - e.Warn) * S.RecoverMarginPermille / 1000;
                bool recovered = e.Falls ? mean >= warn + margin : mean <= warn - margin;
                if (wa == Watch.Reserves)
                {
                    // the stores are a problem while they drain: below the edge and still falling; refilling (slow, years
                    // after a famine) counts as recovered
                    beyond = beyond && rate <= -S.ReservesFallPerHour;
                    recovered = recovered || rate >= 0;
                }
                // armed once the value has been on the healthy side of the edge for RecoverChecks checks (fat stores fill
                // in the first years; the newborn's blood settles)
                if (!armed[k])
                {
                    if (interval && !beyond) { if (++recoverChecks[k] >= S.RecoverChecks) { armed[k] = true; recoverChecks[k] = 0; } }
                    else if (beyond) recoverChecks[k] = 0;
                    continue;
                }
                if (active[k])
                {
                    if (recovered) { if (++recoverChecks[k] >= S.RecoverChecks) { active[k] = false; coolUntil[k] = tick + S.CooldownTicks; persist[k] = 0; } }
                    else recoverChecks[k] = 0;
                    continue;
                }
                if (!interval && !beyond) continue;
                persist[k] = beyond ? persist[k] + 1 : 0;
                int need = Math.Max(1, (wa == Watch.Infection || Fast(wa) ? 1 : S.Persistence) - (vul - 1));
                bool neuronLoss = beyond && neuronDropTick >= tick - S.CheckEvery;
                if (tick < coolUntil[k] || (persist[k] < need && !neuronLoss)) continue;
                // time to the critical value at the present rate (ticks), long.MaxValue when not heading there
                int eta = int.MaxValue;
                if (e.HasCritical)
                {
                    long gap = e.Falls ? mean - e.Critical : e.Critical - mean;
                    long toward = e.Falls ? -rate : rate;
                    eta = gap <= 0 ? 0 : toward > 0 ? (int)Math.Min(int.MaxValue / 2, gap * 60 / toward) : int.MaxValue;
                }
                int pr = (eta == int.MaxValue ? 1 : eta < 6 * 60 ? 4 : eta < 24 * 60 ? 3 : 2) * vul + (neuronLoss ? 3 : 0);
                // K4: a gut lining that is emptying is lost within hours and never comes back (no gut stem cells), and blood
                // sugar that has left the healthy range empties within hours: urgent, and not the same problem as the hunger or
                // the meal that went before them
                if (Fast(wa)) pr = Math.Max(pr, S.UrgentPriority);
                // a condition that follows from a problem already raised and not yet recovered is the same problem (no
                // nagging), unless it is urgent
                bool other = false; for (int j = 0; j < WatchCount; j++) if (j != k && active[j] && tick - raisedAt[j] < S.SameProblemTicks) other = true;
                if (other && pr < S.UrgentPriority) continue;
                if (best == null || pr > best.Value.Priority) best = new Finding { Watch = wa, PinchId = e.Id, Value = v, Mean = mean, RatePerHour = rate, EtaTicks = eta, Priority = pr };
            }
            // anticipatory: thin air announced for the hour of birth (no warning once it begins: birth_air)
            if (best == null)
                foreach (var c in plan)
                    if (c.Warn == tick && c.Kind == ChallengeKind.LowOxygen && c.Start <= GameTime.BirthTick + 60 && c.End > GameTime.BirthTick && !active[(int)Watch.BirthAirOmen])
                    {
                        best = new Finding { Watch = Watch.BirthAirOmen, PinchId = "birth_air", Value = ChallengeDirector.AirPercentOf(c), Mean = ChallengeDirector.AirPercentOf(c), EtaTicks = c.Start - tick, Priority = 4 * vul };
                        break;
                    }
            if (best == null) return null;
            // one problem at a time, and a quiet spell between problems unless the new one is urgent
            if (tick - lastRaise < S.MinGapTicks && best.Value.Priority < S.UrgentPriority) return null;
            return best;
        }

        /// <summary>K4: the follow-up watches (gut lining, blood sugar): short mean, one check beyond the edge, always urgent.</summary>
        static bool Fast(Watch wa) => wa == Watch.Gut || wa == Watch.Sugar;

        /// <summary>Marks a finding as raised (a decision was offered): the condition stays active until it recovers.</summary>
        public void Mark(Finding f, int tick)
        {
            active[(int)f.Watch] = true; raisedAt[(int)f.Watch] = tick; recoverChecks[(int)f.Watch] = 0; persist[(int)f.Watch] = 0; lastRaise = tick; Raised++;
        }

        public bool IsActive(Watch w) => active[(int)w];

        public void Write(BinaryWriter b)
        {
            S.Write(b);
            foreach (var x in ring) b.Write(x);
            for (int k = 0; k < WatchCount; k++) { b.Write(filled[k]); b.Write(persist[k]); b.Write(recoverChecks[k]); b.Write(coolUntil[k]); b.Write(active[k]); b.Write(armed[k]); b.Write(raisedAt[k]); }
            b.Write(lastCheck); b.Write(lastRaise); b.Write(lastNeurons); b.Write(neuronDropTick); b.Write(Checks); b.Write(Raised);
        }

        public static Detector Read(BinaryReader b) => Read(b, true);

        /// <summary>K4: k4 false reads a CGM3 detector (8 watches; the gut and sugar watches stay off).</summary>
        public static Detector Read(BinaryReader b, bool k4)
        {
            var d = new Detector(DetectorSettings.Read(b, k4));
            int nw = k4 ? WatchCount : WatchCountV3;
            for (int k = 0; k < nw * Ring; k++) d.ring[k] = b.ReadInt64();
            for (int k = 0; k < nw; k++) { d.filled[k] = b.ReadInt32(); d.persist[k] = b.ReadInt32(); d.recoverChecks[k] = b.ReadInt32(); d.coolUntil[k] = b.ReadInt32(); d.active[k] = b.ReadBoolean(); d.armed[k] = b.ReadBoolean(); d.raisedAt[k] = b.ReadInt32(); }
            d.lastCheck = b.ReadInt32(); d.lastRaise = b.ReadInt32(); d.lastNeurons = b.ReadInt32(); d.neuronDropTick = b.ReadInt32(); d.Checks = b.ReadInt32(); d.Raised = b.ReadInt32();
            return d;
        }
    }

    /// <summary>K2: detector settings (saved with the session; tuned by `cell-run game --bots`, GAMEPLAY.md section 6).</summary>
    public sealed class DetectorSettings
    {
        public int CheckEvery = 30;
        /// <summary>Samples in the rolling mean, and samples back for the rate of change.</summary>
        public int MeanOf = 4, RateOver = 4;
        /// <summary>Fat stores swing with the meals within a day: their rate is taken over this many samples (a day).</summary>
        public int ReservesRateOver = 47;
        /// <summary>Consecutive checks beyond the warning edge before a problem is raised (infections: one).</summary>
        public int Persistence = 2;
        /// <summary>Back this far inside the warning edge (permille of the gap to the healthy edge) for RecoverChecks checks: recovered.</summary>
        public int RecoverMarginPermille = 250, RecoverChecks = 4;
        /// <summary>K3: a campaign year (was 3 days): a condition that recovers is not raised again within the year (no nagging
        /// about a slow drain or a weak lung; the womb's food is raised once).</summary>
        public int CooldownTicks = 10 * Budget.TicksPerDay;
        public int MinGapTicks = 12 * 60, UrgentPriority = 9;
        public int FewNeurons = 5, FragileNeurons = 3, VulnerabilityShiftPermille = 250;
        public int WombFrom = 4 * Budget.TicksPerDay, SettleTicks = 2 * Budget.TicksPerDay, ReservesFrom = GameTime.TicksPerYear / 2;
        public bool WatchBlood, WatchWater;
        /// <summary>K4: watch the gut lining (GutCells) and the blood sugar after birth (ArtGlucose; on in new campaigns, off
        /// in a CGM3 save), and the samples in their rolling mean (both empty within hours, so the mean is short).</summary>
        public bool WatchGut = true, WatchSugar = true;
        public int FastMeanOf = 2;
        /// <summary>K4: lumen fat (amount) below which a thin gut lining is not raised (a famine's empty gut). Not saved.</summary>
        public const long GutLumenFatMin = 20000;
        /// <summary>Fat stores count as draining at this fall (permille of full per hour) or faster.</summary>
        public int ReservesFallPerHour = 2;
        /// <summary>A condition raised within this many ticks and not yet recovered absorbs other non-urgent findings.</summary>
        public int SameProblemTicks = 3 * Budget.TicksPerDay;

        public void Write(BinaryWriter b)
        {
            foreach (var x in new[] { CheckEvery, MeanOf, RateOver, Persistence, RecoverMarginPermille, RecoverChecks, CooldownTicks, MinGapTicks, UrgentPriority, FewNeurons, FragileNeurons, VulnerabilityShiftPermille, WombFrom, SettleTicks, ReservesFrom }) b.Write(x);
            b.Write(WatchBlood); b.Write(WatchWater); b.Write(ReservesFallPerHour); b.Write(SameProblemTicks); b.Write(ReservesRateOver);
            b.Write(WatchGut); b.Write(WatchSugar); b.Write(FastMeanOf);   // K4
        }
        public static DetectorSettings Read(BinaryReader b) => Read(b, true);

        /// <summary>K4: k4 false reads CGM3 settings (no gut watch).</summary>
        public static DetectorSettings Read(BinaryReader b, bool k4)
        {
            var d = ReadV3(b);
            if (k4) { d.WatchGut = b.ReadBoolean(); d.WatchSugar = b.ReadBoolean(); d.FastMeanOf = b.ReadInt32(); } else { d.WatchGut = false; d.WatchSugar = false; }
            return d;
        }
        static DetectorSettings ReadV3(BinaryReader b) => new DetectorSettings
        {
            CheckEvery = b.ReadInt32(), MeanOf = b.ReadInt32(), RateOver = b.ReadInt32(), Persistence = b.ReadInt32(), RecoverMarginPermille = b.ReadInt32(), RecoverChecks = b.ReadInt32(),
            CooldownTicks = b.ReadInt32(), MinGapTicks = b.ReadInt32(), UrgentPriority = b.ReadInt32(), FewNeurons = b.ReadInt32(), FragileNeurons = b.ReadInt32(), VulnerabilityShiftPermille = b.ReadInt32(),
            WombFrom = b.ReadInt32(), SettleTicks = b.ReadInt32(), ReservesFrom = b.ReadInt32(), WatchBlood = b.ReadBoolean(), WatchWater = b.ReadBoolean(), ReservesFallPerHour = b.ReadInt32(), SameProblemTicks = b.ReadInt32(), ReservesRateOver = b.ReadInt32(),
        };
    }
}
