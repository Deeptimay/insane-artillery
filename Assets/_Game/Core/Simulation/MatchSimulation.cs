using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Weapons;

namespace Game.Core.Simulation
{
    /// <summary>
    /// The authoritative state of one match. It changes only through <see cref="TrySubmit"/> and
    /// <see cref="Tick"/>, so two machines with the same settings and the same commands stay identical.
    /// </summary>
    /// <remarks>
    /// The outcome of a shot doesn't depend on which tick it was submitted on: commands are only accepted
    /// while nothing is moving. That means online peers don't need to agree on tick timing, only on the
    /// order of commands.
    /// </remarks>
    public sealed class MatchSimulation
    {
        public const int TicksPerSecond = Ballistics.TicksPerSecond;
        public const int MapColumns = 640;
        public const int MaxWind = 6;

        public static readonly Fix64 ColumnWidth = Fix64.FromRatio(1, 4);
        public static readonly Fix64 MapHeight = 100;

        /// <summary>A shell closer than this to a tank's centre hits it.</summary>
        public static readonly Fix64 TankHitRadius = Fix64.FromRatio(3, 2);

        /// <summary>Height of the turret pivot above the tank's base.</summary>
        public static readonly Fix64 TurretHeight = 1;

        /// <summary>Shells spawn this far from the pivot, outside the tank's own hit radius.</summary>
        public static readonly Fix64 BarrelLength = Fix64.FromRatio(5, 2);

        private const int MaxShellAgeTicks = 20 * TicksPerSecond;
        private static readonly Fix64 LowestShellY = -20;
        private static readonly Fix64 BounceDamping = Fix64.FromRatio(3, 4);
        private static readonly Fix64 MinBounceSpeed = 3;
        private static readonly Fix64 BounceLift = Fix64.FromRatio(1, 4);
        private static readonly Fix64 MapEdgeMargin = 10;
        private static readonly Fix64 MaxTankSpacing = 90;

        /// <summary>Practice: minimum time between one tank's shots (0.5 s), so holding fire can't flood the sky.</summary>
        public const int PracticeReloadTicks = TicksPerSecond / 2;

        /// <summary>Practice: how long after the last hit a player starts healing (1.5 s).</summary>
        public const int PracticeHealDelayTicks = TicksPerSecond * 3 / 2;

        /// <summary>Practice: health a player heals per tick once healing starts (60 per second).</summary>
        public const int PracticeHealPerTick = 1;

        /// <summary>Practice: how long a destroyed dummy stays down before respawning (2 s).</summary>
        public const int DummyRespawnTicks = TicksPerSecond * 2;

        /// <summary>Columns of driving per tank per match (0.25 units each, so 40 units: about a quarter of the map).</summary>
        public const int StartingFuel = 160;

        /// <summary>
        /// Fuel regained at the start of each of a tank's own turns, up to StartingFuel. Enough to reposition a
        /// little every turn, while a long drive still costs a few turns of saving up.
        /// </summary>
        public const int FuelRefillPerTurn = 40;

        /// <summary>Steepest step a tank can climb per column: anything higher is a wall.</summary>
        public static readonly Fix64 MaxClimbPerColumn = 1;

        /// <summary>
        /// Tanks climb anything: steeper than MaxClimbPerColumn (cliffs, crater walls) still works, but costs one
        /// extra fuel per this much height gained, so scaling a mesa is a real choice rather than free.
        /// </summary>
        public static readonly Fix64 CliffClimbPerFuel = Fix64.FromRatio(1, 2);

        /// <summary>Chance (out of 100) that a supply crate drops at the start of a turn, when none is out.</summary>
        public const int CrateChancePercent = 35;

        /// <summary>No crates in the first few turns, so the opening is about the players, not the loot.</summary>
        public const int FirstCrateTurn = 2;

        public const int RepairKitHealth = 30;

        /// <summary>How close a tank's centre must get to a crate to pick it up by driving.</summary>
        public static readonly Fix64 CratePickupDistance = 2;

        /// <summary>Drill: how long it tunnels, how fast, and how far under the surface.</summary>
        public const int DrillTicks = 60;
        public static readonly Fix64 DrillSpeed = 16;
        public static readonly Fix64 DrillDepth = 1;

        /// <summary>Practice has no turns, so an Echo goes off again after this long instead.</summary>
        public const int PracticeEchoDelayTicks = 180;

        /// <summary>Paint: half-width of the painted strip, damage per turn ended on it, and how long it lasts.</summary>
        public static readonly Fix64 PaintHalfWidth = 7;
        public const int PaintDamage = 10;
        public const int PaintRounds = 2;
        public const int PracticePaintTicks = 15 * TicksPerSecond;
        public const int PracticePaintBurnTicks = 2 * TicksPerSecond;

        /// <summary>Lodestone: how near a tank must be to pull, and how hard (units per second squared).</summary>
        public static readonly Fix64 HomingRange = 20;
        public static readonly Fix64 HomingPull = 70;

        /// <summary>Lodestone ignores tanks for its first moments, so it can't curl back into its own shooter.</summary>
        public const int HomingDelayTicks = 20;

        /// <summary>Popcorn mini-shells' launch speed upward.</summary>
        public static readonly Fix64 BurstLift = 18;

