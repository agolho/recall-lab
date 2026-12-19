using System;
using System.Diagnostics;
using System.Threading.Tasks;
using RecallLab.Engine;

// Usage: EngineCheck [rtp N] [det N]
static class Program
{
    static int Main(string[] args)
    {
        long rtpRounds = 10_000_000, detRounds = 100_000;
        for (int i = 0; i + 1 < args.Length; i += 2)
        {
            if (args[i] == "rtp") rtpRounds = long.Parse(args[i + 1]);
            if (args[i] == "det") detRounds = long.Parse(args[i + 1]);
        }
        int failures = Checks.Run();
        failures += Determinism(detRounds);
        if (rtpRounds > 0) Rtp(rtpRounds);
        Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : $"{failures} CHECK(S) FAILED");
        return failures == 0 ? 0 : 1;
    }

    static int Determinism(long n)
    {
        var sw = Stopwatch.StartNew();
        var ledger = new Ledger();
        long bal = 100_000;
        int mismatches = 0;
        for (long i = 0; i < n; i++)
        {
            ulong seed = Golden.SeedFor(i);
            var a = SlotEngine.Play(seed, 20, bal);
            var b = SlotEngine.Play(seed, 20, bal);
            if (a.Canonical() != b.Canonical()) mismatches++;
            ledger.Append(a);
            bal = a.BalanceAfter;
        }
        int bad = ledger.VerifyAll();
        Console.WriteLine($"determinism: {n:N0} rounds played twice, {mismatches} mismatches; ledger verify first bad = {bad}; head {ledger.Head}  ({sw.Elapsed.TotalSeconds:F1}s)");
        bool golden = n != Golden.Rounds || ledger.Head == Golden.LedgerHead;
        if (n == Golden.Rounds) Console.WriteLine(golden ? "golden ledger head matches" : $"GOLDEN MISMATCH: expected {Golden.LedgerHead}");
        return (mismatches == 0 && bad == -1 && golden) ? 0 : 1;
    }

    static void Rtp(long n)
    {
        var sw = Stopwatch.StartNew();
        int workers = Environment.ProcessorCount;
        var parts = new Stats[workers];
        Parallel.For(0, workers, w =>
        {
            var s = new Stats();
            for (long i = w; i < n; i += workers)
            {
                var r = SlotEngine.Play((ulong)i * 0xD1B54A32D192ED03UL + 7, 20, 0);
                s.Add(r);
            }
            parts[w] = s;
        });
        var t = new Stats();
        foreach (var p in parts) t.Merge(p);
        t.Print(n, sw.Elapsed.TotalSeconds);
    }
}

sealed class Stats
{
    public long Bet, Win, Base, Free, Hold, Hits, FsTriggers, HoldTriggers, Grands, Cascades, Expands, Retriggers, MaxWin;
    public void Add(Round r)
    {
        Bet += r.Bet; Win += r.Win; if (r.Win > 0) Hits++; if (r.Win > MaxWin) MaxWin = r.Win;
        bool inFree = false;
        foreach (var e in r.Events)
        {
            switch (e.Kind)
            {
                case EvKind.SpinStart: inFree = e.A == 1; break;
                case EvKind.SpinEnd: if (inFree) Free += e.D; else Base += e.D; break;
                case EvKind.HoldEnd: Hold += e.D; HoldTriggers++; if (e.A == 1) Grands++; break;
                case EvKind.FreeSpinsAwarded: if (e.B == 0) FsTriggers++; else Retriggers++; break;
                case EvKind.Cascade: Cascades++; break;
                case EvKind.WildExpand: Expands++; break;
            }
        }
    }
    public void Merge(Stats o)
    {
        Bet += o.Bet; Win += o.Win; Base += o.Base; Free += o.Free; Hold += o.Hold; Hits += o.Hits;
        FsTriggers += o.FsTriggers; HoldTriggers += o.HoldTriggers; Grands += o.Grands; Cascades += o.Cascades;
        Expands += o.Expands; Retriggers += o.Retriggers; MaxWin = Math.Max(MaxWin, o.MaxWin);
    }
    public void Print(long n, double secs)
    {
        double b = Bet;
        Console.WriteLine($"RTP over {n:N0} rounds ({secs:F1}s): {100.0 * Win / b:F2}%");
        Console.WriteLine($"  base {100.0 * Base / b:F2}%  free spins {100.0 * Free / b:F2}%  hold&spin {100.0 * Hold / b:F2}%");
        Console.WriteLine($"  hit rate 1 in {(double)n / Hits:F2}; free spins 1 in {(double)n / Math.Max(1, FsTriggers):F0} (retriggers {Retriggers:N0}); hold&spin 1 in {(double)n / Math.Max(1, HoldTriggers):F0} (grands {Grands:N0})");
        Console.WriteLine($"  cascades per round {(double)Cascades / n:F3}; wild expansions per round {(double)Expands / n:F3}; max win {MaxWin / 20}x bet");
    }
}
