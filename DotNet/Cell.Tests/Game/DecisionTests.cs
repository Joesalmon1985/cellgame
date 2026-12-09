using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Cell.Sim;
using Cell.Sim.Game;
using NUnit.Framework;

namespace Cell.Tests.Game
{
    /// <summary>K2 (GAMEPLAY.md 3-D to 3-G, C2-C6, O8): detector, checkpoint decisions, meter, saves with uids, the last-decision
    /// retry, creature names, miracle magnitudes and the compiled catalogue. A healthy campaign is grown to gestation day 3
    /// once; each test branches a checkpoint campaign from it with a severe womb stress so that decisions come within hours.</summary>
    public class DecisionTests
    {
        const int Day = Budget.TicksPerDay;
        static byte[] ck;
        static int ckTick;

        [OneTimeSetUp]
        public void Grow()
        {
            var g = GameSession.New(new GameConfig { Seed = 4, Challenges = false });
            g.RunUntil(3 * Day, false);
            Assert.That(g.W.OrganismDead, Is.False);
            ck = Checkpoint.Save(g.W); ckTick = g.W.Tick;
        }

        /// <summary>Five hours in (the detector arms first), the mother's blood is short of air for 8 hours and of food for two days.</summary>
        static List<Challenge> WombPlan() => new List<Challenge>
        {
            new Challenge { Kind = ChallengeKind.MaternalHypoxia, Level = 300, Start = ckTick + 300, End = ckTick + 300 + 8 * 60, Warn = ckTick + 300 - Day },
            new Challenge { Kind = ChallengeKind.MaternalShortage, Level = 30, Start = ckTick + 300, End = ckTick + 300 + 2 * Day, Warn = ckTick + 300 - Day },
        };

        static GameConfig Cfg(ulong presentation = 0, bool decisions = true)
        {
            var c = GameConfig.Campaign(4); c.Checkpoints = decisions; c.PresentationSeed = presentation;
            c.Detect.WombFrom = 0;
            return c;
        }

        static GameSession Branch(GameConfig cfg) => GameSession.Branch(cfg, Checkpoint.Load(Registry.Default, ck), WombPlan());

        /// <summary>Steps until a decision is pending (or the tick limit).</summary>
        static void ToDecision(GameSession g, int limit)
        {
            while (!g.WaitingForDecision && !g.Ended && g.W.Tick < limit) g.Step();
        }

        /// <summary>Plays to the tick, answering every decision with the chooser.</summary>
        static void Play(GameSession g, int until, Func<Decision, int> choose)
        {
            while (!g.Ended && g.W.Tick < until)
            {
                if (g.WaitingForDecision) { Assert.That(g.Decide(choose(g.PendingDecision)), Is.True); continue; }
                g.Step();
            }
        }

        [Test]
        public void DetectorRaisesADecisionWithOptionsAndDoNothingLast()
        {
            var g = Branch(Cfg());
            ToDecision(g, ckTick + Day);
            Assert.That(g.WaitingForDecision, Is.True, "a severe womb stress is detected within a day");
            var d = g.PendingDecision;
            Assert.That(d.PinchId, Does.StartWith("maternal_"));
            Assert.That(d.Message, Is.Not.Empty); Assert.That(d.MessageKey, Is.Not.Empty);
            Assert.That(d.Region, Is.EqualTo(g.CompName(d.Comp)));
            Assert.That(d.Options.Length, Is.InRange(2, 4));
            Assert.That(d.Options[d.NothingIndex].DoNothing, Is.True);
            Assert.That(d.Options[d.NothingIndex].Cost, Is.EqualTo(0));
            for (int k = 0; k < d.NothingIndex; k++)
            {
                var o = d.Options[k];
                Assert.That(o.DoNothing, Is.False); Assert.That(o.Cost, Is.GreaterThan(0)); Assert.That(o.Name, Is.Not.Empty); Assert.That(o.Effect, Is.Not.Empty);
                Assert.That(PinchCatalogue.ClassOf(d.PinchId, o.MiracleId), Is.Not.Null, "options come from the catalogue");
                Assert.That(o.Name + o.Effect, Does.Not.Contain("beneficial").And.Not.Contain("harmful"), "no good or bad labels");
            }
            Assert.That(d.Options.Count(o => !o.DoNothing && PinchCatalogue.Find(d.PinchId).Miracles.First(m => m.Id == o.MiracleId).Helps), Is.GreaterThanOrEqualTo(Math.Min(1, PinchCatalogue.Find(d.PinchId).Miracles.Count(m => m.Helps))));
            Assert.That(g.DecisionsRaised, Is.EqualTo(1));
            Assert.That(g.NewAlerts.Any(a => a.Key == "decision1" && a.Pause), Is.True, "an alert asks the viewer to stop");
        }