        /// <summary>Fall damage: drops up to this height are free; beyond it, damage per unit fallen, capped.</summary>
        public static readonly Fix64 SafeFallHeight = 3;
        public const int FallDamagePerUnit = 5;
        public const int MaxFallDamage = 40;

        private const int RespawnAttempts = 20;
        private static readonly Fix64 RespawnClearance = 12;

        private readonly DeterministicRng _rng;
        private readonly TankState[] _tanks;
        private List<ProjectileState> _projectiles = new List<ProjectileState>();
        private List<ProjectileState> _nextProjectiles = new List<ProjectileState>();
        private readonly List<SimEvent> _events = new List<SimEvent>();
        private readonly List<CrateState> _crates = new List<CrateState>();
        private readonly List<EchoState> _echoes = new List<EchoState>();
        private readonly int[] _paintOwner;
        private readonly int[] _paintExpires;
        private int _nextShellId;
        private int _nextCrateId;

        public MatchSimulation(MatchSettings settings)
        {
            Settings = settings;
            _rng = new DeterministicRng(settings.Seed);

            // The order of RNG draws below is part of the determinism contract: change it and old replays
            // and mixed-version online matches stop matching.
            TerrainStyle = TerrainGenerator.Resolve(settings.Terrain, _rng);
            Terrain = TerrainGenerator.Generate(_rng, MapColumns, ColumnWidth, MapHeight, TerrainStyle);
            _tanks = PlaceTanks(settings);
            _paintOwner = new int[Terrain.ColumnCount];
            _paintExpires = new int[Terrain.ColumnCount];
            for (int i = 0; i < _paintOwner.Length; i++) _paintOwner[i] = -1;
            ActivePlayer = _rng.NextInt(0, settings.PlayerCount);
            Wind = RollWind();
            WinnerIndex = -1;
            Phase = MatchPhase.AwaitingShot;

            // Practice has no turns, so there's no "turn started" to announce.
            if (!settings.Practice) AddEvent(SimEventKind.TurnStarted, _tanks[ActivePlayer].Position, ActivePlayer);
        }

        public MatchSettings Settings { get; }
        public TerrainMap Terrain { get; }

        /// <summary>The terrain actually used (never Random): Presentation picks colours and names from it.</summary>
        public TerrainStyle TerrainStyle { get; }
        public IReadOnlyList<TankState> Tanks => _tanks;
        public IReadOnlyList<ProjectileState> Projectiles => _projectiles;

        /// <summary>Supply crates on the battlefield (at most one at a time).</summary>
        public IReadOnlyList<CrateState> Crates => _crates;

        /// <summary>Echo blasts waiting to go off again.</summary>
        public IReadOnlyList<EchoState> Echoes => _echoes;

        /// <summary>Changes whenever any paint is added or wears off, so Presentation knows to redraw it.</summary>
        public int PaintVersion { get; private set; }

        /// <summary>Whose paint covers this terrain column, or -1 for none.</summary>
        public int PaintOwnerAt(int column) => _paintOwner[column];

        /// <summary>Horizontal acceleration on shells, world units per second squared. Fixed for the whole match.</summary>
        public Fix64 Wind { get; private set; }

        public int ActivePlayer { get; private set; }
        public int TurnNumber { get; private set; }
        public int TickCount { get; private set; }
        public MatchPhase Phase { get; private set; }

        /// <summary>Index of the last tank standing, or -1 while playing or after a draw.</summary>
        public int WinnerIndex { get; private set; }

        public static FixVector2 CentreOf(TankState tank) => tank.Position + new FixVector2(0, TurretHeight);

        public static FixVector2 BarrelTip(TankState tank, int angleDegrees) =>
            CentreOf(tank) + new FixVector2(FixTrig.Cos(angleDegrees), FixTrig.Sin(angleDegrees)) * BarrelLength;

        /// <summary>True if the active player's <see cref="TrySubmit(ShotCommand)"/> would be accepted now.</summary>
        public bool CanSubmit(ShotCommand command) => CanSubmit(ActivePlayer, command);

        /// <summary>
        /// True if <paramref name="playerIndex"/> may fire this command now. Turn-based: only the active
        /// player, on the current turn, while nothing is flying. Practice: any living tank whose reload is
        /// done; the command's turn number is ignored.
        /// </summary>
        public bool CanSubmit(int playerIndex, ShotCommand command)
        {
            if (playerIndex < 0 || playerIndex >= _tanks.Length || !command.IsInRange) return false;
            TankState shooter = _tanks[playerIndex];
            // Dummies only exist in practice, where they fire and drive like anyone else.
            if (!shooter.IsAlive) return false;

            if (command.IsDrive)
            {
                if (Settings.Practice) return true;
                return shooter.Fuel > 0 && Phase == MatchPhase.AwaitingShot && playerIndex == ActivePlayer &&
                       command.TurnNumber == TurnNumber;
            }

            if (!shooter.HasAmmo(command.WeaponId)) return false;

            if (Settings.Practice) return TickCount >= shooter.ReadyAtTick;

            return Phase == MatchPhase.AwaitingShot && playerIndex == ActivePlayer && command.TurnNumber == TurnNumber;
        }

