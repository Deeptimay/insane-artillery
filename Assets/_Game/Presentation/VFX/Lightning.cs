using System.Collections.Generic;
using Game.Presentation.Audio;
using Game.Presentation.Common;
using Game.Presentation.Terrain;
using UnityEngine;

namespace Game.Presentation.VFX
{
    /// <summary>
    /// A thunderstorm's lightning: forked bolts striking the far mountains, flickering two or three times, with
    /// the whole sky lighting up, then thunder after a delay that tells how far away it was. Sometimes only the
    /// clouds flash (sheet lightning).
    /// </summary>
    /// <remarks>
    /// The bolt stands just behind the far mountain range, so the range's own mesh hides where it hits ground.
    /// LineRenderer draws a ribbon through a list of points, always turned to face the camera.
    /// </remarks>
    public sealed class Lightning
    {
        private const float Depth = SkyView.FarHillsDepth + 60f;
        private float StrikeSeconds => Feel.Lively ? 0.45f : 1.1f;

        private readonly SkyView _sky;
        private readonly Vector2 _world;
        private readonly SfxPlayer _sfx;
        private readonly LineRenderer _core;
        private readonly LineRenderer _halo;
        private readonly LineRenderer[] _branches = new LineRenderer[2];
        private readonly SpriteRenderer _cloudGlow;
        private readonly List<Vector3> _points = new List<Vector3>();
        private float _next;
        private float _age = 10f; // long past: no strike showing at the start
        private bool _bolt;
        private float _strength;
        private float _thunderIn = -1f;
        private float _thunderNearness;
        private Vector3 _strikeAt;

        public Lightning(Transform parent, SkyView sky, Vector2 worldSize, SfxPlayer sfx)
        {
            _sky = sky;
            _world = worldSize;
            _sfx = sfx;
            var root = new GameObject("Lightning").transform;
            root.SetParent(parent, false);
            _halo = CreateLine(root, "Halo", -96);
            _core = CreateLine(root, "Bolt", -96);
            for (int i = 0; i < _branches.Length; i++) _branches[i] = CreateLine(root, "Branch", -96);
            _cloudGlow = SpriteFactory.CreateRenderer("CloudGlow", root, ProceduralSprites.SoftDot, Color.clear, -91);
            _next = Random.Range(3f, 8f);
            Hide();
        }

        /// <summary>How brightly the sky is lit by lightning right now, 0..1.</summary>
        public float Flash { get; private set; }

        public void Update(float deltaTime)
        {
            _next -= deltaTime;
            if (_next <= 0f)
            {
                Strike();
                _next = Random.Range(6f, 16f);
            }

            if (_thunderIn >= 0f)
            {
                _thunderIn -= deltaTime;
                if (_thunderIn < 0f) _sfx?.Thunder(_thunderNearness, _strikeAt);
            }

            _age += deltaTime;
            if (_age >= StrikeSeconds)
            {
                Flash = Mathf.MoveTowards(Flash, 0f, deltaTime * 4f);
                Hide();
                return;
            }

            // Real lightning flickers: a few return strokes down the same channel, each a little weaker. Calm
            // swaps the strobe for one soft swell and fade (flicker can be uncomfortable, even harmful, to some).
            float t = _age / StrikeSeconds;
            float strobe = Feel.Lively
                ? t < 0.15f ? 1f : t < 0.25f ? 0.15f : t < 0.42f ? 0.8f : t < 0.52f ? 0.1f : 0.55f * (1f - t)
                : Mathf.Sin(Mathf.PI * Mathf.Sqrt(t)) * 0.7f;
            float level = strobe * _strength;
            Flash = level * (_bolt ? 1f : 0.65f) * Feel.Flash;

            var white = new Color(0.92f, 0.95f, 1f, level);
            _core.startColor = _core.endColor = white;
            _halo.startColor = _halo.endColor = new Color(0.6f, 0.7f, 1f, level * 0.3f);
            foreach (LineRenderer branch in _branches) branch.startColor = branch.endColor = new Color(0.85f, 0.9f, 1f, level * 0.8f);
            SetVisible(_bolt && level > 0.02f);
            _cloudGlow.color = new Color(0.8f, 0.85f, 1f, level * 0.5f);
        }

        private void Strike()
        {
            _age = 0f;
            _bolt = Random.value < 0.65f;
            _strength = Random.Range(0.6f, 1f);
            _thunderNearness = Random.Range(0f, 1f);
            // Sound travels about 340 m/s: a far strike rumbles in seconds after the flash, a near one cracks at once.
            _thunderIn = Mathf.Lerp(3f, 0.25f, _thunderNearness);

            float x = Random.Range(0.05f, 0.95f) * _world.x;
            var top = new Vector2(x, _world.y * 1.2f);
            var bottom = new Vector2(x + Random.Range(-0.12f, 0.12f) * _world.x, _world.y * 0.1f);
            float k = _sky.ScaleAt(Depth);
            _strikeAt = _sky.ToDepth(bottom, Depth); // the thunder comes from where it struck

            Jagged(top, bottom, 22, _world.x * 0.012f);
            Fill(_core, 0.35f * k);
            Fill(_halo, 1.6f * k);

            for (int i = 0; i < _branches.Length; i++)
            {
                // Forks split off part way down and spread outwards.
                Vector2 from = Vector2.Lerp(top, bottom, Random.Range(0.2f, 0.6f));
                from.x += Random.Range(-1f, 1f) * _world.x * 0.01f;
                var to = from + new Vector2((i == 0 ? -1f : 1f) * Random.Range(0.04f, 0.1f) * _world.x, -Random.Range(0.15f, 0.3f) * _world.y);
                Jagged(from, to, 9, _world.x * 0.008f);
                Fill(_branches[i], 0.18f * k);
            }

            // The cloud the bolt comes from lights up from inside, where it's in view (the bolt starts above it).
            _cloudGlow.transform.position = _sky.ToDepth(new Vector2(top.x, _world.y * 0.88f), SkyView.CloudsDepth + 5f);
            float glow = _world.y * 0.9f * _sky.ScaleAt(SkyView.CloudsDepth);
            _cloudGlow.transform.localScale = new Vector3(glow * 1.4f, glow, 1f);
        }

        /// <summary>A zig-zag from a to b: each point knocked sideways at random, a bit more in the middle.</summary>
        private void Jagged(Vector2 a, Vector2 b, int segments, float wildness)
        {
            _points.Clear();
            float drift = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                if (i > 0 && i < segments) drift += Random.Range(-1f, 1f) * wildness;
                drift *= 0.85f;
                var p = Vector2.Lerp(a, b, t) + new Vector2(drift + Random.Range(-0.5f, 0.5f) * wildness, 0f);
                _points.Add(_sky.ToDepth(p, Depth));
            }
        }

        private void Fill(LineRenderer line, float width)
        {
            line.positionCount = _points.Count;
            for (int i = 0; i < _points.Count; i++) line.SetPosition(i, _points[i]);
            line.startWidth = width;
            line.endWidth = width * 0.35f;
        }

        private void Hide()
        {
            SetVisible(false);
            _cloudGlow.color = Color.clear;
        }

        private void SetVisible(bool visible)
        {
            _core.enabled = visible;
            _halo.enabled = visible;
            foreach (LineRenderer branch in _branches) branch.enabled = visible;
        }

        private static LineRenderer CreateLine(Transform parent, string name, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            LineRenderer line = go.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = SpriteFactory.SpriteMaterial;
            line.textureMode = LineTextureMode.Stretch;
            line.numCapVertices = 2;
            line.numCornerVertices = 1;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sortingOrder = order;
            return line;
        }
    }
}
