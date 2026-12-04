using UnityEngine;

namespace Game.Presentation.Common
{
    /// <summary>
    /// Higher-quality generated sprites: shaded, rounded and anti-aliased. They are white or grey so a
    /// SpriteRenderer's colour tints them. Each is created once and shared, so nothing leaks between matches.
    /// </summary>
    public static class ProceduralSprites
    {
        private const int BoxSize = 64;
        private const int BoxCorner = 14;

        private static Sprite _shadedBox;
        private static Sprite _shadedBall;
        private static Sprite _cloud;
        private static Sprite _farHills;
        private static Sprite _sky;
        private static Sprite _ring;
        private static Sprite _chevron;
        private static Sprite _roundedPanel;
        private static Sprite _softDot;
        private static Sprite _panelShadow;
        private static Sprite _glassPanel;
        private static Sprite _vignette;
        private static Sprite _bannerFade;
        private static Sprite _haze;
        private static Sprite _leaf;
        private static Sprite _glossBar;
        private static Sprite _barTrack;
        private static Sprite _sheen;

        private const int ShadowSize = 96;
        private const int ShadowBorder = 40;
        private const int GlassSize = 64;
        private const int GlassCorner = 16;

        /// <summary>
        /// Rounded box, lit from above. Use with <see cref="SpriteDrawMode.Sliced"/> and set
        /// SpriteRenderer.size: 9-slicing keeps the corners round instead of stretching them.
        /// </summary>
        public static Sprite ShadedBox => _shadedBox != null ? _shadedBox : (_shadedBox = CreateShadedBox());

        /// <summary>Sphere-like circle with a highlight at the top left. 1 unit across.</summary>
        public static Sprite ShadedBall => _shadedBall != null ? _shadedBall : (_shadedBall = CreateShadedBall(256));

        /// <summary>Soft white cloud, 2 units wide and 1 tall.</summary>
        public static Sprite Cloud => _cloud != null ? _cloud : (_cloud = CreateCloud());

        /// <summary>White mountain silhouette fading out towards its base, 1 unit wide, 0.25 tall, pivot bottom-left.</summary>
        public static Sprite FarHills => _farHills != null ? _farHills : (_farHills = CreateFarHills());

        /// <summary>Three-colour sky with a hazy horizon band, 1 unit square, pivot bottom-left.</summary>
        public static Sprite Sky => _sky != null ? _sky : (_sky = CreateSky());

        /// <summary>Anti-aliased ring (an aiming reticle), 1 unit across, with a dark edge so it reads on any sky.</summary>
        public static Sprite Ring => _ring != null ? _ring : (_ring = CreateRing(256));

        /// <summary>Downward-pointing rounded arrow, 1 unit across, pivot at its tip.</summary>
        public static Sprite Chevron => _chevron != null ? _chevron : (_chevron = CreateChevron(128));

        /// <summary>Flat white rounded rectangle for UI panels; 9-sliced, so use Image.Type.Sliced.</summary>
        public static Sprite RoundedPanel => _roundedPanel != null ? _roundedPanel : (_roundedPanel = CreateRoundedPanel());

        /// <summary>Round blob that fades smoothly to transparent at its edge: fire, smoke and glow. 1 unit across.</summary>
        public static Sprite SoftDot => _softDot != null ? _softDot : (_softDot = CreateSoftDot(128));

        /// <summary>Blurred rounded rectangle for UI drop shadows (9-sliced: Image.Type.Sliced).</summary>
        public static Sprite PanelShadow => _panelShadow != null ? _panelShadow : (_panelShadow = CreatePanelShadow());

        /// <summary>
        /// Rounded UI panel lit from above: brighter at the top fading darker towards the bottom, with a thin
        /// highlight along the top edge. Tint it with the Image colour. 9-sliced.
        /// </summary>
        public static Sprite GlassPanel => _glassPanel != null ? _glassPanel : (_glassPanel = CreateGlassPanel());

        /// <summary>Full-screen darkening towards the corners, which draws the eye to the middle.</summary>
        public static Sprite Vignette => _vignette != null ? _vignette : (_vignette = CreateVignette());

        /// <summary>Horizontal band, solid in the middle and fading out at both ends (banners).</summary>
        public static Sprite BannerFade => _bannerFade != null ? _bannerFade : (_bannerFade = CreateBannerFade());

