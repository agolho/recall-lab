using System.Linq;
using NUnit.Framework;
using RecallLab.Engine;

namespace RecallLab.Tests
{
    public class EngineTests
    {
        [Test]
        public void Rng_SameSeedSameSequence()
        {
            var a = new Rng(42); var b = new Rng(42);
            for (int i = 0; i < 1000; i++) Assert.AreEqual(a.NextUInt(), b.NextUInt());
        }

        [Test]
        public void Rng_BelowStaysInRange()
        {
            var r = new Rng(7);
            for (int i = 0; i < 100000; i++) Assert.That(r.Below(37), Is.InRange(0, 36));
        }

        [Test]
        public void Strips_FollowTheRules()
        {
            Assert.IsFalse(GameDef.BaseStrips[0].Contains(Sym.Wild));
            Assert.IsFalse(GameDef.BaseStrips[4].Contains(Sym.Wild));
            Assert.IsTrue(GameDef.FreeStrips.All(s => !s.Contains(Sym.Coin)));
        }

        [Test]
        public void Round_WinIsTheSumOfItsParts()
        {
            for (ulong s = 1; s < 5000; s++)
            {
                var r = SlotEngine.Play(s, 40, 1000);
                long parts = r.Events.Where(e => e.Kind == EvKind.SpinEnd || e.Kind == EvKind.HoldEnd).Sum(e => e.D);
                Assert.AreEqual(r.Win, parts, $"seed {s}");
                Assert.AreEqual(1000 - 40 + r.Win, r.BalanceAfter, $"seed {s}");
                Assert.AreEqual(EvKind.RoundStart, r.Events[0].Kind);
                Assert.AreEqual(EvKind.RoundEnd, r.Events[r.Events.Count - 1].Kind);
            }
        }

        [Test]
        public void Bet_MustBeAMultipleOfTheLines()
        {
            Assert.Throws<System.ArgumentException>(() => SlotEngine.Play(1, 0, 0));
            Assert.Throws<System.ArgumentException>(() => SlotEngine.Play(1, 15, 0));
        }

        [Test]
        public void Verify_CatchesATamperedRound()
        {
            var ledger = new Ledger();
            for (ulong s = 100; s < 110; s++) ledger.Append(SlotEngine.Play(s, 20, 500));
            Assert.AreEqual(-1, ledger.VerifyAll());

            var end = ledger.Entries[4].Round.Events.Last();
            end.D += 1000;
            var v = ledger.Verify(4);
            Assert.IsFalse(v.ReplayMatches);
            Assert.IsFalse(v.ChainIntact);
            end.D -= 1000;
            Assert.AreEqual(-1, ledger.VerifyAll());
        }

        [Test]
        public void Determinism_100kRounds_MatchTheGoldenLedger()
        {
            var ledger = Golden.Run();
            Assert.AreEqual(Golden.LedgerHead, ledger.Head);
        }
    }
}
