using UnityEngine;

namespace Game.Presentation.Terrain
{
    /// <summary>
    /// The sky over a day: given a time (0 midnight, 0.25 sunrise, 0.5 noon, 0.75 sunset), the sky colours, the
    /// sun or moon's place in the sky and the light it casts. Weather then greys and dims that.
    /// </summary>
    /// <remarks>
    /// Colours come from hand-picked keyframes blended in between; the sun and moon move along arcs. The single
    /// scene light follows the sun by day and the moon by night. It's dimmest at the moment it swaps, so the
    /// jump in shadow direction is hard to see.
    /// </remarks>
    public static class TimeOfDay
    {
        public const float Sunrise = 0.25f;
        public const float Noon = 0.5f;
        public const float Sunset = 0.75f;

        private struct Key
        {
            public float Time;
            public SkyState State;
        }

        private static readonly Key[] Keys =
        {
            K(0.00f, Night()),
            K(0.20f, Sky(C(0.05f, 0.07f, 0.20f), C(0.20f, 0.20f, 0.36f), C(0.62f, 0.45f, 0.48f), C(0.60f, 0.65f, 0.95f), 0.22f,
                C(0.25f, 0.26f, 0.38f), C(0.22f, 0.20f, 0.26f), C(0.10f, 0.09f, 0.10f), C(0.64f, 0.62f, 0.76f), C(0.62f, 0.50f, 0.60f), 0.65f)),
            K(0.27f, Sky(C(0.22f, 0.33f, 0.62f), C(0.62f, 0.55f, 0.62f), C(1.00f, 0.70f, 0.45f), C(1.00f, 0.72f, 0.48f), 0.75f,
                C(0.45f, 0.45f, 0.52f), C(0.45f, 0.38f, 0.33f), C(0.22f, 0.18f, 0.15f), C(0.95f, 0.85f, 0.78f), C(1.00f, 0.82f, 0.72f), 0f)),
            K(0.36f, Sky(C(0.22f, 0.42f, 0.75f), C(0.47f, 0.67f, 0.90f), C(0.88f, 0.92f, 0.93f), C(1.00f, 0.93f, 0.82f), 0.95f,
                C(0.50f, 0.56f, 0.64f), C(0.43f, 0.44f, 0.45f), C(0.26f, 0.23f, 0.20f), C(1.00f, 0.98f, 0.95f), C(1f, 1f, 1f), 0f)),
            K(0.50f, Sky(C(0.22f, 0.42f, 0.75f), C(0.45f, 0.66f, 0.90f), C(0.90f, 0.92f, 0.90f), C(1.00f, 0.95f, 0.86f), 1f,
                C(0.50f, 0.56f, 0.64f), C(0.43f, 0.44f, 0.45f), C(0.26f, 0.23f, 0.20f), C(1f, 1f, 1f), C(1f, 1f, 1f), 0f)),
            K(0.64f, Sky(C(0.24f, 0.42f, 0.74f), C(0.50f, 0.66f, 0.86f), C(0.95f, 0.90f, 0.80f), C(1.00f, 0.90f, 0.76f), 0.95f,
                C(0.50f, 0.54f, 0.60f), C(0.46f, 0.44f, 0.42f), C(0.27f, 0.23f, 0.19f), C(1.00f, 0.97f, 0.92f), C(1.00f, 0.97f, 0.92f), 0f)),
            K(0.73f, Sky(C(0.20f, 0.24f, 0.50f), C(0.66f, 0.45f, 0.50f), C(1.00f, 0.55f, 0.28f), C(1.00f, 0.55f, 0.30f), 0.75f,
                C(0.42f, 0.38f, 0.48f), C(0.48f, 0.34f, 0.28f), C(0.22f, 0.15f, 0.12f), C(1.00f, 0.82f, 0.68f), C(1.00f, 0.66f, 0.50f), 0f)),
            K(0.80f, Sky(C(0.06f, 0.07f, 0.20f), C(0.25f, 0.18f, 0.34f), C(0.55f, 0.30f, 0.35f), C(0.65f, 0.65f, 0.95f), 0.22f,
                C(0.24f, 0.22f, 0.36f), C(0.20f, 0.16f, 0.22f), C(0.08f, 0.07f, 0.09f), C(0.62f, 0.58f, 0.74f), C(0.55f, 0.40f, 0.50f), 0.7f)),
            K(0.88f, Night()),
            K(1.00f, Night()),
        };

        /// <param name="time">Time of day, 0..1 (wraps).</param>
        public static SkyState Evaluate(float time, WeatherKind weather)
        {
            time = Mathf.Repeat(time, 1f);
            int next = 1;
            while (next < Keys.Length - 1 && Keys[next].Time < time) next++;
            Key a = Keys[next - 1], b = Keys[next];
            float t = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a.Time, b.Time, time));
            SkyState state = SkyState.Lerp(a.State, b.State, t);

