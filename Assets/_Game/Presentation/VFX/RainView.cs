using System;
using Game.Presentation.CameraControl;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Falling rain: thin streaks slanting with the wind, with a little splash wherever a drop hits the ground.
    /// Like the other weather, drops live around the camera's view and are sized in view heights, so the screen
    /// looks equally rainy at any zoom. A third fall in front of the tanks, the rest behind.
    /// </summary>
    public sealed class RainView
    {
        private sealed class Drop
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public Vector2 Position;
            public float Speed;   // view heights per second
            public float Length;  // view heights
            public float Alpha;
            public bool Front;
        }

        private sealed class Splash
        {
            public Transform Transform;
            public SpriteRenderer Renderer;
            public float Age = 1f;
            public float Size;
        }

        private const float SplashSeconds = 0.22f;
        private static readonly Color DropColor = new Color(0.78f, 0.84f, 0.95f);

        private readonly Drop[] _drops;
        private readonly Splash[] _splashes = new Splash[60];
        private readonly Func<float, float> _groundAt;
        private readonly float _slant;
        private int _nextSplash;
        private bool _placed;

        /// <param name="heavy">A storm: more drops, falling faster and more slanted.</param>
        /// <param name="groundAt">Ground height at a world x, so drops splash on the ground, not in mid-air.</param>
        public RainView(Transform parent, bool heavy, Func<float, float> groundAt)
        {
            _groundAt = groundAt;
            _slant = heavy ? 0.45f : 0.25f;
            var root = new GameObject("Rain").transform;
            root.SetParent(parent, false);

            _drops = new Drop[heavy ? 420 : 260];
            for (int i = 0; i < _drops.Length; i++)
            {
                bool front = i % 3 == 0;
                SpriteRenderer renderer = SpriteFactory.CreateRenderer("Drop", root, ProceduralSprites.SoftDot, DropColor, front ? 46 : -19);
                float depth = front ? 1.4f : 1f;
                _drops[i] = new Drop
                {
                    Transform = renderer.transform,
                    Renderer = renderer,
                    Front = front,
                    Speed = depth * UnityEngine.Random.Range(1.1f, 1.5f) * (heavy ? 1.2f : 1f),
                    Length = depth * UnityEngine.Random.Range(0.025f, 0.045f),
                    Alpha = front ? 0.22f : UnityEngine.Random.Range(0.25f, 0.4f),
                };
            }

            for (int i = 0; i < _splashes.Length; i++)
            {
                SpriteRenderer renderer = SpriteFactory.CreateRenderer("Splash", root, ProceduralSprites.SoftDot, Color.clear, 44);
                _splashes[i] = new Splash { Transform = renderer.transform, Renderer = renderer };
                renderer.gameObject.SetActive(false);
            }
        }

        /// <param name="windFraction">Wind as a fraction of the maximum, -1..1: the rain slants with it.</param>
        /// <param name="tint">The light of the moment (dimmer at night, white in a lightning flash).</param>
        public void Update(Camera camera, float windFraction, Color tint, float deltaTime)
        {
            float viewHeight = CameraRig.HalfHeightAt(camera) * 2f;
            Vector2 centre = CameraRig.CentreAt(camera);
            float halfW = viewHeight * camera.aspect * 0.55f, halfH = viewHeight * 0.55f;
            if (!_placed)
            {
                foreach (Drop drop in _drops)
                    drop.Position = centre + new Vector2(UnityEngine.Random.Range(-halfW, halfW), UnityEngine.Random.Range(-halfH, halfH));
                _placed = true;
            }

            // Even without wind the rain leans a little, which reads as rain rather than falling lines.
            float sideways = (windFraction * 0.6f + _slant * 0.3f * (windFraction < 0f ? -1f : 1f));
            float angle = Mathf.Atan2(1f, -sideways) * Mathf.Rad2Deg; // degrees from the x axis, for the streak
            Quaternion rotation = Quaternion.Euler(0f, 0f, angle);
            float width = viewHeight * 0.0016f;

            foreach (Drop drop in _drops)
            {
                drop.Position += new Vector2(sideways, -1f) * (drop.Speed * viewHeight * deltaTime);

                // Back drops end on the ground with a splash; front ones are between the camera and the battle and
                // fall past it.
                float ground = _groundAt(drop.Position.x);
                bool landed = !drop.Front && drop.Position.y < ground;
                if (landed) SplashAt(new Vector2(drop.Position.x, ground), viewHeight);
                if (landed || drop.Position.y < centre.y - halfH)
                {
                    drop.Position = new Vector2(UnityEngine.Random.Range(centre.x - halfW, centre.x + halfW),
                        centre.y + halfH + UnityEngine.Random.Range(0f, viewHeight * 0.1f));
                }

                if (drop.Position.x < centre.x - halfW) drop.Position.x += halfW * 2f;
                else if (drop.Position.x > centre.x + halfW) drop.Position.x -= halfW * 2f;
                if (drop.Position.y > centre.y + halfH * 1.3f) drop.Position.y -= halfH * 2f;

                drop.Transform.localPosition = drop.Position;
                drop.Transform.localRotation = rotation;
                drop.Transform.localScale = new Vector3(drop.Length * viewHeight, width * (drop.Front ? 1.6f : 1f), 1f);
                drop.Renderer.color = new Color(DropColor.r * tint.r, DropColor.g * tint.g, DropColor.b * tint.b, drop.Alpha);
            }

            foreach (Splash splash in _splashes)
            {
                if (splash.Age >= 1f) continue;
                splash.Age += deltaTime / SplashSeconds;
                if (splash.Age >= 1f)
                {
                    splash.Renderer.gameObject.SetActive(false);
                    continue;
                }

                // A flat ring of spray spreading out and fading.
                float grow = Mathf.Sqrt(splash.Age);
                splash.Transform.localScale = new Vector3(splash.Size * (0.4f + grow), splash.Size * 0.3f * (1f - splash.Age * 0.5f), 1f);
                splash.Renderer.color = new Color(DropColor.r * tint.r, DropColor.g * tint.g, DropColor.b * tint.b, 0.55f * (1f - splash.Age));
            }
        }

        private void SplashAt(Vector2 at, float viewHeight)
        {
            // Not every drop gets one: dozens of splashes a frame would read as noise, not rain.
            if (UnityEngine.Random.value > 0.5f) return;
            Splash splash = _splashes[_nextSplash];
            _nextSplash = (_nextSplash + 1) % _splashes.Length;
            splash.Age = 0f;
            splash.Size = viewHeight * UnityEngine.Random.Range(0.008f, 0.014f);
            splash.Transform.localPosition = new Vector3(at.x, at.y + splash.Size * 0.1f, -0.2f);
            splash.Renderer.gameObject.SetActive(true);
        }
    }
}
