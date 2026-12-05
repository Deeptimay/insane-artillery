using System.Collections.Generic;
using System.Text;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Core.Weapons;
using Game.Platform;
using Game.Presentation.CameraControl;
using Game.Presentation.Common;
using Game.Presentation.Terrain;
using Game.Presentation.UI;
using UnityEngine;

namespace Game.Presentation.App
{
    /// <summary>
    /// Runs one match: steps the simulation at a fixed 60 Hz, turns input (or CPU plans, or network
    /// messages) into ShotCommands, and turns simulation events into visuals and sound.
    /// </summary>
    /// <remarks>
    /// Every shot goes through <see cref="Submit"/>. Offline it goes straight to the simulation; online it
    /// goes to the host, and is applied only when the host broadcasts it back. Either way the simulation is
    /// changed only by commands.
    ///
    /// Practice matches have no turns: every local player aims and fires from their own controller at the
    /// same time, and the simulation's reload timer is the only limit.
    /// </remarks>
    public sealed class MatchController : IScreen
    {
        private const float StepSeconds = 1f / MatchSimulation.TicksPerSecond;
        private const int MaxStepsPerFrame = 8;
        private const float AimSpeed = 50f;
        private const float FineAimSpeed = 8f;
        private const float TopPauseSeconds = 0.3f;  // a sweeping barrel rests this long at straight up
        private const float PowerSpeed = 45f;
        private const float FinePowerSpeed = 8f;
        private const float CpuThinkSeconds = 1.2f;
        private const float DriveColumnsPerSecond = 16f;   // matches TankView's drive speed (4 units/s)
        private const float OnlineDriveSendSeconds = 0.1f;  // online, drives are batched to keep messages few
        private const float AimSendSeconds = 1f / 15f;      // online aim previews: smooth enough with the barrel's easing
        private const float AimResendSeconds = 0.5f;        // previews are unreliable, so the latest is repeated
        private const float SlowMotionScale = 0.3f;
        private const float SlowMotionSeconds = 0.9f;        // real time
        private const float KillCamDistance = 7f;            // a lethal shell this close to its target slows time

        private readonly GameBootstrap _app;
        private readonly MatchSettings _settings;
        private readonly SeatKind[] _seats;
        private readonly SeatInput[] _seatInputs;
        private readonly bool _shareControllers;
        private readonly CpuDifficulty _cpuDifficulty;
        private readonly IOnlineService _online;
        private readonly int _localSeat;
        private readonly string[] _playerNames;
        private float _aimSendTimer;
        private float _aimResendTimer;
        private (int seat, int turn, int angle, int power, int weapon) _lastAimSent = (-1, -1, -1, -1, -1);
        private readonly MatchSimulation _sim;
        private readonly DeterministicRng _cpuRng;
        private readonly AimState[] _aims;
        private readonly Color[] _tankColors;
        private readonly bool[] _marked;
        private readonly bool _practice;
        private readonly MatchView _view;
        private readonly MatchHud _hud;
        private readonly List<SimEvent> _events = new List<SimEvent>();
        private readonly Queue<ShotCommand> _incomingShots = new Queue<ShotCommand>();
        private readonly List<(int seat, ShotCommand command)> _shotRequests = new List<(int, ShotCommand)>();

        private float _accumulator;
        private int _submittedTurn = -1;
        private int _broadcastTurn = -1;
        private readonly CpuBrain _cpuBrain;
        private int _cpuBrainTurn = -1;
        private ShotCommand? _cpuPlan;
        private CpuBrain[] _dummyBrains;
        private float[] _dummyCooldown;
        private int[] _dummyTarget;
        private bool _paused;
        private float _pauseClock;   // seconds into the scenic pause, for the slow camera drift
        private const float DriftPeriod = 80f;
        private bool _resultsShown;
        private float[] _driveCarry;
        private readonly CameraDirector _director = new CameraDirector();
        private readonly List<PlayerCardData> _cards = new List<PlayerCardData>();
        private readonly List<AimPanelData> _aimPanels = new List<AimPanelData>();
        private readonly List<int> _focusSeats = new List<int>();
        private ShotCommentary _commentary;
        private List<Vector2>[] _ghostPaths;
        private int[] _ghostShell;
        private Vector2?[] _lastImpacts;
        private bool[] _awaitingImpact;
        private float _timeScale = 1f;
        private float _slowTimer;
        private float _driveSendTimer;

        /// <param name="online">Null for a local match.</param>
        /// <param name="localSeat">Online: the seat this machine controls. Ignored offline.</param>
        /// <param name="seatInputs">Controller per seat from ControllerAssignment; null entries for non-local seats.</param>
        public MatchController(GameBootstrap app, MatchSettings settings, SeatKind[] seats, SeatInput[] seatInputs,
            CpuDifficulty cpuDifficulty, IOnlineService online = null, int localSeat = -1, bool shareControllers = false,
            string[] playerNames = null)
        {
            _playerNames = playerNames ?? new string[0];
            _shareControllers = shareControllers;
            _app = app;
            _settings = settings;
            _seats = (SeatKind[])seats.Clone();
            _seatInputs = (SeatInput[])seatInputs.Clone();
            _cpuDifficulty = cpuDifficulty;
            _online = online;
            _localSeat = localSeat;
            _sim = new MatchSimulation(settings);
            _practice = settings.Practice;

            // CPU aim mistakes use their own RNG so planning never disturbs the match's RNG.
            _cpuRng = new DeterministicRng(settings.Seed, stream: 7);
            _cpuBrain = new CpuBrain(_cpuRng);

            _aims = new AimState[_sim.Tanks.Count];
            Fix64 middle = _sim.Terrain.Width / 2;
            for (int i = 0; i < _aims.Length; i++)
            {
                bool faceRight = _sim.Tanks[i].Position.X < middle;
                _aims[i] = new AimState { Angle = faceRight ? 45f : 135f, Power = 60f, WeaponId = WeaponCatalog.PebbleId };
            }

            _tankColors = new Color[_sim.Tanks.Count];
            for (int i = 0; i < _tankColors.Length; i++)
                _tankColors[i] = _seats[i] == SeatKind.Dummy ? DummyColor : PlayerColors.Get(i);
            _marked = new bool[_sim.Tanks.Count];
            _driveCarry = new float[_sim.Tanks.Count];
            _lastImpacts = new Vector2?[_sim.Tanks.Count];
            _commentary = new ShotCommentary(_sim.Tanks.Count);
            _ghostPaths = new List<Vector2>[_sim.Tanks.Count];
            _ghostShell = new int[_sim.Tanks.Count];
            for (int i = 0; i < _ghostPaths.Length; i++)
            {
                _ghostPaths[i] = new List<Vector2>();
                _ghostShell[i] = -1;
            }

            _awaitingImpact = new bool[_sim.Tanks.Count];
            _bestHit = new int[_sim.Tanks.Count];
            _cratesTaken = new int[_sim.Tanks.Count];
            _falls = new int[_sim.Tanks.Count];
            PreAimHumans();
            if (_practice) CreateDummyBrains();

            _view = new MatchView(_sim, app.UiRoot, app.CameraRig.Camera, _tankColors, app.Sfx, app.Music);
            _hud = new MatchHud(app.UiRoot);
            app.CameraRig.FitWorld(_view.WorldSize);
            app.CameraRig.Moved += OnCameraMoved;
            app.CameraRig.SetCoveredScreen(MatchHud.CoveredBottom, MatchHud.CoveredTop);

            // Practice raises no TurnStarted event, so light up everyone's controller here instead.
            if (_practice) LightAllControllers();
            // All match news goes to the side feed: nothing ever covers the middle of the battlefield.
            _hud.Notify(_practice
                ? $"Practice - {TerrainLook.Name(_sim.TerrainStyle)}"
                : $"Map: {TerrainLook.Name(_sim.TerrainStyle)}", Color.white);

            if (_online != null)
            {
                _online.ShotReceived += OnShotReceived;
                _online.ShotRequested += OnShotRequested;
                _online.SeatDisconnected += OnSeatDisconnected;
                _online.AimReceived += OnAimReceived;
            }
        }

