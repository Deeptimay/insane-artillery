using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.Tanks
{
    /// <summary>
    /// A tank built from shaded generated shapes: tracks and wheels, hull, dome, barrel, health bar and a marker.
    /// It copies the simulation's state; the only things it adds are smoothing (falling into a crater, the barrel
    /// swinging) and the aim guide, which starts at the exact point and direction the simulation fires from.
    /// </summary>
    public sealed class TankView
    {
        private const float HullWidth = 3f;
        private const float HealthBarWidth = 3f;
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

        private readonly Transform _root;
        private readonly Transform _barrelPivot;
        private readonly Transform _body;
        private readonly SpriteRenderer _shadow;
        private readonly Transform _barrel;
        private readonly SpriteRenderer _flash;
        private readonly List<Transform> _wheels = new List<Transform>();
        private readonly Puff[] _puffs = new Puff[PuffCount];
        private float _displayX;
        private bool _snapNext;
        private float _tilt;
        private float _recoil;
        private float _puffTimer;
        private float _turretHeight;
        private readonly float _idlePhase;
        private readonly List<(SpriteRenderer part, Color baseColor)> _tinted = new List<(SpriteRenderer, Color)>();
        private readonly Transform _healthFill;
        private readonly GameObject _healthBar;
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

            Color dark = Color.Lerp(color, Color.black, 0.45f);
            var wheel = new Color(0.22f, 0.22f, 0.24f);
            var hub = new Color(0.62f, 0.62f, 0.66f);

            // Shaded sprites are grey-scale, so a tint above 1 brings back the full player colour on lit areas.
            Color hullTint = color * 1.12f;
            hullTint.a = 1f;

            // Soft contact shadow on the ground: the strongest single cue that the tank sits on the terrain.
            // It's on the root (not the tilting body) so it always lies along the ground.
            _shadow = SpriteFactory.CreateRenderer("GroundShadow", _root, ProceduralSprites.SoftDot, new Color(0f, 0f, 0f, 0.45f), 10);
            _shadow.transform.localPosition = new Vector3(0f, 0.05f, 0f);
            _shadow.transform.localScale = new Vector3(4.4f, 0.9f, 1f);

            Box("Tracks", dark, 11, new Vector2(0f, 0.32f), new Vector2(3.4f, 0.64f));
            for (int i = 0; i < 4; i++)
            {
                float x = -1.2f + i * 0.8f;
                Transform wheelTransform = Ball("Wheel", wheel, 12, new Vector2(x, 0.3f), 0.5f);
                // A spoke makes rotation visible (a plain disc looks the same at every angle).
                SpriteRenderer spoke = SpriteFactory.CreateRenderer("Spoke", wheelTransform, SpriteFactory.Square, hub, 13);
                spoke.transform.localScale = new Vector3(0.75f, 0.16f, 1f);
                _tinted.Add((spoke, hub));
                Ball("Hub", hub, 13, new Vector2(x, 0.3f), 0.18f);
                _wheels.Add(wheelTransform);
            }

            Box("Hull", hullTint, 14, new Vector2(0f, 0.82f), new Vector2(HullWidth, 0.62f));
            // The dome is centred on the simulation's turret point, so the barrel visibly turns about its middle.
            float turretHeight = _turretHeight;
            Ball("Dome", hullTint, 13, new Vector2(0f, turretHeight), 1.55f);

            _barrelPivot = new GameObject("BarrelPivot").transform;
            _barrelPivot.SetParent(_root, false);
            _barrelPivot.localPosition = new Vector3(0f, turretHeight, 0f);
            float barrelLength = FixConvert.ToFloat(MatchSimulation.BarrelLength);
            _barrelLength = barrelLength;
            // The barrel and muzzle sit on their own transform so they can slide back on recoil.
            _barrel = new GameObject("Gun").transform;
            _barrel.SetParent(_barrelPivot, false);
            SpriteRenderer barrel = SpriteFactory.CreateRenderer("Barrel", _barrel, ProceduralSprites.ShadedBox, dark, 12);
            ProceduralSprites.MakeSliced(barrel, new Vector2(barrelLength, 0.36f));
            barrel.transform.localPosition = new Vector3(barrelLength / 2f, 0f, 0f);
            _tinted.Add((barrel, dark));
            SpriteRenderer muzzle = SpriteFactory.CreateRenderer("Muzzle", _barrel, ProceduralSprites.ShadedBox, dark, 12);
            ProceduralSprites.MakeSliced(muzzle, new Vector2(0.4f, 0.5f));
            muzzle.transform.localPosition = new Vector3(barrelLength - 0.2f, 0f, 0f);
            _tinted.Add((muzzle, dark));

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
            _healthBar.transform.localPosition = new Vector3(0f, 3.4f, 0f);
            SpriteRenderer back = SpriteFactory.CreateRenderer("Back", _healthBar.transform, SpriteFactory.Square, new Color(0f, 0f, 0f, 0.6f), 15);
            back.transform.localScale = new Vector3(HealthBarWidth + 0.2f, 0.45f, 1f);
            _healthFill = SpriteFactory.CreateRenderer("Fill", _healthBar.transform, SpriteFactory.Square, new Color(0.4f, 0.9f, 0.4f), 16).transform;
            _healthFill.localScale = new Vector3(HealthBarWidth, 0.3f, 1f);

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
            _shadow.transform.localRotation = Quaternion.Euler(0f, 0f, _tilt);
            // Airborne (falling into a crater): the shadow stays on the ground below, smaller and fainter.
            float lift = Mathf.Max(0f, _displayY - groundAt(_displayX));
            _shadow.transform.localPosition = new Vector3(0f, 0.05f - lift, 0f);
            float fade = Mathf.Clamp01(1f - lift / 6f);
            _shadow.color = new Color(0f, 0f, 0f, 0.45f * fade);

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

            float health = tank.MaxHealth > 0 ? tank.Health / (float)tank.MaxHealth : 0f;
            _healthFill.localScale = new Vector3(HealthBarWidth * health, 0.3f, 1f);
            _healthFill.localPosition = new Vector3(-HealthBarWidth * (1f - health) / 2f, 0f, 0f);
            _healthBar.SetActive(tank.IsAlive);

            bool showAim = isActive && tank.IsAlive && !tank.IsDummy;
            _marker.gameObject.SetActive(showAim);
            _marker.localPosition = new Vector3(0f, MarkerHeight + Mathf.Abs(Mathf.Sin(time * 4f)) * 0.35f, 0f);

            _guide.gameObject.SetActive(showAim);
            if (showAim) PlaceGuide(aimPower, time);

            // Wrecks go dark; full alpha is kept so the scorched hull still hides what's behind it.
            Color tint = tank.IsAlive ? Color.white : new Color(0.3f, 0.3f, 0.3f, 1f);
            foreach ((SpriteRenderer part, Color baseColor) in _tinted) part.color = baseColor * tint;

            _barrelPivot.gameObject.SetActive(tank.IsAlive);
        }

        /// <summary>Call when this tank fires: barrel recoil, muzzle flash and a puff of smoke.</summary>
        public void Fire()
        {
            _recoil = 1f;
            Vector3 muzzle = _barrelPivot.TransformPoint(new Vector3(_barrelLength + 0.3f, 0f, 0f));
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
                    Vector3 at = _body.TransformPoint(new Vector3(back, -0.25f, 0f));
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
                puff.Renderer.transform.position = worldPosition;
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

        // Body parts are placed in tank space (y = 0 at the base) and parented to the tilting body.
        private void Box(string name, Color color, int order, Vector2 position, Vector2 size)
        {
            SpriteRenderer renderer = SpriteFactory.CreateRenderer(name, _body, ProceduralSprites.ShadedBox, color, order);
            ProceduralSprites.MakeSliced(renderer, size);
            renderer.transform.localPosition = position - new Vector2(0f, _turretHeight);
            _tinted.Add((renderer, color));
        }

        private Transform Ball(string name, Color color, int order, Vector2 position, float diameter)
        {
            SpriteRenderer renderer = SpriteFactory.CreateRenderer(name, _body, ProceduralSprites.ShadedBall, color, order);
            renderer.transform.localPosition = position - new Vector2(0f, _turretHeight);
            renderer.transform.localScale = new Vector3(diameter, diameter, 1f);
            _tinted.Add((renderer, color));
            return renderer.transform;
        }
    }
}
