using System.Collections.Generic;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// A quiet stack of small notices at the right edge ("P1 destroyed Dummy 3", "Dummy 3 is back", crate pickups):
    /// each slides in, stays a few seconds and fades, so match news never covers the middle of the battlefield.
    /// The newest is on top; older ones move down and drop off after a few.
    /// </summary>
    public sealed class EventFeed
    {
        // Each notice fits its message: as narrow as MinWidth, widening up to MaxWidth, then wrapping onto more
        // lines and growing taller. Text never spills outside the box or shrinks to unreadable.
        private const float MinWidth = 220f;
        private const float MaxWidth = 520f;
        private const float MinHeight = 44f;
        private const float TextLeft = 28f;
        private const float TextRight = 16f;
        private const float TextVerticalPadding = 14f;
        private const int FontSize = 22;
        private const float Spacing = 8f;
        private const float SlideSeconds = 0.25f;
        private const float HoldSeconds = 3.5f;
        private const float FadeSeconds = 0.6f;
        private const int MaxEntries = 5;

        private sealed class Entry
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Text Text;
            public Image Stripe;
            public float Age;
            public float ShownY;
            public float Width;
            public float Height;
            public float TargetY;
        }

        private readonly RectTransform _area;
        private readonly List<Entry> _entries = new List<Entry>();
        private readonly Stack<Entry> _spare = new Stack<Entry>();

        /// <param name="anchorTop">Screen height fraction where the first notice's top edge sits.</param>
        public EventFeed(RectTransform parent, float anchorTop)
        {
            _area = UiFactory.CreateRect(parent, "EventFeed", new Vector2(1f, anchorTop), new Vector2(1f, anchorTop));
            _area.pivot = new Vector2(1f, 1f);
            _area.anchoredPosition = new Vector2(-18f, 0f);
            UiFactory.MakeSubCanvas(_area);
        }

        public void Notify(string message, Color accent)
        {
            Entry entry = _spare.Count > 0 ? _spare.Pop() : Create();
            entry.Root.gameObject.SetActive(true);
            entry.Age = 0f;
            entry.ShownY = 0f; // the newest notice always enters at the top
            UiFactory.SetText(entry.Text, message);
            Fit(entry);
            entry.Stripe.color = accent;
            _entries.Insert(0, entry);

            while (_entries.Count > MaxEntries) Retire(_entries.Count - 1);
        }

        public void Update(float deltaTime)
        {
            // Each notice sits below the ones above it, however tall they are.
            float stackY = 0f;
            for (int i = 0; i < _entries.Count; i++)
            {
                _entries[i].TargetY = stackY;
                stackY -= _entries[i].Height + Spacing;
            }

            for (int i = _entries.Count - 1; i >= 0; i--)
            {
                Entry entry = _entries[i];
                entry.Age += deltaTime;
                if (entry.Age >= SlideSeconds + HoldSeconds + FadeSeconds)
                {
                    Retire(i);
                    continue;
                }

                // Slide in from the right edge with an ease-out; glide down as newer notices arrive above.
                float slide = Mathf.Clamp01(entry.Age / SlideSeconds);
                slide = 1f - (1f - slide) * (1f - slide);
                entry.ShownY = Mathf.Lerp(entry.ShownY, entry.TargetY, 1f - Mathf.Exp(-14f * deltaTime));
                entry.Root.anchoredPosition = new Vector2((1f - slide) * (entry.Width + 40f), entry.ShownY);

                float fade = 1f - Mathf.Clamp01((entry.Age - SlideSeconds - HoldSeconds) / FadeSeconds);
                entry.Group.alpha = Mathf.Min(slide * 1.5f, 1f) * fade;
            }
        }

        private void Retire(int index)
        {
            Entry entry = _entries[index];
            _entries.RemoveAt(index);
            entry.Root.gameObject.SetActive(false);
            _spare.Push(entry);
        }

        /// <summary>Sizes the box to its text: widen first (one line reads best), then wrap and grow taller.</summary>
        private static void Fit(Entry entry)
        {
            // preferredWidth is the single-line width of the text (rich-text tags excluded).
            float oneLine = entry.Text.preferredWidth;
            entry.Width = Mathf.Clamp(oneLine + TextLeft + TextRight, MinWidth, MaxWidth);
            entry.Root.sizeDelta = new Vector2(entry.Width, MinHeight);
            // preferredHeight wraps at the text's current width, which the line above just set.
            entry.Height = Mathf.Max(MinHeight, entry.Text.preferredHeight + TextVerticalPadding);
            entry.Root.sizeDelta = new Vector2(entry.Width, entry.Height);
        }

        private Entry Create()
        {
            RectTransform root = UiFactory.CreateRect(_area, "Notice", new Vector2(1f, 1f), new Vector2(1f, 1f));
            root.pivot = new Vector2(1f, 1f);
            root.sizeDelta = new Vector2(MaxWidth, MinHeight);
            var group = root.gameObject.AddComponent<CanvasGroup>();
            group.blocksRaycasts = false;

            // A dark translucent pill with a coloured edge, so the colour says whose news it is at a glance.
            Image back = UiFactory.CreatePanel(root, "Back", new Color(0.06f, 0.08f, 0.12f, 0.72f), Vector2.zero, Vector2.one);
            UiFactory.MakeRounded(back, 0.5f);
            Image stripe = UiFactory.CreatePanel(root, "Stripe", Color.white, new Vector2(0f, 0.18f), new Vector2(0f, 0.82f));
            stripe.rectTransform.offsetMin = new Vector2(10f, 0f);
            stripe.rectTransform.offsetMax = new Vector2(16f, 0f);
            UiFactory.MakeRounded(stripe, 0.3f);

            Text text = UiFactory.CreateText(root, "Text", FontSize, TextAnchor.MiddleLeft, Vector2.zero, Vector2.one);
            text.rectTransform.offsetMin = new Vector2(TextLeft, 0f);
            text.rectTransform.offsetMax = new Vector2(-TextRight, 0f);
            text.horizontalOverflow = HorizontalWrapMode.Wrap; // long news wraps inside the box instead of spilling out
            text.lineSpacing = 0.95f;
            return new Entry { Root = root, Group = group, Text = text, Stripe = stripe };
        }
    }
}