        /// <summary>White, opaque at the bottom and fading to clear at the top. 1x1 unit, pivot bottom-left.</summary>
        public static Sprite Haze => _haze != null ? _haze : (_haze = CreateHaze());

        /// <summary>
        /// Bar fill with depth: lit top, shaded bottom and faint diagonal stripes, rounded ends. Tint it the fill
        /// colour; use as a sliced image so the ends stay round at any length.
        /// </summary>
        public static Sprite GlossBar => _glossBar != null ? _glossBar : (_glossBar = CreateBar(gloss: true));

        /// <summary>The groove a bar sits in: darker at the top like an inner shadow. Tint it dark and translucent.</summary>
        public static Sprite BarTrack => _barTrack != null ? _barTrack : (_barTrack = CreateBar(gloss: false));

        /// <summary>Glass shine for the top of a panel: white fading to clear downwards, top corners rounded.</summary>
        public static Sprite Sheen => _sheen != null ? _sheen : (_sheen = CreateSheen());

        /// <summary>A small pointed leaf with a central vein, 1 unit long (tint it any colour).</summary>
        public static Sprite Leaf => _leaf != null ? _leaf : (_leaf = CreateLeaf());

        public static void MakeSliced(SpriteRenderer renderer, Vector2 size)
        {
            renderer.drawMode = SpriteDrawMode.Sliced;
            renderer.size = size;
        }

        private static Texture2D NewTexture(int width, int height) =>
            new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };

