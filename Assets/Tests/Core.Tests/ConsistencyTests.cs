using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using NUnit.Framework;

namespace Game.Core.Tests
{
    /// <summary>Same angle + power + weapon from the same spot must always land in the same place.</summary>
    public class ConsistencyTests
    {
        private static void FinishTurn(MatchSimulation sim)
        {
            for (int t = 0; t < 30 * MatchSimulation.TicksPerSecond && sim.Phase == MatchPhase.ShotInFlight; t++) sim.Tick();
        }

        [Test]
        public void Wind_StaysTheSame_ForTheWholeMatch()
        {
            var sim = new MatchSimulation(new MatchSettings(42, 3, TerrainStyle.Hills, windEnabled: true));
            Fix64 wind = sim.Wind;
            for (int turn = 0; turn < 8 && sim.Phase != MatchPhase.MatchOver; turn++)
            {
                // Straight up and weak: lands near the shooter's own feet without much effect on the match.
                sim.TrySubmit(new ShotCommand(sim.TurnNumber, 90, 5, WeaponCatalog.PebbleId));
                FinishTurn(sim);
                Assert.AreEqual(wind, sim.Wind, $"Wind changed on turn {sim.TurnNumber}");
            }
        }

        [Test]
        public void SameShot_OnALaterTurn_FliesTheSamePath()
        {
            // Player A fires the same shot on two of their turns, away from everyone so nothing moves A's tank.
            // (Where it *lands* can differ: the second shell may fall into the first one's crater and fly a
            // little further. The path through the air must be identical.)
            var sim = new MatchSimulation(new MatchSettings(8, 2, TerrainStyle.Flat, windEnabled: true));
            int shooter = sim.ActivePlayer;
            int away = sim.Tanks[shooter].Position.X < sim.Terrain.Width / 2 ? 150 : 30;

            FixVector2 FireAndSampleFlight()
            {
                Assert.IsTrue(sim.TrySubmit(new ShotCommand(sim.TurnNumber, away, 35, WeaponCatalog.PebbleId)));
                for (int t = 0; t < 40; t++) sim.Tick(); // well before it comes down
                FixVector2 sample = sim.Projectiles[0].Position;
                FinishTurn(sim);
                return sample;
            }

            FixVector2 first = FireAndSampleFlight();

            // The other player's turn: a harmless shot straight up beside their own tank.
            sim.TrySubmit(new ShotCommand(sim.TurnNumber, 90, 3, WeaponCatalog.PebbleId));
            FinishTurn(sim);
            Assert.AreEqual(shooter, sim.ActivePlayer);

            FixVector2 second = FireAndSampleFlight();
            Assert.AreEqual(first, second, "Same shot, same wind, same spot: exactly the same flight");
        }

        [Test]
        public void FindBestAim_IsDeterministic_AndHitsNearTheTarget()
        {
            var sim = new MatchSimulation(new MatchSettings(3, 2, TerrainStyle.Hills, windEnabled: true));
            TankState me = sim.Tanks[0], target = sim.Tanks[1];
            CpuPlanner.FindBestAim(sim, me, target, out int angleA, out int powerA);
            CpuPlanner.FindBestAim(sim, me, target, out int angleB, out int powerB);
            Assert.AreEqual(angleA, angleB);
            Assert.AreEqual(powerA, powerB);

            FixVector2 impact = CpuPlanner.PredictImpact(sim, me, angleA, powerA);
            Fix64 miss = Fix64.Abs(impact.X - target.Position.X);
            Assert.IsTrue(miss < (Fix64)6, $"Best aim lands {miss} from the target");
        }
    }
}

namespace Game.Core.Tests
{
    public class DamageSourceTests
    {
        [Test]
        public void TankDamaged_NamesTheShooter()
        {
            var sim = new MatchSimulation(new MatchSettings(4, 3, TerrainStyle.Flat, windEnabled: false, practice: true, dummyCount: 2));
            CpuPlanner.FindBestAim(sim, sim.Tanks[0], sim.Tanks[1], out int angle, out int power);
            var events = new System.Collections.Generic.List<SimEvent>();
            for (int shot = 0; shot < 6 && !events.Exists(e => e.Kind == SimEventKind.TankDamaged && e.PlayerIndex == 1); shot++)
            {
                sim.TrySubmit(0, new ShotCommand(0, angle, power, WeaponCatalog.ThumperId));
                for (int t = 0; t < 600 && sim.Projectiles.Count > 0; t++) sim.Tick();
                for (int t = 0; t < MatchSimulation.PracticeReloadTicks; t++) sim.Tick();
                sim.DrainEvents(events);
            }

            SimEvent hit = events.Find(e => e.Kind == SimEventKind.TankDamaged && e.PlayerIndex == 1);
            Assert.AreEqual(SimEventKind.TankDamaged, hit.Kind, "The dummy was hit");
            Assert.AreEqual(0, hit.SourceIndex);
        }
    }
}
