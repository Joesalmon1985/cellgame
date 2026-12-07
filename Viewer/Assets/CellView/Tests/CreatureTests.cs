using System.Collections.Generic;
using System.Linq;
using Cell.Sim;
using NUnit.Framework;
using UnityEngine;

namespace CellView.Tests
{
    /// <summary>EditMode tests for the V1 creatures (docs/cellular/VIEWER.md, C1 to C6 and the mood tweak).</summary>
    public class CreatureTests
    {
        static IEnumerable<TypeDef> RegistryTypes => Registry.Default.TypeById.Where(t => t != null);

        [Test]
        public void EveryRegistryType_HasAnatomyRow_AndMeshesWithinBudget()
        {
            int n = 0;
            foreach (var td in RegistryTypes)
            {
                Assert.IsTrue(AnatomyTable.Has(td.Name), "no anatomy row for " + td.Name);
                var row = AnatomyTable.Get(td.Name);
                var near = CreatureKit.Build(row, false, out var info);
                var far = CreatureKit.Build(row, true, out _);
                try
                {
                    Assert.Greater(near.vertexCount, 100, td.Name + " near mesh");
                    Assert.LessOrEqual(near.vertexCount, CreatureKit.NearVertexBudget, td.Name + " near mesh over budget");
                    Assert.Greater(far.vertexCount, 30, td.Name + " far mesh");
                    Assert.LessOrEqual(far.vertexCount, CreatureKit.FarVertexBudget, td.Name + " far mesh over budget");
                    Assert.Less(far.vertexCount, near.vertexCount, td.Name + " far mesh not cheaper");
                    Assert.Greater(near.triangles.Length, 0);
                    Assert.Greater(info.Height, 0.25f, td.Name + " height");
                }
                finally { Object.DestroyImmediate(near); Object.DestroyImmediate(far); }
                n++;
            }
            Assert.GreaterOrEqual(n, 24, "19 adult + 5 embryo types at least");
            Assert.AreSame(AnatomyTable.Fallback, AnatomyTable.Get("NoSuchType"), "unknown types fall back to the stem look");
        }

        [Test]
        public void Terminology_HasBothNames_ForEveryTypeCompartmentAndSubstance()
        {
            foreach (var td in RegistryTypes)
            {
                Assert.IsTrue(Terms.HasType(td.Name), "type " + td.Name);
                var n = Terms.TypeNames(td.Name);
                Assert.IsFalse(string.IsNullOrEmpty(n.Bio) || string.IsNullOrEmpty(n.Alien) || n.Bio == n.Alien, td.Name);
            }
            foreach (var c in Registry.Default.CompById.Where(c => c != null))
            {
                Assert.IsTrue(Terms.HasRegion(c.Name), "compartment " + c.Name);
                var n = Terms.RegionNames(c.Name);
                Assert.IsFalse(string.IsNullOrEmpty(n.Bio) || string.IsNullOrEmpty(n.Alien) || n.Bio == n.Alien, c.Name);
            }
            Assert.AreEqual(S.CellSlots, Terms.SubstanceCount);
            for (int k = 0; k < S.CellSlots; k++)
            {
                var n = Terms.SubstanceNames(k);
                Assert.IsFalse(string.IsNullOrEmpty(n.Bio) || string.IsNullOrEmpty(n.Alien) || n.Bio == n.Alien, S.Names[k]);
            }
            var t = new Terms();
            for (int k = 1; k <= 6; k++) { t.Alien = false; var b = t.NeedName((Need)k); t.Alien = true; Assert.AreNotEqual(b, t.NeedName((Need)k)); }
        }

        [Test]
        public void LivingInstances_EqualWorldLive_CorpsesSeparate()
        {
            var app = ViewerApp.Create("M0-reference", 1);
            try
            {
                int corpses = 0;
                foreach (int n in new[] { 0, 90, 300 })
                {
                    app.AdvanceTicks(n);
                    app.UpdateVisuals(1f / 30f, 60f);
                    Assert.AreEqual(app.Host.W.Live, app.Renderer.InstancesDrawn, "living instances at tick " + app.Host.W.Tick);
                    corpses += app.Renderer.CorpsesDrawn;
                }
                Assert.Greater(corpses, 0, "some deaths leave corpses within 390 ticks");
            }
            finally { app.Dispose(); }
        }

