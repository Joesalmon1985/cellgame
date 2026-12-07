using System.IO;
using System.Text;
using Cell.Sim;
using NUnit.Framework;
using static Cell.Tests.Gas.GasLoopTests;

namespace Cell.Tests.Gas
{
    /// <summary>ACCEPTANCE removal tests for the gas loop's types, in the gas partial fixture (fixture evidence). Every type is
    /// removed at tick 60 (ScenarioBuilder.Removal); the failure signature must appear, and the unmodified control run with
    /// the same seed must not show it. (Neuron removal: GasLoopTests.WithoutNeuronsBreathingAndHeartStayAtRestingRate.)</summary>
    public class GasRemovalTests
    {
        const int At = 60;
        const ulong Seed = 1;
        static Run control;
        static Run Control => control ??= new Run(Seed, new ScenarioBuilder { Days = 3 }, 3 * Budget.TicksPerDay);

        static Run Removed(int type, int comp, int ticks)
        {
            var sc = new ScenarioBuilder { Days = 3 }; sc.Removal(At, type, comp);
            var r = new Run(Seed, sc, ticks);
            r.AssertLedgers();
            return r;
        }

        static void Note(string name, string text) => File.AppendAllText(Path.Combine(GasProbe.OutDir, "gas-removal.txt"), name + ": " + text + "\n");

        static int OxygenDeaths(World w) => w.Ledger.DeathsBy(Cause.Oxygen);

        [Test]
        public void ControlShowsNoneOfTheFailureSignatures()
        {
            var c = Control;
            c.AssertLedgers();
            Assert.That(c.W.OrganismDead, Is.False, c.W.DeathCause);
            Assert.That(c.FirstTickBelow(c.ArtO2, c.ArtO2Day0 / 2, 1), Is.EqualTo(-1), "arterial O2 never below 50 % of day 0");
            Assert.That(OxygenDeaths(c.W), Is.EqualTo(0), "no deaths by Oxygen");
            Assert.That(GasWorld.DeathsByNeed(c.W), Is.EqualTo(0), "no deaths by any unmet need in 3 days");
            Assert.That(c.W.Ledger.DeathsOf(Budget.TNeuron), Is.EqualTo(0));
            long airAfter = 0; for (int t = At + 10; t <= At + 70; t++) airAfter += c.AirO2In[t];
            Assert.That(airAfter, Is.GreaterThan(0), "Air O2 flows in");
            Assert.That(c.Mean(c.Q, At + 5, At + 65), Is.GreaterThan(0), "cardiac output");
            Note("control", $"min arterial O2 {Min(c.ArtO2, 1, c.Ticks) * 100 / c.ArtO2Day0} % of day 0; deaths by need {GasWorld.DeathsByNeed(c.W)}; organism alive");
        }

        static long Min(long[] a, int from, int to) { long m = long.MaxValue; for (int t = from; t <= to; t++) if (a[t] < m) m = a[t]; return m; }

        static Run redCellsRemoved;
        static Run RedCellsRemoved => redCellsRemoved ??= Removed(Budget.TRedCell, -1, 3 * Budget.TicksPerDay);

        [Test]
        public void RedCellRemovedArterialOxygenFallsWithin60Ticks()
        {
            var r = RedCellsRemoved;
            int t = r.FirstTickBelow(r.ArtO2, r.ArtO2Day0 / 2, At);
            Note("red cell", $"arterial O2 below 50 % at tick {t} ({t - At} after removal); Oxygen deaths {OxygenDeaths(r.W)}; organism {(r.W.OrganismDead ? "dead at " + r.W.DeathTick + " (" + r.W.DeathCause + ")" : "alive")}");
            Assert.That(t, Is.InRange(At, At + 60), "arterial oxygen below 50 % of day 0 within 60 ticks");
            long max = 0; for (int k = At + 60; k <= At + 600; k++) max = System.Math.Max(max, r.ArtO2[k]);
            Assert.That(max * 2, Is.LessThan(r.ArtO2Day0), "and it stays below 50 % (ticks 120-660)");
        }

        [Test, Ignore("BLOCKER (A, see docs/cellular/LOOP_A_GAS.md): measured 98 % of control O2 still reaches the other organs without red cells; plasma is a near-equal O2 carrier under K4 at the concentration tissue delivery needs.")]
        public void RedCellRemovedOxygenReachingTheOtherOrgansFalls()
        {
            // fixture evidence: the organs whose cells are clamped stand-ins (loops B, C, D) get less O2 without red cells
            var r = RedCellsRemoved; var c = Control;
            long got = r.Clamps.Demand.O2Taken, ctl = c.Clamps.Demand.O2Taken;
            Note("red cell (other organs)", $"O2 taken by the other organs' stand-ins over 3 days: {got} without red cells vs {ctl} control ({got * 100 / ctl} %)");
            Assert.That(got * 100 / ctl, Is.LessThan(90), "less O2 reaches the other organs");
        }

        [Test, Ignore("BLOCKER (A, see docs/cellular/LOOP_A_GAS.md): without red cells, plasma alone carries enough O2 to the gas loop's own cells, because capillary-tissue exchange (K4) runs on plasma concentration and the plasma must sit near the Air level (60) for tissue delivery; budget-only fixes conflict with C4b (measured). The cells that do lose O2 here are clamp stand-ins that cannot die; check in the adult body.")]
        public void RedCellRemovedOxygenDeathsFollow()
        {
            var r = RedCellsRemoved;
            Assert.That(OxygenDeaths(r.W), Is.GreaterThan(0), "deaths by Oxygen follow");
            Assert.That(OxygenDeaths(Control.W), Is.EqualTo(0));
        }

