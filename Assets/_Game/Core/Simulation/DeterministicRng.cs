using System;

namespace Game.Core.Simulation
{
    /// <summary>
    /// Seeded random number generator (PCG32). Every machine given the same seed produces the same sequence.
    /// </summary>
    /// <remarks>
    /// Why not System.Random or UnityEngine.Random: their algorithms aren't guaranteed to stay the same across
    /// .NET versions and platforms, and UnityEngine.Random is shared global state that anything can advance.
    /// The simulation owns one instance, so only simulation code ever draws from it.
    /// PCG32 is small, fast and well studied: https://www.pcg-random.org
    /// </remarks>
    public sealed class DeterministicRng
    {
        private const ulong Multiplier = 6364136223846793005UL;
        private const ulong DefaultStream = 1442695040888963407UL;

        private ulong _state;
        private readonly ulong _increment;

        public DeterministicRng(ulong seed) : this(seed, DefaultStream)
        {
        }

        /// <param name="stream">Different streams give independent sequences for the same seed.</param>
        public DeterministicRng(ulong seed, ulong stream)
        {
            // Matches the reference pcg32_srandom_r, so our output can be checked against published values.
            unchecked
            {
                _state = 0;
                _increment = (stream << 1) | 1;
                NextUInt();
                _state += seed;
                NextUInt();
            }
        }

        public uint NextUInt()
        {
            unchecked
            {
                ulong oldState = _state;
                _state = oldState * Multiplier + _increment;
                uint xorShifted = (uint)(((oldState >> 18) ^ oldState) >> 27);
                int rotation = (int)(oldState >> 59);
                return (xorShifted >> rotation) | (xorShifted << (-rotation & 31));
            }
        }

        public ulong NextULong() => ((ulong)NextUInt() << 32) | NextUInt();

        /// <summary>Uniform value in [0, bound).</summary>
        public ulong NextULong(ulong bound)
        {
            if (bound == 0) throw new ArgumentOutOfRangeException(nameof(bound), "bound must be greater than 0.");

            // Rejection sampling: plain `% bound` would favour small numbers slightly. Values below the
            // threshold are thrown away so every result is equally likely.
            ulong threshold = unchecked(0UL - bound) % bound;
            while (true)
            {
                ulong value = NextULong();
                if (value >= threshold) return value % bound;
            }
        }

        /// <summary>Uniform integer in [minInclusive, maxExclusive).</summary>
        public int NextInt(int minInclusive, int maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                throw new ArgumentException("maxExclusive must be greater than minInclusive.");

            ulong range = (ulong)((long)maxExclusive - minInclusive);
            return (int)(minInclusive + (long)NextULong(range));
        }

        /// <summary>Uniform fixed-point value in [minInclusive, maxExclusive), at full 1/65536 resolution.</summary>
        public Fix64 NextFix64(Fix64 minInclusive, Fix64 maxExclusive)
        {
            if (maxExclusive <= minInclusive)
                throw new ArgumentException("maxExclusive must be greater than minInclusive.");

            ulong range = unchecked((ulong)(maxExclusive.RawValue - minInclusive.RawValue));
            return Fix64.FromRaw(unchecked(minInclusive.RawValue + (long)NextULong(range)));
        }

        public bool NextBool() => (NextUInt() & 1) == 1;
    }
}