        private static readonly Color DummyColor = new Color(0.62f, 0.62f, 0.62f);

        private bool IsOnline => _online != null;

        /// <summary>Offline, or the online host: this machine plans CPU turns.</summary>
        private bool HasCpuAuthority => !IsOnline || _online.IsHost;

        public void Update(float deltaTime)
        {
            IInputSource input = _app.Controls;

            if (IsOnline && _online.State == OnlineState.Failed)
            {
                _hud.HideResults();
                _hud.ShowOverlay($"Connection lost\n<size=30>{_online.LastError}</size>\n\n<size=30>{_app.Prompt(PromptAction.Back)}: return to menu</size>");
                if (input.BackPressed || input.ConfirmPressed) QuitToMenu();
                return;
            }

            if (_paused)
            {
                UpdatePaused(input, deltaTime);
                if (!IsOnline) return; // online, the match keeps running for everyone else
            }
            else if (input.PausePressed && _sim.Phase != MatchPhase.MatchOver)
            {
                _paused = true;
                _app.Feedback.StopRumble();
                if (IsOnline)
                {
                    _hud.ShowOverlay($"Paused\n\n<size=30>{_app.Prompt(PromptAction.Pause)} or {_app.Prompt(PromptAction.Confirm)}: resume\n{_app.Prompt(PromptAction.Back)}: quit to menu</size>");
                }
                else
                {
                    // Offline the world can stop, so the pause becomes a quiet place: the HUD steps aside and the
                    // camera drifts slowly over the landscape while weather, birds and the day carry on.
                    _pauseClock = 0f;
                    _hud.StepAside(true);
                    _hud.Scenic.Show($"{_app.Prompt(PromptAction.Pause)}  Resume      {_app.Prompt(PromptAction.NextWeapon)}  Breathe      {_app.Prompt(PromptAction.Back)}  Quit to menu");
                }

                return;
            }

            CheckControllers();
            ProcessShotRequests();
            ApplyIncomingShots();

            // Slow motion only slows the world (simulation, tanks, effects); menus and the HUD keep real time.
            UpdateSlowMotion(deltaTime);
            float worldDelta = deltaTime * _timeScale;
            StepSimulation(worldDelta);
            HandleEvents();

            if (_practice && !_paused) UpdatePractice(deltaTime);
            else if (_sim.Phase == MatchPhase.AwaitingShot && !_paused) UpdateTurn(input, deltaTime);
            if (_sim.Phase == MatchPhase.MatchOver && !_paused) UpdateResults(input);

            for (int i = 0; i < _marked.Length; i++)
                _marked[i] = _practice
                    ? _seats[i] == SeatKind.LocalHuman
                    : _sim.Phase == MatchPhase.AwaitingShot && i == _sim.ActivePlayer;
            _view.Sync(_sim, _aims, _marked, worldDelta);
            RecordGhosts();
            ShowLastImpacts();
            AnnounceCommentary();
            DirectCamera(deltaTime);
            ShareAim(deltaTime);
            _hud.Update(deltaTime);
            RefreshHud();
        }

        public void Dispose()
        {
            if (_online != null)
            {
                _online.ShotReceived -= OnShotReceived;
                _online.ShotRequested -= OnShotRequested;
                _online.SeatDisconnected -= OnSeatDisconnected;
                _online.AimReceived -= OnAimReceived;
            }

            _app.CameraRig.Moved -= OnCameraMoved;
            _app.CameraRig.Cinematic = 0f; // never leave the menu camera at the kill-cam angle
            _app.CameraRig.ShowWholeWorld();
            _app.CameraRig.SetCoveredScreen(0f, 0f);
            _app.Feedback.StopRumble();
            _view.Dispose();
            _hud.Dispose();
        }

        /// <summary>
        /// Starting aim for each local player: close to a real hit on their nearest opponent, but 5-10 degrees off,
        /// so the first shot is a near miss to correct from rather than a wild guess (and never a free hit).
        /// </summary>
        private void PreAimHumans()
        {
            for (int seat = 0; seat < _seats.Length; seat++)
            {
                if (_seats[seat] != SeatKind.LocalHuman) continue;
                int target = NearestOpponent(seat);
                if (target < 0) continue;

                CpuPlanner.FindBestAim(_sim, _sim.Tanks[seat], _sim.Tanks[target], out int angle, out int power);
                // Off by 5-10 degrees, preferably steeper (a visible lob). If steeper would tip past straight up and
                // fire the wrong way, go flatter instead.
                bool right = angle < 90;
                float offset = Random.Range(5f, 10f);
                float steeper = right ? angle + offset : angle - offset;
                float flatter = right ? angle - offset : angle + offset;
                bool steeperOk = right ? steeper <= 88f : steeper >= 92f;
                _aims[seat].Angle = Mathf.Clamp(steeperOk ? steeper : flatter, ShotCommand.MinAngleDegrees, ShotCommand.MaxAngleDegrees);
                _aims[seat].Power = power;
            }
        }

        private int NearestOpponent(int seat)
        {
            int best = -1;
            Fix64 bestDistance = Fix64.MaxValue;
            for (int i = 0; i < _sim.Tanks.Count; i++)
            {
                if (i == seat || !_sim.Tanks[i].IsAlive) continue;
                Fix64 distance = Fix64.Abs(_sim.Tanks[i].Position.X - _sim.Tanks[seat].Position.X);
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = i;
                }
            }

            return best;
        }

        /// <summary>Each local player sees where their previous shot landed, and the path it took, while aiming.</summary>
        private void ShowLastImpacts()
        {
            for (int seat = 0; seat < _seats.Length; seat++)
            {
                bool show = _seats[seat] == SeatKind.LocalHuman && _marked[seat];
                _view.ShowLastImpact(seat, show ? _lastImpacts[seat] : null);
                // While a new shot of theirs is flying, its ghost is being rewritten, so hide it.
                _view.ShowGhost(seat, _ghostPaths[seat], show && _ghostShell[seat] < 0, _tankColors[seat]);
            }
        }

        /// <summary>Samples each tracked shell's position about every unit of travel, for the ghost trail.</summary>
        private void RecordGhosts()
        {
            for (int seat = 0; seat < _ghostShell.Length; seat++)
            {
                if (_ghostShell[seat] < 0) continue;

                bool found = false;
                foreach (ProjectileState shell in _sim.Projectiles)
                {
                    if (shell.Id != _ghostShell[seat]) continue;
                    found = true;
                    Vector2 position = FixConvert.ToVector2(shell.Position);
                    List<Vector2> path = _ghostPaths[seat];
                    if (path.Count == 0 || Vector2.Distance(path[path.Count - 1], position) >= 1.2f) path.Add(position);
                    break;
                }

                if (!found) _ghostShell[seat] = -1; // landed (or split): the ghost is complete
            }
        }

        /// <summary>A new shot by this seat: start recording the newest non-fragment shell it owns.</summary>
        private void StartGhost(int seat)
        {
            if (seat < 0 || seat >= _ghostShell.Length || _seats[seat] != SeatKind.LocalHuman) return;
            int newest = -1;
            foreach (ProjectileState shell in _sim.Projectiles)
                if (shell.OwnerIndex == seat && !shell.IsFragment && shell.Id > newest) newest = shell.Id;
            _ghostPaths[seat].Clear();
            _ghostShell[seat] = newest;
        }

        /// <summary>Shows the commentator's line for any shot that just finished.</summary>
        private void AnnounceCommentary()
        {
            while (_commentary.TryResolve(_sim, out int owner, out string line))
            {
                // Practice: only the players' own shots get commentary, not the dummies' squabbles.
                if (_practice && _seats[owner] != SeatKind.LocalHuman) continue;
                string who = _seats[owner] == SeatKind.Dummy ? DummyName(owner) : $"P{owner + 1}";
                _hud.Notify($"{UiFactory.Colorize(who, _tankColors[owner])}  <color=#FFD966><b>{line}</b></color>", CrateGold);
                _app.Sfx.Confirm();
            }
        }

