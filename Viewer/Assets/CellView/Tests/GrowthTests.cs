using System.Collections.Generic;
using Cell.Sim;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>U2 world growth (Growth.cs, Territory.cs): the world exists only where its inhabitants are and have been, organs
    /// grow through stages driven by their real residents, newborns appear at their mothers or on inhabited ground, and nothing
    /// changes for an adult world or after birth.</summary>
    public class GrowthTests
    {
        static void Frames(ViewerApp a, int n, float dt = 0.25f) { for (int f = 0; f < n; f++) a.UpdateVisuals(dt, 0f); }

        /// <summary>Played frames: the host steps at a fixed speed, births and journeys are shown (as in the game).</summary>
        static void Play(ViewerApp a, int frames, float tps, float dt, System.Action each = null)
        {
            a.Host.Paused = false; a.Host.TpsOverride = tps;
            for (int f = 0; f < frames; f++) { a.Frame(dt); each?.Invoke(); }
            a.Host.Paused = true;
        }

        static int OrganWithDesignAndNoResidents(ViewerApp a)
        {
            for (int r = 0; r < a.Layout.Regions.Length; r++)
                if (!a.Layout.Regions[r].IsTrunk && !a.Layout.Regions[r].IsRim && a.Chron.DesignTotal[r] > 0 && a.Living.Organs.Last[r].Cells == 0) return r;
            return -1;
        }

        [Test]
        public void AdultWorld_IsDrawnAsBefore()
        {
            using (var a = ViewerApp.Create("M0-reference", 1))
            {
                Frames(a, 3);
                Assert.IsFalse(a.Growth.Terr.On, "no territory: everything is shown");
                Assert.IsFalse(a.Growth.Gestating); Assert.IsFalse(a.Layout.Growing);
                for (int r = 0; r < a.Layout.Regions.Length; r++)
                {
                    Assert.AreEqual(1f, a.Layout.Formed[r]); Assert.AreEqual(EmbryoGrowth.Mature, a.Layout.Stage[r]);
                    Assert.AreEqual(0f, a.Layout.Build[r]); Assert.AreEqual(0f, a.Layout.Immature[r]);
                }
                for (int k = 0; k < a.Layout.Height.Length; k += 97) { Assert.AreEqual(0f, a.Layout.HiddenAt(k)); Assert.AreEqual(0f, a.Layout.ChannelFlatAt(k)); }
                Assert.IsNull(a.Pop.Revealed); Assert.IsNull(a.Pop.Constructing);
                Assert.AreEqual(1f, a.Renderer.Boost); Assert.AreEqual(1f, a.Pop.Boost);
                Assert.AreEqual(0, a.Pop.LabourCosmetic);
            }
        }

        [Test]
        public void Conception_IsASmallInhabitedPatch_WithNoAdultShapes()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                var L = a.Layout; var w = a.Host.W;
                Assert.Less(w.Live, 20, "conception: a handful of cells");
                Assert.IsTrue(a.Growth.Terr.On); Assert.IsTrue(a.Growth.Gestating); Assert.IsTrue(L.Growing);
                Assert.Less(a.Growth.Terr.ShownShare(), 0.03f, "a small patch of the body, not the adult outline");
                var b = a.Growth.Terr.ShownBounds;
                Assert.Greater(b.width, 0f, "the founders' ground is there");
                Assert.Less(Mathf.Max(b.width, b.height), L.BodyExtent * 0.5f);
                // every creature stands on ground that exists
                for (int i = 0; i < a.Pop.Cap; i++)
                    if (a.Pop.Active[i] != 0) Assert.Less(L.HiddenAt(a.Pop.Pos[i].x, a.Pop.Pos[i].z), 0.5f, "a creature on hidden ground");
                // an organ with no residents: nothing of it (stage 0, flat, no face, its centre in darkness, sunk)
                int r = OrganWithDesignAndNoResidents(a);
                Assert.GreaterOrEqual(r, 0);
                Assert.AreEqual(0f, L.Stage[r]); Assert.AreEqual(0f, L.Formed[r]);
                for (int f = 0; f < a.Living.FaceCount; f++) Assert.AreNotEqual(r, a.Living.FaceRegion[f], "an organ with no residents has no face");
                var c = L.Regions[r].Center;
                Assert.Greater(L.HiddenAt(c.x, c.y), 0.95f, "its ground is not there yet");
                Assert.Less(L.HeightAt(c.x, c.y), L.PlainAt(c.x, c.y) - Territory.SinkDepth * 0.9f, "hidden ground sinks into the darkness");
                // no channel yet where no blood or lining cell has been
                int groove = -1;
                for (int k = 0; k < L.TrunkGroove.Length && groove < 0; k++) if (L.TrunkGroove[k] > 0.9f && L.HiddenAt(k) > 0.99f) groove = k;
                Assert.GreaterOrEqual(groove, 0);
                Assert.AreEqual(1f, L.ChannelFlatAt(groove), 1e-3f, "an unlaid trunk channel is filled in");
                // the overview frames the patch, not the adult body
                Assert.IsTrue(a.View.Area.HasValue);
                Assert.Less(a.View.Distance, 80f, "the camera starts close to the patch");
            }
        }

        [Test]
        public void Territory_NeverShrinks_AndOrgansAreNothingBeforeTheirFounders_ThenGrowThroughStages()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                var L = a.Layout; var T = a.Growth.Terr;
                var ground = (float[])T.Ground.Clone(); var vessel = (float[])T.Vessel.Clone();
                var stage = (float[])L.Stage.Clone();
                float share = T.ShownShare();
                var founded = new bool[L.Regions.Length];
                void Check(string when)
                {
                    for (int k = 0; k < ground.Length; k++)
                    {
                        if (T.Ground[k] < ground[k] - 1e-6f) Assert.Fail("ground shrank at cell " + k + " " + when);
                        if (T.Vessel[k] < vessel[k] - 1e-6f) Assert.Fail("vessel shrank at cell " + k + " " + when);
                    }
                    for (int r = 0; r < L.Regions.Length; r++)
                    {
                        Assert.GreaterOrEqual(L.Stage[r], stage[r] - 1e-6f, L.Regions[r].Name + " stage fell " + when);
                        if (a.Living.Organs.Last[r].Tissue > 0) founded[r] = true;   // (germ layers empty again later: what grew stays in the womb)
                        if (!L.Regions[r].IsTrunk && !founded[r])
                        {
                            Assert.AreEqual(0f, L.Stage[r], L.Regions[r].Name + " has no founder yet " + when);
                            Assert.AreEqual(0f, L.Formed[r]);
                            for (int f = 0; f < a.Living.FaceCount; f++) Assert.AreNotEqual(r, a.Living.FaceRegion[f]);
                        }
                    }
                    ground = (float[])T.Ground.Clone(); vessel = (float[])T.Vessel.Clone(); stage = (float[])L.Stage.Clone();
                }
                Play(a, 60, 60f, 0.1f, () => Check("while playing"));
                for (int step = 0; step < 8; step++)
                {
                    a.AdvanceTicks(540);
                    Frames(a, 20);
                    Check("at tick " + a.Host.Tick);
                    Play(a, 20, 240f, 0.1f, () => Check("while playing at tick " + a.Host.Tick));
                }
                Assert.Greater(a.Host.W.Live, 200);
                Assert.Greater(T.ShownShare(), share * 3f, "three days in the inhabited ground has spread");
                Assert.Less(T.ShownShare(), 0.9f, "but the adult body is not all there");
                int growing = 0;
                for (int r = 0; r < L.Regions.Length; r++) if (!L.Regions[r].IsTrunk && L.Stage[r] >= 1f) growing++;
                Assert.Greater(growing, 5, "organs with founders are growing");
                Assert.Greater(a.Pop.LabourCosmetic + a.Pop.LabourReal, 0, "their residents are shown building them");
            }
        }

        [Test]
        public void OrganStage_IsMonotonicInTheWomb_AndAPureFunctionOfKernelStateAndElapsedAnimation()
        {
            // the kernel part: a pure function of residents, design count and age
            Assert.AreEqual(0f, EmbryoGrowth.StageTarget(0, 40, 99999, false));
            Assert.AreEqual(1f, EmbryoGrowth.StageTarget(1, 40, 0, false), "founders arriving");
            Assert.AreEqual(EmbryoGrowth.StageTarget(17, 40, 5000, false), EmbryoGrowth.StageTarget(17, 40, 5000, false));
            float prev = 0f;
            for (int age = 0; age <= 20 * 1440; age += 720)
                for (int n = 1; n <= 40; n += 13)
                {
                    float s = EmbryoGrowth.StageTarget(n, 40, age, false);
                    Assert.GreaterOrEqual(s, 1f); Assert.LessOrEqual(s, 5f);
                    Assert.GreaterOrEqual(EmbryoGrowth.StageTarget(n + 1, 40, age, false), s, "more residents: no lower");
                    Assert.GreaterOrEqual(EmbryoGrowth.StageTarget(n, 40, age + 60, false), s, "older: no lower");
                }
            Assert.AreEqual(5f, EmbryoGrowth.StageTarget(40, 40, 30 * 1440, false));
            // the animation part: shown stage moves towards the target at a bounded rate, never down in the womb
            Assert.AreEqual(2f, EmbryoGrowth.NextStage(2f, 1f, 1f, true, 0.35f), "the womb never takes a stage back");
            Assert.AreEqual(2.35f, EmbryoGrowth.NextStage(2f, 4f, 1f, true, 0.35f), 1e-5f);
            Assert.AreEqual(EmbryoGrowth.NextStage(EmbryoGrowth.NextStage(2f, 4f, 0.5f, true, 0.35f), 4f, 0.5f, true, 0.35f), EmbryoGrowth.NextStage(2f, 4f, 1f, true, 0.35f), 1e-5f, "only elapsed time counts");
            Assert.AreEqual(5f, EmbryoGrowth.NextStage(4f, 0f, 10f, false, 1.2f), "outside the womb everything matures");
            // the same kernel state and the same elapsed animation give the same stages
            using (var a = ViewerApp.Create("L1-life", 1))
            using (var b = ViewerApp.Create("L1-life", 1))
            {
                a.AdvanceTicks(2 * 1440); b.AdvanceTicks(2 * 1440);
                Frames(a, 40, 0.1f); Frames(b, 20, 0.2f);
                for (int r = 0; r < a.Layout.Stage.Length; r++)
                {
                    Assert.AreEqual(a.Growth.Target[r], b.Growth.Target[r], 1e-6f, a.Layout.Regions[r].Name + " target");
                    Assert.AreEqual(a.Layout.Stage[r], b.Layout.Stage[r], 1e-4f, a.Layout.Regions[r].Name + " shown stage");
                }
                prev = a.Layout.Stage[a.Host.W.LocalOfCompSafe(Budget.CGut)];
                Assert.Greater(prev, 1f, "two days in, the gut is growing");
            }
        }

        [Test]
        public void Newborns_AppearAtTheirMother_OrOnInhabitedGround_AndNobodyStandsInTheDark()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                var p = a.Pop; var L = a.Layout;
                var seen = new HashSet<long>();
                int fromMother = 0, fromGround = 0, checkedStanding = 0;
                void Each()
                {
                    for (int s = 0; s < p.Cap; s++)
                    {
                        if (p.Active[s] == 0) continue;
                        if (seen.Add(p.SlotUid[s]) && p.FirstFrom[s] != CreaturePopulation.FromHome)
                        {
                            if (p.FirstFrom[s] == CreaturePopulation.FromMother) fromMother++;
                            else { fromGround++; Assert.AreEqual(1, p.FirstRevealed[s], "a newborn rose out of ground that was not there yet at " + p.FirstPos[s]); }
                        }
                        // shown and not on a journey or budding: on revealed ground, which is drawn
                        if (p.LegCount[s] == 0 && p.BudStart[s] < 0f)
                        {
                            Assert.Less(L.HiddenAt(p.Pos[s].x, p.Pos[s].z), 0.5f, "slot " + s + " stands in the darkness at " + p.Pos[s]);
                            checkedStanding++;
                        }
                    }
                }
                Play(a, 150, 60f, 0.1f, Each);
                a.AdvanceTicks(1000);
                Frames(a, 4);
                Play(a, 150, 240f, 0.1f, Each);
                Assert.Greater(fromMother, 10, "daughters bud from their mothers");
                Assert.AreEqual(0, p.EmergedUnrevealed, "no newborn came up on ground that was not there");
                Assert.Greater(checkedStanding, 1000);
                TestContext.WriteLine("from mother " + fromMother + ", from the ground " + fromGround + ", journeys " + p.Treks + ", dissolves " + p.RelocCounts[(int)RelocKind.Dissolve]);
            }
        }

        [Test]
        public void AfterBirth_EverythingIsMature_AndTheWholeWorldIsThere()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                a.AdvanceTicks(1440);
                Frames(a, 2);
                Assert.IsTrue(a.Growth.Terr.On);
                a.Host.W.Birth();                       // test fixture: cut the cord early
                Frames(a, 200);
                Assert.IsFalse(a.Growth.Terr.On, "the territory is off");
                Assert.IsFalse(a.Layout.Growing);
                for (int r = 0; r < a.Layout.Regions.Length; r++)
                {
                    Assert.AreEqual(1f, a.Layout.Formed[r]); Assert.AreEqual(EmbryoGrowth.Mature, a.Layout.Stage[r], a.Layout.Regions[r].Name);
                    Assert.AreEqual(0f, a.Layout.Immature[r]); Assert.AreEqual(0f, a.Layout.Build[r]);
                }
                for (int k = 0; k < a.Layout.Height.Length; k += 97) Assert.AreEqual(0f, a.Layout.HiddenAt(k));
                Assert.IsFalse(a.View.Area.HasValue, "the overview frames the whole body again");
            }
        }
    }
}
