using System;
using System.Collections.Generic;

namespace RecallLab.Engine
{
    public enum Sym : byte
    {
        Wild, Scatter, Coin,
        Microscope, Flask, Potion, Tome,          // high
        Ruby, Emerald, Sapphire, Amber,        // low
    }

    /// <summary>
    /// All the game's maths in one place: reel strips, paylines, pays and feature tables.
    /// Pure data, so the presentation, the recall and the RTP simulation read the very same numbers.
    /// </summary>
    public static class GameDef
    {
        public const int Reels = 5, Rows = 3, Lines = 20;
        public const int MinBetPerLine = 1;

        public const int FreeSpinsScatterMin = 3;
        public static readonly int[] FreeSpinsAward = { 0, 0, 0, 8, 12, 15 };   // by scatter count
        public const int FreeSpinsRetrigger = 5;
        public static readonly int[] FreeSpinCascadeMultiplier = { 1, 2, 3, 5 }; // capped at the last
        public static readonly int[] ScatterPay = { 0, 0, 0, 2, 10, 50 };        // × total bet

        public const int HoldSpinCoinsMin = 6;
        public const int HoldSpinRespins = 3;
        public const int HoldSpinCoinChancePerMille = 82;                          // each empty cell, each respin
        public static readonly int[] CoinValues = { 1, 2, 3, 5, 10, 25, 50, 100 };  // × total bet
        public static readonly int[] CoinWeights = { 400, 260, 150, 90, 60, 25, 10, 5 };
        public static readonly int CoinWeightTotal = Sum(CoinWeights);
        public const int GrandBonus = 1000;                                        // × total bet, all 15 filled

        /// <summary>Line pays in line-bet multiples, for 3, 4 and 5 of a kind.</summary>
        public static readonly Dictionary<Sym, int[]> Pays = new()
        {
            { Sym.Wild,     new[] { 0, 0, 0,  50, 240, 1200 } },
            { Sym.Microscope,    new[] { 0, 0, 0,  40, 200, 800 } },
            { Sym.Flask,  new[] { 0, 0, 0,  30, 150, 500 } },
            { Sym.Potion,   new[] { 0, 0, 0,  20, 100, 300 } },
            { Sym.Tome,     new[] { 0, 0, 0,  16,  80, 240 } },
            { Sym.Ruby,     new[] { 0, 0, 0,  10,  40, 160 } },
            { Sym.Emerald,  new[] { 0, 0, 0,   8,  30, 120 } },
            { Sym.Sapphire, new[] { 0, 0, 0,   6,  20, 100 } },
            { Sym.Amber,    new[] { 0, 0, 0,   4,  16,  80 } },
        };

        /// <summary>Row index (0 = top) on each reel, for each of the 20 lines.</summary>
        public static readonly int[][] Paylines =
        {
            new[] {1,1,1,1,1}, new[] {0,0,0,0,0}, new[] {2,2,2,2,2}, new[] {0,1,2,1,0},
            new[] {2,1,0,1,2}, new[] {0,0,1,2,2}, new[] {2,2,1,0,0}, new[] {1,0,0,0,1},
            new[] {1,2,2,2,1}, new[] {0,1,1,1,0}, new[] {2,1,1,1,2}, new[] {1,0,1,2,1},
            new[] {1,2,1,0,1}, new[] {0,1,0,1,0}, new[] {2,1,2,1,2}, new[] {1,1,0,1,1},
            new[] {1,1,2,1,1}, new[] {0,2,0,2,0}, new[] {2,0,2,0,2}, new[] {0,2,2,2,0},
        };

        // Symbol counts per reel (Wild, Scatter, Coin, Microscope, Flask, Potion, Tome, Ruby, Emerald, Sapphire, Amber).
        static readonly int[][] BaseCounts =
        {
            new[] {0, 2, 6, 3, 4, 4, 5, 7, 7, 8, 8},
            new[] {1, 1, 6, 3, 4, 4, 5, 7, 7, 8, 8},
            new[] {1, 2, 6, 3, 4, 4, 5, 7, 7, 8, 8},
            new[] {1, 1, 6, 3, 4, 4, 5, 7, 7, 8, 8},
            new[] {0, 2, 6, 3, 4, 4, 5, 7, 7, 8, 8},
        };
        static readonly int[][] FreeCounts =
        {
            new[] {0, 1, 0, 4, 4, 5, 5, 7, 7, 7, 7},
            new[] {2, 1, 0, 4, 4, 5, 5, 7, 7, 7, 7},
            new[] {2, 1, 0, 4, 4, 5, 5, 7, 7, 7, 7},
            new[] {2, 1, 0, 4, 4, 5, 5, 7, 7, 7, 7},
            new[] {0, 1, 0, 4, 4, 5, 5, 7, 7, 7, 7},
        };

        public static readonly Sym[][] BaseStrips = BuildStrips(BaseCounts, 0xBA5E);
        public static readonly Sym[][] FreeStrips = BuildStrips(FreeCounts, 0xF4EE);

        /// <summary>Fixed strips: counts spread by a fixed-seed shuffle, so the strips never change between builds.</summary>
        static Sym[][] BuildStrips(int[][] counts, ulong seed)
        {
            var rng = new Rng(seed);
            var strips = new Sym[counts.Length][];
            for (int r = 0; r < counts.Length; r++)
            {
                var list = new List<Sym>();
                for (int s = 0; s < counts[r].Length; s++)
                    for (int n = 0; n < counts[r][s]; n++) list.Add((Sym)s);
                for (int i = list.Count - 1; i > 0; i--)
                {
                    int j = rng.Below(i + 1);
                    (list[i], list[j]) = (list[j], list[i]);
                }
                strips[r] = list.ToArray();
            }
            return strips;
        }

        static int Sum(int[] a) { int t = 0; foreach (var v in a) t += v; return t; }

        public static bool IsPaying(Sym s) => s != Sym.Scatter && s != Sym.Coin;
    }
}
