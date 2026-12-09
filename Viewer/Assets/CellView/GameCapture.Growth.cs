using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Cell.Sim;
using UnityEngine;

namespace CellView
{
    /// <summary>U2 capture: the world growing into existence (Growth.cs, Territory.cs), played through real frames at the
    /// campaign's speeds (not AdvanceTicks), so journeys, trails and labour are on screen. Campaign seed 5, decisions answered
    /// Do Nothing. Writes g01..g12 (the growth series), o1..o3 (one organ at three stages), j1..j3 (a birth and its journey),
    /// e1..e2 (a newborn rising out of the ground, when one happens) and logs territory, stages and performance.
    /// `CellularLife.exe -cellgame-capture DIR -cellgame-growth-only` runs this part alone.</summary>
    public sealed partial class ViewerBehaviour
    {
        static readonly (int tick, string name)[] GrowthMarks =
        {
            (0, "g01_conception"), (120, "g02_2h"), (480, "g03_8h"), (1440, "g04_day01"), (2 * 1440, "g05_day02"), (4 * 1440, "g06_day04"),
            (8 * 1440, "g07_day08"), (12 * 1440, "g08_day12"), (20 * 1440, "g09_day20"), (30 * 1440, "g10_day30"), (40 * 1440 - 30, "g11_day40"),
        };

        int Walking() { int n = 0; var p = App.Pop; for (int s = 0; s < p.Cap; s++) if (p.Active[s] != 0 && p.LegCount[s] > 0) n++; return n; }

