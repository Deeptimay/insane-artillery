using Game.Presentation.CameraControl;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// A lit 3D mountain range for the backdrop: ridged peaks along a wandering ridge line, foothills in front,
    /// coloured by height and steepness (green low down, bare rock on steep faces, snow on high gentle slopes)
    /// and hazed towards the sky colour by distance. A new range is generated every time.
    /// </summary>
    /// <remarks>
    /// The mesh is a grid seen from the front: columns across, rows running back. Colour comes from a small
    /// lookup texture indexed by (steepness, height) through the UVs, so the lit shader needs nothing special.
    /// Distance haze is a tint plus a little emission (light the surface gives off itself) in the horizon colour:
    /// it lifts the shadows like real air does, while the sun still models the slopes.
    /// </remarks>
    public static class MountainRange
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        private const int Columns = 240;
        private const int Rows = 20;
        private const int LookupSize = 64;

        /// <summary>How one range looks.</summary>
        public struct Shape
        {
            public float PeakHeight;   // tallest peaks, battlefield units (in the layer's design space)
            public float Thickness;    // how far back the range runs
            public float Roughness;    // 0 smooth rolling hills .. 1 jagged peaks
            public float SnowLine;     // fraction of PeakHeight above which gentle slopes are snowy; > 1 for none
            public Color Low;          // valleys and foothills
            public Color Rock;         // steep faces and high ground
            public Color Snow;
            public float Haze;         // 0 clear .. 1 fully faded into the horizon
            public Color Horizon;
        }

        /// <param name="layer">The backdrop layer to build in (its local space is the design space).</param>
        /// <param name="left">Left end of the range, design units; it runs <paramref name="width"/> to the right.</param>
        public static GameObject Build(Transform layer, string name, float left, float width, Shape shape, OwnedAssets owner)
        {
            var random = new System.Random(UnityEngine.Random.Range(int.MinValue, int.MaxValue));
            float ox = (float)random.NextDouble() * 1000f, oz = (float)random.NextDouble() * 1000f;

            int across = Columns + 1, rows = Rows + 1;
            var heights = new float[across, rows];
            float dx = width / Columns, dz = shape.Thickness / Rows;
            for (int i = 0; i < across; i++)
            {
                float x = left + i * dx;
                // The ridge line wanders forwards and back, so the range isn't a straight wall.
                float ridgeZ = shape.Thickness * (0.45f + 0.3f * (Mathf.PerlinNoise(x * 0.006f + ox, oz) - 0.5f));
                // Some stretches are higher than others: a few big peaks rather than a uniform saw blade.
                float massif = 0.45f + 0.55f * Mathf.PerlinNoise(x * 0.008f + ox + 50f, oz + 50f);
                for (int r = 0; r < rows; r++)
                {
                    float z = r * dz;
                    float fall = Mathf.Clamp01(1f - Mathf.Abs(z - ridgeZ) / (shape.Thickness * 0.55f));
                    fall = fall * fall * (3f - 2f * fall);
                    heights[i, r] = shape.PeakHeight * massif * fall * Mathf.Lerp(0.55f, 1f, Ridged(x, z, ox, oz, shape.Roughness));
                }
            }

            // Vertices: the grid, plus a skirt row in front dropping far down so no gap ever shows under the range.
            var vertices = new Vector3[across * (rows + 1)];
            var uvs = new Vector2[vertices.Length];
            float skirt = -shape.PeakHeight * 6f;
            for (int i = 0; i < across; i++)
            {
                float x = left + i * dx;
                vertices[i] = new Vector3(x, skirt, 0f);
                uvs[i] = new Vector2(0.5f, 0f);
                for (int r = 0; r < rows; r++)
                {
                    int v = (r + 1) * across + i;
                    vertices[v] = new Vector3(x, heights[i, r], r * dz);
                    // Steepness from the height differences around this point (0 flat .. 1 cliff).
                    float sx = (heights[Mathf.Min(i + 1, Columns), r] - heights[Mathf.Max(i - 1, 0), r]) / (2f * dx);
                    float sz = (heights[i, Mathf.Min(r + 1, Rows)] - heights[i, Mathf.Max(r - 1, 0)]) / (2f * dz);
                    float steep = Mathf.Clamp01(Mathf.Atan(Mathf.Sqrt(sx * sx + sz * sz)) * Mathf.Rad2Deg / 55f);
                    uvs[v] = new Vector2(steep, Mathf.Clamp01(heights[i, r] / shape.PeakHeight));
                }
            }

            var triangles = new int[Columns * rows * 6];
            int t = 0;
            for (int r = 0; r < rows; r++)
            {
                for (int i = 0; i < Columns; i++)
                {
                    int a = r * across + i, b = a + 1, c = a + across, d = c + 1;
                    // Clockwise seen from the front and from above, so faces point at the camera and the sky.
                    triangles[t++] = a; triangles[t++] = c; triangles[t++] = b;
                    triangles[t++] = b; triangles[t++] = c; triangles[t++] = d;
                }
            }

            Mesh mesh = owner.Add(new Mesh { name = name });
            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();

            Texture2D lookup = owner.Add(CreateLookup(shape));
            Material material = owner.Add(SceneLighting.CreateLitMaterial(name));
            material.mainTexture = lookup;
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0f);
            material.EnableKeyword("_EMISSION");
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;

            var go = new GameObject(name);
            go.transform.SetParent(layer, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            // Far beyond the shadow distance anyway, and the sun shines from the front: shadows would only cost.
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            SetHaze(renderer, shape.Haze, shape.Horizon, new MaterialPropertyBlock());
            return go;
        }

        /// <summary>
        /// Distance haze in the current sky colour (it changes with the time of day). The tint takes the horizon's
        /// hue but not its darkness, since the dimmer light already darkens the range; the emission (the air's own
        /// glow) takes its real brightness, so it fades away at night.
        /// </summary>
        public static void SetHaze(Renderer renderer, float haze, Color horizon, MaterialPropertyBlock block)
        {
            float peak = Mathf.Max(0.2f, Mathf.Max(horizon.r, Mathf.Max(horizon.g, horizon.b)));
            Color hue = new Color(horizon.r / peak, horizon.g / peak, horizon.b / peak, 1f);
            Color tint = Color.Lerp(Color.white, hue, haze * 0.6f);
            block.SetColor(BaseColorId, tint);
            block.SetColor(ColorId, tint);
            block.SetColor(EmissionId, new Color(horizon.r, horizon.g, horizon.b, 1f) * (haze * 0.45f));
            renderer.SetPropertyBlock(block);
        }

        /// <summary>
        /// Ridged noise in 0..1: folding noise at its middle gives sharp crests instead of round blobs, which is
        /// what makes it read as mountains. Rougher ranges weight the fine octaves more.
        /// </summary>
        private static float Ridged(float x, float z, float ox, float oz, float roughness)
        {
            float sum = 0f, total = 0f, amplitude = 1f, frequency = 0.02f;
            for (int octave = 0; octave < 4; octave++)
            {
                float n = 1f - Mathf.Abs(Mathf.PerlinNoise(x * frequency + ox, z * frequency + oz) * 2f - 1f);
                sum += n * n * amplitude;
                total += amplitude;
                amplitude *= Mathf.Lerp(0.35f, 0.6f, roughness);
                frequency *= 2.1f;
            }

            return sum / total;
        }

        /// <summary>Colour by (steepness across, height up): green below, rock on steep or high ground, snow on top.</summary>
        private static Texture2D CreateLookup(Shape shape)
        {
            var texture = new Texture2D(LookupSize, LookupSize, TextureFormat.RGBA32, false)
            {
                name = "MountainColours",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var pixels = new Color32[LookupSize * LookupSize];
            for (int y = 0; y < LookupSize; y++)
            {
                float height = y / (LookupSize - 1f);
                for (int x = 0; x < LookupSize; x++)
                {
                    float steep = x / (LookupSize - 1f);
                    // Rock takes over with height and on steep faces.
                    float rockiness = Mathf.Clamp01(Mathf.SmoothStep(0f, 1f, (height - 0.25f) / 0.45f) + Mathf.Clamp01((steep - 0.45f) * 2.5f));
                    Color c = Color.Lerp(shape.Low, shape.Rock, rockiness);
                    // Snow settles on high ground that isn't too steep to hold it.
                    float snow = Mathf.Clamp01((height - shape.SnowLine) * 8f) * Mathf.Clamp01((0.7f - steep) * 4f);
                    c = Color.Lerp(c, shape.Snow, snow);
                    c.a = 1f;
                    pixels[y * LookupSize + x] = c;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false);
            return texture;
        }
    }
}
