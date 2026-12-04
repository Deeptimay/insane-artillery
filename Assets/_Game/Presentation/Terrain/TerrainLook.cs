using Game.Core.Simulation;
using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>Player-facing name and colours for each terrain style. Core decides the shape; this decides the look.</summary>
    public static class TerrainLook
    {
        private static readonly TerrainPalette Grassland = new TerrainPalette(
            new Color(0.36f, 0.68f, 0.30f), new Color(0.55f, 0.38f, 0.22f), new Color(0.30f, 0.20f, 0.13f));

        public static string Name(TerrainStyle style)
        {
            switch (style)
            {
                case TerrainStyle.Random: return "Random";
                case TerrainStyle.Hills: return "Rolling Hills";
                case TerrainStyle.Highlands: return "Highlands";
                case TerrainStyle.Canyon: return "Canyon";
                case TerrainStyle.Mesas: return "Mesas";
                case TerrainStyle.Dunes: return "Dunes";
                case TerrainStyle.Ridge: return "Great Ridge";
                default: return "Flatlands";
            }
        }

        /// <summary>What drifts through the air on this terrain.</summary>
        public static AmbientKind Ambient(TerrainStyle style)
        {
            switch (style)
            {
                case TerrainStyle.Highlands: return AmbientKind.Snow;
                case TerrainStyle.Canyon:
                case TerrainStyle.Mesas:
                case TerrainStyle.Dunes: return AmbientKind.Dust;
                default: return AmbientKind.Leaves;
            }
        }

        /// <summary>What grows or lies on the very top of the ground.</summary>
        public static SurfaceDetail Surface(TerrainStyle style)
        {
            switch (style)
            {
                case TerrainStyle.Highlands: return SurfaceDetail.Snow;
                case TerrainStyle.Canyon: return SurfaceDetail.Scrub;
                case TerrainStyle.Mesas:
                case TerrainStyle.Dunes: return SurfaceDetail.Sand;
                default: return SurfaceDetail.Grass;
            }
        }

        public static TerrainPalette Palette(TerrainStyle style)
        {
            switch (style)
            {
                case TerrainStyle.Highlands: // snow caps over grey rock
                    return new TerrainPalette(new Color(0.88f, 0.90f, 0.94f), new Color(0.55f, 0.55f, 0.60f), new Color(0.28f, 0.28f, 0.33f));
                case TerrainStyle.Canyon: // scrub on top of layered sandstone
                    return new TerrainPalette(new Color(0.55f, 0.60f, 0.30f), new Color(0.72f, 0.48f, 0.34f), new Color(0.38f, 0.24f, 0.20f));
                case TerrainStyle.Mesas: // red desert rock
                    return new TerrainPalette(new Color(0.88f, 0.58f, 0.32f), new Color(0.78f, 0.40f, 0.24f), new Color(0.45f, 0.20f, 0.14f));
                case TerrainStyle.Dunes: // pale sand
                    return new TerrainPalette(new Color(0.97f, 0.88f, 0.62f), new Color(0.90f, 0.76f, 0.48f), new Color(0.70f, 0.54f, 0.32f));
                case TerrainStyle.Ridge: // grass over dark stone
                    return new TerrainPalette(new Color(0.30f, 0.60f, 0.28f), new Color(0.50f, 0.48f, 0.45f), new Color(0.26f, 0.25f, 0.24f));
                default:
                    return Grassland;
            }
        }
    }
}
