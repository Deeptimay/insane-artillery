using Game.Core.Rules;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>Shared helpers for building and playing test matches.</summary>
    internal static class TestMatches
    {
        public const int MaxTurnTicks = 60 * MatchSimulation.TicksPerSecond;

        /// <summary>Flat ground, no wind: shots are predictable, so tests can reason about where they land.</summary>
        public static MatchSimulation Calm(int players = 2, int health = 100, ulong seed = 1) =>
            new MatchSimulation(new MatchSettings(seed, players, terrain: TerrainStyle.Flat, windEnabled: false, startingHealth: health));

        public static void TickUntilSettled(MatchSimulation sim)
        {
            for (int i = 0; i < MaxTurnTicks && sim.Phase == MatchPhase.ShotInFlight; i++) sim.Tick();
            Assert.AreNotEqual(MatchPhase.ShotInFlight, sim.Phase, "Shot never resolved");
        }

        public static void Fire(MatchSimulation sim, int angle, int power, int weaponId)
        {
            var command = new ShotCommand(sim.TurnNumber, angle, power, weaponId);
            Assert.IsTrue(sim.TrySubmit(command), $"Rejected {command}");
            TickUntilSettled(sim);
        }

        /// <summary>Fires a perfect CPU shot for the active player.</summary>
        public static ShotCommand FireCpu(MatchSimulation sim, CpuDifficulty difficulty, DeterministicRng rng)
        {
            ShotCommand command = CpuPlanner.Plan(sim, difficulty, rng);
            Assert.IsTrue(sim.TrySubmit(command), $"CPU command rejected {command}");
            TickUntilSettled(sim);
            return command;
        }
    }
}
