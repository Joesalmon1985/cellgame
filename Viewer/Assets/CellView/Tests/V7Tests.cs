using Cell.Sim;
using Cell.Sim.Game;
using CellView.EditorTools;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>V7 game polish: need symbols chosen from state, ageing monotonic in wear, the divine FX pool bounded, the
    /// placenta personality reading kernel values, the resource vocabulary.</summary>
    public class V7Tests
    {
        static NeedInputs Fine() => new NeedInputs { Atp = 1f, O2 = 1f, Body = 1f, Food = 1f, Damage = 0f, Juvenile = false };

        [Test]
        public void NeedSymbol_ChosenFromState()
        {
            var i = Fine();
            Assert.AreEqual(NeedSym.None, NeedSymbols.Pick(i, out _), "a content creature has nothing pressing");
            i = Fine(); i.Atp = 0.1f;
            Assert.AreEqual(NeedSym.Energy, NeedSymbols.Pick(i, out float sev)); Assert.Greater(sev, 0.7f);
            i = Fine(); i.O2 = 0.2f; Assert.AreEqual(NeedSym.Oxygen, NeedSymbols.Pick(i, out _));
            i = Fine(); i.Body = 0.6f; Assert.AreEqual(NeedSym.Hunger, NeedSymbols.Pick(i, out _), "body below design");
            i = Fine(); i.Food = 0.1f; Assert.AreEqual(NeedSym.Hunger, NeedSymbols.Pick(i, out _), "nutrient slots low");
            i = Fine(); i.Damage = 0.3f; Assert.AreEqual(NeedSym.Damage, NeedSymbols.Pick(i, out _));
            i = Fine(); i.Food = 2f; Assert.AreEqual(NeedSym.Plenty, NeedSymbols.Pick(i, out _), "rich inventory");
            i = Fine(); i.Juvenile = true; i.Body = 0.4f; Assert.AreEqual(NeedSym.Growth, NeedSymbols.Pick(i, out _), "a growing juvenile is not hungry for being small");
            // priority: the strongest need wins, growth outranks plenty, and a type without the level is never flagged
            i = Fine(); i.Atp = 0.4f; i.Damage = 0.4f; Assert.AreEqual(NeedSym.Damage, NeedSymbols.Pick(i, out _));
            i = Fine(); i.Juvenile = true; i.Food = 2f; Assert.AreEqual(NeedSym.Growth, NeedSymbols.Pick(i, out _));
            i = Fine(); i.Atp = -1f; i.O2 = -1f; i.Food = -1f; Assert.AreEqual(NeedSym.None, NeedSymbols.Pick(i, out _));
            // severity grows as the need worsens
            i = Fine(); i.Atp = 0.3f; NeedSymbols.Pick(i, out float s1); i.Atp = 0.05f; NeedSymbols.Pick(i, out float s2); Assert.Greater(s2, s1);
        }

        [Test]
        public void NeedSymbol_ReadsRealKernelState_AndIsBounded()
        {
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                app.AdvanceTicks(240);
                var w = app.Host.W; var r = app.Renderer;
                int shown = 0;
                for (int s = 0; s < w.High; s++)
                {
                    if (w.CAlive[s] == 0) continue;
                    int t = w.CType[s]; var td = w.Reg.TypeById[t];
                    var inp = NeedSymbols.Read(w, s, r.LevelsOf(t), td);
                    Assert.GreaterOrEqual(inp.Damage, 0f);
                    var sym = NeedSymbols.Pick(inp, out float sev);
                    if (sym != NeedSym.None) { shown++; Assert.GreaterOrEqual(sev, 0.3f); Assert.LessOrEqual(sev, 1f); }
                }
                TestContext.WriteLine("creatures with a need symbol: " + shown + " of " + w.Live);
                // close up on the crowd: the ordinary bubbles are capped
                var p = app.Pop;
                int s0 = 0; while (p.Active[s0] == 0) s0++;
                app.View.LookAt(p.Pos[s0], 8f, 0f, 45f);
                r.Fill(p, app.View.Eye, app.View.Forward, app.View.FieldOfView);
                Assert.LessOrEqual(r.NeedSymbolsShown, NeedSymbols.MaxShown + 2);
                Assert.LessOrEqual(r.EffectsDrawn, r.FxCap);
                // the selected creature always shows its symbol if it has one
                var sel = app.Renderer; sel.SelectedSlot = s0;
                app.View.LookAt(p.Pos[s0], 300f, 0f, 60f);
                r.Fill(p, app.View.Eye, app.View.Forward, app.View.FieldOfView);
                var inp0 = NeedSymbols.Read(w, s0, r.LevelsOf(p.SlotType[s0]), w.Reg.TypeById[p.SlotType[s0]]);
                bool has = NeedSymbols.Pick(inp0, out _) != NeedSym.None;
                Assert.AreEqual(has ? 1 : 0, r.NeedSymbolsShown, "far away, only the selected creature shows its symbol");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void Ageing_IsMonotonicInWear()
        {
            float pp = -1, ps = -1, pg = 2, pgait = 2;
            for (int wear = 0; wear <= Budget.DamageMax; wear += 5)
            {
                float pal = AgeLook.Pallor(wear), stoop = AgeLook.Stoop(wear), glow = AgeLook.Glow(wear), gait = AgeLook.Gait(wear);
                Assert.GreaterOrEqual(pal, pp); Assert.GreaterOrEqual(stoop, ps); Assert.LessOrEqual(glow, pg); Assert.LessOrEqual(gait, pgait);
                pp = pal; ps = stoop; pg = glow; pgait = gait;
            }
            Assert.AreEqual(0f, AgeLook.Pallor(0)); Assert.AreEqual(1f, AgeLook.Glow(0)); Assert.AreEqual(1f, AgeLook.Gait(0));
            Assert.Less(AgeLook.Pallor(Budget.LifeSenescentWear), 0.4f, "subtle even when senescent");
            Assert.IsTrue(AgeLook.Senescent(Budget.LifeSenescentWear)); Assert.IsFalse(AgeLook.Senescent(Budget.LifeSenescentWear - 1));
            // applied to a look: skin greys, posture stoops, glow dims, in order of wear
            CreatureLook Look(int wear) { var l = new CreatureLook { P0 = new Vector4(0.5f, 0f, 0.1f, 0f), NeedP = new Vector4(0, 0, 0.1f, 0), Glow = new Vector4(1, 1, 1, 1), P1 = new Vector4(0, 0, 1f, 0) }; AgeLook.Apply(wear, ref l); return l; }
            float lp = -1, ls = -1, lg = 9, lm = 9;
            foreach (int wear in new[] { 0, 100, 300, 500, 700, 900, 1000 })
            {
                var l = Look(wear);
                Assert.GreaterOrEqual(l.P0.z, lp); Assert.GreaterOrEqual(l.NeedP.z, ls); Assert.LessOrEqual(l.Glow.x, lg); Assert.LessOrEqual(l.P1.z, lm);
                lp = l.P0.z; ls = l.NeedP.z; lg = l.Glow.x; lm = l.P1.z;
            }
            // organ faces: older residents, heavier lids and a lower mouth, never the reverse
            float lid = -1, mouth = 2;
            foreach (float mw in new[] { 0f, 100f, 300f, 600f, 900f })
            {
                var l = new CreatureLook { Face = new Vector4(0.3f, 0f, 0.2f, 0.4f), Glow = Vector4.one }; float size = 1f;
                AgeLook.Organ(mw, ref l, ref size);
                Assert.GreaterOrEqual(l.Face.z, lid); Assert.LessOrEqual(l.Face.w, mouth); lid = l.Face.z; mouth = l.Face.w;
            }
        }

        [Test]
        public void OrganFace_ReadsMeanWearOfResidents()
        {
            var app = ViewerApp.Create("L1-life", 1);
            try
            {
                app.AdvanceTicks(3 * 1440);
                var w = app.Host.W; var org = app.Living.Organs;
                app.Living.Update(app.Chron, 0.1f, true);
                var sum = new long[w.Comps.Length]; var cnt = new int[w.Comps.Length];
                for (int s = 0; s < w.High; s++) if (w.CAlive[s] != 0) { int r = w.CPool[s] / 3; sum[r] += w.WearOf(s); cnt[r]++; }
                int checkedRegions = 0;
                for (int r = 0; r < sum.Length; r++)
                {
                    if (cnt[r] == 0) continue;
                    Assert.AreEqual(sum[r] / (float)cnt[r], org.MeanWear[r], 1e-3f, "mean wear of region " + w.Comps[r].Name); checkedRegions++;
                }
                Assert.Greater(checkedRegions, 3);
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void MiracleFx_PoolIsBounded_AndEveryPowerEmits()
        {
            MiracleFx.Clear();
            foreach (Power p in System.Enum.GetValues(typeof(Power)))
            {
                long before = MiracleFx.Pool.Emitted;
                MiracleFx.Cast((int)p, new Vector3(5f, 0f, 5f), 12f);
                long n = MiracleFx.Pool.Emitted - before;
                if (p == Power.Order || p == Power.Release) Assert.AreEqual(0, n, p + " has no burst");
                else Assert.Greater(n, 10, p + " bursts");
                Assert.LessOrEqual(n, MiracleFx.MaxPerCast + 40, p + " is bounded per cast");
            }
            MiracleFx.Possessed(Vector3.zero);
            for (int k = 0; k < 400; k++) MiracleFx.Cast(k % 9, new Vector3(k, 0f, 0f), 30f);     // far more than the pool holds
            Assert.LessOrEqual(MiracleFx.Alive, Effects.Cap);
            Assert.Greater(MiracleFx.Pool.Overwritten, 0, "the ring reuses its oldest particles");
            // the renderer draws at most its cap, with divine bursts, halo and symbols all on
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                app.AdvanceTicks(120);
                app.Host.W.PossessedCell = -1;
                app.View.LookAt(Vector3.zero, 60f, 0f, 60f);
                for (int f = 0; f < 5; f++) { MiracleFx.Cast(f % 9, Vector3.zero, 20f); app.Frame(1f / 30f); Assert.LessOrEqual(app.Renderer.EffectsDrawn, app.Renderer.FxCap); }
                // after enough time the pool is empty again: nothing lingers
                for (int f = 0; f < 600; f++) app.UpdateVisuals(1f / 30f, 0f);
                Assert.AreEqual(0, MiracleFx.Alive);
            }
            finally { app.Dispose(); MiracleFx.Clear(); }
        }

        [Test]
        public void PossessionHalo_FollowsWorldPossessedCell_ReadOnly()
        {
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                app.AdvanceTicks(60);
                var w = app.Host.W; var p = app.Pop;
                int s0 = 0; while (p.Active[s0] == 0) s0++;
                app.View.LookAt(p.Pos[s0], 15f, 0f, 45f);
                app.Renderer.Fill(p, app.View.Eye, app.View.Forward, app.View.FieldOfView);
                int none = app.Renderer.EffectsDrawn;
                int before = w.PossessedCell;
                w.PossessedCell = s0;      // the test stands in for the game session (the viewer itself only reads it)
                app.Renderer.Fill(p, app.View.Eye, app.View.Forward, app.View.FieldOfView);
                Assert.AreEqual(before, -1);
                Assert.Greater(app.Renderer.EffectsDrawn, none + 15, "ring of motes and a soft disc appear");
                Assert.AreEqual(s0, w.PossessedCell, "the viewer never writes it");
                w.PossessedCell = -1;
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void Placenta_PersonalityReadsKernelValues()
        {
            Assert.AreEqual(OrganKind.Placenta, OrganLife.KindOf("EmbryoOuter"));
            foreach (var n in new[] { "EmbryoInner", "EmbryoEctoderm", "EmbryoMesoderm", "EmbryoEndoderm" }) Assert.AreEqual(OrganKind.Nursery, OrganLife.KindOf(n));
            // pure function: cord flow, exchange surface, withering
            var i = new OrganLife.Inputs { Amount = 512, AmountRef = 1024, Trophoblasts = 8, CordOpen = true };
            var v = OrganLife.Of(OrganKind.Placenta, i);
            Assert.AreEqual(0.5f, v.x, 1e-6f); Assert.AreEqual(8 * Budget.PlacentaConductance / 1024f, v.y, 1e-6f); Assert.AreEqual(0f, v.z);
            i.CordOpen = false; Assert.AreEqual(1f, OrganLife.Of(OrganKind.Placenta, i).z, "cord cut: withering");
            Assert.Greater(OrganShapes.Villi(0.55f, 0.1f), -1f);
            // the relief is branching: along a branch line it is higher than between the branches
            float on = 0f, off = 0f;
            for (int k = 0; k < 360; k++) { float a = k * Mathf.Deg2Rad; float m = OrganShapes.Villi(0.55f, a); on = Mathf.Max(on, m); off = k == 0 ? m : Mathf.Min(off, m); }
            Assert.Greater(on, 0.9f); Assert.Less(off, 0.3f);

            // in the Life world: the shown values are the kernel's own
            var app = ViewerApp.Create("L1-life", 1);
            try
            {
                app.AdvanceTicks(10 * 1440);
                var w = app.Host.W; var org = app.Living.Organs;
                app.Living.Update(app.Chron, 0.1f, true);
                int pr = -1; for (int r = 0; r < app.Layout.Regions.Length; r++) if (org.Kind[r] == OrganKind.Placenta) pr = r;
                Assert.GreaterOrEqual(pr, 0, "the Life body has a placenta region");
                var last = org.Last[pr];
                Assert.AreEqual(w.UmbilicalRateNow, last.Amount); Assert.AreEqual(Budget.UmbilicalRate1024, last.AmountRef);
                Assert.AreEqual(w.CountByType[Budget.TTrophoblast], last.Trophoblasts);
                Assert.IsTrue(last.CordOpen); Assert.Greater(last.Cells, 0);
                Assert.AreEqual(0f, org.Target[pr].z);
                TestContext.WriteLine("day 10 placenta: cord flow " + org.Target[pr].x + ", surface " + org.Target[pr].y + ", residents " + last.Cells);

                // birth (the test's own world: the kernel's Birth is what the S09 scenario fires at day 40): the cord is cut, its
                // cells leave and the placenta withers (the viewer: corpses of the ageing sequence, target z = 1, slow ease)
                w.Birth();
                app.AdvanceTicks(1);
                app.Living.Update(app.Chron, 0.1f, true);
                Assert.IsFalse(w.CordOpen);
                Assert.AreEqual(1f, org.Target[pr].z);
                int left = 0; for (int s = 0; s < w.High; s++) if (w.CAlive[s] != 0 && w.CPool[s] / 3 == pr && w.CPool[s] % 3 != 2) left++;
                Assert.AreEqual(0, left, "the placental cells were delivered");
                Assert.Greater(app.Pop.Withered, 0, "placental cells wither instead of vanishing");
                float z0 = org.Shown[pr].z;
                for (int f = 0; f < 30; f++) app.Living.Update(app.Chron, 0.1f, true);
                Assert.Greater(org.Shown[pr].z, z0); Assert.Less(org.Shown[pr].z, 0.5f, "withering is slow (WitherRate per second)");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void ResourceVocabulary_ShapeAndColourPerResource()
        {
            Color C(int s) { var c = ParticleVocab.ColorOfSubstance(s); return new Color(c.x, c.y, c.z, c.w); }
            Assert.AreEqual(ParticleVocab.Bubble, ParticleVocab.KindOfSubstance(S.O2)); Assert.Greater(C(S.O2).b, C(S.O2).r + 0.4f);
            Assert.AreEqual(ParticleVocab.Globule, ParticleVocab.KindOfSubstance(S.Glucose)); Assert.Greater(C(S.Glucose).r, 0.9f); Assert.Greater(C(S.Glucose).g, 0.7f); Assert.Less(C(S.Glucose).b, 0.3f);
            Assert.AreEqual(ParticleVocab.Beads, ParticleVocab.KindOfSubstance(S.AminoAcid));
            Assert.AreEqual(ParticleVocab.Amber, ParticleVocab.KindOfSubstance(S.FattyAcid)); Assert.Greater(C(S.FattyAcid).r, C(S.FattyAcid).g); Assert.Greater(C(S.FattyAcid).g, C(S.FattyAcid).b);
            Assert.AreEqual(ParticleVocab.Glow, ParticleVocab.KindOfSubstance(S.Water)); Assert.Less(C(S.Water).a, 0f, "translucent"); Assert.Greater(C(S.Water).b, C(S.Water).r);
            foreach (int s in new[] { S.Urea, S.CO2, S.Lactate })
            {
                Assert.AreEqual(ParticleVocab.Speck, ParticleVocab.KindOfSubstance(s));
                var c = C(s); Assert.Less(c.r * 0.3f + c.g * 0.59f + c.b * 0.11f, 0.3f, "waste is dark: " + s);
            }
            // signals are coloured pulses (sparks), each channel its own colour
            Assert.AreNotEqual(ActivityTable.SignalColor(Sig.Insulin), ActivityTable.SignalColor(Sig.NeuralDrive));
        }
    }
}