        /// <summary>
        /// Fires the active player's shot. Returns false and changes nothing if the command is invalid now.
        /// Never throws, because commands from the network are untrusted.
        /// </summary>
        public bool TrySubmit(ShotCommand command) => TrySubmit(ActivePlayer, command);

        /// <summary>Fires a shot for a specific player (needed in practice, where anyone may fire).</summary>
        public bool TrySubmit(int playerIndex, ShotCommand command)
        {
            if (!CanSubmit(playerIndex, command)) return false;
            if (command.IsDrive)
            {
                Drive(_tanks[playerIndex], command.DriveColumns);
                return true;
            }

            TankState shooter = _tanks[playerIndex];
            WeaponDefinition weapon = WeaponCatalog.Get(command.WeaponId);
            shooter.UseAmmo(command.WeaponId);

            FixVector2 tip = BarrelTip(shooter, command.AngleDegrees);
            _projectiles.Add(new ProjectileState(
                _nextShellId++, tip, Ballistics.LaunchVelocity(command.AngleDegrees, command.Power), weapon.Id, playerIndex,
                weapon.BounceCount, isFragment: false, ageTicks: 0));

            if (Settings.Practice) shooter.ReadyAtTick = TickCount + PracticeReloadTicks;
            else Phase = MatchPhase.ShotInFlight;

            AddEvent(SimEventKind.ShotFired, tip, playerIndex, amount: weapon.Id);
            return true;
        }

        /// <summary>Advances the world by exactly 1/60 s.</summary>
        public void Tick()
        {
            TickCount++;
            if (Settings.Practice)
            {
                RespawnDummies();
                HealPlayers();
                FireEchoes();
                if (TickCount % PracticePaintBurnTicks == 0)
                {
                    foreach (TankState tank in _tanks) BurnPaint(tank);
                    WearOffPaint();
                }
            }
            if (Phase == MatchPhase.MatchOver || _projectiles.Count == 0) return;

            _nextProjectiles.Clear();
            foreach (ProjectileState shell in _projectiles) StepShell(shell);

            // Swap buffers instead of allocating a new list every tick.
            (_projectiles, _nextProjectiles) = (_nextProjectiles, _projectiles);

            // Practice has no turns: shells from different players simply come and go.
            if (!Settings.Practice && _projectiles.Count == 0) EndTurn();
        }

        /// <summary>
        /// Moves events raised since the last call into <paramref name="into"/>. Presentation calls this after
        /// each Tick or TrySubmit to play effects. It doesn't touch game state.
        /// </summary>
        public void DrainEvents(List<SimEvent> into)
        {
            into.AddRange(_events);
            _events.Clear();
        }

        /// <summary>
        /// Hash of the whole game state. Online peers compare it after each turn to detect a desync early.
        /// FNV-1a: simple and stable across platforms (unlike GetHashCode, which may differ per runtime).
        /// </summary>
        public ulong ComputeChecksum()
        {
            ulong hash = 14695981039346656037UL;
            void Mix(long value)
            {
                unchecked
                {
                    for (int i = 0; i < 8; i++)
                    {
                        hash ^= (byte)(value >> (i * 8));
                        hash *= 1099511628211UL;
                    }
                }
            }

            Mix(TurnNumber);
            Mix(ActivePlayer);
            Mix((int)Phase);
            Mix(Wind.RawValue);
            Mix(_nextShellId);

            // TickCount is deliberately left out: online peers don't run in tick lockstep (shots only apply
            // while nothing moves), so their tick counts differ while their game states match.
            for (int i = 0; i < Terrain.ColumnCount; i++) Mix(Terrain.GetColumnHeight(i).RawValue);
            foreach (TankState tank in _tanks)
            {
                Mix(tank.Position.X.RawValue);
                Mix(tank.Position.Y.RawValue);
                Mix(tank.Health);
                Mix(tank.ReadyAtTick);
                Mix(tank.RespawnAtTick);
                Mix(tank.Fuel);
                Mix(tank.HealAtTick);
                for (int w = 0; w < WeaponCatalog.Count; w++) Mix(tank.GetAmmo(w));
            }

            foreach (ProjectileState shell in _projectiles)
            {
                Mix(shell.Position.X.RawValue);
                Mix(shell.Position.Y.RawValue);
            }

            Mix(_nextCrateId);
            foreach (CrateState crate in _crates)
            {
                Mix(crate.Position.X.RawValue);
                Mix(crate.Position.Y.RawValue);
                Mix(crate.WeaponId);
                Mix(crate.Amount);
            }

            foreach (EchoState echo in _echoes)
            {
                Mix(echo.Position.X.RawValue);
                Mix(echo.Position.Y.RawValue);
                Mix(echo.OwnerIndex);
                Mix(echo.FireAfterTurn);
                Mix(echo.FireAtTick);
            }

            for (int i = 0; i < _paintOwner.Length; i++)
            {
                Mix(_paintOwner[i]);
                Mix(_paintExpires[i]);
            }

            return hash;
        }

