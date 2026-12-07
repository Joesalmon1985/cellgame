using System.Collections.Generic;
using System.Linq;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>EditMode tests for Agent D (VIEWER.md D1-D5): overlays, tissue panel, timeline, region condition, restart.
    /// No hash constants: hashes are compared between two runs.</summary>
    public class DarwinTests
    {
        static int CompOf(World w, string name) { for (int c = 0; c < w.NC; c++) if (w.Comps[c].Name == name) return c; return -1; }

        [Test]
        public void Overlay_LineageColour_IsPureFunctionOfKernelValues()
        {
            var host = new SimHost("E06-high", 1);
            host.Advance(1440);
            var w = host.W;
            Assert.Greater(w.Clones.Count, 3, "mutant clones expected after a day of E06-high");
            var ov = new CreatureOverlay(w, host.Obs) { Mode = OverlayMode.Lineage };
            var byClone = new Dictionary<int, Vector4>();
            int checkedCells = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0) continue;
                var a = ov.ColorFor(w, i); var b = ov.ColorFor(w, i);
                Assert.AreEqual(a, b, "same call twice");
                if (w.CLineage[i] <= 0) { var u = CreatureOverlay.Untracked * 0.8f; Assert.AreEqual(new Vector3(u.r, u.g, u.b), new Vector3(a.x, a.y, a.z), "untracked cells are muted grey"); }
                int c = w.CClone[i];
                if (byClone.TryGetValue(c, out var prev)) Assert.AreEqual(prev, a, "same clone, same colour (clone " + c + ")");
                else byClone[c] = a;
                checkedCells++;
            }
            Assert.Greater(checkedCells, 1000);
            // same lineage, same hue family; a different clone of the same lineage has a different shade (every clone in the table)
            var founder = CreatureOverlay.LineageColor(1, 1, true);
            for (int c = 0; c < w.Clones.Count; c++)
            {
                var cl = w.Clones[c];
                if (cl.Lineage != 1 || cl.Parent < 0) continue;
                var col = CreatureOverlay.LineageColor(1, c, false);
                var par = CreatureOverlay.LineageColor(1, cl.Parent, w.Clones[cl.Parent].Parent < 0);
                Assert.AreNotEqual(par, col, "clone " + c + " differs from its parent " + cl.Parent);
                Color.RGBToHSV(col, out float h, out _, out _); Color.RGBToHSV(founder, out float h0, out _, out _);
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(h * 360f, h0 * 360f)), 30f, "clone " + c + " keeps its lineage hue");
            }
            Assert.AreNotEqual(CreatureOverlay.LineageBase(1), CreatureOverlay.LineageBase(2), "lineages differ");
            // gene overlay reads CGene: 0 and 1000 give different colours
            Assert.AreNotEqual(CreatureOverlay.GeneRamp(0), CreatureOverlay.GeneRamp(1000));
        }

        [Test]
        public void TissuePanel_NumbersEqualKernel()
        {
            var host = new SimHost("E03-spec0-single", 6);
            host.Advance(2 * 1440 + 17);
            var w = host.W; var ch = host.Chron;
            int gut = ch.TargetComp;
            Assert.AreEqual(CompOf(w, "Gut"), gut);
            var lines = new List<PanelLine>(); var f = new TissueFacts();
            TissuePanel.Build(w, ch, new Terms(), gut, lines, f);
            // independent count from the kernel
            int nt = w.Reg.TypeById.Length;
            var byType = new int[nt]; int residents = 0, l1 = 0, l2 = 0;
            for (int i = 0; i < w.High; i++)
            {
                if (w.CAlive[i] == 0 || w.CPool[i] / 3 != gut) continue;
                int t = w.CType[i];
                var B = w.Reg.TypeById[t].B; bool placed = false;
                for (int k = 0; k + 1 < B.Place.Length; k += 2) if (B.Place[k] >= 0 && B.Place[k] < w.LocalOfComp.Length && w.LocalOfComp[B.Place[k]] == gut) placed = true;
                if (!placed) continue;
                residents++; byType[t]++;
                if (t == ch.TargetType) { if (w.CLineage[i] == 1) l1++; else if (w.CLineage[i] == 2) l2++; }
            }
            Assert.AreEqual(residents, f.Residents);
            CollectionAssert.AreEqual(byType, f.ByType);
            Assert.AreEqual(l1, f.Lineage[1]); Assert.AreEqual(l2, f.Lineage[2]);
            Assert.Greater(l2, 0, "the variant is present on day 2 in seed 6");
            StringAssert.StartsWith(residents + " of " + f.Design, CreatureInspector.Find(lines, "population"));
            StringAssert.StartsWith(l2 + " (", CreatureInspector.Find(lines, "variant (purple)"));
            StringAssert.Contains("variant " + w.LinSpecDone[2] + " / " + w.LinSpecSkipped[2], CreatureInspector.Find(lines, "specialist work done / skipped"));
            // births and deaths from observer events, summed over compartments, equal the ledger
            long births = 0, deaths = 0;
            for (int t = 0; t < nt; t++) { births += w.Ledger.Births[t] + w.Ledger.BurstBirths[t]; deaths += w.Ledger.DeathsOf(t); }
            Assert.AreEqual(births, ch.Births.Sum());
            Assert.AreEqual(deaths, ch.Deaths.Sum());
            StringAssert.StartsWith(ch.Births[gut] + " total", CreatureInspector.Find(lines, "births"));
            // substance level line equals the kernel's pool concentration
            int bp = gut * 3, tp = gut * 3 + 1;
            string g = (w.PoolAmt[bp * World.PS + S.Glucose] * 1000.0 / w.PoolVol[bp]).ToString("0") + " / " + (w.PoolAmt[tp * World.PS + S.Glucose] * 1000.0 / w.PoolVol[tp]).ToString("0");
            Assert.AreEqual(g, CreatureInspector.Find(lines, new Terms().Substance(S.Glucose)));
            Assert.AreEqual(w.PoolSig[tp * World.NSig + Sig.Crowding].ToString(), CreatureInspector.Find(lines, "crowding"));
        }

        static void LineageCounts(World w, int type, out int l1, out int l2)
        {
            l1 = 0; l2 = 0;
            for (int i = 0; i < w.High; i++)
                if (w.CAlive[i] != 0 && w.CType[i] == type) { if (w.CLineage[i] == 1) l1++; else if (w.CLineage[i] == 2) l2++; }
        }

        [Test]
        public void Timeline_FixationLossAndDeath_AgreeWithKernel()
        {
            var host = new SimHost("E02-spec0", 1);
            var w = host.W; var ch = host.Chron;
            var counts = new Dictionary<int, (int, int)>();
            LineageCounts(w, ch.TargetType, out int a0, out int b0); counts[0] = (a0, b0);
            while (!w.OrganismDead && w.Tick < 40 * 1440)
            {
                host.Advance(60);
                LineageCounts(w, ch.TargetType, out int a, out int b); counts[w.Tick] = (a, b);
            }
            Assert.IsTrue(w.OrganismDead, "E02-spec0 seed 1 kills the body (EVOLUTION.md: 20 of 20)");
            var fix = ch.Events.Where(e => e.Kind == TimelineKind.Fixation).ToList();
            var loss = ch.Events.Where(e => e.Kind == TimelineKind.Loss).ToList();
            Assert.AreEqual(1, fix.Count, "one fixation"); Assert.AreEqual(1, loss.Count, "one loss");
            int ft = fix[0].AtTick;
            Assert.IsTrue(counts.ContainsKey(ft), "fixation at an hourly sample");
            Assert.AreEqual(0, counts[ft].Item1, "reference lineage gone at the fixation tick");
            Assert.Greater(counts[ft].Item2, 0, "variant present at the fixation tick");
            Assert.Greater(counts[ft - 60].Item1, 0, "reference lineage still present an hour earlier");
            StringAssert.Contains("variant", fix[0].Bio);
            Assert.AreEqual(ft, loss[0].AtTick);
            var death = ch.Events.Where(e => e.Kind == TimelineKind.OrganismDeath).ToList();
            Assert.AreEqual(1, death.Count);
            Assert.AreEqual(w.DeathTick, death[0].AtTick);
            StringAssert.Contains(w.DeathCause, death[0].Bio);
            Assert.AreEqual(TimelineKind.Start, ch.Events[0].Kind);
            for (int i = 1; i < ch.Events.Count; i++) Assert.LessOrEqual(ch.Events[i - 1].AtTick, ch.Events[i].AtTick + 1440, "events roughly in order");
        }

        [Test]
        public void RegionCondition_FallsWithPopulationAndWellbeing()
        {
            RegionInputs Make(int pop, float wb) => new RegionInputs { Population = pop, Design = 40, MeanWellbeing = wb, Activity = 1f, CrowdRatio = 1f, MinTypeRatio = pop / 40f };
            float prev = 2f; RegionLabel prevLabel = RegionLabel.Thriving;
            foreach (var (pop, wb) in new[] { (40, 0.9f), (36, 0.7f), (30, 0.5f), (22, 0.3f), (15, 0.1f), (8, -0.2f), (3, -0.6f), (0, -1f) })
            {
                var s = RegionCondition.Judge(Make(pop, wb));
                Assert.Less(s.Vitality, prev, "vitality falls at pop " + pop + ", wellbeing " + wb);
                prev = s.Vitality; prevLabel = s.Label;
            }
            Assert.AreEqual(Mood.Content, RegionCondition.Judge(Make(40, 0.9f)).Face.Mood);
            Assert.AreEqual(Mood.Distressed, RegionCondition.Judge(Make(3, -0.6f)).Face.Mood);
            Assert.AreEqual(RegionLabel.Barren, RegionCondition.Judge(Make(0, 0f)).Label);
            // each factor alone lowers vitality
            var full = RegionCondition.Judge(Make(40, 0.9f)).Vitality;
            Assert.Less(RegionCondition.Judge(Make(20, 0.9f)).Vitality, full);
            Assert.Less(RegionCondition.Judge(Make(40, -0.5f)).Vitality, full);
            var lost = Make(40, 0.9f); lost.MinTypeRatio = 0f;   // one resident kind entirely gone (e.g. heart muscle)
            var ls = RegionCondition.Judge(lost);
            Assert.Less(ls.Vitality, full); Assert.AreEqual(Mood.Distressed, ls.Face.Mood);
            var crowded = Make(70, 0.9f); crowded.MinTypeRatio = 1.5f;
            Assert.Greater(RegionCondition.Judge(crowded).Crowding, 0.5f, "population far above design reads as crowded");
        }

        [Test]
        public void Restart_SamePresetAndSeed_ReproducesDayHash()
        {
            var app = ViewerApp.Create("E03-spec0-single", 6);
            try
            {
                app.AdvanceTicks(1440);
                ulong h1 = app.Host.Sim.Days[0].Hash;
                app.Restart("E02-spec0", 3);
                app.AdvanceTicks(100);
                app.Restart("E03-spec0-single", 6);
                Assert.AreEqual(0, app.Host.Tick);
                Assert.AreEqual(1, app.Chron.Events.Count(e => e.Kind == TimelineKind.Start));
                app.AdvanceTicks(1440);
                Assert.AreEqual(h1, app.Host.Sim.Days[0].Hash, "same preset and seed after a restart");
                app.UpdateVisuals(0.02f, 0f);
                Assert.AreEqual(app.Host.W.Live, app.Renderer.InstancesDrawn, "renderer rebound to the new world");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void FastForward_StopsAtNextDayAndNextEvent()
        {
            var h = new SimHost("E03-spec0-single", 6);
            h.StartForward(SimHost.Forward.NextDay);
            for (int i = 0; i < 2000 && h.FastForward != SimHost.Forward.None; i++) h.Update(0.016f);
            Assert.AreEqual(1440, h.Tick); Assert.IsTrue(h.Paused);
            int n = h.Chron.Events.Count;
            h.StartForward(SimHost.Forward.NextEvent);
            for (int i = 0; i < 20000 && h.FastForward != SimHost.Forward.None; i++) h.Update(0.016f);
            Assert.Greater(h.Chron.Events.Count, n, "a new event was reached");
            Assert.IsTrue(h.Paused, "paused at the event");
            Assert.LessOrEqual(h.Chron.Events[n].AtTick, h.Tick);
        }
    }
}