        [Test]
        public void Panel_MatchesKernel()
        {
            foreach (var preset in new[] { "M0-reference", "E06-high" })
            {
                var app = ViewerApp.Create(preset, 1);
                try
                {
                    app.AdvanceTicks(240);
                    var w = app.Host.W; var o = app.Host.Obs;
                    int s = -1;
                    for (int i = 0; i < w.High && s < 0; i++) if (w.CAlive[i] != 0 && o.ParentUid[i] >= 0 && o.LastRule[i] >= 0) s = i;
                    for (int i = 0; i < w.High && s < 0; i++) if (w.CAlive[i] != 0 && o.LastRule[i] >= 0) s = i;
                    Assert.GreaterOrEqual(s, 0, preset + ": no acting cell");
                    var lines = new List<PanelLine>();
                    var terms = new Terms();
                    CreatureInspector.Build(w, o, terms, s, lines);
                    string F(string label) { var v = CreatureInspector.Find(lines, label); Assert.IsNotNull(v, "panel has no " + label); return v; }
                    Assert.AreEqual(o.Uid[s].ToString(), F("uid"));
                    Assert.AreEqual(s.ToString(), F("slot"));
                    StringAssert.Contains("[" + w.Reg.TypeById[w.CType[s]].Name + ",", F("type"));
                    for (int k = 0; k < S.CellSlots; k++) Assert.AreEqual(w.Inv[s * World.CS + k].ToString(), F(terms.Substance(k)), preset + " inventory " + S.Names[k]);
                    StringAssert.Contains("(" + w.CAge[s] + " ticks)", F("age"));
                    if (w.CDeathAge[s] > 0) StringAssert.Contains("(" + w.CDeathAge[s] + " ticks)", F("expected lifespan"));
                    Assert.AreEqual(o.LastRule[s].ToString(), F("last rule id"));
                    StringAssert.StartsWith(w.Reg.Rules.Get(o.LastRule[s]).Name + " (", F("current action"));
                    StringAssert.Contains((w.Tick - o.LastTick[s]) + " ticks ago", F("current action"));
                    Assert.AreEqual(o.Children[s].ToString(), F("children"));
                    if (o.ParentUid[s] >= 0) StringAssert.StartsWith(o.ParentUid[s].ToString(), F("parent uid"));
                    StringAssert.StartsWith(w.CDamage[s] + " of ", F("damage"));
                    if (w.EvoOn)
                    {
                        Assert.AreEqual(w.CLineage[s].ToString(), F("lineage"));
                        Assert.AreEqual(w.CClone[s].ToString(), F("clone"));
                        for (int g = 0; g < Gene.Count; g++) Assert.AreEqual(w.CGene[s * Gene.Count + g].ToString(), F(Gene.Names[g]));
                    }
                    else { Assert.AreEqual("no evolution in this run", F("lineage")); Assert.AreEqual("no evolution in this run", F("genes")); }
                    // mood line names the worst need from the same kernel values
                    var wb = Wellbeing.OfCell(w, s);
                    StringAssert.StartsWith(terms.MoodName(wb.Mood), F("mood"));
                }
                finally { app.Dispose(); }
            }
        }

        [Test]
        public void SacInflation_IsMonotonicInO2()
        {
            var B = Registry.Default.TypeById[Budget.TRedCell].B;
            var lv = NeedLevels.Of(B);
            float prev = -1f;
            for (int o2 = 0; o2 <= lv.O2Norm * 2; o2 += 3)
            {
                float f = CreatureLook.SacInflation(o2, lv.O2Norm, B.VolO2);
                Assert.GreaterOrEqual(f, prev, "inflation at O2 " + o2);
                prev = f;
            }
            Assert.Less(CreatureLook.SacInflation(lv.O2Norm / 4, lv.O2Norm, B.VolO2), CreatureLook.SacInflation(lv.O2Norm, lv.O2Norm, B.VolO2));
        }

        static NeedValues Design(in NeedLevels l) => new NeedValues { Atp = l.AtpNorm, O2 = l.O2Norm, BodyPermille = 1000, Water = l.WaterNorm, CO2 = l.CO2Norm, Lactate = l.LactateNorm, Urea = l.UreaNorm };

        delegate void Setter(ref NeedValues v, int x);

