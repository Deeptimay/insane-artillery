using System;
using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.CameraControl
{
    /// <summary>
    /// Decides what the match camera looks at, like a sports broadcast: the shooter and their nearest opponent
    /// while aiming, the shell while it flies, the impact for a moment afterwards, then the next player.
    /// It only reads the simulation; the camera itself does the smoothing.
    /// </summary>
    public sealed class CameraDirector
    {
        private const float HoldOnImpactSeconds = 1.1f;
        private const float AimViewHeight = 44f;
        private const float FlightViewHeight = 40f;
        private const float ImpactViewHeight = 32f;
        private const float Padding = 7f;
        private const int CrateFramingDistance = 45;
        private const float LeadSeconds = 0.3f;
        private const int MaxPredictedShells = 2;
        private const int PredictTicks = 4 * MatchSimulation.TicksPerSecond;

        private readonly List<Vector2> _points = new List<Vector2>();
        private Vector2 _lastImpact;
        private float _sinceImpact = float.MaxValue;
        private float _flightTime;

        /// <summary>Call for each explosion (or mound) worth lingering on.</summary>
        public void Impact(Vector2 at)
        {
            _lastImpact = at;
            _sinceImpact = 0f;
        }

        /// <param name="focusSeats">Turn-based: just the active seat. Practice: every local player.</param>
        /// <param name="isFollowedShell">Which shells to follow, by owner seat (practice ignores dummies' shells).</param>
        public Rect Decide(MatchSimulation sim, IReadOnlyList<int> focusSeats, Func<int, bool> isFollowedShell, float deltaTime)
        {
            _sinceImpact += deltaTime;
            _points.Clear();
            float minHeight;

            bool shellsFlying = false;
            int predicted = 0;
            foreach (ProjectileState shell in sim.Projectiles)
            {
                if (!isFollowedShell(shell.OwnerIndex)) continue;
                Vector2 position = FixConvert.ToVector2(shell.Position);
                Vector2 velocity = FixConvert.ToVector2(shell.Velocity);
                _points.Add(position);
                // Lead the shell a little, like a camera operator panning ahead of a ball.
                _points.Add(position + velocity * LeadSeconds);

                // Once it's coming down, also show where it will land, so the camera arrives before the shell.
                if (velocity.y < 0f && !shell.IsBurrowing && predicted < MaxPredictedShells &&
                    TryPredictLanding(sim, shell, out Vector2 landing))
                {
                    _points.Add(landing);
                    predicted++;
                }

                shellsFlying = true;
            }

            if (shellsFlying)
            {
                _flightTime += deltaTime;
                // Keep the shooter in shot for the first moment, so the launch reads before the camera leaves.
                if (_flightTime < 0.5f)
                    foreach (int seat in focusSeats) _points.Add(Centre(sim, seat));
                minHeight = FlightViewHeight;
            }
            else if (_sinceImpact < HoldOnImpactSeconds)
            {
                _flightTime = 0f;
                _points.Add(_lastImpact);
                minHeight = ImpactViewHeight;
            }
            else
            {
                _flightTime = 0f;
                foreach (int seat in focusSeats)
                {
                    if (!sim.Tanks[seat].IsAlive) continue;
                    _points.Add(Centre(sim, seat));
                    int enemy = NearestEnemy(sim, seat);
                    if (enemy >= 0) _points.Add(Centre(sim, enemy));

                    // A nearby supply crate is worth showing: it's a reason to drive or to aim somewhere else.
                    foreach (CrateState crate in sim.Crates)
                        if (Fix64.Abs(crate.Position.X - sim.Tanks[seat].Position.X) < CrateFramingDistance)
                            _points.Add(FixConvert.ToVector2(crate.Position));
                }

                minHeight = AimViewHeight;
            }

            if (_points.Count == 0) return new Rect(0f, 0f, FixConvert.ToFloat(sim.Terrain.Width), FixConvert.ToFloat(sim.Terrain.MaxHeight));

            Vector2 min = _points[0], max = _points[0];
            foreach (Vector2 point in _points)
            {
                min = Vector2.Min(min, point);
                max = Vector2.Max(max, point);
            }

            // Extra room above for the marker, health bar and the arc of the next shot.
            min -= new Vector2(Padding, Padding);
            max += new Vector2(Padding, Padding * 1.6f);
            Rect area = Rect.MinMaxRect(min.x, min.y, max.x, max.y);
            if (area.height < minHeight)
            {
                float grow = (minHeight - area.height) / 2f;
                area.yMin -= grow;
                area.yMax += grow;
            }

            return area;
        }

        /// <summary>
        /// Plain-arc landing point, stepped with the simulation's own ballistics (a read-only copy of the shell).
        /// Specials like Lodestone's pull aren't included; the camera corrects as the shell bends.
        /// </summary>
        private static bool TryPredictLanding(MatchSimulation sim, ProjectileState shell, out Vector2 landing)
        {
            FixVector2 position = shell.Position;
            FixVector2 velocity = shell.Velocity;
            for (int i = 0; i < PredictTicks; i++)
            {
                Ballistics.Step(ref position, ref velocity, sim.Wind);
                if (!sim.Terrain.IsInsideX(position.X)) break;
                if (position.Y <= sim.Terrain.HeightAt(position.X))
                {
                    landing = FixConvert.ToVector2(position);
                    return true;
                }
            }

            landing = default;
            return false;
        }

        private static Vector2 Centre(MatchSimulation sim, int seat) =>
            FixConvert.ToVector2(MatchSimulation.CentreOf(sim.Tanks[seat]));

        private static int NearestEnemy(MatchSimulation sim, int seat)
        {
            Fix64 x = sim.Tanks[seat].Position.X;
            int best = -1;
            Fix64 bestDistance = Fix64.MaxValue;
            for (int i = 0; i < sim.Tanks.Count; i++)
            {
                if (i == seat || !sim.Tanks[i].IsAlive) continue;
                Fix64 distance = Fix64.Abs(sim.Tanks[i].Position.X - x);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }
    }
}
