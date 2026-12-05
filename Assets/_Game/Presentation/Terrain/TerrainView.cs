using System;
using System.Collections.Generic;
using Game.Core.Simulation;
using Game.Presentation.Common;
using Unity.Collections;
using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// Draws the TerrainMap into a row of texture tiles and redraws only the columns that changed (after a blast),
    /// re-uploading only the tiles they touch. Purely visual: the surface is smoothed between columns, the earth
    /// gets strata, speckle and pebbles, and the top gets grass, scrub, snow or sand ripples. Collision still uses
    /// Core's exact column heights.
    /// </summary>
    /// <remarks>
    /// The tiles are the cut-away front face of the ground, flat on the battlefield plane (z = 0). The lit 3D top
    /// surface running back from it is <see cref="TerrainTopView"/>, kept in step column by column.
    /// </remarks>
    public sealed class TerrainView : IDisposable
    {
        /// <summary>
        /// Texture pixels per terrain column: 8 at 0.25-unit columns = 32 pixels per unit. Close-ups show about 30
        /// units of height, so a 1080p screen gets roughly one texture pixel per screen pixel (Full HD sharp).
        /// </summary>
        private const int PixelsPerColumn = 8;

        /// <summary>
        /// Tile width. One big texture would mean re-uploading tens of megabytes after every blast; a blast only
        /// touches one or two tiles.
        /// </summary>
        private const int TilePixels = 512;

        /// <summary>The detail sizes below were tuned at 2 pixels per column; this keeps them the same in world units.</summary>
        private const float Detail = PixelsPerColumn / 2f;

        private const float SurfacePixels = 5f * Detail;
        private const float SurfaceJitterPixels = 3f * Detail;
        private const float ShadowPixels = 6f * Detail;
        private const float BedrockDepth = 60f;
        private const int PebbleCell = (int)(9 * Detail);

        /// <summary>Scorch marks are soft blotches, so they're stored at half resolution to save memory.</summary>
        private const int ScorchScale = 2;

        private static readonly Color32 Clear = new Color32(0, 0, 0, 0);
        private static readonly Color Charcoal = new Color(0.12f, 0.1f, 0.09f);

        private readonly Texture2D[] _tiles;
        private readonly Sprite[] _sprites;
        private readonly bool[] _tileDirty;
        private readonly SurfaceDetail _detail;
        private readonly Color _surface;
        private readonly Color _surfaceLight;
        private readonly Color _bladeDark;
        private readonly Color _bladeLight;
        private readonly int _width;
        private readonly int _height;
        private readonly float _pixelsPerUnit;
        private readonly TerrainTopView _top;
        private readonly List<SpriteRenderer> _flat = new List<SpriteRenderer>();
        private Color _bedrock;

        private readonly float[] _heights;      // per column, in pixels
        private readonly int[] _drawnTop;       // per pixel column: rows currently drawn (anything above is clear)
        // Redrawing a column from the bottom each time was the main cost of a blast (about 3000 pixels a column).
        // Below the surface layer, its shadow and any paint, a pixel depends only on its own (x, y) and the scorch
        // there, so only that band and fresh scorch need drawing again.
        private readonly float[] _drawnSurface; // per pixel column: the surface height last drawn
        private readonly int[] _redrawFloor;    // per pixel column: lowest row a scorch has changed since the last draw
        private readonly float[] _surfaceDepth; // per pixel column: thickness of the top layer
        private readonly float[] _blade;        // per pixel column: grass/scrub height above the surface
        private readonly float[] _waves;        // per pixel column: strata wobble
        private readonly float[] _strata;       // by row + wave: strata brightness
        private readonly Color[] _rowColor;     // by row: earth colour from deep to shallow
        private readonly float[] _scorch;       // per pixel column: blackened surface
        private readonly byte[] _scorchEarth;   // half resolution: blackened earth around craters
        private readonly int _scorchWidth;

        private readonly int[] _paintOwner;
        private readonly Color32[] _paintTint;
        private readonly float[] _paintDepth;
        private int _paintVersion = -1;

        private int _forceFrom = int.MaxValue;
        private int _forceTo = -1;
        private int _drawnVersion = -1;
        private bool _drawnOnce;

        public TerrainView(Transform parent, TerrainMap map, TerrainPalette palette, SurfaceDetail detail = SurfaceDetail.Grass)
        {
            _detail = detail;
            _surface = palette.Surface;
            _surfaceLight = Color.Lerp(palette.Surface, Color.white, 0.3f);
            _bladeDark = detail == SurfaceDetail.Scrub
                ? Color.Lerp(palette.Surface, new Color(0.45f, 0.4f, 0.2f), 0.5f)
                : Color.Lerp(palette.Surface, Color.black, 0.25f);
            _bladeLight = detail == SurfaceDetail.Scrub
                ? new Color(0.78f, 0.72f, 0.42f)
                : Color.Lerp(palette.Surface, new Color(0.85f, 1f, 0.55f), 0.35f);

            _pixelsPerUnit = PixelsPerColumn / FixConvert.ToFloat(map.ColumnWidth);
            _width = map.ColumnCount * PixelsPerColumn;
            _height = Mathf.CeilToInt(FixConvert.ToFloat(map.MaxHeight) * _pixelsPerUnit);
            _heights = new float[map.ColumnCount];
            _drawnTop = new int[_width];
            _drawnSurface = new float[_width];   // 0, so the first draw covers every row
            _redrawFloor = new int[_width];
            _scorch = new float[_width];
            _scorchWidth = (_width + ScorchScale - 1) / ScorchScale;
            _scorchEarth = new byte[_scorchWidth * ((_height + ScorchScale - 1) / ScorchScale)];
            _paintOwner = new int[map.ColumnCount];
            for (int i = 0; i < _paintOwner.Length; i++) _paintOwner[i] = -1;
            _paintTint = new Color32[_width];
            _paintDepth = new float[_width];

            _surfaceDepth = new float[_width];
            _blade = new float[_width];
            _waves = new float[_width];
            float depthScale = detail == SurfaceDetail.Snow ? 1.6f : 1f; // snow lies thicker than grass
            for (int x = 0; x < _width; x++)
            {
                _surfaceDepth[x] = (SurfacePixels + SurfaceJitterPixels * Noise1D(x * 0.21f / Detail, 11)) * depthScale;
                _waves[x] = Noise1D(x * 0.02f / Detail, 3) * 14f * Detail;
                _blade[x] = BladeHeight(x, detail);
            }

            // Precomputed so the per-pixel earth colour is a few lookups, not trigonometry.
            int strataLength = _height + Mathf.CeilToInt(14f * Detail) + 2;
            _strata = new float[strataLength];
            for (int i = 0; i < strataLength; i++)
                _strata[i] = Mathf.Sin(i * 0.16f / Detail) * 0.05f + Mathf.Sin(i * 0.047f / Detail) * 0.04f;
            _rowColor = new Color[_height];
            for (int y = 0; y < _height; y++) _rowColor[y] = Color.Lerp(palette.EarthBottom, palette.EarthTop, y / (float)_height);

            GameObject = new GameObject("Terrain");
            GameObject.transform.SetParent(parent, false);
            int tileCount = (_width + TilePixels - 1) / TilePixels;
            _tiles = new Texture2D[tileCount];
            _sprites = new Sprite[tileCount];
            _tileDirty = new bool[tileCount];
            var blank = new Color32[TilePixels * _height]; // all zero = transparent; shared by every full-width tile
            for (int t = 0; t < tileCount; t++)
            {
                int tileWidth = Mathf.Min(TilePixels, _width - t * TilePixels);
                _tiles[t] = new Texture2D(tileWidth, _height, TextureFormat.RGBA32, false)
                {
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear, // smooth edges when the camera scales the map
                };
                // New textures start with undefined contents: clear them once (one bulk copy), then only changed
                // pixels are written.
                _tiles[t].SetPixels32(tileWidth == TilePixels ? blank : new Color32[tileWidth * _height]);

                _sprites[t] = Sprite.Create(_tiles[t], new Rect(0, 0, tileWidth, _height), Vector2.zero, _pixelsPerUnit);
                SpriteRenderer tile = SpriteFactory.CreateRenderer("Tile " + t, GameObject.transform, _sprites[t], Color.white, 0);
                _flat.Add(tile);
                tile.transform.localPosition = new Vector3(t * TilePixels / _pixelsPerUnit, 0f, 0f);
            }

            // Bedrock below the map (y < 0), three map-widths wide. The camera can look below the ground when the
            // land is blasted away (so tanks stay clear of the HUD); this keeps that area solid rock, not sky.
            float worldWidth = _width / _pixelsPerUnit;
            Color bedrock = Color.Lerp(palette.EarthBottom, Color.black, 0.35f);
            SpriteRenderer rock = SpriteFactory.CreateRenderer("Bedrock", GameObject.transform, SpriteFactory.Square, bedrock, 0);
            rock.transform.localPosition = new Vector3(worldWidth / 2f, -BedrockDepth / 2f, 0f);
            rock.transform.localScale = new Vector3(worldWidth * 3f, BedrockDepth, 1f);
            _flat.Add(rock);
            _bedrock = bedrock;

            _top = new TerrainTopView(GameObject.transform, map.ColumnCount, FixConvert.ToFloat(map.ColumnWidth), palette, detail);
            Sync(map);
        }

        public GameObject GameObject { get; }

        /// <summary>
        /// Light of the moment on the ground's cut face. It's drawn flat (unlit), so it's tinted by hand to match
        /// the lit 3D top: dimmer and bluer at night, warmer at sunset.
        /// </summary>
        public void SetTint(Color tint)
        {
            tint.a = 1f;
            for (int i = 0; i < _flat.Count; i++)
                _flat[i].color = _flat[i].sprite == SpriteFactory.Square ? _bedrock * tint : tint;
        }

        /// <summary>
        /// Runtime-created textures aren't freed when their GameObject is destroyed, so free them here;
        /// otherwise every match and menu visit would leak tens of megabytes.
        /// </summary>
        public void Dispose()
        {
            _top.Dispose();
            UnityEngine.Object.Destroy(GameObject);
            foreach (Sprite sprite in _sprites) UnityEngine.Object.Destroy(sprite);
            foreach (Texture2D tile in _tiles) UnityEngine.Object.Destroy(tile);
        }

        /// <summary>
        /// Blackens the ground around a blast: the earth (permanently) and the surface layer at the crater's lip.
        /// Drawn on the next Sync.
        /// </summary>
        public void Scorch(Vector2 centre, float radius)
        {
            float cx = centre.x * _pixelsPerUnit, cy = centre.y * _pixelsPerUnit;
            float reach = radius * 1.5f * _pixelsPerUnit;
            int fromX = Mathf.Max(0, Mathf.FloorToInt(cx - reach)), toX = Mathf.Min(_width - 1, Mathf.CeilToInt(cx + reach));
            int fromY = Mathf.Max(0, Mathf.FloorToInt(cy - reach)), toY = Mathf.Min(_height - 1, Mathf.CeilToInt(cy + reach));

            for (int sy = fromY / ScorchScale; sy <= toY / ScorchScale; sy++)
            {
                for (int sx = fromX / ScorchScale; sx <= toX / ScorchScale; sx++)
                {
                    int x = sx * ScorchScale, y = sy * ScorchScale;
                    float d = new Vector2(x - cx, y - cy).magnitude / reach;
                    if (d >= 1f) continue;
                    // Strongest at the crater wall, ragged by a little noise so it isn't a perfect circle.
                    float amount = Mathf.Clamp01((1f - d) * 0.65f * (0.75f + 0.5f * Hash(x, y)));
                    int index = sy * _scorchWidth + sx;
                    _scorchEarth[index] = (byte)Mathf.Max(_scorchEarth[index], amount * 255f);
                }
            }

            int scorchFloor = fromY / ScorchScale * ScorchScale;
            for (int x = fromX; x <= toX; x++)
            {
                _redrawFloor[x] = Mathf.Min(_redrawFloor[x], scorchFloor);
                float d = Mathf.Abs(x - cx) / reach;
                if (d < 1f) _scorch[x] = Mathf.Max(_scorch[x], (1f - d) * 0.8f);
            }

            _forceFrom = Mathf.Min(_forceFrom, fromX / PixelsPerColumn);
            _forceTo = Mathf.Max(_forceTo, toX / PixelsPerColumn);
        }

        /// <summary>
        /// Paint Bomb paint: the surface layer (and drips below it) in the owner's colour. Only redraws the
        /// columns whose paint changed, and only when the simulation's PaintVersion moves.
        /// </summary>
        public void SyncPaint(MatchSimulation sim, Func<int, Color> colorOf)
        {
            if (sim.PaintVersion == _paintVersion) return;
            _paintVersion = sim.PaintVersion;

            for (int c = 0; c < _paintOwner.Length; c++)
            {
                int owner = sim.PaintOwnerAt(c);
                if (owner == _paintOwner[c]) continue;
                _paintOwner[c] = owner;
                Color baseColor = owner >= 0 ? colorOf(owner) : Color.clear;
                for (int i = 0; i < PixelsPerColumn; i++)
                {
                    int x = c * PixelsPerColumn + i;
                    // Uneven, splashy coverage: brightness and drip length vary along the strip.
                    float shade = 0.85f + 0.3f * Hash(x, 77);
                    _paintTint[x] = owner >= 0 ? new Color(baseColor.r * shade, baseColor.g * shade, baseColor.b * shade, 1f) : Color.clear;
                    _paintDepth[x] = _surfaceDepth[x] * (1.2f + 1.6f * Noise1D(x * 0.35f / Detail, 29));
                }

                _forceFrom = Mathf.Min(_forceFrom, c);
                _forceTo = Mathf.Max(_forceTo, c);
            }
        }

        public void Sync(TerrainMap map)
        {
            if (map.Version == _drawnVersion && _forceTo < 0) return;
            _drawnVersion = map.Version;

            // Only redraw columns whose height changed (a blast touches a small part of the map). One column
            // either side is included because the smoothed surface blends neighbouring columns.
            int firstDirty = int.MaxValue, lastDirty = -1;
            for (int c = 0; c < _heights.Length; c++)
            {
                float height = FixConvert.ToFloat(map.GetColumnHeight(c)) * _pixelsPerUnit;
                if (height == _heights[c] && _drawnOnce) continue;
                _heights[c] = height;
                firstDirty = Mathf.Min(firstDirty, c);
                lastDirty = c;
            }

            _drawnOnce = true;
            if (_forceTo >= 0)
            {
                firstDirty = Mathf.Min(firstDirty, _forceFrom);
                lastDirty = Mathf.Max(lastDirty, _forceTo);
                _forceFrom = int.MaxValue;
                _forceTo = -1;
            }

            if (lastDirty < 0) return;
            int fromX = Mathf.Max(0, (firstDirty - 1) * PixelsPerColumn);
            int toX = Mathf.Min(_width, (lastDirty + 2) * PixelsPerColumn);

            int currentTile = -1;
            NativeArray<Color32> pixels = default;
            int tileWidth = 0;
            for (int x = fromX; x < toX; x++)
            {
                int tile = x / TilePixels;
                if (tile != currentTile)
                {
                    currentTile = tile;
                    pixels = _tiles[tile].GetPixelData<Color32>(0);
                    tileWidth = _tiles[tile].width;
                    _tileDirty[tile] = true;
                }

                DrawColumn(x, pixels, x - tile * TilePixels, tileWidth);
            }

            // The top surface samples the middle pixel of each column for scorch and paint.
            for (int c = Mathf.Max(0, firstDirty - 1); c <= Mathf.Min(_heights.Length - 1, lastDirty + 1); c++)
            {
                int middle = c * PixelsPerColumn + PixelsPerColumn / 2;
                _top.SetColumn(c, _heights[c] / _pixelsPerUnit, _scorch[middle], _paintTint[middle]);
            }

            _top.Apply();

            // Upload only the tiles that changed.
            for (int t = 0; t < _tiles.Length; t++)
            {
                if (!_tileDirty[t]) continue;
                _tileDirty[t] = false;
                _tiles[t].Apply(false);
            }
        }

        private void DrawColumn(int x, NativeArray<Color32> pixels, int localX, int tileWidth)
        {
            float top = SurfaceAt(x);
            float layer = _surfaceDepth[x];
            bool painted = _paintTint[x].a > 0;
            int maxY = Mathf.Min(_height, Mathf.CeilToInt(top) + 1);

            // Everything whose look depends on the distance to the surface, measured from the lower of the old and
            // new surface, plus a margin for rounding.
            float band = Mathf.Max(layer, _paintDepth[x]) + ShadowPixels + 2f;
            int minY = Mathf.Max(0, Mathf.Min(_redrawFloor[x], Mathf.FloorToInt(Mathf.Min(top, _drawnSurface[x]) - band)));
            _drawnSurface[x] = top;
            _redrawFloor[x] = int.MaxValue;

            for (int y = minY; y < maxY; y++)
            {
                float depth = top - (y + 0.5f);
                Color32 color;
                if (painted && depth < _paintDepth[x])
                {
                    // Wet-looking paint: a bright sheen on the very top, the colour itself below.
                    color = Color.Lerp(Color.white, _paintTint[x], Mathf.Clamp01(depth / Detail + 0.35f));
                }
                else if (depth < layer)
                {
                    Color surface = SurfaceColor(x, y, depth, layer);
                    if (_scorch[x] > 0f) surface = Color.Lerp(surface, new Color(0.16f, 0.13f, 0.11f), _scorch[x]);
                    color = surface;
                }
                else
                {
                    color = EarthColor(x, y);
                    float shadow = depth - layer;
                    if (shadow < ShadowPixels)
                    {
                        float k = Mathf.Lerp(0.7f, 1f, shadow / ShadowPixels);
                        color = new Color32((byte)(color.r * k), (byte)(color.g * k), (byte)(color.b * k), 255);
                    }
                }

                // Anti-aliased top edge: the topmost pixel is only partly covered.
                color.a = (byte)(255 * Mathf.Clamp01(depth + 0.5f));
                pixels[y * tileWidth + localX] = color;
            }

            // Grass and scrub stand on the surface, but not on scorched or painted ground.
            int drawnTop = maxY;
            float blade = painted ? 0f : _blade[x] * (1f - Mathf.Clamp01(_scorch[x] * 3f));
            if (blade > 0.5f)
            {
                int bladeTop = Mathf.Min(_height, Mathf.CeilToInt(top + blade));
                for (int y = maxY; y < bladeTop; y++)
                {
                    float t = Mathf.Clamp01((y + 0.5f - top) / blade);
                    Color c = Color.Lerp(_bladeDark, _bladeLight, t);
                    c.a = 1f - t * t; // thin, fading tips
                    pixels[y * tileWidth + localX] = c;
                }

                drawnTop = Mathf.Max(drawnTop, bladeTop);
            }

            // Clear whatever was drawn above the new top before (the ground was blasted lower).
            for (int y = drawnTop; y < _drawnTop[x]; y++) pixels[y * tileWidth + localX] = Clear;
            _drawnTop[x] = drawnTop;
        }

        private Color SurfaceColor(int x, int y, float depth, float layer)
        {
            Color lit = Color.Lerp(_surfaceLight, _surface, Mathf.Clamp01(depth / (2f * Detail)));
            switch (_detail)
            {
                case SurfaceDetail.Snow:
                {
                    // Cold blue shadow where the snow meets the rock, and the odd glint (which the bloom catches).
                    Color snow = Color.Lerp(lit, new Color(0.62f, 0.7f, 0.85f), Mathf.Clamp01((depth / layer - 0.55f) * 1.6f));
                    return Hash(x, y) > 0.992f ? Color.white : snow;
                }
                case SurfaceDetail.Sand:
                {
                    // Wind ripples: faint diagonal bands through the top layer.
                    float ripple = Mathf.Sin((x * 0.5f + depth * 1.5f) / Detail) * 0.05f;
                    return lit * (1f + ripple + (Hash(x, y) - 0.5f) * 0.06f);
                }
                default:
                    // A little speckle, like soil showing through the grass.
                    return lit * (1f + (Hash(x, y) - 0.5f) * 0.08f);
            }
        }

        /// <summary>The earth at a pixel: depth gradient, wavy strata, speckle, pebbles and any scorching.</summary>
        private Color32 EarthColor(int x, int y)
        {
            float strata = _strata[Mathf.Clamp((int)(y + _waves[x]), 0, _strata.Length - 1)];
            float speckle = (Hash(x, y) - 0.5f) * 0.08f;

            // Pebbles: a few lighter or darker blobs in a sparse grid.
            float pebble = 0f;
            int cellX = x / PebbleCell, cellY = y / PebbleCell;
            float roll = Hash(cellX + 1000, cellY);
            if (roll > 0.86f)
            {
                float px = cellX * PebbleCell + (2 + Hash(cellX, cellY + 7) * 5f) * Detail;
                float py = cellY * PebbleCell + (2 + Hash(cellX + 3, cellY) * 5f) * Detail;
                float dx = (x - px) / Detail, dy = (y - py) * 1.4f / Detail;
                if (dx * dx + dy * dy < 2.2f * 2.2f) pebble = roll > 0.93f ? 0.14f : -0.12f;
            }

            Color c = _rowColor[y] * (1f + strata + speckle + pebble);
            byte scorch = _scorchEarth[(y / ScorchScale) * _scorchWidth + x / ScorchScale];
            if (scorch > 0) c = Color.Lerp(c, Charcoal, scorch / 255f);
            c.a = 1f;
            return c;
        }

        /// <summary>How tall the grass (or scrub) is at a pixel column: tufts in clumps, bare patches between.</summary>
        private static float BladeHeight(int x, SurfaceDetail detail)
        {
            if (detail != SurfaceDetail.Grass && detail != SurfaceDetail.Scrub) return 0f;
            float clump = Noise1D(x * 0.03f / Detail, 41);
            float threshold = detail == SurfaceDetail.Scrub ? 0.62f : 0.3f;
            if (clump < threshold) return 0f;

            // Blades two pixels wide, of varying height, with gaps; neighbours together read as a tuft.
            float blade = Hash(x / 2, 5);
            if (blade < 0.35f) return 0f;
            float maxHeight = detail == SurfaceDetail.Scrub ? 2.2f : 3.2f;
            return (0.8f + blade * maxHeight) * Detail * Mathf.Clamp01((clump - threshold) * 4f);
        }

        /// <summary>Surface height in pixels, interpolated between column centres so slopes look smooth.</summary>
        private float SurfaceAt(int x)
        {
            float u = (x + 0.5f) / PixelsPerColumn - 0.5f;
            int c0 = Mathf.Clamp(Mathf.FloorToInt(u), 0, _heights.Length - 1);
            int c1 = Mathf.Min(c0 + 1, _heights.Length - 1);
            float t = Mathf.Clamp01(u - c0);
            return Mathf.Lerp(_heights[c0], _heights[c1], t);
        }

        /// <summary>Repeatable pseudo-random value in [0, 1) for a grid cell (visual only).</summary>
        private static float Hash(int x, int y)
        {
            unchecked
            {
                uint h = (uint)x * 374761393u + (uint)y * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        /// <summary>Smooth 1D value noise in [0, 1).</summary>
        private static float Noise1D(float x, int seed)
        {
            int i = Mathf.FloorToInt(x);
            float f = x - i;
            float a = Hash(i, seed), b = Hash(i + 1, seed);
            return Mathf.Lerp(a, b, f * f * (3f - 2f * f));
        }
    }
}
