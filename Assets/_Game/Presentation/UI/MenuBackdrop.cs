using System;
using Game.Core.Simulation;
using Game.Presentation.Common;
using Game.Presentation.Terrain;
using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>Sky and a random landscape behind the menus, so they don't sit on a blank screen.</summary>
    public sealed class MenuBackdrop : IDisposable
    {
        private readonly GameObject _root;
        private readonly TerrainView _terrain;

        public MenuBackdrop(ulong seed)
        {
            _root = new GameObject("MenuBackdrop");
            // A different landscape style behind the menu each time, as a preview of the variety in matches.
            var rng = new DeterministicRng(seed);
            TerrainStyle style = TerrainGenerator.PickRandomStyle(rng);
            TerrainMap map = TerrainGenerator.Generate(rng, MatchSimulation.MapColumns,
                MatchSimulation.ColumnWidth, MatchSimulation.MapHeight, style);
            WorldSize = new Vector2(FixConvert.ToFloat(map.Width), FixConvert.ToFloat(map.MaxHeight));
            SkyView.Create(_root.transform, WorldSize, TerrainLook.Palette(style));
            _terrain = new TerrainView(_root.transform, map, TerrainLook.Palette(style), TerrainLook.Surface(style));
        }

        public Vector2 WorldSize { get; }

        public void Dispose()
        {
            _terrain.Dispose();
            UnityEngine.Object.Destroy(_root);
        }
    }
}