        private TankState[] PlaceTanks(MatchSettings settings)
        {
            int count = settings.PlayerCount;

            // Shuffle which slot each player gets so player 1 isn't always on the far left.
            var slots = new int[count];
            for (int i = 0; i < count; i++) slots[i] = i;
            for (int i = count - 1; i > 0; i--)
            {
                int j = _rng.NextInt(0, i + 1);
                (slots[i], slots[j]) = (slots[j], slots[i]);
            }

            // Cap the gap so neighbours are always within range (max range on flat ground is 125), and centre
            // the group so small matches don't leave both players at the far edges.
            Fix64 usable = Terrain.Width - MapEdgeMargin * 2;
            Fix64 spacing = Fix64.Min(usable / (count - 1), MaxTankSpacing);
            Fix64 firstX = (Terrain.Width - spacing * (count - 1)) / 2;
            Fix64 maxJitter = Fix64.Min(spacing / 5, 3);
            var tanks = new TankState[count];

            for (int player = 0; player < count; player++)
            {
                Fix64 jitter = maxJitter > Fix64.Zero ? _rng.NextFix64(-maxJitter, maxJitter) : Fix64.Zero;
                Fix64 x = firstX + spacing * slots[player] + jitter;

                // A flat pad keeps tanks level at the start; later blasts can tilt the ground around them.
                Fix64 ground = Terrain.HeightAt(x);
                Terrain.Flatten(x, TankHitRadius + 1, ground);
                tanks[player] = new TankState(player, new FixVector2(x, ground), settings.StartingHealth,
                    settings.Practice, settings.IsDummy(player), StartingFuel);
            }

            return tanks;
        }

        /// <summary>
        /// Moves a tank column by column, instantly: the whole drive is one command, so online peers never need
        /// to agree on timing (Presentation animates it). Stops at walls, the map edge, other tanks, or empty fuel.
        /// </summary>
        private void Drive(TankState tank, int columns)
        {
            int direction = columns > 0 ? 1 : -1;
            int steps = columns * direction;
            Fix64 step = ColumnWidth * direction;
            Fix64 minX = TankHitRadius + 1;
            Fix64 maxX = Terrain.Width - TankHitRadius - 1;
            int moved = 0;

            for (int i = 0; i < steps; i++)
            {
                if (!Settings.Practice && tank.Fuel <= 0) break;

                Fix64 nextX = tank.Position.X + step;
                if (nextX < minX || nextX > maxX) break;

                Fix64 ground = Terrain.HeightAt(nextX);
                int cost = ClimbCost(ground - tank.Position.Y);
                if (!Settings.Practice && tank.Fuel < cost) break;
                if (BlockedByTank(tank, nextX, direction)) break;

                // Downhill the tank simply follows the ground, like after a crater opens beneath it.
                tank.Position = new FixVector2(nextX, ground);
                if (!Settings.Practice) tank.Fuel -= cost;
                moved++;
                CollectCratesNear(tank);
            }

            if (moved > 0) AddEvent(SimEventKind.TankMoved, CentreOf(tank), tank.PlayerIndex, amount: moved * direction);
        }

        /// <summary>Fuel for one column of driving: 1, plus extra for climbing a wall steeper than a slope.</summary>
        public static int ClimbCost(Fix64 rise)
        {
            if (rise <= MaxClimbPerColumn) return 1;
            return 1 + ((rise - MaxClimbPerColumn) / CliffClimbPerFuel).CeilToInt();
        }

        /// <summary>True if moving to <paramref name="nextX"/> would push into another living tank ahead.</summary>
        private bool BlockedByTank(TankState mover, Fix64 nextX, int direction)
        {
            foreach (TankState other in _tanks)
            {
                if (other == mover || !other.IsAlive) continue;
                Fix64 ahead = (other.Position.X - mover.Position.X) * direction;
                if (ahead > Fix64.Zero && Fix64.Abs(other.Position.X - nextX) < TankHitRadius * 2) return true;
            }

            return false;
        }

        private Fix64 RollWind()
        {
            if (!Settings.WindEnabled) return Fix64.Zero;
            return Fix64.FromRatio(_rng.NextInt(-MaxWind * 10, MaxWind * 10 + 1), 10);
        }

