using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Cell.Sim;
using Cell.Sim.Scenarios;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>EditMode tests for the V0 viewer (docs/cellular/VIEWER.md, B7). No hash constants: the day-1 hash is compared
    /// with the one cell-run wrote to out/viewer/cellrun/days.csv (AgentScripts/viewer-check.ps1 writes it first).</summary>
    public class ViewerTests
    {
        static string RepoRoot => Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));

        static WorldLayout NewLayout(ulong worldSeed)
        {
            var sim = EvoSetup.Build("M0-reference", worldSeed);
            return new WorldLayout(sim.W.Comps, sim.W.Reg, ViewerApp.LayoutSeed);
        }

        [Test]
        public void Layout_IsDeterministic_AndIndependentOfWorldSeed()
        {
            var a = NewLayout(1); var b = NewLayout(1); var c = NewLayout(7);
            foreach (var other in new[] { b, c })
            {
                Assert.AreEqual(a.Regions.Length, other.Regions.Length);
                for (int i = 0; i < a.Regions.Length; i++)
                {
                    Assert.AreEqual(a.Regions[i].Name, other.Regions[i].Name);
                    Assert.AreEqual(a.Regions[i].Center, other.Regions[i].Center, "centre of " + a.Regions[i].Name);
                    Assert.AreEqual(a.Regions[i].Radius, other.Regions[i].Radius);
                }
                Assert.AreEqual(a.GridW, other.GridW); Assert.AreEqual(a.GridH, other.GridH);
                CollectionAssert.AreEqual(a.Height, other.Height, "height field");
                CollectionAssert.AreEqual(a.FluidKind, other.FluidKind, "fluid field");
                CollectionAssert.AreEqual(a.OutlineR, other.OutlineR, "outline");
            }
        }

        [Test]
        public void Layout_EveryPoolHasAPlace_OrgansSeparateAndInsideTheBody()
        {
            var sim = EvoSetup.Build("M0-reference", 1);
            var L = new WorldLayout(sim.W.Comps, sim.W.Reg, ViewerApp.LayoutSeed);
            Assert.AreEqual(sim.W.NP, L.PoolCount, "pools in layout vs World.NP");
            for (int p = 0; p < L.PoolCount; p++) Assert.IsTrue(L.HasPlace(p), "pool " + p + " (" + L.Regions[p / 3].Name + ") has no place");
            Assert.IsNotNull(L.ArterialChannel); Assert.IsNotNull(L.VenousChannel);
            var organs = L.Regions.Where(r => !r.IsTrunk && !r.IsRim).ToArray();
            Assert.GreaterOrEqual(organs.Length, 11);
            for (int i = 0; i < organs.Length; i++)
            {
                Assert.Less(L.BodyQ(organs[i].Center, out _), 1f, organs[i].Name + " outside the body");
                for (int j = i + 1; j < organs.Length; j++)
                    Assert.Greater(Vector2.Distance(organs[i].Center, organs[j].Center), organs[i].Radius + organs[j].Radius, organs[i].Name + " overlaps " + organs[j].Name);
            }
            // every organ is reached by a branch of both trunks
            foreach (var r in L.Regions.Where(r => !r.IsTrunk))
            {
                Assert.Contains(r.Local, L.ArterialChannel.BranchRegion, "arterial branch to " + r.Name);
                Assert.Contains(r.Local, L.VenousChannel.BranchRegion, "venous branch to " + r.Name);
            }
            // samples land inside the grid and on finite heights
            var any = L.Regions.First(r => !r.IsTrunk && !r.IsRim);
            var pt = L.SampleTissue(any, 0.3f, 0.7f);
            Assert.IsTrue(L.Bounds.Contains(pt));
            Assert.IsFalse(float.IsNaN(L.HeightAt(pt.x, pt.y)));
        }

        /// <summary>LIFECYCLE.md: the Life preset (one founding cell, embryo and adult compartments in one world) is viewable:
        /// every pool has a place, and the instances follow the kernel from 1 cell through day 4 (heart and vessels exist).</summary>
        [Test]
        public void LifePreset_EveryPoolHasAPlace_AndInstancesFollowDevelopment()
        {
            var app = ViewerApp.Create("L1-life", 1);
            try
            {
                var L = new WorldLayout(app.Host.W.Comps, app.Host.W.Reg, ViewerApp.LayoutSeed);
                Assert.AreEqual(app.Host.W.NP, L.PoolCount);
                for (int p = 0; p < L.PoolCount; p++) Assert.IsTrue(L.HasPlace(p), "pool " + p + " (" + L.Regions[p / 3].Name + ") has no place");
                Assert.AreEqual(1, app.Host.W.Live, "one founding cell");
                foreach (int n in new[] { 0, 720, 5040 })
                {
                    app.AdvanceTicks(n);
                    app.UpdateVisuals(1f / 30f, 60f);
                    var w = app.Host.W;
                    Assert.AreEqual(w.Live, app.Renderer.InstancesDrawn, "instances at tick " + w.Tick);
                    Assert.AreEqual(w.Live, app.Pop.ActiveCount, "population at tick " + w.Tick);
                }
                Assert.Greater(app.Host.W.CountByType[Budget.THeartMuscle], 0, "heart muscle by day 4");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void Instances_EqualWorldLive_AfterTicks()
        {
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                foreach (int n in new[] { 0, 60, 400 })
                {
                    app.AdvanceTicks(n);
                    app.UpdateVisuals(1f / 30f, 60f);
                    var w = app.Host.W;
                    Assert.AreEqual(w.Live, app.Renderer.InstancesDrawn, "instances at tick " + w.Tick);
                    Assert.AreEqual(w.Live, app.Pop.ActiveCount, "population at tick " + w.Tick);
                    for (int s = 0; s < app.Pop.Cap; s++)
                    {
                        if (app.Pop.Active[s] == 0) continue;
                        Assert.AreEqual(app.Host.Obs.Uid[s], app.Pop.SlotUid[s], "uid of slot " + s);
                        Assert.AreEqual(w.CPool[s], app.Pop.SlotPool[s], "pool of slot " + s);
                        var p = app.Pop.Pos[s];
                        Assert.IsFalse(float.IsNaN(p.x) || float.IsNaN(p.y) || float.IsNaN(p.z), "position of slot " + s);
                    }
                }
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void SimHost_SpeedsPauseAndStep()
        {
            var h = new SimHost("M0-reference", 1);
            h.SpeedIndex = Array.IndexOf(SimHost.Speeds, 15f);
            Assert.AreEqual(15, h.Update(1f));
            h.Paused = true;
            Assert.AreEqual(0, h.Update(1f));
            h.StepSingle();
            Assert.AreEqual(16, h.Tick);
            h.Paused = false; h.SpeedIndex = SimHost.Speeds.Length - 1; h.MaxStepMs = 5f;
            int n = h.Update(0.016f);
            Assert.Greater(n, 0);
            Assert.Less(h.LastStepMs, 200.0, "time box");
            Assert.AreEqual(0, h.Obs.Events.Count, "observer events drained");
        }

        [Test]
        public void Day1Hash_EqualsCellRun()
        {
            string csv = Path.Combine(RepoRoot, "out", "viewer", "cellrun", "days.csv");
            Assert.IsTrue(File.Exists(csv), "missing " + csv + " (run AgentScripts/viewer-check.ps1, which writes it with cell-run)");
            string expected = null;
            foreach (var line in File.ReadAllLines(csv).Skip(1))
            {
                var f = line.Split(',');
                if (f.Length > 3 && f[0] == "1") expected = f[3];
            }
            Assert.IsNotNull(expected, "no day 1 row in " + csv);
            var h = new SimHost("M0-reference", 1);
            h.Advance(1440);
            Assert.AreEqual(1, h.Sim.Days.Count);
            Assert.AreEqual(expected, h.Sim.Days[0].Hash.ToString("x16"));
        }

        // ---- static scan: the viewer never writes kernel state (VIEWER.md section 2) ----

        static readonly string KernelFields = "CType|CPool|Inv|CDamage|CAge|CDeathAge|CAlive|CBornTick|CProgress|CLastCause|CLineage|CClone|CGene|Clones|PoolAmt|PoolVol|PoolSig|Pathogen|" +
            "CountByType|VesselCount|GasSurfaceCount|CellsInPool|Tick|Live|High|OrganismDead|DeathTick|DeathCause|Sealed|AirO2Percent|PumpWork|BreathWork|Work|WorkPrev|" +
            "Uid|ParentUid|Children|LastRule|LastFn|LastTick|SkippedSpec|NextUid|Obs|Rng|Ledger|Days|RecordDays|OnTick|Scenario";
        static readonly Regex WriteRx = new Regex(@"\.(" + KernelFields + @")\b\s*(\[[^\]]*\])?\s*(=(?!=)|\+=|-=|\*=|/=|\|=|&=|\+\+|--)");
        static readonly Regex PreIncRx = new Regex(@"(\+\+|--)\s*[\w\.]+\.(" + KernelFields + @")\b");
        static readonly Regex CallRx = new Regex(@"\.(Kill|KillOutside|SetSignal|AddSignal|ExternalIn|ExternalOut|ExternalOutFromCell|EnableEvo|SetCellStrategy|ApplyEvo|RunUntil|RunDays|RecordDay|Step|Detach|Load|Save|Clear|Add|Remove|Next\w*)\s*\(");
        static readonly Regex KernelReceiverRx = new Regex(@"\b(W|w|World|world|Sim|sim|Obs|obs|O|Observer|Host\.W|Host\.Obs|Host\.Sim)\.");

        [Test]
        public void Viewer_DoesNotWriteKernelState()
        {
            string dir = Path.Combine(Application.dataPath, "CellView");
            var files = Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories).Where(f => Path.GetFileName(f) != "ViewerTests.cs").ToArray();
            Assert.Greater(files.Length, 5);
            var bad = new List<string>();
            var stepCallers = new List<string>();
            foreach (var f in files)
            {
                var lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                {
                    string code = lines[i]; int cm = code.IndexOf("//", StringComparison.Ordinal); if (cm >= 0) code = code.Substring(0, cm);
                    string where = Path.GetFileName(f) + ":" + (i + 1) + ": " + lines[i].Trim();
                    if (WriteRx.IsMatch(code) || PreIncRx.IsMatch(code)) bad.Add("write " + where);
                    // mutating calls on a kernel receiver (W., Sim., Obs. ...); Obs.ClearEvents is the one allowed exception
                    foreach (Match m in KernelReceiverRx.Matches(code))
                    {
                        string rest = code.Substring(m.Index);
                        var call = CallRx.Match(rest);
                        if (call.Success && call.Index == m.Length - 1) bad.Add("call " + where);
                        if (rest.StartsWith(m.Value + "Events.", StringComparison.Ordinal) && Regex.IsMatch(rest, @"^\S+\.Events\.(Add|Clear|Remove|Insert)")) bad.Add("events write " + where);
                    }
                    if (code.Contains("StepTick(")) stepCallers.Add(Path.GetFileName(f));
                }
            }
            Assert.IsEmpty(bad, "viewer writes kernel state:\n" + string.Join("\n", bad));
            CollectionAssert.AreEquivalent(new[] { "SimHost.cs" }, stepCallers.Distinct().ToArray(), "only SimHost steps the kernel");
        }

        [Test]
        public void Scan_DetectsWrites()
        {
            // guards the guard: the patterns catch typical writes
            Assert.IsTrue(WriteRx.IsMatch("W.CPool[s] = 3;"));
            Assert.IsTrue(WriteRx.IsMatch("app.Host.W.Inv[k] += 5;"));
            Assert.IsTrue(WriteRx.IsMatch("w.Tick++;"));
            Assert.IsTrue(WriteRx.IsMatch("W.Obs = null;"));
            Assert.IsFalse(WriteRx.IsMatch("int p = W.CPool[s];"));
            Assert.IsFalse(WriteRx.IsMatch("if (W.Live == n) {}"));
            var m = KernelReceiverRx.Match("W.Kill(3, Cause.Age);");
            Assert.IsTrue(m.Success && CallRx.Match("W.Kill(3, Cause.Age);".Substring(m.Index)).Index == m.Length - 1);
        }
    }
}