        /// <summary>K4: whatever the presentation draw, the catalogue's best helper is among the options when it can be cast.</summary>
        [Test]
        public void TheBestHelperIsAlwaysOffered()
        {
            int seen = 0;
            for (ulong p = 1; p <= 8; p++)
            {
                var g = Branch(Cfg(p));
                ToDecision(g, ckTick + Day);
                Assert.That(g.WaitingForDecision, Is.True);
                var d = g.PendingDecision; var e = PinchCatalogue.Find(d.PinchId);
                if (e.Best == null) continue;
                seen++;
                Assert.That(d.Options.Any(o => o.MiracleId == e.Best), Is.True, $"presentation {p}: {d.PinchId} offers {e.Best}");
                Assert.That(d.Options.Count(o => o.MiracleId == e.Best), Is.EqualTo(1));
            }
            Assert.That(seen, Is.GreaterThan(0), "the womb decision has a best helper");
        }

        /// <summary>K4: the gut lining watch raises an urgent gut_overload decision when the lining empties (and not while it is
        /// healthy), and low arterial air is "low air" only under thin air, otherwise the body's own demand (air_demand).</summary>
        [Test]
        public void GutWatchAndAirMapping()
        {
            var det = new Detector(new DetectorSettings());
            var ind = new long[PinchIndicators.Count];
            ind[(int)Indicator.ArtO2] = 68000; ind[(int)Indicator.ArtGlucose] = 20000; ind[(int)Indicator.FatFullPermille] = 800;
            ind[(int)Indicator.RedCells] = 500; ind[(int)Indicator.BodyWater] = 165000000; ind[(int)Indicator.Neurons] = 8; ind[(int)Indicator.GutCells] = 30;
            var plan = new List<Challenge>();
            int t = GameTime.BirthTick + 3 * Day; t -= t % 30;
            for (int k = 0; k < 40; k++, t += 30) Assert.That(det.Check(t, ind, plan), Is.Null, "a healthy gut raises nothing");
            ind[(int)Indicator.GutCells] = 16;   // a dip while fat is carried across
            ind[(int)Indicator.LumenFat] = 500000;
            for (int k = 0; k < 6; k++, t += 30) Assert.That(det.Check(t, ind, plan), Is.Null, "a dip is not an overload");
            ind[(int)Indicator.LumenFat] = 0;   // a famine's empty gut thins (healthy campaigns reach 10) and renews with the next meal
            foreach (var v in new[] { 12, 10 }) { ind[(int)Indicator.GutCells] = v; Assert.That(det.Check(t, ind, plan), Is.Null, "an empty gut thinning is not an overload"); t += 30; }
            ind[(int)Indicator.LumenFat] = 60000;
            Detector.Finding? f = null;
            foreach (var v in new[] { 12, 9, 6 }) { ind[(int)Indicator.GutCells] = v; f = det.Check(t, ind, plan); t += 30; if (f != null) break; }
            Assert.That(f, Is.Not.Null);
            Assert.That(f.Value.PinchId, Is.EqualTo("gut_overload"));
            Assert.That(f.Value.Priority, Is.GreaterThanOrEqualTo(det.S.UrgentPriority), "urgent: the lining never comes back");
            Assert.That(PinchCatalogue.Find("gut_overload").Message, Does.Contain("gut lining"));
            int at = GameTime.BirthTick + 21 * GameTime.TicksPerYear;
            var thin = new List<Challenge> { new Challenge { Kind = ChallengeKind.LowOxygen, Level = 50, Start = at, End = at + Day, Warn = at - Day } };
            Assert.That(Detector.PinchOf(Detector.Watch.Air, at + 60, 0, thin), Is.EqualTo("low_air_adult"));
            Assert.That(Detector.PinchOf(Detector.Watch.Air, at - 60, 0, thin), Is.EqualTo("air_demand"), "normal air outside: the body's own demand");
            Assert.That(Detector.PinchOf(Detector.Watch.Air, at - 60, 0), Is.EqualTo("low_air_adult"), "the old overload keeps its answer");
        }

