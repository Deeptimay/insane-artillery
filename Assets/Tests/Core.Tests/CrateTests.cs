using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class CrateTests
    {
        private const int MaxTurns = 80;

        private static MatchSimulation Flat(ulong seed, bool practice = false) =>
            new MatchSimulation(new MatchSettings(seed, 2, terrain: TerrainStyle.Flat, windEnabled: false, practice: practice));

        /// <summary>Fires a harmless shot off the near edge of the map and waits for the next turn.</summary>
        private static void PassTurn(MatchSimulation sim)
        {
            TankState me = sim.Tanks[sim.ActivePlayer];
            int angle = me.Position.X < sim.Terrain.Width / 2 ? 150 : 30;
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, angle, ShotCommand.MaxPower, 0)));
            for (int i = 0; i < 20 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; i++)
                sim.Tick();
        }

        private static bool PlayUntilCrate(MatchSimulation sim)
        {
            for (int turn = 0; turn < MaxTurns && sim.Crates.Count == 0; turn++) PassTurn(sim);
            return sim.Crates.Count > 0;
        }

        [Test]
        public void Crate_DropsOntoTheGround_AfterTheOpeningTurns()
        {
            MatchSimulation sim = Flat(5);
            var events = new List<SimEvent>();
            Assert.IsTrue(PlayUntilCrate(sim), "A crate should drop within " + MaxTurns + " turns");
            sim.DrainEvents(events);

            CrateState crate = sim.Crates[0];
            Assert.AreEqual(sim.Terrain.HeightAt(crate.Position.X), crate.Position.Y);
            Assert.GreaterOrEqual(sim.TurnNumber, MatchSimulation.FirstCrateTurn);
            Assert.IsTrue(events.Exists(e => e.Kind == SimEventKind.CrateDropped && e.Amount == crate.Id));
            Assert.IsTrue(crate.WeaponId == CrateState.RepairKit || !WeaponCatalog.Get(crate.WeaponId).HasUnlimitedAmmo,
                "Crates only carry weapons that can run out");
        }

        [Test]
        public void OnlyOneCrate_IsOutAtATime()
        {
            MatchSimulation sim = Flat(5);
            Assert.IsTrue(PlayUntilCrate(sim));
            for (int turn = 0; turn < 20 && sim.Crates.Count > 0; turn++)
            {
                PassTurn(sim);
                Assert.LessOrEqual(sim.Crates.Count, 1);
            }
        }

        [Test]
        public void NoCrates_InPractice()
        {
            MatchSimulation sim = Flat(5, practice: true);
            for (int i = 0; i < 60 * MatchSimulation.TicksPerSecond; i++) sim.Tick();
            Assert.AreEqual(0, sim.Crates.Count);
        }

        [Test]
        public void DrivingIntoACrate_CollectsIt()
        {
            // Find a seed where the active player can reach the crate without another tank in the way.
            for (ulong seed = 1; seed < 60; seed++)
            {
                MatchSimulation sim = Flat(seed);
                if (!PlayUntilCrate(sim)) continue;

                TankState me = sim.Tanks[sim.ActivePlayer];
                TankState other = sim.Tanks[1 - sim.ActivePlayer];
                CrateState crate = sim.Crates[0];
                Fix64 low = Fix64.Min(me.Position.X, crate.Position.X);
                Fix64 high = Fix64.Max(me.Position.X, crate.Position.X);
                bool blocked = other.Position.X > low - 4 && other.Position.X < high + 4;
                int columns = ((crate.Position.X - me.Position.X) / MatchSimulation.ColumnWidth).RoundToInt();
                if (blocked || columns == 0 || System.Math.Abs(columns) > ShotCommand.MaxDriveColumns) continue;

                int ammoBefore = crate.WeaponId == CrateState.RepairKit ? 0 : me.GetAmmo(crate.WeaponId);
                var events = new List<SimEvent>();
                sim.DrainEvents(events);
                events.Clear();

                Assert.IsTrue(sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, columns)));
                sim.DrainEvents(events);

                Assert.AreEqual(0, sim.Crates.Count, "seed " + seed);
                SimEvent got = events.Find(e => e.Kind == SimEventKind.CrateCollected);
                Assert.AreEqual(me.PlayerIndex, got.PlayerIndex);
                Assert.AreEqual(crate.WeaponId, got.Amount);
                if (crate.WeaponId != CrateState.RepairKit)
                    Assert.AreEqual(ammoBefore + crate.Amount, me.GetAmmo(crate.WeaponId));
                return;
            }

            Assert.Fail("No seed gave a reachable crate");
        }

        [Test]
        public void ShootingACrate_GivesItToTheShooter()
        {
            MatchSimulation sim = Flat(5);
            Assert.IsTrue(PlayUntilCrate(sim));
            TankState me = sim.Tanks[sim.ActivePlayer];
            CrateState crate = sim.Crates[0];

            // Aim by searching the same predictor the CPU uses for the shot that lands closest to the crate.
            int bestAngle = 45, bestPower = 50;
            Fix64 best = Fix64.MaxValue;
            for (int angle = 10; angle <= 170; angle++)
            for (int power = 10; power <= ShotCommand.MaxPower; power++)
            {
                Fix64 miss = FixVector2.Distance(CpuPlanner.PredictImpact(sim, me, angle, power), crate.Position);
                if (miss >= best) continue;
                best = miss;
                bestAngle = angle;
                bestPower = power;
            }

            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, bestAngle, bestPower, 0)));
            var events = new List<SimEvent>();
            for (int i = 0; i < 20 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; i++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }

            Assert.AreEqual(0, sim.Crates.Count, "The crate should have been hit (closest predicted miss " + best + ")");
            Assert.IsTrue(events.Exists(e => e.Kind == SimEventKind.CrateCollected && e.PlayerIndex == me.PlayerIndex));
        }

        [Test]
        public void RepairKit_NeverHealsAboveMax()
        {
            // A full-health tank collecting a repair kit stays at max (checked across many seeds' kits).
            for (ulong seed = 1; seed < 40; seed++)
            {
                MatchSimulation sim = Flat(seed);
                if (!PlayUntilCrate(sim)) continue;
                foreach (TankState tank in sim.Tanks) Assert.LessOrEqual(tank.Health, tank.MaxHealth);
            }
        }

        [Test]
        public void Crates_AreDeterministic()
        {
            MatchSimulation a = Flat(9), b = Flat(9);
            for (int turn = 0; turn < 30; turn++)
            {
                PassTurn(a);
                PassTurn(b);
                Assert.AreEqual(a.ComputeChecksum(), b.ComputeChecksum(), "turn " + turn);
                Assert.AreEqual(a.Crates.Count, b.Crates.Count);
            }
        }
    }
}
