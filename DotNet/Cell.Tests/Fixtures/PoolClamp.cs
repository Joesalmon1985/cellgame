using Cell.Sim;

namespace Cell.Tests.Fixtures
{
    /// <summary>TEST-ONLY CLAMP: holds one pool substance at a fixed amount (adding or removing through the labelled
    /// Clamp interface, so the matter ledger still balances). Lets a loop be proved with the other loops replaced.
    /// Lives in Cell.Tests only, so no Cell.Sim fixture (adult, embryo) can use it. Add with world.TestBoundaries.Add.</summary>
    public sealed class PoolClamp : ITestBoundary
    {
        public readonly int Pool, Substance; public readonly long Amount;
        public PoolClamp(int pool, int substance, long amount) { Pool = pool; Substance = substance; Amount = amount; }
        public void Apply(World w)
        {
            long a = w.Amount(Pool, Substance);
            if (a < Amount) w.ExternalIn(Iface.Clamp, Pool, Substance, Amount - a);
            else if (a > Amount) w.ExternalOut(Iface.Clamp, Pool, Substance, a - Amount);
        }
    }

    /// <summary>TEST-ONLY CLAMP of a signal level in a pool (signals are not conserved; no ledger entry).</summary>
    public sealed class SignalClamp : ITestBoundary
    {
        public readonly int Pool, Channel, Level;
        public SignalClamp(int pool, int channel, int level) { Pool = pool; Channel = channel; Level = level; }
        public void Apply(World w) => w.SetSignal(Pool, Channel, Level);
    }
}
