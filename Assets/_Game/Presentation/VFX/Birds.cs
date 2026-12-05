using System.Collections.Generic;
using Game.Presentation.Audio;
using Game.Presentation.Common;
using Game.Presentation.Terrain;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Life in the sky: flocks of birds crossing the backdrop by day (geese in a V that flap steadily and glide,
    /// small birds in loose bounding groups) and bats flitting about at night. A big blast startles birds up
    /// from the battlefield. Pure decoration with its own randomness; it never touches the simulation.
    /// </summary>
    /// <remarks>
    /// Birds fly in the backdrop's design space (battlefield units, pushed back to a depth with
    /// <see cref="SkyView.ToDepth"/>), so they get the same perspective and parallax as the mountains, and the
    /// mountains hide them when they fly behind.
    /// </remarks>
    public sealed class Birds
    {
        private const int MaxBirds = 48;
        private static readonly int[] FlapCycle = { 0, 1, 2, 3, 2, 1 };

        private enum Kind { Goose, Songbird, Bat, Startled }

        private sealed class Bird
        {
            public SpriteRenderer Renderer;
            public Kind Kind;
            public Vector2 Position;  // design units
            public Vector2 Velocity;
            public float Depth;
            public float Size;
            public float Flap;        // wing-beat phase, in frames
            public float FlapRate;    // frames per second
            public float Glide;       // seconds left of a glide, wings held still
            public float Seed;
            public float Age;
            public bool Alive;
        }

        private readonly SkyView _sky;
        private readonly Vector2 _world;
        private readonly SfxPlayer _sfx;
        private readonly List<Bird> _birds = new List<Bird>();
        private float _nextFlock;
        private float _nextCall;
        private float _startleCooldown;

        public Birds(Transform parent, SkyView sky, Vector2 worldSize, SfxPlayer sfx)
        {
            _sky = sky;
            _world = worldSize;
            _sfx = sfx;
            var root = new GameObject("Birds").transform;
            root.SetParent(parent, false);
            for (int i = 0; i < MaxBirds; i++)
            {
                SpriteRenderer renderer = SpriteFactory.CreateRenderer("Bird", root, SkySprites.Bird(0), Color.black, -85);
                renderer.gameObject.SetActive(false);
                _birds.Add(new Bird { Renderer = renderer });
            }

            _nextFlock = Random.Range(2f, 6f); // the first flock comes soon, so the sky feels alive straight away
        }

        /// <summary>How many birds or bats are in the air: the ambience uses it to swell the birdsong.</summary>
        public int Flying { get; private set; }

        /// <param name="calm">0 no flying (heavy weather) .. 1 fair weather.</param>
        public void Update(in SkyState sky, float calm, float wind, float deltaTime)
        {
            _startleCooldown -= deltaTime;
            _nextFlock -= deltaTime;
            if (_nextFlock <= 0f)
            {
                // Birds by day, bats by night; around dusk either. Fewer in poor weather.
                _nextFlock = Random.Range(7f, 18f) / Mathf.Max(0.25f, calm);
                if (Random.value < calm)
                {
                    if (Random.value < sky.Night) SpawnBats();
                    else if (Random.value < 0.4f) SpawnGeese();
                    else SpawnSongbirds();
                }
            }

            Flying = 0;
            foreach (Bird bird in _birds)
            {
                if (!bird.Alive) continue;
                Flying++;
                bird.Age += deltaTime;
                Move(bird, wind, deltaTime);

                // Gone once well off the side or top of the map, or after a long time (a bat still circling).
                bool away = bird.Position.x < -_world.x * 0.45f || bird.Position.x > _world.x * 1.45f
                            || bird.Position.y > _world.y * 2.2f || bird.Age > 60f;
                if (away)
                {
                    Flying--;
                    bird.Alive = false;
                    bird.Renderer.gameObject.SetActive(false);
                    continue;
                }

                Draw(bird, sky);
            }

            // Now and then one of them calls, from where it is.
            _nextCall -= deltaTime;
            if (_nextCall <= 0f && Flying > 0 && _sfx != null)
            {
                Bird caller = AnyFlying();
                Vector3 at = _sky.ToDepth(caller.Position, caller.Depth);
                if (caller.Kind == Kind.Bat) _sfx.BatSqueak(0.3f, at);
                else _sfx.Chirp(caller.Kind == Kind.Goose ? 0.25f : 0.3f, at);
                _nextCall = Random.Range(1.2f, 4f);
            }
        }

        /// <summary>
        /// A blast sends birds up from the battlefield nearby, fleeing upwards and away from it (bats at night).
        /// </summary>
        public void Startle(Vector2 at, float radius, float night)
        {
            if (_startleCooldown > 0f || Random.value > 0.55f) return;
            _startleCooldown = 6f;
            bool bats = night > 0.6f;
            int count = Random.Range(4, 9);
            for (int i = 0; i < count; i++)
            {
                Bird bird = Take();
                if (bird == null) break;
                float side = Random.value < 0.5f ? -1f : 1f;
                bird.Kind = bats ? Kind.Bat : Kind.Startled;
                bird.Position = at + new Vector2(side * Random.Range(radius * 1.5f, radius * 4f + 6f), Random.Range(1f, 4f));
                bird.Velocity = new Vector2(side * Random.Range(7f, 12f), Random.Range(8f, 13f));
                bird.Depth = Random.Range(3f, 12f);
                bird.Size = bats ? Random.Range(0.8f, 1.1f) : Random.Range(0.7f, 1f);
                bird.FlapRate = Random.Range(20f, 26f);
            }

            // Alarm calls as they scatter, from where the blast was.
            if (_sfx != null)
            {
                var from = new Vector3(at.x, at.y, 5f);
                if (bats) _sfx.BatSqueak(0.5f, from);
                else _sfx.Chirp(0.5f, from);
            }
        }

        private void SpawnGeese()
        {
            // A V formation: a leader and two trailing lines, all flapping slowly and almost in step.
            int count = Random.Range(5, 10);
            float direction = Random.value < 0.5f ? 1f : -1f;
            var lead = new Vector2(direction > 0f ? -_world.x * 0.35f : _world.x * 1.35f, _world.y * Random.Range(0.7f, 0.9f));
            float depth = Random.Range(40f, 70f);
            float speed = _world.x / Random.Range(22f, 30f);
            for (int i = 0; i < count; i++)
            {
                Bird bird = Take();
                if (bird == null) return;
                int rank = (i + 1) / 2;
                float wing = i % 2 == 0 ? 1f : -1f;
                bird.Kind = Kind.Goose;
                bird.Position = lead + new Vector2(-direction * rank * 2.2f, wing * rank * 1.3f);
                bird.Velocity = new Vector2(direction * speed, Random.Range(-0.2f, 0.2f));
                bird.Depth = depth + rank * 0.5f;
                bird.Size = Random.Range(1.6f, 1.9f);
                bird.FlapRate = Random.Range(9f, 10f);
                bird.Flap = rank * 0.8f; // the beat ripples back along the lines
            }
        }

        private void SpawnSongbirds()
        {
            int count = Random.Range(3, 8);
            float direction = Random.value < 0.5f ? 1f : -1f;
            var centre = new Vector2(direction > 0f ? -_world.x * 0.3f : _world.x * 1.3f, _world.y * Random.Range(0.45f, 0.85f));
            float depth = Random.Range(18f, 45f);
            for (int i = 0; i < count; i++)
            {
                Bird bird = Take();
                if (bird == null) return;
                bird.Kind = Kind.Songbird;
                bird.Position = centre + Random.insideUnitCircle * 5f;
                bird.Velocity = new Vector2(direction * _world.x / Random.Range(12f, 18f), 0f);
                bird.Depth = depth + Random.Range(-4f, 4f);
                bird.Size = Random.Range(0.7f, 1f);
                bird.FlapRate = Random.Range(18f, 24f);
            }
        }

        private void SpawnBats()
        {
            int count = Random.Range(3, 9);
            var centre = new Vector2(Random.Range(0.1f, 0.9f) * _world.x, 0f);
            float direction = Random.value < 0.5f ? 1f : -1f;
            for (int i = 0; i < count; i++)
            {
                Bird bird = Take();
                if (bird == null) return;
                bird.Kind = Kind.Bat;
                // Bats start just out of sight above and dive in, rather than appearing in mid-air. (In design
                // units the top of the full view is about one map height up.)
                bird.Position = new Vector2(centre.x, _world.y * 1.08f) + Random.insideUnitCircle * 6f;
                bird.Velocity = new Vector2(direction * Random.Range(6f, 10f), -Random.Range(5f, 9f));
                bird.Depth = Random.Range(10f, 40f);
                bird.Size = Random.Range(0.8f, 1.15f);
                bird.FlapRate = Random.Range(26f, 34f);
            }
        }

        /// <summary>A random bird in the air (call only when <see cref="Flying"/> is above zero).</summary>
        private Bird AnyFlying()
        {
            int pick = Random.Range(0, Flying);
            foreach (Bird bird in _birds)
            {
                if (!bird.Alive) continue;
                if (pick-- == 0) return bird;
            }

            return _birds[0];
        }

        private Bird Take()
        {
            foreach (Bird bird in _birds)
            {
                if (bird.Alive) continue;
                bird.Alive = true;
                bird.Age = 0f;
                bird.Glide = 0f;
                bird.Flap = Random.Range(0f, FlapCycle.Length);
                bird.Seed = Random.Range(0f, 100f);
                bird.Renderer.gameObject.SetActive(true);
                return bird;
            }

            return null;
        }

        private void Move(Bird bird, float wind, float deltaTime)
        {
            float t = Time.time + bird.Seed;
            switch (bird.Kind)
            {
                case Kind.Goose:
                    // Steady flight with a slight rise and fall; every so often the whole V glides a moment.
                    bird.Position.y += Mathf.Sin(t * 0.7f) * 0.15f * deltaTime;
                    if (bird.Glide <= 0f && Random.value < deltaTime * 0.08f) bird.Glide = Random.Range(0.8f, 1.6f);
                    break;
                case Kind.Songbird:
                    // Bounding flight: a burst of flaps climbing, then wings folded swooping down.
                    float bound = Mathf.Repeat(t * 0.9f, 1f);
                    bird.Glide = bound > 0.6f ? 0.1f : 0f;
                    bird.Position.y += (bound > 0.6f ? -2.2f : 1.5f) * deltaTime;
                    break;
                case Kind.Bat:
                    // Erratic: jinking about while it hunts at its own height, after the dive in.
                    float hunt = _world.y * (0.45f + 0.4f * Mathf.Repeat(bird.Seed * 0.37f, 1f));
                    float climb = Mathf.Clamp((hunt - bird.Position.y) * 0.6f, -8f, 8f) + Mathf.Sin(t * 3.1f) * 4f;
                    bird.Velocity.y = Mathf.Lerp(bird.Velocity.y, climb, deltaTime * 1.5f);
                    bird.Velocity.x += Mathf.Sin(t * 2.3f + bird.Seed) * 18f * deltaTime;
                    bird.Velocity.x = Mathf.Clamp(bird.Velocity.x, -12f, 12f);
                    break;
                case Kind.Startled:
                    // Climbing hard at first, then easing into level flight away from the noise.
                    bird.Velocity.y = Mathf.Lerp(bird.Velocity.y, 2f, deltaTime * 0.6f);
                    bird.Depth += deltaTime * 4f;
                    break;
            }

            bird.Glide -= deltaTime;
            bird.Position += (bird.Velocity + new Vector2(wind * 0.15f, 0f)) * deltaTime;
            if (bird.Glide <= 0f) bird.Flap += bird.FlapRate * deltaTime;
        }

        private void Draw(Bird bird, in SkyState sky)
        {
            int frame = bird.Glide > 0f ? 1 : FlapCycle[(int)bird.Flap % FlapCycle.Length];
            bird.Renderer.sprite = bird.Kind == Kind.Bat ? SkySprites.Bat(frame) : SkySprites.Bird(frame);
            Transform transform = bird.Renderer.transform;
            transform.position = _sky.ToDepth(bird.Position, bird.Depth);
            float size = bird.Size * _sky.ScaleAt(bird.Depth);
            float facing = bird.Velocity.x < 0f ? -1f : 1f;
            transform.localScale = new Vector3(size * facing, size, 1f);
            // Tilt a little with the climb or dive.
            float pitch = Mathf.Atan2(bird.Velocity.y, Mathf.Abs(bird.Velocity.x)) * Mathf.Rad2Deg * 0.4f;
            transform.localRotation = Quaternion.Euler(0f, 0f, pitch * facing);

            // Silhouettes against the sky, fading towards the haze colour with distance (more air in between).
            var dark = new Color(0.09f, 0.09f, 0.12f);
            Color c = Color.Lerp(dark, sky.Horizon, Mathf.Clamp01(bird.Depth / 160f));
            c.a = Mathf.Clamp01(bird.Age * 2f);
            bird.Renderer.color = c;
        }
    }
}
