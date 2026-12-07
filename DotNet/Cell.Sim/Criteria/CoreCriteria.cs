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
}
