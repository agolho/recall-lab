using System;
using System.Linq;
using RecallLab.Engine;

/// Unit checks for the engine (mirrored as Unity EditMode tests in the project).
static class Checks
{
    static int _fail;
    static void Expect(bool ok, string what) { if (!ok) { _fail++; Console.WriteLine("  FAIL: " + what); } }

    public static int Run()
    {
        _fail = 0;
        // RNG: fixed seed gives a fixed sequence; Below stays in range.
        var r1 = new Rng(42); var r2 = new Rng(42);
        Expect(Enumerable.Range(0, 1000).All(_ => r1.NextUInt() == r2.NextUInt()), "rng repeatable");
        var r3 = new Rng(7);
        Expect(Enumerable.Range(0, 100000).All(_ => { int v = r3.Below(37); return v >= 0 && v < 37; }), "rng Below in range");

        // Strips are fixed: same contents every build.
        Expect(GameDef.BaseStrips.Length == 5 && GameDef.FreeStrips.Length == 5, "five strips");
        Expect(!GameDef.BaseStrips[0].Contains(Sym.Wild) && !GameDef.BaseStrips[4].Contains(Sym.Wild), "no wilds on reels 1 and 5");
        Expect(GameDef.FreeStrips.All(s => !s.Contains(Sym.Coin)), "no coins in free spins");
        Expect(GameDef.Paylines.Length == GameDef.Lines && GameDef.Paylines.Distinct(new LineCmp()).Count() == GameDef.Lines, "20 distinct lines");

        // Round invariants over many seeds.
        for (ulong s = 1; s < 20000; s++)
        {
            var round = SlotEngine.Play(s, 40, 1000);
            var ev = round.Events;
            if (ev[0].Kind != EvKind.RoundStart || ev[^1].Kind != EvKind.RoundEnd) { Expect(false, $"bracketed events, seed {s}"); break; }
            long sumWins = ev.Where(e => e.Kind == EvKind.SpinEnd || e.Kind == EvKind.HoldEnd).Sum(e => e.D);
            if (sumWins != round.Win) { Expect(false, $"win equals the sum of its parts, seed {s}"); break; }
            long lines = 0, spinEnds = 0;
            foreach (var e in ev)
            {
                if (e.Kind == EvKind.LineWin || e.Kind == EvKind.ScatterWin) lines += e.D;
                if (e.Kind == EvKind.SpinEnd) spinEnds += e.D;
            }
            if (lines != spinEnds) { Expect(false, $"spin wins equal line + scatter wins, seed {s}"); break; }
            if (round.BalanceAfter != 1000 - 40 + round.Win) { Expect(false, $"balance, seed {s}"); break; }
            foreach (var g in ev.Where(e => e.Kind == EvKind.Grid))
                if (g.Data.Length != 15) { Expect(false, "grid size"); break; }
        }

        // Bad bets are refused.
        Expect(Throws(() => SlotEngine.Play(1, 0, 0)), "zero bet refused");
        Expect(Throws(() => SlotEngine.Play(1, 15, 0)), "bet not a multiple of 20 refused");

        // Tampering: change one stored event and both the replay check and the chain check catch it.
        var ledger = new Ledger();
        for (ulong s = 100; s < 110; s++) ledger.Append(SlotEngine.Play(s, 20, 500));
        Expect(ledger.VerifyAll() == -1, "clean ledger verifies");
        var victim = ledger.Entries[4].Round;
        var winEv = victim.Events.Last();
        winEv.D += 1000;                                // pretend the round paid more
        var v = ledger.Verify(4);
        Expect(!v.ReplayMatches && !v.ChainIntact, "tampered round detected: " + v);
        winEv.D -= 1000;
        Expect(ledger.VerifyAll() == -1, "restored ledger verifies again");

        // A feature-rich round exists in the first seeds (so recall has something to show).
        bool fs = false, hold = false, casc = false;
        for (ulong s = 1; s < 200000 && !(fs && hold && casc); s++)
        {
            var round = SlotEngine.Play(s, 20, 0);
            foreach (var e in round.Events)
            {
                fs |= e.Kind == EvKind.FreeSpinsAwarded; hold |= e.Kind == EvKind.HoldStart; casc |= e.Kind == EvKind.Cascade;
            }
        }
        Expect(fs && hold && casc, "free spins, hold&spin and cascades all reachable");

        Console.WriteLine(_fail == 0 ? "unit checks: all passed" : $"unit checks: {_fail} failed");
        return _fail;
    }

    static bool Throws(Action a) { try { a(); return false; } catch (ArgumentException) { return true; } }

    sealed class LineCmp : System.Collections.Generic.IEqualityComparer<int[]>
    {
        public bool Equals(int[] a, int[] b) => a.SequenceEqual(b);
        public int GetHashCode(int[] a) => a.Aggregate(17, (h, v) => h * 31 + v);
    }
}
