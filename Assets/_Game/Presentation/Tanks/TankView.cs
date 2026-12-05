using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.Tanks
{
    /// <summary>
    /// A 3D tank built from lit primitive shapes (tracks, wheels, hull, dome, barrel) that casts real shadows,
    /// plus a health bar, marker and aim guide drawn as flat sprites on the battlefield plane.
    /// It copies the simulation's state; the only things it adds are smoothing (falling into a crater, the barrel
    /// swinging) and the aim guide, which starts at the exact point and direction the simulation fires from.
    /// </summary>
    /// <remarks>
    /// The body sits just behind the battlefield plane (z from <see cref="FrontZ"/> back), on the ground's 3D top.
    /// Everything drawn on the plane itself (explosions, the guide, the muzzle flash, the cut-away front of the
    /// ground) is therefore in front of it, exactly as it was when the tank was flat.
    /// </remarks>
    public sealed class TankView
    {
        private const float HullWidth = 3f;
        private const float HealthBarWidth = 2.4f;
        private const float HealthBarHeight = 0.16f;
        private const float HitShowSeconds = 2.5f;    // a hit brings the faint health bar up to full for this long
        private const float FallSpeed = 25f;
        private const float BarrelEase = 30f;          // higher = barrel catches up with the aim faster
        private const int GuideDots = 10;
        private const float GuideMinLength = 3f;       // world units beyond the muzzle at power 0
        private const float GuideMaxLength = 14f;      // ... and at power 100: long enough to judge the angle well
        private const float MarkerHeight = 4.1f;
        private const float DriveSpeed = 4f;           // units per second the view follows a drive at
        private const float ClimbSpeed = 6f;           // units per second up a wall too steep to just roll up
        private const float ClimbStep = 0.6f;          // a rise bigger than this ahead is climbed, not rolled over
        private const float SnapDistance = 8f;         // further than this (a respawn) jumps instead of driving
        private const float MaxTilt = 25f;
        private const float WheelRadius = 0.25f;
        private const float RecoilDistance = 0.45f;
        private const float RecoilSeconds = 0.25f;
        private const int PuffCount = 10;
        private const float FrontZ = 0.1f;             // the tank's front face, just behind the battlefield plane
        private const float Depth = 2.1f;
        private const float TrackSpan = 3.3f;          // between the drive sprocket and idler centres
        private const float TurretTurnRate = 7f;
        private const float AntennaStiffness = 140f;
        private const float AntennaDamping = 5f;
        private const float MidZ = FrontZ + Depth / 2f;
        // Smoke rises from behind the body. On the battlefield plane it would be in front of the 3D tank and smear
        // dark blobs across its face (as flat sprites, the puffs were simply drawn under the body).
        private const float PuffZ = FrontZ + Depth + 0.2f;

        private readonly Transform _root;
        private readonly Transform _barrelPivot;
        private readonly Transform _body;
        private readonly SpriteRenderer _shadow;
        private Transform _barrel;
        private readonly SpriteRenderer _flash;
        private readonly List<Transform> _wheels = new List<Transform>();
        private Transform _turret;
        private Transform _antenna;
        private float _turretYaw;
        private float _antennaAngle;
        private float _antennaSpeed;
        private readonly SpriteRenderer[] _lampGlow = new SpriteRenderer[2];
        private readonly SpriteRenderer[] _lampPool = new SpriteRenderer[2];
        private readonly Puff[] _puffs = new Puff[PuffCount];
        private float _displayX;
        private bool _snapNext;
        private float _tilt;
        private float _recoil;
        private float _puffTimer;
        private float _turretHeight;
        private readonly float _idlePhase;
        private readonly List<(Renderer part, Color baseColor)> _tinted = new List<(Renderer, Color)>();
        private bool _shownAlive = true;
        private readonly Transform _healthFill;
        private readonly SpriteRenderer _healthFillRenderer;
        private readonly SpriteRenderer _healthBack;
        private readonly Transform _healthLoss;
        private readonly SpriteRenderer _healthLossRenderer;
        private readonly GameObject _healthBar;
        private int _lastHealth = -1;
        private float _hitShow;
        private float _shownLoss;
        private readonly Transform _marker;
        private readonly Transform _guide;
        private readonly SpriteRenderer[] _guideDots = new SpriteRenderer[GuideDots];
        private readonly SpriteRenderer[] _guideBacks = new SpriteRenderer[GuideDots];
        // Dark outline behind every guide piece: a bright dot alone vanishes against snow or pale sky, a dark one
        // against earth. Light-on-dark reads on any background.
        private static readonly Color GuideOutline = new Color(0.04f, 0.05f, 0.08f, 0.85f);
        private Color _guideTint;
        private readonly Transform _reticle;
        private readonly float _barrelLength;
        private float _displayY;
        private float _shownAngle;
        private bool _initialised;

        public TankView(Transform parent, int seat, Color color)
        {
            _root = new GameObject($"Tank {seat + 1}").transform;
            _root.SetParent(parent, false);

            // The hull tilts with the ground around the turret centre; the barrel doesn't tilt, because its angle
            // is a world angle in the simulation (0 = fire right) and must match where the shell goes.
            _turretHeight = FixConvert.ToFloat(MatchSimulation.TurretHeight);
            _idlePhase = seat * 1.7f; // so tanks don't bob in unison
            _body = new GameObject("Body").transform;
            _body.SetParent(_root, false);
            _body.localPosition = new Vector3(0f, _turretHeight, 0f);

            // Contact shadow on the ground under the tank: darkens the ground where the sun's shadow can't reach
            // (right underneath). It's on the root (not the tilting body) so it always lies along the ground,
            // flat on the ground's top rather than standing on the battlefield plane.
            _shadow = SpriteFactory.CreateRenderer("GroundShadow", _root, ProceduralSprites.SoftDot, new Color(0f, 0f, 0f, 0.4f), 10);
            _shadow.transform.localScale = new Vector3(4.8f, Depth + 1.2f, 1f);

            BuildHull(color);
            BuildTurret(color);
            _barrelPivot = new GameObject("BarrelPivot").transform;
            _barrelPivot.SetParent(_root, false);
            _barrelPivot.localPosition = new Vector3(0f, _turretHeight, 0f);
            _barrelLength = FixConvert.ToFloat(MatchSimulation.BarrelLength);
            BuildGun(color, _barrelLength);
            float barrelLength = _barrelLength;

            _flash = SpriteFactory.CreateRenderer("MuzzleFlash", _barrelPivot, ProceduralSprites.ShadedBall, new Color(1f, 0.85f, 0.4f, 0f), 21);
            _flash.transform.localPosition = new Vector3(barrelLength + 0.35f, 0f, 0f);

            for (int i = 0; i < PuffCount; i++)
            {
                SpriteRenderer puff = SpriteFactory.CreateRenderer("Puff", parent, ProceduralSprites.ShadedBall, Color.clear, 9);
                puff.gameObject.SetActive(false);
                _puffs[i] = new Puff { Renderer = puff };
            }

            _healthBar = new GameObject("HealthBar");
            _healthBar.transform.SetParent(_root, false);
            // A thin line over the tank: faint most of the time (the battlefield comes first), bright on this tank's
            // turn and for a moment after a hit, when a pale piece shows what was just lost before it drains away.
            _healthBar.transform.localPosition = new Vector3(0f, 3.3f, 0f);
            _healthBack = SpriteFactory.CreateRenderer("Back", _healthBar.transform, SpriteFactory.Square, new Color(0f, 0f, 0f, 0.5f), 15);
            _healthBack.transform.localScale = new Vector3(HealthBarWidth + 0.12f, HealthBarHeight + 0.1f, 1f);
            _healthLossRenderer = SpriteFactory.CreateRenderer("Loss", _healthBar.transform, SpriteFactory.Square, Color.white, 16);
            _healthLoss = _healthLossRenderer.transform;
            _healthFillRenderer = SpriteFactory.CreateRenderer("Fill", _healthBar.transform, SpriteFactory.Square, Color.green, 17);
            _healthFill = _healthFillRenderer.transform;

            // Turn marker: an arrow in the player's colour pointing down at the tank.
            Color markerTint = Color.Lerp(color, Color.white, 0.25f);
            SpriteRenderer marker = SpriteFactory.CreateRenderer("TurnMarker", _root, ProceduralSprites.Chevron, markerTint, 16);
            _marker = marker.transform;
            _marker.localScale = new Vector3(0.9f, 0.75f, 1f);

            // Aim guide: dots leaving the muzzle in the firing direction, longer with more power, ending in a
            // ring. It is a straight line on purpose: it shows angle and power, not where the shell lands.
            _guide = new GameObject("AimGuide").transform;
            _guide.SetParent(_barrelPivot, false);
            _guideTint = Color.Lerp(color, Color.white, 0.45f);
            for (int i = 0; i < GuideDots; i++)
            {
                _guideDots[i] = SpriteFactory.CreateRenderer("Dot", _guide, ProceduralSprites.ShadedBall, _guideTint, 17);
                _guideDots[i].transform.localScale = new Vector3(0.36f, 0.36f, 1f);
                // A child, so it moves with its dot; scale is relative to the dot.
                _guideBacks[i] = SpriteFactory.CreateRenderer("Outline", _guideDots[i].transform, ProceduralSprites.ShadedBall, GuideOutline, 16);
                _guideBacks[i].transform.localScale = new Vector3(1.5f, 1.5f, 1f);
            }

            SpriteRenderer reticle = SpriteFactory.CreateRenderer("Reticle", _guide, ProceduralSprites.Ring, _guideTint, 17);
            _reticle = reticle.transform;
            _reticle.localScale = new Vector3(0.85f, 0.85f, 1f);
            // A ring has two edges, so it gets a dark ring just outside and one just inside.
            SpriteRenderer outer = SpriteFactory.CreateRenderer("OutlineOuter", _reticle, ProceduralSprites.Ring, GuideOutline, 16);
            outer.transform.localScale = new Vector3(1.14f, 1.14f, 1f);
            SpriteRenderer inner = SpriteFactory.CreateRenderer("OutlineInner", _reticle, ProceduralSprites.Ring, GuideOutline, 16);
            inner.transform.localScale = new Vector3(0.88f, 0.88f, 1f);
        }

        /// <param name="aimAngle">The whole-degree angle that would be fired, so the barrel never lies by a fraction.</param>
        /// <param name="aimPower">0..100, sets the aim guide's length.</param>
        /// <param name="groundAt">Terrain height at a world x, for tilting the hull and placing it while driving.</param>
        public void Sync(TankState tank, int aimAngle, int aimPower, bool isActive, float deltaTime, float time,
            System.Func<float, float> groundAt)
        {
            Vector2 position = FixConvert.ToVector2(tank.Position);
            if (!_initialised)
            {
                _displayX = position.x;
                _displayY = position.y;
                _shownAngle = aimAngle;
                _initialised = true;
            }

            // A drive is applied instantly by the simulation; the view drives there at a steady speed, following
            // the ground on the way. Large jumps (a dummy respawning elsewhere) snap.
            float previousX = _displayX;
            bool climbing = false;
            if (_snapNext || Mathf.Abs(position.x - _displayX) > SnapDistance)
            {
                _displayX = position.x;
                _displayY = position.y;
                _snapNext = false;
            }
            else
            {
                float nextX = Mathf.MoveTowards(_displayX, position.x, DriveSpeed * deltaTime);
                float rise = groundAt(nextX) - _displayY;
                // A wall ahead: the tank claws straight up it before rolling on, so it never cuts through a cliff.
                // Only while driving: ground rising under a parked tank (a Molehill) still snaps, so it never sinks.
                climbing = nextX != _displayX && rise > ClimbStep;
                if (climbing) _displayY = Mathf.MoveTowards(_displayY, groundAt(nextX), ClimbSpeed * deltaTime);
                else _displayX = nextX;
            }
            bool driving = Mathf.Abs(position.x - _displayX) > 0.001f;
            float targetY = driving ? groundAt(_displayX) : position.y;

            // Falling is shown smoothly; rising (onto a fresh mound or up a slope) snaps so tanks never sink in.
            if (!climbing)
                _displayY = targetY > _displayY ? targetY : Mathf.MoveTowards(_displayY, targetY, FallSpeed * deltaTime);
            _root.localPosition = new Vector3(_displayX, _displayY, 0f);

            // Wheels roll by the distance travelled; the hull leans with the slope under it.
            float moved = _displayX - previousX;
            foreach (Transform wheelTransform in _wheels)
                wheelTransform.localRotation *= Quaternion.Euler(0f, 0f, -moved / WheelRadius * Mathf.Rad2Deg);
            float slope = Mathf.Atan2(groundAt(_displayX + 1.4f) - groundAt(_displayX - 1.4f), 2.8f) * Mathf.Rad2Deg;
            float targetTilt = tank.IsAlive ? Mathf.Clamp(slope, -MaxTilt, MaxTilt) : Mathf.Clamp(slope, -MaxTilt, MaxTilt) + 6f;
            _tilt = Mathf.Lerp(_tilt, targetTilt, 1f - Mathf.Exp(-10f * deltaTime));
            // A tiny engine idle bob makes a living tank read as "on" (wrecks stay still).
            float idle = tank.IsAlive ? Mathf.Sin(time * 9f + _idlePhase) * 0.015f : 0f;
            _body.localPosition = new Vector3(0f, _turretHeight + idle, 0f);
            _body.localRotation = Quaternion.Euler(0f, 0f, _tilt);
            _shadow.transform.localRotation = Quaternion.Euler(0f, 0f, _tilt) * Quaternion.Euler(90f, 0f, 0f);
            // Airborne (falling into a crater): the shadow stays on the ground below, smaller and fainter.
            float lift = Mathf.Max(0f, _displayY - groundAt(_displayX));
            _shadow.transform.localPosition = new Vector3(0f, 0.04f - lift, MidZ);
            float fade = Mathf.Clamp01(1f - lift / 6f);
            _shadow.color = new Color(0f, 0f, 0f, 0.4f * fade);

            // Recoil: the gun snaps back and eases forward again.
            _recoil = Mathf.MoveTowards(_recoil, 0f, deltaTime / RecoilSeconds);
            _barrel.localPosition = new Vector3(-RecoilDistance * _recoil * _recoil, 0f, 0f);
            _flash.color = new Color(1f, 0.85f, 0.4f, Mathf.Clamp01(_recoil * 2.5f - 1.2f));
            _flash.transform.localScale = Vector3.one * (0.6f + _recoil * 0.9f);

            UpdatePuffs(tank, driving, moved, deltaTime);

            // Ease towards the target rather than jumping a whole degree at a time; fine aim moves only a few
            // degrees a second, so snapping would look like ticking. Frame-rate independent exponential ease.
            _shownAngle = Mathf.Lerp(_shownAngle, aimAngle, 1f - Mathf.Exp(-BarrelEase * deltaTime));
            if (Mathf.Abs(_shownAngle - aimAngle) < 0.01f) _shownAngle = aimAngle;
            _barrelPivot.localRotation = Quaternion.Euler(0f, 0f, _shownAngle);
            UpdateDetails(tank, moved, deltaTime);

            UpdateHealthBar(tank, isActive, deltaTime);

            bool showAim = isActive && tank.IsAlive && !tank.IsDummy;
            _marker.gameObject.SetActive(showAim);
            _marker.localPosition = new Vector3(0f, MarkerHeight + Mathf.Abs(Mathf.Sin(time * 4f)) * 0.35f, 0f);

            _guide.gameObject.SetActive(showAim);
            if (showAim) PlaceGuide(aimPower, time);

            // Wrecks go dark. Only recoloured when that changes: it's a property block per part.
            if (tank.IsAlive != _shownAlive)
            {
                _shownAlive = tank.IsAlive;
                Color tint = tank.IsAlive ? Color.white : new Color(0.3f, 0.3f, 0.3f, 1f);
                foreach ((Renderer part, Color baseColor) in _tinted) MeshFactory.SetColor(part, baseColor * tint);
            }

            _barrelPivot.gameObject.SetActive(tank.IsAlive);
        }

        private void UpdateHealthBar(TankState tank, bool isActive, float deltaTime)
        {
            float health = tank.MaxHealth > 0 ? Mathf.Clamp01(tank.Health / (float)tank.MaxHealth) : 0f;
            if (_lastHealth >= 0 && tank.Health < _lastHealth) _hitShow = HitShowSeconds;
            if (_lastHealth < 0) _shownLoss = health;
            _lastHealth = tank.Health;
            _hitShow = Mathf.Max(0f, _hitShow - deltaTime);

            // The lost piece holds a moment, then drains down to the new health.
            if (_hitShow < HitShowSeconds - 0.5f) _shownLoss = Mathf.MoveTowards(_shownLoss, health, deltaTime * 0.6f);
            _shownLoss = Mathf.Max(_shownLoss, health);

            _healthBar.SetActive(tank.IsAlive);
            if (!tank.IsAlive) return;
            float show = Mathf.Max(isActive ? 1f : 0f, Mathf.Clamp01(_hitShow / 0.6f), health < 0.3f ? 0.8f : 0f);
            float alpha = Mathf.Lerp(0.38f, 1f, show);

            SetBar(_healthFill, health);
            SetBar(_healthLoss, _shownLoss);
            Color color = UI.MatchHud.HealthColor(health);
            _healthFillRenderer.color = new Color(color.r, color.g, color.b, alpha);
            _healthLossRenderer.color = new Color(1f, 1f, 1f, alpha * 0.75f);
            _healthBack.color = new Color(0f, 0f, 0f, 0.45f * alpha);
        }

        /// <summary>Sizes a bar from the left edge.</summary>
        private static void SetBar(Transform bar, float fraction)
        {
            bar.localScale = new Vector3(HealthBarWidth * fraction, HealthBarHeight, 1f);
            bar.localPosition = new Vector3(-HealthBarWidth * (1f - fraction) / 2f, 0f, 0f);
        }

        /// <summary>The end of the barrel on the battlefield plane, where shells leave.</summary>
        public Vector2 Muzzle => _barrelPivot.TransformPoint(new Vector3(_barrelLength + 0.3f, 0f, 0f));

        /// <summary>Call when this tank fires: barrel recoil, muzzle flash and a puff of smoke.</summary>
        public void Fire()
        {
            _recoil = 1f;
            _antennaSpeed += _shownAngle > 90f ? 260f : -260f; // the blast throws the antenna back
            Vector3 muzzle = Muzzle;
            for (int i = 0; i < 3; i++)
                SpawnPuff(muzzle, new Vector2(Random.Range(-0.8f, 0.8f), Random.Range(0.4f, 1.4f)), 0.9f, new Color(0.85f, 0.85f, 0.85f, 0.7f));
        }

        private sealed class Puff
        {
            public SpriteRenderer Renderer;
            public Vector2 Velocity;
            public float Age;
            public float Life;
            public float Size;
            public Color Color;
        }

        /// <summary>Exhaust while driving, and dark smoke when badly damaged.</summary>
        private void UpdatePuffs(TankState tank, bool driving, float moved, float deltaTime)
        {
            _puffTimer -= deltaTime;
            bool damaged = tank.IsAlive && tank.Health <= tank.MaxHealth * 0.4f;
            bool wreck = !tank.IsAlive;
            if (_puffTimer <= 0f && (driving || damaged || wreck))
            {
                if (driving)
                {
                    // Exhaust from the back of the hull, drifting opposite to the direction of travel.
                    float back = moved > 0f ? -1.5f : 1.5f;
                    Vector3 at = _body.TransformPoint(new Vector3(-1.3f, 1.2f - _turretHeight, 0f));
                    SpawnPuff(at, new Vector2(back * 0.4f, 0.8f), 0.55f, new Color(0.55f, 0.52f, 0.48f, 0.55f));
                    _puffTimer = 0.09f;
                }
                else
                {
                    Vector3 at = _body.TransformPoint(new Vector3(Random.Range(-0.6f, 0.6f), 0.4f, 0f));
                    SpawnPuff(at, new Vector2(Random.Range(-0.3f, 0.3f), 1.6f), wreck ? 1.2f : 0.8f, new Color(0.18f, 0.17f, 0.16f, 0.6f));
                    _puffTimer = wreck ? 0.35f : 0.22f;
                }
            }

            foreach (Puff puff in _puffs)
            {
                if (!puff.Renderer.gameObject.activeSelf) continue;
                puff.Age += deltaTime;
                float t = puff.Age / puff.Life;
                if (t >= 1f)
                {
                    puff.Renderer.gameObject.SetActive(false);
                    continue;
                }

                Transform transform = puff.Renderer.transform;
                transform.localPosition += (Vector3)(puff.Velocity * deltaTime);
                transform.localScale = Vector3.one * Mathf.Lerp(puff.Size * 0.4f, puff.Size * 1.6f, t);
                Color color = puff.Color;
                color.a *= 1f - t;
                puff.Renderer.color = color;
            }
        }

        private void SpawnPuff(Vector3 worldPosition, Vector2 velocity, float size, Color color)
        {
            foreach (Puff puff in _puffs)
            {
                if (puff.Renderer.gameObject.activeSelf) continue;
                puff.Renderer.transform.position = new Vector3(worldPosition.x, worldPosition.y, PuffZ);
                puff.Velocity = velocity;
                puff.Age = 0f;
                puff.Life = 1.1f;
                puff.Size = size;
                puff.Color = color;
                puff.Renderer.color = Color.clear;
                puff.Renderer.gameObject.SetActive(true);
                return;
            }
        }

        /// <summary>Removes the smoke puffs, which live outside the tank's own hierarchy.</summary>
        /// <summary>Jump straight to the tank's next position instead of driving there (a Blink).</summary>
        public void SnapNextSync() => _snapNext = true;

        public void Dispose()
        {
            foreach (Puff puff in _puffs)
                if (puff.Renderer != null) Object.Destroy(puff.Renderer.gameObject);
        }

        /// <summary>Lays the guide out along the barrel's local x axis, so it rotates with the barrel for free.</summary>
        private void PlaceGuide(int power, float time)
        {
            float length = Mathf.Lerp(GuideMinLength, GuideMaxLength, Mathf.Clamp01(power / 100f));
            float start = _barrelLength + 0.45f;
            float spacing = length / GuideDots;
            // Dots drift outward so the guide reads as a direction. Each moves one gap per cycle; the first fades
            // in and the last fades out, so the loop restarting is invisible.
            float cycle = Mathf.Repeat(time * 1.5f, 1f);
            for (int i = 0; i < GuideDots; i++)
            {
                float alpha = Mathf.Lerp(1f, 0.6f, i / (GuideDots - 1f));
                if (i == 0) alpha *= cycle;
                if (i == GuideDots - 1) alpha *= 1f - cycle;
                _guideDots[i].transform.localPosition = new Vector3(start + (i + cycle) * spacing, 0f, 0f);
                _guideDots[i].color = new Color(_guideTint.r, _guideTint.g, _guideTint.b, alpha);
                _guideBacks[i].color = new Color(GuideOutline.r, GuideOutline.g, GuideOutline.b, GuideOutline.a * alpha);
            }

            _reticle.localPosition = new Vector3(start + length + 0.45f, 0f, 0f);
            // Keep the ring upright-looking regardless of barrel rotation (it is round anyway, but the dark
            // outline's pixels stay stable instead of shimmering as the barrel turns).
            _reticle.rotation = Quaternion.identity;
        }

        private static readonly Color Metal = new Color(0.27f, 0.28f, 0.30f);
        private static readonly Color Rubber = new Color(0.12f, 0.12f, 0.13f);
        private static readonly Color Steel = new Color(0.55f, 0.56f, 0.6f);
        private static readonly Color LampColor = new Color(1f, 0.93f, 0.75f);
        private static readonly Color TailColor = new Color(1f, 0.2f, 0.15f);

        /// <summary>
        /// Running gear and hull: long tracks with a toothed sprocket at each end and five road wheels, armour
        /// skirts over their tops, a low hull with sloped plates front and back, exhausts and lamps.
        /// </summary>
        private void BuildHull(Color color)
        {
            Color dark = Color.Lerp(color, Color.black, 0.35f);
            float half = TrackSpan / 2f;

            Part("Tracks", PrimitiveType.Cube, Rubber, new Vector3(0f, 0.3f, MidZ), new Vector3(TrackSpan, 0.6f, Depth));
            Part("TrackEndL", PrimitiveType.Cylinder, Rubber, new Vector3(-half, 0.3f, MidZ), new Vector3(0.6f, Depth / 2f, 0.6f), AlongZ);
            Part("TrackEndR", PrimitiveType.Cylinder, Rubber, new Vector3(half, 0.3f, MidZ), new Vector3(0.6f, Depth / 2f, 0.6f), AlongZ);

            // Sprockets (teeth that grip the track) at the ends and road wheels between; all roll as it drives.
            for (int end = -1; end <= 1; end += 2)
            {
                Transform sprocket = Wheel(end * half, 0.3f);
                Part("Sprocket", PrimitiveType.Cylinder, Metal, new Vector3(0f, 0f, FrontZ - 0.03f), new Vector3(0.46f, 0.04f, 0.46f), AlongZ, sprocket);
                Part("Hub", PrimitiveType.Cylinder, Steel, new Vector3(0f, 0f, FrontZ - 0.07f), new Vector3(0.16f, 0.02f, 0.16f), AlongZ, sprocket);
                for (int t = 0; t < 8; t++)
                {
                    float a = t * Mathf.PI / 4f;
                    Part("Tooth", PrimitiveType.Cube, Metal, new Vector3(Mathf.Cos(a) * 0.27f, Mathf.Sin(a) * 0.27f, FrontZ - 0.03f),
                        new Vector3(0.09f, 0.09f, 0.06f), Quaternion.Euler(0f, 0f, a * Mathf.Rad2Deg), sprocket);
                }
            }

            for (int i = 0; i < 5; i++)
            {
                Transform wheel = Wheel(-1.12f + i * 0.56f, 0.28f);
                Part("Rim", PrimitiveType.Cylinder, Metal, new Vector3(0f, 0f, FrontZ - 0.03f), new Vector3(0.48f, 0.04f, 0.48f), AlongZ, wheel);
                Part("Tyre", PrimitiveType.Cylinder, Rubber, new Vector3(0f, 0f, FrontZ - 0.02f), new Vector3(0.54f, 0.03f, 0.54f), AlongZ, wheel);
                // A spoke makes rotation visible (a plain disc looks the same at every angle).
                Part("Spoke", PrimitiveType.Cube, Steel, new Vector3(0f, 0f, FrontZ - 0.075f), new Vector3(0.36f, 0.07f, 0.02f), Quaternion.identity, wheel);
                Part("Hub", PrimitiveType.Cylinder, Steel, new Vector3(0f, 0f, FrontZ - 0.07f), new Vector3(0.15f, 0.02f, 0.15f), AlongZ, wheel);
            }

            // Armour skirt hanging over the top of the wheels, with a row of bolts: a heavier, meaner look. Its
            // front stays just behind the battlefield plane (z > 0) so blasts drawn on the plane show in front.
            Part("Skirt", PrimitiveType.Cube, dark, new Vector3(0f, 0.56f, FrontZ - 0.06f), new Vector3(TrackSpan + 0.2f, 0.22f, 0.06f));
            for (int i = 0; i < 7; i++)
                Part("Bolt", PrimitiveType.Cylinder, Steel, new Vector3(-1.5f + i * 0.5f, 0.56f, FrontZ - 0.08f), new Vector3(0.06f, 0.015f, 0.06f), AlongZ);

            // Hull: a low box with plates sloping up to a narrower deck at both ends (sloped armour deflects shots).
            Part("Hull", PrimitiveType.Cube, color, new Vector3(0f, 0.8f, MidZ), new Vector3(TrackSpan + 0.1f, 0.36f, Depth - 0.25f));
            for (int end = -1; end <= 1; end += 2)
            {
                Part("Glacis", PrimitiveType.Cube, color, new Vector3(end * 1.52f, 1.0f, MidZ), new Vector3(0.6f, 0.1f, Depth - 0.3f),
                    Quaternion.Euler(0f, 0f, -end * 24f));
                // Lamps on both ends; which one is the headlight depends on where the turret faces (see Lamps).
                Part("Lamp", PrimitiveType.Cube, new Color(0.95f, 0.92f, 0.8f), new Vector3(end * 1.72f, 0.86f, FrontZ + 0.02f), new Vector3(0.1f, 0.12f, 0.1f));
            }

            Part("Deck", PrimitiveType.Cube, Color.Lerp(color, Color.black, 0.15f), new Vector3(0f, 1.03f, MidZ), new Vector3(2.5f, 0.1f, Depth - 0.45f));
            Part("PanelLine", PrimitiveType.Cube, dark, new Vector3(0f, 0.8f, FrontZ + 0.11f), new Vector3(TrackSpan - 0.3f, 0.03f, 0.02f));

            // Twin exhausts at the rear deck corner.
            for (int i = 0; i < 2; i++)
                Part("Exhaust", PrimitiveType.Cylinder, Metal, new Vector3(-1.3f, 1.1f, MidZ - 0.35f + i * 0.7f), new Vector3(0.13f, 0.08f, 0.13f));

            for (int end = 0; end < 2; end++)
            {
                _lampGlow[end] = SpriteFactory.CreateRenderer("LampGlow", _body, ProceduralSprites.SoftDot, Color.clear, 22);
                _lampGlow[end].transform.localPosition = new Vector3((end == 0 ? -1f : 1f) * 1.78f, 0.86f - _turretHeight, -0.05f);
                // A pool of light on the ground ahead, flat on the battlefield plane.
                _lampPool[end] = SpriteFactory.CreateRenderer("LampPool", _body, ProceduralSprites.SoftDot, Color.clear, 11);
                _lampPool[end].transform.localPosition = new Vector3((end == 0 ? -1f : 1f) * 3.2f, 0.2f - _turretHeight, -0.02f);
                _lampPool[end].transform.localScale = new Vector3(4.5f, 1.3f, 1f);
            }
        }

        /// <summary>
        /// An angular turret on a pivot that swings round to face the side being aimed at. The gun's mantlet is
        /// centred on the simulation's turret point, so the barrel visibly turns about it.
        /// </summary>
        private void BuildTurret(Color color)
        {
            Color dark = Color.Lerp(color, Color.black, 0.35f);
            _turret = new GameObject("Turret").transform;
            _turret.SetParent(_body, false);
            _turret.localPosition = new Vector3(0f, 0f, MidZ);

            Part("Turret", PrimitiveType.Cube, color, new Vector3(-0.15f, 0.23f, 0f), new Vector3(1.5f, 0.46f, 1.5f), null, _turret);
            // Sloped cheek at the front and a bustle at the back give it a wedge shape rather than a box.
            Part("Cheek", PrimitiveType.Cube, color, new Vector3(0.62f, 0.2f, 0f), new Vector3(0.5f, 0.36f, 1.36f), Quaternion.Euler(0f, 0f, 32f), _turret);
            Part("Bustle", PrimitiveType.Cube, dark, new Vector3(-1.02f, 0.26f, 0f), new Vector3(0.36f, 0.34f, 1.3f), null, _turret);
            Part("Roof", PrimitiveType.Cube, Color.Lerp(color, Color.black, 0.15f), new Vector3(-0.2f, 0.48f, 0f), new Vector3(1.2f, 0.05f, 1.25f), null, _turret);
            Part("Mantlet", PrimitiveType.Cylinder, dark, Vector3.zero, new Vector3(0.6f, 0.5f, 0.6f), AlongZ, _turret);

            // Commander's cupola with its hatch, towards the back.
            Part("Cupola", PrimitiveType.Cylinder, dark, new Vector3(-0.5f, 0.56f, 0.25f), new Vector3(0.42f, 0.08f, 0.42f), null, _turret);
            Part("Hatch", PrimitiveType.Cylinder, Metal, new Vector3(-0.5f, 0.66f, 0.25f), new Vector3(0.34f, 0.025f, 0.34f), null, _turret);

            // Smoke launchers: little tubes on each cheek, angled forward.
            for (int side = -1; side <= 1; side += 2)
            {
                for (int i = 0; i < 3; i++)
                {
                    Part("Launcher", PrimitiveType.Cylinder, Metal, new Vector3(0.35f + i * 0.08f, 0.4f, side * 0.62f),
                        new Vector3(0.07f, 0.09f, 0.07f), Quaternion.Euler(0f, 0f, -55f), _turret);
                }
            }

            // A whip antenna that sways on a spring, with a pennant in the player's colour at the tip.
            _antenna = new GameObject("Antenna").transform;
            _antenna.SetParent(_turret, false);
            _antenna.localPosition = new Vector3(-0.95f, 0.45f, -0.5f);
            Part("Whip", PrimitiveType.Cylinder, Rubber, new Vector3(0f, 0.75f, 0f), new Vector3(0.035f, 0.75f, 0.035f), null, _antenna);
            Part("Pennant", PrimitiveType.Cube, Color.Lerp(color, Color.white, 0.2f), new Vector3(-0.15f, 1.38f, 0f), new Vector3(0.28f, 0.16f, 0.015f), null, _antenna);
        }

        /// <summary>A heavy gun: a sleeved barrel with a fume extractor bulge and a slotted muzzle brake.</summary>
        private void BuildGun(Color color, float barrelLength)
        {
            Color dark = Color.Lerp(color, Color.black, 0.5f);
            // The barrel and its parts sit on their own transform so they can slide back on recoil. The pivot stays
            // on the battlefield plane (the guide and flash hang off it); the gun itself runs through the turret.
            _barrel = new GameObject("Gun").transform;
            _barrel.SetParent(_barrelPivot, false);
            Quaternion alongX = Quaternion.Euler(0f, 0f, -90f); // a cylinder's length is its y axis
            Part("Barrel", PrimitiveType.Cylinder, dark, new Vector3(barrelLength / 2f, 0f, MidZ), new Vector3(0.22f, barrelLength / 2f, 0.22f), alongX, _barrel);
            Part("Sleeve", PrimitiveType.Cylinder, dark, new Vector3(0.75f, 0f, MidZ), new Vector3(0.3f, 0.4f, 0.3f), alongX, _barrel);
            Part("Extractor", PrimitiveType.Cylinder, dark, new Vector3(barrelLength * 0.62f, 0f, MidZ), new Vector3(0.34f, 0.16f, 0.34f), alongX, _barrel);
            Part("Brake", PrimitiveType.Cube, Metal, new Vector3(barrelLength - 0.15f, 0f, MidZ), new Vector3(0.3f, 0.32f, 0.32f), null, _barrel);
            for (int i = 0; i < 2; i++)
                Part("Baffle", PrimitiveType.Cube, Rubber, new Vector3(barrelLength - 0.22f + i * 0.14f, 0f, MidZ), new Vector3(0.04f, 0.34f, 0.34f), null, _barrel);
        }

        private Transform Wheel(float x, float y)
        {
            // The pivot turns about z as the tank rolls; the parts on it face the camera.
            Transform wheel = new GameObject("Wheel").transform;
            wheel.SetParent(_body, false);
            wheel.localPosition = new Vector3(x, y - _turretHeight, 0f);
            _wheels.Add(wheel);
            return wheel;
        }

        /// <summary>0 day .. 1 night: lamps glow, with a headlight on the side the turret faces and a tail light behind.</summary>
        public float Lamps { get; set; }

        private void UpdateDetails(TankState tank, float moved, float deltaTime)
        {
            // The turret swings round (a real 3D traverse) to face the side being aimed at.
            float facing = _shownAngle > 90f ? 180f : 0f;
            _turretYaw = Mathf.Lerp(_turretYaw, facing, 1f - Mathf.Exp(-TurretTurnRate * deltaTime));
            _turret.localRotation = Quaternion.Euler(0f, _turretYaw, 0f);

            // The antenna is a damped spring: starts, stops and shots set it whipping back and forth.
            _antennaSpeed -= moved * 120f; // driving leans it back; stopping lets it whip forward
            _antennaSpeed += (-AntennaStiffness * _antennaAngle - AntennaDamping * _antennaSpeed) * deltaTime;
            _antennaAngle = Mathf.Clamp(_antennaAngle + _antennaSpeed * deltaTime, -35f, 35f);
            _antenna.localRotation = Quaternion.Euler(0f, 0f, 8f + _antennaAngle);

            bool lit = tank.IsAlive && Lamps > 0.05f;
            int front = _turretYaw > 90f ? 0 : 1; // index 1 is the right-hand end
            for (int end = 0; end < 2; end++)
            {
                bool head = end == front;
                _lampGlow[end].gameObject.SetActive(lit);
                _lampPool[end].gameObject.SetActive(lit && head);
                if (!lit) continue;
                Color c = head ? LampColor : TailColor;
                _lampGlow[end].color = new Color(c.r, c.g, c.b, Lamps * (head ? 0.85f : 0.6f));
                float size = head ? 1.2f : 0.55f;
                _lampGlow[end].transform.localScale = new Vector3(size, size, 1f);
                _lampPool[end].color = new Color(LampColor.r, LampColor.g, LampColor.b, Lamps * 0.18f);
            }
        }

        private static readonly Quaternion AlongZ = Quaternion.Euler(90f, 0f, 0f); // a cylinder's length is its y axis

        /// <summary>
        /// A lit part. Positions are in tank space (y = 0 at the base) unless a parent is given; by default parts
        /// hang off the tilting body.
        /// </summary>
        private void Part(string name, PrimitiveType shape, Color color, Vector3 position, Vector3 size,
            Quaternion? rotation = null, Transform parent = null)
        {
            MeshRenderer renderer = MeshFactory.CreatePart(name, parent != null ? parent : _body, shape, color);
            Transform transform = renderer.transform;
            transform.localPosition = parent != null ? position : position - new Vector3(0f, _turretHeight, 0f);
            transform.localRotation = rotation ?? Quaternion.identity;
            transform.localScale = size;
            _tinted.Add((renderer, color));
        }
    }
}