        private void StepShell(ProjectileState shell)
        {
            WeaponDefinition weapon = WeaponCatalog.Get(shell.WeaponId);
            if (shell.IsBurrowing)
            {
                StepBurrow(shell, weapon);
                return;
            }

            FixVector2 position = shell.Position;
            FixVector2 velocity = shell.Velocity;
            Fix64 previousVerticalSpeed = velocity.Y;

            Ballistics.Step(ref position, ref velocity, Wind);

            if (!Terrain.IsInsideX(position.X) || position.Y < LowestShellY || shell.AgeTicks >= MaxShellAgeTicks)
            {
                AddEvent(SimEventKind.ShellLeftMap, position, shell.OwnerIndex);
                return;
            }

            bool reachedApex = previousVerticalSpeed > Fix64.Zero && velocity.Y <= Fix64.Zero;
            if (weapon.Behavior == WeaponBehavior.Cluster && !shell.IsFragment && reachedApex)
            {
                Split(shell, weapon, position, velocity);
                return;
            }

            if (weapon.Behavior == WeaponBehavior.Homing && shell.AgeTicks >= HomingDelayTicks)
                velocity = Steer(shell.OwnerIndex, position, velocity);

            bool hitTank = FindTankAt(position) != null;
            bool hitGround = position.Y <= Terrain.HeightAt(position.X);

            if (!hitTank && hitGround && weapon.Behavior == WeaponBehavior.Drill && !shell.IsFragment)
            {
                // Tunnel on in the direction it was flying, following the ground's shape just under it.
                Fix64 direction = velocity.X < Fix64.Zero ? -Fix64.One : Fix64.One;
                var entry = new FixVector2(position.X, Terrain.HeightAt(position.X) - DrillDepth);
                AddEvent(SimEventKind.Burrowed, entry, shell.OwnerIndex, amount: weapon.Id);
                _nextProjectiles.Add(shell.Burrowing(entry, new FixVector2(DrillSpeed * direction, Fix64.Zero), DrillTicks));
                return;
            }

            if (!hitTank && !hitGround)
            {
                _nextProjectiles.Add(shell.With(position, velocity, shell.BouncesLeft));
                return;
            }

            if (!hitTank && shell.BouncesLeft > 0 && TryBounce(shell, ref position, ref velocity))
            {
                _nextProjectiles.Add(shell.With(position, velocity, shell.BouncesLeft - 1));
                return;
            }

            Detonate(weapon, position, shell.OwnerIndex, shell.IsFragment);
        }

        private void StepBurrow(ProjectileState shell, WeaponDefinition weapon)
        {
            Fix64 x = shell.Position.X + shell.Velocity.X / TicksPerSecond;
            if (!Terrain.IsInsideX(x))
            {
                Detonate(weapon, shell.Position, shell.OwnerIndex, shell.IsFragment);
                return;
            }

            var position = new FixVector2(x, Terrain.HeightAt(x) - DrillDepth);
            bool underTank = false;
            foreach (TankState tank in _tanks)
                if (tank.IsAlive && tank.PlayerIndex != shell.OwnerIndex && Fix64.Abs(tank.Position.X - x) < TankHitRadius)
                    underTank = true;

            if (underTank || shell.BurrowTicks <= 1) Detonate(weapon, position, shell.OwnerIndex, shell.IsFragment);
            else _nextProjectiles.Add(shell.Burrowing(position, shell.Velocity, shell.BurrowTicks - 1));
        }

        /// <summary>Lodestone: bends the shell's path toward the nearest other tank in range.</summary>
        private FixVector2 Steer(int ownerIndex, FixVector2 position, FixVector2 velocity)
        {
            TankState target = null;
            Fix64 best = HomingRange;
            foreach (TankState tank in _tanks)
            {
                if (!tank.IsAlive || tank.PlayerIndex == ownerIndex) continue;
                Fix64 distance = FixVector2.Distance(CentreOf(tank), position);
                if (distance >= best) continue;
                best = distance;
                target = tank;
            }

            if (target == null) return velocity;
            FixVector2 pull = (CentreOf(target) - position).Normalized * (HomingPull / TicksPerSecond);
            return velocity + pull;
        }

        private void Split(ProjectileState shell, WeaponDefinition weapon, FixVector2 position, FixVector2 velocity)
        {
            int middle = (weapon.FragmentCount - 1) / 2;
            for (int i = 0; i < weapon.FragmentCount; i++)
            {
                var fragmentVelocity = new FixVector2(velocity.X + weapon.FragmentSpread * (i - middle), velocity.Y);
                _nextProjectiles.Add(new ProjectileState(
                    _nextShellId++, position, fragmentVelocity, shell.WeaponId, shell.OwnerIndex, 0, isFragment: true, ageTicks: 0));
            }

            AddEvent(SimEventKind.Split, position, shell.OwnerIndex, amount: weapon.Id);
        }

        /// <returns>False if the shell is too slow to bounce and should explode instead.</returns>
        private bool TryBounce(ProjectileState shell, ref FixVector2 position, ref FixVector2 velocity)
        {
            FixVector2 normal = Terrain.NormalAt(position.X);
            Fix64 intoSurface = FixVector2.Dot(velocity, normal);
            if (intoSurface < Fix64.Zero) velocity -= normal * (intoSurface * 2);
            velocity *= BounceDamping;

            if (velocity.Magnitude < MinBounceSpeed) return false;

            position = new FixVector2(position.X, Terrain.HeightAt(position.X) + BounceLift);
            AddEvent(SimEventKind.Bounced, position, shell.OwnerIndex, amount: shell.WeaponId);
            return true;
        }

