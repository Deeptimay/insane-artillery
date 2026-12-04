using System;
using System.Globalization;

namespace Game.Core.Simulation
{
    /// <summary>
    /// Fixed-point number: a 64-bit integer where the low 16 bits are the fraction (value = Raw / 65536).
    /// </summary>
    /// <remarks>
    /// Why not float: float results can differ between CPUs, compilers and optimisation settings, which would
    /// make two players' simulations drift apart online. Integer maths is bit-identical everywhere.
    ///
    /// Why 48.16 instead of 32.32: multiplying two values needs the full product to fit in a long before the
    /// shift. With 16 fraction bits, products stay safe up to about ±2,000,000,000, which covers squared
    /// distances across a large map. Precision is 1/65536 (about 0.000015), plenty for 60 Hz ballistics.
    ///
    /// Rounding: every operation floors towards negative infinity (arithmetic shift), except division, which
    /// truncates towards zero like C# integer division. Both are deterministic, which is what matters.
    ///
    /// There is deliberately no float/double conversion here, so Core can never accidentally depend on one.
    /// Presentation converts with <c>RawValue / (float)Fix64.OneRaw</c>.
    /// </remarks>
    public readonly struct Fix64 : IEquatable<Fix64>, IComparable<Fix64>
    {
        public const int FractionalBits = 16;
        public const long OneRaw = 1L << FractionalBits;
        private const long HalfRaw = OneRaw >> 1;
        private const long FractionMask = OneRaw - 1;

        public static readonly Fix64 Zero = new Fix64(0);
        public static readonly Fix64 One = new Fix64(OneRaw);
        public static readonly Fix64 Half = new Fix64(HalfRaw);
        public static readonly Fix64 MaxValue = new Fix64(long.MaxValue);
        public static readonly Fix64 MinValue = new Fix64(long.MinValue);

        public readonly long RawValue;

        private Fix64(long rawValue)
        {
            RawValue = rawValue;
        }

        public static Fix64 FromRaw(long rawValue) => new Fix64(rawValue);

        public static Fix64 FromInt(int value) => new Fix64((long)value << FractionalBits);

        /// <summary>Exact way to write fractions without float literals, e.g. FromRatio(3, 10) for 0.3.</summary>
        public static Fix64 FromRatio(int numerator, int denominator)
        {
            if (denominator == 0) throw new DivideByZeroException();
            return new Fix64(((long)numerator << FractionalBits) / denominator);
        }

        // Implicit because int -> Fix64 is always exact, so `speed * 2` reads naturally.
        public static implicit operator Fix64(int value) => FromInt(value);

        public static Fix64 operator +(Fix64 a, Fix64 b) => new Fix64(a.RawValue + b.RawValue);
        public static Fix64 operator -(Fix64 a, Fix64 b) => new Fix64(a.RawValue - b.RawValue);
        public static Fix64 operator -(Fix64 a) => new Fix64(-a.RawValue);
        public static Fix64 operator *(Fix64 a, Fix64 b) => new Fix64((a.RawValue * b.RawValue) >> FractionalBits);

        public static Fix64 operator /(Fix64 a, Fix64 b)
        {
            if (b.RawValue == 0) throw new DivideByZeroException();
            return new Fix64((a.RawValue << FractionalBits) / b.RawValue);
        }

        public static bool operator ==(Fix64 a, Fix64 b) => a.RawValue == b.RawValue;
        public static bool operator !=(Fix64 a, Fix64 b) => a.RawValue != b.RawValue;
        public static bool operator <(Fix64 a, Fix64 b) => a.RawValue < b.RawValue;
        public static bool operator >(Fix64 a, Fix64 b) => a.RawValue > b.RawValue;
        public static bool operator <=(Fix64 a, Fix64 b) => a.RawValue <= b.RawValue;
        public static bool operator >=(Fix64 a, Fix64 b) => a.RawValue >= b.RawValue;

        public static Fix64 Abs(Fix64 value) => value.RawValue < 0 ? -value : value;
        public static Fix64 Min(Fix64 a, Fix64 b) => a.RawValue <= b.RawValue ? a : b;
        public static Fix64 Max(Fix64 a, Fix64 b) => a.RawValue >= b.RawValue ? a : b;
        public static Fix64 Clamp(Fix64 value, Fix64 min, Fix64 max) => Max(min, Min(max, value));

        /// <summary>
        /// Square root using only integer operations, rounded down. Valid for values up to about 2,000,000,000.
        /// </summary>
        public static Fix64 Sqrt(Fix64 value)
        {
            if (value.RawValue < 0) throw new ArgumentOutOfRangeException(nameof(value), "Sqrt of a negative number.");
            if (value.RawValue > MaxSqrtRaw) throw new OverflowException("Sqrt input too large.");

            // sqrt(raw / 2^16) * 2^16 == sqrt(raw * 2^16), so take the integer root of the raw value shifted up.
            ulong n = (ulong)value.RawValue << FractionalBits;
            ulong root = 0;
            ulong bit = 1UL << 62;
            while (bit > n) bit >>= 2;

            // Classic digit-by-digit binary square root: exact, branch-simple, no floating point.
            while (bit != 0)
            {
                if (n >= root + bit)
                {
                    n -= root + bit;
                    root = (root >> 1) + bit;
                }
                else
                {
                    root >>= 1;
                }

                bit >>= 2;
            }

            return new Fix64((long)root);
        }

        // Largest raw value that can be shifted up by FractionalBits without overflowing.
        private const long MaxSqrtRaw = long.MaxValue >> FractionalBits;

        public int FloorToInt() => (int)(RawValue >> FractionalBits);
        public int CeilToInt() => (int)((RawValue + FractionMask) >> FractionalBits);

        /// <summary>Rounds halves up (towards positive infinity): 2.5 -> 3, -2.5 -> -2.</summary>
        public int RoundToInt() => (int)((RawValue + HalfRaw) >> FractionalBits);

        public bool Equals(Fix64 other) => RawValue == other.RawValue;
        public override bool Equals(object obj) => obj is Fix64 other && Equals(other);
        public override int GetHashCode() => RawValue.GetHashCode();
        public int CompareTo(Fix64 other) => RawValue.CompareTo(other.RawValue);

        /// <summary>Debug text with 4 decimals, built with integer maths only.</summary>
        public override string ToString()
        {
            bool negative = RawValue < 0;
            ulong abs = negative ? (ulong)(-(RawValue + 1)) + 1 : (ulong)RawValue;
            ulong whole = abs >> FractionalBits;
            ulong decimals = ((abs & FractionMask) * 10000 + HalfRaw) >> FractionalBits;
            if (decimals == 10000)
            {
                whole++;
                decimals = 0;
            }

            return string.Format(CultureInfo.InvariantCulture, "{0}{1}.{2:D4}", negative ? "-" : "", whole, decimals);
        }
    }
}