        [Test]
        public void Wellbeing_FallsMonotonically_AsANeedDropsPastCritical()
        {
            var lv = NeedLevels.Of(Registry.Default.TypeById[Budget.TLiverCell].B);
            Assert.AreEqual(Mood.Content, Wellbeing.Judge(Design(lv), lv).Mood, "design levels are content");
            var cases = new (Need need, int crit, int design, bool upper, Setter set)[]
            {
                (Need.Energy, lv.AtpCrit, lv.AtpNorm, false, (ref NeedValues v, int x) => v.Atp = x),
                (Need.Oxygen, lv.O2Crit, lv.O2Norm, false, (ref NeedValues v, int x) => v.O2 = x),
                (Need.Nutrition, lv.NutCrit, 1000, false, (ref NeedValues v, int x) => v.BodyPermille = x),
                (Need.Hydration, lv.WaterCrit, lv.WaterNorm, false, (ref NeedValues v, int x) => v.Water = x),
                (Need.Waste, lv.CO2Crit, lv.CO2Norm, true, (ref NeedValues v, int x) => v.CO2 = x),
                (Need.Integrity, lv.IntegrityCrit, 0, true, (ref NeedValues v, int x) => v.DamageSignal = x),
            };
            foreach (var c in cases)
            {
                if (c.crit <= 0) continue;
                float prev = float.MaxValue;
                // walk from the design level past critical (for an upper need: from design up past critical)
                int from = c.design, to = c.upper ? c.crit * 2 : 0, steps = 40;
                for (int i = 0; i <= steps; i++)
                {
                    int x = from + (to - from) * i / steps;
                    var v = Design(lv); c.set(ref v, x);
                    var r = Wellbeing.Judge(v, lv);
                    Assert.LessOrEqual(r.Wellbeing, prev + 1e-6f, c.need + " wellbeing rose at " + x);
                    prev = r.Wellbeing;
                    bool critical = c.upper ? x > c.crit : x < c.crit;
                    if (critical)
                    {
                        Assert.AreEqual(c.need, r.Worst, c.need + " is the worst need at " + x);
                        Assert.AreEqual(Mood.Distressed, r.Mood, c.need + " past critical at " + x);
                    }
                }
                var atCrit = Design(lv); c.set(ref atCrit, c.crit);
                var past = Design(lv); c.set(ref past, c.upper ? c.crit + c.crit / 4 + 1 : c.crit - c.crit / 4 - 1);
                Assert.Less(Wellbeing.Judge(past, lv).Wellbeing, Wellbeing.Judge(atCrit, lv).Wellbeing, c.need + " below critical is worse than at critical");
            }
            // own damage alone also lowers wellbeing monotonically
            float pd = float.MaxValue;
            for (int d = 0; d <= Budget.DamageMax; d += 50) { var v = Design(lv); v.Damage = d; float wbv = Wellbeing.Judge(v, lv).Wellbeing; Assert.LessOrEqual(wbv, pd + 1e-6f); pd = wbv; }
        }

        [Test]
        public void WorstNeed_MatchesKernelCriticalChecks()
        {
            var host = new SimHost("M0-reference", 1);
            var w = host.W;
            int critCells = 0, checkedCells = 0;
            for (int day = 0; day < 3; day++)
            {
                host.Advance(160);
                for (int s = 0; s < w.High; s++)
                {
                    if (w.CAlive[s] == 0) continue;
                    var B = w.Reg.TypeById[w.CType[s]].B;
                    var lv = NeedLevels.Of(B);
                    var wb = Wellbeing.OfCell(w, s);
                    int b = s * World.CS;
                    // the kernel's own per-need critical tests (Engine needs check), read directly from the arrays
                    var raw = new bool[7];
                    raw[1] = lv.AtpCrit > 0 && w.Inv[b + S.ATP] < lv.AtpCrit;
                    raw[2] = B.O2Crit > 0 && w.Inv[b + S.O2] < B.O2Crit;
                    raw[3] = B.NutCritPermille > 0 && w.BodyPermille(s) < B.NutCritPermille;
                    raw[4] = B.WaterCrit > 0 && w.Inv[b + S.Water] < B.WaterCrit;
                    raw[5] = (B.CO2Crit > 0 && w.Inv[b + S.CO2] > B.CO2Crit) || (B.LactateCrit > 0 && w.Inv[b + S.Lactate] > B.LactateCrit) || (B.UreaCrit > 0 && w.Inv[b + S.Urea] > B.UreaCrit);
                    raw[6] = B.IntegrityCrit > 0 && w.PoolSig[w.CPool[s] * World.NSig + Sig.Damage] > B.IntegrityCrit;
                    for (int k = 1; k <= 6; k++)
                        if (raw[k]) { Assert.Less(wb.Comfort((Need)k), 0f, "slot " + s + " " + (Need)k + " critical in the kernel"); Assert.AreEqual(Mood.Distressed, wb.Mood); }
                    if (wb.WorstComfort < 0f) { Assert.IsTrue(raw[(int)wb.Worst], "slot " + s + " named " + wb.Worst + " but the kernel does not find it critical"); critCells++; }
                    checkedCells++;
                }
            }
            Assert.Greater(checkedCells, 1000);
            // synthetic: each need alone past critical is the one named
            var lvl = NeedLevels.Of(w.Reg.TypeById[Budget.TNeuron].B);
            var d = Design(lvl); d.O2 = lvl.O2Crit / 2;
            Assert.AreEqual(Need.Oxygen, Wellbeing.Judge(d, lvl).Worst);
            d = Design(lvl); d.Water = lvl.WaterCrit / 2;
            Assert.AreEqual(Need.Hydration, Wellbeing.Judge(d, lvl).Worst);
            TestContext.WriteLine("cells with a need past critical (3 samples): " + critCells);
        }
    }
}
