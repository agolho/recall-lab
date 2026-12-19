namespace RecallLab.Engine
{
    /// <summary>
    /// The determinism reference. A fixed run of rounds is chained into a ledger; its head hash is pinned here.
    /// Any change to the RNG, strips, pays or engine logic changes the hash, and every platform
    /// (editor, Windows, WebGL, plain .NET) must produce the same one.
    /// </summary>
    public static class Golden
    {
        public const int Rounds = 100_000;
        public const string LedgerHead = "2ebf3fc87aea0a333c0342004f477fe0f1bbd54dbc2def6902a16738206cc420";

        public static ulong SeedFor(long i) => (ulong)i * 0x9E3779B97F4A7C15UL + 12345;

        /// <summary>Play the reference run; returns the ledger (balance carries from round to round).</summary>
        public static Ledger Run(int rounds = Rounds)
        {
            var ledger = new Ledger();
            long bal = 100_000;
            for (long i = 0; i < rounds; i++)
            {
                var r = SlotEngine.Play(SeedFor(i), 20, bal);
                ledger.Append(r);
                bal = r.BalanceAfter;
            }
            return ledger;
        }
    }
}
