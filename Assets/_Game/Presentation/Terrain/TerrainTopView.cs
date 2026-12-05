using System;
using Game.Presentation.CameraControl;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// The top of the ground running back from the battlefield: a lit 3D strip that follows the terrain's surface
    /// from the front edge (z = 0, where the hand-drawn cut-away face ends) back into the distance, then rolls off.
    /// It catches the sun, casts and receives shadows, and shows scorch marks and paint like the front face does.
    /// </summary>
    /// <remarks>
    /// A Mesh is a list of corner points (vertices) and the triangles between them. This one is a grid: one
    /// column of vertices every half terrain column across, and a few rows running back. Only the heights change
    /// after a blast, so the same arrays are rewritten and re-sent to the GPU.
    /// </remarks>
    public sealed class TerrainTopView : IDisposable
    {
        private const int SamplesPerColumn = 2;  // vertices on column centres and boundaries, so the front edge
                                                 // matches the cut-away face's smoothed outline
        private const int TexelsPerColumn = 2;
        private const int TexelRows = 32;

        // Rows of vertices running back from the front edge, and how far each drops: the last two roll the
        // ground off downwards so the strip has no hard back edge.
        // Deep enough that a few dozen pixels of ground top show even in the whole-map view.
        private static readonly float[] RowZ = { 0f, 0.6f, 4f, 9f, 15f, 22f, 27f, 31f };
        private static readonly float[] RowDrop = { 0f, 0f, 0f, 0f, 0f, 0f, 1.5f, 7f };
        private const float BumpHeight = 0.9f;    // unevenness growing towards the back, so it isn't a perfect extrusion
        private const float ScorchReach = 6f;     // how far back a crater's scorch mark reaches
        private const float PaintReach = 4.5f;

        private readonly int _columns;
        private readonly float _columnWidth;
        private readonly float[] _heights;        // per column, world units
        private readonly float[] _scorch;         // per column, 0..1
        private readonly Color32[] _paint;        // per column, alpha 0 = unpainted
        private readonly Vector3[] _vertices;
        private readonly float[] _bumps;
        private readonly Mesh _mesh;
        private readonly Texture2D _texture;
        private readonly Material _material;
        private readonly Color32[] _natural;      // the unmarked ground colour of every texel
        private readonly Color32[] _pixels;
        private readonly Color _earth;
        private readonly GameObject _gameObject;
        private int _dirtyFrom = int.MaxValue;
        private int _dirtyTo = -1;

        public TerrainTopView(Transform parent, int columns, float columnWidth, TerrainPalette palette, SurfaceDetail detail)
        {
            _columns = columns;
            _columnWidth = columnWidth;
            _heights = new float[columns];
            _scorch = new float[columns];
            _paint = new Color32[columns];
            _earth = palette.EarthTop;

            int across = columns * SamplesPerColumn + 1, rows = RowZ.Length;
            _vertices = new Vector3[across * rows];
            _bumps = new float[_vertices.Length];
            var uvs = new Vector2[_vertices.Length];
            float maxZ = RowZ[rows - 1];
            for (int r = 0; r < rows; r++)
            {
                for (int i = 0; i < across; i++)
                {
                    int v = r * across + i;
                    float x = i * columnWidth / SamplesPerColumn;
                    uvs[v] = new Vector2(i / (float)(across - 1), RowZ[r] / maxZ);
                    // The first rows stay flat so the front edge meets the cut-away face exactly.
                    _bumps[v] = (Noise(x * 0.12f, r * 7) - 0.5f) * 2f * BumpHeight * Mathf.Clamp01((RowZ[r] - 2f) / 15f);
                }
            }

            var triangles = new int[(across - 1) * (rows - 1) * 6];
            int t = 0;
            for (int r = 0; r < rows - 1; r++)
            {
                for (int i = 0; i < across - 1; i++)
                {
                    int a = r * across + i, b = a + 1, c = a + across, d = c + 1;
                    // Clockwise seen from above, so the faces point up (Unity treats clockwise as the front).
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            _mesh = new Mesh { name = "TerrainTop" };
            _mesh.MarkDynamic(); // rewritten after blasts: tells the GPU driver to expect updates
            _mesh.vertices = _vertices;
            _mesh.uv = uvs;
            _mesh.triangles = triangles;

            int texWidth = columns * TexelsPerColumn;
            _texture = new Texture2D(texWidth, TexelRows, TextureFormat.RGBA32, false)
            {
                name = "TerrainTop",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            _natural = new Color32[texWidth * TexelRows];
            _pixels = new Color32[_natural.Length];
            for (int y = 0; y < TexelRows; y++)
                for (int x = 0; x < texWidth; x++)
                    _natural[y * texWidth + x] = NaturalColor(x, y, palette, detail);

            _material = SceneLighting.CreateLitMaterial("TerrainTop");
            _material.mainTexture = _texture;
            if (_material.HasProperty("_Smoothness")) _material.SetFloat("_Smoothness", 0.08f);

            _gameObject = new GameObject("TerrainTop");
            _gameObject.transform.SetParent(parent, false);
            _gameObject.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var meshRenderer = _gameObject.AddComponent<MeshRenderer>();
            meshRenderer.sharedMaterial = _material;
            meshRenderer.shadowCastingMode = ShadowCastingMode.On;
            meshRenderer.receiveShadows = true;
        }

        /// <summary>Records a column's new look; drawn by <see cref="Apply"/>.</summary>
        public void SetColumn(int column, float height, float scorch, Color32 paint)
        {
            _heights[column] = height;
            _scorch[column] = scorch;
            _paint[column] = paint;
            _dirtyFrom = Mathf.Min(_dirtyFrom, column);
            _dirtyTo = Mathf.Max(_dirtyTo, column);
        }

        /// <summary>Sends changed heights and colours to the GPU. Cheap enough to redo whole after each blast.</summary>
        public void Apply()
        {
            if (_dirtyTo < 0) return;
            _dirtyFrom = int.MaxValue;
            _dirtyTo = -1;

            int across = _columns * SamplesPerColumn + 1;
            for (int i = 0; i < across; i++)
            {
                float u = i / (float)SamplesPerColumn;
                float x = u * _columnWidth;
                float height = SurfaceAt(u);
                for (int r = 0; r < RowZ.Length; r++)
                {
                    int v = r * across + i;
                    _vertices[v] = new Vector3(x, Mathf.Max(-2f, height - RowDrop[r] + _bumps[v]), RowZ[r]);
                }
            }

            _mesh.vertices = _vertices;
            _mesh.RecalculateNormals(); // shading follows the slopes
            _mesh.RecalculateBounds();

            int width = _columns * TexelsPerColumn;
            for (int y = 0; y < TexelRows; y++)
            {
                float z = (y + 0.5f) / TexelRows * RowZ[RowZ.Length - 1];
                float scorchFade = Mathf.Clamp01(1f - z / ScorchReach);
                bool paintReaches = z < PaintReach;
                for (int x = 0; x < width; x++)
                {
                    int column = x / TexelsPerColumn, index = y * width + x;
                    Color c = _natural[index];
                    if (paintReaches && _paint[column].a > 0) c = _paint[column];
                    float scorch = _scorch[column] * scorchFade;
                    if (scorch > 0f) c = Color.Lerp(c, new Color(0.14f, 0.12f, 0.1f), scorch);
                    _pixels[index] = c;
                }
            }

            _texture.SetPixels32(_pixels);
            _texture.Apply(false);
        }

        public void Dispose()
        {
            UnityEngine.Object.Destroy(_gameObject);
            UnityEngine.Object.Destroy(_mesh);
            UnityEngine.Object.Destroy(_texture);
            UnityEngine.Object.Destroy(_material);
        }

        /// <summary>Height at <paramref name="u"/> columns from the left, straight between column centres.</summary>
        private float SurfaceAt(float u)
        {
            float centre = u - 0.5f;
            int c0 = Mathf.Clamp(Mathf.FloorToInt(centre), 0, _columns - 1);
            int c1 = Mathf.Min(c0 + 1, _columns - 1);
            return Mathf.Lerp(_heights[c0], _heights[c1], Mathf.Clamp01(centre - c0));
        }

        /// <summary>
        /// Ground colour for a texel: the surface (grass, scrub, snow or sand) in uneven patches, giving way to
        /// bare earth where the ground rolls off at the back.
        /// </summary>
        private Color32 NaturalColor(int x, int y, TerrainPalette palette, SurfaceDetail detail)
        {
            Color light = Color.Lerp(palette.Surface, Color.white, 0.25f);
            Color dark = Color.Lerp(palette.Surface, Color.black, 0.18f);
            float patch = Noise(x * 0.07f + y * 0.31f, 13);
            float speckle = (Hash(x, y) - 0.5f) * 0.1f;
            Color c;
            switch (detail)
            {
                case SurfaceDetail.Snow:
                    c = Color.Lerp(new Color(0.78f, 0.84f, 0.94f), Color.white, patch) * (1f + speckle * 0.4f);
                    break;
                case SurfaceDetail.Sand:
                    c = palette.Surface * (1f + Mathf.Sin(x * 0.9f + y * 1.7f) * 0.05f + speckle * 0.5f);
                    break;
                case SurfaceDetail.Scrub:
                    // Dry ground with clumps of brush.
                    c = Color.Lerp(Color.Lerp(palette.Surface, palette.EarthTop, 0.45f), dark, Mathf.Clamp01((patch - 0.55f) * 4f))
                        * (1f + speckle);
                    break;
                default:
                    c = Color.Lerp(dark, light, patch) * (1f + speckle);
                    break;
            }

            float back = Mathf.Clamp01(((y + 0.5f) / TexelRows - 0.82f) * 6f);
            c = Color.Lerp(c, _earth, back);
            c.a = 1f;
            return c;
        }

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

        private static float Noise(float x, int seed)
        {
            int i = Mathf.FloorToInt(x);
            float f = x - i;
            return Mathf.Lerp(Hash(i, seed), Hash(i + 1, seed), f * f * (3f - 2f * f));
        }
    }
}
