using System;
using System.Collections.Generic;
using System.Linq;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class MatchSimulationTests
    {
        [TestCase(2)]
        [TestCase(5)]
        [TestCase(8)]
        public void NewMatch_PlacesEveryTankOnTheGround(int players)
        {
            var sim = new MatchSimulation(new MatchSettings(7, players));

            Assert.AreEqual(players, sim.Tanks.Count);
            foreach (TankState tank in sim.Tanks)
            {
                Assert.AreEqual(sim.Terrain.HeightAt(tank.Position.X), tank.Position.Y);
                Assert.IsTrue(sim.Terrain.IsInsideX(tank.Position.X));
                Assert.AreEqual(MatchSettings.DefaultStartingHealth, tank.Health);
            }

            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase);
            Assert.AreEqual(0, sim.TurnNumber);
        }

        [Test]
        public void NewMatch_TanksDoNotOverlap()
        {
            var sim = new MatchSimulation(new MatchSettings(3, MatchSettings.MaxPlayers));
            List<Fix64> xs = sim.Tanks.Select(t => t.Position.X).OrderBy(x => x.RawValue).ToList();
            for (int i = 1; i < xs.Count; i++)
                Assert.Greater((xs[i] - xs[i - 1]).RawValue, (MatchSimulation.TankHitRadius * 4).RawValue);
        }

        [TestCase(1)]
        [TestCase(9)]
        public void InvalidPlayerCount_Throws(int players)
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => new MatchSettings(1, players));
        }

        [Test]
        public void WrongTurn_OutOfRange_OrUnknownWeapon_AreRejected()
        {
            MatchSimulation sim = TestMatches.Calm();
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(1, 45, 50, 0)));
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(0, 181, 50, 0)));
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(0, 45, 101, 0)));
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(0, 45, 50, WeaponCatalog.Count)));
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase);
        }

        [Test]
        public void SecondShot_WhileShellInFlight_IsRejected()
        {
            MatchSimulation sim = TestMatches.Calm();
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(0, 60, 50, 0)));
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(0, 60, 50, 0)));
        }

        [Test]
        public void AfterAShot_TurnPassesToTheNextPlayer()
        {
            MatchSimulation sim = TestMatches.Calm(players: 3);
            int first = sim.ActivePlayer;

            TestMatches.Fire(sim, 90, 10, WeaponCatalog.MolehillId);

            Assert.AreEqual(1, sim.TurnNumber);
            Assert.AreEqual((first + 1) % 3, sim.ActivePlayer);
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase);
        }

        [Test]
        public void LimitedAmmo_RunsOut()
        {
            MatchSimulation sim = TestMatches.Calm();
            int player = sim.ActivePlayer;
            int startAmmo = WeaponCatalog.Get(WeaponCatalog.MolehillId).StartingAmmo;

            // Molehills do no damage, so both players can fire them repeatedly without ending the match.
            for (int i = 0; i < startAmmo * 2; i++) TestMatches.Fire(sim, 45, 30, WeaponCatalog.MolehillId);

            Assert.AreEqual(player, sim.ActivePlayer);
            Assert.AreEqual(0, sim.Tanks[player].GetAmmo(WeaponCatalog.MolehillId));
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(sim.TurnNumber, 45, 30, WeaponCatalog.MolehillId)));
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, 45, 30, WeaponCatalog.PebbleId)));
        }

        [Test]
        public void StraightUp_LandsOnOwnTank_DamagesIt_AndDigsUnderIt()
        {
            MatchSimulation sim = TestMatches.Calm();
            TankState me = sim.Tanks[sim.ActivePlayer];
            Fix64 groundBefore = me.Position.Y;

            TestMatches.Fire(sim, 90, 60, WeaponCatalog.ThumperId);

            Assert.Less(me.Health, 100);
            Assert.Less(me.Position.Y.RawValue, groundBefore.RawValue, "Tank should sink into its crater");
            Assert.AreEqual(0, me.DamageDealt, "Self-damage doesn't score");
        }

        [Test]
        public void AccurateShot_DamagesEnemy_AndScores()
        {
            MatchSimulation sim = TestMatches.Calm();
            TankState me = sim.Tanks[sim.ActivePlayer];
            TankState enemy = sim.Tanks[1 - sim.ActivePlayer];

            TestMatches.FireCpu(sim, CpuDifficulty.Hard, new DeterministicRng(5));

            Assert.Less(enemy.Health, 100);
            Assert.AreEqual(100 - enemy.Health, me.DamageDealt);
        }

        [Test]
        public void LastTankStanding_Wins()
        {
            MatchSimulation sim = TestMatches.Calm(health: 1);
            int shooter = sim.ActivePlayer;

            TestMatches.FireCpu(sim, CpuDifficulty.Hard, new DeterministicRng(5));

            Assert.AreEqual(MatchPhase.MatchOver, sim.Phase);
            Assert.AreEqual(shooter, sim.WinnerIndex);
            Assert.AreEqual(1, sim.Tanks[shooter].Kills);
            Assert.IsFalse(sim.TrySubmit(new ShotCommand(sim.TurnNumber, 45, 50, 0)));
        }

        [Test]
        public void Explosion_CarvesCrater()
        {
            MatchSimulation sim = TestMatches.Calm();
            int versionBefore = sim.Terrain.Version;
            Fix64 flat = sim.Terrain.GetColumnHeight(0);

            TestMatches.Fire(sim, 60, 40, WeaponCatalog.ThumperId);

            Assert.Greater(sim.Terrain.Version, versionBefore);
            bool anyLower = Enumerable.Range(0, sim.Terrain.ColumnCount).Any(i => sim.Terrain.GetColumnHeight(i) < flat);
            Assert.IsTrue(anyLower);
        }

        [Test]
        public void Molehill_RaisesGround_AndDoesNoDamage()
        {
            MatchSimulation sim = TestMatches.Calm();
            Fix64 flat = sim.Terrain.GetColumnHeight(0);

            TestMatches.Fire(sim, 60, 40, WeaponCatalog.MolehillId);

            bool anyHigher = Enumerable.Range(0, sim.Terrain.ColumnCount).Any(i => sim.Terrain.GetColumnHeight(i) > flat);
            Assert.IsTrue(anyHigher);
            Assert.IsTrue(sim.Tanks.All(t => t.Health == 100));
        }

        [Test]
        public void Seedpod_SplitsIntoFragments_ThatEachExplode()
        {
            MatchSimulation sim = TestMatches.Calm();
            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            events.Clear();

            Assert.IsTrue(sim.TrySubmit(new ShotCommand(0, 60, 50, WeaponCatalog.SeedpodId)));
            TestMatches.TickUntilSettled(sim);
            sim.DrainEvents(events);

            Assert.AreEqual(1, events.Count(e => e.Kind == SimEventKind.Split));
            int fragments = WeaponCatalog.Get(WeaponCatalog.SeedpodId).FragmentCount;
            int resolved = events.Count(e => e.Kind == SimEventKind.Exploded || e.Kind == SimEventKind.ShellLeftMap);
            Assert.AreEqual(fragments, resolved);
        }

        [Test]
        public void ShellIds_AreUniqueAndStable_AcrossSplit()
        {
            MatchSimulation sim = TestMatches.Calm();
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(0, 60, 50, WeaponCatalog.SeedpodId)));
            int parentId = sim.Projectiles[0].Id;

            var seen = new HashSet<int>();
            var lastPositionById = new Dictionary<int, FixVector2>();
            for (int i = 0; i < TestMatches.MaxTurnTicks && sim.Phase == MatchPhase.ShotInFlight; i++)
            {
                sim.Tick();
                var idsThisTick = new HashSet<int>();
                foreach (ProjectileState shell in sim.Projectiles)
                {
                    Assert.IsTrue(idsThisTick.Add(shell.Id), "Two shells share an id");
                    seen.Add(shell.Id);

                    // A shell with a known id must move only a small step: proof the id stayed on the same shell.
                    if (lastPositionById.TryGetValue(shell.Id, out FixVector2 last))
                        Assert.Less(FixVector2.Distance(last, shell.Position).RawValue, Fix64.One.RawValue);
                    lastPositionById[shell.Id] = shell.Position;
                }
            }

            int fragments = WeaponCatalog.Get(WeaponCatalog.SeedpodId).FragmentCount;
            Assert.AreEqual(fragments + 1, seen.Count);
            Assert.IsTrue(seen.Contains(parentId));
        }

        [Test]
        public void Skipper_BouncesBeforeExploding()
        {
            MatchSimulation sim = TestMatches.Calm();
            var events = new List<SimEvent>();

            Assert.IsTrue(sim.TrySubmit(new ShotCommand(0, sim.Tanks[sim.ActivePlayer].Position.X < sim.Terrain.Width / 2 ? 30 : 150, 50, WeaponCatalog.SkipperId)));
            TestMatches.TickUntilSettled(sim);
            sim.DrainEvents(events);

            Assert.GreaterOrEqual(events.Count(e => e.Kind == SimEventKind.Bounced), 1);
        }

        [Test]
        public void ShotOffTheMap_EndsTurnWithoutExplosion()
        {
            MatchSimulation sim = TestMatches.Calm();
            var events = new List<SimEvent>();

            FireOffMap(sim);
            sim.DrainEvents(events);

            Assert.IsTrue(events.Any(e => e.Kind == SimEventKind.ShellLeftMap));
            Assert.IsFalse(events.Any(e => e.Kind == SimEventKind.Exploded));
            Assert.AreEqual(1, sim.TurnNumber);
        }

        [Test]
        public void Wind_StaysInRange_AndIsZeroWhenDisabled()
        {
            MatchSimulation calm = TestMatches.Calm();
            var windy = new MatchSimulation(new MatchSettings(11, 2, terrain: TerrainStyle.Flat, windEnabled: true));

            for (int i = 0; i < 10; i++)
            {
                Assert.AreEqual(Fix64.Zero, calm.Wind);
                Assert.That(windy.Wind.RawValue, Is.InRange(-MatchSimulation.MaxWind * 65536L, MatchSimulation.MaxWind * 65536L));
                // Fire off the nearest map edge so nobody takes damage and the match keeps going.
                FireOffMap(calm);
                FireOffMap(windy);
            }
        }

        private static void FireOffMap(MatchSimulation sim)
        {
            bool nearLeftEdge = sim.Tanks[sim.ActivePlayer].Position.X < sim.Terrain.Width / 2;
            TestMatches.Fire(sim, nearLeftEdge ? 150 : 30, 100, WeaponCatalog.PebbleId);
        }

        [Test]
        public void BarrelTip_IsOutsideOwnHitRadius()
        {
            MatchSimulation sim = TestMatches.Calm();
            TankState tank = sim.Tanks[0];
            for (int angle = 0; angle <= 180; angle += 15)
            {
                Fix64 distance = FixVector2.Distance(MatchSimulation.BarrelTip(tank, angle), MatchSimulation.CentreOf(tank));
                Assert.Greater(distance.RawValue, MatchSimulation.TankHitRadius.RawValue);
            }
        }

        [Test]
        public void Events_ReportShotAndTurnStart()
        {
            MatchSimulation sim = TestMatches.Calm();
            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            Assert.AreEqual(SimEventKind.TurnStarted, events.Single().Kind);

            events.Clear();
            TestMatches.Fire(sim, 60, 40, WeaponCatalog.PebbleId);
            sim.DrainEvents(events);

            Assert.AreEqual(SimEventKind.ShotFired, events.First().Kind);
            Assert.AreEqual(SimEventKind.TurnStarted, events.Last().Kind);
        }
    }
}
