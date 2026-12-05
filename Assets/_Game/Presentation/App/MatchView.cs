using System;
using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Core.Weapons;
using Game.Presentation.Common;
using Game.Presentation.Tanks;
using Game.Presentation.Terrain;
using Game.Presentation.VFX;
using UnityEngine;

namespace Game.Presentation.App
{
    /// <summary>All world-space visuals of one match, created together and destroyed together.</summary>
    public sealed class MatchView : IDisposable
    {
        private readonly GameObject _root;
        private readonly TerrainView _terrain;
        private readonly TankView[] _tanks;
        private readonly ProjectileView _projectiles;
        private readonly SkyView _sky;
        private readonly CrateView _crates;
        private readonly Atmosphere _atmosphere;
        private readonly Camera _camera;
        private readonly Color[] _tankColors;
        private readonly Func<int, Color> _colorOf;
        private readonly List<SpriteRenderer> _echoMarkers = new List<SpriteRenderer>();
        private readonly Dictionary<int, float> _trailTimers = new Dictionary<int, float>();
        private readonly List<int> _expiredTrails = new List<int>();
        private float _maxWind;
        private readonly SpriteRenderer[] _lastImpact;
        private readonly List<SpriteRenderer>[] _ghostDots;
        private const int MaxGhostDots = 160;
        private readonly Func<float, float> _groundAt;
        private TerrainMap _map;

        /// <param name="tankColors">One colour per tank (players' colours, grey for dummies).</param>
        /// <param name="sfx">For weather and wildlife sounds; null for a silent view (the menu's demo battle).</param>
        public MatchView(MatchSimulation sim, RectTransform uiParent, Camera camera, Color[] tankColors, Audio.SfxPlayer sfx = null,
            Audio.MusicPlayer music = null)
        {
            _root = new GameObject("Match");
            _tankColors = tankColors;
            _camera = camera;
            _colorOf = SeatColor;
            WorldSize = new Vector2(FixConvert.ToFloat(sim.Terrain.Width), FixConvert.ToFloat(sim.Terrain.MaxHeight));
            WeatherKind weather = Atmosphere.ChooseWeather(sim.Settings.Seed, sim.TerrainStyle);
            _sky = SkyView.Create(_root.transform, WorldSize, TerrainLook.Palette(sim.TerrainStyle), TerrainLook.Surface(sim.TerrainStyle), weather);
            _terrain = new TerrainView(_root.transform, sim.Terrain, TerrainLook.Palette(sim.TerrainStyle),
                TerrainLook.Surface(sim.TerrainStyle));

            // "Your last shot landed here" markers, one per tank, in its colour.
            _lastImpact = new SpriteRenderer[sim.Tanks.Count];
            for (int i = 0; i < _lastImpact.Length; i++)
            {
                _lastImpact[i] = SpriteFactory.CreateRenderer("LastImpact", _root.transform, ProceduralSprites.Ring,
                    Color.Lerp(tankColors[i], Color.white, 0.35f), 36);
                _lastImpact[i].transform.localScale = new Vector3(1.6f, 1.6f, 1f);
                _lastImpact[i].gameObject.SetActive(false);
            }

            _ghostDots = new List<SpriteRenderer>[sim.Tanks.Count];
            for (int i = 0; i < _ghostDots.Length; i++) _ghostDots[i] = new List<SpriteRenderer>();

            _tanks = new TankView[sim.Tanks.Count];
            for (int i = 0; i < _tanks.Length; i++) _tanks[i] = new TankView(_root.transform, i, tankColors[i]);

            _map = sim.Terrain;
            _groundAt = GroundAt;
            _projectiles = new ProjectileView(_root.transform, _colorOf, camera, UI.MatchHud.CoveredTop);
            _crates = new CrateView(_root.transform);
            Effects = new EffectsView(_root.transform, uiParent, camera);
            TerrainPalette palette = TerrainLook.Palette(sim.TerrainStyle);
            Effects.DirtColor = Color.Lerp(palette.EarthTop, palette.Surface, 0.25f);
            Effects.GroundAt = _groundAt;
            _atmosphere = new Atmosphere(_root.transform, _sky, _terrain, weather, Atmosphere.ChooseStartTime(sim.Settings.Seed),
                sim.TerrainStyle, WorldSize, _groundAt, Effects.DirtColor, sim.Tanks.Count, sfx, music);
            _maxWind = MatchSimulation.MaxWind;
        }

        public Vector2 WorldSize { get; }
        public EffectsView Effects { get; }

