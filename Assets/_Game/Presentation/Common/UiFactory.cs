using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.Common
{
    /// <summary>
    /// Builds uGUI objects from code. Menus are driven by IInputSource, not by clicking, so no EventSystem
    /// is needed and every screen works with a controller out of the box.
    /// </summary>
    public static class UiFactory
    {
        private static Font _font;

        /// <summary>Unity's built-in font; replace with a proper game font once there's a visual identity.</summary>
        public static Font Font => _font != null ? _font : (_font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

        public static Canvas CreateCanvas(Transform parent)
        {
            var go = new GameObject("UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            go.transform.SetParent(parent, false);
            var canvas = go.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            // Design for 1080p and scale to any resolution, from Steam Deck to 4K TVs. "Expand" keeps the whole
            // 1920x1080 layout on screen at every aspect ratio: ultrawide screens get extra width, 4:3 and 16:10
            // extra height, but nothing is ever squeezed into overlapping.
            var scaler = go.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            return canvas;
        }

        /// <summary>
        /// Gives a part of the UI its own nested Canvas. Unity rebuilds a canvas's whole mesh when anything in it
        /// moves or changes colour, so parts that animate every frame (wind arrows, aim dial, notices) are kept in
        /// their own canvas and the rest of the screen is left alone. It still draws in the parent's order.
        /// </summary>
        public static void MakeSubCanvas(RectTransform rect)
        {
            if (rect.GetComponent<Canvas>() == null) rect.gameObject.AddComponent<Canvas>();
        }

        public static RectTransform CreateRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;
            return rect;
        }

        public static Image CreatePanel(Transform parent, string name, Color color, Vector2 anchorMin, Vector2 anchorMax)
        {
            RectTransform rect = CreateRect(parent, name, anchorMin, anchorMax);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        public static Text CreateText(Transform parent, string name, int fontSize, TextAnchor alignment,
            Vector2 anchorMin, Vector2 anchorMax)
        {
            RectTransform rect = CreateRect(parent, name, anchorMin, anchorMax);
            var text = rect.gameObject.AddComponent<Text>();
            text.font = Font;
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = Color.white;
            text.supportRichText = true;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            rect.gameObject.AddComponent<Shadow>().effectDistance = new Vector2(2f, -2f);
            return text;
        }

        /// <summary>
        /// Gives a panel rounded corners using a 9-sliced sprite: the corners keep their shape at any panel size.
        /// <paramref name="cornerScale"/> above 1 makes the corners bigger.
        /// </summary>
        /// <summary>A rounded groove with a glossy fill inside; the fill's right anchor is the value (0..1).</summary>
        public static RectTransform CreateGlossBar(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Color fill, out Image fillImage)
        {
            Image track = CreatePanel(parent, name, new Color(0.01f, 0.02f, 0.04f, 0.55f), anchorMin, anchorMax);
            track.sprite = ProceduralSprites.BarTrack;
            track.type = Image.Type.Sliced;
            fillImage = CreatePanel(track.rectTransform, "Fill", fill, Vector2.zero, Vector2.one);
            fillImage.sprite = ProceduralSprites.GlossBar;
            fillImage.type = Image.Type.Sliced;
            // A hairline of light along the bottom of the groove, like a bevel catching the light.
            Image lip = CreatePanel(track.rectTransform, "Lip", new Color(1f, 1f, 1f, 0.12f), new Vector2(0.03f, 0f), new Vector2(0.97f, 0f));
            lip.rectTransform.sizeDelta = new Vector2(0f, 2f);
            return fillImage.rectTransform;
        }

        public static void MakeRounded(Image image, float cornerScale = 1f)
        {
            image.sprite = ProceduralSprites.RoundedPanel;
            image.type = Image.Type.Sliced;
            image.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.1f, cornerScale);
        }

        /// <summary>
        /// A panel that floats above the scene: soft drop shadow, optional coloured rim, and a body lit from
        /// above. Returns the panel's rect; add content as children (they draw on top).
        /// </summary>
        /// <param name="rim">Rim colour, or clear for none. The rim Image is returned via <paramref name="rimImage"/>.</param>
        public static RectTransform CreateElevatedPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Color body, Color rim, out Image rimImage, float corner = 1.2f)
        {
            RectTransform root = CreateRect(parent, name, anchorMin, anchorMax);

            // Shadow first (children draw in order): offset down a little, as if lit from above.
            // The sprite fades out over its outer ~30 px, so the offsets set how far the soft edge spreads.
            Image shadow = CreatePanel(root, "Shadow", new Color(0f, 0f, 0f, 0.55f), Vector2.zero, Vector2.one);
            shadow.sprite = ProceduralSprites.PanelShadow;
            shadow.type = Image.Type.Sliced;
            shadow.raycastTarget = false;
            shadow.rectTransform.offsetMin = new Vector2(-22f, -30f);
            shadow.rectTransform.offsetMax = new Vector2(22f, 12f);

            rimImage = CreatePanel(root, "Rim", rim, Vector2.zero, Vector2.one);
            MakeRounded(rimImage, corner * 1.1f);
            rimImage.rectTransform.offsetMin = new Vector2(-3f, -3f);
            rimImage.rectTransform.offsetMax = new Vector2(3f, 3f);
            rimImage.enabled = rim.a > 0f;

            Image bodyImage = CreatePanel(root, "Body", body, Vector2.zero, Vector2.one);
            bodyImage.sprite = ProceduralSprites.GlassPanel;
            bodyImage.type = Image.Type.Sliced;
            bodyImage.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.1f, corner);

            // Glass shine across the top half: the panel reads as a lit surface, not a flat fill.
            Image sheen = CreatePanel(root, "Sheen", new Color(1f, 1f, 1f, 0.07f), new Vector2(0f, 0.45f), Vector2.one);
            sheen.sprite = ProceduralSprites.Sheen;
            sheen.type = Image.Type.Sliced;
            sheen.pixelsPerUnitMultiplier = 1f / Mathf.Max(0.1f, corner);
            sheen.raycastTarget = false;
            sheen.rectTransform.offsetMin = new Vector2(2f, 0f);
            sheen.rectTransform.offsetMax = new Vector2(-2f, -2f);
            return root;
        }

        public static RectTransform CreateElevatedPanel(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax,
            Color body) =>
            CreateElevatedPanel(parent, name, anchorMin, anchorMax, body, Color.clear, out _);

        /// <summary>Darkens the screen's edges. Put it behind all other UI, once.</summary>
        public static void CreateVignette(Transform parent)
        {
            Image vignette = CreatePanel(parent, "Vignette", Color.white, Vector2.zero, Vector2.one);
            vignette.sprite = ProceduralSprites.Vignette;
            vignette.transform.SetAsFirstSibling();
        }

        public static string Colorize(string text, Color color) => $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{text}</color>";

        /// <summary>Only assigns when the text changed; setting Text.text rebuilds its mesh even if identical.</summary>
        public static void SetText(Text target, string value)
        {
            if (target.text != value) target.text = value;
        }
    }
}
