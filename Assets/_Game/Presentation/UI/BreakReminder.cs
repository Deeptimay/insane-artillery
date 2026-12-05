using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// A gentle nudge after a long session: a quiet line in the corner suggesting a stretch, some water or a
    /// slow breath. It fades in, stays a little while and fades away by itself. It never blocks play, never
    /// needs a button, and works the same on every screen.
    /// </summary>
    public sealed class BreakReminder
    {
        private const float FirstAfterSeconds = 45f * 60f;
        private const float RepeatSeconds = 40f * 60f;
        private const float ShowSeconds = 12f;
        private const float FadeSeconds = 2.5f;

        private static readonly string[] Lines =
        {
            "You've been playing a while. A slow stretch might feel good.",
            "A good moment for a sip of water.",
            "Roll your shoulders, unclench your jaw, take one slow breath.",
            "Rest your eyes for a moment: look at something far away.",
        };

        private readonly RectTransform _root;
        private readonly CanvasGroup _group;
        private readonly Text _text;
        private float _session;
        private float _nextAt = FirstAfterSeconds;
        private float _showing = -1f;
        private int _line;

        public BreakReminder(RectTransform parent)
        {
            // Lower left, narrow: clear of the aim strip and weapon tips in a match and of the menu panel.
            _root = UiFactory.CreateRect(parent, "BreakReminder", new Vector2(0.012f, 0.135f), new Vector2(0.262f, 0.205f));
            _group = _root.gameObject.AddComponent<CanvasGroup>();
            _group.alpha = 0f;
            _group.blocksRaycasts = false;
            Image back = UiFactory.CreatePanel(_root, "Back", new Color(0.03f, 0.05f, 0.08f, 0.45f), Vector2.zero, Vector2.one);
            UiFactory.MakeRounded(back, 0.6f);
            Image leaf = UiFactory.CreatePanel(_root, "Dot", new Color(0.6f, 0.9f, 0.7f, 0.9f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
            leaf.sprite = ProceduralSprites.SoftDot;
            leaf.rectTransform.sizeDelta = new Vector2(18f, 18f);
            leaf.rectTransform.anchoredPosition = new Vector2(20f, 0f);
            _text = UiFactory.CreateText(_root, "Text", 20, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one);
            _text.rectTransform.offsetMin = new Vector2(38f, 0f);
            _text.rectTransform.offsetMax = new Vector2(-12f, 0f);
            _text.color = new Color(1f, 1f, 1f, 0.85f);
            _text.resizeTextForBestFit = true;
            _text.resizeTextMinSize = 12;
            _text.resizeTextMaxSize = 20;
            _text.horizontalOverflow = HorizontalWrapMode.Wrap;
            _root.gameObject.SetActive(false);
        }

        /// <summary>Keeps it above whatever a new screen has just created.</summary>
        public void BringToFront() => _root.SetAsLastSibling();

        public void Update(float deltaTime)
        {
            _session += deltaTime;
            if (_showing < 0f && _session >= _nextAt)
            {
                UiFactory.SetText(_text, Lines[_line]);
                _line = (_line + 1) % Lines.Length;
                _nextAt = _session + RepeatSeconds;
                _showing = 0f;
                _root.gameObject.SetActive(true);
                BringToFront();
            }

            if (_showing < 0f) return;
            _showing += deltaTime;
            float fadeIn = Mathf.Clamp01(_showing / FadeSeconds);
            float fadeOut = Mathf.Clamp01((ShowSeconds - _showing) / FadeSeconds);
            _group.alpha = Mathf.SmoothStep(0f, 1f, Mathf.Min(fadeIn, fadeOut));
            if (_showing >= ShowSeconds)
            {
                _showing = -1f;
                _root.gameObject.SetActive(false);
            }
        }
    }
}
