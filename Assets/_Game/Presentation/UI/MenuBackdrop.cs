using System;
using Game.Core.Simulation;
using Game.Presentation.Common;
using Game.Presentation.Terrain;
using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Sky and a random landscape behind the menus: a still moment of the day, but alive, with clouds drifting,
    /// stars twinkling, birds passing (bats and fireflies at night), so any menu is a pleasant place to rest.
    /// </summary>
    public sealed class MenuBackdrop : IDisposable
    {
        private readonly GameObject _root;
        private readonly TerrainView _terrain;
        private readonly SkyView _sky;
        private readonly SkyState _state;
        private readonly VFX.Birds _birds;
        private readonly VFX.Fireflies _fireflies;

        /// <param name="music">Told whether it's night here, so the score matches the sky; may be null.</param>
        /// <param name="sfx">For the birds' calls; may be null for silence.</param>
        public MenuBackdrop(ulong seed, Audio.MusicPlayer music = null, Audio.SfxPlayer sfx = null)
        {
            _root = new GameObject("MenuBackdrop");
            // A different landscape style behind the menu each time, as a preview of the variety in matches.
            var rng = new DeterministicRng(seed);
            TerrainStyle style = TerrainGenerator.PickRandomStyle(rng);
            TerrainMap map = TerrainGenerator.Generate(rng, MatchSimulation.MapColumns,
                MatchSimulation.ColumnWidth, MatchSimulation.MapHeight, style);
            WorldSize = new Vector2(FixConvert.ToFloat(map.Width), FixConvert.ToFloat(map.MaxHeight));
            // A still moment of a day behind the menus: no clock runs here, so it's lit once, as it's built.
            WeatherKind weather = App.Atmosphere.ChooseWeather(seed, style);
            if (weather == WeatherKind.Storm || weather == WeatherKind.Rain) weather = WeatherKind.Clear; // no rain to fall here
            _sky = SkyView.Create(_root.transform, WorldSize, TerrainLook.Palette(style), TerrainLook.Surface(style), weather);
            _terrain = new TerrainView(_root.transform, map, TerrainLook.Palette(style), TerrainLook.Surface(style));
            SkyState state = TimeOfDay.Evaluate(App.Atmosphere.ChooseStartTime(seed), weather);
            App.Atmosphere.ApplyLight(state, weather, 0f, Camera.main);
            _sky.Apply(state, 0f, Time.time);
            _state = state;
            _birds = new VFX.Birds(_root.transform, _sky, WorldSize, sfx);
            if (TerrainLook.Ambient(style) == AmbientKind.Leaves)
            {
                float columnWidth = FixConvert.ToFloat(map.ColumnWidth);
                _fireflies = new VFX.Fireflies(_root.transform, WorldSize.x, x =>
                    FixConvert.ToFloat(map.GetColumnHeight(Mathf.Clamp((int)(x / columnWidth), 0, map.ColumnCount - 1))));
            }
            _terrain.SetTint(state.SpriteTint);
            _sky.Update(0f, 0f);
            if (music != null) music.Night = state.Night;
        }

        public Vector2 WorldSize { get; }

        /// <summary>Keeps the scene gently alive: call every frame from the screen that owns it.</summary>
        public void Update(float deltaTime)
        {
            _sky.Update(0f, deltaTime);
            _sky.Apply(_state, 0f, Time.time); // twinkling stars
            _birds.Update(_state, 1f, 0f, deltaTime);
            _fireflies?.Update(Mathf.SmoothStep(0f, 1f, (_state.Night - 0.3f) / 0.6f), deltaTime);
        }

        public void Dispose()
        {
            _terrain.Dispose();
            UnityEngine.Object.Destroy(_root);
        }
    }
}
