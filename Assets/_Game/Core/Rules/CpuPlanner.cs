using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Core.Weapons;

namespace Game.Core.Rules
{
    /// <summary>
    /// Chooses a ShotCommand for a computer-controlled tank by test-firing imaginary shells.
    /// </summary>
    /// <remarks>
    /// It lives in Core because it must be deterministic: online, the host plans CPU turns and sends the
    /// resulting command like any other player's. It only reads the simulation; the caller supplies a
    /// separate RNG for aiming mistakes, so planning never advances the match's own RNG.
    /// </remarks>
    public static class CpuPlanner
    {
        // Aim search: a coarse grid over every sensible shot, then a fine one around the best of it. About 300
        // trial shots instead of ~1000 for a full fine grid, and more precise.
        private const int CoarseAngleStep = 6;
        private const int CoarsePowerStep = 5;
        private const int FineAngleRange = 5;
        private const int FinePowerRange = 4;
        private const int MaxPredictTicks = 12 * Ballistics.TicksPerSecond;

        /// <summary>Chance (out of 100) that a CPU drives before shooting on a given turn.</summary>
        public const int DriveChancePercent = 35;

        private const int MinDriveColumns = 6;
        private const int MaxDriveColumns = 24;
        private static readonly Fix64 TooCloseDistance = 25;
        private static readonly Fix64 WallHeight = 10;
        private static readonly Fix64 PitReach = 6;
        private static readonly Fix64 PitWallHeight = 3;

        public static ShotCommand Plan(MatchSimulation sim, CpuDifficulty difficulty, DeterministicRng rng)
        {
            TankState me = sim.Tanks[sim.ActivePlayer];
            return PlanAt(sim, me, ChooseTarget(sim, me, difficulty), difficulty, rng);
        }

        /// <summary>Practice bots: a shot from any tank at a chosen target (the turn number is ignored there).</summary>
        public static ShotCommand PlanFor(MatchSimulation sim, int shooterIndex, int targetIndex, CpuDifficulty difficulty,
            DeterministicRng rng) =>
            PlanAt(sim, sim.Tanks[shooterIndex], sim.Tanks[targetIndex], difficulty, rng);

        /// <summary>
        /// Whether to reposition before shooting, and how far: 0 = stay. Moves away from a nearby enemy (to get
        /// out of its blast range), otherwise in a random direction. Never more than the fuel left.
        /// </summary>
        public static int PlanDrive(MatchSimulation sim, int shooterIndex, DeterministicRng rng)
        {
            TankState me = sim.Tanks[shooterIndex];
            bool unlimited = sim.Settings.Practice;
            if (rng.NextInt(0, 100) >= DriveChancePercent || (!unlimited && me.Fuel <= 0)) return 0;

            TankState nearest = null;
            foreach (TankState tank in sim.Tanks)
            {
                if (tank == me || !tank.IsAlive) continue;
                if (nearest == null || Fix64.Abs(tank.Position.X - me.Position.X) < Fix64.Abs(nearest.Position.X - me.Position.X))
                    nearest = tank;
            }

            int direction = rng.NextBool() ? 1 : -1;
            if (nearest != null && Fix64.Abs(nearest.Position.X - me.Position.X) < TooCloseDistance)
                direction = nearest.Position.X > me.Position.X ? -1 : 1;

            int columns = rng.NextInt(MinDriveColumns, MaxDriveColumns + 1);
            if (!unlimited && columns > me.Fuel) columns = me.Fuel;
            return columns * direction;
        }

        private static ShotCommand PlanAt(MatchSimulation sim, TankState me, TankState target, CpuDifficulty difficulty,
            DeterministicRng rng)
        {
            int weaponId = ChooseWeapon(sim, me, target, difficulty, rng);
            FindBestAim(sim, me, target, out int bestAngle, out int bestPower);
            ApplyMistakes(difficulty, rng, ref bestAngle, ref bestPower);
            return new ShotCommand(sim.TurnNumber, bestAngle, bestPower, weaponId);
        }