        [Test]
        public void SteppingIsBlockedWhileADecisionIsPending()
        {
            var g = Branch(Cfg());
            ToDecision(g, ckTick + Day);
            Assert.That(g.WaitingForDecision, Is.True);
            int t = g.W.Tick, p = g.PowerMilli; ulong h = g.W.Hash();
            g.Step(); g.Step();
            Assert.That(g.RunUntil(t + 500, false), Is.EqualTo(0), "no speed can skip a decision");
            Assert.That(g.W.Tick, Is.EqualTo(t)); Assert.That(g.W.Hash(), Is.EqualTo(h));
            Assert.That(g.PowerMilli, Is.EqualTo(p), "no recharge while the session waits");
            Assert.That(g.Decide(g.PendingDecision.NothingIndex), Is.True);
            g.Step();
            Assert.That(g.W.Tick, Is.EqualTo(t + 1));
        }

        [Test]
        public void UnaffordableOrInvalidChoicesCostNothingAndLeaveTheDecisionPending()
        {
            var g = Branch(Cfg());
            ToDecision(g, ckTick + Day);
            var d = g.PendingDecision;
            Assert.That(d.NothingIndex, Is.GreaterThan(0), "at least one miracle is offered");
            g.PowerMilli = 1000;
            int h = g.History.Count;
            Assert.That(g.CanAfford(0), Is.False);
            Assert.That(g.Decide(0), Is.False);
            Assert.That(g.Decide(-1), Is.False); Assert.That(g.Decide(d.Options.Length), Is.False);
            Assert.That(g.PendingDecision, Is.SameAs(d)); Assert.That(g.PowerMilli, Is.EqualTo(1000)); Assert.That(g.History.Count, Is.EqualTo(h));
            Assert.That(g.CanAfford(d.NothingIndex), Is.True);
            g.PowerMilli = g.Cfg.MaxPowerMilli;
            Assert.That(g.CanAfford(0), Is.True);
            int cost = d.Options[0].Cost;
            Assert.That(g.Decide(0), Is.True);
            Assert.That(g.PendingDecision, Is.Null);
            g.Step();
            var c = g.History.Last();
            Assert.That(c.FromDecision, Is.True); Assert.That(c.Status, Is.EqualTo(CmdStatus.Done)); Assert.That(c.Cost, Is.EqualTo(cost));
            Assert.That(g.W.CheckLedgers().Balanced, Is.True, "the miracle is booked to Iface.Divine and the ledgers balance");
        }

        [Test]
        public void LastDecisionCommandAndPlaceNameForTheViewer()
        {
            var g = Branch(Cfg());
            ToDecision(g, ckTick + Day);
            var d = g.PendingDecision;
            Assert.That(d.Place, Is.EqualTo("the womb"), "a womb problem speaks from the womb");
            Assert.That(Decision.PlaceOf(Budget.CHeart), Is.EqualTo("the heart"));
            Assert.That(Decision.PlaceOf(Budget.CGut), Is.EqualTo("the gut lining"));
            Assert.That(Decision.PlaceOf(999), Is.EqualTo("the body"));
            Assert.That(g.LastDecisionCommand, Is.Null, "nothing decided yet");
            Assert.That(g.Decide(0), Is.True);
            var sent = g.LastDecisionCommand;
            Assert.That(sent, Is.Not.Null); Assert.That(sent.FromDecision, Is.True);
            Assert.That(sent.Power, Is.EqualTo(d.Options[0].Command.Power)); Assert.That(sent.Comp, Is.EqualTo(d.Options[0].Comp));
            g.Step();
            Assert.That(g.History.Last(), Is.SameAs(sent), "the submitted command is the one applied and recorded");
            ToDecision(g, ckTick + 3 * Day);
            if (g.WaitingForDecision) { Assert.That(g.Decide(g.PendingDecision.NothingIndex), Is.True); Assert.That(g.LastDecisionCommand, Is.Null, "Do Nothing submits nothing"); }
        }

