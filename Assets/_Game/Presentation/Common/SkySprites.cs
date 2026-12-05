using UnityEngine;

namespace Game.Presentation.Common
{
    /// <summary>
    /// Drawn-in-code sprites for the living sky: bird and bat wing-beat frames, and the moon. All white or
    /// near-white, so a renderer's colour tints them, and all 1 unit wide with the pivot in the middle.
    /// </summary>
    public static class SkySprites
    {
        public const int WingFrames = 4;

        private static Sprite[] _bird;
        private static Sprite[] _bat;
        private static Sprite _moon;

        /// <summary>A bird seen side-on from afar, wings from fully up (frame 0) through level to fully down.</summary>
        public static Sprite Bird(int frame) => (_bird ??= CreateWings(false))[frame];

        /// <summary>The same for a bat: broader, ribbed wings with a scalloped trailing edge, and ears.</summary>
        public static Sprite Bat(int frame) => (_bat ??= CreateWings(true))[frame];

        /// <summary>A full moon with soft grey seas and craters.</summary>
        public static Sprite Moon => _moon != null ? _moon : (_moon = CreateMoon(128));

        private static Sprite[] CreateWings(bool bat)
        {
            var frames = new Sprite[WingFrames];
            for (int f = 0; f < WingFrames; f++)
            {
                // Wing tip height, from up to down; the elbow lags behind the tip, which gives the bend.
                float lift = Mathf.Lerp(0.85f, -0.75f, f / (WingFrames - 1f));
                frames[f] = DrawWings(bat, lift);
            }

            return frames;
        }

        private static Sprite DrawWings(bool bat, float lift)
        {
            const int width = 64, height = 40;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = bat ? "Bat" : "Bird",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            var body = new Vector2(width / 2f, height / 2f);
            float span = width * 0.46f;
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float side = p.x < body.x ? -1f : 1f;
                    var elbow = body + new Vector2(side * span * 0.45f, lift * height * 0.22f + (bat ? 1f : 2.5f));
                    var tip = body + new Vector2(side * span, lift * height * 0.42f);

                    // Distance to the wing line, thick at the shoulder and tapering to the tip.
                    float d = Segment(p, body, elbow, out float along);
                    float inner = Mathf.Lerp(bat ? 4.2f : 3.0f, bat ? 3.6f : 2.2f, along);
                    float d2 = Segment(p, elbow, tip, out float along2);
                    float outer = Mathf.Lerp(bat ? 3.6f : 2.2f, 0.7f, along2);
                    if (bat)
                    {
                        // Scallops along the trailing (lower) edge between the finger bones.
                        float scallop = Mathf.Abs(Mathf.Sin(along2 * Mathf.PI * 3f));
                        outer *= p.y < Mathf.Lerp(elbow.y, tip.y, along2) ? 0.55f + 0.45f * scallop : 1f;
                    }

                    float coverage = Mathf.Max(Mathf.Clamp01(inner - d + 0.5f), Mathf.Clamp01(outer - d2 + 0.5f));

                    // Body: a small teardrop, with a head (and ears for a bat).
                    float bodyD = new Vector2((p.x - body.x) / 4.5f, (p.y - body.y) / 3f).magnitude;
                    coverage = Mathf.Max(coverage, Mathf.Clamp01((1f - bodyD) * 3f));
                    if (bat)
                    {
                        for (int ear = -1; ear <= 1; ear += 2)
                        {
                            float e = Segment(p, body + new Vector2(ear * 1.5f, 2f), body + new Vector2(ear * 2.2f, 5.5f), out _);
                            coverage = Mathf.Max(coverage, Mathf.Clamp01(1.1f - e));
                        }
                    }
                    else
                    {
                        // A tail behind, so a bird has a direction even when its wings are level.
                        float tail = Segment(p, body, body + new Vector2(-7f, -1f), out float t);
                        coverage = Mathf.Max(coverage, Mathf.Clamp01(Mathf.Lerp(2.2f, 1.2f, t) - tail + 0.5f));
                    }

                    pixels[y * width + x] = new Color32(255, 255, 255, (byte)(coverage * 255f));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width);
        }

        private static float Segment(Vector2 p, Vector2 a, Vector2 b, out float along)
        {
            Vector2 ab = b - a;
            along = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(0.0001f, ab.sqrMagnitude));
            return Vector2.Distance(p, a + ab * along);
        }

        private static Sprite CreateMoon(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "Moon",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

            // Dark "seas" and small craters: soft circles in moon-relative coordinates (-1..1).
            Vector3[] marks =
            {
                new Vector3(-0.25f, 0.2f, 0.38f), new Vector3(0.2f, 0.35f, 0.25f), new Vector3(0.1f, -0.2f, 0.3f),
                new Vector3(-0.45f, -0.35f, 0.15f), new Vector3(0.5f, -0.1f, 0.12f), new Vector3(-0.05f, 0.6f, 0.1f),
                new Vector3(0.35f, -0.55f, 0.1f),
            };

            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float u = (x + 0.5f) / size * 2f - 1f, v = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(u * u + v * v);
                    float alpha = Mathf.Clamp01((1f - r) * size * 0.5f); // anti-aliased rim
                    float shade = 1f;
                    foreach (Vector3 m in marks)
                    {
                        float d = new Vector2(u - m.x, v - m.y).magnitude / m.z;
                        shade -= 0.14f * Mathf.Clamp01(1f - d * d);
                    }

                    shade *= Mathf.Lerp(1f, 0.82f, r * r); // slightly darker towards the limb, so it reads as a ball
                    var c = new Color(0.93f * shade, 0.95f * shade, 1f * shade, alpha);
                    pixels[y * size + x] = c;
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply(false);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
