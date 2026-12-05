using System;
using Game.Core.Simulation;
using Game.Presentation.Audio;
using Game.Presentation.CameraControl;
using Game.Presentation.Terrain;
using Game.Presentation.VFX;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Presentation.App
{
    /// <summary>
    /// The time of day and the weather over a match, and everything that follows from them: the sky, the sun
    /// and moon and the light they cast, rain, snow, lightning and thunder, birds and bats, fireflies, and the
    /// background sound of it all.
    /// </summary>
    /// <remarks>
    /// <para>The clock moves with the battle: every turn is roughly an hour, eased in over a few seconds, plus
    /// a slow drift in between. A long fight goes from morning through sunset into night and on to the next
    /// dawn, so the sky also tells how long the battle has raged.</para>
    /// <para>The weather and starting time come from the match seed through a separate Core RNG (not the
    /// simulation's), so every online player sees the same sky without anything extra on the network and
    /// without affecting the simulation.</para>
    /// </remarks>
    public sealed class Atmosphere : IDisposable
    {
        private const float DriftPerSecond = 1f / 2400f;  // the clock creeps on between turns: an hour per 100 s
        private const float TurnsPerDayPerPlayer = 12f;   // a full day is about twelve rounds
        private const float EaseRate = 0.5f;              // how fast a turn's hour plays out (fraction per second)
        private const ulong SkySalt = 0x5ca1ab1e0ddba11UL;

        private readonly SkyView _sky;
        private readonly TerrainView _terrain;
        private readonly WeatherKind _weather;
        private readonly AmbientView _ambient;
        private readonly RainView _rain;
        private readonly Fireflies _fireflies;
        private readonly Birds _birds;
        private readonly Lightning _lightning;
        private readonly SfxPlayer _sfx;
        private readonly MusicPlayer _music;
        private readonly bool _cricketCountry;
        private readonly float _perTurn;
        private float _time;
        private float _pending;
        private int _turn = -1;

        public Atmosphere(Transform parent, SkyView sky, TerrainView terrain, WeatherKind weather, float startTime,
            TerrainStyle style, Vector2 worldSize, Func<float, float> groundAt, Color dirt, int players, SfxPlayer sfx,
            MusicPlayer music = null)
        {
            _music = music;
            _sky = sky;
            _terrain = terrain;
            _weather = weather;
            _time = startTime;
            _sfx = sfx;
            _perTurn = 1f / (TurnsPerDayPerPlayer * Mathf.Max(1, players));

            AmbientKind kind = TerrainLook.Ambient(style);
            bool wet = weather == WeatherKind.Rain || weather == WeatherKind.Storm;
            _cricketCountry = kind == AmbientKind.Leaves;
            if (weather == WeatherKind.Snow) _ambient = new AmbientView(parent, AmbientKind.Snow, dirt, kind == AmbientKind.Snow ? 2.2f : 1.6f);
            else if (!wet) _ambient = new AmbientView(parent, kind, dirt);
            if (wet) _rain = new RainView(parent, weather == WeatherKind.Storm, groundAt);
            if (weather == WeatherKind.Storm) _lightning = new Lightning(parent, sky, worldSize, sfx);
            if (kind == AmbientKind.Leaves && !wet) _fireflies = new Fireflies(parent, worldSize.x, groundAt);
            _birds = new Birds(parent, sky, worldSize, sfx);
            State = TimeOfDay.Evaluate(_time, weather);
            Apply(0f);
        }

        public SkyState State { get; private set; }

        /// <summary>Weather for a match: mostly snow in the highlands, mostly clear over deserts, mixed elsewhere.</summary>
        public static WeatherKind ChooseWeather(ulong seed, TerrainStyle style)
        {
            uint roll = new DeterministicRng(seed ^ SkySalt).NextUInt() % 100;
            switch (style)
            {
                case TerrainStyle.Highlands:
                    return roll < 55 ? WeatherKind.Snow : roll < 85 ? WeatherKind.Clear : WeatherKind.Storm;
                case TerrainStyle.Canyon:
                case TerrainStyle.Mesas:
                case TerrainStyle.Dunes:
                    return roll < 78 ? WeatherKind.Clear : roll < 92 ? WeatherKind.Storm : WeatherKind.Rain;
                default:
                    return roll < 50 ? WeatherKind.Clear : roll < 76 ? WeatherKind.Rain : roll < 90 ? WeatherKind.Storm : WeatherKind.Snow;
            }
        }

        /// <summary>
        /// Where the day starts. Mostly morning, so most battles get to see the light change through the
        /// afternoon into sunset; sometimes late afternoon or deep night, so the sun sets or rises early on.
        /// </summary>
        public static float ChooseStartTime(ulong seed)
        {
            var rng = new DeterministicRng((seed ^ SkySalt) + 1);
            float roll = rng.NextUInt() / (float)uint.MaxValue, spread = rng.NextUInt() / (float)uint.MaxValue;
            if (roll < 0.3f) return Mathf.Lerp(0.25f, 0.32f, spread);  // just after sunrise
            if (roll < 0.65f) return Mathf.Lerp(0.33f, 0.48f, spread); // morning
            if (roll < 0.85f) return Mathf.Lerp(0.6f, 0.69f, spread);  // late afternoon: sunset soon
            return Mathf.Lerp(0.84f, 0.96f, spread);                   // night: dawn comes during the battle
        }

        /// <summary>A new turn moves the clock on by about an hour, gently, over the next few seconds.</summary>
        public void OnTurn(int turnNumber)
        {
            if (_turn >= 0 && turnNumber > _turn) _pending += _perTurn * (turnNumber - _turn);
            _turn = turnNumber;
        }

        public void Startle(Vector2 at, float radius) => _birds.Startle(at, radius, State.Night);

        /// <param name="windFraction">Wind as a fraction of its maximum, -1..1.</param>
        /// <param name="wind">The wind in world units per second squared.</param>
        public void Update(Camera camera, float windFraction, float wind, float deltaTime)
        {
            float step = Mathf.Min(_pending, Mathf.Max(_pending * EaseRate, 0.002f) * deltaTime);
            _pending -= step;
            _time = Mathf.Repeat(_time + step + DriftPerSecond * deltaTime, 1f);
            State = TimeOfDay.Evaluate(_time, _weather);

            _lightning?.Update(deltaTime);
            float flash = _lightning?.Flash ?? 0f;
            Apply(flash);

            SkyState state = State;
            // The score darkens with the sky: its night version fades in through dusk.
            if (_music != null) _music.Night = state.Night;
            Color tint = Color.Lerp(state.SpriteTint, Color.white, flash * 0.6f);
            if (camera != null)
            {
                if (_ambient != null)
                {
                    _ambient.Tint = tint;
                    _ambient.Update(camera, windFraction, deltaTime);
                }

                _rain?.Update(camera, windFraction, tint, deltaTime);
            }

            _fireflies?.Update(Mathf.SmoothStep(0f, 1f, (state.Night - 0.3f) / 0.6f), deltaTime);
            float calm = _weather switch
            {
                WeatherKind.Clear => 1f,
                WeatherKind.Snow => 0.35f,
                WeatherKind.Rain => 0.15f,
                _ => 0f,
            };
            _birds.Update(state, calm, wind, deltaTime);

            // Birdsong swells with birds in sight and at dawn (the dawn chorus); crickets sing on green land at night.
            if (_sfx != null)
            {
                float day = 1f - state.Night;
                float chorus = 1f + 0.6f * Mathf.Clamp01(1f - Mathf.Abs(_time - 0.29f) / 0.06f);
                float birdsong = day * calm * Mathf.Clamp01(state.LightIntensity * 1.2f) * (0.55f + 0.45f * Mathf.Clamp01(_birds.Flying / 4f)) * chorus;
                float crickets = _cricketCountry ? state.Night * (_weather == WeatherKind.Clear ? 1f : 0.25f) : 0f;
                float rain = _weather == WeatherKind.Storm ? 1f : _weather == WeatherKind.Rain ? 0.7f : 0f;
                _sfx.SetAmbience(rain, Mathf.Clamp01(birdsong), crickets);
            }
        }

        public void Dispose() => _sfx?.SetAmbience(0f, 0f, 0f);

        /// <summary>
        /// Lights the scene for a sky: the sun (or moon) light, the sky and ground fill light, and the colour
        /// behind everything. Behind the menus this is called once, with no Atmosphere running.
        /// </summary>
        public static void ApplyLight(in SkyState state, WeatherKind weather, float flash, Camera camera)
        {
            Light sun = SceneLighting.Sun;
            if (sun != null)
            {
                sun.color = Color.Lerp(state.LightColor, new Color(0.8f, 0.85f, 1f), flash);
                sun.intensity = state.LightIntensity + flash * 1.1f;
                sun.transform.rotation = state.LightRotation;
                // Under cloud, and by moonlight, shadows go soft and faint.
                sun.shadowStrength = (weather == WeatherKind.Clear ? 0.65f : 0.35f) * Mathf.Lerp(1f, 0.6f, state.Night);
            }

            Color flashFill = new Color(0.45f, 0.5f, 0.65f) * flash;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = state.AmbientSky + flashFill;
            RenderSettings.ambientEquatorColor = state.AmbientEquator + flashFill;
            RenderSettings.ambientGroundColor = state.AmbientGround + flashFill * 0.5f;
            if (camera != null) camera.backgroundColor = state.Horizon;
        }

        private void Apply(float flash)
        {
            SkyState state = State;
            ApplyLight(state, _weather, flash, Camera.main);
            _sky.Apply(state, flash, Time.time);
            _terrain.SetTint(Color.Lerp(state.SpriteTint, Color.white, flash * 0.6f));
        }
    }
}
