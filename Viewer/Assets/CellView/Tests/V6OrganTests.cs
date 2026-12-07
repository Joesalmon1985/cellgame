using Cell.Sim;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>V6 phase 3: organ personalities (activity = pure function of named kernel values, eased changes) and the
    /// performance detail levels (far creatures skip face and particle work; culling keeps the living set whole).</summary>
    public class V6OrganTests
    {
        static OrganLife.Inputs In(int cells = 0, int a = 0, int b = 0, int c = 0, long amt = 0, long refAmt = 0, int born = 0)
            => new OrganLife.Inputs { Cells = cells, FiredA = a, FiredB = b, FiredC = c, Amount = amt, AmountRef = refAmt, Born = born };

        [Test]
        public void OrganActivity_IsAPureFunctionOfTheStatedKernelValues()
        {
            // heart: PumpWorkPrev against the reference; falter = share of heart muscle below half its design ATP
            Assert.AreEqual(new Vector3(0.5f, 0.25f, 0f), OrganLife.Of(OrganKind.Heart, In(cells: 8, a: 2, amt: 10, refAmt: 20)));
            Assert.AreEqual(0f, OrganLife.Of(OrganKind.Heart, In(cells: 8, amt: 0, refAmt: 20)).x, "no pump work: no beat");
            // lungs: BreathWorkPrev against the reference, capped at 1.5
            Assert.AreEqual(1.5f, OrganLife.Of(OrganKind.Lung, In(amt: 90, refAmt: 30)).x);
            // gut: lumen food against the reference, exporters (Transport) share x 4
            var g = OrganLife.Of(OrganKind.Gut, In(cells: 20, a: 2, amt: 300, refAmt: 600));
            Assert.AreEqual(0.5f, g.x); Assert.AreEqual(0.4f, g.y, 1e-6f);
            // brain: share of neurons firing Connect/Signal x 3
            Assert.AreEqual(0.6f, OrganLife.Of(OrganKind.Brain, In(cells: 10, a: 2)).x, 1e-6f);
            // liver: glycogen store / release / urea shares x 3
            Assert.Less((new Vector3(0.3f, 0.6f, 0.9f) - OrganLife.Of(OrganKind.Liver, In(cells: 10, a: 1, b: 2, c: 3))).magnitude, 1e-5f);
            // kidneys: transport share x 2
            Assert.AreEqual(1f, OrganLife.Of(OrganKind.Kidney, In(cells: 4, a: 2)).x);
            // fat: total StoredFat against the design total
            Assert.AreEqual(0.25f, OrganLife.Of(OrganKind.Fat, In(amt: 250, refAmt: 1000)).x);
            // marrow: births this tick / 4
            Assert.AreEqual(0.5f, OrganLife.Of(OrganKind.Marrow, In(born: 2)).x);
            // skin: Damage signal against the breach level
            Assert.AreEqual(0.5f, OrganLife.Of(OrganKind.Skin, In(amt: Budget.BreachDamageLevel / 2, refAmt: Budget.BreachDamageLevel)).x);
            // nothing for an unknown region; same inputs, same output
            Assert.AreEqual(Vector3.zero, OrganLife.Of(OrganKind.None, In(cells: 5, a: 5, amt: 5, refAmt: 5)));
            var i1 = In(cells: 7, a: 3, amt: 11, refAmt: 13);
            foreach (OrganKind k in System.Enum.GetValues(typeof(OrganKind)))
                Assert.AreEqual(OrganLife.Of(k, i1), OrganLife.Of(k, i1), "pure: " + k);
            Assert.AreEqual(OrganKind.Heart, OrganLife.KindOf("Heart")); Assert.AreEqual(OrganKind.None, OrganLife.KindOf("Trunk"));
        }

        [Test]
        public void OrganTransitions_AreEased_BoundedChangePerSecond()
        {
            float v = 0f, dt = 1f / 30f;
            for (int f = 0; f < 30; f++)
            {
                float nv = OrganLife.Ease(v, 1.5f, dt, OrganLife.RiseRate);
                Assert.LessOrEqual(nv - v, OrganLife.RiseRate * dt + 1e-6f);
                v = nv;
            }
            Assert.AreEqual(1.5f, v, 1e-4f, "reaches the target");
            float d = OrganLife.Ease(1f, 0f, dt, OrganLife.FallRate);
            Assert.AreEqual(1f - OrganLife.FallRate * dt, d, 1e-6f);

            // in a running body: every organ's shown value moves at most the bounded amount per frame
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                app.AdvanceTicks(200);
                var org = app.Living.Organs;
                int kinds = 0; for (int r = 0; r < org.Kind.Length; r++) if (org.Kind[r] != OrganKind.None) kinds++;
                Assert.GreaterOrEqual(kinds, 11, "organs recognised by name");
                var prev = (Vector3[])org.Shown.Clone();
                int idx = System.Array.IndexOf(SimHost.Speeds, 15f); app.Host.SpeedIndex = idx; app.Host.Paused = false;
                for (int f = 0; f < 90; f++)
                {
                    app.Frame(dt);
                    for (int r = 0; r < org.Kind.Length; r++)
                    {
                        var dv = org.Shown[r] - prev[r];
                        float lim = OrganLife.RiseRate * dt + 1e-4f;
                        Assert.LessOrEqual(Mathf.Abs(dv.x), lim); Assert.LessOrEqual(Mathf.Abs(dv.y), lim); Assert.LessOrEqual(Mathf.Abs(dv.z), lim);
                    }
                    prev = (Vector3[])org.Shown.Clone();
                }
                int heart = System.Array.IndexOf(org.Kind, OrganKind.Heart);
                Assert.Greater(org.Shown[heart].x, 0f, "the heart beats with real pump work");
                Assert.AreEqual(app.Host.W.PumpWorkPrev, org.Last[heart].Amount, "heart input is World.PumpWorkPrev");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void FarDetail_SkipsFaceAndParticleWork_AndCullingKeepsTheLivingSetWhole()
        {
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                app.AdvanceTicks(1440);
                var p = app.Pop; var r = app.Renderer;
                // the camera far out (600 units): every creature is far detail
                app.View.LookAt(new Vector3(0f, 0f, 30f), 600f, 0f, 60f);
                app.Host.SpeedIndex = System.Array.IndexOf(SimHost.Speeds, 4f); app.Host.Paused = false;
                app.Frame(1f / 30f);
                long e0 = p.Fx.Emitted;
                for (int f = 0; f < 90; f++) app.Frame(1f / 30f);
                Assert.Greater(app.Host.W.Tick, 1440, "the body ran");
                Assert.AreEqual(app.Host.W.Live, r.InstancesDrawn);
                Assert.AreEqual(r.InstancesDrawn - r.Culled, r.FaceSkipped, "every far creature skips its face");
                Assert.Greater(r.FaceSkipped, 0);
                Assert.AreEqual(e0, p.Fx.Emitted, "no particle work for far creatures");
                Assert.LessOrEqual(p.FxRange, r.LodDistance, "particles only within the near detail range");
                // culling: looking away from most of the body, the living count is still the kernel's, and some are culled
                var cam = app.View; cam.LookAt(new Vector3(0f, 0f, 112f), 20f, 0f, 30f);
                r.Fill(p, cam.Eye, cam.Forward, cam.FieldOfView);
                Assert.AreEqual(app.Host.W.Live, r.InstancesDrawn, "culled creatures still count as living");
                Assert.Greater(r.Culled, app.Host.W.Live / 2, "most of the body is off screen at a close view of the brain");
            }
            finally { app.Dispose(); }
        }
    }
}
