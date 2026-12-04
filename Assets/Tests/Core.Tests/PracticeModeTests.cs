using System.Collections.Generic;
using System.Linq;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    public class PracticeModeTests
    {
        private static MatchSimulation Practice(int players = 3, ulong seed = 1, int dummies = 0) =>
            new MatchSimulation(new MatchSettings(seed, players, terrain: TerrainStyle.Flat, windEnabled: false, practice: true,
                dummyCount: dummies));

        private static void TickFor(MatchSimulation sim, int ticks)
        {
            for (int i = 0; i < ticks; i++) sim.Tick();
        }

        /// <summary>Aims a plain shot from one tank at another, using the CPU's trajectory search.</summary>
        private static ShotCommand AimAt(MatchSimulation sim, int shooter, int target, int weaponId)
        {
            FixVector2 goal = MatchSimulation.CentreOf(sim.Tanks[target]);
            bool right = sim.Tanks[target].Position.X > sim.Tanks[shooter].Position.X;
            ShotCommand best = default;
            Fix64 bestError = Fix64.MaxValue;
            for (int angle = right ? 15 : 95; angle <= (right ? 85 : 165); angle++)
            {
                for (int power = 20; power <= 100; power++)
                {
                    Fix64 error = (CpuPlanner.PredictImpact(sim, sim.Tanks[shooter], angle, power) - goal).SqrMagnitude;
                    if (error < bestError)
                    {
                        bestError = error;
                        best = new ShotCommand(0, angle, power, weaponId);
                    }
                }
            }

            return best;
        }

        [Test]
        public void AnyPlayer_CanFire_WithoutWaitingForTurns()
        {
            MatchSimulation sim = Practice();

            Assert.IsTrue(sim.TrySubmit(0, new ShotCommand(0, 60, 60, WeaponCatalog.PebbleId)));
            Assert.IsTrue(sim.TrySubmit(1, new ShotCommand(0, 120, 60, WeaponCatalog.PebbleId)));
            Assert.IsTrue(sim.TrySubmit(2, new ShotCommand(0, 90, 30, WeaponCatalog.PebbleId)));

            Assert.AreEqual(3, sim.Projectiles.Count, "All three shells fly at once");
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase, "Practice never blocks on a shot in flight");
        }

        [Test]
        public void TurnNumber_IsIgnored_AndNeverAdvances()
        {
            MatchSimulation sim = Practice();
            Assert.IsTrue(sim.TrySubmit(1, new ShotCommand(42, 60, 40, WeaponCatalog.PebbleId)));
            TickFor(sim, 600);
            Assert.AreEqual(0, sim.TurnNumber);
        }

        [Test]
        public void Reload_BlocksRapidFire_ThenAllowsTheNextShot()
        {
            MatchSimulation sim = Practice();
            var shot = new ShotCommand(0, 60, 40, WeaponCatalog.PebbleId);

            Assert.IsTrue(sim.TrySubmit(0, shot));
            Assert.IsFalse(sim.TrySubmit(0, shot), "Still reloading");
            Assert.IsTrue(sim.TrySubmit(1, shot), "Other players aren't affected by player 0's reload");

            TickFor(sim, MatchSimulation.PracticeReloadTicks);
            Assert.IsTrue(sim.TrySubmit(0, shot));
        }

        [Test]
        public void Ammo_IsUnlimited_ForEveryWeapon()
        {
            MatchSimulation sim = Practice();
            foreach (WeaponDefinition weapon in WeaponCatalog.All)
            {
                for (int shot = 0; shot < 5; shot++)
                {
                    Assert.IsTrue(sim.TrySubmit(0, new ShotCommand(0, 90, 10, weapon.Id)), $"{weapon.Name} shot {shot}");
                    TickFor(sim, MatchSimulation.PracticeReloadTicks);
                }

                Assert.AreEqual(WeaponDefinition.UnlimitedAmmo, sim.Tanks[0].GetAmmo(weapon.Id));
            }
        }

        [Test]
        public void Players_AreHurt_ButNeverDie_AndHitsAreReported()
        {
            MatchSimulation sim = Practice(players: 2);
            var events = new List<SimEvent>();

            // Twenty direct Thumper hits would destroy any tank several times over in a normal match.
            for (int i = 0; i < 20; i++)
            {
                Assert.IsTrue(sim.TrySubmit(0, AimAt(sim, 0, 1, WeaponCatalog.ThumperId)));
                TickFor(sim, 6 * MatchSimulation.TicksPerSecond);
            }

            sim.DrainEvents(events);
            int reported = events.Where(e => e.Kind == SimEventKind.TankDamaged && e.PlayerIndex == 1).Sum(e => e.Amount);

            Assert.Greater(reported, 100, "Damage numbers are reported in full");
            Assert.IsTrue(sim.Tanks.All(t => t.IsAlive), "Players can't die in practice");
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase);
            Assert.IsFalse(events.Any(e => e.Kind == SimEventKind.TankDestroyed || e.Kind == SimEventKind.MatchEnded));
            Assert.AreEqual(reported, sim.Tanks[0].DamageDealt);
        }

        /// <summary>Fires Thumpers from player 0 at the dummy until it's destroyed. Returns the shots used.</summary>
        private static int DestroyDummy(MatchSimulation sim, int dummy)
        {
            for (int shot = 1; shot <= 30; shot++)
            {
                Assert.IsTrue(sim.TrySubmit(0, AimAt(sim, 0, dummy, WeaponCatalog.ThumperId)));
                for (int i = 0; i < 6 * MatchSimulation.TicksPerSecond && sim.Tanks[dummy].IsAlive; i++) sim.Tick();
                if (!sim.Tanks[dummy].IsAlive) return shot;
                TickFor(sim, MatchSimulation.PracticeReloadTicks);
            }

            Assert.Fail("Dummy survived 30 direct hits");
            return -1;
        }

        [Test]
        public void Dummy_TakesDamage_IsDestroyed_AndCountsAsAKill()
        {
            MatchSimulation sim = Practice(players: 2, dummies: 1);
            var events = new List<SimEvent>();

            int shots = DestroyDummy(sim, 1);
            sim.DrainEvents(events);

            Assert.Greater(shots, 1, "A 100-health dummy shouldn't fall to one Thumper");
            Assert.IsFalse(sim.Tanks[1].IsAlive);
            SimEvent destroyed = events.Single(e => e.Kind == SimEventKind.TankDestroyed);
            Assert.AreEqual(1, destroyed.PlayerIndex);
            Assert.AreEqual(0, destroyed.Amount, "TankDestroyed carries the shooter");
            Assert.AreEqual(1, sim.Tanks[0].Kills);
            Assert.IsTrue(sim.Tanks[0].IsAlive, "The player never dies");
            Assert.AreEqual(MatchPhase.AwaitingShot, sim.Phase, "Practice never ends");
        }

        [Test]
        public void DestroyedDummy_RespawnsAfterDelay_WithFullHealth_SomewhereElse()
        {
            MatchSimulation sim = Practice(players: 2, dummies: 1);
            DestroyDummy(sim, 1);
            Fix64 diedAt = sim.Tanks[1].Position.X;
            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            events.Clear();

            TickFor(sim, MatchSimulation.DummyRespawnTicks - 1);
            Assert.IsFalse(sim.Tanks[1].IsAlive, "Stays down for the respawn delay");

            TickFor(sim, 2);
            sim.DrainEvents(events);

            TankState dummy = sim.Tanks[1];
            Assert.IsTrue(dummy.IsAlive);
            Assert.AreEqual(dummy.MaxHealth, dummy.Health);
            Assert.AreNotEqual(diedAt, dummy.Position.X);
            Assert.AreEqual(sim.Terrain.HeightAt(dummy.Position.X), dummy.Position.Y, "Respawns standing on the ground");
            Assert.AreEqual(1, events.Count(e => e.Kind == SimEventKind.TankRespawned && e.PlayerIndex == 1));
        }

        [Test]
        public void Dummies_CanFireAndDrive_WithTheSameReload()
        {
            MatchSimulation sim = Practice(players: 3, dummies: 2);
            var shot = new ShotCommand(0, 60, 40, WeaponCatalog.PebbleId);
            Assert.IsTrue(sim.TrySubmit(1, shot));
            Assert.IsFalse(sim.TrySubmit(1, shot), "Dummies reload too");
            Assert.IsTrue(sim.TrySubmit(2, ShotCommand.Drive(0, 3)));
        }

        [Test]
        public void HurtPlayer_HealsBackToFull_AfterADelay()
        {
            MatchSimulation sim = Practice(players: 2, dummies: 1);

            // The dummy (seat 1) shells the player until they're hurt.
            for (int i = 0; i < 10 && sim.Tanks[0].Health == sim.Tanks[0].MaxHealth; i++)
            {
                sim.TrySubmit(1, AimAt(sim, 1, 0, WeaponCatalog.ThumperId));
                for (int t = 0; t < 6 * MatchSimulation.TicksPerSecond && sim.Projectiles.Count > 0; t++) sim.Tick();
            }

            TankState player = sim.Tanks[0];
            Assert.Less(player.Health, player.MaxHealth, "The dummy's shells hurt the player");
            int hurt = player.Health;

            TickFor(sim, MatchSimulation.PracticeHealDelayTicks - 1);
            Assert.AreEqual(hurt, player.Health, "No healing straight after a hit");

            TickFor(sim, player.MaxHealth + 2);
            Assert.AreEqual(player.MaxHealth, player.Health);
        }

        [Test]
        public void Dummies_CanDestroyEachOther()
        {
            // Three tanks: seat 0 is the player, seats 1 and 2 are dummies.
            MatchSimulation sim = Practice(players: 3, dummies: 2, seed: 5);
            for (int shot = 0; shot < 30 && sim.Tanks[2].IsAlive; shot++)
            {
                sim.TrySubmit(1, AimAt(sim, 1, 2, WeaponCatalog.ThumperId));
                for (int t = 0; t < 6 * MatchSimulation.TicksPerSecond && sim.Tanks[2].IsAlive; t++) sim.Tick();
                TickFor(sim, MatchSimulation.PracticeReloadTicks);
            }

            Assert.IsFalse(sim.Tanks[2].IsAlive, "A dummy's shells destroy another dummy");
            Assert.AreEqual(1, sim.Tanks[1].Kills);
        }

        [Test]
        public void DummiesOutsidePractice_AreRejected()
        {
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new MatchSettings(1, 3, dummyCount: 1));
            Assert.Throws<System.ArgumentOutOfRangeException>(() => new MatchSettings(1, 2, practice: true, dummyCount: 2));
        }

        [Test]
        public void TurnBasedMatch_StillRejectsShotsFromNonActivePlayers()
        {
            var sim = new MatchSimulation(new MatchSettings(1, 3, terrain: TerrainStyle.Flat, windEnabled: false));
            int other = (sim.ActivePlayer + 1) % 3;
            Assert.IsFalse(sim.TrySubmit(other, new ShotCommand(0, 60, 40, WeaponCatalog.PebbleId)));
            Assert.IsTrue(sim.TrySubmit(sim.ActivePlayer, new ShotCommand(0, 60, 40, WeaponCatalog.PebbleId)));
        }

        [Test]
        public void NoTurnStartedEvent_InPractice()
        {
            MatchSimulation sim = Practice();
            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            Assert.IsEmpty(events);
        }

        /// <summary>Several players firing on different ticks, overlapping in the air.</summary>
        private static List<ulong> RunPracticeScript(ulong seed)
        {
            var sim = new MatchSimulation(new MatchSettings(seed, 6, practice: true, dummyCount: 3));
            var players = new DeterministicRng(seed, stream: 5);
            var checksums = new List<ulong>();

            for (int tick = 0; tick < 30 * MatchSimulation.TicksPerSecond; tick++)
            {
                if (tick % 7 == 0)
                {
                    int shooter = players.NextInt(0, 3);
                    var command = new ShotCommand(0, players.NextInt(0, 181), players.NextInt(0, 101),
                        players.NextInt(0, WeaponCatalog.Count));
                    sim.TrySubmit(shooter, command); // may be rejected while reloading; that's part of the script
                }

                sim.Tick();
                checksums.Add(sim.ComputeChecksum());
            }

            return checksums;
        }

        [Test]
        public void Practice_SameSeedAndCommands_GiveIdenticalResults()
        {
            CollectionAssert.AreEqual(RunPracticeScript(2026), RunPracticeScript(2026));
        }

        [Test]
        public void Practice_DummyRespawnPositions_AreDeterministic()
        {
            List<Fix64> RespawnXs(ulong seed)
            {
                MatchSimulation sim = Practice(players: 2, seed: seed, dummies: 1);
                var xs = new List<Fix64>();
                for (int round = 0; round < 3; round++)
                {
                    DestroyDummy(sim, 1);
                    TickFor(sim, MatchSimulation.DummyRespawnTicks + 1);
                    xs.Add(sim.Tanks[1].Position.X);
                }

                return xs;
            }

            CollectionAssert.AreEqual(RespawnXs(9), RespawnXs(9));
        }
    }
}