            // The sun crosses from the left at sunrise to the right at sunset; the moon does the same by night.
            float sunProgress = (time - Sunrise) / (Sunset - Sunrise);
            float moonProgress = Mathf.Repeat(time - Sunset, 1f) / (1f - (Sunset - Sunrise));
            state.SunAnchor = Arc(sunProgress, out float sunHeight);
            state.MoonAnchor = Arc(moonProgress, out float moonHeight);
            state.SunUp = Mathf.Clamp01(sunHeight * 3f);
            state.MoonUp = Mathf.Clamp01(moonHeight * 3f);
            bool day = sunProgress >= 0f && sunProgress <= 1f;
            state.LightRotation = LightFrom(day ? sunProgress : moonProgress, day ? sunHeight : moonHeight);

            ApplyWeather(ref state, weather);
            return state;
        }

        /// <summary>A position on a low arc across the screen: just below the mountain tops at either end.</summary>
        private static Vector2 Arc(float progress, out float height)
        {
            float p = Mathf.Clamp01(progress);
            height = progress < 0f || progress > 1f ? 0f : Mathf.Sin(Mathf.PI * p);
            return new Vector2(Mathf.Lerp(-0.92f, 0.92f, p), -0.3f + 1.0f * height);
        }

        /// <summary>
        /// The light shines from where the sun (or moon) is drawn: from the left in the morning, the right in the
        /// evening, low and raking near the horizon so the shadows stretch out.
        /// </summary>
        private static Quaternion LightFrom(float progress, float height)
        {
            float pitch = 7f + 48f * height;
            float yaw = Mathf.Lerp(65f, -65f, Mathf.Clamp01(progress));
            return Quaternion.Euler(pitch, yaw, 0f);
        }

        /// <summary>Clouds cover the sky: the light greys out and dims, more so in a storm.</summary>
        private static void ApplyWeather(ref SkyState s, WeatherKind weather)
        {
            if (weather == WeatherKind.Clear) return;
            float cover = weather == WeatherKind.Storm ? 0.82f : weather == WeatherKind.Rain ? 0.66f : 0.5f;
            Color overcast = weather == WeatherKind.Snow ? C(0.84f, 0.87f, 0.92f) : weather == WeatherKind.Storm ? C(0.42f, 0.45f, 0.52f) : C(0.56f, 0.6f, 0.66f);
            s.Zenith = Overcast(s.Zenith, overcast * 0.8f, cover);
            s.Middle = Overcast(s.Middle, overcast * 0.9f, cover);
            s.Horizon = Overcast(s.Horizon, overcast, cover);
            s.LightIntensity *= 1f - cover * 0.55f;
            s.LightColor = Color.Lerp(s.LightColor, C(0.85f, 0.88f, 0.95f), cover * 0.6f);
            s.SpriteTint = Color.Lerp(s.SpriteTint, s.SpriteTint * C(0.86f, 0.89f, 0.95f), cover);
            s.CloudTint = Color.Lerp(s.CloudTint, Brightness(s.CloudTint) * (weather == WeatherKind.Storm ? C(0.42f, 0.44f, 0.5f) : C(0.7f, 0.72f, 0.78f)), cover);
            s.SunUp *= 1f - cover;
            s.MoonUp *= 1f - cover;
            s.Night *= 1f - cover * 0.8f; // stars hide behind the clouds, though bats and fireflies still come out
        }

        /// <summary>Towards a flat grey, but keeping how bright that part of the sky was (night stays dark).</summary>
        private static Color Overcast(Color sky, Color grey, float cover) =>
            Color.Lerp(sky, grey * Mathf.Clamp(Brightness(sky) * 1.25f, 0.08f, 1f), cover);

        private static float Brightness(Color c) => Mathf.Clamp01(0.3f * c.r + 0.55f * c.g + 0.15f * c.b);

        private static SkyState Night() => Sky(C(0.02f, 0.03f, 0.09f), C(0.05f, 0.08f, 0.18f), C(0.13f, 0.17f, 0.30f),
            C(0.62f, 0.72f, 1.00f), 0.5f, C(0.17f, 0.21f, 0.34f), C(0.12f, 0.14f, 0.22f), C(0.06f, 0.06f, 0.09f),
            C(0.55f, 0.6f, 0.78f), C(0.30f, 0.34f, 0.46f), 1f);

        private static SkyState Sky(Color zenith, Color middle, Color horizon, Color light, float intensity,
            Color ambientSky, Color ambientEquator, Color ambientGround, Color spriteTint, Color cloudTint, float night) =>
            new SkyState
            {
                Zenith = zenith, Middle = middle, Horizon = horizon,
                LightColor = light, LightIntensity = intensity,
                AmbientSky = ambientSky, AmbientEquator = ambientEquator, AmbientGround = ambientGround,
                SpriteTint = spriteTint, CloudTint = cloudTint, Night = night,
                LightRotation = Quaternion.identity,
            };

        private static Key K(float time, SkyState state) => new Key { Time = time, State = state };

        private static Color C(float r, float g, float b) => new Color(r, g, b, 1f);
    }
}