        string StageLine()
        {
            var L = App.Layout; var sb = new StringBuilder();
            for (int r = 0; r < L.Regions.Length; r++)
            {
                if (L.Regions[r].IsTrunk) continue;
                sb.Append(' ').Append(L.Regions[r].Name).Append('=').Append(L.Stage[r].ToString("0.0", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        string GrowthLine()
        {
            var a = App; var p = a.Pop; var g = a.Growth;
            return string.Format(CultureInfo.InvariantCulture,
                "  live {0}, territory {1:0.0} % of the body (bounds {2:0}x{3:0}), spread steps {4}, emerged {5} (at mother {6}, own place unrevealed {7}), journeys {8}, labour cosmetic {9} real {10}, visual {11:0.00} ms (growth {13:0.00}, animate {14:0.00}), walking now {15}\n  stages:{12}",
                a.Host.W.Live, g.Terr.ShownShare() * 100f, g.Terr.ShownBounds.width, g.Terr.ShownBounds.height, g.SpreadSteps, p.Emerged, p.EmergedAtMother, p.EmergedUnrevealed, p.Treks,
                p.LabourCosmetic, p.LabourReal, a.LastVisualMs, StageLine(), a.LastGrowthMs, a.LastAnimateMs, Walking());
        }

        /// <summary>Plays at the campaign speed until the tick (decisions answered Do Nothing); the speed drops near the mark so
        /// it is not overshot by much. Pauses there.</summary>
        IEnumerator PlayTo(int tick, int maxFrames = 200000)
        {
            var h = App.Host;
            for (int f = 0; f < maxFrames && h.Tick < tick && !h.Over; f++)
            {
                if (h.WaitingForDecision) { ChooseButton(3); yield return null; continue; }
                int left = tick - h.Tick;
                int step = left <= 150 ? 8 : left <= 1500 ? 9 : CampaignSpeed.Max;
                if (CampaignStep != step) SetCampaignSpeed(step);
                yield return null;
            }
            SetCampaignSpeed(0);
        }

        IEnumerator GrowthCapture(string dir, StringBuilder log, StringBuilder fails)
        {
            var inv = CultureInfo.InvariantCulture;
            NewCampaign(5);
            var h = App.Host;
            SetCampaignSpeed(0);
            log.AppendLine("U2 world growth, campaign seed 5 (decisions answered Do Nothing), played at the campaign speeds");
            int gut = h.W.LocalOfCompSafe(Budget.CGut);
            bool journeyShot = false, emergeShot = false;
            int closeups = 0;
            var closeAt = new[] { 2 * 1440, 6 * 1440, 16 * 1440 };
            for (int m = 0; m < GrowthMarks.Length; m++)
            {
                var (tick, name) = GrowthMarks[m];
                // a birth and its journey, and a newborn rising out of the ground: hunted at x60 in the first days
                if (!journeyShot && h.Tick >= 480 && h.Tick < 4 * 1440)
                {
                    var e = HuntJourney(dir, log, fails, 4 * 1440, ok => journeyShot = ok);
                    while (e.MoveNext()) yield return e.Current;
                }
                if (!emergeShot && h.Tick >= 480 && h.Tick < 8 * 1440)
                {
                    var e = HuntEmergence(dir, log, fails, 8 * 1440, ok => emergeShot = ok);
                    while (e.MoveNext()) yield return e.Current;
                    // U3: a newborn whose mother is not shown, staged (GameCapture.FirstPerson.cs), whether or not one happened
                    var se = StagedEmergence(dir, log, fails); while (se.MoveNext()) yield return se.Current;
                    emergeShot = true;
                }
                while (closeups < closeAt.Length && closeAt[closeups] < tick)
                {
                    var e = PlayTo(closeAt[closeups]); while (e.MoveNext()) yield return e.Current;
                    App.LookAtRegion(gut);
                    yield return Frames(60);
                    yield return Shot(dir, "o" + (closeups + 1) + "_gut_stage" + App.Layout.Stage[gut].ToString("0.0", inv), log, fails);
                    log.AppendLine("  gut close-up: stage " + App.Layout.Stage[gut].ToString("0.00", inv) + ", build " + App.Layout.Build[gut].ToString("0.00", inv) + ", residents " + App.Living.Organs.Last[gut].Tissue);
                    App.View.Overview();
                    closeups++;
                }
                {
                    var e = PlayTo(tick); while (e.MoveNext()) yield return e.Current;
                }
                if (h.Over) { fails.AppendLine("the body died during gestation: " + h.W.DeathCause); yield break; }
                if (!App.View.Framing) App.View.Overview();
                yield return Frames(m == 0 ? 90 : 45);
                yield return Shot(dir, name, log, fails);
                log.AppendLine(GrowthLine());
                if (name == "g11_day40")
                {
                    // U3: a placental creature's eyes through the birth: its death seen from inside, then back
                    var e = FirstPersonDeath(dir, log, fails); while (e.MoveNext()) yield return e.Current;
                }
                if (tick == 12 * 1440)
                {
                    // performance: the fastest step at day 12 (2,600 creatures), as the campaign capture measures it
                    SetCampaignSpeed(CampaignSpeed.Max);
                    long s0 = h.TotalTicksStepped; var ws = Stopwatch.StartNew(); int frames = 0; double fsum = 0, vis = 0, grow = 0, anim = 0, samp = 0;
                    while (ws.Elapsed.TotalSeconds < 5.0 && !h.WaitingForDecision && !h.Over) { yield return null; frames++; fsum += Time.unscaledDeltaTime; vis += App.LastVisualMs; grow += App.LastGrowthMs; anim += App.LastAnimateMs; samp += App.Growth.SampleMs; }
                    log.AppendLine(string.Format(inv, "fastest step at gestation day 12 (U2): {0:0} ticks/s, {1:0.0} frames/s (frame {2:0.0} ms), visual update {3:0.00} ms (growth {5:0.00}, of which the organ sample moved from LivingLandscape {8:0.00}; animate {6:0.00}), {4} creatures, walking now {7}",
                        (h.TotalTicksStepped - s0) / ws.Elapsed.TotalSeconds, frames / ws.Elapsed.TotalSeconds, fsum / System.Math.Max(1, frames) * 1000, vis / System.Math.Max(1, frames), h.W.Live, grow / System.Math.Max(1, frames), anim / System.Math.Max(1, frames), Walking(), samp / System.Math.Max(1, frames)));
                    SetCampaignSpeed(0);
                }
            }
            // just after birth: the rest of the body fills in from what is there, then everything is as the adult world
            {
                int birth = 40 * 1440 + 30;
                var e = PlayTo(birth); while (e.MoveNext()) yield return e.Current;
                if (h.Over) { fails.AppendLine("died at birth: " + h.W.DeathCause); yield break; }
                SetCampaignSpeed(5);
                yield return Frames(20);
                if (!App.View.Framing) App.View.Overview();
                yield return Shot(dir, "g12a_birth_filling", log, fails);
                log.AppendLine(GrowthLine());
                yield return WaitUntil(() => !App.Growth.Terr.On, 1200);
                yield return Frames(60);
                App.View.Overview();
                yield return Frames(30);
                yield return Shot(dir, "g12_after_birth", log, fails);
                log.AppendLine(GrowthLine());
                if (App.Growth.Terr.On) fails.AppendLine("the territory was still on 20 s after birth");
                for (int r = 0; r < App.Layout.Stage.Length; r++) if (App.Layout.Stage[r] < 5f) { fails.AppendLine("after birth " + App.Layout.Regions[r].Name + " is at stage " + App.Layout.Stage[r]); break; }
                SetCampaignSpeed(0);
            }
        }

        /// <summary>Waits (x60) for a creature to start a journey across the ground; then follows it at x1: born, on its way,
        /// arrived.</summary>
        IEnumerator HuntJourney(string dir, StringBuilder log, StringBuilder fails, int until, System.Action<bool> done)
        {
            var h = App.Host; var p = App.Pop;
            int seen = p.LastTrek; long n0 = p.Treks;
            SetCampaignSpeed(8);
            for (int f = 0; f < 20000 && h.Tick < until && !h.Over; f++)
            {
                if (h.WaitingForDecision) ChooseButton(3);
                if (p.Treks > n0) break;
                yield return null;
            }
            if (p.Treks == n0) { log.AppendLine("  no journey started before tick " + until); SetCampaignSpeed(0); done(false); yield break; }
            int s = p.LastTrek; long uid = p.SlotUid[s];
            SetCampaignSpeed(1);
            App.Selection.Select(s, uid);
            App.View.LookAt(p.Pos[s], 30f, 0f, 58f);
            string from = p.DispPool[s] >= 0 ? App.Layout.Regions[p.DispPool[s] / 3].Name : "?";
            yield return Frames(2);
            yield return Shot(dir, "j1_born_turns", log, fails);
            var start = p.Pos[s];
            for (int f = 0; f < 600 && p.Active[s] != 0 && p.SlotUid[s] == uid && p.LegCount[s] > 0; f++)
            {
                App.View.Focus = Vector3.Lerp(App.View.Focus, p.Pos[s], 0.2f);
                if (f == 45) { yield return Shot(dir, "j2_journey", log, fails); continue; }
                yield return null;
            }
            yield return Frames(30);
            App.View.Focus = p.Pos[s];
            yield return Frames(5);
            yield return Shot(dir, "j3_arrived", log, fails);
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "  journey: slot {0} ({1}), born by her mother in {2}, walked {3:0.0} units to {4}; first shown {5} ({6})",
                s, h.W.Reg.TypeById[h.W.CType[s]].Name, from, Vector3.Distance(start, p.Pos[s]), App.Layout.Regions[Mathf.Max(0, p.DispPool[s]) / 3].Name,
                p.FirstPos[s], p.FirstFrom[s] == CreaturePopulation.FromMother ? "at her mother" : p.FirstFrom[s] == CreaturePopulation.FromGround ? "out of the ground" : "at home"));
            App.Selection.Clear();
            App.View.Overview();
            SetCampaignSpeed(0);
            done(true);
        }

        /// <summary>Waits (x15) for a newborn without a shown mother rising out of the ground; two shots of it.</summary>
        IEnumerator HuntEmergence(string dir, StringBuilder log, StringBuilder fails, int until, System.Action<bool> done)
        {
            var h = App.Host; var p = App.Pop;
            long n0 = p.Emerged;
            SetCampaignSpeed(7);
            for (int f = 0; f < 3000 && h.Tick < until && !h.Over; f++)
            {
                if (h.WaitingForDecision) ChooseButton(3);
                if (p.Emerged > n0) break;
                yield return null;
            }
            if (p.Emerged == n0) { log.AppendLine("  no newborn rose out of the ground in 3000 frames at x15 (every mother was shown)"); SetCampaignSpeed(0); done(false); yield break; }
            int s = p.LastEmerge;
            SetCampaignSpeed(0);
            App.View.LookAt(p.Pos[s], 16f, 0f, 40f);
            yield return Frames(1);
            yield return Shot(dir, "e1_emerging", log, fails);
            yield return Frames(40);
            yield return Shot(dir, "e2_emerged", log, fails);
            log.AppendLine(string.Format(CultureInfo.InvariantCulture, "  emergence: slot {0} ({1}) in {2}, revealed ground there {3}",
                s, h.W.Reg.TypeById[h.W.CType[s]].Name, App.Layout.Regions[Mathf.Max(0, p.DispPool[s]) / 3].Name, App.Growth.RevealedAt(p.Pos[s].x, p.Pos[s].z)));
            App.View.Overview();
            done(true);
        }
    }
}
