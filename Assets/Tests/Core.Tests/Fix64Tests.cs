using System;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class Fix64Tests
    {
        [Test]
        public void FromInt_StoresValueShiftedBy16Bits()
        {
            Assert.AreEqual(3L * 65536, Fix64.FromInt(3).RawValue);
            Assert.AreEqual(-3L * 65536, Fix64.FromInt(-3).RawValue);
        }

        [Test]
        public void Addition_And_Subtraction_AreExact()
        {
            Assert.AreEqual(Fix64.FromInt(7), Fix64.FromInt(3) + 4);
            Assert.AreEqual(Fix64.FromInt(-1), Fix64.FromInt(3) - 4);
            Assert.AreEqual(Fix64.FromInt(-5), -Fix64.FromInt(5));
        }

        [Test]
        public void Multiplication_OfFractions_IsExact()
        {
            Assert.AreEqual(Fix64.FromRatio(3, 2), Fix64.Half * 3);
            Assert.AreEqual(Fix64.FromRatio(1, 4), Fix64.Half * Fix64.Half);
            Assert.AreEqual(Fix64.FromRatio(-3, 2), Fix64.Half * -3);
        }

        [Test]
        public void Multiplication_OfLargeValues_DoesNotOverflow()
        {
            // A squared distance across a 30,000-unit map must still fit.
            Fix64 distance = 30000;
            Assert.AreEqual(Fix64.FromInt(900000000), distance * distance);
        }

        [Test]
        public void Division_ProducesExpectedFraction()
        {
            Assert.AreEqual(Fix64.FromRatio(7, 2), Fix64.FromInt(7) / 2);
            Assert.AreEqual(Fix64.FromRatio(-7, 2), Fix64.FromInt(-7) / 2);
        }

        [Test]
        public void Division_ByZero_Throws()
        {
            Assert.Throws<DivideByZeroException>(() => { var _ = Fix64.One / Fix64.Zero; });
            Assert.Throws<DivideByZeroException>(() => Fix64.FromRatio(1, 0));
        }

        [Test]
        public void FromRatio_OneThird_IsTruncatedRawValue()
        {
            Assert.AreEqual(65536L / 3, Fix64.FromRatio(1, 3).RawValue);
        }

        [Test]
        public void FloorCeilRound_HandleNegativeValues()
        {
            Fix64 minusOneAndHalf = Fix64.FromRatio(-3, 2);
            Assert.AreEqual(-2, minusOneAndHalf.FloorToInt());
            Assert.AreEqual(-1, minusOneAndHalf.CeilToInt());
            Assert.AreEqual(-1, minusOneAndHalf.RoundToInt());

            Assert.AreEqual(3, Fix64.FromRatio(5, 2).RoundToInt());
            Assert.AreEqual(-2, Fix64.FromRatio(-5, 2).RoundToInt());
            Assert.AreEqual(4, Fix64.FromInt(4).CeilToInt());
        }

        [Test]
        public void Comparisons_And_MinMaxClamp_Work()
        {
            Fix64 a = Fix64.FromRatio(1, 3);
            Fix64 b = Fix64.Half;
            Assert.IsTrue(a < b);
            Assert.IsTrue(b >= a);
            Assert.AreEqual(a, Fix64.Min(a, b));
            Assert.AreEqual(b, Fix64.Max(a, b));
            Assert.AreEqual(Fix64.One, Fix64.Clamp(5, Fix64.Zero, Fix64.One));
            Assert.AreEqual(Fix64.FromInt(2), Fix64.Abs(-2));
        }

        [Test]
        public void ToString_UsesFourDecimalsAndNoCultureSeparators()
        {
            Assert.AreEqual("-1.5000", Fix64.FromRatio(-3, 2).ToString());
            Assert.AreEqual("0.3333", Fix64.FromRatio(1, 3).ToString());
            Assert.AreEqual("42.0000", Fix64.FromInt(42).ToString());
        }
            [Test]
        public void Sqrt_IsExactForSquares_AndFloorsOthers()
        {
            Assert.AreEqual(Fix64.Zero, Fix64.Sqrt(Fix64.Zero));
            Assert.AreEqual(Fix64.FromInt(2), Fix64.Sqrt(4));
            Assert.AreEqual(Fix64.Half, Fix64.Sqrt(Fix64.FromRatio(1, 4)));
            Assert.AreEqual(Fix64.FromInt(30000), Fix64.Sqrt(900000000));
            Assert.AreEqual(92681L, Fix64.Sqrt(2).RawValue); // sqrt(2) * 65536 = 92681.9
        }

        [Test]
        public void Sqrt_OfNegative_Throws()
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Fix64.Sqrt(-1));
        }
    }
}