        /// <summary>Tells the camera what to show: see CameraDirector for the rules.</summary>
        private void DirectCamera(float deltaTime)
        {
            _focusSeats.Clear();
            if (_practice)
            {
                for (int seat = 0; seat < _seats.Length; seat++)
                    if (_seats[seat] == SeatKind.LocalHuman) _focusSeats.Add(seat);
            }
            else
            {
                _focusSeats.Add(_sim.ActivePlayer);
            }

            Rect area = _director.Decide(_sim, _focusSeats, IsFollowedShell, deltaTime);
            _app.CameraRig.Frame(area);
        }

        /// <summary>Practice: follow only the players' shells; the dummies' constant fire would yank the camera around.</summary>
        private bool IsFollowedShell(int owner) => !_practice || _seats[owner] == SeatKind.LocalHuman;

        private void OnCameraMoved(Vector2 centre, float deltaTime) =>
            _view.UpdateBackdrop(FixConvert.ToFloat(_sim.Wind), deltaTime * _timeScale);

        /// <summary>
        /// Kill cam: when a shell is about to hit a tank it can destroy, time slows for a moment so everyone sees
        /// it land. Not in practice, where dummies die all the time.
        /// </summary>
        private void UpdateSlowMotion(float deltaTime)
        {
            if (!_practice && _slowTimer <= 0f && IsLethalShellClose(out float headingX))
            {
                _slowTimer = SlowMotionSeconds;
                _app.CameraRig.CinematicSide = headingX;
            }

            _slowTimer -= deltaTime;
            float target = _slowTimer > 0f ? SlowMotionScale : 1f;
            _timeScale = Mathf.MoveTowards(_timeScale, target, deltaTime * 4f);
            // The camera swings to the kill-cam angle for as long as time is slowed.
            _app.CameraRig.Cinematic = _slowTimer > 0f ? 1f : 0f;
        }

        /// <param name="headingX">The lethal shell's horizontal speed (its sign says which way it flies).</param>
        private bool IsLethalShellClose(out float headingX)
        {
            headingX = 1f;
            foreach (ProjectileState shell in _sim.Projectiles)
            {
                int damage = WeaponCatalog.Get(shell.WeaponId).Damage;
                Vector2 position = FixConvert.ToVector2(shell.Position);
                foreach (TankState tank in _sim.Tanks)
                {
                    if (!tank.IsAlive || tank.Health > damage) continue;
                    // Only shells heading down towards the tank: not one just leaving its own barrel.
                    if (shell.AgeTicks < MatchSimulation.TicksPerSecond / 2 || shell.Velocity.Y > Fix64.Zero) continue;
                    if (Vector2.Distance(position, FixConvert.ToVector2(MatchSimulation.CentreOf(tank))) >= KillCamDistance) continue;
                    headingX = FixConvert.ToFloat(shell.Velocity.X);
                    return true;
                }
            }

            return false;
        }

        private void StepSimulation(float deltaTime)
        {
            // Fixed timestep: the simulation always advances in exact 1/60 s steps however fast the display
            // runs. The cap stops a long hitch from triggering a burst of catch-up steps.
            _accumulator = Mathf.Min(_accumulator + deltaTime, StepSeconds * MaxStepsPerFrame);
            while (_accumulator >= StepSeconds)
            {
                _sim.Tick();
                _accumulator -= StepSeconds;
            }
        }

        private void UpdateTurn(IInputSource input, float deltaTime)
        {
            int active = _sim.ActivePlayer;
            if (_submittedTurn == _sim.TurnNumber) return;

            switch (_seats[active])
            {
                case SeatKind.LocalHuman:
                    // Only the active player's own controller can aim and fire.
                    UpdateHumanAim(active, _seatInputs[active].Source, deltaTime);
                    break;
                case SeatKind.Cpu when HasCpuAuthority:
                    UpdateCpu(deltaTime);
                    break;
            }
        }

        /// <summary>Practice: every local player aims and fires at the same time, each with their own controller.</summary>
        private void UpdatePractice(float deltaTime)
        {
            UpdateDummies(deltaTime);
            for (int seat = 0; seat < _seats.Length; seat++)
                if (_seats[seat] == SeatKind.LocalHuman && _seatInputs[seat] != null)
                    UpdateHumanAim(seat, _seatInputs[seat].Source, deltaTime);
        }

        private void UpdateHumanAim(int seat, IInputSource input, float deltaTime)
        {
            AimState aim = _aims[seat];
            float aimSpeed = input.FineAdjustHeld ? FineAimSpeed : AimSpeed;
            float powerSpeed = input.FineAdjustHeld ? FinePowerSpeed : PowerSpeed;

            UpdateAngle(aim, input, aimSpeed, deltaTime);

            aim.Power = Mathf.Clamp(aim.Power + input.PowerAxis * powerSpeed * deltaTime, ShotCommand.MinPower, ShotCommand.MaxPower);

            UpdateDrive(seat, input, deltaTime);

            TankState tank = _sim.Tanks[seat];
            int previousWeapon = aim.WeaponId;
            if (input.NextWeaponPressed) aim.WeaponId = CycleWeapon(tank, aim.WeaponId, +1);
            if (input.PreviousWeaponPressed) aim.WeaponId = CycleWeapon(tank, aim.WeaponId, -1);
            if (!tank.HasAmmo(aim.WeaponId)) aim.WeaponId = WeaponCatalog.PebbleId;
            if (aim.WeaponId != previousWeapon)
            {
                WeaponDefinition picked = WeaponCatalog.Get(aim.WeaponId);
                _hud.ShowTip($"{picked.Name}: {WeaponTips.For(picked.Id)}", VFX.WeaponLook.Accent(picked.Id));
            }

            if (!input.FirePressed) return;
            var command = new ShotCommand(_sim.TurnNumber, aim.AngleDegrees, aim.PowerPercent, aim.WeaponId);
            if (_practice) _sim.TrySubmit(seat, command); // offline only, and the sim enforces the reload
            else Submit(command);
        }

        /// <summary>
        /// Up/down sets the angle over the whole 0-180 range, the same on keyboard and stick. Up raises the barrel,
        /// carries on over the top (with a short pause at straight up) and down the other side, so one long press
        /// sweeps from one side to the other. Down lowers the barrel on whichever side it faces. Flip mirrors it.
        /// </summary>
        private void UpdateAngle(AimState aim, IInputSource input, float aimSpeed, float deltaTime)
        {
            if (aim.Angle < 90f) aim.Facing = 1;
            else if (aim.Angle > 90f) aim.Facing = -1;

            if (input.FlipAimPressed)
            {
                aim.Angle = 180f - aim.Angle;
                aim.Facing = -aim.Facing;
                aim.RaiseSweep = 0;
                _app.Sfx.Click();
            }

            float axis = input.AimAxis;
            const float deadZone = 0.1f;
            if (axis <= deadZone)
            {
                // Up released: the next press picks its direction afresh.
                aim.RaiseSweep = 0;
                aim.TopPause = 0f;
                aim.TopPauseDone = false;
            }

            if (axis > deadZone)
            {
                // Choose the direction once per press: towards straight up from the side the barrel is on.
                if (aim.RaiseSweep == 0) aim.RaiseSweep = aim.Facing > 0 ? 1 : -1;

                if (aim.TopPause > 0f)
                {
                    aim.TopPause -= deltaTime;
                    return;
                }

                float before = aim.Angle;
                float next = before + aim.RaiseSweep * axis * aimSpeed * deltaTime;
                bool crossesTop = (before < 90f && next >= 90f) || (before > 90f && next <= 90f);
                if (crossesTop && !aim.TopPauseDone)
                {
                    next = 90f;
                    aim.TopPause = TopPauseSeconds;
                    aim.TopPauseDone = true;
                }

                aim.Angle = Mathf.Clamp(next, ShotCommand.MinAngleDegrees, ShotCommand.MaxAngleDegrees);
            }
            else if (axis < -deadZone)
            {
                // Lower: away from straight up, on the side the barrel faces.
                float away = aim.Facing > 0 ? -1f : 1f;
                aim.Angle = Mathf.Clamp(aim.Angle + away * -axis * aimSpeed * deltaTime,
                    ShotCommand.MinAngleDegrees, ShotCommand.MaxAngleDegrees);
            }
        }