        private static Sprite CreateShadedBox()
        {
            Texture2D texture = NewTexture(BoxSize, BoxSize);
            var pixels = new Color32[BoxSize * BoxSize];
            float half = BoxSize / 2f;
            for (int y = 0; y < BoxSize; y++)
            {
                for (int x = 0; x < BoxSize; x++)
                {
                    // Signed distance to a rounded rectangle: negative inside.
                    float dx = Mathf.Abs(x + 0.5f - half) - (half - BoxCorner);
                    float dy = Mathf.Abs(y + 0.5f - half) - (half - BoxCorner);
                    float outside = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f);
                    float distance = outside - BoxCorner;
                    float alpha = Mathf.Clamp01(0.5f - distance);

                    float v = y / (BoxSize - 1f);
                    float shade = Mathf.Lerp(0.62f, 1f, Mathf.SmoothStep(0f, 1f, v));
                    if (v > 0.78f && distance < -3f) shade = Mathf.Min(1f, shade + 0.12f); // glint along the top edge
                    if (distance > -2.5f) shade *= 0.72f; // dark rim reads as an outline
                    pixels[y * BoxSize + x] = new Color(shade, shade, shade, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            // Pixels per unit 128 keeps the borders thin (0.1 units) so even the barrel slices cleanly.
            return Sprite.Create(texture, new Rect(0, 0, BoxSize, BoxSize), new Vector2(0.5f, 0.5f), 128f, 0,
                SpriteMeshType.FullRect, new Vector4(BoxCorner, BoxCorner, BoxCorner, BoxCorner));
        }

        private static Sprite CreateShadedBall(int size)
        {
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            float radius = size / 2f;
            var light = new Vector2(-0.35f, 0.45f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f - radius) / radius, (y + 0.5f - radius) / radius);
                    float r = p.magnitude;
                    float alpha = Mathf.Clamp01((1f - r) * radius);
                    float shade = Mathf.Lerp(1.05f, 0.6f, Mathf.Clamp01((p - light).magnitude / 1.6f));
                    if (r > 0.9f) shade *= 0.75f; // rim
                    float highlight = Mathf.Clamp01(1f - (p - light * 0.9f).magnitude / 0.28f);
                    shade = Mathf.Clamp01(shade + highlight * 0.35f);
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreatePanelShadow()
        {
            Texture2D texture = NewTexture(ShadowSize, ShadowSize);
            var pixels = new Color32[ShadowSize * ShadowSize];
            float half = ShadowSize / 2f;
            const float inset = 24f, corner = 14f, blur = 22f;
            for (int y = 0; y < ShadowSize; y++)
            {
                for (int x = 0; x < ShadowSize; x++)
                {
                    float distance = RoundedRectDistance(x, y, half, half - inset, corner);
                    // Gaussian-looking falloff from the panel's edge outwards.
                    float alpha = 1f - Smooth(-blur * 0.35f, blur, distance);
                    pixels[y * ShadowSize + x] = new Color(0f, 0f, 0f, alpha * alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, ShadowSize, ShadowSize), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(ShadowBorder, ShadowBorder, ShadowBorder, ShadowBorder));
        }

        private static Sprite CreateGlassPanel()
        {
            Texture2D texture = NewTexture(GlassSize, GlassSize);
            var pixels = new Color32[GlassSize * GlassSize];
            float half = GlassSize / 2f;
            for (int y = 0; y < GlassSize; y++)
            {
                for (int x = 0; x < GlassSize; x++)
                {
                    float distance = RoundedRectDistance(x, y, half, half, GlassCorner);
                    float alpha = Mathf.Clamp01(0.5f - distance);
                    float v = y / (GlassSize - 1f);
                    float shade = Mathf.Lerp(0.72f, 1f, v);
                    // A bright 1-2 px line just inside the top edge, like light catching a bevel.
                    if (v > 0.5f && distance > -2.5f) shade = Mathf.Min(1.25f, shade + 0.35f * (v - 0.5f) * 2f);
                    // A faint dark line inside the bottom edge, the other side of the bevel.
                    if (v < 0.5f && distance > -2f) shade *= 0.8f;
                    pixels[y * GlassSize + x] = new Color(Mathf.Min(1f, shade), Mathf.Min(1f, shade), Mathf.Min(1f, shade), alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, GlassSize, GlassSize), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(GlassCorner, GlassCorner, GlassCorner, GlassCorner));
        }

        private static Sprite CreateVignette()
        {
            const int size = 256;
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2((x + 0.5f) / size * 2f - 1f, (y + 0.5f) / size * 2f - 1f);
                    // Elliptical, so it follows the screen's shape whatever its aspect ratio.
                    float r = p.magnitude / 1.414f;
                    float alpha = Smooth(0.45f, 1f, r) * 0.55f;
                    pixels[y * size + x] = new Color(0f, 0f, 0.02f, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateBannerFade()
        {
            const int width = 256, height = 4;
            Texture2D texture = NewTexture(width, height);
            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++)
            {
                float u = x / (width - 1f);
                float alpha = Mathf.SmoothStep(0f, 1f, Mathf.Min(u, 1f - u) * 4f);
                for (int y = 0; y < height; y++) pixels[y * width + x] = new Color(1f, 1f, 1f, alpha);
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateHaze()
        {
            const int size = 64;
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                float alpha = 1f - Mathf.SmoothStep(0f, 1f, y / (size - 1f));
                for (int x = 0; x < size; x++) pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), Vector2.zero, size);
        }

        /// <summary>Signed distance from pixel (x, y) to a centred rounded square: negative inside.</summary>
        /// <summary>
        /// 0 at or below <paramref name="edge0"/>, 1 at or above <paramref name="edge1"/>, an S-curve between (like
        /// the shader smoothstep). Not Mathf.SmoothStep, which instead blends between two values by t.
        /// </summary>
        private static float Smooth(float edge0, float edge1, float x)
        {
            float t = Mathf.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        private static float RoundedRectDistance(int x, int y, float centre, float halfSize, float corner)
        {
            float dx = Mathf.Abs(x + 0.5f - centre) - (halfSize - corner);
            float dy = Mathf.Abs(y + 0.5f - centre) - (halfSize - corner);
            return new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude + Mathf.Min(Mathf.Max(dx, dy), 0f) - corner;
        }

        private static Sprite CreateSoftDot(int size)
        {
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            float radius = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = new Vector2(x + 0.5f - radius, y + 0.5f - radius).magnitude / radius;
                    // Smoothstep falloff: dense centre, feathered edge, so overlapping puffs blend into one cloud.
                    float alpha = 1f - Mathf.SmoothStep(0f, 1f, r);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha * alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateRoundedPanel()
        {
            const int size = 64, corner = 16;
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Abs(x + 0.5f - half) - (half - corner);
                    float dy = Mathf.Abs(y + 0.5f - half) - (half - corner);
                    float distance = new Vector2(Mathf.Max(dx, 0f), Mathf.Max(dy, 0f)).magnitude
                                     + Mathf.Min(Mathf.Max(dx, dy), 0f) - corner;
                    pixels[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(0.5f - distance));
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            // 100 pixels per unit matches the canvas default, so a 16 px corner is 16 UI pixels at 1080p.
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(corner, corner, corner, corner));
        }

        private static Sprite CreateRing(int size)
        {
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            float radius = size / 2f;
            const float outer = 0.92f, inner = 0.62f, edge = 0.09f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float r = new Vector2(x + 0.5f - radius, y + 0.5f - radius).magnitude / radius;
                    // Coverage of the band between inner and outer, softened by one pixel at each side.
                    float pixel = 1f / radius;
                    float alpha = Mathf.Clamp01((outer - r) / pixel + 0.5f) * Mathf.Clamp01((r - inner) / pixel + 0.5f);
                    // Bright centre line with darker borders: an outline that stays visible on light and dark.
                    bool border = r > outer - edge || r < inner + edge;
                    float shade = border ? 0.18f : 1f;
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private static Sprite CreateChevron(int size)
        {
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            // Triangle pointing down: tip at the bottom centre, flat top. Distance to its edges gives the
            // anti-aliasing and a dark outline.
            var tip = new Vector2(size / 2f, 4f);
            var left = new Vector2(6f, size - 6f);
            var right = new Vector2(size - 6f, size - 6f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = Mathf.Max(EdgeDistance(p, tip, left), EdgeDistance(p, left, right), EdgeDistance(p, right, tip));
                    float alpha = Mathf.Clamp01(0.5f - d);
                    float shade = d > -7f ? 0.25f : Mathf.Lerp(0.75f, 1f, y / (float)size);
                    pixels[y * size + x] = new Color(shade, shade, shade, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 4f / size), size);
        }

        /// <summary>Signed distance from p to the line a→b; negative on the right-hand side (inside a clockwise triangle).</summary>
        private static float EdgeDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 edge = (b - a).normalized;
            Vector2 normal = new Vector2(-edge.y, edge.x);
            return Vector2.Dot(p - a, normal);
        }

        private const int BarWidth = 64, BarHeight = 32, BarEnd = 16;

        private static Sprite CreateBar(bool gloss)
        {
            Texture2D texture = NewTexture(BarWidth, BarHeight);
            var pixels = new Color32[BarWidth * BarHeight];
            float radius = BarHeight / 2f;
            for (int y = 0; y < BarHeight; y++)
            {
                for (int x = 0; x < BarWidth; x++)
                {
                    // Pill shape: distance to the segment through the middle, minus the radius.
                    float cx = Mathf.Clamp(x + 0.5f, radius, BarWidth - radius);
                    float distance = new Vector2(x + 0.5f - cx, y + 0.5f - radius).magnitude - radius;
                    float alpha = Mathf.Clamp01(0.5f - distance);
                    float v = (y + 0.5f) / BarHeight;
                    float shade, a = alpha;
                    if (gloss)
                    {
                        // Bright upper half with a highlight line, darker underside, light diagonal stripes.
                        shade = Mathf.Lerp(0.68f, 1f, Smooth(0.1f, 0.75f, v));
                        if (v > 0.68f && v < 0.82f) shade = 1f;
                        if (((x + y) / 6) % 2 == 0) shade *= 0.94f;
                    }
                    else
                    {
                        shade = 1f;
                        a = alpha * Mathf.Lerp(0.65f, 1f, v); // denser at the top: an inner shadow
                    }

                    pixels[y * BarWidth + x] = new Color(shade, shade, shade, a);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, BarWidth, BarHeight), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(BarEnd, 0, BarEnd, 0));
        }

        private static Sprite CreateSheen()
        {
            const int size = 64, corner = 16;
            Texture2D texture = NewTexture(size, size);
            var pixels = new Color32[size * size];
            float half = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    // Only the top corners are rounded; the bottom just fades away.
                    float dx = Mathf.Abs(x + 0.5f - half) - (half - corner);
                    float dy = (y + 0.5f) - (size - corner);
                    float distance = dy > 0f && dx > 0f ? new Vector2(dx, dy).magnitude - corner : Mathf.Max(dx, 0f) - corner;
                    float alpha = Mathf.Clamp01(0.5f - distance) * Smooth(0f, 1f, (y + 0.5f) / size);
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
                SpriteMeshType.FullRect, new Vector4(corner, 0, corner, corner));
        }

        private static Sprite CreateLeaf()
        {
            const int width = 64, height = 32;
            Texture2D texture = NewTexture(width, height);
            var pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    // Almond shape: half-width follows a sine along the length, so both ends are pointed.
                    float u = (x + 0.5f) / width, v = (y + 0.5f) / height * 2f - 1f;
                    float halfWidth = Mathf.Sin(u * Mathf.PI) * 0.9f;
                    float edge = (halfWidth - Mathf.Abs(v)) * height * 0.5f;
                    float alpha = Mathf.Clamp01(edge);
                    float shade = Mathf.Lerp(0.8f, 1.05f, (v + 1f) * 0.5f); // lit from above
                    if (Mathf.Abs(v) < 0.08f && u > 0.08f && u < 0.92f) shade *= 0.72f; // the vein
                    pixels[y * width + x] = new Color(Mathf.Min(1f, shade), Mathf.Min(1f, shade), Mathf.Min(1f, shade), alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width);
        }

        private static Sprite CreateCloud()
        {
            const int width = 512, height = 256;
            Texture2D texture = NewTexture(width, height);
            var pixels = new Color32[width * height];
            // A cloud is a few overlapping soft puffs with a flat-ish bottom.
            Vector3[] puffs =
            {
                new Vector3(0.30f, 0.38f, 0.22f), new Vector3(0.50f, 0.52f, 0.30f),
                new Vector3(0.70f, 0.40f, 0.22f), new Vector3(0.42f, 0.32f, 0.20f), new Vector3(0.60f, 0.30f, 0.20f),
            };
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    float u = x / (float)width, v = y / (float)height;
                    float density = 0f;
                    foreach (Vector3 puff in puffs)
                    {
                        float d = new Vector2((u - puff.x) * 2f, v - puff.y).magnitude / puff.z;
                        density = Mathf.Max(density, 1f - d);
                    }

                    float bottomFade = Mathf.Clamp01((v - 0.12f) * 6f);
                    // Fine billows break up the edge so the cloud reads as vapour, not a flat shape.
                    float billow = (Mathf.PerlinNoise(u * 18f, v * 9f) - 0.5f) * 0.35f;
                    float alpha = Mathf.Clamp01((density + billow * 0.4f) * 3f) * bottomFade * 0.9f;
                    float shade = Mathf.Lerp(0.82f, 1f, v * 1.4f) + billow * 0.15f; // shaded underside
                    pixels[y * width + x] = new Color(shade, shade, Mathf.Min(1f, shade + 0.03f), alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), width / 2f);
        }

        private static Sprite CreateFarHills()
        {
            const int width = 1024, height = 256;
            Texture2D texture = NewTexture(width, height);
            texture.wrapMode = TextureWrapMode.Repeat;
            var pixels = new Color32[width * height];
            for (int x = 0; x < width; x++)
            {
                // Whole-number frequencies so the silhouette tiles seamlessly left to right.
                float t = x / (float)width * Mathf.PI * 2f;
                float h = 0.55f + 0.22f * Mathf.Sin(t * 2f + 0.7f) + 0.12f * Mathf.Sin(t * 5f + 2.1f)
                          + 0.06f * Mathf.Sin(t * 11f + 0.3f) + 0.025f * Mathf.Sin(t * 23f + 1.9f)
                          + 0.01f * Mathf.Sin(t * 61f + 0.8f) + 0.005f * Mathf.Sin(t * 137f + 2.4f); // crags and treelines
                float top = h * height;
                for (int y = 0; y < height; y++)
                {
                    float alpha = Mathf.Clamp01(top - y);
                    float shade = Mathf.Lerp(0.88f, 1f, y / top);
                    pixels[y * width + x] = new Color(shade, shade, shade, alpha);
                }
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.zero, width);
        }

        private static Sprite CreateSky()
        {
            const int height = 256;
            Texture2D texture = NewTexture(height, height); // square, so the sprite is 1x1 unit
            var pixels = new Color32[height * height];
            var zenith = new Color(0.22f, 0.42f, 0.75f);
            var middle = new Color(0.45f, 0.66f, 0.90f);
            var horizon = new Color(0.90f, 0.92f, 0.90f);
            for (int y = 0; y < height; y++)
            {
                float v = y / (height - 1f);
                Color c = v < 0.35f
                    ? Color.Lerp(horizon, middle, Mathf.SmoothStep(0f, 1f, v / 0.35f))
                    : Color.Lerp(middle, zenith, Mathf.SmoothStep(0f, 1f, (v - 0.35f) / 0.65f));
                for (int x = 0; x < height; x++) pixels[y * height + x] = c;
            }

            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, height, height), Vector2.zero, height);
        }
    }
}
