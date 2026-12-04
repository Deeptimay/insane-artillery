using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class FuelAndAmmoTests
    {
        private static MatchSimulation Flat(ulong seed = 3) =>
            new MatchSimulation(new MatchSettings(seed, 2, terrain: TerrainStyle.Flat, windEnabled: false));

        private static int AwayFromMiddle(MatchSimulation sim, int seat) =>
            sim.Tanks[seat].Position.X < sim.Terrain.Width / 2 ? -1 : 1;

        /// <summary>A harmless shot straight up-ish that lands near the shooter's side, then the turn passes.</summary>
        private static void PassTurn(MatchSimulation sim)
        {
            int angle = AwayFromMiddle(sim, sim.ActivePlayer) < 0 ? 100 : 80;
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, angle, 25, WeaponCatalog.PebbleId)));
            for (int t = 0; t < 30 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; t++) sim.Tick();
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase);
        }

        private static void Drive(MatchSimulation sim, int columns)
        {
            int direction = AwayFromMiddle(sim, sim.ActivePlayer);
            while (columns > 0)
            {
                int step = columns < ShotCommand.MaxDriveColumns ? columns : ShotCommand.MaxDriveColumns;
                sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, step * direction));
                columns -= step;
            }
        }

        [Test]
        public void Fuel_RefillsAtTheStartOfTheTanksOwnTurn()
        {
            MatchSimulation sim = Flat();
            int seat = sim.ActivePlayer;
            Drive(sim, 100);
            int afterDriving = sim.Tanks[seat].Fuel;
            Assume.That(afterDriving, Is.EqualTo(MatchSimulation.StartingFuel - 100));

            PassTurn(sim); // other player's turn: no refill for this tank yet
            Assert.AreEqual(afterDriving, sim.Tanks[seat].Fuel);

            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            PassTurn(sim); // back to this tank
            sim.DrainEvents(events);

            Assert.AreEqual(seat, sim.ActivePlayer);
            Assert.AreEqual(afterDriving + MatchSimulation.FuelRefillPerTurn, sim.Tanks[seat].Fuel);
            SimEvent refill = events.Find(e => e.Kind == SimEventKind.FuelRefilled);
            Assert.AreEqual(seat, refill.PlayerIndex);
            Assert.AreEqual(MatchSimulation.FuelRefillPerTurn, refill.Amount);
        }

        [Test]
        public void Fuel_NeverRefillsPastTheTank()
        {
            MatchSimulation sim = Flat();
            int seat = sim.ActivePlayer;
            Drive(sim, 10);

            PassTurn(sim);
            PassTurn(sim);

            Assert.AreEqual(MatchSimulation.StartingFuel, sim.Tanks[seat].Fuel);
        }

        [Test]
        public void LimitedWeapons_StartWithAtLeastThreeShots()
        {
            foreach (WeaponDefinition weapon in WeaponCatalog.All)
            {
                if (weapon.StartingAmmo == WeaponDefinition.UnlimitedAmmo) continue;
                Assert.GreaterOrEqual(weapon.StartingAmmo, 3, weapon.Name);
            }
        }

        [Test]
        public void Determinism_DrivingAndRefills_GiveTheSameMatch()
        {
            ulong Run()
            {
                MatchSimulation sim = Flat(seed: 21);
                for (int turn = 0; turn < 6; turn++)
                {
                    Drive(sim, 30 + turn * 7);
                    PassTurn(sim);
                }

                return sim.ComputeChecksum();
            }

            Assert.AreEqual(Run(), Run());
        }
    }
}