        private void Detonate(WeaponDefinition weapon, FixVector2 position, int ownerIndex, bool isFragment = false,
            bool isEcho = false)
        {
            if (weapon.Behavior == WeaponBehavior.Teleport)
            {
                Teleport(_tanks[ownerIndex], position);
                return;
            }

            if (weapon.Behavior == WeaponBehavior.Mound)
            {
                Terrain.Raise(position, weapon.BlastRadius);
                AddEvent(SimEventKind.MoundRaised, position, ownerIndex, weapon.BlastRadius, weapon.Id);
                SettleTanks();
                return;
            }

            Terrain.Carve(position, weapon.BlastRadius);
            AddEvent(SimEventKind.Exploded, position, ownerIndex, weapon.BlastRadius, weapon.Id);
            CollectCratesInBlast(position, weapon.BlastRadius, ownerIndex);

            foreach (TankState tank in _tanks)
            {
                if (!tank.IsAlive) continue;

                // Measure from the edge of the tank, not its centre, so a blast that clips the hull counts.
                Fix64 distance = FixVector2.Distance(CentreOf(tank), position);
                Fix64 fromEdge = Fix64.Max(Fix64.Zero, distance - TankHitRadius);
                if (fromEdge >= weapon.BlastRadius) continue;

                Fix64 falloff = (weapon.BlastRadius - fromEdge) / weapon.BlastRadius;
                int damage = (falloff * weapon.Damage).FloorToInt();
                if (damage < 1) damage = 1;
                ApplyDamage(tank, damage, ownerIndex);
            }

            SettleTanks(ownerIndex);

            if (weapon.Behavior == WeaponBehavior.Paint) PaintGround(position, ownerIndex);
            if (weapon.Behavior == WeaponBehavior.Echo && !isEcho) ArmEcho(position, ownerIndex);
            if (weapon.Behavior == WeaponBehavior.Burst && !isFragment) Burst(weapon, position, ownerIndex);
        }

        private void Teleport(TankState tank, FixVector2 landing)
        {
            if (!tank.IsAlive) return;
            Fix64 oldX = tank.Position.X;
            Fix64 minX = TankHitRadius + 1;
            Fix64 maxX = Terrain.Width - TankHitRadius - 1;
            Fix64 x = Fix64.Max(minX, Fix64.Min(maxX, landing.X));

            // Landing on a tank puts you beside it, on the side you came from.
            for (int attempt = 0; attempt < 8; attempt++)
            {
                TankState blocker = null;
                foreach (TankState other in _tanks)
                    if (other != tank && other.IsAlive && Fix64.Abs(other.Position.X - x) < TankHitRadius * 2) blocker = other;
                if (blocker == null) break;
                Fix64 side = oldX < blocker.Position.X ? -Fix64.One : Fix64.One;
                x = Fix64.Max(minX, Fix64.Min(maxX, blocker.Position.X + side * (TankHitRadius * 2 + Fix64.FromRatio(1, 2))));
            }

            tank.Position = new FixVector2(x, Terrain.HeightAt(x));
            AddEvent(SimEventKind.Teleported, CentreOf(tank), tank.PlayerIndex, radius: oldX);
            CollectCratesNear(tank);
        }

        private void PaintGround(FixVector2 centre, int ownerIndex)
        {
            int from = Terrain.ColumnAt(centre.X - PaintHalfWidth);
            int to = Terrain.ColumnAt(centre.X + PaintHalfWidth);
            int expires = Settings.Practice ? TickCount + PracticePaintTicks : TurnNumber + PaintRounds * _tanks.Length;
            for (int column = from; column <= to; column++)
            {
                _paintOwner[column] = ownerIndex;
                _paintExpires[column] = expires;
            }

            PaintVersion++;
            AddEvent(SimEventKind.Painted, centre, ownerIndex, PaintHalfWidth);
        }

        /// <summary>A tank sitting on someone else's paint is hurt (by the paint's owner).</summary>
        private void BurnPaint(TankState tank)
        {
            if (!tank.IsAlive) return;
            int owner = _paintOwner[Terrain.ColumnAt(tank.Position.X)];
            if (owner >= 0 && owner != tank.PlayerIndex) ApplyDamage(tank, PaintDamage, owner);
        }

        private void WearOffPaint()
        {
            bool changed = false;
            for (int i = 0; i < _paintOwner.Length; i++)
            {
                if (_paintOwner[i] < 0) continue;
                bool expired = Settings.Practice ? TickCount >= _paintExpires[i] : TurnNumber >= _paintExpires[i];
                if (!expired) continue;
                _paintOwner[i] = -1;
                _paintExpires[i] = 0;
                changed = true;
            }

            if (changed) PaintVersion++;
        }

        private void ArmEcho(FixVector2 position, int ownerIndex)
        {
            _echoes.Add(new EchoState(position, ownerIndex, TurnNumber + 1, TickCount + PracticeEchoDelayTicks));
            AddEvent(SimEventKind.EchoArmed, position, ownerIndex);
        }

        /// <summary>Sets off echoes that are due: in practice by time, otherwise when the turn after the shot ends.</summary>
        private void FireEchoes()
        {
            for (int i = 0; i < _echoes.Count; i++)
            {
                EchoState echo = _echoes[i];
                bool due = Settings.Practice ? TickCount >= echo.FireAtTick : TurnNumber >= echo.FireAfterTurn;
                if (!due) continue;

                _echoes.RemoveAt(i--);
                // The first blast dug a crater: go off at the bottom of it, not in the air above.
                Fix64 ground = Terrain.HeightAt(echo.Position.X);
                var at = new FixVector2(echo.Position.X, Fix64.Min(echo.Position.Y, ground));
                Detonate(WeaponCatalog.Get(WeaponCatalog.EchoId), at, echo.OwnerIndex, isEcho: true);
            }
        }