        /// <summary>
        /// Holding drive adds up fractional columns; whole columns are sent as drive commands. Offline they apply
        /// every frame; online they're batched so a held button doesn't send 60 messages a second.
        /// </summary>
        private void UpdateDrive(int seat, IInputSource input, float deltaTime)
        {
            float axis = input.DriveAxis;
            if (Mathf.Abs(axis) < 0.3f)
            {
                _driveCarry[seat] = 0f;
                return;
            }

            _driveCarry[seat] += Mathf.Sign(axis) * DriveColumnsPerSecond * deltaTime;
            int columns = (int)_driveCarry[seat]; // truncates towards zero, keeping the remainder
            if (columns == 0) return;

            if (IsOnline)
            {
                _driveSendTimer -= deltaTime;
                if (_driveSendTimer > 0f) return;
                _driveSendTimer = OnlineDriveSendSeconds;
            }

            columns = Mathf.Clamp(columns, -ShotCommand.MaxDriveColumns, ShotCommand.MaxDriveColumns);
            _driveCarry[seat] -= columns;
            var command = ShotCommand.Drive(_sim.TurnNumber, columns);
            if (_practice) _sim.TrySubmit(seat, command);
            else Submit(command);
        }

        /// <summary>Next (or previous) weapon this tank still has ammo for, wrapping around the list.</summary>
        private static int CycleWeapon(TankState tank, int current, int direction)
        {
            int count = WeaponCatalog.Count;
            int candidate = current;
            for (int i = 0; i < count; i++)
            {
                candidate = (candidate + direction + count) % count;
                if (tank.HasAmmo(candidate)) return candidate;
            }

            return current;
        }

        private void UpdateCpu(float deltaTime)
        {
            int active = _sim.ActivePlayer;

            // New turn (or the seat was just handed to the CPU): start a fresh round.
            if (_cpuBrainTurn != _sim.TurnNumber)
            {
                _cpuBrainTurn = _sim.TurnNumber;
                _cpuPlan = null;
                _cpuBrain.Begin(_sim, active);
            }

            // Once the shot is chosen, keep offering it until accepted (online it waits on the host).
            if (_cpuPlan != null)
            {
                Submit(_cpuPlan.Value);
                return;
            }

            ShotCommand? command = _cpuBrain.Update(_sim, active, _aims[active], deltaTime,
                () => CpuPlanner.Plan(_sim, _cpuDifficulty, _cpuRng), CpuThinkSeconds);
            if (command == null) return;
            if (command.Value.IsDrive) Submit(command.Value);
            else
            {
                _cpuPlan = command;
                Submit(command.Value);
            }
        }

        /// <summary>Practice: each dummy gets its own brain, and they start at staggered times.</summary>
        private void CreateDummyBrains()
        {
            int count = _sim.Tanks.Count;
            _dummyBrains = new CpuBrain[count];
            _dummyCooldown = new float[count];
            _dummyTarget = new int[count];
            for (int seat = 0; seat < count; seat++)
            {
                if (_seats[seat] != SeatKind.Dummy) continue;
                _dummyBrains[seat] = new CpuBrain(new DeterministicRng(_settings.Seed, stream: (ulong)(100 + seat)));
                _dummyCooldown[seat] = 2.5f + seat * 0.9f;
            }
        }

        /// <summary>
        /// Practice: every dummy now and then picks a random living tank (a player or another dummy), maybe drives
        /// a bit, then shoots at it. They're sloppy shots on purpose: players are there to practise, not to lose.
        /// </summary>
        private void UpdateDummies(float deltaTime)
        {
            for (int seat = 0; seat < _seats.Length; seat++)
            {
                CpuBrain brain = _dummyBrains[seat];
                if (brain == null) continue;

                if (!_sim.Tanks[seat].IsAlive)
                {
                    brain.Cancel();
                    _dummyCooldown[seat] = 1.5f; // a moment to settle after respawning
                    continue;
                }

                if (brain.IsIdle)
                {
                    _dummyCooldown[seat] -= deltaTime;
                    if (_dummyCooldown[seat] > 0f) continue;
                    _dummyTarget[seat] = PickDummyTarget(seat);
                    if (_dummyTarget[seat] < 0) continue;
                    brain.Begin(_sim, seat);
                }

                int shooter = seat;
                ShotCommand? command = brain.Update(_sim, seat, _aims[seat], deltaTime, () =>
                {
                    int target = _sim.Tanks[_dummyTarget[shooter]].IsAlive ? _dummyTarget[shooter] : PickDummyTarget(shooter);
                    if (target < 0) target = shooter == 0 ? 1 : 0;
                    // Sloppier against people than against each other.
                    CpuDifficulty skill = _seats[target] == SeatKind.Dummy ? CpuDifficulty.Normal : CpuDifficulty.Easy;
                    return CpuPlanner.PlanFor(_sim, shooter, target, skill, _cpuRng);
                }, 1.0f);

                if (command == null) continue;
                _sim.TrySubmit(seat, command.Value);
                if (!command.Value.IsDrive) _dummyCooldown[seat] = Random.Range(2.5f, 5f);
            }
        }

        private int PickDummyTarget(int shooter)
        {
            int living = 0;
            for (int i = 0; i < _sim.Tanks.Count; i++)
                if (i != shooter && _sim.Tanks[i].IsAlive) living++;
            if (living == 0) return -1;

            int pick = Random.Range(0, living);
            for (int i = 0; i < _sim.Tanks.Count; i++)
            {
                if (i == shooter || !_sim.Tanks[i].IsAlive) continue;
                if (pick-- == 0) return i;
            }

            return -1;
        }

        private void Submit(ShotCommand command)
        {
            if (!_sim.CanSubmit(command)) return;

            // Driving doesn't end the turn, so it mustn't lock out the shot that follows.
            if (command.IsDrive)
            {
                if (IsOnline) _online.SendShot(command);
                else _sim.TrySubmit(command);
                return;
            }

            _submittedTurn = command.TurnNumber;

            if (IsOnline) _online.SendShot(command);
            else
            {
                ShowAim(command);
                _sim.TrySubmit(command);
            }
        }

        private void OnShotReceived(ShotCommand command) => _incomingShots.Enqueue(command);

        /// <summary>Applies broadcast shots in order, waiting while the previous shot is still resolving.</summary>
        private void ApplyIncomingShots()
        {
            while (_incomingShots.Count > 0)
            {
                ShotCommand next = _incomingShots.Peek();
                if (next.TurnNumber < _sim.TurnNumber)
                {
                    _incomingShots.Dequeue(); // stale duplicate; already applied
                    continue;
                }

                if (next.IsDrive)
                {
                    // Wait until this machine has reached the drive's turn. Once there, an invalid drive (e.g. no
                    // fuel left) is dropped rather than blocking the queue: every peer is in the same state at
                    // this point, so they all drop it.
                    if (next.TurnNumber > _sim.TurnNumber || _sim.Phase != MatchPhase.AwaitingShot) return;
                    _incomingShots.Dequeue();
                    _sim.TrySubmit(next);
                    continue;
                }

                if (!_sim.CanSubmit(next)) return;

                _incomingShots.Dequeue();
                ShowAim(next);
                _sim.TrySubmit(next);
                _submittedTurn = next.TurnNumber;
            }
        }

