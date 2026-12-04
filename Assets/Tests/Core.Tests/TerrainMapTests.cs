using System.Linq;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class TerrainMapTests
    {
        private static TerrainMap Flat(int height = 20, int columns = 200) =>
            new TerrainMap(Enumerable.Repeat(Fix64.FromInt(height), columns).ToArray(), Fix64.One, 100);

        [Test]
        public void Carve_LowersColumnsInsideRadiusOnly()
        {
            TerrainMap map = Flat();
            map.Carve(new FixVector2(100, 20), 5);

            Assert.AreEqual(Fix64.FromInt(15).RawValue, map.GetColumnHeight(99).RawValue, 70000, "centre ~5 deep");
            Assert.AreEqual(Fix64.FromInt(20), map.GetColumnHeight(90));
            Assert.AreEqual(Fix64.FromInt(20), map.GetColumnHeight(110));
        }

        [Test]
        public void Carve_UnderTheSurface_DropsEarthAbove()
        {
            TerrainMap map = Flat(height: 30);
            map.Carve(new FixVector2(100, 10), 4);

            // A buried blast removes up to 8 units of earth from the centre column; the rest falls down.
            Assert.Less(map.GetColumnHeight(100).RawValue, Fix64.FromInt(30).RawValue);
            Assert.Greater(map.GetColumnHeight(100).RawValue, Fix64.FromInt(21).RawValue);
        }

        [Test]
        public void Carve_NeverGoesBelowZero()
        {
            TerrainMap map = Flat(height: 2);
            map.Carve(new FixVector2(100, 0), 10);
            for (int i = 0; i < map.ColumnCount; i++) Assert.GreaterOrEqual(map.GetColumnHeight(i).RawValue, 0);
        }

        [Test]
        public void Raise_BuildsDome_CappedAtMaxHeight()
        {
            TerrainMap map = Flat();
            map.Raise(new FixVector2(100, 20), 5);
            Assert.Greater(map.GetColumnHeight(100).RawValue, Fix64.FromInt(24).RawValue);

            map.Raise(new FixVector2(50, 99), 10);
            Assert.AreEqual(Fix64.FromInt(100), map.GetColumnHeight(50));
        }

        [Test]
        public void HeightAt_ClampsOffMap_AndVersionCountsChanges()
        {
            TerrainMap map = Flat();
            Assert.AreEqual(Fix64.FromInt(20), map.HeightAt(-5));
            Assert.AreEqual(Fix64.FromInt(20), map.HeightAt(5000));
            Assert.IsFalse(map.IsInsideX(-1));

            int before = map.Version;
            map.Flatten(50, 3, 10);
            Assert.AreEqual(before + 1, map.Version);
            Assert.AreEqual(Fix64.FromInt(10), map.HeightAt(50));
        }

        [Test]
        public void NormalAt_FlatGround_PointsUp()
        {
            Assert.AreEqual(new FixVector2(0, 1), Flat().NormalAt(100));
        }

        [Test]
        public void Generator_SameSeed_SameHeights_WithinBounds()
        {
            TerrainMap a = TerrainGenerator.Generate(new DeterministicRng(9), 640, Fix64.FromRatio(1, 4), 100, TerrainStyle.Hills);
            TerrainMap b = TerrainGenerator.Generate(new DeterministicRng(9), 640, Fix64.FromRatio(1, 4), 100, TerrainStyle.Hills);

            for (int i = 0; i < a.ColumnCount; i++)
            {
                Assert.AreEqual(a.GetColumnHeight(i), b.GetColumnHeight(i));
                Assert.That(a.GetColumnHeight(i).RawValue, Is.InRange(10 * 65536L, 70 * 65536L));
            }
        }
    }
}
