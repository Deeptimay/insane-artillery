using System;
using UnityEngine;

namespace Game.Presentation.Audio
{
    /// <summary>
    /// Builds simple placeholder sounds from maths at startup, so there's audio feedback before real
    /// sound design exists. Replace each clip with an asset later; callers won't change.
    /// </summary>
    public static class SfxSynth
    {
        private const int SampleRate = 44100;

        public static AudioClip Fire() => Make("Fire", 0.22f, (t, n) =>
            Square(Mathf.Lerp(260f, 70f, t / 0.22f), t) * 0.35f * Decay(t, 12f) + n * 0.4f * Decay(t, 25f));

        public static AudioClip Explosion(float seconds) => Make("Explosion", seconds, LowNoise(seconds, 0.9f));

        public static AudioClip Destroyed() => Make("Destroyed", 1.4f, (t, n) =>
            LowNoise(1.4f, 1f)(t, n) + Mathf.Sin(2f * Mathf.PI * 48f * t) * 0.5f * Decay(t, 2.5f));

        public static AudioClip Bounce() => Make("Bounce", 0.1f, (t, n) => Mathf.Sin(2f * Mathf.PI * 520f * t) * 0.5f * Decay(t, 40f));

        public static AudioClip Split() => Make("Split", 0.18f, (t, n) =>
            Mathf.Sin(2f * Mathf.PI * Mathf.Lerp(400f, 1400f, t / 0.18f) * t) * 0.35f * Decay(t, 10f));

        public static AudioClip Mound() => Make("Mound", 0.5f, (t, n) => LowNoise(0.5f, 0.5f)(t, n) * 0.8f);

        public static AudioClip TurnStart() => Make("Turn", 0.2f, (t, n) =>
            Mathf.Sin(2f * Mathf.PI * (t < 0.09f ? 660f : 880f) * t) * 0.25f * Decay(t % 0.1f, 20f));

        public static AudioClip Click() => Make("Click", 0.04f, (t, n) => Mathf.Sin(2f * Mathf.PI * 1200f * t) * 0.2f * Decay(t, 80f));

        public static AudioClip Confirm() => Make("Confirm", 0.12f, (t, n) =>
            Mathf.Sin(2f * Mathf.PI * (t < 0.05f ? 700f : 1050f) * t) * 0.25f * Decay(t, 15f));

        private static float Decay(float t, float rate) => Mathf.Exp(-t * rate);

        private static float Square(float frequency, float t) => Mathf.Sin(2f * Mathf.PI * frequency * t) >= 0f ? 1f : -1f;

        /// <summary>Rumbling noise: white noise smoothed by a one-pole low-pass filter, fading out.</summary>
        private static Func<float, float, float> LowNoise(float seconds, float volume)
        {
            float filtered = 0f;
            return (t, n) =>
            {
                filtered += (n - filtered) * 0.08f;
                return filtered * 4f * volume * Decay(t, 4f / seconds);
            };
        }

        /// <param name="sample">Given time in seconds and a fresh white-noise value in [-1, 1].</param>
        private static AudioClip Make(string name, float seconds, Func<float, float, float> sample)
        {
            int count = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[count];
            var random = new System.Random(name.GetHashCode());
            for (int i = 0; i < count; i++)
            {
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                data[i] = Mathf.Clamp(sample(i / (float)SampleRate, noise), -1f, 1f);
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