        /// <summary>
        /// Points the shooter's barrel at the fired angle. Remote players' aiming isn't sent over the network
        /// (only their final command is), so without this their barrel wouldn't move on other screens.
        /// </summary>
        private void ShowAim(ShotCommand command)
        {
            AimState aim = _aims[_sim.ActivePlayer];
            aim.Angle = command.AngleDegrees;
            aim.Power = command.Power;
            aim.WeaponId = command.WeaponId;
        }

        private void OnShotRequested(int seat, ShotCommand command) => _shotRequests.Add((seat, command));

        /// <summary>
        /// Online: while a seat this machine plays is aiming (its player, or the host's CPUs), tells the others
        /// where it's aiming, so their screens show the barrel, power and weapon live. Display only.
        /// </summary>
        private void ShareAim(float deltaTime)
        {
            if (!IsOnline || _sim.Phase != MatchPhase.AwaitingShot) return;
            int seat = _sim.ActivePlayer;
            bool mine = _seats[seat] == SeatKind.LocalHuman || (_seats[seat] == SeatKind.Cpu && HasCpuAuthority);
            if (!mine) return;

            _aimSendTimer -= deltaTime;
            _aimResendTimer -= deltaTime;
            AimState aim = _aims[seat];
            var now = (seat, _sim.TurnNumber, aim.AngleDegrees, aim.PowerPercent, aim.WeaponId);
            bool changed = now != _lastAimSent;
            if (_aimSendTimer > 0f || (!changed && _aimResendTimer > 0f)) return;

            _aimSendTimer = AimSendSeconds;
            _aimResendTimer = AimResendSeconds;
            _lastAimSent = now;
            _online.SendAim(new AimPreview(seat, _sim.TurnNumber, aim.AngleDegrees, aim.PowerPercent, aim.WeaponId));
        }

        /// <summary>Another player's live aim: moves their barrel and fills their aim panel. Never the simulation.</summary>
        private void OnAimReceived(AimPreview preview)
        {
            int seat = preview.Seat;
            if (seat < 0 || seat >= _seats.Length || seat == _localSeat) return;
            // Only the player whose turn it is, and only for this turn: a late preview from the last turn would
            // otherwise swing a barrel after its shot.
            if (_sim.Phase != MatchPhase.AwaitingShot || seat != _sim.ActivePlayer || preview.TurnNumber != _sim.TurnNumber) return;
            if (_seats[seat] == SeatKind.Cpu && HasCpuAuthority) return; // the host's own CPUs are already shown here

            AimState aim = _aims[seat];
            aim.Angle = Mathf.Clamp(preview.AngleDegrees, ShotCommand.MinAngleDegrees, ShotCommand.MaxAngleDegrees);
            aim.Power = Mathf.Clamp(preview.Power, ShotCommand.MinPower, ShotCommand.MaxPower);
            aim.Facing = aim.Angle > 90f ? -1 : 1;
            if (WeaponCatalog.IsValidId(preview.WeaponId)) aim.WeaponId = preview.WeaponId;
        }

        /// <summary>
        /// Host only. Approves at most one shot per turn: it must come from the active player's machine (or
        /// from the host for CPU seats) and be valid in the host's own simulation.
        /// </summary>
        private void ProcessShotRequests()
        {
            if (!IsOnline || !_online.IsHost || _shotRequests.Count == 0) return;

            // In arrival order: a player's drives must reach everyone before the shot that follows them.
            for (int i = 0; i < _shotRequests.Count;)
            {
                (int seat, ShotCommand command) = _shotRequests[i];
                if (command.TurnNumber < _sim.TurnNumber || command.TurnNumber <= _broadcastTurn)
                {
                    _shotRequests.RemoveAt(i);
                    continue;
                }

                if (_sim.Phase != MatchPhase.AwaitingShot || command.TurnNumber != _sim.TurnNumber)
                {
                    i++;
                    continue;
                }

                int active = _sim.ActivePlayer;
                bool allowed = seat == active || (seat == _localSeat && _seats[active] == SeatKind.Cpu);
                _shotRequests.RemoveAt(i);
                if (!allowed || !_sim.CanSubmit(command)) continue;

                // Only a shot ends the turn's broadcasts; drives before it are relayed as they come.
                if (!command.IsDrive) _broadcastTurn = command.TurnNumber;
                _online.BroadcastShot(command);
            }
        }

        private void OnSeatDisconnected(int seat)
        {
            // The host takes over a departed player's tank with the CPU so the match can finish.
            if (seat < 0 || seat >= _seats.Length) return;
            _seats[seat] = SeatKind.Cpu;
            _hud.Notify($"{SeatName(seat)} left - CPU takes over", _tankColors[seat]);
            if (_sim.ActivePlayer == seat) _cpuBrainTurn = -1; // start a fresh CPU round for this turn
        }

        // Match stats only the results screen needs (Core keeps damage and kills).
        private readonly int[] _bestHit;
        private readonly int[] _cratesTaken;
        private readonly int[] _falls;
        private int _lastFallSource = -1;