        /// <param name="marked">Tanks that get the bobbing marker (whose turn it is, or every player in practice).</param>
        public void Sync(MatchSimulation sim, IReadOnlyList<AimState> aims, IReadOnlyList<bool> marked, float deltaTime)
        {
            _terrain.SyncPaint(sim, _colorOf);
            _terrain.Sync(sim.Terrain);
            for (int i = 0; i < _tanks.Length; i++)
            {
                _tanks[i].Lamps = _atmosphere.State.Night;
                _tanks[i].Sync(sim.Tanks[i], aims[i].AngleDegrees, aims[i].PowerPercent, marked[i], deltaTime, Time.unscaledTime, _groundAt);
            }

            _projectiles.Sync(sim.Projectiles, deltaTime);
            ShowEchoes(sim);
            _crates.Sync(sim.Crates, deltaTime);
            EmitTrails(sim, deltaTime);
            Effects.Wind = FixConvert.ToFloat(sim.Wind);
            _atmosphere.OnTurn(sim.TurnNumber);
            Effects.Update(deltaTime);
        }

        /// <summary>After the camera has moved this frame: drifting clouds, wind streaks and ambient particles.</summary>
        public void UpdateBackdrop(float wind, float deltaTime)
        {
            _sky.Update(wind, deltaTime);
            Effects.UpdateWindStreaks(_maxWind, deltaTime);
            _atmosphere.Update(_camera, _maxWind > 0f ? wind / _maxWind : 0f, wind, deltaTime);
        }

        /// <summary>Shows (or hides) where a tank's previous shot landed. It pulses gently so it catches the eye.</summary>
        public void ShowLastImpact(int seat, Vector2? at)
        {
            SpriteRenderer marker = _lastImpact[seat];
            marker.gameObject.SetActive(at.HasValue);
            if (!at.HasValue) return;
            marker.transform.localPosition = at.Value;
            float pulse = 1.5f + Mathf.Sin(Time.unscaledTime * 4f) * 0.15f;
            marker.transform.localScale = new Vector3(pulse, pulse, 1f);
        }

        /// <summary>
        /// The ghost of a tank's previous shot: its flight path as faint dots, so the next shot can be adjusted
        /// against it. Pass null (or show = false) to hide.
        /// </summary>
        public void ShowGhost(int seat, IReadOnlyList<Vector2> path, bool show, Color color)
        {
            List<SpriteRenderer> dots = _ghostDots[seat];
            int count = show && path != null ? Mathf.Min(path.Count, MaxGhostDots) : 0;
            while (dots.Count < count)
            {
                SpriteRenderer dot = SpriteFactory.CreateRenderer("GhostDot", _root.transform, ProceduralSprites.SoftDot, Color.clear, 17);
                dot.transform.localScale = new Vector3(0.45f, 0.45f, 1f);
                dots.Add(dot);
            }

            Color faint = new Color(color.r, color.g, color.b, 0.45f);
            for (int i = 0; i < dots.Count; i++)
            {
                bool visible = i < count;
                dots[i].gameObject.SetActive(visible);
                if (!visible) continue;
                dots[i].transform.localPosition = path[i];
                dots[i].color = faint;
            }
        }

        /// <summary>Blackened ground around a blast.</summary>
        public void Scorch(Vector2 at, float radius) => _terrain.Scorch(at, radius);

        /// <summary>A smoke puff behind every shell about 25 times a second, so their paths hang in the air.</summary>
        private void EmitTrails(MatchSimulation sim, float deltaTime)
        {
            _expiredTrails.Clear();
            foreach (int id in _trailTimers.Keys) _expiredTrails.Add(id);

            foreach (ProjectileState shell in sim.Projectiles)
            {
                _expiredTrails.Remove(shell.Id);
                _trailTimers.TryGetValue(shell.Id, out float timer);
                timer -= deltaTime;
                if (timer <= 0f)
                {
                    Vector2 at = FixConvert.ToVector2(shell.Position);
                    if (shell.IsBurrowing)
                    {
                        // Underground: earth spurting up along the tunnel shows where the drill is.
                        Effects.Geyser(new Vector2(at.x, GroundAt(at.x)), 0.25f);
                        timer = 0.05f;
                    }
                    else
                    {
                        WeaponStyle style = WeaponLook.For(shell.WeaponId);
                        Color trail = style.OwnerColoured ? WithAlpha(SeatColor(shell.OwnerIndex), style.Trail.a) : style.Trail;
                        Effects.ShellTrail(at, FixConvert.ToVector2(shell.Velocity), trail, style.TrailKind);
                        timer = style.TrailKind == TrailKind.Rings ? 0.09f : 0.04f;
                    }
                }

                _trailTimers[shell.Id] = timer;
            }

            foreach (int id in _expiredTrails) _trailTimers.Remove(id);
        }

