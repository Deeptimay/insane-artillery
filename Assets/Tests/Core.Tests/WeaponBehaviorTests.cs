using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>Drill, Echo, Paint Bomb, Lodestone, Blink and Popcorn.</summary>
    public class WeaponBehaviorTests
    {
        private static MatchSimulation Flat(ulong seed = 4, bool practice = false, int dummies = 0) =>
            new MatchSimulation(new MatchSettings(seed, practice ? 1 + dummies : 2, terrain: TerrainStyle.Flat,
                windEnabled: false, practice: practice, dummyCount: dummies));

        private static int Shooter(MatchSimulation sim) => sim.ActivePlayer;
        private static int Enemy(MatchSimulation sim) => 1 - sim.ActivePlayer;

        /// <summary>+1 if the enemy is to the right of the shooter.</summary>
        private static int Toward(MatchSimulation sim, int from, int to) =>
            sim.Tanks[to].Position.X > sim.Tanks[from].Position.X ? 1 : -1;

        /// <summary>Fires the weapon so that a plain arc would land as close as possible to x.</summary>
        private static void FireAt(MatchSimulation sim, int seat, Fix64 x, int weaponId)
        {
            TankState me = sim.Tanks[seat];
            var target = new FixVector2(x, sim.Terrain.HeightAt(x));
            int bestAngle = 45, bestPower = 50;
            Fix64 best = Fix64.MaxValue;
            for (int angle = 20; angle <= 160; angle++)
            for (int power = 20; power <= ShotCommand.MaxPower; power += 2)
            {
                Fix64 miss = FixVector2.Distance(CpuPlanner.PredictImpact(sim, me, angle, power), target);
                if (miss >= best) continue;
                best = miss;
                bestAngle = angle;
                bestPower = power;
            }

            Assert.IsTrue(sim.TrySubmit(seat, new ShotCommand(sim.TurnNumber, bestAngle, bestPower, weaponId)));
        }

        private static List<SimEvent> RunShot(MatchSimulation sim)
        {
            var events = new List<SimEvent>();
            sim.DrainEvents(events);
            for (int i = 0; i < 25 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; i++)
            {
                sim.Tick();
                sim.DrainEvents(events);
            }

            return events;
        }

        /// <summary>Fires a harmless shot off the near edge so the turn passes without anything else happening.</summary>
        private static List<SimEvent> PassTurn(MatchSimulation sim)
        {
            TankState me = sim.Tanks[sim.ActivePlayer];
            int angle = me.Position.X < sim.Terrain.Width / 2 ? 150 : 30;
            Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, angle, ShotCommand.MaxPower, WeaponCatalog.PebbleId)));
            return RunShot(sim);
        }

        [Test]
        public void NewWeapons_AreAppended_InOrder()
        {
            Assert.AreEqual(WeaponCatalog.DrillId, WeaponCatalog.Get(WeaponCatalog.DrillId).Id);
            Assert.AreEqual(WeaponCatalog.PopcornId, WeaponCatalog.Count - 1);
            Assert.AreEqual(WeaponBehavior.Mound, WeaponCatalog.Get(WeaponCatalog.MolehillId).Behavior, "Old ids unchanged");
        }

        [Test]
        public void Drill_TunnelsOn_AndErupts_UnderTheEnemy()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            int dir = Toward(sim, me, enemy);
            FireAt(sim, me, sim.Tanks[enemy].Position.X - 9 * dir, WeaponCatalog.DrillId);
            List<SimEvent> events = RunShot(sim);

            SimEvent burrowed = events.Find(e => e.Kind == SimEventKind.Burrowed);
            SimEvent blast = events.Find(e => e.Kind == SimEventKind.Exploded);
            Assert.AreEqual(SimEventKind.Burrowed, burrowed.Kind, "It should have gone underground");
            Assert.IsTrue(Fix64.Abs(blast.Position.X - sim.Tanks[enemy].Position.X) < MatchSimulation.TankHitRadius + 1,
                "It should erupt under the enemy, not where it landed");
            Assert.Less(sim.Tanks[enemy].Health, sim.Tanks[enemy].MaxHealth);
        }

        [Test]
        public void Drill_WithNothingAhead_ErruptsAtTheEndOfItsTunnel()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            int away = -Toward(sim, me, enemy);
            FireAt(sim, me, sim.Tanks[me].Position.X + 12 * away, WeaponCatalog.DrillId);
            List<SimEvent> events = RunShot(sim);

            SimEvent burrowed = events.Find(e => e.Kind == SimEventKind.Burrowed);
            SimEvent blast = events.Find(e => e.Kind == SimEventKind.Exploded);
            Fix64 tunnel = Fix64.Abs(blast.Position.X - burrowed.Position.X);
            Assert.IsTrue(tunnel > 10, "Tunnel was " + tunnel);
        }

        [Test]
        public void Echo_GoesOffAgain_WhenTheNextTurnEnds()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            FireAt(sim, me, sim.Tanks[enemy].Position.X, WeaponCatalog.EchoId);
            RunShot(sim);
            int afterFirst = sim.Tanks[enemy].Health;
            Assert.Less(afterFirst, sim.Tanks[enemy].MaxHealth);
            Assert.AreEqual(1, sim.Echoes.Count);

            PassTurn(sim); // the enemy stays put
            Assert.AreEqual(0, sim.Echoes.Count);
            Assert.Less(sim.Tanks[enemy].Health, afterFirst, "Second blast at the same spot");
        }

        [Test]
        public void Echo_CanBeDodged_ByDrivingAway()
        {
            // Land beside the enemy rather than on it: a direct hit leaves it in a crater too steep to drive out of.
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            FireAt(sim, me, sim.Tanks[enemy].Position.X - 4 * Toward(sim, me, enemy), WeaponCatalog.EchoId);
            RunShot(sim);
            int afterFirst = sim.Tanks[enemy].Health;
            Assert.Less(afterFirst, sim.Tanks[enemy].MaxHealth);

            int away = -Toward(sim, enemy, me);
            Assert.IsTrue(sim.TrySubmit(ShotCommand.Drive(sim.TurnNumber, 32 * away)));
            PassTurn(sim);
            Assert.AreEqual(afterFirst, sim.Tanks[enemy].Health);
        }

        [Test]
        public void PaintBomb_HurtsAnEnemyThatEndsItsTurnOnIt_ThenWearsOff()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            FireAt(sim, me, sim.Tanks[enemy].Position.X - 3 * Toward(sim, me, enemy), WeaponCatalog.PaintBombId);
            RunShot(sim);
            int column = sim.Terrain.ColumnAt(sim.Tanks[enemy].Position.X);
            Assert.AreEqual(me, sim.PaintOwnerAt(column));

            int before = sim.Tanks[enemy].Health;
            List<SimEvent> events = PassTurn(sim);
            Assert.AreEqual(before - MatchSimulation.PaintDamage, sim.Tanks[enemy].Health);
            Assert.IsTrue(events.Exists(e => e.Kind == SimEventKind.TankDamaged && e.SourceIndex == me));

            // The shooter's own paint never hurts them, and it all wears off after a couple of rounds.
            for (int i = 0; i < MatchSimulation.PaintRounds * 2 && sim.Phase != MatchPhase.MatchOver; i++) PassTurn(sim);
            Assert.AreEqual(-1, sim.PaintOwnerAt(column));
        }

        [Test]
        public void Lodestone_CurvesTowardTheEnemy()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            Fix64 aimX = sim.Tanks[enemy].Position.X - 7 * Toward(sim, me, enemy);
            FireAt(sim, me, aimX, WeaponCatalog.LodestoneId);
            List<SimEvent> events = RunShot(sim);

            SimEvent blast = events.Find(e => e.Kind == SimEventKind.Exploded);
            Fix64 miss = Fix64.Abs(blast.Position.X - sim.Tanks[enemy].Position.X);
            Assert.IsTrue(miss < 5, "A plain shell would miss by about 7; Lodestone missed by " + miss);
        }

        [Test]
        public void Blink_MovesTheShooter_ToWhereItLands()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            Fix64 target = sim.Tanks[me].Position.X + 20 * Toward(sim, me, enemy);
            FireAt(sim, me, target, WeaponCatalog.BlinkId);
            List<SimEvent> events = RunShot(sim);

            Assert.IsTrue(events.Exists(e => e.Kind == SimEventKind.Teleported && e.PlayerIndex == me));
            Assert.IsFalse(events.Exists(e => e.Kind == SimEventKind.Exploded));
            Assert.IsTrue(Fix64.Abs(sim.Tanks[me].Position.X - target) < 3);
            Assert.AreEqual(sim.Terrain.HeightAt(sim.Tanks[me].Position.X), sim.Tanks[me].Position.Y);
        }

        [Test]
        public void Blink_OntoATank_LandsBesideIt()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            FireAt(sim, me, sim.Tanks[enemy].Position.X, WeaponCatalog.BlinkId);
            RunShot(sim);

            Fix64 gap = Fix64.Abs(sim.Tanks[me].Position.X - sim.Tanks[enemy].Position.X);
            Assert.IsTrue(gap >= MatchSimulation.TankHitRadius * 2, "Gap " + gap);
            Assert.AreEqual(sim.Tanks[enemy].MaxHealth, sim.Tanks[enemy].Health, "Blink does no damage");
        }

        [Test]
        public void Popcorn_ThrowsUpMiniShells_ThatEachExplode()
        {
            MatchSimulation sim = Flat();
            int me = Shooter(sim), enemy = Enemy(sim);
            FireAt(sim, me, sim.Tanks[enemy].Position.X - 10 * Toward(sim, me, enemy), WeaponCatalog.PopcornId);
            List<SimEvent> events = RunShot(sim);

            int blasts = events.FindAll(e => e.Kind == SimEventKind.Exploded).Count;
            int pieces = WeaponCatalog.Get(WeaponCatalog.PopcornId).FragmentCount;
            Assert.AreEqual(1 + pieces, blasts);
            Assert.IsTrue(events.Exists(e => e.Kind == SimEventKind.Split));
        }

        [Test]
        public void Practice_EchoFiresAfterADelay_AndPaintBurnsDummies()
        {
            MatchSimulation sim = Flat(practice: true, dummies: 1);
            int dummy = 1;
            FireAt(sim, 0, sim.Tanks[dummy].Position.X - 2 * Toward(sim, 0, dummy), WeaponCatalog.PaintBombId);
            for (int i = 0; i < 6 * MatchSimulation.TicksPerSecond; i++) sim.Tick();
            Assert.AreEqual(0, sim.PaintOwnerAt(sim.Terrain.ColumnAt(sim.Tanks[dummy].Position.X)));
            int painted = sim.Tanks[dummy].Health;

            for (int i = 0; i < MatchSimulation.PracticePaintBurnTicks + 1; i++) sim.Tick();
            Assert.Less(sim.Tanks[dummy].Health, painted, "Paint burns standing dummies over time");

            FireAt(sim, 0, sim.Tanks[0].Position.X + 25 * Toward(sim, 0, dummy), WeaponCatalog.EchoId);
            for (int i = 0; i < 6 * MatchSimulation.TicksPerSecond && sim.Echoes.Count == 0; i++) sim.Tick();
            Assert.AreEqual(1, sim.Echoes.Count);
            for (int i = 0; i < MatchSimulation.PracticeEchoDelayTicks + 1; i++) sim.Tick();
            Assert.AreEqual(0, sim.Echoes.Count);
        }

        [Test]
        public void NewWeapons_AreDeterministic()
        {
            ulong Play()
            {
                MatchSimulation sim = Flat(11);
                int[] weapons =
                {
                    WeaponCatalog.DrillId, WeaponCatalog.EchoId, WeaponCatalog.PaintBombId,
                    WeaponCatalog.LodestoneId, WeaponCatalog.BlinkId, WeaponCatalog.PopcornId,
                };
                foreach (int weapon in weapons)
                {
                    if (sim.Phase == MatchPhase.MatchOver) break;
                    int me = sim.ActivePlayer, enemy = 1 - me;
                    FireAt(sim, me, sim.Tanks[enemy].Position.X - 4 * Toward(sim, me, enemy), weapon);
                    RunShot(sim);
                }

                return sim.ComputeChecksum();
            }

            Assert.AreEqual(Play(), Play());
        }
    }
}
