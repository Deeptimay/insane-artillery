using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class FallDamageAndCpuWeaponTests
    {
        private static MatchSimulation Flat(ulong seed = 4) =>
            new MatchSimulation(new MatchSettings(seed, 2, terrain: TerrainStyle.Flat, windEnabled: false));

        /// <summary>Fires so a plain arc lands as close as possible to the target tank's centre.</summary>
        private static List<SimEvent> FireAtTank(MatchSimulation sim, int weaponId)
        {
            TankState me = sim.Tanks[sim.ActivePlayer];
            TankState target = sim.Tanks[1 - sim.ActivePlayer];
            CpuPlanner.FindBestAim(sim, me, target, out int angle, out int power);
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, angle, power, weaponId)));

            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            for (int i = 0; i < 20 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; i++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }

            return events;
        }

        [Test]
        public void BigCraterUnderATank_HurtsItWhenItFalls_CreditedToTheShooter()
        {
            MatchSimulation sim = Flat();
            int shooter = sim.ActivePlayer, target = 1 - shooter;
            List<SimEvent> events = FireAtTank(sim, WeaponCatalog.ThumperId);

            int fell = events.FindIndex(e => e.Kind == SimEventKind.TankFell && e.PlayerIndex == target);
            Assert.GreaterOrEqual(fell, 0, "A Thumper crater is deeper than a safe drop");
            Assert.IsTrue(events[fell].Radius > MatchSimulation.SafeFallHeight);
            SimEvent hurt = events[fell + 1];
            Assert.AreEqual(SimEventKind.TankDamaged, hurt.Kind);
            Assert.AreEqual(shooter, hurt.SourceIndex);
            Assert.LessOrEqual(hurt.Amount, MatchSimulation.MaxFallDamage);
        }

        [Test]
        public void SmallCrater_IsASafeDrop()
        {
            MatchSimulation sim = Flat();
            List<SimEvent> events = FireAtTank(sim, WeaponCatalog.PebbleId);
            Assert.IsFalse(events.Exists(e => e.Kind == SimEventKind.TankFell));
        }

        [Test]
        public void FallDamage_IsDeterministic()
        {
            ulong Play()
            {
                MatchSimulation sim = Flat(8);
                for (int turn = 0; turn < 6 && sim.Phase != MatchPhase.MatchOver; turn++) FireAtTank(sim, turn % 2 == 0 ? WeaponCatalog.ThumperId : WeaponCatalog.PebbleId);
                return sim.ComputeChecksum();
            }

            Assert.AreEqual(Play(), Play());
        }

        [Test]
        public void FlatGround_IsNeverABlockingWall()
        {
            MatchSimulation sim = Flat();
            Assert.IsFalse(CpuPlanner.IsBlockedByTerrain(sim, sim.Tanks[0], sim.Tanks[1]));
        }

        [Test]
        public void FlatGround_IsNotAPit()
        {
            MatchSimulation sim = Flat();
            Assert.IsFalse(CpuPlanner.IsBoxedIn(sim, sim.Tanks[0]));
        }

        [Test]
        public void MoundsOnBothSides_MakeAPit()
        {
            MatchSimulation sim = Flat();
            TankState tank = sim.Tanks[0];
            sim.Terrain.Raise(new FixVector2(tank.Position.X - 4, tank.Position.Y), 4);
            Assume.That(CpuPlanner.IsBoxedIn(sim, tank), Is.False, "one wall is not a pit");
            sim.Terrain.Raise(new FixVector2(tank.Position.X + 4, tank.Position.Y), 4);
            Assert.IsTrue(CpuPlanner.IsBoxedIn(sim, tank));
        }

        [Test]
        public void CpuWeaponChoice_AlwaysHasAmmo_AndIsDeterministic()
        {
            var picks = new List<int>[2];
            for (int run = 0; run < 2; run++)
            {
                picks[run] = new List<int>();
                MatchSimulation sim = new MatchSimulation(new MatchSettings(21, 2, terrain: TerrainStyle.Ridge));
                var rng = new DeterministicRng(5);
                for (int turn = 0; turn < 12 && sim.Phase != MatchPhase.MatchOver; turn++)
                {
                    ShotCommand shot = CpuPlanner.Plan(sim, CpuDifficulty.Hard, rng);
                    Assert.IsTrue(sim.Tanks[sim.ActivePlayer].HasAmmo(shot.WeaponId), "turn " + turn);
                    picks[run].Add(shot.WeaponId);
                    Assert.IsTrue(sim.TrySubmit(shot));
                    for (int i = 0; i < 20 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; i++) sim.Tick();
                }
            }

            CollectionAssert.AreEqual(picks[0], picks[1]);
        }
    }
}
