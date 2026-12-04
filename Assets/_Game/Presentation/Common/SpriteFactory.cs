using UnityEngine;

namespace Game.Presentation.Common
{
    /// <summary>
    /// Placeholder shapes generated at runtime, so the game is playable before any art exists. Every
    /// sprite is 1 world unit across; scale the GameObject to size it.
    /// </summary>
    public static class SpriteFactory
    {
        private static Sprite _square;
        private static Sprite _circle;
        private static Material _spriteMaterial;

        public static Sprite Square => _square != null ? _square : (_square = CreateSquare());
        public static Sprite Circle => _circle != null ? _circle : (_circle = CreateCircle(128));

        /// <summary>
        /// The render pipeline's default sprite material, borrowed for Line and Trail renderers so they draw
        /// with the same shader as sprites in both the 2D and Universal renderers.
        /// </summary>
        public static Material SpriteMaterial
        {
            get
            {
                if (_spriteMaterial != null) return _spriteMaterial;
                var probe = new GameObject("MaterialProbe");
                _spriteMaterial = probe.AddComponent<SpriteRenderer>().sharedMaterial;
                Object.Destroy(probe);
                return _spriteMaterial;
            }
        }

        public static SpriteRenderer CreateRenderer(string name, Transform parent, Sprite sprite, Color color, int order)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = order;
            return renderer;
        }

        /// <summary>Vertical gradient sprite, 1 unit wide and tall, pivot at the bottom-left corner.</summary>
        public static Sprite CreateVerticalGradient(Color bottom, Color top, int height = 64)
        {
            var texture = new Texture2D(1, height, TextureFormat.RGBA32, false)
            {
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            for (int y = 0; y < height; y++) texture.SetPixel(0, y, Color.Lerp(bottom, top, y / (height - 1f)));
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, 1, height), Vector2.zero, height);
        }

        private static Sprite CreateSquare()
        {
            var texture = new Texture2D(4, 4, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[16];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = new Color32(255, 255, 255, 255);
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4);
        }

        private static Sprite CreateCircle(int size)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear };
            float radius = size / 2f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float distance = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(radius, radius));
                    float alpha = Mathf.Clamp01(radius - distance); // one-pixel soft edge
                    texture.SetPixel(x, y, new Color(1, 1, 1, alpha));
                }
            }

            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}
