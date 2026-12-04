using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// Backdrop behind the terrain: sky gradient, two layers of distant hills tinted towards the sky (so they
    /// read as far away), and clouds. Larger than the map so window shapes never show its edges.
    /// </summary>
    /// <remarks>
    /// Parallax: when the camera moves, far layers move along with it by a fraction, so they appear to shift
    /// less than the terrain does. That difference is what the eye reads as depth. Clouds also drift with the
    /// wind, which shows its direction and strength without reading a number.
    /// </remarks>
    public sealed class SkyView
    {
        private const int CloudCount = 9;

        private readonly Vector2 _worldSize;
        private readonly Transform _sky;
        private readonly Transform _farHills;
        private readonly Transform _nearHills;
        private readonly Transform _clouds;
        private readonly Transform _sun;
        private readonly Transform[] _cloudItems = new Transform[CloudCount];
        private readonly float[] _cloudSpeed = new float[CloudCount];

        private SkyView(Transform parent, Vector2 worldSize, TerrainPalette palette)
        {
            _worldSize = worldSize;
            Root = new GameObject("Backdrop");
            Root.transform.SetParent(parent, false);

            _sky = Layer("SkyLayer");
            SpriteRenderer sky = SpriteFactory.CreateRenderer("Sky", _sky, ProceduralSprites.Sky, Color.white, -100);
            sky.transform.localPosition = new Vector3(-worldSize.x, -worldSize.y * 0.1f, 0f);
            sky.transform.localScale = new Vector3(worldSize.x * 3f, worldSize.y * 1.45f, 1f);

            // A low sun with a wide warm glow: the light source the panels, shading and shadows all agree on.
            _sun = Layer("Sun");
            var glowColor = new Color(1f, 0.93f, 0.75f);
            AddGlow(_sun, new Vector2(worldSize.x * 0.78f, worldSize.y * 0.86f), worldSize.y * 0.9f, WithAlpha(glowColor, 0.28f), -99);
            AddGlow(_sun, new Vector2(worldSize.x * 0.78f, worldSize.y * 0.86f), worldSize.y * 0.32f, WithAlpha(glowColor, 0.55f), -99);
            AddGlow(_sun, new Vector2(worldSize.x * 0.78f, worldSize.y * 0.86f), worldSize.y * 0.07f, new Color(1f, 0.98f, 0.9f, 1f), -98);

            // Aerial perspective: distant things are paler and bluer because there's more air in between.
            // Hills are tinted towards the horizon colour, and a band of haze sits in front of each layer.
            Color horizon = new Color(0.90f, 0.92f, 0.90f);
            _farHills = Layer("FarHills");
            AddHills(_farHills, worldSize, Color.Lerp(palette.EarthTop, horizon, 0.78f), -96, 0.55f, 0.37f, 0f);
            AddHaze(_farHills, worldSize, WithAlpha(horizon, 0.55f), worldSize.y * 0.32f, -95);
            _nearHills = Layer("NearHills");
            AddHills(_nearHills, worldSize, Color.Lerp(palette.Surface, horizon, 0.6f), -94, 0.38f, 0.6f, 0.41f);
            AddHaze(_nearHills, worldSize, WithAlpha(horizon, 0.3f), worldSize.y * 0.22f, -93);

            // Clouds are placed from a fixed seed: Presentation randomness, never touches the simulation.
            _clouds = Layer("Clouds");
            var random = new System.Random(worldSize.GetHashCode());
            for (int i = 0; i < CloudCount; i++)
            {
                SpriteRenderer cloud = SpriteFactory.CreateRenderer("Cloud", _clouds, ProceduralSprites.Cloud,
                    new Color(1f, 1f, 1f, 0.65f + (float)random.NextDouble() * 0.3f), -90);
                float x = (i + (float)random.NextDouble() * 0.8f) / CloudCount * worldSize.x * 1.4f - worldSize.x * 0.2f;
                float y = worldSize.y * (0.68f + (float)random.NextDouble() * 0.4f);
                float scale = 6f + (float)random.NextDouble() * 8f;
                cloud.transform.localPosition = new Vector3(x, y, 0f);
                cloud.transform.localScale = new Vector3(scale * (random.Next(2) == 0 ? 1f : -1f), scale, 1f);
                _cloudItems[i] = cloud.transform;
                _cloudSpeed[i] = 0.6f + (float)random.NextDouble() * 0.8f; // nearer-looking clouds move faster
            }
        }

        public GameObject Root { get; }

        public static SkyView Create(Transform parent, Vector2 worldSize, TerrainPalette palette) =>
            new SkyView(parent, worldSize, palette);

        /// <param name="cameraCentre">The camera's smoothed centre (no shake, or the sky would shake too).</param>
        /// <param name="wind">The simulation's wind, world units per second squared; positive blows right.</param>
        public void Update(Vector2 cameraCentre, float wind, float deltaTime)
        {
            Vector2 offset = cameraCentre - _worldSize / 2f;
            // Factor 1 = fixed to the screen (infinitely far); 0 = moves exactly like the terrain.
            Follow(_sky, offset, 1f, 1f);
            Follow(_sun, offset, 0.95f, 0.9f);
            Follow(_clouds, offset, 0.8f, 0.6f);
            Follow(_farHills, offset, 0.7f, 0.12f);
            Follow(_nearHills, offset, 0.5f, 0.08f);

            // A gentle breeze even without wind, so the sky never looks frozen.
            float drift = (Mathf.Abs(wind) < 0.05f ? 0.4f : wind * 0.9f) * deltaTime;
            float left = -_worldSize.x * 0.3f, right = _worldSize.x * 1.3f;
            for (int i = 0; i < CloudCount; i++)
            {
                Vector3 position = _cloudItems[i].localPosition;
                position.x += drift * _cloudSpeed[i];
                if (position.x > right) position.x = left;
                else if (position.x < left) position.x = right;
                _cloudItems[i].localPosition = position;
            }
        }

        private Transform Layer(string name)
        {
            Transform layer = new GameObject(name).transform;
            layer.SetParent(Root.transform, false);
            return layer;
        }

        private static void AddGlow(Transform parent, Vector2 centre, float diameter, Color color, int order)
        {
            SpriteRenderer glow = SpriteFactory.CreateRenderer("Glow", parent, ProceduralSprites.SoftDot, color, order);
            glow.transform.localPosition = centre;
            glow.transform.localScale = new Vector3(diameter, diameter, 1f);
        }

        /// <summary>A band of haze from the ground up, fading out with height, three map-widths wide.</summary>
        private static void AddHaze(Transform parent, Vector2 worldSize, Color color, float height, int order)
        {
            SpriteRenderer haze = SpriteFactory.CreateRenderer("Haze", parent, ProceduralSprites.Haze, color, order);
            haze.transform.localPosition = new Vector3(-worldSize.x, -worldSize.y * 0.05f, 0f);
            haze.transform.localScale = new Vector3(worldSize.x * 3f, height, 1f);
        }

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);

        private static void Follow(Transform layer, Vector2 offset, float factorX, float factorY) =>
            layer.localPosition = new Vector3(offset.x * factorX, offset.y * factorY, 0f);

        /// <param name="height">Fraction of the world height the layer's tallest peak reaches.</param>
        /// <param name="widthFactor">How many world widths one repeat of the silhouette spans.</param>
        /// <param name="offset">Horizontal shift (in repeats) so the two layers don't line up.</param>
        private static void AddHills(Transform parent, Vector2 worldSize, Color color, int order, float height, float widthFactor, float offset)
        {
            float tileWidth = worldSize.x * widthFactor;
            float start = -worldSize.x - offset * tileWidth;
            for (float x = start; x < worldSize.x * 2f; x += tileWidth)
            {
                SpriteRenderer hills = SpriteFactory.CreateRenderer("Hills", parent, ProceduralSprites.FarHills, color, order);
                hills.transform.localPosition = new Vector3(x, 0f, 0f);
                hills.transform.localScale = new Vector3(tileWidth, worldSize.y * height / 0.25f, 1f); // the sprite is 0.25 tall
            }
        }
    }
}
