using System;

namespace RecallLab.Engine
{
    /// <summary>
    /// Deterministic random source: xoshiro128** seeded through SplitMix64.
    /// The same seed always yields the same sequence on every platform, which is what makes
    /// a round reproducible from (seed, bet) alone. Integer-only: no floating point anywhere
    /// in the outcome path.
    /// </summary>
    public sealed class Rng
    {
        uint _s0, _s1, _s2, _s3;

        /// <summary>How many 32-bit values have been drawn so far (shown in recall's info panel).</summary>
        public int Draws { get; private set; }

        public Rng(ulong seed)
        {
            ulong x = seed;
            ulong a = SplitMix(ref x), b = SplitMix(ref x);
            _s0 = (uint)a; _s1 = (uint)(a >> 32); _s2 = (uint)b; _s3 = (uint)(b >> 32);
            if ((_s0 | _s1 | _s2 | _s3) == 0) _s0 = 1;
        }

        static ulong SplitMix(ref ulong x)
        {
            ulong z = x += 0x9E3779B97F4A7C15UL;
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        static uint Rotl(uint x, int k) => (x << k) | (x >> (32 - k));

        public uint NextUInt()
        {
            uint result = Rotl(_s1 * 5, 7) * 9;
            uint t = _s1 << 9;
            _s2 ^= _s0; _s3 ^= _s1; _s1 ^= _s2; _s0 ^= _s3;
            _s2 ^= t;
            _s3 = Rotl(_s3, 11);
            Draws++;
            return result;
        }

        /// <summary>Unbiased integer in [0, n) by rejection (no modulo bias).</summary>
        public int Below(int n)
        {
            if (n <= 0) throw new ArgumentOutOfRangeException(nameof(n));
            uint bound = (uint)n;
            uint threshold = (uint)(-(int)bound) % bound; // 2^32 mod n
            while (true)
            {
                uint r = NextUInt();
                if (r >= threshold) return (int)(r % bound);
            }
        }

        /// <summary>Pick an index from integer weights.</summary>
        public int Weighted(int[] weights, int total)
        {
            int r = Below(total);
            for (int i = 0; i < weights.Length; i++)
            {
                if (r < weights[i]) return i;
                r -= weights[i];
            }
            return weights.Length - 1;
        }
    }
}
