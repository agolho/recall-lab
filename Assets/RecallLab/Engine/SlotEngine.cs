using System;
using System.Collections.Generic;

namespace RecallLab.Engine
{
    /// <summary>
    /// Plays one whole round (base spin, cascades, free spins, hold-and-spin) from a seed and a bet,
    /// and returns it as data. No Unity, no clock, no floating point: the same inputs always give the
    /// same events, which is what lets recall replay and Verify re-check any round.
    /// </summary>
    public static class SlotEngine
    {
        const int Cells = GameDef.Reels * GameDef.Rows;
        const int MaxCascades = 64;

        public static Round Play(ulong seed, long totalBet, long balanceBefore)
        {
            if (totalBet <= 0 || totalBet % GameDef.Lines != 0)
                throw new ArgumentException($"Total bet must be a positive multiple of {GameDef.Lines}", nameof(totalBet));

            var rng = new Rng(seed);
            var ev = new List<Ev>();
            long lineBet = totalBet / GameDef.Lines;
            long total = 0;

            ev.Add(new Ev(EvKind.RoundStart, totalBet, balanceBefore));

            // Base spin.
            var grid = new Sym[Cells];
            total += Spin(rng, ev, GameDef.BaseStrips, grid, lineBet, totalBet, free: false, freeNo: 0, freeLeft: 0);

            int coins = Count(grid, Sym.Coin);
            int scatters = Count(grid, Sym.Scatter);

            // Hold and spin, from the coins on the base game's final window.
            if (coins >= GameDef.HoldSpinCoinsMin)
                total += HoldAndSpin(rng, ev, grid, totalBet);

            // Free spins.
            if (scatters >= GameDef.FreeSpinsScatterMin)
            {
                int left = GameDef.FreeSpinsAward[Math.Min(scatters, 5)];
                ev.Add(new Ev(EvKind.FreeSpinsAwarded, left, 0));
                int n = 0;
                while (left > 0)
                {
                    n++; left--;
                    var fg = new Sym[Cells];
                    total += Spin(rng, ev, GameDef.FreeStrips, fg, lineBet, totalBet, free: true, freeNo: n, freeLeft: left);
                    int s = Count(fg, Sym.Scatter);
                    if (s >= GameDef.FreeSpinsScatterMin)
                    {
                        left += GameDef.FreeSpinsRetrigger;
                        ev.Add(new Ev(EvKind.FreeSpinsAwarded, GameDef.FreeSpinsRetrigger, 1));
                    }
                }
            }

            long after = balanceBefore - totalBet + total;
            ev.Add(new Ev(EvKind.RoundEnd, 0, after, 0, total));
            return new Round(seed, totalBet, balanceBefore, ev, total, rng.Draws);
        }

        /// <summary>One spin and all its cascades. Leaves the final window in <paramref name="grid"/>.</summary>
        static long Spin(Rng rng, List<Ev> ev, Sym[][] strips, Sym[] grid, long lineBet, long totalBet, bool free, int freeNo, int freeLeft)
        {
            ev.Add(new Ev(EvKind.SpinStart, free ? 1 : 0, freeNo, freeLeft));

            var stops = new int[GameDef.Reels];
            var top = new int[GameDef.Reels];        // strip index just above the window; refills come from here
            for (int r = 0; r < GameDef.Reels; r++)
            {
                stops[r] = rng.Below(strips[r].Length);
                top[r] = stops[r];
                for (int row = 0; row < GameDef.Rows; row++)
                    grid[r * GameDef.Rows + row] = strips[r][(stops[r] + row) % strips[r].Length];
            }
            ev.Add(new Ev(EvKind.Stops, data: stops));
            ev.Add(new Ev(EvKind.Grid, data: Snapshot(grid)));
            ExpandWilds(ev, grid);

            long spinWin = 0;
            for (int step = 0; step < MaxCascades; step++)
            {
                int mult = free ? GameDef.FreeSpinCascadeMultiplier[Math.Min(step, GameDef.FreeSpinCascadeMultiplier.Length - 1)] : 1;
                if (free && step > 0) ev.Add(new Ev(EvKind.Multiplier, mult));

                var removed = new bool[Cells];
                long stepWin = EvaluateLines(ev, grid, lineBet, mult, removed);
                if (stepWin == 0) break;
                spinWin += stepWin;

                // Cascade: winning symbols go, the rest fall, the strip above refills the gaps.
                var gone = new List<int>();
                for (int i = 0; i < Cells; i++) if (removed[i]) gone.Add(i);
                ev.Add(new Ev(EvKind.Cascade, step + 1, data: gone.ToArray()));
                for (int r = 0; r < GameDef.Reels; r++)
                {
                    var keep = new List<Sym>();
                    for (int row = 0; row < GameDef.Rows; row++)
                        if (!removed[r * GameDef.Rows + row]) keep.Add(grid[r * GameDef.Rows + row]);
                    int k = GameDef.Rows - keep.Count;
                    var col = new Sym[GameDef.Rows];
                    int len = strips[r].Length;
                    for (int i = 0; i < k; i++)
                        col[i] = strips[r][Mod(top[r] - k + i, len)];
                    top[r] = Mod(top[r] - k, len);
                    for (int i = 0; i < keep.Count; i++) col[k + i] = keep[i];
                    for (int row = 0; row < GameDef.Rows; row++) grid[r * GameDef.Rows + row] = col[row];
                }
                ev.Add(new Ev(EvKind.Grid, data: Snapshot(grid)));
                ExpandWilds(ev, grid);
            }

            // Scatters pay anywhere, once per spin, on the final window.
            int sc = Count(grid, Sym.Scatter);
            if (sc >= 3)
            {
                long pay = GameDef.ScatterPay[Math.Min(sc, 5)] * totalBet;
                ev.Add(new Ev(EvKind.ScatterWin, sc, 0, 0, pay));
                spinWin += pay;
            }

            ev.Add(new Ev(EvKind.SpinEnd, d: spinWin));
            return spinWin;
        }

