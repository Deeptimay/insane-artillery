using System.Collections.Generic;
using Game.Presentation.CameraControl;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// Backdrop behind the terrain: sky gradient, sun, moon and stars, clouds and two lit 3D mountain ranges (see
    /// <see cref="MountainRange"/>), the far one hazed towards the sky so it reads as far away. Each layer stands
    /// at a real depth behind the battlefield, so the perspective camera gives true parallax.
    /// </summary>
    /// <remarks>
    /// Each layer is designed in battlefield units (as if at z = 0) and then pushed back to its depth and scaled
    /// up about the full-view camera's eye. From the full view it therefore looks exactly as designed; from
    /// anywhere else perspective takes over. Everything that depends on the time of day and weather is applied by
    /// <see cref="Apply"/>, called every frame by the atmosphere (or once, behind the menus).
    /// </remarks>
    public sealed class SkyView
    {
        public const float SkyDepth = 1600f;
        public const float StarsDepth = 1580f;
        public const float SunDepth = 1500f;
        public const float FarHillsDepth = 260f;
        public const float CloudsDepth = 150f;
        public const float NearHillsDepth = 80f;
        private const int GradientRows = 128;
        private const int StarCount = 150;
        private const float FarHaze = 0.55f;
        private const float NearHaze = 0.22f;
        private static readonly Color SnowColor = new Color(0.93f, 0.95f, 1f);
        private static readonly Color RockGrey = new Color(0.5f, 0.5f, 0.55f);

        private readonly Vector2 _worldSize;
        private readonly Vector2 _eye;
        private readonly float _eyeDepth;
        private readonly Texture2D _gradient;
        private readonly Color32[] _gradientPixels = new Color32[2 * GradientRows];
        private readonly BackdropFollower _sun;
        private readonly BackdropFollower _moon;
        private readonly SpriteRenderer[] _sunParts;
        private readonly float[] _sunAlpha;
        private readonly SpriteRenderer[] _moonParts;
        private readonly float[] _moonAlpha;
        private readonly Transform _starField;
        private readonly SpriteRenderer[] _stars = new SpriteRenderer[StarCount];
        private readonly float[] _starSize = new float[StarCount];
        private readonly float[] _starPhase = new float[StarCount];
        private readonly List<SpriteRenderer> _hazes = new List<SpriteRenderer>();
        private readonly List<float> _hazeAlpha = new List<float>();
        private readonly Renderer _farRange;
        private readonly Renderer _nearRange;
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private readonly Transform[] _cloudItems;
        private readonly SpriteRenderer[] _clouds;
        private readonly float[] _cloudAlpha;
        private readonly float[] _cloudSpeed;
        private readonly float[] _cloudShade;

        private SkyView(Transform parent, Vector2 worldSize, TerrainPalette palette, SurfaceDetail detail, WeatherKind weather)
        {
            _worldSize = worldSize;
            Root = new GameObject("Backdrop");
            Root.transform.SetParent(parent, false);
            OwnedAssets assets = OwnedAssets.On(Root);

            // The full-view camera (see CameraRig): framing the whole map, looking down by Pitch.
            float distance = worldSize.y * 0.52f / Mathf.Tan(CameraRig.FieldOfView * 0.5f * Mathf.Deg2Rad);
            float pitch = CameraRig.Pitch * Mathf.Deg2Rad;
            _eye = new Vector2(worldSize.x / 2f, worldSize.y / 2f + distance * Mathf.Sin(pitch));
            _eyeDepth = distance * Mathf.Cos(pitch);

            // The sky gradient is a tiny texture rewritten as the time of day changes: 2 x 128 pixels, cheap to
            // upload every frame. Its sprite is 1/64 unit wide, so the child is stretched 64 times to make it square.
            _gradient = assets.Add(new Texture2D(2, GradientRows, TextureFormat.RGBA32, false)
            {
                name = "SkyGradient",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            });
            Sprite skySprite = assets.Add(Sprite.Create(_gradient, new Rect(0, 0, 2, GradientRows), Vector2.zero, GradientRows));
            var skyLayer = new GameObject("Sky");
            skyLayer.transform.SetParent(Root.transform, false);
            SpriteRenderer sky = SpriteFactory.CreateRenderer("Gradient", skyLayer.transform, skySprite, Color.white, -100);
            sky.transform.localScale = new Vector3(GradientRows / 2f, 1f, 1f);
            skyLayer.AddComponent<BackdropFollower>().Init(SkyDepth, Vector2.zero, true);

            _starField = CreateStars();

            // The sun: a bright core in a wide glow. The glow grows and reddens near the horizon (see Apply).
            _sun = new GameObject("Sun").AddComponent<BackdropFollower>();
            _sun.transform.SetParent(Root.transform, false);
            _sunParts = new[]
            {
                AddGlow(_sun.transform, 1.73f, Color.white, -98),
                AddGlow(_sun.transform, 0.62f, Color.white, -98),
                AddGlow(_sun.transform, 0.135f, Color.white, -97),
            };
            _sunAlpha = new[] { 0.28f, 0.55f, 1f };
            _sun.Init(SunDepth, new Vector2(0.49f, 0.69f), false);

            _moon = new GameObject("Moon").AddComponent<BackdropFollower>();
            _moon.transform.SetParent(Root.transform, false);
            _moonParts = new[]
            {
                AddGlow(_moon.transform, 0.9f, new Color(0.7f, 0.8f, 1f), -98),
                SpriteFactory.CreateRenderer("Disc", _moon.transform, SkySprites.Moon, Color.white, -97),
            };
            _moonParts[1].transform.localScale = new Vector3(0.11f, 0.11f, 1f);
            _moonAlpha = new[] { 0.3f, 1f };
            _moon.Init(SunDepth, new Vector2(-0.5f, 0.6f), false);

            // Aerial perspective: distant things are paler and bluer because there's more air in between. The far
            // range is hazed more than the near one, and a band of haze sits in front of each range's base.
            bool desert = detail == SurfaceDetail.Sand;
            bool snowy = detail == SurfaceDetail.Snow || weather == WeatherKind.Snow;
            Color sandstone = Color.Lerp(palette.EarthTop, new Color(0.78f, 0.56f, 0.4f), 0.5f);
            Color horizon = new Color(0.90f, 0.92f, 0.90f);

            Transform farHills = Layer("FarHills", FarHillsDepth);
            _farRange = MountainRange.Build(farHills, "FarRange", -worldSize.x, worldSize.x * 3f, new MountainRange.Shape
            {
                PeakHeight = worldSize.y * 0.62f,
                Thickness = 140f,
                Roughness = 0.8f,
                SnowLine = desert ? 2f : snowy ? 0.25f : 0.6f,
                Low = desert ? Color.Lerp(palette.EarthTop, palette.Surface, 0.5f) : Color.Lerp(palette.Surface, RockGrey, 0.35f),
                Rock = desert ? sandstone : Color.Lerp(palette.EarthTop, RockGrey, 0.55f),
                Snow = SnowColor,
                Haze = FarHaze,
                Horizon = horizon,
            }, assets).GetComponent<Renderer>();
            AddHaze(farHills, 0.5f, worldSize.y * 0.3f, -95);

            Transform nearHills = Layer("NearHills", NearHillsDepth);
            _nearRange = MountainRange.Build(nearHills, "NearRange", -worldSize.x, worldSize.x * 3f, new MountainRange.Shape
            {
                PeakHeight = worldSize.y * 0.34f,
                Thickness = 60f,
                Roughness = 0.4f,
                SnowLine = snowy ? 0.4f : 2f,
                Low = Color.Lerp(palette.Surface, Color.black, 0.12f),
                Rock = desert ? sandstone : Color.Lerp(palette.EarthTop, palette.Surface, 0.3f),
                Snow = SnowColor,
                Haze = NearHaze,
                Horizon = horizon,
            }, assets).GetComponent<Renderer>();
            AddHaze(nearHills, 0.28f, worldSize.y * 0.2f, -93);

            // Bad weather brings more, lower, heavier clouds. Placed from a fixed seed: Presentation randomness,
            // never touches the simulation.
            int cloudCount = weather switch
            {
                WeatherKind.Storm => 22,
                WeatherKind.Rain => 17,
                WeatherKind.Snow => 14,
                _ => 9,
            };
            bool overcast = weather != WeatherKind.Clear;
            _cloudItems = new Transform[cloudCount];
            _clouds = new SpriteRenderer[cloudCount];
            _cloudAlpha = new float[cloudCount];
            _cloudSpeed = new float[cloudCount];
            _cloudShade = new float[cloudCount];
            Transform clouds = Layer("Clouds", CloudsDepth);
            var random = new System.Random(worldSize.GetHashCode());
            for (int i = 0; i < cloudCount; i++)
            {
                _clouds[i] = SpriteFactory.CreateRenderer("Cloud", clouds, ProceduralSprites.Cloud, Color.white, -90);
                float x = (i + (float)random.NextDouble() * 0.8f) / cloudCount * worldSize.x * 1.4f - worldSize.x * 0.2f;
                float y = worldSize.y * (overcast ? 0.62f + (float)random.NextDouble() * 0.5f : 0.68f + (float)random.NextDouble() * 0.4f);
                float scale = (overcast ? 9f : 6f) + (float)random.NextDouble() * 8f;
                _clouds[i].transform.localPosition = new Vector3(x, y, 0f);
                _clouds[i].transform.localScale = new Vector3(scale * (random.Next(2) == 0 ? 1f : -1f), scale * (overcast ? 0.8f : 1f), 1f);
                _cloudItems[i] = _clouds[i].transform;
                _cloudAlpha[i] = overcast ? 0.82f + (float)random.NextDouble() * 0.18f : 0.65f + (float)random.NextDouble() * 0.3f;
                _cloudSpeed[i] = 0.6f + (float)random.NextDouble() * 0.8f; // nearer-looking clouds move faster
                _cloudShade[i] = 0.85f + (float)random.NextDouble() * 0.15f; // not all exactly the same white
            }
        }

        public GameObject Root { get; }

        public static SkyView Create(Transform parent, Vector2 worldSize, TerrainPalette palette, SurfaceDetail detail,
            WeatherKind weather = WeatherKind.Clear) =>
            new SkyView(parent, worldSize, palette, detail, weather);

        /// <summary>
        /// Where a point laid out in battlefield units appears when pushed back to <paramref name="depth"/>: in
        /// the full view it lines up exactly with the same point on the battlefield. Birds and lightning use it.
        /// </summary>
        public Vector3 ToDepth(Vector2 design, float depth)
        {
            float k = (_eyeDepth + depth) / _eyeDepth;
            Vector2 at = _eye + (design - _eye) * k;
            return new Vector3(at.x, at.y, depth);
        }

        /// <summary>How much bigger something at <paramref name="depth"/> must be to look its design size.</summary>
        public float ScaleAt(float depth) => (_eyeDepth + depth) / _eyeDepth;

        /// <summary>Drifts the clouds. Parallax needs nothing here: the layers' real depths provide it.</summary>
        /// <param name="wind">The simulation's wind, world units per second squared; positive blows right.</param>
        public void Update(float wind, float deltaTime)
        {
            // A gentle breeze even without wind, so the sky never looks frozen.
            float drift = (Mathf.Abs(wind) < 0.05f ? 0.4f : wind * 0.9f) * deltaTime;
            float left = -_worldSize.x * 0.3f, right = _worldSize.x * 1.3f;
            for (int i = 0; i < _cloudItems.Length; i++)
            {
                Vector3 position = _cloudItems[i].localPosition;
                position.x += drift * _cloudSpeed[i];
                if (position.x > right) position.x = left;
                else if (position.x < left) position.x = right;
                _cloudItems[i].localPosition = position;
            }
        }

        /// <summary>Paints the sky for a moment of the day.</summary>
        /// <param name="flash">0..1: lightning lighting up the sky and the clouds from inside.</param>
        public void Apply(in SkyState state, float flash, float time)
        {
            Color flashColor = new Color(0.85f, 0.88f, 1f);
            Color zenith = Color.Lerp(state.Zenith, flashColor * 0.7f, flash * 0.6f);
            Color middle = Color.Lerp(state.Middle, flashColor * 0.85f, flash * 0.7f);
            Color horizon = Color.Lerp(state.Horizon, flashColor, flash * 0.75f);
            for (int y = 0; y < GradientRows; y++)
            {
                float v = y / (GradientRows - 1f);
                Color c = v < 0.35f
                    ? Color.Lerp(horizon, middle, Mathf.SmoothStep(0f, 1f, v / 0.35f))
                    : Color.Lerp(middle, zenith, Mathf.SmoothStep(0f, 1f, (v - 0.35f) / 0.65f));
                c.a = 1f;
                _gradientPixels[y * 2] = _gradientPixels[y * 2 + 1] = c;
            }

            _gradient.SetPixels32(_gradientPixels);
            _gradient.Apply(false);

            // The sun's glow swells and warms near the horizon, where its light passes through more air.
            _sun.Anchor = state.SunAnchor;
            float low = 1f - Mathf.Clamp01((state.SunAnchor.y + 0.3f) / 0.7f);
            Color glow = Color.Lerp(new Color(1f, 0.93f, 0.75f), new Color(1f, 0.55f, 0.28f), low);
            for (int i = 0; i < _sunParts.Length; i++)
            {
                Color c = i == _sunParts.Length - 1 ? Color.Lerp(new Color(1f, 0.98f, 0.9f), new Color(1f, 0.8f, 0.55f), low) : glow;
                c.a = _sunAlpha[i] * state.SunUp * (i == 0 ? 1f + low * 0.8f : 1f);
                _sunParts[i].color = c;
            }

            _sunParts[0].transform.localScale = Vector3.one * (1.73f * (1f + low * 0.6f));
            _sun.gameObject.SetActive(state.SunUp > 0.001f);

            _moon.Anchor = state.MoonAnchor;
            for (int i = 0; i < _moonParts.Length; i++)
            {
                Color c = _moonParts[i].color;
                c.a = _moonAlpha[i] * state.MoonUp;
                _moonParts[i].color = c;
            }

            _moon.gameObject.SetActive(state.MoonUp > 0.001f);
            ApplyStars(state.Night * (1f - flash), time);

            for (int i = 0; i < _clouds.Length; i++)
            {
                Color c = Color.Lerp(state.CloudTint * _cloudShade[i], Color.white, flash * 0.8f);
                c.a = _cloudAlpha[i];
                _clouds[i].color = c;
            }

            for (int i = 0; i < _hazes.Count; i++)
            {
                Color c = horizon;
                c.a = _hazeAlpha[i];
                _hazes[i].color = c;
            }

            MountainRange.SetHaze(_farRange, FarHaze, horizon, _block);
            MountainRange.SetHaze(_nearRange, NearHaze, horizon, _block);
        }

        /// <summary>A field of stars across the top of the sky, screen-fixed like the gradient.</summary>
        private Transform CreateStars()
        {
            var field = new GameObject("Stars");
            field.transform.SetParent(Root.transform, false);
            var random = new System.Random(_worldSize.GetHashCode() ^ 0x5eed);
            for (int i = 0; i < StarCount; i++)
            {
                // Denser towards the top, where the sky is darkest and least hidden by mountains.
                float y = 1f - Mathf.Pow((float)random.NextDouble(), 1.6f) * 0.62f;
                float x = (float)random.NextDouble();
                float bright = Mathf.Pow((float)random.NextDouble(), 3f); // a few bright ones, many faint
                _stars[i] = SpriteFactory.CreateRenderer("Star", field.transform, ProceduralSprites.SoftDot,
                    Color.Lerp(new Color(0.8f, 0.86f, 1f), new Color(1f, 0.95f, 0.85f), (float)random.NextDouble()), -99);
                _stars[i].transform.localPosition = new Vector3(x, y, 0f);
                _starSize[i] = 0.0025f + bright * 0.006f;
                _starPhase[i] = (float)random.NextDouble() * 50f;
            }

            field.AddComponent<BackdropFollower>().Init(StarsDepth, Vector2.zero, true);
            field.SetActive(false);
            return field.transform;
        }

        private void ApplyStars(float night, float time)
        {
            bool show = night > 0.02f;
            _starField.gameObject.SetActive(show);
            if (!show) return;

            // The field is stretched to the screen's shape, so squeeze each star back to round.
            Camera camera = Camera.main;
            float aspect = camera != null ? Mathf.Max(0.1f, camera.aspect) : 16f / 9f;
            float fade = Mathf.SmoothStep(0f, 1f, night);
            for (int i = 0; i < StarCount; i++)
            {
                float twinkle = 0.65f + 0.35f * Mathf.Sin(time * (1.3f + (i % 5) * 0.7f) + _starPhase[i]);
                float size = _starSize[i];
                _stars[i].transform.localScale = new Vector3(size / aspect, size, 1f);
                Color c = _stars[i].color;
                c.a = fade * twinkle * Mathf.Clamp01(0.35f + size * 120f);
                _stars[i].color = c;
            }
        }

        /// <summary>
        /// A layer at <paramref name="depth"/> whose children are laid out in battlefield units. Scaling by k about
        /// the eye keeps every child on the same line of sight from the full-view camera, so it looks unchanged
        /// from there.
        /// </summary>
        private Transform Layer(string name, float depth)
        {
            float k = ScaleAt(depth);
            Transform layer = new GameObject(name).transform;
            layer.SetParent(Root.transform, false);
            layer.localPosition = new Vector3(_eye.x * (1f - k), _eye.y * (1f - k), depth);
            layer.localScale = new Vector3(k, k, 1f);
            return layer;
        }

        private static SpriteRenderer AddGlow(Transform parent, float diameter, Color color, int order)
        {
            SpriteRenderer glow = SpriteFactory.CreateRenderer("Glow", parent, ProceduralSprites.SoftDot, color, order);
            glow.transform.localScale = new Vector3(diameter, diameter, 1f);
            return glow;
        }

        /// <summary>
        /// A band of haze from the ground up, fading out with height, three map-widths wide, over solid haze below.
        /// Its colour follows the sky's horizon (see Apply).
        /// </summary>
        private void AddHaze(Transform parent, float alpha, float height, int order)
        {
            SpriteRenderer haze = SpriteFactory.CreateRenderer("Haze", parent, ProceduralSprites.Haze, Color.white, order);
            haze.transform.localPosition = new Vector3(-_worldSize.x, -_worldSize.y * 0.05f, 0f);
            haze.transform.localScale = new Vector3(_worldSize.x * 3f, height, 1f);

            // A solid block below, so no gap shows beneath the layer.
            float depth = _worldSize.y * 3f;
            SpriteRenderer filler = SpriteFactory.CreateRenderer("Filler", parent, SpriteFactory.Square, Color.white, order);
            filler.transform.localPosition = new Vector3(_worldSize.x / 2f, -_worldSize.y * 0.05f - depth / 2f, 0f);
            filler.transform.localScale = new Vector3(_worldSize.x * 3f, depth, 1f);

            _hazes.Add(haze);
            _hazeAlpha.Add(alpha);
            _hazes.Add(filler);
            _hazeAlpha.Add(alpha);
        }
    }
}
