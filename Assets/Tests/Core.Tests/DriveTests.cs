using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class DriveTests
    {
        private static MatchSimulation Flat(int players = 2, ulong seed = 3, bool practice = false) =>
            new MatchSimulation(new MatchSettings(seed, players, terrain: TerrainStyle.Flat, windEnabled: false, practice: practice));

        /// <summary>Direction that points away from the nearest other tank, so the drive is never blocked.</summary>
        private static int AwayFromOthers(MatchSimulation sim, int seat)
        {
            Fix64 middle = sim.Terrain.Width / 2;
            return sim.Tanks[seat].Position.X < middle ? -1 : 1;
        }

        [Test]
        public void Drive_MovesTheActiveTank_AndUsesFuel()
        {
            MatchSimulation sim = Flat();
            int seat = sim.ActivePlayer;
            int direction = AwayFromOthers(sim, seat);
            Fix64 startX = sim.Tanks[seat].Position.X;

            Assert.IsTrue(sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 8 * direction)));

            Fix64 expected = startX + MatchSimulation.ColumnWidth * (8 * direction);
            Assert.AreEqual(expected, sim.Tanks[seat].Position.X);
            Assert.AreEqual(MatchSimulation.StartingFuel - 8, sim.Tanks[seat].Fuel);
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase, "Driving doesn't use up the turn");
        }

        [Test]
        public void Drive_RaisesAMovedEvent()
        {
            MatchSimulation sim = Flat();
            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            events.Clear();

            int direction = AwayFromOthers(sim, sim.ActivePlayer);
            sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 4 * direction));
            sim.DrainEvents(events);

            SimEvent moved = events.Find(e => e.Kind == SimEventKind.TankMoved);
            Assert.AreEqual(sim.ActivePlayer, moved.PlayerIndex);
            Assert.AreEqual(4 * direction, moved.Amount);
        }

        [Test]
        public void Drive_IsRejected_ForOtherPlayers_AndStaleTurns()
        {
            MatchSimulation sim = Flat();
            int other = (sim.ActivePlayer + 1) % 2;
            Assert.IsFalse(sim.TrySubmit(other, ShotCommand.Drive(sim.TurnNumber, 4)), "Not their turn");
            Assert.IsFalse(sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber + 1, 4)), "Wrong turn number");
            Assert.IsFalse(sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, ShotCommand.MaxDriveColumns + 1)), "Out of range");
        }

        [Test]
        public void Drive_IsRejected_WhileAShellIsFlying()
        {
            MatchSimulation sim = Flat();
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, 90, 50, WeaponCatalog.PebbleId)));
            Assert.IsFalse(sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 4)));
        }

        [Test]
        public void Drive_StopsWhenFuelRunsOut()
        {
            MatchSimulation sim = Flat(seed: 9);
            int seat = sim.ActivePlayer;
            int direction = -AwayFromOthers(sim, seat);

            // Far more drive orders than the fuel allows. Towards the other tank: it is ~90 units away, further
            // than the fuel lasts (40 units), whereas the map edge may be closer than that.
            for (int i = 0; i < 20; i++) sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, ShotCommand.MaxDriveColumns * direction));

            Assert.AreEqual(0, sim.Tanks[seat].Fuel);
            Assert.IsFalse(sim.CanSubmit(ShotCommand.Drive(sim.TurnNumber, direction)), "No fuel, no driving");
            Assert.IsTrue(sim.CanSubmit(new ShotCommand(sim.TurnNumber, 45, 50, WeaponCatalog.PebbleId)), "Can still shoot");
        }

        [Test]
        public void Drive_ClimbsASteepWall_ForExtraFuel()
        {
            MatchSimulation sim = Flat();
            int seat = sim.ActivePlayer;
            int direction = AwayFromOthers(sim, seat);
            TankState tank = sim.Tanks[seat];
            Fix64 startY = tank.Position.Y;

            // A sheer 6-unit step a few columns ahead: far steeper than a slope, like a mesa cliff.
            Fix64 wallX = tank.Position.X + MatchSimulation.ColumnWidth * (4 * direction);
            sim.Terrain.Flatten(wallX + 2 * direction, 2, startY + 6);

            sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 16 * direction));

            Assert.AreEqual(startY + 6, tank.Position.Y, "The tank made it up onto the ledge");
            int climbCost = MatchSimulation.ClimbCost((Fix64)6);
            Assert.Greater(climbCost, 1);
            Assert.AreEqual(MatchSimulation.StartingFuel - 15 - climbCost, tank.Fuel, "The cliff column cost extra fuel");
        }

        [Test]
        public void ClimbCost_IsOneOnSlopes_AndGrowsWithCliffHeight()
        {
            Assert.AreEqual(1, MatchSimulation.ClimbCost(Fix64.Zero));
            Assert.AreEqual(1, MatchSimulation.ClimbCost(-(Fix64)5), "downhill");
            Assert.AreEqual(1, MatchSimulation.ClimbCost(MatchSimulation.MaxClimbPerColumn));
            Assert.Less(MatchSimulation.ClimbCost((Fix64)2), MatchSimulation.ClimbCost((Fix64)8));
        }

        [Test]
        public void Drive_StopsAtACliff_WhenFuelIsTooLowToClimbIt()
        {
            MatchSimulation sim = Flat();
            int seat = sim.ActivePlayer;
            int direction = AwayFromOthers(sim, seat);
            TankState tank = sim.Tanks[seat];
            Fix64 startY = tank.Position.Y;

            // Burn fuel away from the wall first, leaving too little to climb a tall cliff.
            // Back and forth over open flat ground, ending where it started.
            int target = MatchSimulation.ClimbCost((Fix64)20) - 1;
            while (tank.Fuel - 16 >= target)
            {
                sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 8 * direction));
                sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, -8 * direction));
            }
            int rest = tank.Fuel - target;
            sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, rest / 2 * direction));
            sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, -(rest - rest / 2) * direction));

            Assume.That(tank.Fuel, Is.LessThan(MatchSimulation.ClimbCost((Fix64)20)));
            Fix64 wallX = tank.Position.X + MatchSimulation.ColumnWidth * (2 * direction);
            sim.Terrain.Flatten(wallX + 2 * direction, 2, startY + 20);
            Fix64 beforeX = tank.Position.X;

            sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 8 * direction));

            Assert.AreEqual(startY, tank.Position.Y, "Still at the foot of the cliff");
            Assert.IsTrue(Fix64.Abs(tank.Position.X - beforeX) < (Fix64)1);
        }

        [Test]
        public void Drive_DoesNotPassThroughAnotherTank()
        {
            MatchSimulation sim = Flat(players: 2);
            int seat = sim.ActivePlayer;
            int other = 1 - seat;
            int towards = sim.Tanks[other].Position.X > sim.Tanks[seat].Position.X ? 1 : -1;

            for (int i = 0; i < 20; i++) sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, ShotCommand.MaxDriveColumns * towards));

            Fix64 gap = Fix64.Abs(sim.Tanks[other].Position.X - sim.Tanks[seat].Position.X);
            Assert.IsTrue(gap >= MatchSimulation.TankHitRadius * 2 - MatchSimulation.ColumnWidth, $"Gap {gap}");
        }

        [Test]
        public void Practice_DrivingIsFree_ForAnyPlayer()
        {
            MatchSimulation sim = Flat(players: 3, practice: true);
            for (int seat = 0; seat < 3; seat++)
                Assert.IsTrue(sim.TrySubmit(seat, ShotCommand.Drive(0, 2)), $"Seat {seat} can drive");
            foreach (TankState tank in sim.Tanks) Assert.AreEqual(MatchSimulation.StartingFuel, tank.Fuel);
        }

        [Test]
        public void Determinism_SameDrivesAndShots_GiveTheSameMatch()
        {
            ulong Run()
            {
                var sim = new MatchSimulation(new MatchSettings(77, 3, TerrainStyle.Hills, windEnabled: true));
                for (int turn = 0; turn < 6 && sim.Phase != MatchPhase.MatchOver; turn++)
                {
                    int direction = turn % 2 == 0 ? 1 : -1;
                    sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 12 * direction));
                    sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 5 * direction));
                    sim.TrySubmit(new ShotCommand(sim.TurnNumber, 40 + turn * 15, 55, WeaponCatalog.PebbleId));
                    for (int t = 0; t < 1200 && sim.Phase == MatchPhase.ShotInFlight; t++) sim.Tick();
                }

                return sim.ComputeChecksum();
            }

            Assert.AreEqual(Run(), Run());
        }

        [Test]
        public void ShotCommand_DriveRoundTrip_KeepsEquality()
        {
            ShotCommand a = ShotCommand.Drive(4, -7);
            ShotCommand b = ShotCommand.Drive(4, -7);
            Assert.IsTrue(a.IsDrive);
            Assert.AreEqual(a, b);
            Assert.AreNotEqual(a, ShotCommand.Drive(4, 7));
            Assert.IsFalse(new ShotCommand(4, 45, 50, 0).IsDrive);
        }
    }
}