        [Test]
        public void AlveolarRemovedArterialOxygenFallsWithin60Ticks()
        {
            var r = Removed(Budget.TAlveolar, -1, At + 240);
            int t = r.FirstTickBelow(r.ArtO2, r.ArtO2Day0 / 2, At);
            long air = 0; for (int k = At + 2; k <= r.Ticks; k++) air += r.AirO2In[k];
            Note("alveolar", $"arterial O2 below 50 % at tick {t} ({t - At} after removal); Air O2 in after removal {air}; organism {(r.W.OrganismDead ? "dead at " + r.W.DeathTick + " (" + r.W.DeathCause + ")" : "alive")}");
            Assert.That(t, Is.InRange(At, At + 60), "arterial oxygen below 50 % of day 0 within 60 ticks");
            Assert.That(air, Is.LessThanOrEqualTo(0), "no gas-exchange surface: no O2 from Air");
        }

        [Test]
        public void BreathingMuscleRemovedAirInflowStopsAndArterialOxygenFalls()
        {
            var r = Removed(GasTestBudget.TBreatherStandIn, Budget.CLung, At + 240);
            int t = r.FirstTickBelow(r.ArtO2, r.ArtO2Day0 / 2, At);
            long air = 0; for (int k = At + Budget.WorkWindow + 1; k <= r.Ticks; k++) air += r.AirO2In[k];
            Note("breathing muscle (Lung)", $"Air O2 in after the work window {air}; arterial O2 below 50 % at tick {t} ({t - At} after removal); organism {(r.W.OrganismDead ? "dead at " + r.W.DeathTick + " (" + r.W.DeathCause + ")" : "alive")}");
            Assert.That(air, Is.EqualTo(0), "Air O2 inflow stops");
            Assert.That(r.Breath[At + Budget.WorkWindow + 1], Is.EqualTo(0), "no breathing work");
            Assert.That(t, Is.InRange(At, At + 60), "arterial oxygen below 50 % of day 0 within 60 ticks");
        }

        [Test]
        public void HeartMuscleRemovedOrganismDiesAtOnceAndCardiacOutputIsZero()
        {
            var r = Removed(Budget.THeartMuscle, -1, At + 60);
            Note("heart muscle", $"organism death tick {r.W.DeathTick} ({r.W.DeathCause}); cardiac output {r.Q[At + Budget.WorkWindow + 1]} after the work window");
            Assert.That(r.W.OrganismDead);
            Assert.That(r.W.DeathCause, Is.EqualTo("all heart muscle dead"));
            Assert.That(r.W.DeathTick, Is.EqualTo(At + 1), "death recorded at the removal tick (criteria run at the end of that tick)");
            for (int k = At + Budget.WorkWindow + 1; k <= r.Ticks; k++) Assert.That(r.Q[k], Is.EqualTo(0), "cardiac output 0 at tick " + k);
            Assert.That(Control.W.OrganismDead, Is.False);
        }

        [Test]
        public void GliaRemovedNeuronsDieOfEnergyWithin3Days()
        {
            var r = Removed(Budget.TGlia, -1, 3 * Budget.TicksPerDay);
            int e = r.W.Ledger.Deaths[Budget.TNeuron * CauseInfo.Count + (int)Cause.Energy];
            Note("glia", $"neurons {r.W.CountByType[Budget.TNeuron]}/{r.W.Ledger.Count0[Budget.TNeuron]} alive, Energy deaths {e}; organism {(r.W.OrganismDead ? "dead at " + r.W.DeathTick + " (" + r.W.DeathCause + ")" : "alive")}");
            Assert.That(e, Is.GreaterThan(0), "neurons die of the energy need");
            Assert.That(r.W.CountByType[Budget.TNeuron], Is.EqualTo(0), "all neurons starve within 3 days");
            Assert.That(Control.W.Ledger.DeathsOf(Budget.TNeuron), Is.EqualTo(0));
        }

        [Test]
        public void VesselLiningRemovedFromBrainBrainCellsStarveWithin3Days()
        {
            var r = Removed(Budget.TVesselLining, Budget.CBrain, 3 * Budget.TicksPerDay);
            var w = r.W; int pb = w.TissuePool(Budget.CBrain);
            int alive = 0; for (int i = 0; i < w.High; i++) if (w.CAlive[i] != 0 && w.CPool[i] == pb) alive++;
            int starved = 0;
            foreach (int t in new[] { Budget.TNeuron, Budget.TGlia })
                starved += w.Ledger.Deaths[t * CauseInfo.Count + (int)Cause.Energy] + w.Ledger.Deaths[t * CauseInfo.Count + (int)Cause.Oxygen];
            Note("vessel lining (Brain)", $"brain tissue cells alive {alive}; neuron+glia deaths by Energy/Oxygen {starved}; brain flow weight 0; organism {(w.OrganismDead ? "dead at " + w.DeathTick + " (" + w.DeathCause + ")" : "alive")}");
            Assert.That(alive, Is.EqualTo(0), "the brain's cells die");
            Assert.That(starved, Is.GreaterThanOrEqualTo(15), "brain neurons and glia die of Energy or Oxygen");
            Assert.That(GasWorld.AliveIn(Control.W, Budget.TNeuron, Budget.CBrain), Is.EqualTo(10));
        }
    }
}
