using Game.Core.Rules;
using Game.Core.Simulation;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class CpuDriveTests
    {
        private static MatchSimulation Match(int players = 3, bool practice = false, int dummies = 0) =>
            new MatchSimulation(new MatchSettings(21, players, TerrainStyle.Hills, windEnabled: false, practice: practice,
                dummyCount: dummies));

        [Test]
        public void PlanDrive_SometimesMoves_WithinLimits()
        {
            MatchSimulation sim = Match();
            var rng = new DeterministicRng(5);
            int moves = 0;
            for (int i = 0; i < 400; i++)
            {
                int columns = CpuPlanner.PlanDrive(sim, 0, rng);
                if (columns == 0) continue;
                moves++;
                Assert.LessOrEqual(System.Math.Abs(columns), ShotCommand.MaxDriveColumns);
                Assert.GreaterOrEqual(System.Math.Abs(columns), 6);
            }

            // Roughly DriveChancePercent of 400: allow a wide margin, it's random.
            Assert.Greater(moves, 80);
            Assert.Less(moves, 220);
        }

        [Test]
        public void PlanDrive_NeverMoves_WithoutFuel()
        {
            MatchSimulation sim = Match(players: 2);
            int seat = sim.ActivePlayer;
            int direction = sim.Tanks[seat].Position.X < sim.Terrain.Width / 2 ? 1 : -1;
            for (int i = 0; i < 20; i++) sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, ShotCommand.MaxDriveColumns * direction));
            Assume.That(sim.Tanks[seat].Fuel, Is.EqualTo(0));

            var rng = new DeterministicRng(9);
            for (int i = 0; i < 100; i++) Assert.AreEqual(0, CpuPlanner.PlanDrive(sim, seat, rng));
        }

        [Test]
        public void PlanFor_AimsAtTheChosenTarget()
        {
            MatchSimulation sim = Match(players: 3, practice: true, dummies: 2);
            ShotCommand atRight = CpuPlanner.PlanFor(sim, 1, 2, CpuDifficulty.Hard, new DeterministicRng(1));
            bool targetIsRight = sim.Tanks[2].Position.X > sim.Tanks[1].Position.X;
            Assert.AreEqual(targetIsRight, atRight.AngleDegrees < 90, "Fires towards the target's side");
            Assert.IsTrue(sim.TrySubmit(1, atRight));
        }

        [Test]
        public void Determinism_SameSeed_SamePlans()
        {
            string Run()
            {
                MatchSimulation sim = Match(players: 3, practice: true, dummies: 2);
                var rng = new DeterministicRng(77);
                var log = new System.Text.StringBuilder();
                for (int i = 0; i < 10; i++)
                {
                    log.Append(CpuPlanner.PlanDrive(sim, 1, rng)).Append(',');
                    log.Append(CpuPlanner.PlanFor(sim, 1, 2, CpuDifficulty.Easy, rng)).Append(';');
                }

                return log.ToString();
            }

            Assert.AreEqual(Run(), Run());
        }
    }
}
