using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;

namespace RecallLab.Engine
{
    /// <summary>A finished round: its inputs, every event, the win and the RNG draw count.</summary>
    public sealed class Round
    {
        public readonly ulong Seed;
        public readonly long Bet, BalanceBefore, Win;
        public readonly IReadOnlyList<Ev> Events;
        public readonly int RngDraws;

        public long BalanceAfter => BalanceBefore - Bet + Win;

        public Round(ulong seed, long bet, long balanceBefore, List<Ev> events, long win, int draws)
        {
            Seed = seed; Bet = bet; BalanceBefore = balanceBefore; Events = events; Win = win; RngDraws = draws;
        }

        public string Canonical()
        {
            var sb = new StringBuilder();
            sb.Append("seed=").Append(Seed).Append(";bet=").Append(Bet).Append(";bal=").Append(BalanceBefore).Append('\n');
            foreach (var e in Events) e.AppendCanonical(sb);
            return sb.ToString();
        }
    }

    /// <summary>One entry in the history: the round plus its place in the hash chain.</summary>
    public sealed class LedgerEntry
    {
        public readonly int Number;
        public readonly Round Round;
        public readonly string PrevHash, Hash;

        public LedgerEntry(int number, Round round, string prevHash, string hash)
        {
            Number = number; Round = round; PrevHash = prevHash; Hash = hash;
        }
    }

    /// <summary>
    /// The round history. Each entry's hash covers the previous entry's hash plus this round's canonical
    /// record, so editing any stored round breaks every hash after it.
    /// </summary>
    public sealed class Ledger
    {
        public const string Genesis = "0000000000000000000000000000000000000000000000000000000000000000";
        readonly List<LedgerEntry> _entries = new();
        public IReadOnlyList<LedgerEntry> Entries => _entries;
        public string Head => _entries.Count == 0 ? Genesis : _entries[^1].Hash;

        public LedgerEntry Append(Round round)
        {
            string prev = Head;
            var entry = new LedgerEntry(_entries.Count + 1, round, prev, HashOf(prev, round.Canonical()));
            _entries.Add(entry);
            return entry;
        }

        public static string HashOf(string prevHash, string canonical)
        {
            using var sha = SHA256.Create();
            var bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(prevHash + "\n" + canonical));
            var sb = new StringBuilder(64);
            foreach (var b in bytes) sb.Append(b.ToString("x2"));
            return sb.ToString();
        }

        /// <summary>
        /// Verify one entry: replay the engine from the stored seed and bet, check the replay matches the stored
        /// events, and check the stored hash against its predecessor.
        /// </summary>
        public VerifyResult Verify(int index)
        {
            var e = _entries[index];
            string expectedPrev = index == 0 ? Genesis : _entries[index - 1].Hash;
            var replay = SlotEngine.Play(e.Round.Seed, e.Round.Bet, e.Round.BalanceBefore);
            bool replayMatches = replay.Canonical() == e.Round.Canonical();
            bool chainOk = e.PrevHash == expectedPrev && e.Hash == HashOf(e.PrevHash, e.Round.Canonical());
            return new VerifyResult(replayMatches, chainOk);
        }

        /// <summary>Verify every entry; returns the index of the first bad one, or -1.</summary>
        public int VerifyAll()
        {
            for (int i = 0; i < _entries.Count; i++)
                if (!Verify(i).Ok) return i;
            return -1;
        }
    }

    public readonly struct VerifyResult
    {
        public readonly bool ReplayMatches, ChainIntact;
        public bool Ok => ReplayMatches && ChainIntact;
        public VerifyResult(bool replay, bool chain) { ReplayMatches = replay; ChainIntact = chain; }
        public override string ToString() => Ok ? "Verified" : $"FAILED (replay {(ReplayMatches ? "ok" : "differs")}, chain {(ChainIntact ? "ok" : "broken")})";
    }
}
