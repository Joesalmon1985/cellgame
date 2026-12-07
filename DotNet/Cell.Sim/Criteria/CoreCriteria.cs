namespace Cell.Sim.Criteria
{
    /// <summary>Organism death: all neurons dead (if the fixture had any).</summary>
    [DeathCriterion(1)]
    public sealed class AllNeuronsDead : IDeathCriterion
    {
        public string Check(World w) => w.Count0Role(Role.Neuron) > 0 && w.CountRole(Role.Neuron) == 0 ? "all neurons dead" : null;
    }

    /// <summary>Organism death: all pump (heart muscle) cells dead (if the fixture had any).</summary>
    [DeathCriterion(2)]
    public sealed class AllPumpsDead : IDeathCriterion
    {
        public string Check(World w) => w.Count0Role(Role.Pump) > 0 && w.CountRole(Role.Pump) == 0 ? "all heart muscle dead" : null;
    }

    /// <summary>Organism death: living rule-evaluating cells below Budget.MinLivingPermille of tick 0.</summary>
    [DeathCriterion(3)]
    public sealed class LivingBelowShare : IDeathCriterion
    {
        public string Check(World w)
        {
            long start = 0; for (int t = 0; t < w.Ledger.Count0.Length; t++) start += w.Ledger.Count0[t];
            start -= w.Count0Role(Role.Light);
            if (start <= 0) return null;
            long now = w.Live - w.CountRole(Role.Light);
            return now * 1000 < start * Budget.MinLivingPermille ? "living cells below " + Budget.MinLivingPermille + " permille" : null;
        }
    }

    /// <summary>LC18, Life world only: an essential organ is gone for good. The Life world starts as one cell, so the tick-0
    /// criteria above never apply there. Here an organ (neurons: control; heart muscle: circulation; kidney tubules: excretion
    /// and water; alveolar cells: gas exchange; liver: fuel supply) counts once it has had a living cell, and its loss is
    /// irreversible once the germ layers that could rebuild it have ended (no adult cell type makes these).</summary>
    [DeathCriterion(4)]
    public sealed class LifeEssentialOrganLost : IDeathCriterion
    {
        public string Check(World w)
        {
            if (w.Graph != Graph.Life) return null;
            if (w.Live == 0) return "no living cells";
            if (w.CountByType[Budget.TEctoderm] + w.CountByType[Budget.TMesoderm] + w.CountByType[Budget.TEndoderm] > 0) return null;
            if (Lost(w, Role.Neuron)) return "all neurons dead";
            if (Lost(w, Role.Pump)) return "all heart muscle dead";
            if (LostType(w, Budget.TKidneyTubule)) return "kidney failure: all kidney tubule cells dead";
            if (LostType(w, Budget.TAlveolar)) return "lung failure: all alveolar cells dead";
            if (LostType(w, Budget.TLiverCell)) return "liver failure: all liver cells dead";
            return null;
        }

        static bool LostType(World w, int t)
        {
            var L = w.Ledger;
            return w.CountByType[t] == 0 && L.Count0[t] + L.Births[t] + L.BurstBirths[t] + L.DiffIn[t] > 0;
        }

        static bool Lost(World w, Role r)
        {
            if (w.CountRole(r) > 0) return false;
            var L = w.Ledger;
            for (int t = 0; t < L.Count0.Length; t++)
                if (w.HasRole(t, r) && L.Count0[t] + L.Births[t] + L.BurstBirths[t] + L.DiffIn[t] > 0) return true;
            return false;
        }
    }
}
