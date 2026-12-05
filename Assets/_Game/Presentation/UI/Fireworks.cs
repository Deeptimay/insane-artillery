using System;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Celebration fireworks for the results screen, drawn in the UI so they sit above the dimmed battlefield.
    /// Rockets climb from the bottom corners, leave a spark trail, and burst at their apex into a ring, a full
    /// "flower" or a glittering crackle, in the winner's colour mixed with gold and white. They burst in the open
    /// space beside and above the results panel so they never cover the scores.
    /// </summary>
    /// <remarks>
    /// A fixed pool of Images is reused: nothing is created or destroyed after start-up, however long the screen
    /// stays open. Pure presentation, so it uses Unity's own Random (Core's seeded RNG is for the simulation only).
    /// </remarks>
    public sealed class Fireworks
    {
        private const int PoolSize = 360;
        private const float Gravity = 280f;          // reference pixels per second squared, for sparks
        private const float RocketGravity = 520f;
        private const float Drag = 1.7f;
        private const float FirstLaunch = 0.5f;
        private const float TrailInterval = 1f / 50f;
        private const float BusyPhase = 8f;          // seconds of lively launches; then an occasional one

        private enum Kind { Spark, Glitter, Rocket, Flash }

        private struct Particle
        {
            public bool Alive;
            public Kind Kind;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Age;
            public float Life;
            public float Size;
            public Color Color;
            public float Phase;
        }

        private readonly RectTransform _area;
        private readonly Image[] _images = new Image[PoolSize];
        private readonly RectTransform[] _rects = new RectTransform[PoolSize];
        private readonly Particle[] _particles = new Particle[PoolSize];
        private readonly Color _winner;
        private readonly Action<Audio.FireworkSound, float> _onSound;
        private int _next;
        private float _age;
        private float _launchTimer = FirstLaunch;
        private bool _firstSalvo = true;

        /// <param name="onSound">Plays a firework sound, panned -1 (left) .. 1 (right); may be null.</param>
        public Fireworks(RectTransform parent, Color winner, Action<Audio.FireworkSound, float> onSound)
        {
            _winner = winner;
            _onSound = onSound;
            _area = UiFactory.CreateRect(parent, "Fireworks", Vector2.zero, Vector2.one);
            for (int i = 0; i < PoolSize; i++)
            {
                Image image = UiFactory.CreatePanel(_area, "Spark", Color.white, Vector2.zero, Vector2.zero);
                image.sprite = ProceduralSprites.SoftDot;
                image.enabled = false;
                _images[i] = image;
                _rects[i] = image.rectTransform;
            }
        }

        public void Update(float deltaTime)
        {
            _age += deltaTime;
            Vector2 size = _area.rect.size;

            _launchTimer -= deltaTime;
            if (_launchTimer <= 0f)
            {
                if (_firstSalvo)
                {
                    // Open with a rocket from each side at once.
                    Launch(size, left: true);
                    Launch(size, left: false);
                    _firstSalvo = false;
                }
                else Launch(size, Random.value < 0.5f);

                _launchTimer = _age < BusyPhase ? Random.Range(0.45f, 0.95f) : Random.Range(1.4f, 2.6f);
            }

            for (int i = 0; i < PoolSize; i++)
            {
                if (!_particles[i].Alive) continue;
                Step(ref _particles[i], deltaTime, size);
                Draw(i);
            }
        }

        private void Launch(Vector2 size, bool left)
        {
            // Side margins beside the panel; the panel spans the middle ~58% of the screen.
            float x = left ? Random.Range(0.04f, 0.18f) : Random.Range(0.82f, 0.96f);
            float apex = Random.Range(0.5f, 0.88f) * size.y;
            float rise = apex - 0f;
            // Speed to coast up to exactly the apex height: v = sqrt(2 g h).
            float speed = Mathf.Sqrt(2f * RocketGravity * rise);
            float lean = (left ? 1f : -1f) * Random.Range(10f, 60f); // drift a little inwards, towards the panel
            Spawn(Kind.Rocket, new Vector2(x * size.x, 0f), new Vector2(lean, speed), 10f, Color.white, 10f);
            _onSound?.Invoke(Audio.FireworkSound.Launch, x * 2f - 1f);
        }

        private void Burst(Vector2 at)
        {

            // Colour scheme: mostly the winner's colour, sometimes gold or a two-tone mix.
            float pick = Random.value;
            Color primary = pick < 0.55f ? Bright(_winner) : pick < 0.8f ? new Color(1f, 0.82f, 0.35f) : new Color(0.75f, 0.9f, 1f);
            Color secondary = Random.value < 0.5f ? Color.white : new Color(1f, 0.82f, 0.35f);

            Spawn(Kind.Flash, at, Vector2.zero, 170f, Color.Lerp(primary, Color.white, 0.6f), 0.22f);

            int style = Random.Range(0, 3);
            float pan = _area.rect.width > 0f ? at.x / _area.rect.width * 2f - 1f : 0f;
            _onSound?.Invoke(style == 2 ? Audio.FireworkSound.CrackleBoom : Audio.FireworkSound.Boom, pan);
            int count = style == 0 ? 36 : 46;
            float speed = Random.Range(230f, 320f);
            for (int i = 0; i < count; i++)
            {
                float angle = style == 0
                    ? i * Mathf.PI * 2f / count                    // ring: even spokes, same speed
                    : Random.value * Mathf.PI * 2f;                // flower / crackle: filled
                float v = style == 0 ? speed * Random.Range(0.95f, 1.05f) : speed * Mathf.Sqrt(Random.value);
                Vector2 velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * v;
                Color color = i % 4 == 0 ? secondary : primary;
                Kind kind = style == 2 ? Kind.Glitter : Kind.Spark;
                Spawn(kind, at, velocity, Random.Range(10f, 15f), color, Random.Range(1.1f, 1.7f));
            }
        }

        private void Step(ref Particle p, float dt, Vector2 size)
        {
            p.Age += dt;
            if (p.Kind == Kind.Rocket)
            {
                p.Velocity.y -= RocketGravity * dt;
                p.Position += p.Velocity * dt;
                // Trail: short-lived warm sparks falling off the rocket, at a fixed rate whatever the frame rate.
                p.Phase -= dt;
                while (p.Phase <= 0f)
                {
                    p.Phase += TrailInterval;
                    Vector2 jitter = new Vector2(Random.Range(-25f, 25f), Random.Range(-60f, -10f));
                    Spawn(Kind.Spark, p.Position, jitter, Random.Range(5f, 8f), new Color(1f, 0.75f, 0.4f), Random.Range(0.25f, 0.45f));
                }
                if (p.Velocity.y <= 0f || p.Position.y >= size.y * 0.95f)
                {
                    p.Alive = false;
                    Burst(p.Position);
                }

                return;
            }

            if (p.Age >= p.Life)
            {
                p.Alive = false;
                return;
            }

            p.Velocity *= Mathf.Exp(-Drag * dt);
            p.Velocity.y -= Gravity * dt;
            p.Position += p.Velocity * dt;
        }

        private void Draw(int i)
        {
            ref Particle p = ref _particles[i];
            Image image = _images[i];
            if (!p.Alive)
            {
                image.enabled = false;
                return;
            }

            float t = p.Kind == Kind.Rocket ? 0f : Mathf.Clamp01(p.Age / p.Life);
            float alpha;
            float size = p.Size;
            Color color = p.Color;
            switch (p.Kind)
            {
                case Kind.Flash:
                    alpha = (1f - t) * 0.8f;
                    size *= Mathf.Lerp(0.6f, 1.2f, t);
                    break;
                case Kind.Glitter:
                    // Crackle: each spark flickers on and off as it falls.
                    alpha = (1f - t) * (Mathf.Sin(p.Age * 38f + p.Phase) > -0.2f ? 1f : 0.15f);
                    break;
                default:
                    alpha = Mathf.Pow(1f - t, 1.4f);
                    // Hot white when fresh, cooling into its colour.
                    color = Color.Lerp(Color.white, p.Color, Mathf.Clamp01(t * 3f));
                    size *= Mathf.Lerp(1f, 0.45f, t);
                    break;
            }

            image.color = new Color(color.r, color.g, color.b, alpha);
            _rects[i].anchoredPosition = p.Position;
            _rects[i].sizeDelta = new Vector2(size, size);
        }

        private void Spawn(Kind kind, Vector2 position, Vector2 velocity, float size, Color color, float life)
        {
            // Round-robin through the pool: when it's full, the oldest-started slot is reused, except a rocket
            // still climbing (losing one would lose its whole burst).
            int i = _next;
            for (int tries = 0; tries < PoolSize && _particles[i].Alive && _particles[i].Kind == Kind.Rocket; tries++)
                i = (i + 1) % PoolSize;
            _next = (i + 1) % PoolSize;
            _particles[i] = new Particle
            {
                Alive = true, Kind = kind, Position = position, Velocity = velocity, Size = size, Color = color,
                Life = life, Phase = kind == Kind.Rocket ? 0f : Random.value * 10f,
            };
            _images[i].enabled = true;
            Draw(i);
        }

        /// <summary>Player colours can be dark; fireworks need to glow.</summary>
        private static Color Bright(Color c)
        {
            Color.RGBToHSV(c, out float h, out float s, out float v);
            return Color.HSVToRGB(h, Mathf.Min(s, 0.85f), Mathf.Max(v, 0.95f));
        }
    }
}