        /// <summary>Popcorn: throws mini-shells up and outward from the blast.</summary>
        private void Burst(WeaponDefinition weapon, FixVector2 position, int ownerIndex)
        {
            // Start above both the ground and any tank that was hit, so the pieces don't go off instantly.
            Fix64 y = Fix64.Max(Terrain.HeightAt(position.X), position.Y) + 3;
            var from = new FixVector2(position.X, y);
            for (int i = 0; i < weapon.FragmentCount; i++)
            {
                // Spread evenly either side: -3/2, -1/2, 1/2, 3/2 times the spread for four pieces.
                Fix64 offset = Fix64.FromRatio(2 * i - (weapon.FragmentCount - 1), 2);
                var velocity = new FixVector2(weapon.FragmentSpread * offset, BurstLift);
                _nextProjectiles.Add(new ProjectileState(
                    _nextShellId++, from, velocity, weapon.Id, ownerIndex, 0, isFragment: true, ageTicks: 0));
            }

            AddEvent(SimEventKind.Split, from, ownerIndex, amount: weapon.Id);
        }

        private void ApplyDamage(TankState tank, int damage, int ownerIndex)
        {
            if (Settings.Practice && !tank.IsDummy)
            {
                // Players feel hits in practice (their health drops) but can't die, and heal back soon after.
                // The full hit is reported so they learn each weapon's damage.
                tank.Health = tank.Health - damage < 1 ? 1 : tank.Health - damage;
                tank.HealAtTick = TickCount + PracticeHealDelayTicks;
                AddEvent(SimEventKind.TankDamaged, CentreOf(tank), tank.PlayerIndex, amount: damage, source: ownerIndex);
                if (ownerIndex != tank.PlayerIndex) _tanks[ownerIndex].DamageDealt += damage;
                return;
            }

            int dealt = damage < tank.Health ? damage : tank.Health;
            tank.Health -= dealt;
            AddEvent(SimEventKind.TankDamaged, CentreOf(tank), tank.PlayerIndex, amount: dealt, source: ownerIndex);

            bool selfDamage = ownerIndex == tank.PlayerIndex;
            if (!selfDamage) _tanks[ownerIndex].DamageDealt += dealt;

            if (!tank.IsAlive)
            {
                AddEvent(SimEventKind.TankDestroyed, CentreOf(tank), tank.PlayerIndex, amount: ownerIndex);
                if (!selfDamage) _tanks[ownerIndex].Kills++;
                if (tank.IsDummy) tank.RespawnAtTick = TickCount + DummyRespawnTicks;
            }
        }

        /// <summary>Practice: brings destroyed dummies back, at full health, somewhere new.</summary>
        private void RespawnDummies()
        {
            foreach (TankState tank in _tanks)
            {
                if (!tank.IsDummy || tank.IsAlive || TickCount < tank.RespawnAtTick) continue;

                Fix64 x = PickRespawnX(tank);
                Fix64 ground = Terrain.HeightAt(x);
                Terrain.Flatten(x, TankHitRadius + 1, ground);
                tank.Position = new FixVector2(x, ground);
                tank.Health = tank.MaxHealth;
                AddEvent(SimEventKind.TankRespawned, CentreOf(tank), tank.PlayerIndex);
            }
        }

        /// <summary>Practice: players who haven't been hit for a moment heal back to full.</summary>
        private void HealPlayers()
        {
            foreach (TankState tank in _tanks)
            {
                if (tank.IsDummy || tank.Health >= tank.MaxHealth || TickCount < tank.HealAtTick) continue;
                int healed = tank.Health + PracticeHealPerTick;
                tank.Health = healed > tank.MaxHealth ? tank.MaxHealth : healed;
            }
        }

        /// <summary>A random spot not too close to any other living tank (best effort on a crowded map).</summary>
        private Fix64 PickRespawnX(TankState respawning)
        {
            Fix64 x = respawning.Position.X;
            for (int attempt = 0; attempt < RespawnAttempts; attempt++)
            {
                x = _rng.NextFix64(MapEdgeMargin, Terrain.Width - MapEdgeMargin);
                bool clear = true;
                foreach (TankState other in _tanks)
                {
                    if (other != respawning && other.IsAlive && Fix64.Abs(other.Position.X - x) < RespawnClearance)
                    {
                        clear = false;
                        break;
                    }
                }

                if (clear) break;
            }

            return x;
        }

        /// <summary>
        /// Tanks drop (or rise) to the ground under them after the terrain changes. A long drop hurts, credited to
        /// whoever blew the ground away (<paramref name="causedBy"/>), so undercutting a tank is a real tactic.
        /// </summary>
        private void SettleTanks(int causedBy = -1)
        {
            foreach (TankState tank in _tanks)
            {
                Fix64 ground = Terrain.HeightAt(tank.Position.X);
                Fix64 drop = tank.Position.Y - ground;
                tank.Position = new FixVector2(tank.Position.X, ground);
                if (!tank.IsAlive || drop <= SafeFallHeight) continue;

                int damage = ((drop - SafeFallHeight) * FallDamagePerUnit).FloorToInt();
                if (damage < 1) damage = 1;
                if (damage > MaxFallDamage) damage = MaxFallDamage;
                AddEvent(SimEventKind.TankFell, CentreOf(tank), tank.PlayerIndex, drop);
                ApplyDamage(tank, damage, causedBy >= 0 ? causedBy : tank.PlayerIndex);
            }

            foreach (CrateState crate in _crates)
                crate.Position = new FixVector2(crate.Position.X, Terrain.HeightAt(crate.Position.X));
        }