        private void HandleEvents()
        {
            _sim.DrainEvents(_events);
            foreach (SimEvent e in _events)
            {
                Vector2 at = FixConvert.ToVector2(e.Position);
                float radius = FixConvert.ToFloat(e.Radius);
                _commentary.Handle(e, _sim);
                _view.WeaponEffect(e);
                switch (e.Kind)
                {
                    case SimEventKind.ShotFired:
                        StartGhost(e.PlayerIndex);
                        _view.TankFired(e.PlayerIndex);
                        _awaitingImpact[e.PlayerIndex] = true;
                        _app.Sfx.Fire(at);
                        FeedbackFor(e.PlayerIndex)?.Felt(0.2f, 0.4f, 0.12f); // only the shooter feels the recoil
                        break;
                    case SimEventKind.Exploded:
                        if (IsFollowedShell(e.PlayerIndex)) _director.Impact(at);
                        RecordImpact(e.PlayerIndex, at);
                        _view.Scorch(at, radius);
                        _app.Sfx.Explosion(radius, at);
                        // In practice the dummies fire constantly: only the players' own shots shake and rumble.
                        if (!IsBackgroundEvent(e.PlayerIndex))
                        {
                            _app.CameraRig.Shake(radius * 0.08f);
                            if (radius >= 4f) _app.CameraRig.Punch(radius / 7f);
                            _app.Feedback.Felt(0.25f + radius * 0.07f, 0.2f + radius * 0.05f, 0.15f + radius * 0.03f);
                        }
                        break;
                    case SimEventKind.MoundRaised:
                        if (IsFollowedShell(e.PlayerIndex)) _director.Impact(at);
                        RecordImpact(e.PlayerIndex, at);
                        _view.Effects.Mound(at, radius);
                        _app.Sfx.Mound(at);
                        break;
                    case SimEventKind.Bounced:
                        _view.Effects.Puff(at);
                        _app.Sfx.Bounce(at);
                        _app.Feedback.Felt(0.05f, 0.3f, 0.06f);
                        break;
                    case SimEventKind.Split:
                        _view.Effects.Pop(at);
                        _app.Sfx.Split(at);
                        break;
                    case SimEventKind.TankDamaged:
                        if (e.SourceIndex >= 0 && e.SourceIndex != e.PlayerIndex)
                        {
                            _bestHit[e.SourceIndex] = Mathf.Max(_bestHit[e.SourceIndex], e.Amount);
                            if (_lastFallSource == e.PlayerIndex) _falls[e.SourceIndex]++;
                        }

                        _lastFallSource = -1;
                        _view.Effects.DamageNumber(at, e.Amount, _tankColors[e.PlayerIndex]);
                        FeedbackFor(e.PlayerIndex)?.Felt(0.6f, 0.5f, 0.25f); // the player who got hit feels it
                        break;
                    case SimEventKind.TankDestroyed:
                        // Calm: the tank settles with a soft puff of smoke and goes dark. Lively: a full blast.
                        if (Feel.Lively)
                        {
                            _view.Effects.BigExplosion(at);
                            _view.Effects.Debris(at, _tankColors[e.PlayerIndex]);
                        }
                        else
                        {
                            _view.Effects.Puff(at);
                            _view.Effects.Puff(at + Vector2.up * 1.2f);
                        }
                        _app.Sfx.Destroyed(at);
                        _app.CameraRig.Shake(IsBackgroundEvent(e.Amount) ? 0.4f : 1.2f);
                        if (!IsBackgroundEvent(e.Amount)) _app.CameraRig.Punch(1f);
                        if (!IsBackgroundEvent(e.Amount)) _app.Feedback.Felt(0.5f, 0.4f, 0.3f);
                        FeedbackFor(e.PlayerIndex)?.Felt(1f, 0.9f, 0.6f);
                        FeedbackFor(e.Amount)?.Felt(0.7f, 0.7f, 0.3f); // Amount is the shooter: reward the hit
                        _hud.Notify(DestroyedLine(e.PlayerIndex, e.Amount), _tankColors[e.PlayerIndex]);
                        break;
                    case SimEventKind.TankRespawned:
                        _view.Effects.Mound(at, 2f);
                        _app.Sfx.Respawn(at);
                        _hud.Notify($"{SeatName(e.PlayerIndex)} is back", _tankColors[e.PlayerIndex]);
                        break;
                    case SimEventKind.TurnStarted:
                        _app.Sfx.TurnStart();
                        AnnounceCommentary(); // the last shot's line first, then whose turn it is

                        ShowTurnOnControllers(e.PlayerIndex);
                        _hud.Notify($"{UiFactory.Colorize(SeatName(e.PlayerIndex), _tankColors[e.PlayerIndex])}'s turn", _tankColors[e.PlayerIndex]);
                        break;
                    case SimEventKind.Burrowed:
                        _app.Sfx.Mound(at);
                        break;
                    case SimEventKind.EchoArmed:
                        _app.Sfx.Split(at);
                        break;
                    case SimEventKind.Painted:
                        _app.Sfx.Bounce(at);
                        break;
                    case SimEventKind.Teleported:
                        _app.Sfx.Pickup(at);
                        FeedbackFor(e.PlayerIndex)?.Felt(0.2f, 0.5f, 0.12f);
                        break;
                    case SimEventKind.CrateDropped:
                        _hud.Notify("Supply drop! Shoot it or drive over it", CrateGold);
                        break;
                    case SimEventKind.TankFell:
                        _lastFallSource = e.PlayerIndex; // the damage event right after it is the fall's
                        break;
                    case SimEventKind.CrateCollected:
                        _cratesTaken[e.PlayerIndex]++;
                        _view.Effects.Pop(at + Vector2.up);
                        _app.Sfx.Pickup(at);
                        FeedbackFor(e.PlayerIndex)?.Felt(0.3f, 0.6f, 0.15f);
                        _hud.Notify(CrateLine(e), _tankColors[e.PlayerIndex]);
                        break;
                    case SimEventKind.MatchEnded:
                        OnMatchEnded(e.PlayerIndex);
                        break;
                }
            }

            _events.Clear();
        }

        /// <summary>"P1 destroyed Dummy 3", or "... destroyed itself" when it was its own shot (or a fall).</summary>
        private string DestroyedLine(int victim, int shooter)
        {
            string victimName = UiFactory.Colorize(SeatName(victim), _tankColors[victim]);
            if (shooter < 0 || shooter >= _seats.Length || shooter == victim) return $"{victimName} destroyed itself";
            return $"{UiFactory.Colorize(SeatName(shooter), _tankColors[shooter])} destroyed {victimName}";
        }

        private static readonly Color CrateGold = new Color(1f, 0.85f, 0.35f);

        private string CrateLine(SimEvent e)
        {
            int amount = FixConvert.ToFloat(e.Radius) > 0f ? Mathf.RoundToInt(FixConvert.ToFloat(e.Radius)) : 0;
            return e.Amount == CrateState.RepairKit
                ? $"{SeatName(e.PlayerIndex)} repaired +{amount}!"
                : $"{SeatName(e.PlayerIndex)} got +{amount} {WeaponCatalog.Get(e.Amount).Name}!";
        }

        /// <summary>The first landing after each shot is the one to remember (a cluster's later fragments aren't).</summary>
        private void RecordImpact(int owner, Vector2 at)
        {
            if (owner < 0 || owner >= _awaitingImpact.Length || !_awaitingImpact[owner]) return;
            _awaitingImpact[owner] = false;
            _lastImpacts[owner] = at;
        }

        /// <summary>Practice: something a dummy did (dummies fighting each other), kept low-key so it doesn't distract.</summary>
        private bool IsBackgroundEvent(int actorSeat) =>
            _practice && actorSeat >= 0 && actorSeat < _seats.Length && _seats[actorSeat] == SeatKind.Dummy;

        /// <summary>Rumble/light target for a seat's own controller; null for CPU and remote seats.</summary>
        private IControllerFeedback FeedbackFor(int seat) =>
            seat >= 0 && seat < _seatInputs.Length && _seats[seat] == SeatKind.LocalHuman ? _seatInputs[seat]?.Feedback : null;

        /// <summary>
        /// Each player's own DualSense glows in their colour all match. When players share a controller, the
        /// shared light shows whose turn it is instead. The active player's own controller gives a short buzz.
        /// </summary>
        private void ShowTurnOnControllers(int activeSeat)
        {
            SeatInput active = activeSeat < _seatInputs.Length ? _seatInputs[activeSeat] : null;
            bool activeIsLocal = _seats[activeSeat] == SeatKind.LocalHuman && active != null;

            if (activeIsLocal && active.IsShared) _app.Feedback.SetLightColor(PlayerColors.Get(activeSeat));
            else if (!AnyDedicatedControllers()) _app.Feedback.SetLightColor(PlayerColors.Get(activeSeat));

            for (int seat = 0; seat < _seatInputs.Length; seat++)
            {
                SeatInput input = _seatInputs[seat];
                if (_seats[seat] == SeatKind.LocalHuman && input != null && !input.IsShared)
                    input.Feedback.SetLightColor(PlayerColors.Get(seat));
            }

            if (activeIsLocal && !active.IsShared) active.Feedback.Felt(0.25f, 0.25f, 0.12f);
        }

        private void LightAllControllers()
        {
            int firstHuman = System.Array.IndexOf(_seats, SeatKind.LocalHuman);
            if (firstHuman >= 0) _app.Feedback.SetLightColor(PlayerColors.Get(firstHuman));
            for (int seat = 0; seat < _seatInputs.Length; seat++)
            {
                SeatInput input = _seatInputs[seat];
                if (_seats[seat] == SeatKind.LocalHuman && input != null && !input.IsShared)
                    input.Feedback.SetLightColor(PlayerColors.Get(seat));
            }
        }

        private bool AnyDedicatedControllers()
        {
            for (int seat = 0; seat < _seatInputs.Length; seat++)
                if (_seats[seat] == SeatKind.LocalHuman && _seatInputs[seat] != null && !_seatInputs[seat].IsShared) return true;
            return false;
        }

        /// <summary>If a player's controller disconnects, let any controller play for them so the match can go on.</summary>
        private void CheckControllers()
        {
            for (int seat = 0; seat < _seatInputs.Length; seat++)
            {
                SeatInput input = _seatInputs[seat];
                if (input == null || input.IsShared || _app.Inputs.IsConnected(input.Source)) continue;

                _seatInputs[seat] = new SeatInput(_app.Inputs.Shared, _app.Inputs.SharedFeedback, ControllerAssignment.SharedName, isShared: true);
                _hud.Notify($"{input.DeviceName} disconnected - any controller can play {SeatName(seat)}", Color.white);
            }
        }

