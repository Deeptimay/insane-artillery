using Game.Core.Rules;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class CpuPlannerTests
    {
        [Test]
        public void Plan_IsValidForCurrentTurn()
        {
            var sim = new MatchSimulation(new MatchSettings(4, 4));
            ShotCommand command = CpuPlanner.Plan(sim, CpuDifficulty.Normal, new DeterministicRng(1));
            Assert.IsTrue(sim.CanSubmit(command));
        }

        [Test]
        public void HardCpu_HitsOnHillsWithWind()
        {
            int hits = 0;
            for (ulong seed = 1; seed <= 10; seed++)
            {
                var sim = new MatchSimulation(new MatchSettings(seed, 2));
                TankState enemy = sim.Tanks[1 - sim.ActivePlayer];
                TestMatches.FireCpu(sim, CpuDifficulty.Hard, new DeterministicRng(seed));
                if (enemy.Health < 100) hits++;
            }

            // Hills can block a shot entirely, so allow a few misses.
            Assert.GreaterOrEqual(hits, 7, $"Hard CPU hit only {hits}/10");
        }

        [Test]
        public void Plan_DoesNotChangeTheSimulation()
        {
            var sim = new MatchSimulation(new MatchSettings(4, 3));
            ulong before = sim.ComputeChecksum();
            CpuPlanner.Plan(sim, CpuDifficulty.Hard, new DeterministicRng(1));
            Assert.AreEqual(before, sim.ComputeChecksum());
        }
    }
}