        /// <summary>
        /// Start of a turn: sometimes drop a crate somewhere random. It lands instantly (see CrateState), so no
        /// state changes while players are aiming: online peers stay in step.
        /// </summary>
        private void MaybeDropCrate()
        {
            if (Settings.Practice || _crates.Count > 0 || TurnNumber < FirstCrateTurn) return;
            if (_rng.NextInt(0, 100) >= CrateChancePercent) return;

            Fix64 x = _rng.NextFix64(MapEdgeMargin, Terrain.Width - MapEdgeMargin);
            int weaponId = CrateState.RepairKit;
            int amount = RepairKitHealth;
            int roll = _rng.NextInt(0, 4);
            if (roll > 0)
            {
                // Only weapons that run out are worth finding.
                var limited = new List<int>();
                foreach (WeaponDefinition weapon in WeaponCatalog.All)
                    if (!weapon.HasUnlimitedAmmo) limited.Add(weapon.Id);
                weaponId = limited[_rng.NextInt(0, limited.Count)];
                amount = _rng.NextInt(1, 3);
            }

            var crate = new CrateState(_nextCrateId++, new FixVector2(x, Terrain.HeightAt(x)), weaponId, amount);
            _crates.Add(crate);
            AddEvent(SimEventKind.CrateDropped, crate.Position, -1, amount: crate.Id);
        }

        private void CollectCratesInBlast(FixVector2 position, Fix64 radius, int ownerIndex)
        {
            for (int i = _crates.Count - 1; i >= 0; i--)
            {
                // Measured to the crate's middle, about one unit above its base.
                FixVector2 middle = _crates[i].Position + new FixVector2(0, 1);
                if (FixVector2.Distance(middle, position) <= radius + 1) Collect(i, _tanks[ownerIndex]);
            }
        }

        private void CollectCratesNear(TankState tank)
        {
            for (int i = _crates.Count - 1; i >= 0; i--)
                if (Fix64.Abs(_crates[i].Position.X - tank.Position.X) <= CratePickupDistance) Collect(i, tank);
        }

        private void Collect(int index, TankState tank)
        {
            CrateState crate = _crates[index];
            _crates.RemoveAt(index);
            if (crate.WeaponId == CrateState.RepairKit)
            {
                int healed = tank.Health + crate.Amount;
                if (tank.IsAlive) tank.Health = healed > tank.MaxHealth ? tank.MaxHealth : healed;
            }
            else
            {
                tank.AddAmmo(crate.WeaponId, crate.Amount);
            }

            AddEvent(SimEventKind.CrateCollected, crate.Position, tank.PlayerIndex, radius: crate.Amount, amount: crate.WeaponId);
        }

        private TankState FindTankAt(FixVector2 position)
        {
            Fix64 radiusSquared = TankHitRadius * TankHitRadius;
            foreach (TankState tank in _tanks)
            {
                if (tank.IsAlive && (CentreOf(tank) - position).SqrMagnitude < radiusSquared) return tank;
            }

            return null;
        }

        private void EndTurn()
        {
            // End-of-turn effects come first, since they can decide the match.
            FireEchoes();
            BurnPaint(_tanks[ActivePlayer]);

            int alive = 0;
            int lastAlive = -1;
            foreach (TankState tank in _tanks)
            {
                if (!tank.IsAlive) continue;
                alive++;
                lastAlive = tank.PlayerIndex;
            }

            if (alive <= 1)
            {
                Phase = MatchPhase.MatchOver;
                WinnerIndex = lastAlive;
                AddEvent(SimEventKind.MatchEnded, FixVector2.Zero, lastAlive);
                return;
            }

            int next = ActivePlayer;
            do next = (next + 1) % _tanks.Length;
            while (!_tanks[next].IsAlive);

            ActivePlayer = next;
            TurnNumber++;
            WearOffPaint();
            // Wind is rolled once per match, not per turn: the same angle and power must land in the same place
            // every turn, so players can learn from their last shot and correct it.
            Phase = MatchPhase.AwaitingShot;
            AddEvent(SimEventKind.TurnStarted, _tanks[next].Position, next);
            RefillFuel(_tanks[next]);
            MaybeDropCrate();
        }

        private void RefillFuel(TankState tank)
        {
            if (Settings.Practice) return; // practice driving is free anyway
            int room = StartingFuel - tank.Fuel;
            int gained = room < FuelRefillPerTurn ? room : FuelRefillPerTurn;
            if (gained <= 0) return;
            tank.Fuel += gained;
            AddEvent(SimEventKind.FuelRefilled, tank.Position, tank.PlayerIndex, amount: gained);
        }

        private void AddEvent(SimEventKind kind, FixVector2 position, int playerIndex,
            Fix64 radius = default, int amount = 0, int source = -1)
        {
            _events.Add(new SimEvent(kind, position, radius, playerIndex, amount, source));
        }
    }
}
