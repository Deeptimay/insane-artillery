using System;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace Game.Presentation.UI
{
    /// <summary>
    /// The calm celebration on the results screen: warm paper lanterns drifting slowly up past the panel,
    /// swaying a little, glowing and flickering softly, each released with a quiet wind-chime note. It
    /// celebrates everyone who played, so it shows after a draw too.
    /// </summary>
    /// <remarks>
    /// A fixed pool of Images is reused, so nothing is created after start-up however long the screen stays.
    /// </remarks>
    public sealed class Lanterns
    {
        private const int PoolSize = 28;

        private sealed class Lantern
        {
            public RectTransform Root;
            public Image Glow;
            public Image Body;
            public bool Alive;
            public Vector2 Position;
            public float Speed;
            public float Sway;
            public float Phase;
            public float Size;
            public float Age;
        }

        private static readonly Color[] Warm =
        {
            new Color(1f, 0.72f, 0.38f), new Color(1f, 0.6f, 0.45f), new Color(1f, 0.82f, 0.5f), new Color(0.98f, 0.66f, 0.62f),
        };

        private readonly RectTransform _area;
        private readonly Lantern[] _lanterns = new Lantern[PoolSize];
        private readonly Color _accent;
        private readonly Action<float> _onRelease;
        private float _next = 0.4f;
        private int _released;

        /// <param name="accent">Some lanterns take the winner's colour (or a neutral one after a draw).</param>
        /// <param name="onRelease">Plays a chime, panned -1 (left) .. 1 (right); may be null.</param>
        public Lanterns(RectTransform parent, Color accent, Action<float> onRelease)
        {
            _accent = accent;
            _onRelease = onRelease;
            _area = UiFactory.CreateRect(parent, "Lanterns", Vector2.zero, Vector2.one);
            for (int i = 0; i < PoolSize; i++)
            {
                RectTransform root = UiFactory.CreateRect(_area, "Lantern", Vector2.zero, Vector2.zero);
                Image glow = UiFactory.CreatePanel(root, "Glow", Color.clear, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                glow.sprite = ProceduralSprites.SoftDot;
                Image body = UiFactory.CreatePanel(root, "Body", Color.clear, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                UiFactory.MakeRounded(body, 0.5f);
                root.gameObject.SetActive(false);
                _lanterns[i] = new Lantern { Root = root, Glow = glow, Body = body };
            }
        }

        public void Update(float deltaTime)
        {
            Vector2 size = _area.rect.size;
            _next -= deltaTime;
            if (_next <= 0f)
            {
                Release(size);
                // A handful at first, then an unhurried trickle.
                _next = _released < 6 ? Random.Range(0.35f, 0.7f) : Random.Range(1.2f, 2.4f);
            }

            float time = Time.unscaledTime;
            foreach (Lantern lantern in _lanterns)
            {
                if (!lantern.Alive) continue;
                lantern.Age += deltaTime;
                lantern.Position.y += lantern.Speed * deltaTime;
                float x = lantern.Position.x + Mathf.Sin(time * 0.5f + lantern.Phase) * lantern.Sway;
                lantern.Root.anchoredPosition = new Vector2(x, lantern.Position.y);
                lantern.Root.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(time * 0.6f + lantern.Phase) * 5f);

                // Fade in at the bottom, out towards the top; the flame flickers gently.
                float height = lantern.Position.y / Mathf.Max(1f, size.y);
                float alpha = Mathf.Clamp01(lantern.Age / 1.5f) * Mathf.Clamp01((1.05f - height) / 0.35f);
                float flicker = 0.85f + 0.15f * Mathf.PerlinNoise(time * 3f, lantern.Phase);
                Color body = lantern.Body.color;
                body.a = alpha * 0.95f;
                lantern.Body.color = body;
                Color glow = lantern.Glow.color;
                glow.a = alpha * 0.45f * flicker;
                lantern.Glow.color = glow;
                if (height > 1.05f)
                {
                    lantern.Alive = false;
                    lantern.Root.gameObject.SetActive(false);
                }
            }
        }

        private void Release(Vector2 size)
        {
            foreach (Lantern lantern in _lanterns)
            {
                if (lantern.Alive) continue;
                // Mostly in the open margins either side of the results panel, sometimes across the middle behind it.
                float u = Random.value;
                float x = u < 0.4f ? Random.Range(0.03f, 0.2f) : u < 0.8f ? Random.Range(0.8f, 0.97f) : Random.Range(0.2f, 0.8f);
                lantern.Position = new Vector2(x * size.x, -40f);
                lantern.Speed = Random.Range(28f, 55f);
                lantern.Sway = Random.Range(6f, 18f);
                lantern.Phase = Random.Range(0f, 100f);
                lantern.Size = Random.Range(0.75f, 1.25f);
                lantern.Age = 0f;
                Color color = Random.value < 0.3f ? Color.Lerp(_accent, Warm[0], 0.4f) : Warm[Random.Range(0, Warm.Length)];
                lantern.Body.rectTransform.sizeDelta = new Vector2(22f, 30f) * lantern.Size;
                lantern.Glow.rectTransform.sizeDelta = new Vector2(110f, 110f) * lantern.Size;
                lantern.Body.color = new Color(color.r, color.g, color.b, 0f);
                lantern.Glow.color = new Color(color.r, color.g * 0.9f, color.b * 0.7f, 0f);
                lantern.Alive = true;
                lantern.Root.gameObject.SetActive(true);
                _released++;
                _onRelease?.Invoke(x * 2f - 1f);
                return;
            }
        }
    }
}
