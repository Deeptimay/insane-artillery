using System.Collections.Generic;
using UnityEngine;

namespace Game.Presentation.Audio
{
    /// <summary>
    /// The game's calm score, composed and played by code (an original piece, no audio files): slow swelling
    /// pad chords, a soft low drone, and a few sparse bell-piano notes drifting over them, with a long echo.
    /// No drums, nothing sudden. A bright day version and a lower, hushed night version are crossfaded with
    /// the time of day (see <see cref="MusicPlayer"/>).
    /// </summary>
    /// <remarks>
    /// Notes are MIDI numbers (60 is middle C, +12 an octave up). Everything is computed around a loop: each
    /// chord's fade-out wraps into the start, the melody notes ring across the seam, and the echo is run round
    /// the loop twice, so it repeats without anyone hearing where.
    /// </remarks>
    public static class MusicSynth
    {
        public const int SampleRate = 44100;
        private const float ChordSeconds = 8f;
        private const float Attack = 2.5f;
        private const float Release = 3.5f;

        // Day: open, gently bright major-seventh colours. Night: the same calm, lower and in minor.
        private static readonly int[][] DayChords =
        {
            new[] { 48, 55, 59, 64 }, new[] { 45, 52, 55, 60 }, new[] { 41, 48, 52, 57 },
            new[] { 43, 50, 55, 59 }, new[] { 48, 55, 60, 64 }, new[] { 41, 48, 55, 57 },
        };

        private static readonly int[][] NightChords =
        {
            new[] { 45, 52, 55, 60 }, new[] { 41, 48, 52, 57 }, new[] { 38, 45, 48, 53 },
            new[] { 40, 47, 50, 55 }, new[] { 45, 52, 57, 60 }, new[] { 43, 50, 53, 59 },
        };

        private static readonly int[] DayScale = { 60, 62, 64, 67, 69, 72, 74, 76, 79 };   // C major pentatonic
        private static readonly int[] NightScale = { 57, 60, 62, 64, 67, 69, 72 };          // A minor pentatonic

        /// <summary>The score's samples (mono). Pure maths, so it can be composed on a background thread.</summary>
        public static float[] CalmScore(bool night)
        {
            int[][] chords = night ? NightChords : DayChords;
            int[] scale = night ? NightScale : DayScale;
            float loop = chords.Length * ChordSeconds;
            int count = Mathf.RoundToInt(loop * SampleRate);
            var dry = new float[count];

            // The melody: a note every few seconds, sometimes a pair, wandering step-wise through the scale.
            var random = new System.Random(night ? 2024 : 1987);
            var notes = new List<Vector2>(); // (time, midi)
            int degree = scale.Length / 2;
            for (float t = 1.5f; t < loop - 0.5f; t += 2.2f + (float)random.NextDouble() * 3.4f)
            {
                degree = Mathf.Clamp(degree + random.Next(-2, 3), 0, scale.Length - 1);
                notes.Add(new Vector2(t, scale[degree]));
                if (random.NextDouble() < 0.35)
                {
                    int next = Mathf.Clamp(degree + (random.Next(2) == 0 ? -1 : 1), 0, scale.Length - 1);
                    notes.Add(new Vector2(t + 0.55f, scale[next]));
                }
            }

            float brightness = night ? 0.5f : 1f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float sample = 0f;

                // Pads: every chord, with a slow swell in and a long fade out that overlaps the next one.
                for (int c = 0; c < chords.Length; c++)
                {
                    float local = Mathf.Repeat(t - c * ChordSeconds, loop);
                    float level = local < Attack ? Smooth(local / Attack)
                        : local < ChordSeconds ? 1f
                        : local < ChordSeconds + Release ? 1f - Smooth((local - ChordSeconds) / Release)
                        : 0f;
                    if (level <= 0f) continue;
                    foreach (int note in chords[c]) sample += Pad(Hz(note), t, brightness) * 0.045f * level;
                    // A soft drone an octave under the root, which makes the whole thing feel held and safe.
                    sample += Mathf.Sin(2f * Mathf.PI * Hz(chords[c][0] - 12) * t) * 0.05f * level;
                }

                // A very slow breath in the pad level (about one every 10 seconds), like waves.
                sample *= 0.85f + 0.15f * Mathf.Sin(2f * Mathf.PI * t / (loop / 5f));

                foreach (Vector2 note in notes)
                {
                    float local = Mathf.Repeat(t - note.x, loop);
                    if (local > 4f) continue;
                    sample += Bell(Hz((int)note.y), local, night) * (night ? 0.07f : 0.08f);
                }

                dry[i] = sample;
            }

            // Two echoes, round the loop twice: one short and warm, one long and faint, like a wide valley.
            var wet = (float[])dry.Clone();
            int near = Mathf.RoundToInt(0.62f * SampleRate), far = Mathf.RoundToInt(1.37f * SampleRate);
            for (int pass = 0; pass < 2; pass++)
            {
                float lowPass = 0f;
                for (int i = 0; i < count; i++)
                {
                    float echo = wet[(i - near + count) % count] * 0.34f + wet[(i - far + count) % count] * 0.22f;
                    lowPass += (echo - lowPass) * 0.25f; // each echo duller than the last
                    wet[i] = dry[i] + lowPass;
                }
            }

            for (int i = 0; i < count; i++) wet[i] = (float)System.Math.Tanh(wet[i] * 1.1f);
            return wet;
        }

        private static float Hz(int midi) => 440f * Mathf.Pow(2f, (midi - 69) / 12f);

        private static float Smooth(float x) => x * x * (3f - 2f * x);

        /// <summary>A warm pad: two slightly detuned voices with a little upper harmonic, slowly shimmering.</summary>
        private static float Pad(float f, float t, float brightness)
        {
            float a = Mathf.Sin(2f * Mathf.PI * f * t) + 0.22f * brightness * Mathf.Sin(4f * Mathf.PI * f * t);
            float b = Mathf.Sin(2f * Mathf.PI * f * 1.003f * t + 1f) + 0.18f * brightness * Mathf.Sin(4f * Mathf.PI * f * 0.998f * t);
            return (a + b) * 0.5f;
        }

        /// <summary>
        /// A soft struck note somewhere between a bell and a felt piano: a gentle attack, a few overtones that fade
        /// faster than the fundamental, a long ring. Night notes are rounder (fewer overtones).
        /// </summary>
        private static float Bell(float f, float t, bool night)
        {
            float attack = Mathf.Clamp01(t * 60f);
            float body = Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Exp(-t * 0.9f);
            float second = Mathf.Sin(2f * Mathf.PI * f * 2f * t) * Mathf.Exp(-t * 2.2f) * (night ? 0.15f : 0.3f);
            float shimmer = Mathf.Sin(2f * Mathf.PI * f * 3.01f * t) * Mathf.Exp(-t * 4f) * (night ? 0.04f : 0.12f);
            return attack * (body + second + shimmer);
        }
    }
}
