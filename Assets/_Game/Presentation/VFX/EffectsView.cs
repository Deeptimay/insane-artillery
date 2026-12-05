using System.Collections.Generic;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Short-lived effects: explosions built from many small particles (flash, fireball, smoke, sparks, dirt),
    /// shell smoke trails, wreck debris, wind streaks and floating damage numbers. Everything is pooled and
    /// animated here in plain code, so no particle assets are needed and nothing is allocated mid-match.
    /// </summary>
    /// <remarks>
    /// A "particle" is just a sprite with a position, velocity, gravity, drag, lifetime and start/end size and
    /// colour. Layering several kinds with different speeds and lifetimes is what makes an explosion read as
    /// real: a fast bright core, a slower fireball, smoke that lingers and drifts, and debris that falls.
    /// Blasts also flash a real light (<see cref="LightFlashes"/>) and throw solid 3D chunks
    /// (<see cref="DebrisChunks"/>) that bounce on the ground's top.
    /// </remarks>
    public sealed class EffectsView
    {
        private sealed class Particle
        {
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public Vector2 Velocity;
            public float Gravity;
            public float Drag;
            public float Wind;
            public float Age;
            public float Life;
            public float StartSize;
            public float EndSize;
            public float Angle;
            public float Spin;
            public Color StartColor;
            public Color EndColor;
            public bool Active;
        }

        private sealed class Label
        {
            public Text Text;
            public Vector2 World;
            public float Age;
        }

        private sealed class Streak
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public float Speed;
        }

        private const float LabelDuration = 1.2f;
        private const int MaxParticles = 700;
        private const int StreakCount = 36;

        private readonly Transform _parent;
        private readonly RectTransform _uiParent;
        private readonly Camera _camera;
        private readonly List<Particle> _particles = new List<Particle>();
        private readonly List<Label> _labels = new List<Label>();
        private readonly Streak[] _streaks = new Streak[StreakCount];
        private readonly LightFlashes _lights;
        private readonly DebrisChunks _chunks;
        private int _nextParticle;

        public EffectsView(Transform parent, RectTransform uiParent, Camera camera)
        {
            _parent = parent;
            _uiParent = uiParent;
            _camera = camera;
            _lights = new LightFlashes(parent);
            _chunks = new DebrisChunks(parent);
        }

        /// <summary>Ground height at a world x, so thrown chunks land on the terrain.</summary>
        public System.Func<float, float> GroundAt
        {
            get => _chunks.GroundAt;
            set => _chunks.GroundAt = value;
        }

        /// <summary>The map's dirt colour: thrown earth and scorched ground match the landscape.</summary>
        public Color DirtColor { get; set; } = new Color(0.45f, 0.33f, 0.22f);

        /// <summary>Current wind (world units per second squared): smoke and streaks drift with it.</summary>
        public float Wind { get; set; }

        private static readonly Color DefaultHot = new Color(1f, 0.85f, 0.4f, 1f);
        private static readonly Color DefaultCool = new Color(0.6f, 0.12f, 0.04f, 0f);

        public void Explosion(Vector2 at, float radius) => Explosion(at, radius, DefaultHot, DefaultCool);

        /// <summary>A blast in a weapon's own colours: <paramref name="hot"/> at the core, cooling to <paramref name="cool"/>.</summary>
        public void Explosion(Vector2 at, float radius, Color hot, Color cool)
        {
            hot.a = 1f;
            cool.a = 0f;

            // Core flash: very bright, very short.
            Emit(ProceduralSprites.SoftDot, at, Vector2.zero, 0f, 0f, 0f, Common.Feel.Lively ? 0.18f : 0.3f, radius * 1.2f, radius * 3.2f,
                Color.Lerp(hot, Color.white, Common.Feel.Lively ? 0.7f : 0.3f), WithAlpha(hot, 0f), 34);

            // Shockwave: a thin ring racing outwards, which sells the force of the blast.
            Shockwave(at, radius, Color.Lerp(hot, Color.white, 0.5f));

            // Fireball: a cluster of hot blobs that burst outwards, slow down and cool from yellow to dark red.
            for (int i = 0; i < 12; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                float speed = radius * Random.Range(1.5f, 4f);
                Emit(ProceduralSprites.SoftDot, at + direction * radius * 0.3f, direction * speed, -2f, 4f, 0f,
                    Random.Range(0.45f, 0.8f), radius * 0.9f, radius * Random.Range(1.4f, 2.1f), hot, cool, 32);
            }

            // Smoke: dark, rises and spreads, drifts with the wind and lingers after the fire is gone.
            for (int i = 0; i < 10; i++)
            {
                Vector2 velocity = new Vector2(Random.Range(-1.5f, 1.5f), Random.Range(1.5f, 4f)) * Mathf.Sqrt(radius);
                Emit(ProceduralSprites.SoftDot, at + Random.insideUnitCircle * radius * 0.5f, velocity, -0.6f, 1.2f, 0.7f,
                    Random.Range(1.6f, 2.8f), radius * 0.8f, radius * Random.Range(2.2f, 3.2f),
                    new Color(0.22f, 0.2f, 0.19f, 0.75f), new Color(0.55f, 0.55f, 0.55f, 0f), 29);
            }

            Sparks(at, 16, radius, hot);
            Dirt(at, 14, radius);

            // The blast lights up the ground and tanks around it, in its own colour.
            _lights.Flash(at, radius * 5f + 4f, 8f + radius * 3f, Color.Lerp(hot, Color.white, 0.2f), 0.45f);
        }

        /// <summary>A tank firing: a quick warm light at the muzzle.</summary>
        public void MuzzleFlash(Vector2 at) => _lights.Flash(at, 7f, 5f, new Color(1f, 0.8f, 0.45f), 0.15f);

        public void Shockwave(Vector2 at, float radius, Color color)
        {
            Emit(ProceduralSprites.Ring, at, Vector2.zero, 0f, 0f, 0f, 0.35f, radius * 0.6f, radius * 4f,
                WithAlpha(color, 0.85f), WithAlpha(color, 0f), 33);
        }

        /// <summary>Paint Bomb: blobs of paint flung out and raining down, in the shooter's colour.</summary>
        public void Splash(Vector2 at, float halfWidth, Color color)
        {
            Color dark = Color.Lerp(color, Color.black, 0.3f);
            Color light = Color.Lerp(color, Color.white, 0.35f);
            for (int i = 0; i < 34; i++)
            {
                float angle = Random.Range(20f, 160f) * Mathf.Deg2Rad;
                var velocity = new Vector2(Mathf.Cos(angle) * Random.Range(4f, 14f), Mathf.Sin(angle) * Random.Range(6f, 18f));
                Color blob = i % 3 == 0 ? dark : i % 3 == 1 ? color : light;
                Emit(ProceduralSprites.ShadedBall, at, velocity, 30f, 0.2f, 0f, Random.Range(0.7f, 1.3f),
                    Random.Range(0.35f, 0.8f), 0.2f, blob, WithAlpha(blob, 0.7f), 31);
            }

            // A splat flash along the painted strip.
            for (int i = 0; i < 8; i++)
            {
                var spot = new Vector2(at.x + Random.Range(-halfWidth, halfWidth), at.y + Random.Range(-0.5f, 0.8f));
                Emit(ProceduralSprites.SoftDot, spot, Vector2.zero, 0f, 0f, 0f, 0.5f, 1f, 2.6f,
                    WithAlpha(light, 0.8f), WithAlpha(color, 0f), 30);
            }

            Shockwave(at, 2f, light);
        }

        /// <summary>Blink: a collapsing ring and sparkles where the tank vanishes, a bursting ring where it appears.</summary>
        public void Warp(Vector2 from, Vector2 to, Color color)
        {
            Color bright = Color.Lerp(color, Color.white, 0.5f);
            Emit(ProceduralSprites.Ring, from, Vector2.zero, 0f, 0f, 0f, 0.4f, 6f, 0.3f, WithAlpha(bright, 0.9f), WithAlpha(bright, 0f), 33);
            Emit(ProceduralSprites.Ring, to, Vector2.zero, 0f, 0f, 0f, 0.45f, 0.5f, 7f, WithAlpha(bright, 0.95f), WithAlpha(bright, 0f), 33);
            Emit(ProceduralSprites.SoftDot, to, Vector2.zero, 0f, 0f, 0f, 0.3f, 5f, 1f, WithAlpha(Color.white, 0.9f), WithAlpha(bright, 0f), 34);
            for (int i = 0; i < 18; i++)
            {
                Vector2 direction = Random.insideUnitCircle.normalized;
                Emit(ProceduralSprites.SoftDot, from + direction * 2f, -direction * Random.Range(2f, 5f), 0f, 1f, 0f,
                    Random.Range(0.3f, 0.6f), 0.4f, 0.05f, WithAlpha(bright, 1f), WithAlpha(color, 0f), 33);
                Emit(ProceduralSprites.SoftDot, to, direction * Random.Range(4f, 11f), 0f, 2f, 0f,
                    Random.Range(0.4f, 0.8f), 0.45f, 0.05f, WithAlpha(bright, 1f), WithAlpha(color, 0f), 33);
            }
        }

        /// <summary>Echo: rings pulsing outwards, like sound bouncing back.</summary>
        public void EchoRipple(Vector2 at, Color color)
        {
            for (int i = 0; i < 3; i++)
                Emit(ProceduralSprites.Ring, at, Vector2.zero, 0f, 0f, 0f, 0.6f + i * 0.25f, 0.5f, 5f + i * 3f,
                    WithAlpha(color, 0.8f - i * 0.2f), WithAlpha(color, 0f), 33);
        }

        /// <summary>Drill: a fountain of earth where it bores in (small) or erupts (big).</summary>
        public void Geyser(Vector2 at, float strength)
        {
            Color dark = Color.Lerp(DirtColor, Color.black, 0.3f);
            int count = Mathf.RoundToInt(10 * strength);
            for (int i = 0; i < count; i++)
            {
                var velocity = new Vector2(Random.Range(-3f, 3f), Random.Range(10f, 22f)) * Mathf.Sqrt(strength);
                Color color = i % 2 == 0 ? DirtColor : dark;
                Emit(SpriteFactory.Square, at, velocity, 32f, 0.3f, 0f, Random.Range(0.8f, 1.4f), Random.Range(0.25f, 0.55f), 0.2f,
                    color, WithAlpha(color, 0.6f), 27, Random.Range(-540f, 540f));
            }
        }

        /// <summary>One puff of a shell's trail in its weapon's style; call several times a second per shell.</summary>
        public void ShellTrail(Vector2 at, Vector2 velocity, Color color, TrailKind kind)
        {
            switch (kind)
            {
                case TrailKind.Sparkle:
                    Emit(ProceduralSprites.SoftDot, at + Random.insideUnitCircle * 0.4f, Random.insideUnitCircle * 1.5f,
                        0f, 1f, 0f, Random.Range(0.3f, 0.6f), Random.Range(0.3f, 0.55f), 0.05f,
                        WithAlpha(Color.Lerp(color, Color.white, 0.4f), 1f), WithAlpha(color, 0f), 22);
                    break;
                case TrailKind.Drips:
                    Emit(ProceduralSprites.ShadedBall, at, velocity * 0.15f + new Vector2(0f, -1f), 22f, 0.2f, 0f,
                        Random.Range(0.5f, 0.8f), Random.Range(0.25f, 0.4f), 0.15f, WithAlpha(color, 1f), WithAlpha(color, 0.5f), 22);
                    break;
                case TrailKind.Rings:
                    Emit(ProceduralSprites.Ring, at, Vector2.zero, 0f, 0f, 0f, 0.5f, 0.3f, 2.4f,
                        WithAlpha(color, 0.6f), WithAlpha(color, 0f), 18);
                    break;
                case TrailKind.Embers:
                    Emit(ProceduralSprites.SoftDot, at, new Vector2(0f, 0.3f), 0f, 0.5f, 0.6f, 1.1f, 0.4f, 1.5f,
                        color, WithAlpha(color, 0f), 18);
                    Emit(ProceduralSprites.SoftDot, at, Random.insideUnitCircle * 2f, 6f, 1f, 0f, 0.4f, 0.25f, 0.05f,
                        new Color(1f, 0.8f, 0.35f, 1f), new Color(1f, 0.3f, 0.05f, 0f), 22);
                    break;
                default:
                    Emit(ProceduralSprites.SoftDot, at, new Vector2(0f, 0.3f), 0f, 0.5f, 0.6f, 1.1f, 0.35f, 1.3f,
                        color, WithAlpha(color, 0f), 18);
                    break;
            }
        }

        /// <summary>A tank being destroyed: a much bigger blast plus burning debris in the tank's colour.</summary>
        public void BigExplosion(Vector2 at)
        {
            Explosion(at, 5f);
            _lights.Flash(at, 30f, 22f, new Color(1f, 0.7f, 0.35f), 0.9f); // a longer, wider glow on top
        }

        public void Debris(Vector2 at, Color color)
        {
            // Plates of hull and track, tumbling in 3D, bouncing and lying on the ground for a few seconds.
            Color dark = Color.Lerp(color, Color.black, 0.35f);
            Color burnt = new Color(0.16f, 0.14f, 0.13f);
            for (int i = 0; i < 12; i++)
            {
                var velocity = new Vector2(Random.Range(-12f, 12f), Random.Range(10f, 24f));
                Color piece = i % 3 == 0 ? dark : i % 4 == 1 ? burnt : color;
                _chunks.Throw(at, velocity, piece, Random.Range(0.35f, 0.75f), Random.Range(3.5f, 5f), false);
            }
        }

        public void Mound(Vector2 at, float radius)
        {
            Dirt(at, 22, radius * 0.8f);
            for (int i = 0; i < 6; i++)
            {
                Vector2 velocity = new Vector2(Random.Range(-2f, 2f), Random.Range(0.5f, 2f));
                Emit(ProceduralSprites.SoftDot, at + Random.insideUnitCircle * radius * 0.5f, velocity, 0f, 1f, 0.5f,
                    Random.Range(1f, 1.6f), radius * 0.6f, radius * 1.8f,
                    WithAlpha(Color.Lerp(DirtColor, Color.white, 0.4f), 0.6f), WithAlpha(Color.Lerp(DirtColor, Color.white, 0.6f), 0f), 29);
            }
        }

        /// <summary>A bounce: a little dust kicked up from the ground.</summary>
        public void Puff(Vector2 at)
        {
            Dirt(at, 5, 1f);
            for (int i = 0; i < 4; i++)
                Emit(ProceduralSprites.SoftDot, at, new Vector2(Random.Range(-2f, 2f), Random.Range(0.5f, 2f)), 0f, 2f, 0.4f,
                    0.7f, 0.5f, 2f, WithAlpha(Color.Lerp(DirtColor, Color.white, 0.5f), 0.6f), new Color(1f, 1f, 1f, 0f), 29);
        }

        /// <summary>A shell splitting into fragments.</summary>
        public void Pop(Vector2 at)
        {
            Emit(ProceduralSprites.SoftDot, at, Vector2.zero, 0f, 0f, 0f, 0.25f, 0.8f, 3f,
                new Color(0.9f, 1f, 0.6f, 1f), new Color(0.8f, 1f, 0.5f, 0f), 33);
            Sparks(at, 10, 1f);
        }

        public void DamageNumber(Vector2 at, int amount, Color color)
        {
            Text text = UiFactory.CreateText(_uiParent, "Damage", 46, TextAnchor.MiddleCenter, Vector2.zero, Vector2.zero);
            text.rectTransform.sizeDelta = new Vector2(220, 70);
            text.fontStyle = FontStyle.Bold;
            text.text = "-" + amount;
            text.color = color;
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(2f, -2f);
            _labels.Add(new Label { Text = text, World = at + new Vector2(0f, 2f) });
        }

        public void Update(float deltaTime)
        {
            _lights.Update(deltaTime);
            _chunks.Update(deltaTime);
            foreach (Particle particle in _particles)
            {
                if (!particle.Active) continue;
                particle.Age += deltaTime;
                float t = particle.Age / particle.Life;
                if (t >= 1f)
                {
                    particle.Active = false;
                    particle.Renderer.gameObject.SetActive(false);
                    continue;
                }

                // Drag slows particles exponentially (frame-rate independent); wind pushes light ones sideways.
                particle.Velocity *= Mathf.Exp(-particle.Drag * deltaTime);
                particle.Velocity += new Vector2(Wind * particle.Wind, -particle.Gravity) * deltaTime;
                particle.Position += particle.Velocity * deltaTime;
                particle.Angle += particle.Spin * deltaTime;

                Transform transform = particle.Renderer.transform;
                transform.localPosition = particle.Position;
                transform.localRotation = Quaternion.Euler(0f, 0f, particle.Angle);
                float eased = 1f - (1f - t) * (1f - t);
                float size = Mathf.Lerp(particle.StartSize, particle.EndSize, eased);
                transform.localScale = new Vector3(size, size, 1f);
                particle.Renderer.color = Color.Lerp(particle.StartColor, particle.EndColor, t);
            }

            for (int i = _labels.Count - 1; i >= 0; i--)
            {
                Label label = _labels[i];
                label.Age += deltaTime;
                float t = label.Age / LabelDuration;
                if (t >= 1f)
                {
                    Object.Destroy(label.Text.gameObject);
                    _labels.RemoveAt(i);
                    continue;
                }

                Vector3 screen = _camera.WorldToScreenPoint(label.World + new Vector2(0f, t * 3f));
                label.Text.rectTransform.position = screen;
                // Pop in larger, settle, then fade: reads as an impact rather than a static label.
                float pop = t < 0.12f ? Mathf.Lerp(1.6f, 1f, t / 0.12f) : 1f;
                label.Text.rectTransform.localScale = new Vector3(pop, pop, 1f);
                Color color = label.Text.color;
                color.a = 1f - t * t;
                label.Text.color = color;
            }
        }

        /// <summary>
        /// Faint streaks blowing across the view in the wind's direction; more and faster with stronger wind,
        /// none without wind. Call once per frame after the camera has moved.
        /// </summary>
        public void UpdateWindStreaks(float maxWind, float deltaTime)
        {
            float strength = maxWind > 0f ? Mathf.Clamp01(Mathf.Abs(Wind) / maxWind) : 0f;
            float halfHeight = CameraControl.CameraRig.HalfHeightAt(_camera);
            float halfWidth = halfHeight * _camera.aspect;
            Vector2 centre = CameraControl.CameraRig.CentreAt(_camera);

            for (int i = 0; i < StreakCount; i++)
            {
                Streak streak = _streaks[i] ?? (_streaks[i] = CreateStreak(centre, halfWidth, halfHeight));
                bool visible = i < Mathf.CeilToInt(strength * StreakCount);
                streak.Renderer.enabled = visible && strength > 0.02f;
                if (!streak.Renderer.enabled) continue;

                float direction = Mathf.Sign(Wind);
                streak.Position.x += direction * streak.Speed * (3f + strength * 14f) * deltaTime;
                streak.Position.y -= 0.6f * deltaTime;

                // Wrap around the visible area, so streaks are always on screen whatever the camera does.
                if (streak.Position.x > centre.x + halfWidth + 2f) streak.Position.x = centre.x - halfWidth - 2f;
                if (streak.Position.x < centre.x - halfWidth - 2f) streak.Position.x = centre.x + halfWidth + 2f;
                if (streak.Position.y < centre.y - halfHeight || streak.Position.y > centre.y + halfHeight)
                    streak.Position.y = Random.Range(centre.y - halfHeight, centre.y + halfHeight);

                streak.Transform.localPosition = streak.Position;
                float length = 0.6f + strength * 2.2f;
                streak.Transform.localScale = new Vector3(length * streak.Speed, 0.07f, 1f);
                streak.Renderer.color = new Color(1f, 1f, 1f, 0.12f + strength * 0.22f);
            }
        }

        public void Clear()
        {
            foreach (Label label in _labels) Object.Destroy(label.Text.gameObject);
            _labels.Clear();
        }

        private void Sparks(Vector2 at, int count, float radius) => Sparks(at, count, radius, new Color(1f, 0.95f, 0.6f, 1f));

        private void Sparks(Vector2 at, int count, float radius, Color tint)
        {
            Color start = Color.Lerp(tint, Color.white, 0.5f);
            start.a = 1f;
            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(15f, 165f) * Mathf.Deg2Rad;
                var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(10f, 22f) * Mathf.Sqrt(radius / 2f);
                Emit(ProceduralSprites.SoftDot, at, velocity, 30f, 1f, 0f, Random.Range(0.35f, 0.8f), 0.45f, 0.1f,
                    start, WithAlpha(tint, 0f), 33);
            }
        }

        private void Dirt(Vector2 at, int count, float radius)
        {
            Color dark = Color.Lerp(DirtColor, Color.black, 0.3f);
            for (int i = 0; i < count; i++)
            {
                float angle = Random.Range(30f, 150f) * Mathf.Deg2Rad;
                var velocity = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * Random.Range(7f, 18f) * Mathf.Sqrt(radius / 2f);
                Color color = i % 2 == 0 ? DirtColor : dark;
                // Every third piece is a solid clod that lands on the ground's top; the rest are fast flat specks.
                if (i % 3 == 0)
                    _chunks.Throw(at, velocity * 0.8f, color, Random.Range(0.25f, 0.45f) * Mathf.Sqrt(radius / 2f),
                        Random.Range(1.8f, 2.6f), true);
                else
                    Emit(SpriteFactory.Square, at, velocity, 32f, 0.4f, 0f, Random.Range(0.7f, 1.3f), Random.Range(0.25f, 0.5f), 0.2f,
                        color, WithAlpha(color, 0.6f), 27, Random.Range(-540f, 540f));
            }
        }

        private void Emit(Sprite sprite, Vector2 position, Vector2 velocity, float gravity, float drag, float wind, float life,
            float startSize, float endSize, Color startColor, Color endColor, int order, float spin = 0f)
        {
            Particle particle = NextParticle();
            particle.Renderer.sprite = sprite;
            particle.Renderer.sortingOrder = order;
            particle.Renderer.color = startColor;
            particle.Position = position;
            particle.Velocity = velocity;
            particle.Gravity = gravity;
            particle.Drag = drag;
            particle.Wind = wind;
            particle.Age = 0f;
            particle.Life = life;
            particle.StartSize = startSize;
            particle.EndSize = endSize;
            particle.StartColor = startColor;
            particle.EndColor = endColor;
            particle.Angle = Random.Range(0f, 360f);
            particle.Spin = spin;
            particle.Active = true;

            Transform transform = particle.Renderer.transform;
            transform.localPosition = position;
            transform.localScale = new Vector3(startSize, startSize, 1f);
            particle.Renderer.gameObject.SetActive(true);
        }

        /// <summary>A free particle, or (when all are busy) the oldest one is recycled: effects never stall.</summary>
        private Particle NextParticle()
        {
            if (_particles.Count < MaxParticles)
            {
                foreach (Particle candidate in _particles)
                    if (!candidate.Active) return candidate;

                var created = new Particle
                {
                    Renderer = SpriteFactory.CreateRenderer("Particle", _parent, ProceduralSprites.SoftDot, Color.white, 30),
                };
                _particles.Add(created);
                return created;
            }

            Particle reused = _particles[_nextParticle];
            _nextParticle = (_nextParticle + 1) % _particles.Count;
            return reused;
        }

        private Streak CreateStreak(Vector2 centre, float halfWidth, float halfHeight)
        {
            SpriteRenderer renderer = SpriteFactory.CreateRenderer("WindStreak", _parent, ProceduralSprites.SoftDot, Color.clear, 35);
            return new Streak
            {
                Transform = renderer.transform,
                Renderer = renderer,
                Position = centre + new Vector2(Random.Range(-halfWidth, halfWidth), Random.Range(-halfHeight, halfHeight)),
                Speed = Random.Range(0.6f, 1.4f),
            };
        }

        private static Color WithAlpha(Color color, float alpha) => new Color(color.r, color.g, color.b, alpha);
    }
}
