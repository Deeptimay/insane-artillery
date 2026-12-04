using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>
    /// Plays whole matches twice with the same seed and commands and requires every checksum and event to
    /// match. This is the property online play and replays depend on.
    /// </summary>
    public class DeterminismTests
    {
        private const int MaxTurns = 200;

        private struct MatchRecord
        {
            public List<ulong> Checksums;
            public List<string> Events;
            public List<ShotCommand> Commands;
            public int Winner;
        }

        /// <summary>CPUs play every seat; their aim-error RNG is separate from the match's own RNG.</summary>
        private static MatchRecord PlayCpuMatch(ulong seed, int players)
        {
            var sim = new MatchSimulation(new MatchSettings(seed, players));
            var cpuRng = new DeterministicRng(seed, stream: 99);
            var record = new MatchRecord
            {
                Checksums = new List<ulong>(), Events = new List<string>(), Commands = new List<ShotCommand>(),
            };
            var events = new List<SimEvent>();

            for (int turn = 0; turn < MaxTurns && sim.Phase != MatchPhase.MatchOver; turn++)
            {
                record.Commands.Add(TestMatches.FireCpu(sim, CpuDifficulty.Normal, cpuRng));
                record.Checksums.Add(sim.ComputeChecksum());
            }

            sim.DrainEvents(events);
            foreach (SimEvent e in events) record.Events.Add(e.ToString());
            record.Winner = sim.WinnerIndex;
            return record;
        }

        /// <summary>Replays recorded commands into a fresh simulation, as an online peer would.</summary>
        private static List<ulong> Replay(ulong seed, int players, List<ShotCommand> commands)
        {
            var sim = new MatchSimulation(new MatchSettings(seed, players));
            var checksums = new List<ulong>();
            foreach (ShotCommand command in commands)
            {
                Assert.IsTrue(sim.TrySubmit(command), $"Replay rejected {command}");
                TestMatches.TickUntilSettled(sim);
                checksums.Add(sim.ComputeChecksum());
            }

            return checksums;
        }

        [Test]
        public void SameSeed_SameCommands_GiveIdenticalMatch()
        {
            MatchRecord first = PlayCpuMatch(seed: 2026, players: 4);
            MatchRecord second = PlayCpuMatch(seed: 2026, players: 4);

            CollectionAssert.AreEqual(first.Checksums, second.Checksums);
            CollectionAssert.AreEqual(first.Events, second.Events);
            Assert.AreEqual(first.Winner, second.Winner);
        }

        [Test]
        public void ReplayingCommands_ReproducesEveryTurn()
        {
            MatchRecord original = PlayCpuMatch(seed: 77, players: 3);
            List<ulong> replayed = Replay(seed: 77, players: 3, original.Commands);
            CollectionAssert.AreEqual(original.Checksums, replayed);
        }

        [Test]
        public void CpuMatch_Finishes()
        {
            MatchRecord record = PlayCpuMatch(seed: 5, players: 8);
            Assert.Less(record.Commands.Count, MaxTurns, "Match should end before the turn cap");
        }

        [Test]
        public void DifferentSeed_GivesDifferentMatch()
        {
            var a = new MatchSimulation(new MatchSettings(2026, 4));
            var b = new MatchSimulation(new MatchSettings(2027, 4));
            Assert.AreNotEqual(a.ComputeChecksum(), b.ComputeChecksum());
        }
    }
}
