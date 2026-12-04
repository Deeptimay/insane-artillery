using System;
using Game.Core.Rules;
using Game.Core.Simulation;
using UnityEngine;

namespace Game.Presentation.App
{
    /// <summary>
    /// What one computer-controlled tank does in a "round" (its turn, or one attack in practice): sometimes
    /// drive a little, pause, swing the barrel onto a planned shot, then fire. It only produces commands; the
    /// caller submits them, so CPU tanks follow exactly the same rules (and online path) as players.
    /// </summary>
    /// <remarks>
    /// Decisions come from Core's CpuPlanner with a seeded RNG, so they're repeatable. The pacing (seconds) is
    /// presentation only: it never affects the simulation, because commands apply instantly when submitted.
    /// </remarks>
    public sealed class CpuBrain
    {
        private const float DriveColumnsPerSecond = 16f; // same speed TankView animates drives at
        private const float PauseAfterDrive = 0.3f;

        private enum Step
        {
            Idle,
            Driving,
            Aiming,
        }

        private readonly DeterministicRng _rng;
        private Step _step;
        private int _driveLeft;
        private float _carry;
        private float _timer;
        private bool _planned;
        private ShotCommand _plan;
        private float _startAngle;
        private float _startPower;
        private Fix64 _lastX;
        private bool _hasLastX;

        public CpuBrain(DeterministicRng rng)
        {
            _rng = rng;
        }

        public bool IsIdle => _step == Step.Idle;

        /// <summary>Starts a round: decides now whether to drive first.</summary>
        public void Begin(MatchSimulation sim, int seat)
        {
            _driveLeft = CpuPlanner.PlanDrive(sim, seat, _rng);
            _step = _driveLeft != 0 ? Step.Driving : Step.Aiming;
            _timer = 0f;
            _carry = 0f;
            _planned = false;
            _hasLastX = false;
        }

        public void Cancel() => _step = Step.Idle;

        /// <param name="planShot">Called once, after any driving, so the shot is planned from the new spot.</param>
        /// <returns>A command to submit this frame (a drive or the final shot), or null.</returns>
        public ShotCommand? Update(MatchSimulation sim, int seat, AimState aim, float deltaTime, Func<ShotCommand> planShot,
            float aimSeconds)
        {
            switch (_step)
            {
                case Step.Driving:
                    return UpdateDriving(sim, seat, deltaTime);
                case Step.Aiming:
                    return UpdateAiming(aim, deltaTime, planShot, aimSeconds);
                default:
                    return null;
            }
        }

        private ShotCommand? UpdateDriving(MatchSimulation sim, int seat, float deltaTime)
        {
            Fix64 x = sim.Tanks[seat].Position.X;

            // The last drive didn't move us (a wall, the edge, another tank, or no fuel): stop trying.
            if (_hasLastX && x == _lastX)
            {
                StartAiming();
                return null;
            }

            _carry += DriveColumnsPerSecond * deltaTime;
            int columns = Mathf.Min((int)_carry, Mathf.Abs(_driveLeft));
            if (columns == 0) return null;

            _carry -= columns;
            int signed = columns * Math.Sign(_driveLeft);
            _driveLeft -= signed;
            _lastX = x;
            _hasLastX = true;
            if (_driveLeft == 0) StartAiming();
            return ShotCommand.Drive(sim.TurnNumber, signed);
        }

        private void StartAiming()
        {
            _step = Step.Aiming;
            _timer = -PauseAfterDrive;
        }

        private ShotCommand? UpdateAiming(AimState aim, float deltaTime, Func<ShotCommand> planShot, float aimSeconds)
        {
            _timer += deltaTime;
            if (_timer < 0f) return null;

            if (!_planned)
            {
                _plan = planShot();
                _planned = true;
                _startAngle = aim.Angle;
                _startPower = aim.Power;
            }

            // Swing the barrel to the planned aim so players can see what the CPU is doing.
            float t = Mathf.SmoothStep(0f, 1f, _timer / (aimSeconds * 0.8f));
            aim.Angle = Mathf.Lerp(_startAngle, _plan.AngleDegrees, t);
            aim.Power = Mathf.Lerp(_startPower, _plan.Power, t);
            aim.WeaponId = _plan.WeaponId;

            if (_timer < aimSeconds) return null;
            _step = Step.Idle;
            return _plan;
        }
    }
}
