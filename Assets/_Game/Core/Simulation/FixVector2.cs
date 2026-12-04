using System;

namespace Game.Core.Simulation
{
    /// <summary>2D position or velocity in fixed-point. Immutable, like <see cref="Fix64"/>.</summary>
    public readonly struct FixVector2 : IEquatable<FixVector2>
    {
        public static readonly FixVector2 Zero = new FixVector2(Fix64.Zero, Fix64.Zero);

        public readonly Fix64 X;
        public readonly Fix64 Y;

        public FixVector2(Fix64 x, Fix64 y)
        {
            X = x;
            Y = y;
        }

        public static FixVector2 operator +(FixVector2 a, FixVector2 b) => new FixVector2(a.X + b.X, a.Y + b.Y);
        public static FixVector2 operator -(FixVector2 a, FixVector2 b) => new FixVector2(a.X - b.X, a.Y - b.Y);
        public static FixVector2 operator -(FixVector2 a) => new FixVector2(-a.X, -a.Y);
        public static FixVector2 operator *(FixVector2 v, Fix64 s) => new FixVector2(v.X * s, v.Y * s);
        public static FixVector2 operator *(Fix64 s, FixVector2 v) => v * s;
        public static FixVector2 operator /(FixVector2 v, Fix64 s) => new FixVector2(v.X / s, v.Y / s);

        public static Fix64 Dot(FixVector2 a, FixVector2 b) => a.X * b.X + a.Y * b.Y;

        public Fix64 SqrMagnitude => X * X + Y * Y;

        public Fix64 Magnitude => Fix64.Sqrt(SqrMagnitude);

        /// <summary>Unit-length copy, or zero if this vector is zero.</summary>
        public FixVector2 Normalized
        {
            get
            {
                Fix64 length = Magnitude;
                return length == Fix64.Zero ? Zero : this / length;
            }
        }

        public static Fix64 Distance(FixVector2 a, FixVector2 b) => (a - b).Magnitude;

        public static bool operator ==(FixVector2 a, FixVector2 b) => a.Equals(b);
        public static bool operator !=(FixVector2 a, FixVector2 b) => !a.Equals(b);

        public bool Equals(FixVector2 other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is FixVector2 other && Equals(other);
        public override int GetHashCode() => unchecked(X.GetHashCode() * 397 ^ Y.GetHashCode());
        public override string ToString() => $"({X}, {Y})";
    }
}
