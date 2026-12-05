using System;
using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using Game.Presentation.App;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// "Attract mode": a real match between CPU tanks plays silently behind the main menu, so the first thing
    /// players see is the game itself. It runs the same Core simulation and views as a real match; nothing
    /// here is shared with, or affects, any match the players start.
    /// </summary>
    public sealed class MenuDemoBattle : IDisposable
    {
        private const float StepSeconds = 1f / MatchSimulation.TicksPerSecond;
        private const int MaxStepsPerFrame = 8;
        // Scenery, so slower than a real CPU turn; calm leaves long, quiet gaps between shots.
        private static float ThinkSeconds => Common.Feel.Lively ? 1.6f : 4.5f;
        private const float RestartDelay = 3.5f;      // after the battle ends, before the next one
        private const int MaxTurns = 40;              // long stalemates restart too
        private const float FadeSeconds = 0.6f;

        private readonly GameBootstrap _app;
        private readonly RectTransform _uiLayer;
        private readonly Image _fade;
        private readonly List<SimEvent> _events = new List<SimEvent>();

        private MatchSimulation _sim;
        private MatchView _view;
        private AimState[] _aims;
        private bool[] _marked;
        private DeterministicRng _cpuRng;
        private CpuBrain _brain;
        private int _brainTurn;
        private float _accumulator;
        private float _overTimer;
        private float _fadeIn;

        public MenuDemoBattle(GameBootstrap app)
        {
            _app = app;
            // Damage numbers and the fade go on their own layer, created before the menu so it draws beneath it.
            _uiLayer = UiFactory.CreateRect(app.UiRoot, "MenuDemoLayer", Vector2.zero, Vector2.one);
            _fade = UiFactory.CreatePanel(_uiLayer, "Fade", Color.black, Vector2.zero, Vector2.one);
            StartBattle();
            app.CameraRig.Moved += OnCameraMoved;
        }

        public Vector2 WorldSize => _view.WorldSize;

        public void Update(float deltaTime)
        {
            _accumulator = Mathf.Min(_accumulator + deltaTime, StepSeconds * MaxStepsPerFrame);
            while (_accumulator >= StepSeconds)
            {
                _sim.Tick();
                _accumulator -= StepSeconds;
            }

            HandleEvents();
            for (int i = 0; i < _marked.Length; i++) _marked[i] = _sim.Phase == MatchPhase.AwaitingShot && i == _sim.ActivePlayer;

            if (_sim.Phase == MatchPhase.AwaitingShot) UpdateCpu(deltaTime);

            _view.Sync(_sim, _aims, _marked, deltaTime);

            // Fade in at the start, out before the restart, so swapping battlefields isn't a jarring cut.
            _fadeIn += deltaTime;
            float alpha = 1f - Mathf.Clamp01(_fadeIn / FadeSeconds);
            if (_sim.Phase == MatchPhase.MatchOver || _sim.TurnNumber > MaxTurns)
            {
                _overTimer += deltaTime;
                alpha = Mathf.Max(alpha, Mathf.Clamp01((_overTimer - (RestartDelay - FadeSeconds)) / FadeSeconds));
                if (_overTimer >= RestartDelay)
                {
                    _view.Dispose();
                    StartBattle();
                    return;
                }
            }

            _fade.color = new Color(0f, 0f, 0f, alpha);
            // Damage numbers are added to the same layer later; keep the fade over them.
            if (alpha > 0f) _fade.transform.SetAsLastSibling();
        }

        public void Dispose()
        {
            _app.CameraRig.Moved -= OnCameraMoved;
            _view.Dispose();
            UnityEngine.Object.Destroy(_uiLayer.gameObject);
        }

        private void OnCameraMoved(Vector2 centre, float deltaTime) =>
            _view.UpdateBackdrop(FixConvert.ToFloat(_sim.Wind), deltaTime);

        private void StartBattle()
        {
            ulong seed = GameBootstrap.NewSeed();
            int tanks = 3 + (int)(seed % 2); // 3 or 4 tanks
            _sim = new MatchSimulation(new MatchSettings(seed, tanks, TerrainStyle.Random, windEnabled: true));
            _cpuRng = new DeterministicRng(seed, stream: 11);
            _brain = new CpuBrain(_cpuRng);
            _brainTurn = -1;

            var colors = new Color[tanks];
            _aims = new AimState[tanks];
            _marked = new bool[tanks];
            for (int i = 0; i < tanks; i++)
            {
                colors[i] = PlayerColors.Get(i);
                bool faceRight = FixConvert.ToFloat(_sim.Tanks[i].Position.X) < FixConvert.ToFloat(_sim.Terrain.Width) / 2f;
                _aims[i] = new AimState { Angle = faceRight ? 50f : 130f, Power = 60f, WeaponId = WeaponCatalog.PebbleId };
            }

            _view = new MatchView(_sim, _uiLayer, _app.CameraRig.Camera, colors, music: _app.Music);
            _app.CameraRig.FitWorld(_view.WorldSize);
            _accumulator = 0f;
            _overTimer = 0f;
            _fadeIn = 0f;
        }

        private void UpdateCpu(float deltaTime)
        {
            int active = _sim.ActivePlayer;
            if (_brainTurn != _sim.TurnNumber)
            {
                _brainTurn = _sim.TurnNumber;
                _brain.Begin(_sim, active);
            }

            ShotCommand? command = _brain.Update(_sim, active, _aims[active], deltaTime,
                () => CpuPlanner.Plan(_sim, CpuDifficulty.Normal, _cpuRng), ThinkSeconds);
            // A refused shot would leave the turn stuck forever; start the round over instead.
            if (command != null && !_sim.TrySubmit(command.Value) && !command.Value.IsDrive) _brainTurn = -1;
        }

        /// <summary>Visual effects only: no sound or rumble, so the menu stays calm and controllers stay still.</summary>
        private void HandleEvents()
        {
            _sim.DrainEvents(_events);
            foreach (SimEvent e in _events)
            {
                Vector2 at = FixConvert.ToVector2(e.Position);
                float radius = FixConvert.ToFloat(e.Radius);
                _view.WeaponEffect(e);
                switch (e.Kind)
                {
                    case SimEventKind.ShotFired:
                        _view.TankFired(e.PlayerIndex);
                        break;
                    case SimEventKind.Exploded:
                        _view.Scorch(at, radius);
                        _app.CameraRig.Shake(radius * 0.04f);
                        break;
                    case SimEventKind.MoundRaised:
                        _view.Effects.Mound(at, radius);
                        break;
                    case SimEventKind.Bounced:
                        _view.Effects.Puff(at);
                        break;
                    case SimEventKind.Split:
                        _view.Effects.Pop(at);
                        break;
                    case SimEventKind.TankDamaged:
                        _view.Effects.DamageNumber(at, e.Amount, PlayerColors.Get(e.PlayerIndex));
                        break;
                    case SimEventKind.TankDestroyed:
                        _view.Effects.BigExplosion(at);
                        _view.Effects.Debris(at, PlayerColors.Get(e.PlayerIndex));
                        _app.CameraRig.Shake(0.6f);
                        break;
                }
            }

            _events.Clear();
        }
    }
}