        [Test]
        public void FreeCommandsAreRefusedInTheCampaignButNotInSandbox()
        {
            var g = Branch(Cfg());
            var c = new Command { Power = Power.Nourish, Comp = Budget.CLiver, Param = S.Glucose };
            Assert.That(g.PreviewOf(c).Valid, Is.False);
            var s = GameSession.Branch(new GameConfig { Mode = GameMode.Sandbox, Challenges = false }, Checkpoint.Load(Registry.Default, ck), WombPlan());
            Assert.That(s.PreviewOf(c).Valid, Is.True);
            Assert.That(s.Detector, Is.Null, "Sandbox raises no decisions");
            var cfg = Cfg(); cfg.Mode = GameMode.Observer;
            var o = GameSession.Branch(cfg, Checkpoint.Load(Registry.Default, ck), WombPlan());
            Assert.That(o.Detector, Is.Null, "Observer raises no decisions");
            o.RunUntil(ckTick + 600, false);
            Assert.That(o.W.Tick, Is.EqualTo(ckTick + 600));
        }

        [Test]
        public void DecisionsReplayDeterministically()
        {
            int until = ckTick + Day;
            var a = Branch(Cfg());
            int n = 0;
            Play(a, until, d => (n++ % 2 == 0 && d.NothingIndex > 0) ? 0 : d.NothingIndex);
            Assert.That(a.Decisions.Count, Is.GreaterThanOrEqualTo(1));
            Assert.That(a.History.Any(c => c.FromDecision), Is.True, "a miracle was chosen");
            var b = GameSession.ReplayFrom(Branch(Cfg()), a.History, a.W.Tick, a.Decisions);
            Assert.That(b.W.Tick, Is.EqualTo(a.W.Tick));
            Assert.That(b.W.Hash(), Is.EqualTo(a.W.Hash()));
            Assert.That(b.PowerMilli, Is.EqualTo(a.PowerMilli));
            Assert.That(b.Decisions.Select(r => (r.Tick, r.PinchId, r.Option, r.MiracleId)), Is.EqualTo(a.Decisions.Select(r => (r.Tick, r.PinchId, r.Option, r.MiracleId))));
        }

        [Test]
        public void DetectionAndPresentationNeverTouchTheWorld()
        {
            int until = ckTick + Day;
            var plain = Branch(Cfg(0, false));
            plain.RunUntil(until, false);
            var a = Branch(Cfg(11)); Play(a, until, d => d.NothingIndex);
            var b = Branch(Cfg(987654)); Play(b, until, d => d.NothingIndex);
            Assert.That(a.DecisionsRaised, Is.GreaterThanOrEqualTo(1));
            Assert.That(a.W.Hash(), Is.EqualTo(plain.W.Hash()), "detecting and answering Do Nothing changes nothing in the world");
            Assert.That(b.W.Hash(), Is.EqualTo(a.W.Hash()), "another presentation seed (option choice and order) leaves the world alone");
            Assert.That(b.Decisions.Select(r => (r.Tick, r.PinchId)), Is.EqualTo(a.Decisions.Select(r => (r.Tick, r.PinchId))));
        }

        [Test]
        public void SaveAndLoadKeepThePendingDecisionUidsAndRetryPoint()
        {
            var g = Branch(Cfg());
            var obs = Observer.Attach(g.W);
            ToDecision(g, ckTick + Day);
            Assert.That(g.WaitingForDecision, Is.True);
            var bytes = g.Save();
            var l = GameSession.Load(bytes);
            Assert.That(l.WaitingForDecision, Is.True);
            Same(l.PendingDecision, g.PendingDecision);
            Assert.That(l.W.Hash(), Is.EqualTo(g.W.Hash()));
            var o2 = Observer.Attach(l.W);
            Assert.That(o2.Uid, Is.EqualTo(obs.Uid)); Assert.That(o2.ParentUid, Is.EqualTo(obs.ParentUid)); Assert.That(o2.NextUid, Is.EqualTo(obs.NextUid));
            Assert.That(CreatureNames.Of(l.Cfg.Seed, o2.Uid[0]), Is.EqualTo(CreatureNames.Of(g.Cfg.Seed, obs.Uid[0])));
            // both answer the same and continue alike
            g.Decide(0); l.Decide(0);
            for (int k = 0; k < 120 && !g.WaitingForDecision; k++) { g.Step(); l.Step(); }
            Assert.That(l.W.Hash(), Is.EqualTo(g.W.Hash()));
            Assert.That(l.PowerMilli, Is.EqualTo(g.PowerMilli));
            // return to the last decision: the same decision pending again, exactly
            var r = g.ReturnToLastDecision();
            Assert.That(r.WaitingForDecision, Is.True);
            Same(r.PendingDecision, g.WaitingForDecision ? g.PendingDecision : GameSession.Load(bytes).PendingDecision);
            Assert.That(r.LastDecisionSave, Is.Not.Null, "the retry point survives a retry");
            Assert.That(GameSession.Load(r.Save()).PendingDecision.Number, Is.EqualTo(r.PendingDecision.Number));
        }