        /// <summary>A wild anywhere on a reel fills that whole reel, overwriting its neighbours.</summary>
        static void ExpandWilds(List<Ev> ev, Sym[] grid)
        {
            for (int r = 0; r < GameDef.Reels; r++)
            {
                bool hasWild = false, allWild = true;
                for (int row = 0; row < GameDef.Rows; row++)
                {
                    bool w = grid[r * GameDef.Rows + row] == Sym.Wild;
                    hasWild |= w; allWild &= w;
                }
                if (!hasWild || allWild) continue;
                for (int row = 0; row < GameDef.Rows; row++) grid[r * GameDef.Rows + row] = Sym.Wild;
                ev.Add(new Ev(EvKind.WildExpand, r));
            }
        }

        /// <summary>Left-to-right line wins; wild substitutes for any paying symbol. Marks the winning cells.</summary>
        static long EvaluateLines(List<Ev> ev, Sym[] grid, long lineBet, int mult, bool[] removed)
        {
            long win = 0;
            for (int l = 0; l < GameDef.Lines; l++)
            {
                var line = GameDef.Paylines[l];
                Sym first = grid[line[0]];
                if (!GameDef.IsPaying(first)) continue;

                // The longest run of wilds from the left, and the run for the first non-wild symbol.
                int wildRun = 0;
                while (wildRun < GameDef.Reels && grid[wildRun * GameDef.Rows + line[wildRun]] == Sym.Wild) wildRun++;

                Sym target = Sym.Wild;
                for (int r = 0; r < GameDef.Reels; r++)
                {
                    var s = grid[r * GameDef.Rows + line[r]];
                    if (s != Sym.Wild) { target = s; break; }
                }
                int run = 0;
                if (target != Sym.Wild && GameDef.IsPaying(target))
                    while (run < GameDef.Reels)
                    {
                        var s = grid[run * GameDef.Rows + line[run]];
                        if (s == target || s == Sym.Wild) run++; else break;
                    }

                long wildPay = wildRun >= 3 ? GameDef.Pays[Sym.Wild][wildRun] : 0;
                long symPay = run >= 3 && GameDef.Pays.TryGetValue(target, out var p) ? p[run] : 0;
                if (wildPay == 0 && symPay == 0) continue;

                Sym paid = wildPay >= symPay ? Sym.Wild : target;
                int count = wildPay >= symPay ? wildRun : run;
                long pay = Math.Max(wildPay, symPay) * lineBet * mult;
                ev.Add(new Ev(EvKind.LineWin, l, (long)paid, count, pay));
                win += pay;
                for (int r = 0; r < count; r++) removed[r * GameDef.Rows + line[r]] = true;
            }
            return win;
        }

        static long HoldAndSpin(Rng rng, List<Ev> ev, Sym[] baseGrid, long totalBet)
        {
            var value = new long[Cells];   // 0 = empty
            var start = new List<int>();
            for (int i = 0; i < Cells; i++)
            {
                if (baseGrid[i] != Sym.Coin) continue;
                value[i] = GameDef.CoinValues[rng.Weighted(GameDef.CoinWeights, GameDef.CoinWeightTotal)];
                start.Add(i); start.Add((int)value[i]);
            }
            ev.Add(new Ev(EvKind.HoldStart, data: start.ToArray()));

            int respins = GameDef.HoldSpinRespins;
            int filled = start.Count / 2;
            while (respins > 0 && filled < Cells)
            {
                respins--;
                var landed = new List<int>();
                for (int i = 0; i < Cells; i++)
                {
                    if (value[i] != 0) continue;
                    if (rng.Below(1000) >= GameDef.HoldSpinCoinChancePerMille) continue;
                    value[i] = GameDef.CoinValues[rng.Weighted(GameDef.CoinWeights, GameDef.CoinWeightTotal)];
                    landed.Add(i); landed.Add((int)value[i]);
                    filled++;
                }
                if (landed.Count > 0) respins = GameDef.HoldSpinRespins;
                if (filled == Cells) respins = 0;
                ev.Add(new Ev(EvKind.HoldRespin, respins, data: landed.ToArray()));
            }

            long sum = 0;
            foreach (var v in value) sum += v;
            bool grand = filled == Cells;
            long win = (sum + (grand ? GameDef.GrandBonus : 0)) * totalBet;
            ev.Add(new Ev(EvKind.HoldEnd, grand ? 1 : 0, 0, 0, win));
            return win;
        }

        static int[] Snapshot(Sym[] grid)
        {
            var a = new int[grid.Length];
            for (int i = 0; i < grid.Length; i++) a[i] = (int)grid[i];
            return a;
        }

        static int Count(Sym[] grid, Sym s)
        {
            int n = 0;
            foreach (var g in grid) if (g == s) n++;
            return n;
        }

        static int Mod(int a, int n) => ((a % n) + n) % n;
    }
}
