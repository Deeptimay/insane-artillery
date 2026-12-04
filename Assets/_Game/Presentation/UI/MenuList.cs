using System.Collections.Generic;
using Game.Platform;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// A vertical list of MenuRows, navigated with Up/Down, Left/Right and Confirm. Each row is its own Text so
    /// a highlight bar can slide smoothly to the selected one. "Name: value" rows are split into a left-aligned
    /// name and a right-aligned value with arrows, like a settings screen. Shared by every menu screen so they
    /// all behave identically on a controller.
    /// </summary>
    public sealed class MenuList
    {
        public static readonly Color Highlight = new Color(1f, 0.84f, 0.3f);

        private const float BarEase = 18f;
        private const float SidePadding = 36f;

        private sealed class RowView
        {
            public RectTransform Rect;
            public Text Name;
            public Text Value;
            public string Key; // what the row last showed, to skip redundant text rebuilds
        }

        private readonly List<MenuRow> _rows = new List<MenuRow>();
        private readonly List<RowView> _views = new List<RowView>();
        private readonly RectTransform _container;
        private readonly RectTransform _bar;
        private readonly Image _barImage;
        private readonly float _maxRowHeight;
        private readonly int _fontSize;
        private int _selected;
        private float _barY = float.NaN;
        private float _pulse;

        /// <param name="container">The area the rows fill, top-down. Rows shrink if there are too many to fit.</param>
        public MenuList(RectTransform container, float rowHeight = 52f, int fontSize = 34)
        {
            _container = container;
            _maxRowHeight = rowHeight;
            _fontSize = fontSize;

            _barImage = UiFactory.CreatePanel(container, "SelectionBar", new Color(Highlight.r, Highlight.g, Highlight.b, 0.22f),
                new Vector2(0f, 1f), new Vector2(1f, 1f));
            UiFactory.MakeRounded(_barImage);
            _bar = _barImage.rectTransform;
            _bar.pivot = new Vector2(0.5f, 1f);
        }

        public void Add(MenuRow row) => _rows.Add(row);

        /// <returns>True if the selection or a value changed (for a click sound).</returns>
        public bool Update(IInputSource input, out bool activated)
        {
            activated = false;
            bool changed = false;
            Vector2Int navigate = input.NavigatePressed;

            if (navigate.y != 0) changed = MoveSelection(-navigate.y);

            MenuRow row = Current;
            if (row != null && navigate.x != 0 && row.Change != null)
            {
                row.Change(navigate.x);
                changed = true;
                _pulse = 1f;
            }

            if (row != null && input.ConfirmPressed)
            {
                if (row.Activate != null)
                {
                    row.Activate();
                    activated = true;
                }
                else if (row.Change != null)
                {
                    row.Change(+1);
                    changed = true;
                    _pulse = 1f;
                }
            }

            return changed;
        }

        public void Render(float deltaTime = 0f)
        {
            if (Current == null || !IsSelectable(Current)) MoveSelection(+1);

            int visible = 0;
            foreach (MenuRow row in _rows)
                if (row.Visible()) visible++;

            float available = _container.rect.height;
            float rowHeight = visible > 0 && available > 0f ? Mathf.Min(_maxRowHeight, available / visible) : _maxRowHeight;
            float scale = rowHeight / _maxRowHeight;
            float time = Time.unscaledTime;
            _pulse = Mathf.MoveTowards(_pulse, 0f, deltaTime * 5f);

            float y = 0f;
            float selectedY = 0f;
            for (int i = 0; i < _rows.Count; i++)
            {
                RowView view = ViewFor(i);
                bool show = _rows[i].Visible();
                view.Rect.gameObject.SetActive(show);
                if (!show) continue;

                view.Rect.anchoredPosition = new Vector2(0f, -y);
                view.Rect.sizeDelta = new Vector2(0f, rowHeight);
                bool selected = i == _selected;
                if (selected) selectedY = y;
                Fill(view, _rows[i], selected, scale, time);
                y += rowHeight;
            }

            // The bar glides to the selected row rather than jumping, which makes navigation feel responsive.
            if (float.IsNaN(_barY) || deltaTime <= 0f) _barY = selectedY;
            else _barY = Mathf.Lerp(_barY, selectedY, 1f - Mathf.Exp(-BarEase * deltaTime));
            _bar.anchoredPosition = new Vector2(0f, -_barY);
            _bar.sizeDelta = new Vector2(-8f + _pulse * 12f, rowHeight - 4f);
            Color barColor = Highlight;
            barColor.a = 0.18f + 0.06f * Mathf.Sin(time * 3f) + _pulse * 0.25f;
            _barImage.color = barColor;
            _bar.gameObject.SetActive(Current != null && Current.Visible());
        }

        private void Fill(RowView view, MenuRow row, bool selected, float scale, float time)
        {
            string label = row.Label();
            int baseSize = Mathf.RoundToInt(_fontSize * Mathf.Clamp(scale, 0.7f, 1f));
            // The arrows nudge outwards in a slow rhythm on the selected row: a hint that Left/Right change it.
            string gap = selected && Mathf.Sin(time * 5f) > 0.3f ? "   " : "  ";

            // Rebuilding a Text's mesh is the expensive part of UI, so skip rows whose content hasn't changed.
            string key = label + (selected ? "|S" + gap : "|") + baseSize + "|" + Mathf.RoundToInt(view.Rect.rect.width);
            if (key == view.Key) return;
            view.Key = key;

            // "Name: value" settings rows get two columns; buttons and info lines stay centred.
            int split = row.Change != null ? label.IndexOf(": ", System.StringComparison.Ordinal) : -1;
            bool twoColumns = split > 0;
            view.Value.gameObject.SetActive(twoColumns);

            if (twoColumns)
            {
                string name = label.Substring(0, split);
                string value = label.Substring(split + 2);
                SetLayout(view.Name, TextAnchor.MiddleLeft, SidePadding);
                view.Name.text = UiFactory.Colorize(name, selected ? Color.white : new Color(0.78f, 0.82f, 0.88f));
                view.Value.text = selected ? UiFactory.Colorize("◀" + gap + value + gap + "▶", Highlight) : value;
            }
            else
            {
                SetLayout(view.Name, TextAnchor.MiddleCenter, 0f);
                string arrows = row.Change != null ? "◀" + gap + "{0}" + gap + "▶" : "▶" + gap + "{0}" + gap + "◀";
                view.Name.text = selected ? UiFactory.Colorize(string.Format(arrows, label), Highlight) : label;
            }

            // Long values (device names, e.g. "Human - DualSense Wireless Controller") would run into the
            // name or past the panel edge: measure once and shrink just that row to fit.
            float available = view.Rect.rect.width - SidePadding * 2f - (twoColumns ? 24f : 0f);
            SetFontSize(view, baseSize);
            float needed = view.Name.preferredWidth + (twoColumns ? view.Value.preferredWidth : 0f);
            if (available > 0f && needed > available)
                SetFontSize(view, Mathf.Max(14, Mathf.FloorToInt(baseSize * available / needed)));
        }

        private static void SetFontSize(RowView view, int size)
        {
            view.Name.fontSize = size;
            view.Value.fontSize = size;
        }

        private static void SetLayout(Text text, TextAnchor alignment, float leftPadding)
        {
            text.alignment = alignment;
            text.rectTransform.offsetMin = new Vector2(leftPadding, 0f);
            text.rectTransform.offsetMax = Vector2.zero;
        }

        private RowView ViewFor(int index)
        {
            while (_views.Count <= index)
            {
                RectTransform rect = UiFactory.CreateRect(_container, "Row", new Vector2(0f, 1f), new Vector2(1f, 1f));
                rect.pivot = new Vector2(0.5f, 1f);
                Text name = UiFactory.CreateText(rect, "Name", _fontSize, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
                Text value = UiFactory.CreateText(rect, "Value", _fontSize, TextAnchor.MiddleRight, Vector2.zero, Vector2.one);
                value.rectTransform.offsetMax = new Vector2(-SidePadding, 0f);
                _views.Add(new RowView { Rect = rect, Name = name, Value = value });
            }

            return _views[index];
        }

        /// <summary>Info-only rows (no change or activate action) are shown but skipped by the cursor.</summary>
        private static bool IsSelectable(MenuRow row) => row.Visible() && (row.Change != null || row.Activate != null);

        private MenuRow Current => _selected >= 0 && _selected < _rows.Count ? _rows[_selected] : null;

        private bool MoveSelection(int direction)
        {
            if (_rows.Count == 0) return false;
            int start = _selected;
            do
            {
                _selected = (_selected + direction + _rows.Count) % _rows.Count;
            }
            while (!IsSelectable(_rows[_selected]) && _selected != start);

            return _selected != start;
        }
    }
}