        static void Same(Decision a, Decision b)
        {
            Assert.That(a, Is.Not.Null); Assert.That(b, Is.Not.Null);
            Assert.That((a.Number, a.Tick, a.PinchId, a.Comp, a.MessageKey, a.Message, a.Value), Is.EqualTo((b.Number, b.Tick, b.PinchId, b.Comp, b.MessageKey, b.Message, b.Value)));
            Assert.That(a.Options.Select(o => (o.MiracleId, o.Name, o.Cost, o.Comp)), Is.EqualTo(b.Options.Select(o => (o.MiracleId, o.Name, o.Cost, o.Comp))));
        }

        [Test]
        public void MeterRechargesOnlyWithTicksAtTheCampaignRate()
        {
            var cfg = Cfg(0, false);
            Assert.That(cfg.MaxPowerMilli, Is.EqualTo(100000)); Assert.That(cfg.StartPowerMilli, Is.EqualTo(100000));
            var g = GameSession.Branch(cfg, Checkpoint.Load(Registry.Default, ck), new List<Challenge>());
            g.PowerMilli = 0;
            g.RunUntil(ckTick + Day, false);
            Assert.That(g.PowerMilli, Is.EqualTo(GameConfig.CampaignRechargeMilliPerDay));
        }

        [Test]
        public void MagnitudeAndSustainedMiraclesAreCostedAndAccounted()
        {
            var g = GameSession.Branch(new GameConfig { Challenges = false }, Checkpoint.Load(Registry.Default, ck), new List<Challenge>());
            var one = g.PreviewOf(new Command { Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose });
            var three = g.PreviewOf(new Command { Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose, Value = 3 });
            Assert.That(three.Cost, Is.EqualTo(3 * one.Cost));
            Assert.That(g.PreviewOf(new Command { Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose, Value = GameSession.MaxMagnitude + 1 }).Valid, Is.False);
            Assert.That(g.PreviewOf(new Command { Power = Power.Nourish, Comp = Budget.CGut, Param = S.Glucose, Hours = 3 }).Valid, Is.False, "only oxygen is sustained");
            var air = new Command { Power = Power.Oxygenate, Comp = Budget.CLung, Hours = 2 };
            Assert.That(g.PreviewOf(air).Cost, Is.EqualTo(GameSession.SustainCost(10, 2)));
            long before = g.W.Ledger.ExtOf(Iface.Divine, S.O2);
            g.Submit(air);
            g.RunUntil(g.W.Tick + 3 * 60, false);
            long got = g.W.Ledger.ExtOf(Iface.Divine, S.O2) - before;
            int bp = g.W.BloodPool(Budget.CLung), tp = g.W.TissuePool(Budget.CLung);
            long dose = (g.W.PoolVol[bp] + g.W.PoolVol[tp]) * 30;
            Assert.That(got, Is.EqualTo(dose * (2 * 60 / GameSession.SustainEvery)), "one dose every SustainEvery ticks for the hours, then it stops");
            Assert.That(g.W.CheckLedgers().Balanced, Is.True);
        }

        [Test]
        public void CreatureNamesAreStableAndVaried()
        {
            Assert.That(CreatureNames.Of(7, 123), Is.EqualTo(CreatureNames.Of(7, 123)));
            Assert.That(CreatureNames.Of(7, 123), Is.Not.EqualTo(CreatureNames.Of(8, 123)), "another campaign, other names");
            var names = new HashSet<string>();
            for (long u = 0; u < 5000; u++)
            {
                string n = CreatureNames.Of(3, u);
                Assert.That(n.Length, Is.InRange(4, 16));
                Assert.That(char.IsUpper(n[0]) && n.Skip(1).All(ch => ch >= 'a' && ch <= 'z'), n);
                names.Add(n);
            }
            Assert.That(names.Count, Is.GreaterThan(4950), "almost every creature of a life has its own name");
        }