        private void OnMatchEnded(int winner)
        {
            _app.Feedback.SetLightColor(winner >= 0 ? PlayerColors.Get(winner) : Color.white);

            if (winner >= 0 && _seats[winner] == SeatKind.LocalHuman) _app.Achievements.Unlock(AchievementIds.FirstVictory);

            for (int seat = 0; seat < _seats.Length; seat++)
            {
                if (_seats[seat] == SeatKind.LocalHuman && _sim.Tanks[seat].Kills >= 3)
                    _app.Achievements.Unlock(AchievementIds.Demolition);
            }
        }

        private void UpdateResults(IInputSource input)
        {
            if (!_resultsShown)
            {
                _resultsShown = true;
                _hud.ShowResults(BuildResults(), _app.Sfx.Firework, _app.Sfx.Chime);
                return; // ignore the press that may have fired the final shot
            }

            if (!IsOnline && input.ConfirmPressed)
            {
                _app.Sfx.Confirm();
                // Same options and players, new seed: with Random terrain that also means a new landscape.
                _app.StartLocalMatch(_settings.WithSeed(GameBootstrap.NewSeed()), _seats, _cpuDifficulty, _shareControllers);
            }
            else if (input.BackPressed || (IsOnline && input.ConfirmPressed))
            {
                QuitToMenu();
            }
        }

        private void UpdatePaused(IInputSource input, float deltaTime)
        {
            // Esc is both Pause and Back on keyboards, so check Pause first: Esc resumes, Backspace quits.
            if (input.PausePressed || input.ConfirmPressed)
            {
                _paused = false;
                _hud.HideOverlay();
                _hud.Scenic.Hide();
                _hud.StepAside(false);
                _app.CameraRig.Cinematic = 0f; // the normal camera direction takes over again next frame
                return;
            }

            if (input.BackPressed)
            {
                QuitToMenu();
                return;
            }

            if (IsOnline) return;

            if (input.NextWeaponPressed || input.PreviousWeaponPressed) _hud.Scenic.ToggleBreathing();
            if (input.NextWeaponPressed || input.PreviousWeaponPressed || input.FirePressed ||
                Mathf.Abs(input.AimAxis) > 0.2f || Mathf.Abs(input.PowerAxis) > 0.2f)
                _hud.Scenic.Touch();

            DriftCamera(deltaTime);
            _hud.Update(deltaTime); // the normal update is skipped while paused offline
        }

        /// <summary>
        /// A slow pan back and forth across the battlefield, about half its width in view, eased at both ends by the
        /// sine and turned slightly towards the viewer for depth.
        /// </summary>
        private void DriftCamera(float deltaTime)
        {
            _pauseClock += deltaTime;
            Vector2 world = _view.WorldSize;
            float width = world.x * 0.55f;
            float centre = world.x * 0.5f + world.x * 0.2f * Mathf.Sin(_pauseClock * 2f * Mathf.PI / DriftPeriod);
            _app.CameraRig.Frame(new Rect(centre - width * 0.5f, 0f, width, world.y * 0.8f));
            _app.CameraRig.CinematicSide = 1f;
            _app.CameraRig.Cinematic = 0.35f;
        }

        private void QuitToMenu()
        {
            _online?.Leave();
            _app.ShowMenu();
        }

        /// <summary>
        /// A few fun titles, each to the player who earned it most (ties and zeros earn nothing). Calm: one card for
        /// every player, so nobody leaves empty-handed: their first title won, otherwise something they did do.
        /// </summary>
        private void AddAwards(List<ResultAward> awards)
        {
            bool everyone = !Common.Feel.Lively;
            var honoured = new HashSet<int>();

            void Award(string title, System.Func<int, int> score, string unit)
            {
                int best = -1, bestScore = 0;
                bool tie = false;
                for (int seat = 0; seat < _sim.Tanks.Count; seat++)
                {
                    if (_seats[seat] == SeatKind.Dummy) continue;
                    int value = score(seat);
                    if (value > bestScore) { best = seat; bestScore = value; tie = false; }
                    else if (value == bestScore && value > 0) tie = true;
                }

                if (best < 0 || tie) return;
                if (everyone && !honoured.Add(best)) return;
                awards.Add(new ResultAward { Title = title, Winner = ShortName(best), Color = _tankColors[best], Value = $"{bestScore} {unit}" });
            }

            Award("TOP DAMAGE", seat => _sim.Tanks[seat].DamageDealt, "damage");
            Award("SHARPSHOOTER", seat => _bestHit[seat], "in one hit");
            Award("GROUNDBREAKER", seat => _falls[seat], "falls caused");
            Award("SCAVENGER", seat => _cratesTaken[seat], "crates");
            if (!everyone) return;

            for (int seat = 0; seat < _sim.Tanks.Count; seat++)
            {
                if (_seats[seat] == SeatKind.Dummy || honoured.Contains(seat)) continue;
                int damage = _sim.Tanks[seat].DamageDealt;
                awards.Add(damage > 0
                    ? new ResultAward { Title = "BRAVE EFFORT", Winner = ShortName(seat), Color = _tankColors[seat], Value = $"{damage} damage" }
                    : new ResultAward { Title = "GOOD SPORT", Winner = ShortName(seat), Color = _tankColors[seat], Value = "played to the end" });
            }
        }

        private ResultsData BuildResults()
        {
            var data = new ResultsData();
            int winner = _sim.WinnerIndex;
            if (winner >= 0)
            {
                bool me = IsOnline && winner == _localSeat;
                data.Headline = Common.Feel.Lively
                    ? me ? "YOU WIN!" : $"PLAYER {winner + 1} WINS!"
                    : me ? "YOU WIN" : $"PLAYER {winner + 1} WINS";
                data.Subtitle = SeatTag(winner) is var tag && tag.Length > 0 ? $"{PlayerColors.NameOf(winner)}  ·  {tag}" : PlayerColors.NameOf(winner);
                data.Color = _tankColors[winner];
                data.Celebrate = true;
            }
            else
            {
                data.Headline = Common.Feel.Lively ? "DRAW!" : "A PEACEFUL DRAW";
                data.Subtitle = Common.Feel.Lively ? "Nobody left standing" : "Everyone gave it their all";
                data.Color = new Color(0.8f, 0.85f, 0.95f);
            }

            // Finishing order: the winner, then survivors by health, then the fallen by kills and damage.
            var order = new List<TankState>();
            foreach (TankState tank in _sim.Tanks)
                if (_seats[tank.PlayerIndex] != SeatKind.Dummy) order.Add(tank);
            order.Sort((a, b) =>
            {
                if (a.PlayerIndex == winner) return -1;
                if (b.PlayerIndex == winner) return 1;
                if (a.IsAlive != b.IsAlive) return a.IsAlive ? -1 : 1;
                if (a.IsAlive && a.Health != b.Health) return b.Health.CompareTo(a.Health);
                if (a.Kills != b.Kills) return b.Kills.CompareTo(a.Kills);
                if (a.DamageDealt != b.DamageDealt) return b.DamageDealt.CompareTo(a.DamageDealt);
                return a.PlayerIndex.CompareTo(b.PlayerIndex); // stable, so every machine shows the same order
            });

            foreach (TankState tank in order)
            {
                data.Rows.Add(new ResultRow
                {
                    Name = ShortName(tank.PlayerIndex),
                    Tag = SeatTag(tank.PlayerIndex),
                    Color = _tankColors[tank.PlayerIndex],
                    Damage = tank.DamageDealt,
                    Kills = tank.Kills,
                    Health = tank.Health,
                    MaxHealth = tank.MaxHealth,
                    Alive = tank.IsAlive,
                });
            }

            AddAwards(data.Awards);

            if (IsOnline)
            {
                data.Prompts.Add((_app.Prompt(PromptAction.Confirm), "Leave"));
            }
            else
            {
                data.Prompts.Add((_app.Prompt(PromptAction.Confirm), "Rematch"));
                data.Prompts.Add((_app.Prompt(PromptAction.Back), "Menu"));
            }

            return data;
        }

