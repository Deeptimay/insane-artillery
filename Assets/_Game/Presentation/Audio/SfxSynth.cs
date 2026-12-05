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

        /// <summary>
        /// A tank gun firing: the sharp crack of the muzzle blast, a deep thump with falling pitch, a burst of
        /// low roar and a rolling tail, plus a faint metallic clank from the breech.
        /// </summary>
        /// <remarks>
        /// Every sound here is built from the same few layers: high-passed noise for cracks (noise minus its
        /// smoothed self leaves only the fizz), low-passed noise for roar and rumble (smoothing removes the
        /// fizz), and sines for thumps and metal. Pitch sweeps add up the phase a sample at a time so they glide
        /// smoothly. Each closure keeps its filters' memory between samples, which is what makes them filters.
        /// </remarks>
        public static AudioClip Fire()
        {
            float crackLow = 0f, low = 0f, lower = 0f, thump = 0f;
            return Make("Fire", 1.3f, (t, n) =>
            {
                crackLow += (n - crackLow) * 0.25f;
                float crack = (n - crackLow) * Decay(t, 55f) * 1.1f;
                thump += 2f * Mathf.PI * Mathf.Lerp(150f, 42f, Mathf.Clamp01(t * 9f)) / SampleRate;
                float boom = Mathf.Sin(thump) * Decay(t, 7f) * Mathf.Clamp01(t * 400f);
                low += (n - low) * 0.1f;
                float roar = low * 2.6f * Decay(t, 6f);
                lower += (low - lower) * 0.04f;
                float tail = lower * 9f * Decay(t, 2.2f) * Mathf.Clamp01(t * 20f);
                float clank = (Mathf.Sin(2f * Mathf.PI * 1750f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * 2630f * t)) * 0.07f * Decay(t, 35f);
                return Saturate((crack + boom + roar + tail + clank) * 0.85f);
            });
        }

        /// <summary>A shell bursting: crack, thump, roar and rumble, and dirt pattering down after; longer when big.</summary>
        public static AudioClip Explosion(bool big) =>
            Make(big ? "BigExplosion" : "Explosion", big ? 2.2f : 1.2f, Blast(big, big ? 11 : 12));

        /// <summary>
        /// A tank destroyed: a big blast, its ammunition cooking off a moment later, and the clang of armour
        /// plates ringing as they're torn loose.
        /// </summary>
        public static AudioClip Destroyed()
        {
            Func<float, float, float> blast = Blast(true, 21);
            Func<float, float, float> cookOff = Blast(false, 22);
            float[] partials = { 310f, 523f, 811f, 1187f, 1690f };
            float[] decays = { 2.5f, 3f, 4f, 5f, 7f };
            return Make("Destroyed", 2.8f, (t, n) =>
            {
                float sum = blast(t, n);
                if (t > 0.38f) sum += cookOff(t - 0.38f, n) * 0.65f;
                if (t > 0.05f)
                {
                    float c = t - 0.05f;
                    for (int i = 0; i < partials.Length; i++)
                        sum += Mathf.Sin(2f * Mathf.PI * partials[i] * c) * Decay(c, decays[i]) * (0.12f - i * 0.018f);
                }

                return Saturate(sum * 0.85f);
            });
        }

        /// <summary>A shell skipping off the ground: a dull thud with a little metallic ping.</summary>
        public static AudioClip Bounce()
        {
            float low = 0f, thump = 0f;
            return Make("Bounce", 0.35f, (t, n) =>
            {
                thump += 2f * Mathf.PI * Mathf.Lerp(170f, 80f, Mathf.Clamp01(t * 12f)) / SampleRate;
                low += (n - low) * 0.12f;
                float thud = Mathf.Sin(thump) * 0.7f * Decay(t, 18f) + low * 1.6f * Decay(t, 25f);
                float ping = (Mathf.Sin(2f * Mathf.PI * 960f * t) + 0.5f * Mathf.Sin(2f * Mathf.PI * 1530f * t)) * 0.1f * Decay(t, 28f);
                return Saturate(thud + ping);
            });
        }

        /// <summary>A shell splitting into bomblets: a sharp pop and a rush of air as they scatter.</summary>
        public static AudioClip Split()
        {
            float crackLow = 0f, band = 0f, bandLow = 0f, thump = 0f;
            return Make("Split", 0.4f, (t, n) =>
            {
                crackLow += (n - crackLow) * 0.3f;
                float pop = (n - crackLow) * 0.8f * Decay(t, 60f);
                thump += 2f * Mathf.PI * Mathf.Lerp(320f, 120f, Mathf.Clamp01(t * 10f)) / SampleRate;
                float body = Mathf.Sin(thump) * 0.45f * Decay(t, 22f);
                // Whoosh: noise filtered to a middle band that slides upward.
                band += (n - band) * Mathf.Lerp(0.05f, 0.3f, t / 0.4f);
                bandLow += (band - bandLow) * 0.05f;
                float whoosh = (band - bandLow) * 1.2f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.4f));
                return Saturate(pop + body + whoosh);
            });
        }

        /// <summary>Earth heaving up: a deep shove, a rumble and the hiss of loose dirt.</summary>
        public static AudioClip Mound()
        {
            float low = 0f, lower = 0f, hissLow = 0f, thump = 0f;
            return Make("Mound", 0.9f, (t, n) =>
            {
                thump += 2f * Mathf.PI * Mathf.Lerp(90f, 50f, Mathf.Clamp01(t * 4f)) / SampleRate;
                float shove = Mathf.Sin(thump) * 0.6f * Decay(t, 7f) * Mathf.Clamp01(t * 60f);
                low += (n - low) * 0.06f;
                lower += (low - lower) * 0.05f;
                float rumble = lower * 14f * Decay(t, 4f) * Mathf.Clamp01(t * 30f);
                hissLow += (n - hissLow) * 0.4f;
                float hiss = (n - hissLow) * 0.12f * Decay(t, 6f) * Mathf.Clamp01(t * 15f);
                return Saturate(shove + rumble + hiss);
            });
        }

        /// <summary>The layers of a blast, as a sample function with its own filter memory (one per clip).</summary>
        private static Func<float, float, float> Blast(bool big, int seed)
        {
            float crackLow = 0f, low = 0f, lower = 0f, thump = 0f, pop = 0f;
            var random = new System.Random(seed);
            return (t, n) =>
            {
                crackLow += (n - crackLow) * 0.3f;
                float crack = (n - crackLow) * 0.9f * Decay(t, 40f);
                thump += 2f * Mathf.PI * Mathf.Lerp(big ? 110f : 150f, big ? 30f : 45f, Mathf.Clamp01(t * 5f)) / SampleRate;
                float boom = Mathf.Sin(thump) * Decay(t, big ? 3.5f : 6f) * (big ? 1f : 0.8f) * Mathf.Clamp01(t * 400f);
                low += (n - low) * 0.07f;
                float roar = low * 3f * Decay(t, big ? 2.2f : 4f) * Mathf.Clamp01(t * 300f);
                lower += (low - lower) * 0.03f;
                float rumble = lower * 10f * Decay(t, big ? 1.2f : 2.5f) * Mathf.Clamp01(t * 10f);
                // Debris: clods and stones landing, sparse then fading.
                float density = Mathf.Clamp01((t - 0.15f) * 4f) * Decay(t, 3f);
                if (random.NextDouble() < 0.002 * density * (big ? 2.0 : 1.0)) pop = 0.4f + (float)random.NextDouble() * 0.4f;
                float debris = n * pop * 0.35f;
                pop *= 0.99f;
                return Saturate((crack + boom + roar + rumble + debris) * 0.8f);
            };
        }

        /// <summary>Gentle limiting: loud peaks round off smoothly instead of clipping harshly.</summary>
        private static float Saturate(float x) => (float)Math.Tanh(x);

        /// <summary>Whose turn: two soft wooden notes, a rising fifth, like a marimba.</summary>
        public static AudioClip TurnStart() => Make("Turn", 1.2f, (t, n) =>
            Mallet(523.25f, t) * 0.32f + Mallet(783.99f, t - 0.16f) * 0.28f);

        /// <summary>Moving through a menu: a tiny, soft wooden tick.</summary>
        public static AudioClip Click() => Make("Click", 0.12f, (t, n) => Mallet(1046.5f, t) * 0.12f);

        /// <summary>Choosing something: three soft notes stepping up, unhurried.</summary>
        public static AudioClip Confirm() => Make("Confirm", 1.1f, (t, n) =>
            Mallet(659.25f, t) * 0.22f + Mallet(783.99f, t - 0.09f) * 0.2f + Mallet(1046.5f, t - 0.18f) * 0.18f);

        /// <summary>
        /// A beaten tank settling (the calm version of its destruction): a soft, deep thump and a low bell that
        /// fades out, closer to a gong at rest than a blast.
        /// </summary>
        public static AudioClip Settle()
        {
            float low = 0f, thump = 0f;
            return Make("Settle", 3f, (t, n) =>
            {
                thump += 2f * Mathf.PI * Mathf.Lerp(80f, 48f, Mathf.Clamp01(t * 3f)) / SampleRate;
                float body = Mathf.Sin(thump) * 0.6f * Decay(t, 3.5f) * Mathf.Clamp01(t * 80f);
                low += (n - low) * 0.03f;
                float air = low * 3f * Decay(t, 2.5f) * Mathf.Clamp01(t * 20f);
                float bell = Mallet(146.83f, t - 0.1f) * 0.3f + Mallet(220f, t - 0.1f) * 0.12f;
                return Saturate(body + air + bell);
            });
        }

        /// <summary>A wind chime note for the results' lanterns, one of a pentatonic set so any two sound kind together.</summary>
        public static AudioClip Chime(int index)
        {
            float[] notes = { 783.99f, 880f, 1046.5f, 1174.66f, 1318.51f };
            float f = notes[index % notes.Length];
            return Make("Chime" + index, 3f, (t, n) =>
                (Mathf.Sin(2f * Mathf.PI * f * t) * Decay(t, 1.2f)
                 + 0.35f * Mathf.Sin(2f * Mathf.PI * f * 2.76f * t) * Decay(t, 3f)) * 0.18f * Mathf.Clamp01(t * 300f));
        }

        /// <summary>A soft mallet on a wooden bar: quick gentle attack, warm fundamental, a faint overtone.</summary>
        private static float Mallet(float f, float t)
        {
            if (t < 0f) return 0f;
            float attack = Mathf.Clamp01(t * 250f);
            return attack * (Mathf.Sin(2f * Mathf.PI * f * t) * Decay(t, 4.5f) + 0.25f * Mathf.Sin(2f * Mathf.PI * f * 4f * t) * Decay(t, 14f));
        }

        /// <summary>
        /// Thunder: a sharp crack, then a long rolling rumble that swells and fades a few times as the sound
        /// arrives from different parts of the bolt.
        /// </summary>
        public static AudioClip Thunder()
        {
            float crack = 0f, low = 0f, lower = 0f;
            return Make("Thunder", 4.5f, (t, n) =>
            {
                crack += (n - crack) * 0.5f;
                low += (n - low) * 0.035f;
                lower += (low - lower) * 0.03f;
                float roll = 0.55f + 0.45f * Mathf.Sin(t * 5.3f) * Mathf.Sin(t * 2.1f + 1f);
                float rumble = lower * 26f * roll * Mathf.Clamp01(t * 6f) * Decay(t, 0.75f);
                return crack * 0.9f * Decay(t, 22f) + rumble;
            });
        }

        /// <summary>Steady rain: soft hiss with a patter of drops. Loops without a seam (it's noise).</summary>
        public static AudioClip RainLoop()
        {
            float hiss = 0f;
            return Make("Rain", 3f, (t, n) =>
            {
                hiss += (n - hiss) * 0.3f;
                float patter = n > 0.997f ? 0.6f : 0f; // occasional louder single drops
                return hiss * 0.35f + patter * n;
            }, loopFade: true);
        }

        /// <summary>
        /// Crickets at night: bursts of a high trill, two insects slightly out of step. The pattern repeats
        /// exactly every two seconds, so the loop has no seam.
        /// </summary>
        public static AudioClip CricketLoop() => Make("Crickets", 2f, (t, n) =>
        {
            float a = Trill(t, 4400f, 0f), b = Trill(t, 4950f, 0.37f) * 0.6f;
            return (a + b) * 0.12f;
        }, oneShot: false);

        public const int BirdCallKinds = 4;

        /// <summary>
        /// A bird's call, one of several kinds: a sparrow-like double cheep, a falling two-note whistle, a quick
        /// trill and a liquid warble.
        /// </summary>
        /// <remarks>
        /// Bird song is mostly pure tones that glide quickly in pitch, so each call is built from "syllables":
        /// a sine whose frequency sweeps from one pitch to another (with optional vibrato), shaped by a soft
        /// envelope, plus a touch of its octave for brightness. The phase is accumulated sample by sample, which
        /// keeps the sweeps smooth (multiplying a changing frequency by time would make them squeal).
        /// </remarks>
        public static AudioClip BirdCall(int kind)
        {
            // start, length, from Hz, to Hz, vibrato Hz, vibrato depth Hz, loudness
            float[][] syllables;
            switch (kind)
            {
                case 0: // cheep-cheep
                    syllables = new[] { S(0f, 0.065f, 5600f, 3500f, 0f, 0f, 1f), S(0.1f, 0.06f, 5300f, 3400f, 0f, 0f, 0.85f) };
                    break;
                case 1: // tee-oo
                    syllables = new[] { S(0f, 0.2f, 3300f, 3450f, 7f, 60f, 0.8f), S(0.24f, 0.22f, 3100f, 2300f, 0f, 0f, 0.9f) };
                    break;
                case 2: // trill: quick repeated notes, fading
                    syllables = new float[8][];
                    for (int i = 0; i < syllables.Length; i++)
                        syllables[i] = S(i * 0.045f, 0.03f, 4600f, 3900f, 0f, 0f, 1f - i * 0.08f);
                    break;
                default: // warble: one note rolling rapidly up and down
                    syllables = new[] { S(0f, 0.42f, 2900f, 3500f, 26f, 450f, 0.8f), S(0.46f, 0.09f, 4200f, 3600f, 0f, 0f, 0.6f) };
                    break;
            }

            float length = 0f;
            foreach (float[] syllable in syllables) length = Mathf.Max(length, syllable[0] + syllable[1]);
            float phase = 0f;
            return Make("BirdCall" + kind, length + 0.05f, (t, n) =>
            {
                foreach (float[] syl in syllables)
                {
                    float local = t - syl[0];
                    if (local < 0f || local > syl[1]) continue;
                    float x = local / syl[1];
                    float pitch = Mathf.Lerp(syl[2], syl[3], x * x * (3f - 2f * x)) + syl[5] * Mathf.Sin(2f * Mathf.PI * syl[4] * local);
                    phase += 2f * Mathf.PI * pitch / SampleRate;
                    float envelope = Mathf.Pow(Mathf.Sin(Mathf.PI * x), 0.6f) * syl[6];
                    return (Mathf.Sin(phase) + 0.18f * Mathf.Sin(phase * 2f) + n * 0.02f) * envelope * 0.3f;
                }

                return 0f;
            });
        }

        private static float[] S(float start, float length, float from, float to, float vibratoRate, float vibratoDepth, float loudness) =>
            new[] { start, length, from, to, vibratoRate, vibratoDepth, loudness };

        /// <summary>
        /// Distant birdsong for the background of a fine day: a few different birds' phrases (warbles, whistles,
        /// trills) scattered through eight seconds, soft and slightly echoey. Loops cleanly.
        /// </summary>
        public static AudioClip BirdsongLoop()
        {
            // Each phrase: start time, base pitch, kind (0 warble, 1 two-note whistle, 2 trill), loudness.
            Vector4[] phrases =
            {
                new Vector4(0.3f, 3600f, 0f, 0.5f), new Vector4(1.4f, 2400f, 1f, 0.6f), new Vector4(2.2f, 5200f, 2f, 0.35f),
                new Vector4(3.5f, 4100f, 0f, 0.4f), new Vector4(4.4f, 2600f, 1f, 0.45f), new Vector4(5.6f, 3300f, 2f, 0.3f),
                new Vector4(6.3f, 4600f, 0f, 0.5f), new Vector4(7.1f, 2200f, 1f, 0.35f),
            };

            var echo = new float[(int)(0.09f * SampleRate)];
            int index = 0;
            return Make("Birdsong", 8f, (t, n) =>
            {
                float sum = 0f;
                foreach (Vector4 p in phrases) sum += Phrase(t - p.x, p.y, (int)p.z) * p.w;
                // A soft echo makes it sound like it's coming across open country rather than from a speaker.
                float delayed = echo[index];
                echo[index] = sum + delayed * 0.35f;
                index = (index + 1) % echo.Length;
                return (sum + delayed * 0.4f) * 0.14f;
            }, loopFade: true);
        }

        /// <summary>A bat's squeak: a fast, very high downward sweep, twice.</summary>
        public static AudioClip BatSqueak() => Make("Bat", 0.16f, (t, n) =>
        {
            float local = Mathf.Repeat(t, 0.07f);
            float pitch = Mathf.Lerp(9000f, 6000f, local / 0.035f);
            float gate = local < 0.035f ? Mathf.Sin(Mathf.PI * local / 0.035f) : 0f;
            return Mathf.Sin(2f * Mathf.PI * pitch * local) * gate * 0.18f;
        });

        private static float Phrase(float t, float pitch, int kind)
        {
            if (t < 0f || t > 0.7f) return 0f;
            switch (kind)
            {
                case 0: // warble: pitch wobbling quickly, in a swelling then fading note
                {
                    float wobble = pitch * (1f + 0.12f * Mathf.Sin(t * 70f));
                    return Mathf.Sin(2f * Mathf.PI * wobble * t) * Mathf.Sin(Mathf.PI * t / 0.7f);
                }
                case 1: // whistle: a long note then a higher short one
                {
                    float f = t < 0.35f ? pitch : pitch * 1.33f;
                    float local = t < 0.35f ? t / 0.35f : (t - 0.4f) / 0.2f;
                    if (local < 0f || local > 1f) return 0f;
                    return Mathf.Sin(2f * Mathf.PI * f * t) * Mathf.Sin(Mathf.PI * local);
                }
                default: // trill: rapid repeated notes, getting faster
                {
                    float pulse = Mathf.Repeat(t * (14f + t * 10f), 1f);
                    return Mathf.Sin(2f * Mathf.PI * pitch * t) * Mathf.Sin(Mathf.PI * pulse) * (1f - t / 0.7f);
                }
            }
        }

        /// <summary>A rocket climbing: a rising whistle over a soft rush of air, fading as it goes up.</summary>
        public static AudioClip FireworkWhistle()
        {
            float hiss = 0f, phase = 0f;
            return Make("FireworkWhistle", 1.1f, (t, n) =>
            {
                float pitch = 1100f + 1600f * Mathf.Pow(t / 1.1f, 0.8f) + 25f * Mathf.Sin(t * 70f);
                phase += 2f * Mathf.PI * pitch / SampleRate; // accumulated, so the rising pitch glides without clicks
                hiss += (n - hiss) * 0.5f;
                float envelope = Mathf.Clamp01(t * 12f) * (1f - t / 1.1f);
                return (Mathf.Sin(phase) * 0.22f + (n - hiss) * 0.12f) * envelope;
            });
        }

        /// <summary>
        /// A firework bursting: a deep thump, a rolling boom and its echo off distant hills; the crackle kind adds
        /// a shower of sharp pops as the glittering stars burn out.
        /// </summary>
        public static AudioClip FireworkBoom(bool crackle)
        {
            const float seconds = 3.2f;
            float low = 0f, thumpPhase = 0f, pop = 0f;
            var echo = new float[(int)(0.38f * SampleRate)];
            int index = 0;
            var random = new System.Random(crackle ? 77 : 78);
            return Make(crackle ? "FireworkCrackle" : "FireworkBoom", seconds, (t, n) =>
            {
                // Thump: a low sine dropping in pitch, very short.
                thumpPhase += 2f * Mathf.PI * Mathf.Lerp(95f, 42f, Mathf.Clamp01(t * 6f)) / SampleRate;
                float thump = Mathf.Sin(thumpPhase) * Decay(t, 9f) * 0.9f;
                // Boom: low-passed noise with a fast attack and a long tail.
                low += (n - low) * 0.06f;
                float boom = low * 3.2f * Mathf.Clamp01(t * 200f) * Decay(t, 2.6f);
                float dry = thump + boom;

                if (crackle && t > 0.3f)
                {
                    // Pops start sparse, build to a shower and die away, like the stars burning out.
                    float density = Mathf.Clamp01((t - 0.3f) * 2f) * Decay(t - 0.3f, 1.4f);
                    if (random.NextDouble() < 0.0025 * density) pop = 0.5f + (float)random.NextDouble() * 0.5f;
                    dry += n * pop * 0.55f;
                    pop *= 0.982f;
                }

                // A single soft echo, as if from hills across the valley.
                float delayed = echo[index];
                echo[index] = dry;
                index = (index + 1) % echo.Length;
                return dry + delayed * 0.28f;
            });
        }

        /// <summary>Four chirps then a rest, every half second (so a 2 s clip loops cleanly).</summary>
        private static float Trill(float t, float pitch, float offset)
        {
            float cycle = Mathf.Repeat(t + offset, 0.5f);
            if (cycle > 0.2f) return 0f;
            float pulse = Mathf.Repeat(cycle, 0.05f) / 0.05f;
            return Mathf.Sin(2f * Mathf.PI * pitch * t) * Mathf.Sin(Mathf.PI * pulse);
        }

        private static float Decay(float t, float rate) => Mathf.Exp(-t * rate);

        /// <param name="sample">Given time in seconds and a fresh white-noise value in [-1, 1].</param>
        /// <param name="loopFade">Cross-fade the last tenth into the start, so a looping clip has no click.</param>
        /// <param name="oneShot">Fade the last few milliseconds to silence, so a sound cut at its end can't click.</param>
        private static AudioClip Make(string name, float seconds, Func<float, float, float> sample, bool loopFade = false,
            bool oneShot = true)
        {
            int count = Mathf.CeilToInt(seconds * SampleRate);
            var data = new float[count];
            var random = new System.Random(name.GetHashCode());
            for (int i = 0; i < count; i++)
            {
                float noise = (float)(random.NextDouble() * 2.0 - 1.0);
                float t = i / (float)SampleRate;
                float tail = oneShot && !loopFade ? Mathf.Clamp01((seconds - t) / 0.04f) : 1f;
                data[i] = Mathf.Clamp(sample(t, noise), -1f, 1f) * tail;
            }

            if (loopFade)
            {
                int fade = count / 10;
                for (int i = 0; i < fade; i++)
                {
                    float w = i / (float)fade;
                    data[i] = data[i] * w + data[count - fade + i] * (1f - w);
                }

                Array.Resize(ref data, count - fade);
                count -= fade;
            }

            AudioClip clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