        [Test]
        public void CampaignConfigUsesTheGameplayScheduleAndClassicStaysSelectable()
        {
            var c = GameConfig.Campaign(2);
            Assert.That(c.Schedule, Is.EqualTo(ChallengeSchedule.Gameplay)); Assert.That(c.DecisionsOn, Is.True);
            Assert.That(new GameConfig().DecisionsOn, Is.False);
            Assert.That(new GameConfig().Schedule, Is.EqualTo(ChallengeSchedule.Classic));
            var g = GameSession.New(c);
            Assert.That(g.Plan.Select(x => (x.Kind, x.Start)), Is.EqualTo(GameplaySchedule.Plan(2).Select(x => (x.Kind, x.Start))));
            var l = GameSession.Load(g.Save());
            Assert.That(l.Cfg.Checkpoints, Is.True); Assert.That(l.Detector, Is.Not.Null);
        }

        // ------------------------------------------------------------------ the compiled catalogue and the JSON

        static string RepoFile(string rel)
        {
            var d = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (d != null && !File.Exists(Path.Combine(d.FullName, rel))) d = d.Parent;
            Assert.That(d, Is.Not.Null, rel + " not found above the test directory");
            return Path.Combine(d.FullName, rel);
        }

        [Test]
        public void CompiledCatalogueMatchesTheJson()
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(RepoFile(Path.Combine("docs", "cellular", "pinch_points.json"))));
            int n = 0;
            foreach (var p in doc.RootElement.GetProperty("pinch_points").EnumerateArray())
            {
                string id = p.GetProperty("id").GetString();
                var e = PinchCatalogue.Find(id);
                if (!p.TryGetProperty("per_seed", out _)) { Assert.That(e, Is.Null, id + ": excess probes are not detected"); continue; }
                Assert.That(e, Is.Not.Null, id);
                var ind = p.GetProperty("indicator");
                Assert.That(PinchIndicators.Names[(int)e.Indicator], Is.EqualTo(ind.GetProperty("name").GetString()), id);
                Assert.That(e.Falls, Is.EqualTo(ind.GetProperty("direction").GetString() == "falls"), id);
                var hr = ind.GetProperty("healthy_range");
                Assert.That((e.HealthyLo, e.HealthyHi), Is.EqualTo((hr[0].GetInt64(), hr[1].GetInt64())), id);
                Assert.That(e.Warn, Is.EqualTo(ind.GetProperty("early_warning_threshold").GetInt64()), id);
                var cr = ind.GetProperty("critical_threshold");
                Assert.That(e.HasCritical, Is.EqualTo(cr.ValueKind == JsonValueKind.Number), id);
                if (e.HasCritical) Assert.That(e.Critical, Is.EqualTo(cr.GetInt64()), id);
                var json = new List<(string, string, int, int)>();
                if (p.TryGetProperty("miracles", out var m))
                    foreach (var c in m.GetProperty("candidates").EnumerateArray())
                        json.Add((c.GetProperty("miracle").GetString(), c.GetProperty("classification").GetString(), c.GetProperty("survived").GetInt32(), c.GetProperty("of").GetInt32()));
                Assert.That(e.Miracles.Select(x => (x.Id, x.Class, x.Survived, x.Of)), Is.EqualTo(json), id + ": miracle classifications");
                // K4: the best helper a decision always offers
                Assert.That(e.Best, Is.EqualTo(p.TryGetProperty("best_miracle", out var bm) && bm.ValueKind == JsonValueKind.String ? bm.GetString() : null), id + ": best miracle");
                if (e.Best != null) Assert.That(e.Miracles.Any(x => x.Id == e.Best && x.Helps), Is.True, id + ": the best miracle is a helper");
                foreach (var x in e.Miracles) Assert.That(MiracleBook.Find(x.Id), Is.Not.Null, x.Id);
                n++;
            }
            Assert.That(n, Is.EqualTo(PinchCatalogue.All.Length), "every compiled entry is in the JSON");
        }
    }
}