        /// <summary>
        /// The angle and power whose plain shell lands closest to the target's centre, in the current wind.
        /// Used by the CPU, and to give players a sensible starting aim.
        /// </summary>
        public static void FindBestAim(MatchSimulation sim, TankState me, TankState target, out int bestAngle, out int bestPower)
        {
            FixVector2 targetCentre = MatchSimulation.CentreOf(target);
            bool targetIsRight = target.Position.X > me.Position.X;
            int minAngle = targetIsRight ? 15 : 95;
            int maxAngle = targetIsRight ? 85 : 165;

            bestAngle = targetIsRight ? 45 : 135;
            bestPower = 70;
            Fix64 bestError = Fix64.MaxValue;

            for (int angle = minAngle; angle <= maxAngle; angle += CoarseAngleStep)
            for (int power = 20; power <= ShotCommand.MaxPower; power += CoarsePowerStep)
                TryAim(sim, me, targetCentre, angle, power, ref bestError, ref bestAngle, ref bestPower);

            int coarseAngle = bestAngle, coarsePower = bestPower;
            for (int angle = coarseAngle - FineAngleRange; angle <= coarseAngle + FineAngleRange; angle++)
            {
                if (angle < minAngle || angle > maxAngle) continue;
                for (int power = coarsePower - FinePowerRange; power <= coarsePower + FinePowerRange; power++)
                {
                    if (power < 20 || power > ShotCommand.MaxPower) continue;
                    TryAim(sim, me, targetCentre, angle, power, ref bestError, ref bestAngle, ref bestPower);
                }
            }
        }

        private static void TryAim(MatchSimulation sim, TankState me, FixVector2 targetCentre, int angle, int power,
            ref Fix64 bestError, ref int bestAngle, ref int bestPower)
        {
            Fix64 error = (PredictImpact(sim, me, angle, power) - targetCentre).SqrMagnitude;
            if (error >= bestError) return;
            bestError = error;
            bestAngle = angle;
            bestPower = power;
        }

        /// <summary>Where a plain shell fired now would first touch ground or a tank (ignores weapon specials).</summary>
        public static FixVector2 PredictImpact(MatchSimulation sim, TankState shooter, int angle, int power)
        {
            FixVector2 position = MatchSimulation.BarrelTip(shooter, angle);
            FixVector2 velocity = Ballistics.LaunchVelocity(angle, power);
            Fix64 hitRadiusSquared = MatchSimulation.TankHitRadius * MatchSimulation.TankHitRadius;

            for (int tick = 0; tick < MaxPredictTicks; tick++)
            {
                Ballistics.Step(ref position, ref velocity, sim.Wind);

                // Off the map: report a far-away point so this aim scores badly.
                if (!sim.Terrain.IsInsideX(position.X)) return new FixVector2(position.X, Fix64.FromInt(-1000));
                if (position.Y <= sim.Terrain.HeightAt(position.X)) return position;

                foreach (TankState tank in sim.Tanks)
                {
                    if (tank.IsAlive && (MatchSimulation.CentreOf(tank) - position).SqrMagnitude < hitRadiusSquared)
                        return position;
                }
            }

            return position;
        }

        private static TankState ChooseTarget(MatchSimulation sim, TankState me, CpuDifficulty difficulty)
        {
            TankState best = null;
            foreach (TankState tank in sim.Tanks)
            {
                if (!tank.IsAlive || tank == me) continue;
                if (best == null || IsBetterTarget(tank, best, me, difficulty)) best = tank;
            }

            return best;
        }

        private static bool IsBetterTarget(TankState candidate, TankState current, TankState me, CpuDifficulty difficulty)
        {
            // Hard players finish off the weakest tank; others shoot whoever is closest.
            if (difficulty == CpuDifficulty.Hard && candidate.Health != current.Health)
                return candidate.Health < current.Health;

            Fix64 candidateDistance = Fix64.Abs(candidate.Position.X - me.Position.X);
            Fix64 currentDistance = Fix64.Abs(current.Position.X - me.Position.X);
            return candidateDistance < currentDistance;
        }