        /// <summary>
        /// The visual side of every weapon event: blasts in each weapon's colours plus the specials (drill
        /// fountains, echo ripples, paint splashes, blink warps). Shared by matches and the menu's demo battle.
        /// </summary>
        public void WeaponEffect(SimEvent e)
        {
            Vector2 at = FixConvert.ToVector2(e.Position);
            float radius = FixConvert.ToFloat(e.Radius);
            switch (e.Kind)
            {
                case SimEventKind.Exploded:
                {
                    WeaponStyle style = WeaponLook.For(e.Amount);
                    Color hot = style.OwnerColoured ? Color.Lerp(SeatColor(e.PlayerIndex), Color.white, 0.5f) : style.Hot;
                    Color cool = style.OwnerColoured ? SeatColor(e.PlayerIndex) : style.Cool;
                    Effects.Explosion(at, radius, hot, cool);
                    _atmosphere.Startle(at, radius);
                    if (e.Amount == WeaponCatalog.DrillId) Effects.Geyser(at, 2.2f);
                    if (e.Amount == WeaponCatalog.EchoId) Effects.EchoRipple(at, style.Glow);
                    break;
                }
                case SimEventKind.TankFell:
                    // The thud of a heavy landing: dust out to both sides.
                    Effects.Puff(at + Vector2.down);
                    Effects.Geyser(at + Vector2.down, 0.5f);
                    break;
                case SimEventKind.Burrowed:
                    Effects.Geyser(at, 1f);
                    break;
                case SimEventKind.EchoArmed:
                    Effects.EchoRipple(at, WeaponLook.For(WeaponCatalog.EchoId).Glow);
                    break;
                case SimEventKind.Painted:
                    Effects.Splash(at, radius, SeatColor(e.PlayerIndex));
                    break;
                case SimEventKind.Teleported:
                {
                    var from = new Vector2(radius, GroundAt(radius) + 1f);
                    Effects.Warp(from, at, WeaponLook.For(WeaponCatalog.BlinkId).Glow);
                    if (e.PlayerIndex >= 0 && e.PlayerIndex < _tanks.Length) _tanks[e.PlayerIndex].SnapNextSync();
                    break;
                }
            }
        }

        /// <summary>A throbbing ring in the owner's colour wherever an Echo will go off again.</summary>
        private void ShowEchoes(MatchSimulation sim)
        {
            Color echo = WeaponLook.For(WeaponCatalog.EchoId).Glow;
            while (_echoMarkers.Count < sim.Echoes.Count)
                _echoMarkers.Add(SpriteFactory.CreateRenderer("EchoMarker", _root.transform, ProceduralSprites.Ring, Color.white, 36));

            float time = Time.unscaledTime;
            for (int i = 0; i < _echoMarkers.Count; i++)
            {
                bool show = i < sim.Echoes.Count;
                _echoMarkers[i].gameObject.SetActive(show);
                if (!show) continue;

                EchoState state = sim.Echoes[i];
                float beat = Mathf.Repeat(time * 1.2f + i * 0.3f, 1f);
                float size = Mathf.Lerp(1.5f, 5f, beat);
                Transform marker = _echoMarkers[i].transform;
                marker.localPosition = FixConvert.ToVector2(state.Position);
                marker.localScale = new Vector3(size, size, 1f);
                Color tint = Color.Lerp(echo, SeatColor(state.OwnerIndex), 0.35f);
                _echoMarkers[i].color = WithAlpha(tint, (1f - beat) * 0.9f);
            }
        }

        private Color SeatColor(int seat) => seat >= 0 && seat < _tankColors.Length ? _tankColors[seat] : Color.white;

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        /// <summary>Recoil, muzzle flash and smoke on the tank that just fired.</summary>
        public void TankFired(int seat)
        {
            if (seat < 0 || seat >= _tanks.Length) return;
            _tanks[seat].Fire();
            Effects.MuzzleFlash(_tanks[seat].Muzzle);
        }

        /// <summary>Ground height at a world x, interpolated between columns so driving looks smooth.</summary>
        private float GroundAt(float x)
        {
            float columnWidth = FixConvert.ToFloat(_map.ColumnWidth);
            float u = x / columnWidth - 0.5f;
            int left = Mathf.Clamp(Mathf.FloorToInt(u), 0, _map.ColumnCount - 1);
            int right = Mathf.Min(left + 1, _map.ColumnCount - 1);
            float t = Mathf.Clamp01(u - left);
            return Mathf.Lerp(FixConvert.ToFloat(_map.GetColumnHeight(left)), FixConvert.ToFloat(_map.GetColumnHeight(right)), t);
        }

        public void Dispose()
        {
            foreach (TankView tank in _tanks) tank.Dispose();
            _atmosphere.Dispose();
            Effects.Clear();
            _crates.Clear();
            _terrain.Dispose();
            UnityEngine.Object.Destroy(_root);
        }
    }
}
