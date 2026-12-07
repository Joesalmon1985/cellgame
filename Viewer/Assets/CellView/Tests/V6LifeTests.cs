using System;
using System.Collections.Generic;
using System.Text;
using Cell.Sim;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>V6 phase 2: lifecycle (division, death, differentiation), activity table and particles, Darwinian visibility.</summary>
    public class V6LifeTests
    {
        static ViewerApp app;

        [OneTimeSetUp] public void Up() { app = ViewerApp.Create("M0-reference", 1); app.AdvanceTicks(1440); app.Pop.FxRange = 1e9f; }
        [OneTimeTearDown] public void Down() { app?.Dispose(); app = null; }

        static void Speed(ViewerApp a, float tps)
        {
            int i = Array.IndexOf(SimHost.Speeds, tps);
            Assert.GreaterOrEqual(i, 0);
            a.Host.SpeedIndex = i; a.Host.Paused = false;
        }

        static bool AtOwnHome(CreaturePopulation p, RouteGraph g, int s)
        {
            var at = p.At[s];
            if (at.Kind != PlaceKind.Point) return true;     // riders settle into their channel place
            for (int k = 0; k < 12; k++)
            {
                var h = g.Home(k == 0 ? p.SlotUid[s] : p.SlotUid[s] * 7919 + k, p.SlotPool[s], p.SlotType[s]);
                if ((h.Point - at.Point).sqrMagnitude < 1e-4f) return true;
            }
            return (at.Point - new Vector2(p.Pos[s].x, p.Pos[s].z)).sqrMagnitude < 1e-4f;   // kept her bud place (no candidate near)
        }

        [Test]
        public void Division_ShowsTheRealMotherAndDaughter_AndTheDaughterSettlesAtHome()
        {
            var p = app.Pop; var o = app.Host.Obs;
            Speed(app, 1f);
            int d = -1, m = -1;
            for (int f = 0; f < 30 * 120 && d < 0; f++)
            {
                app.Frame(1f / 30f);
                for (int s = 0; s < p.Cap; s++)
                    if (p.Active[s] != 0 && p.BudStart[s] >= 0f && p.BudStart[s] != float.MaxValue && o.ParentUid[s] >= 0)
                    {
                        for (int k = 0; k < p.Cap; k++) if (p.Active[k] != 0 && p.SlotUid[k] == o.ParentUid[s]) { m = k; break; }
                        if (m >= 0) { d = s; break; }
                    }
            }
            Assert.GreaterOrEqual(d, 0, "a birth with a visible mother within 120 s at x1");
            long du = p.SlotUid[d];
            Assert.AreEqual(ActKind.Divide, p.Act[m], "the mother divides (her real uid is the daughter's ParentUid)");
            Assert.GreaterOrEqual(p.ActProgress(m), 0f);
            StringAssert.StartsWith("simulated: birth", p.AnimLabel(d));
            // the bud ends, then the settle walk; afterwards she stands at her own place
            for (int f = 0; f < 30 * 20 && (p.BudStart[d] >= 0f || p.Travelling(d) || app.Pop.Queue.Has(d, AnimKind.Movement)); f++) app.Frame(1f / 30f);
            Assert.AreEqual(du, p.SlotUid[d], "same daughter (uid kept through the birth)");
            Assert.Less(p.BudStart[d], 0f);
            Assert.IsFalse(p.Travelling(d));
            Assert.GreaterOrEqual(p.Grow[d], 0.45f);
            Assert.IsTrue(AtOwnHome(p, app.Routes, d), "daughter at her own home place");
        }

        [Test]
        public void EveryKernelDeathCause_HasItsOwnSequence()
        {
            var seen = new HashSet<string>();
            for (int c = 1; c < CauseInfo.Count; c++)
            {
                Assert.Greater(CreaturePopulation.CorpseBase(c), 1f, CauseInfo.Names[c]);
                var a = new CreatureLook(); var b = new CreatureLook();
                CreatureRenderer.DeathLook(c, false, 0.1f, 0f, ref a, out float sinkA, out float rollA);
                CreatureRenderer.DeathLook(c, false, 0.6f, 0f, ref b, out float sinkB, out float rollB);
                Assert.AreEqual((float)ActKind.Death, a.P1.x);
                Assert.AreEqual(c, (int)b.P3.z, "cause reaches the shader");
                Assert.Greater(b.P1.y, a.P1.y - 1e-6f, "collapse advances");
                Assert.AreEqual(Vector4.zero, b.Glow, "lifeless: no glow, eyes dark");
                seen.Add(c + ":" + a.P1.y.ToString("0.00") + ":" + rollB.ToString("0"));
            }
            Assert.AreEqual(CauseInfo.Count - 1, seen.Count);
        }

        [Test]
        public void Remains_AreNeverLivingNorSelectable_AndTheShownSetEqualsTheKernels()
        {
            var p = app.Pop; var w = app.Host.W;
            foreach (var tps in new[] { 1f, 60f })
            {
                Speed(app, tps);
                for (int f = 0; f < 240; f++)
                {
                    app.Frame(1f / 30f);
                    Assert.AreEqual(w.Live, p.ActiveCount, "shown living set = kernel's");
                    Assert.AreEqual(w.Live, app.Renderer.InstancesDrawn, "one living instance per kernel cell");
                }
            }
            int corpses = 0;
            for (int i = 0; i < p.Corpses.Length; i++)
            {
                var c = p.Corpses[i];
                if (!c.Used) continue;
                corpses++;
                for (int s = 0; s < p.Cap; s++) Assert.IsFalse(p.Active[s] != 0 && p.SlotUid[s] == c.Uid, "a corpse is not alive");
                var ray = new Ray(c.Pos + new Vector3(0f, 6f, -6f), (c.Pos + Vector3.up * 0.3f - (c.Pos + new Vector3(0f, 6f, -6f))).normalized);
                int pick = app.Renderer.Pick(ray, p);
                Assert.IsTrue(pick < 0 || p.SlotUid[pick] != c.Uid, "remains are not selectable");
            }
            Assert.Greater(corpses, 0, "some remains were on show");
        }

        [Test]
        public void ActivityTable_CoversEveryRuleOfTheAdultTypes()
        {
            var reg = app.Host.W.Reg;
            var missing = new StringBuilder();
            int n = 0;
            for (int t = 1; t <= 19; t++)
            {
                var td = reg.TypeById[t]; if (td == null) continue;
                foreach (var rr in td.Rules)
                {
                    n++;
                    if (!ActivityTable.TryGet(reg, rr.RuleId, out var row) || row.P == Prim.None) missing.Append(td.Name + " R" + rr.RuleId + "; ");
                }
            }
            TestContext.WriteLine("rules of adult types checked: " + n + "; unmapped: " + (missing.Length == 0 ? "none" : missing.ToString()));
            Assert.AreEqual("", missing.ToString(), "unmapped rules");
            Assert.Greater(n, 100);
        }

        [Test]
        public void Particles_OnlyForWhatTheFiredRuleReallyMoves_AndWithinCapsAtMaxSpeed()
        {
            var p = app.Pop; var reg = app.Host.W.Reg;
            var bad = new StringBuilder(); int logs = 0, o2 = 0;
            p.Fx.Log = (s, rule, what) =>
            {
                logs++;
                if (rule == ActivityTable.ExchangeO2) { if (what != S.O2) bad.Append("exchange " + what + "; "); else o2++; return; }
                var r = reg.Rules.Get(rule);
                int want = r.Fn == Fn.Absorb || r.Fn == Fn.Transport ? S.SubstanceOfSlot(r.Slot) : r.Fn == Fn.Signal || r.Fn == Fn.Connect ? 12 + r.Channel : r.Fn == Fn.Defend ? CreaturePopulation.PathogenWhat : -99;
                if (want != what) bad.Append(r.Name + " emitted " + what + "; ");
            };
            try
            {
                Speed(app, 0.25f); for (int f = 0; f < 30 * 12; f++) app.Frame(1f / 30f);
                Speed(app, 1f); for (int f = 0; f < 30 * 6; f++) app.Frame(1f / 30f);
                Assert.Greater(logs, 50, "particles were emitted");
                Assert.Greater(o2, 0, "red cells exchanged O2");
                Assert.AreEqual("", bad.ToString());
                // max speed: bounded effects and queue
                Speed(app, -1f);
                int maxDrawn = 0;
                for (int f = 0; f < 90; f++) { app.Frame(1f / 60f); maxDrawn = Mathf.Max(maxDrawn, app.Renderer.EffectsDrawn); Assert.LessOrEqual(p.Fx.Alive(p.Time), Effects.Cap); }
                Assert.LessOrEqual(maxDrawn, app.Renderer.FxCap);
                Assert.LessOrEqual(p.Queue.HighWater, AnimQueue.KindCount * p.Cap);
                TestContext.WriteLine("particles emitted " + p.Fx.Emitted + ", overwritten " + p.Fx.Overwritten + ", most drawn " + maxDrawn + ", queue high water " + p.Queue.HighWater);
            }
            finally { p.Fx.Log = null; }
        }

        [Test]
        public void Differentiation_ConstructedEvent_MorphsKeepingIdentity()
        {
            // no Differentiation events occur in the adult presets the viewer can open (platelet activation is not configured,
            // progenitors make daughters by burst): a constructed observer event exercises the presentation
            var p = app.Pop; var w = app.Host.W;
            app.Host.Paused = true;
            int s = -1;
            for (int i = 0; i < p.Cap && s < 0; i++) if (p.Active[i] != 0 && p.SlotType[i] == Budget.TFibroblast && !p.Travelling(i)) s = i;
            Assert.GreaterOrEqual(s, 0);
            long uid = p.SlotUid[s];
            var ev = new ObsEvent { Kind = ObsKind.Differentiation, Tick = w.Tick, Slot = s, Uid = uid, OtherSlot = -1, OtherUid = -1, A = Budget.TSkin, B = p.SlotType[s], Type = p.SlotType[s], Pool = w.CPool[s] };
            p.ApplyEvents(new List<ObsEvent> { ev });
            int morphFrames = 0, live = w.Live;
            for (int f = 0; f < 90; f++)
            {
                app.UpdateVisuals(1f / 30f, 0f);
                if (app.Renderer.MorphDrawn > 0) morphFrames++;
                Assert.AreEqual(uid, p.SlotUid[s]);
                Assert.AreEqual(live, app.Renderer.InstancesDrawn, "the morph is one creature");
            }
            Assert.Greater(morphFrames, 20, "both forms drawn while cross-blending");
            Assert.AreEqual(Budget.TSkin, p.MorphFrom[s]);
        }

        [Test]
        public void FreeRider_SendsNoExportParticles_WhileReferenceNeighboursDo()
        {
            var a = ViewerApp.Create("E02-spec0", 1);
            try
            {
                a.AdvanceTicks(600);
                var p = a.Pop; var w = a.Host.W; p.FxRange = 1e9f;
                var exports = new SortedSet<int> { 230, 231, 232, 233 };
                long ref1 = 0, free = 0;
                p.Fx.Log = (s, rule, what) => { if (exports.Contains(rule)) { if (w.CLineage[s] == 2) free++; else if (w.CLineage[s] == 1) ref1++; } };
                Speed(a, 1f);
                for (int f = 0; f < 30 * 25; f++) a.Frame(1f / 30f);
                TestContext.WriteLine("export particle bursts: reference lineage " + ref1 + ", free rider lineage " + free);
                Assert.Greater(ref1, 0, "reference gut cells hand on what they absorb");
                Assert.AreEqual(0, free, "free riders (specialist 0) export nothing");
            }
            finally { a.Dispose(); }
        }
    }
}
