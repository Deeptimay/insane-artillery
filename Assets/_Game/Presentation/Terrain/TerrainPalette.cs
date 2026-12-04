using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>Colours for drawing one terrain style: a thin surface layer over earth that darkens with depth.</summary>
    public sealed class TerrainPalette
    {
        public TerrainPalette(Color surface, Color earthTop, Color earthBottom)
        {
            Surface = surface;
            EarthTop = earthTop;
            EarthBottom = earthBottom;
        }

        public Color Surface { get; }
        public Color EarthTop { get; }
        public Color EarthBottom { get; }
    }
}
