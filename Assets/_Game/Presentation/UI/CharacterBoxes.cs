using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// A row of rounded boxes, one character in each, with the box being edited glowing. Used for the join code,
    /// both where it's typed and where the host shows it, so the two look the same and are easy to compare.
    /// </summary>
    public sealed class CharacterBoxes
    {
        private static readonly Color BoxColor = new Color(0.02f, 0.03f, 0.06f, 0.75f);
        private static readonly Color Highlight = new Color(1f, 0.84f, 0.3f);

        private readonly Image[] _boxes;
        private readonly Text[] _letters;
        private readonly Outline[] _rims;

        public CharacterBoxes(Transform parent, int count, Vector2 anchorMin, Vector2 anchorMax, int fontSize)
        {
            RectTransform row = UiFactory.CreateRect(parent, "Boxes", anchorMin, anchorMax);
            _boxes = new Image[count];
            _letters = new Text[count];
            _rims = new Outline[count];
            const float gap = 0.025f;
            float width = (1f - gap * (count - 1)) / count;
            for (int i = 0; i < count; i++)
            {
                float left = i * (width + gap);
                _boxes[i] = UiFactory.CreatePanel(row, "Box", BoxColor, new Vector2(left, 0f), new Vector2(left + width, 1f));
                UiFactory.MakeRounded(_boxes[i], 0.8f);
                // A rim that lights up on the box being edited.
                _rims[i] = _boxes[i].gameObject.AddComponent<Outline>();
                _rims[i].effectDistance = new Vector2(2f, -2f);
                _rims[i].effectColor = new Color(1f, 1f, 1f, 0.15f);
                _letters[i] = UiFactory.CreateText(_boxes[i].rectTransform, "Letter", fontSize, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            }
        }

        /// <param name="cursor">The box to highlight, or -1 for none (a read-only code).</param>
        public void Show(string text, int cursor, float time)
        {
            float pulse = 0.65f + 0.35f * Mathf.Sin(time * 6f);
            for (int i = 0; i < _boxes.Length; i++)
            {
                bool filled = i < text.Length;
                UiFactory.SetText(_letters[i], filled ? text[i].ToString() : "");
                bool current = i == cursor;
                _boxes[i].color = current ? Color.Lerp(BoxColor, Highlight, 0.25f * pulse) : BoxColor;
                _rims[i].effectColor = current
                    ? new Color(Highlight.r, Highlight.g, Highlight.b, pulse)
                    : new Color(1f, 1f, 1f, filled ? 0.3f : 0.12f);
            }
        }
    }
}
