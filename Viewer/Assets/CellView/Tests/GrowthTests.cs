using Cell.Sim;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>Embryo growth (Growth.cs): the body starts as a speck that grows with its real cell count, organs form as
    /// their residents arrive, and nothing changes for an adult world or after birth.</summary>
    public class GrowthTests
    {
        static void Frames(ViewerApp a, int n) { for (int f = 0; f < n; f++) a.UpdateVisuals(0.25f, 0f); }

        /// <summary>The growth disc's drawn radius as a fraction of the adult body's (clamped to the outline).</summary>
        static float DrawnRadius(ViewerApp a) => Mathf.Min(a.Layout.GrowReach, a.Layout.BodyExtent) * a.Growth.View / a.Layout.BodyExtent;

        static int OrganWithDesign(ViewerApp a)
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
                Assert.AreEqual(1f, a.Growth.View); Assert.AreEqual(1f, a.Growth.Boost); Assert.IsFalse(a.Growth.Active);
                Assert.IsFalse(a.Layout.Growing);
                Assert.AreEqual(float.MaxValue, a.Layout.GrowReach, "no growth disc"); Assert.AreEqual(0f, a.Growth.ShaderGrow.w);
                foreach (var f in a.Layout.Formed) Assert.AreEqual(1f, f);
                Assert.AreEqual(1f, a.Renderer.Boost); Assert.AreEqual(1f, a.Pop.Boost);
            }
        }

        [Test]
        public void Conception_IsASpeck_WithBigCells_AndUnformedOrgansAreFlatAndFaceless()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                var w = a.Host.W;
                Assert.Less(w.Live, 20, "conception: a handful of cells");
                Assert.IsTrue(a.Growth.Active, "the world is drawn scaled");
                Assert.LessOrEqual(a.Growth.Size, 0.1f);
                Assert.AreEqual(0.4f + 0.6f * a.Growth.Size, DrawnRadius(a), 0.02f, "the camera starts close: the speck is drawn at 0.4 of the adult body's radius (reach " + a.Layout.GrowReach + ", extent " + a.Layout.BodyExtent + ", view " + a.Growth.View + ")");
                Assert.Greater(a.Growth.View, 1f, "zoomed in on the speck");
                Assert.GreaterOrEqual(a.Growth.Boost, 10f, "creatures drawn 1 / size larger");
                Assert.AreEqual(a.Growth.Boost, a.Renderer.Boost);
                int r = OrganWithDesign(a);
                Assert.GreaterOrEqual(r, 0, "an organ with no residents yet");
                Assert.AreEqual(0f, a.Layout.Formed[r], "no residents: not formed");
                Assert.IsTrue(a.Layout.Growing);
                Assert.Greater(a.Layout.VesselUnformed, 0.5f, "no blood yet: the trunk vessels have not formed");
                for (int t = 0; t < a.Layout.Regions.Length; t++)
                    if (a.Layout.Regions[t].IsTrunk) Assert.Less(a.Layout.Formed[t], 0.5f, "the vessel trunks' own regions wait for the blood too");
                Assert.Less(a.Layout.GrowReach, a.Layout.BodyExtent * 0.6f, "the body so far is a small disc, not the adult outline");
                Assert.AreEqual(1f, a.Growth.ShaderGrow.w);
                for (int i = 0; i < a.Pop.Cap; i++)
                    if (a.Pop.Active[i] != 0) Assert.Less((new Vector2(a.Pop.Pos[i].x, a.Pop.Pos[i].z) - a.Layout.GrowCenter).magnitude, a.Layout.GrowReach * 0.78f, "every cell lies inside the disc");
                var c = a.Layout.Regions[r].Center;
                Assert.AreEqual(a.Layout.PlainAt(c.x, c.y), a.Layout.HeightAt(c.x, c.y), 0.01f, "an unformed organ is flat plain tissue");
                int loop = -1;
                for (int k = 0; k < a.Layout.CapGroove.Length && loop < 0; k++) if (a.Layout.CapRegion[k] == r && a.Layout.CapGroove[k] > 0.9f) loop = k;
                if (loop >= 0) Assert.Greater(a.Layout.FlatAt(loop), 0.85f, "its capillary loop has not formed either");
                for (int f = 0; f < a.Living.FaceCount; f++) Assert.AreNotEqual(r, a.Living.FaceRegion[f], "an unformed organ has no face");
                // the drawn world maps the pivot to the body centre and scales distances by View
                var m = a.Growth.WorldScale();
                var pv = new Vector3(a.Growth.Pivot.x, 0f, a.Growth.Pivot.y);
                var bc = new Vector3(a.Layout.BodyCenter.x, 0f, a.Layout.BodyCenter.y);
                Assert.Less((m.MultiplyPoint3x4(pv) - bc).magnitude, 1e-3f);
                Assert.AreEqual(10f * a.Growth.View, (m.MultiplyPoint3x4(pv + Vector3.right * 10f) - bc).magnitude, 1e-3f);
            }
        }

        [Test]
        public void TheBodyGrowsWithItsCells_AndOrgansFormWithoutGoingBack()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                float size = a.Growth.Size, reach = a.Layout.GrowReach;
                var formed = (float[])a.Layout.Formed.Clone();
                for (int step = 0; step < 6; step++)
                {
                    a.AdvanceTicks(720);
                    Frames(a, 40);
                    Assert.GreaterOrEqual(a.Growth.Size, size - 1e-6f, "the body never shrinks in the womb");
                    for (int r = 0; r < formed.Length; r++) Assert.GreaterOrEqual(a.Layout.Formed[r], formed[r] - 1e-6f, "organs do not un-form");
                    Assert.GreaterOrEqual(a.Layout.GrowReach, reach - 1e-3f, "the body so far only widens");
                    size = a.Growth.Size; reach = a.Layout.GrowReach; formed = (float[])a.Layout.Formed.Clone();
                }
                Assert.Greater(a.Host.W.Live, 200);
                Assert.Greater(size, 0.3f, "three days in, hundreds of cells: the body has grown");
                if (a.Layout.GrowReach < float.MaxValue) Assert.AreEqual(0.4f + 0.6f * size, DrawnRadius(a), 0.05f, "the camera widens with the body");
                else Assert.AreEqual(1f, a.Growth.View, 0.05f);
                int some = 0; foreach (var f in formed) if (f > 0.5f) some++;
                Assert.Greater(some, 3, "several organs have formed");
            }
        }

        [Test]
        public void AfterBirth_EverythingIsFullSize()
        {
            using (var a = ViewerApp.Create("L1-life", 1))
            {
                a.AdvanceTicks(1440);
                Frames(a, 2);
                Assert.IsTrue(a.Growth.Active);
                a.Host.W.Birth();                       // test fixture: cut the cord early
                Frames(a, 200);
                Assert.IsFalse(a.Growth.Active); Assert.AreEqual(1f, a.Growth.Boost);
                Assert.IsFalse(a.Layout.Growing); Assert.AreEqual(0f, a.Layout.VesselUnformed);
                Assert.AreEqual(float.MaxValue, a.Layout.GrowReach, "after birth the whole body is there");
                foreach (var f in a.Layout.Formed) Assert.AreEqual(1f, f);
            }
        }
    }
}
