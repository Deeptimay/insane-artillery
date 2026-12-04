using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Rules;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class TerrainStyleTests
    {
        private static IEnumerable<TerrainStyle> ConcreteStyles() =>
            Enum.GetValues(typeof(TerrainStyle)).Cast<TerrainStyle>().Where(s => s != TerrainStyle.Random);

        private static TerrainMap Make(TerrainStyle style, ulong seed) =>
            TerrainGenerator.Generate(new DeterministicRng(seed), MatchSimulation.MapColumns,
                MatchSimulation.ColumnWidth, MatchSimulation.MapHeight, style);

        [TestCaseSource(nameof(ConcreteStyles))]
        public void EveryStyle_IsDeterministic_AndWithinBounds(TerrainStyle style)
        {
            for (ulong seed = 1; seed <= 5; seed++)
            {
                TerrainMap a = Make(style, seed);
                TerrainMap b = Make(style, seed);
                for (int i = 0; i < a.ColumnCount; i++)
                {
                    Assert.AreEqual(a.GetColumnHeight(i), b.GetColumnHeight(i));
                    Assert.That(a.GetColumnHeight(i).RawValue, Is.InRange(10 * 65536L, 80 * 65536L), $"{style} column {i}");
                }
            }
        }

        [TestCaseSource(nameof(ConcreteStyles))]
        public void EveryStyle_PlaysAFullCpuMatchToTheEnd(TerrainStyle style)
        {
            // Guards against a style that traps shells or makes tanks unable to reach each other.
            var sim = new MatchSimulation(new MatchSettings(3, 3, style));
            var cpuRng = new DeterministicRng(3, stream: 1);
            for (int turn = 0; turn < 200 && sim.Phase != MatchPhase.MatchOver; turn++)
                TestMatches.FireCpu(sim, CpuDifficulty.Hard, cpuRng);

            Assert.AreEqual(MatchPhase.MatchOver, sim.Phase, $"{style} match didn't finish");
            Assert.AreEqual(style, sim.TerrainStyle);
        }

        [Test]
        public void Styles_LookDifferentFromEachOther()
        {
            // Compare average height profiles: Canyon is low in the middle, Ridge is high there.
            Fix64 Middle(TerrainStyle style) => Make(style, 1).GetColumnHeight(MatchSimulation.MapColumns / 2);
            Fix64 Edge(TerrainStyle style) => Make(style, 1).GetColumnHeight(10);

            Assert.Less(Middle(TerrainStyle.Canyon).RawValue, Edge(TerrainStyle.Canyon).RawValue);
            Assert.Greater(Middle(TerrainStyle.Ridge).RawValue, Edge(TerrainStyle.Ridge).RawValue);
        }

        [Test]
        public void Random_PicksVariedStyles_NeverFlat_AndRecordsTheChoice()
        {
            var seen = new HashSet<TerrainStyle>();
            for (ulong seed = 1; seed <= 40; seed++)
            {
                var sim = new MatchSimulation(new MatchSettings(seed, 2));
                Assert.AreNotEqual(TerrainStyle.Random, sim.TerrainStyle);
                Assert.AreNotEqual(TerrainStyle.Flat, sim.TerrainStyle);
                seen.Add(sim.TerrainStyle);
            }

            Assert.GreaterOrEqual(seen.Count, 5, "40 random games should show most styles");
        }

        [Test]
        public void Random_SameSeed_PicksSameStyle()
        {
            var a = new MatchSimulation(new MatchSettings(77, 4));
            var b = new MatchSimulation(new MatchSettings(77, 4));
            Assert.AreEqual(a.TerrainStyle, b.TerrainStyle);
            Assert.AreEqual(a.ComputeChecksum(), b.ComputeChecksum());
        }
    }
}
