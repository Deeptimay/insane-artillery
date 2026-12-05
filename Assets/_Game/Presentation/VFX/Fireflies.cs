using System;
using Game.Presentation.Common;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// Fireflies over green land at night: small green-gold lights drifting low over the ground, each glowing
    /// and fading on its own rhythm. They come out as dusk falls and are gone by morning.
    /// </summary>
    public sealed class Fireflies
    {
        private const int Count = 46;
        private static readonly Color Glow = new Color(0.78f, 1f, 0.42f);

        private readonly Transform[] _flies = new Transform[Count];
        private readonly SpriteRenderer[] _halo = new SpriteRenderer[Count];
        private readonly SpriteRenderer[] _core = new SpriteRenderer[Count];
        private readonly Vector2[] _position = new Vector2[Count];
        private readonly float[] _phase = new float[Count];
        private readonly float[] _height = new float[Count];
        private readonly Func<float, float> _groundAt;
        private readonly GameObject _root;
        private readonly float _width;

        public Fireflies(Transform parent, float worldWidth, Func<float, float> groundAt)
        {
            _groundAt = groundAt;
            _width = worldWidth;
            _root = new GameObject("Fireflies");
            _root.transform.SetParent(parent, false);
            for (int i = 0; i < Count; i++)
            {
                var fly = new GameObject("Firefly").transform;
                fly.SetParent(_root.transform, false);
                _halo[i] = SpriteFactory.CreateRenderer("Halo", fly, ProceduralSprites.SoftDot, Color.clear, 43);
                _halo[i].transform.localScale = new Vector3(1.3f, 1.3f, 1f);
                _core[i] = SpriteFactory.CreateRenderer("Core", fly, ProceduralSprites.SoftDot, Color.clear, 44);
                _core[i].transform.localScale = new Vector3(0.22f, 0.22f, 1f);
                _flies[i] = fly;
                _position[i] = new Vector2(UnityEngine.Random.Range(0f, worldWidth), 0f);
                _phase[i] = UnityEngine.Random.Range(0f, 100f);
                _height[i] = UnityEngine.Random.Range(0.6f, 5f);
            }

            _root.SetActive(false);
        }

        /// <param name="visibility">0 hidden (day) .. 1 fully out (night).</param>
        public void Update(float visibility, float deltaTime)
        {
            bool show = visibility > 0.01f;
            _root.SetActive(show);
            if (!show) return;

            float time = Time.time;
            for (int i = 0; i < Count; i++)
            {
                // Lazy wandering: two slow noise fields steer each fly, so they meander rather than buzz.
                float p = _phase[i];
                var wander = new Vector2(Mathf.PerlinNoise(p, time * 0.25f) - 0.5f, Mathf.PerlinNoise(time * 0.25f, p) - 0.5f);
                _position[i] += wander * (3f * deltaTime);
                _position[i].x = Mathf.Repeat(_position[i].x, _width);
                float ground = _groundAt(_position[i].x);
                _height[i] = Mathf.Clamp(_height[i] + wander.y * 1.5f * deltaTime, 0.4f, 6f);
                _flies[i].localPosition = new Vector3(_position[i].x, ground + _height[i], -0.4f);

                // A slow pulse: mostly dim, glowing up for a moment now and then.
                float pulse = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(time * (0.8f + (i % 4) * 0.25f) + p)), 6f);
                float alpha = visibility * (0.1f + 0.9f * pulse);
                _halo[i].color = new Color(Glow.r, Glow.g, Glow.b, alpha * 0.35f);
                _core[i].color = new Color(1f, 1f, 0.8f, alpha);
            }
        }
    }
}
