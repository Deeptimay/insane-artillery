using System;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class DeterministicRngTests
    {
        [Test]
        public void MatchesPublishedPcg32ReferenceOutput()
        {
            // Values from the official pcg32-demo (seed 42, stream 54). If these ever change, every saved
            // replay and online match would break, so this test guards the algorithm itself.
            var rng = new DeterministicRng(42, 54);
            uint[] expected = { 0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b, 0xcbed606e };

            foreach (uint value in expected)
                Assert.AreEqual(value, rng.NextUInt());
        }

        [Test]
        public void SameSeed_GivesSameSequence()
        {
            var a = new DeterministicRng(12345);
            var b = new DeterministicRng(12345);

            for (int i = 0; i < 1000; i++)
                Assert.AreEqual(a.NextUInt(), b.NextUInt(), $"Sequences diverged at index {i}");
        }

        [Test]
        public void DifferentSeeds_GiveDifferentSequences()
        {
            var a = new DeterministicRng(1);
            var b = new DeterministicRng(2);

            bool anyDifferent = false;
            for (int i = 0; i < 10; i++)
                anyDifferent |= a.NextUInt() != b.NextUInt();

            Assert.IsTrue(anyDifferent);
        }

        [Test]
        public void NextInt_StaysInRange_AndHitsEveryValue()
        {
            var rng = new DeterministicRng(7);
            var seen = new bool[6];

            for (int i = 0; i < 1000; i++)
            {
                int value = rng.NextInt(-2, 4);
                Assert.That(value, Is.InRange(-2, 3));
                seen[value + 2] = true;
            }

            Assert.That(seen, Is.All.True);
        }

        [Test]
        public void NextInt_HandlesFullIntRange()
        {
            var rng = new DeterministicRng(99);
            for (int i = 0; i < 100; i++)
                rng.NextInt(int.MinValue, int.MaxValue);
        }

        [Test]
        public void NextFix64_StaysInRange()
        {
            var rng = new DeterministicRng(3);
            Fix64 min = Fix64.FromRatio(-1, 2);
            Fix64 max = Fix64.FromInt(2);

            for (int i = 0; i < 1000; i++)
            {
                Fix64 value = rng.NextFix64(min, max);
                Assert.IsTrue(value >= min && value < max, $"{value} out of range");
            }
        }

        [Test]
        public void InvalidRanges_Throw()
        {
            var rng = new DeterministicRng(0);
            Assert.Throws<ArgumentException>(() => rng.NextInt(5, 5));
            Assert.Throws<ArgumentException>(() => rng.NextFix64(Fix64.One, Fix64.Zero));
            Assert.Throws<ArgumentOutOfRangeException>(() => rng.NextULong(0));
        }
    }
}