        /// <summary>"Player 2", without colour tags: the results screen shows the colour as a swatch instead.</summary>
        private string ShortName(int seat) =>
            _seats[seat] == SeatKind.Dummy ? DummyName(seat) : ChosenName(seat) ?? $"Player {seat + 1}";

        /// <summary>The name an online player typed in, or null (offline, CPUs, or none given).</summary>
        private string ChosenName(int seat)
        {
            if (!IsOnline || _seats[seat] == SeatKind.Cpu || seat >= _playerNames.Length) return null;
            string name = PlayerNameRules.Clean(_playerNames[seat]);
            return name.Length > 0 ? name : null;
        }

        private string SeatTag(int seat) =>
            _seats[seat] == SeatKind.Cpu ? "CPU"
            : IsOnline && seat == _localSeat ? "YOU"
            : _seats[seat] == SeatKind.Remote ? "ONLINE" : "";

        private void RefreshHud()
        {
            FillCards();
            _hud.SetWind(FixConvert.ToFloat(_sim.Wind), MatchSimulation.MaxWind);

            if (_practice)
            {
                RefreshPracticeHud();
                return;
            }

            int active = _sim.ActivePlayer;
            SeatInput activeInput = _seatInputs[active];
            _hud.SetTurn($"Turn {_sim.TurnNumber + 1}");

            FillAimPanels();

            bool myTurn = _sim.Phase == MatchPhase.AwaitingShot && _seats[active] == SeatKind.LocalHuman && activeInput != null;
            if (myTurn) _hud.SetHints(ControlHints(activeInput.Source.ActiveFamily, practice: false));
            else _hud.SetHints(_seats[active] == SeatKind.Remote ? "Waiting for the other player..." : "");
        }

        private void RefreshPracticeHud()
        {
            // Only the players' kills count: dummies destroying each other isn't the player's score.
            int destroyed = 0;
            for (int seat = 0; seat < _seats.Length; seat++)
                if (_seats[seat] == SeatKind.LocalHuman) destroyed += _sim.Tanks[seat].Kills;
            _hud.SetTurn($"PRACTICE   Dummies destroyed: {destroyed}");

            FillAimPanels();
            ControllerFamily family = ControllerFamily.Keyboard;
            for (int seat = 0; seat < _seats.Length; seat++)
                if (_seats[seat] == SeatKind.LocalHuman && _seatInputs[seat] != null) family = _seatInputs[seat].Source.ActiveFamily;

            _hud.SetHints(ControlHints(family, practice: true));
        }

        /// <summary>
        /// The top cards and the bottom panels show the same players in the same order (everyone but practice
        /// dummies, destroyed players included), highlighted by the same rule: <see cref="HasTurn"/>.
        /// </summary>
        private bool ShowsInHud(int seat) => _seats[seat] != SeatKind.Dummy;

        /// <summary>
        /// Whose turn it is, for highlighting: the active player from the moment their turn starts until the next
        /// one does (including while their shell flies). In practice everyone shoots at once, so all players.
        /// </summary>
        private bool HasTurn(int seat) => _practice
            ? _seats[seat] == SeatKind.LocalHuman
            : _sim.Phase != MatchPhase.MatchOver && seat == _sim.ActivePlayer && _sim.Tanks[seat].IsAlive;

        private void FillAimPanels()
        {
            _aimPanels.Clear();
            // While a shell flies the strip fades away: all eyes on the shot, and the bottom of the screen clear.
            bool aiming = _practice || _sim.Phase == MatchPhase.AwaitingShot;
            for (int seat = 0; aiming && seat < _seats.Length; seat++)
            {
                // Only whoever is aiming gets a strip (in practice, every local player); everyone else is in the
                // chips at the top. That keeps the bottom of the screen to one slim strip, however many play.
                if (!ShowsInHud(seat) || !HasTurn(seat)) continue;
                AimPanelData panel = AimPanelFor(seat);
                panel.Active = true;
                panel.Alive = _sim.Tanks[seat].IsAlive;
                if (!panel.Alive)
                {
                    panel.Weapon = "Destroyed";
                    panel.WeaponColor = new Color(0.65f, 0.65f, 0.65f);
                    panel.Ammo = "";
                    panel.Fuel = -1f;
                    panel.Reloading = false;
                }
                else if (panel.Active && !_practice)
                {
                    panel.Title += _seats[seat] == SeatKind.Cpu ? "  ·  AIMING" : "  ·  YOUR TURN";
                }

                _aimPanels.Add(panel);
            }

            _hud.SetAimPanels(_aimPanels);
        }

        private void FillCards()
        {
            _cards.Clear();
            for (int seat = 0; seat < _sim.Tanks.Count; seat++)
            {
                if (!ShowsInHud(seat)) continue;
                TankState tank = _sim.Tanks[seat];
                string tag = SeatTag(seat);
                _cards.Add(new PlayerCardData
                {
                    Name = _seats[seat] == SeatKind.Dummy ? DummyName(seat) : ChosenName(seat) ?? $"P{seat + 1} {PlayerColors.NameOf(seat)}",
                    Color = _tankColors[seat],
                    Health = tank.Health,
                    MaxHealth = tank.MaxHealth,
                    Alive = tank.IsAlive,
                    Active = HasTurn(seat),
                    Tag = tag,
                });
            }

            _hud.SetCards(_cards);
        }

        private AimPanelData AimPanelFor(int seat)
        {
            TankState tank = _sim.Tanks[seat];
            AimState aim = _aims[seat];
            WeaponDefinition weapon = WeaponCatalog.Get(aim.WeaponId);
            SeatInput input = _seatInputs[seat];
            string device = _seats[seat] == SeatKind.LocalHuman && input != null && !input.IsShared ? $"  ·  {input.DeviceName}" : "";
            string who = _seats[seat] == SeatKind.Cpu ? "  ·  CPU" : device;

            return new AimPanelData
            {
                Title = $"{ChosenName(seat) ?? $"Player {seat + 1}"}{who}",
                Color = _tankColors[seat],
                Angle = aim.AngleDegrees,
                Power = aim.PowerPercent,
                Weapon = weapon.Name,
                WeaponColor = weapon.Behavior == WeaponBehavior.Paint ? _tankColors[seat] : VFX.WeaponLook.Accent(weapon.Id),
                Ammo = weapon.HasUnlimitedAmmo || _practice ? "Unlimited" : $"{tank.GetAmmo(weapon.Id)} left",
                Fuel = _practice ? -1f : tank.Fuel / (float)MatchSimulation.StartingFuel,
                Reloading = _practice && tank.ReadyAtTick > _sim.TickCount,
            };
        }

        /// <summary>Short, scannable control hints for the controller the player is actually holding.</summary>
        private static string ControlHints(ControllerFamily family, bool practice)
        {
            string P(PromptAction action) => ButtonPrompts.For(family, action);
            string fire = practice ? $"{P(PromptAction.Fire)}  Fire any time" : $"{P(PromptAction.Fire)}  Fire";
            return $"{P(PromptAction.Aim)}  Angle      {P(PromptAction.Power)}  Power      {P(PromptAction.FlipAim)}  Flip      {P(PromptAction.Drive)}  Drive      " +
                   $"{P(PromptAction.Fine)}  Fine      {P(PromptAction.PreviousWeapon)} {P(PromptAction.NextWeapon)}  Weapon      " +
                   $"{fire}      {P(PromptAction.Pause)}  Pause";
        }

        private string DummyName(int seat) => $"Dummy {seat - _settings.PlayerCount + _settings.DummyCount + 1}";

        private string SeatName(int seat)
        {
            if (_seats[seat] == SeatKind.Dummy)
                return UiFactory.Colorize(DummyName(seat), DummyColor);

            string name = ChosenName(seat) ?? $"Player {seat + 1} ({PlayerColors.NameOf(seat)})";
            if (_seats[seat] == SeatKind.Cpu) name += " CPU";
            else if (IsOnline && seat == _localSeat) name += " - you";
            return UiFactory.Colorize(name, PlayerColors.Get(seat));
        }
    }
}