        /// <summary>
        /// Easy always uses the basic shell. Otherwise the CPU reads the situation first: a Drill through a hill in
        /// the way, the biggest gun to finish off a weak target, an Echo or Paint Bomb on a target that can't drive
        /// away. Failing those, any weapon it can aim with a plain arc.
        /// </summary>
        private static int ChooseWeapon(MatchSimulation sim, TankState me, TankState target, CpuDifficulty difficulty,
            DeterministicRng rng)
        {
            if (difficulty == CpuDifficulty.Easy) return WeaponCatalog.PebbleId;

            // One roll per decision keeps the CPU a little unpredictable, and the RNG use the same every turn.
            bool situational = rng.NextInt(0, 100) < (difficulty == CpuDifficulty.Hard ? 85 : 55);
            if (situational)
            {
                if (IsBlockedByTerrain(sim, me, target) && me.HasAmmo(WeaponCatalog.DrillId)) return WeaponCatalog.DrillId;
                if (target.Health <= 35 && me.HasAmmo(WeaponCatalog.ThumperId)) return WeaponCatalog.ThumperId;
                // Fuel refills every turn, so running dry doesn't trap anyone for long; terrain does.
                bool stuck = !sim.Settings.Practice && IsBoxedIn(sim, target);
                if (stuck && me.HasAmmo(WeaponCatalog.EchoId)) return WeaponCatalog.EchoId;
                if (stuck && me.HasAmmo(WeaponCatalog.PaintBombId)) return WeaponCatalog.PaintBombId;
            }

            var options = new List<int>();
            foreach (WeaponDefinition weapon in WeaponCatalog.All)
            {
                // Mounds, bounces and Blink are hard to plan with a plain arc, so the CPU sticks to weapons that
                // do their damage where they land (Drill and Lodestone only get better on the way).
                WeaponBehavior b = weapon.Behavior;
                bool aimable = b == WeaponBehavior.Standard || b == WeaponBehavior.Cluster || b == WeaponBehavior.Drill ||
                               b == WeaponBehavior.Echo || b == WeaponBehavior.Paint || b == WeaponBehavior.Homing ||
                               b == WeaponBehavior.Burst;
                if (aimable && weapon.Damage > 0 && me.HasAmmo(weapon.Id)) options.Add(weapon.Id);
            }

            return options[rng.NextInt(0, options.Count)];
        }

        /// <summary>
        /// True if the ground between two tanks rises well above both of them: a high wall a plain shell has to
        /// lob over, which a Drill can tunnel through instead.
        /// </summary>
        public static bool IsBlockedByTerrain(MatchSimulation sim, TankState from, TankState to)
        {
            Fix64 left = Fix64.Min(from.Position.X, to.Position.X);
            Fix64 right = Fix64.Max(from.Position.X, to.Position.X);
            Fix64 higher = Fix64.Max(from.Position.Y, to.Position.Y);
            Fix64 wall = higher + WallHeight;
            for (Fix64 x = left + 3; x < right - 3; x += 1)
                if (sim.Terrain.HeightAt(x) > wall) return true;
            return false;
        }

        /// <summary>
        /// True if a tank sits in a pit: ground rises well above it within a few units on both sides. Tanks can climb
        /// out, but steep walls cost so much fuel that it usually stays put for a delayed Echo or lingering paint.
        /// </summary>
        public static bool IsBoxedIn(MatchSimulation sim, TankState tank) =>
            HasWall(sim, tank, -1) && HasWall(sim, tank, 1);

        private static bool HasWall(MatchSimulation sim, TankState tank, int direction)
        {
            Fix64 wall = tank.Position.Y + PitWallHeight;
            for (Fix64 d = 1; d <= PitReach; d += 1)
            {
                Fix64 x = tank.Position.X + d * direction;
                if (!sim.Terrain.IsInsideX(x)) return true; // the map edge is a wall too
                if (sim.Terrain.HeightAt(x) > wall) return true;
            }

            return false;
        }

        private static void ApplyMistakes(CpuDifficulty difficulty, DeterministicRng rng, ref int angle, ref int power)
        {
            int angleError = difficulty == CpuDifficulty.Easy ? 8 : difficulty == CpuDifficulty.Normal ? 3 : 0;
            int powerError = difficulty == CpuDifficulty.Easy ? 12 : difficulty == CpuDifficulty.Normal ? 4 : 1;

            angle += rng.NextInt(-angleError, angleError + 1);
            power += rng.NextInt(-powerError, powerError + 1);

            if (angle < ShotCommand.MinAngleDegrees) angle = ShotCommand.MinAngleDegrees;
            if (angle > ShotCommand.MaxAngleDegrees) angle = ShotCommand.MaxAngleDegrees;
            if (power < ShotCommand.MinPower) power = ShotCommand.MinPower;
            if (power > ShotCommand.MaxPower) power = ShotCommand.MaxPower;
        }
    }
}
