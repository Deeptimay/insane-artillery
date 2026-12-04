using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class FixTrigTests
    {
        [Test]
        public void KeyAngles_AreExact()
        {
            Assert.AreEqual(Fix64.Zero, FixTrig.Sin(0));
            Assert.AreEqual(Fix64.Half, FixTrig.Sin(30));
            Assert.AreEqual(Fix64.One, FixTrig.Sin(90));
            Assert.AreEqual(Fix64.Zero, FixTrig.Sin(180));
            Assert.AreEqual(-Fix64.One, FixTrig.Sin(270));

            Assert.AreEqual(Fix64.One, FixTrig.Cos(0));
            Assert.AreEqual(Fix64.Zero, FixTrig.Cos(90));
            Assert.AreEqual(-Fix64.One, FixTrig.Cos(180));
        }

        [Test]
        public void Sin45_IsCloseToHalfRootTwo()
        {
            // 0.70710678 * 65536 = 46340.95
            Assert.AreEqual(46341L, FixTrig.Sin(45).RawValue);
            Assert.AreEqual(FixTrig.Sin(45), FixTrig.Cos(45));
        }

        [Test]
        public void Symmetries_HoldForEveryDegree()
        {
            for (int d = -720; d <= 720; d++)
            {
                Assert.AreEqual(FixTrig.Sin(d), FixTrig.Sin(180 - d), $"sin(180-d) at {d}");
                Assert.AreEqual(-FixTrig.Sin(d), FixTrig.Sin(-d), $"sin(-d) at {d}");
                Assert.AreEqual(FixTrig.Cos(d), FixTrig.Cos(-d), $"cos(-d) at {d}");
                Assert.AreEqual(FixTrig.Sin(d), FixTrig.Sin(d + 360), $"period at {d}");
            }
        }

        [Test]
        public void ExtremeInputs_DoNotThrow()
        {
            FixTrig.Sin(int.MinValue);
            FixTrig.Sin(int.MaxValue);
            FixTrig.Cos(int.MinValue);
            FixTrig.Cos(int.MaxValue);
        }
    }
}
