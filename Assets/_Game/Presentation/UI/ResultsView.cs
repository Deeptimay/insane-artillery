using System.Collections.Generic;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// The end-of-match screen: who won in big letters in their colour, a ranked standings table with one number
    /// per column (so scores are compared at a glance instead of read from sentences), award cards, and the
    /// buttons for what's next. Everything animates in, in reading order.
    /// </summary>
    /// <remarks>Built fresh for each match end, since the row and award counts change.</remarks>
    public sealed class ResultsView
    {
        private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.12f, 0.94f);
        private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
        private static readonly Color Silver = new Color(0.78f, 0.82f, 0.88f);
        private static readonly Color Bronze = new Color(0.82f, 0.55f, 0.32f);
        private static readonly Color Muted = new Color(1f, 1f, 1f, 0.55f);
        private static readonly Color Out = new Color(1f, 0.45f, 0.4f);

        // Timeline, in seconds after Show.
        private const float PanelIn = 0.35f;
        private const float HeadlineAt = 0.15f;
        private const float RowsAt = 0.45f;
        private const float RowStagger = 0.09f;
        private const float RowIn = 0.3f;
        private const float CountSeconds = 0.7f;
        private const float AwardStagger = 0.12f;

        // Panel layout, as fractions of the panel's height (top = 1).
        private const float TableHeaderTop = 0.775f;
        private const float RowsTop = 0.73f;
        private const float RowsBottomWithAwards = 0.35f;
        private const float RowsBottomNoAwards = 0.17f;
        private const float MaxRowHeight = 0.075f;

        private sealed class RowView
        {
            public RectTransform Root;
            public CanvasGroup Group;
            public Text Damage;
            public Text Kills;
            public RectTransform HealthFill;
            public ResultRow Data;
            public float HealthFraction;
        }

        private readonly GameObject _root;
        private readonly CanvasGroup _rootGroup;
        private readonly RectTransform _panel;
        private readonly RectTransform _headline;
        private readonly Image _glow;
        private readonly Image _winnerRim;
        private readonly List<RowView> _rows = new List<RowView>();
        private readonly List<CanvasGroup> _awards = new List<CanvasGroup>();
        private readonly CanvasGroup _footer;
        private readonly Color _color;
        private readonly Fireworks _fireworks;
        private readonly Lanterns _lanterns;
        private float _age;

        public ResultsView(RectTransform parent, ResultsData data, System.Action<Audio.FireworkSound, float> onFireworkSound,
            System.Action<float> onChime)
        {
            _color = data.Color;
            RectTransform root = UiFactory.CreateRect(parent, "Results", Vector2.zero, Vector2.one);
            _root = root.gameObject;
            UiFactory.MakeSubCanvas(root); // it animates every frame for a few seconds: keep that off the HUD's mesh
            _rootGroup = root.gameObject.AddComponent<CanvasGroup>();
            _rootGroup.blocksRaycasts = false;

            UiFactory.CreatePanel(root, "Dim", new Color(0f, 0f, 0.02f, 0.6f), Vector2.zero, Vector2.one);
            // Above the dim but behind the panel, so a burst never hides a score. A draw has no one to celebrate.
            // Calm: lanterns for everyone who played, draw or not. Lively: fireworks for a winner.
            if (!Common.Feel.Lively) _lanterns = new Lanterns(root, data.Color, onChime);
            else if (data.Celebrate) _fireworks = new Fireworks(root, data.Color, onFireworkSound);

            // A soft glow in the winner's colour behind the panel's top, so the colour reads before any text does.
            _glow = UiFactory.CreatePanel(root, "Glow", WithAlpha(_color, 0.3f), new Vector2(0.25f, 0.62f), new Vector2(0.75f, 1.02f));
            _glow.sprite = ProceduralSprites.SoftDot;

            _panel = UiFactory.CreateElevatedPanel(root, "Panel", new Vector2(0.21f, 0.08f), new Vector2(0.79f, 0.92f),
                PanelColor, WithAlpha(_color, 0.55f), out _, 1.4f);

            _headline = BuildHeadline(data);
            BuildTableHeader();

            float rowsBottom = data.Awards.Count > 0 ? RowsBottomWithAwards : RowsBottomNoAwards;
            float rowHeight = Mathf.Min(MaxRowHeight, (RowsTop - rowsBottom) / Mathf.Max(1, data.Rows.Count));
            for (int i = 0; i < data.Rows.Count; i++)
            {
                float top = RowsTop - i * rowHeight;
                _rows.Add(BuildRow(data.Rows[i], i, top - rowHeight * 0.92f, top, out Image rim));
                if (i == 0 && data.Rows[i].Alive) _winnerRim = rim;
            }

            BuildAwards(data.Awards);
            _footer = BuildFooter(data.Prompts);

            Update(0f); // start from the first frame of the animation, not the final layout
        }

        public void Dispose() => Object.Destroy(_root);

        public void Update(float deltaTime)
        {
            _age += deltaTime;
            _fireworks?.Update(deltaTime);
            _lanterns?.Update(deltaTime);

            // Dim and panel: fade in while the panel grows slightly past full size and settles.
            float panelT = Mathf.Clamp01(_age / PanelIn);
            _rootGroup.alpha = Mathf.Min(1f, panelT * 2f);
            _panel.localScale = Vector3.one * Mathf.LerpUnclamped(0.9f, 1f, EaseOutBack(panelT));

            // Headline pops in, then the glow behind it breathes.
            float headT = Mathf.Clamp01((_age - HeadlineAt) / 0.4f);
            _headline.localScale = Vector3.one * Mathf.LerpUnclamped(0.6f, 1f, EaseOutBack(headT));
            float breathe = 0.5f + 0.5f * Mathf.Sin(_age * 2.2f);
            _glow.color = WithAlpha(_color, Mathf.Lerp(0.18f, 0.34f, breathe) * headT);
            _glow.rectTransform.localScale = Vector3.one * Mathf.Lerp(0.95f, 1.06f, breathe);

            for (int i = 0; i < _rows.Count; i++) AnimateRow(_rows[i], _age - RowsAt - i * RowStagger);

            if (_winnerRim != null) _winnerRim.color = WithAlpha(_color, Mathf.Lerp(0.5f, 0.95f, breathe));

            float awardsAt = RowsAt + _rows.Count * RowStagger + RowIn;
            for (int i = 0; i < _awards.Count; i++)
            {
                float t = Mathf.Clamp01((_age - awardsAt - i * AwardStagger) / 0.35f);
                _awards[i].alpha = t;
                _awards[i].transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, EaseOutBack(t));
            }

            float footerAt = awardsAt + _awards.Count * AwardStagger + 0.2f;
            float footerT = Mathf.Clamp01((_age - footerAt) / 0.4f);
            // Once shown, the prompts pulse gently so it's clear the game is waiting for a press.
            _footer.alpha = footerT * Mathf.Lerp(0.75f, 1f, 0.5f + 0.5f * Mathf.Sin(_age * 3f));
        }

        private void AnimateRow(RowView row, float time)
        {
            // Slide in from the right and fade; then the numbers count up and the health bar fills.
            float t = Mathf.Clamp01(time / RowIn);
            row.Group.alpha = t * (row.Data.Alive ? 1f : 0.7f);
            row.Root.anchoredPosition = new Vector2((1f - EaseOutCubic(t)) * 80f, 0f);

            float count = EaseOutCubic(Mathf.Clamp01((time - RowIn * 0.5f) / CountSeconds));
            UiFactory.SetText(row.Damage, Mathf.RoundToInt(row.Data.Damage * count).ToString());
            UiFactory.SetText(row.Kills, Mathf.RoundToInt(row.Data.Kills * count).ToString());
            if (row.HealthFill != null) row.HealthFill.anchorMax = new Vector2(row.HealthFraction * count, 1f);
        }

        private RectTransform BuildHeadline(ResultsData data)
        {
            Text label = UiFactory.CreateText(_panel, "MatchOver", 22, TextAnchor.MiddleCenter, new Vector2(0f, 0.925f), new Vector2(1f, 0.97f));
            label.text = "MATCH OVER";
            label.color = Muted;

            Text headline = UiFactory.CreateText(_panel, "Headline", 68, TextAnchor.MiddleCenter, new Vector2(0f, 0.835f), new Vector2(1f, 0.93f));
            headline.text = data.Headline;
            headline.fontStyle = FontStyle.Bold;
            headline.color = Color.Lerp(_color, Color.white, 0.15f);
            var outline = headline.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.6f);
            outline.effectDistance = new Vector2(2f, -2f);

            if (!string.IsNullOrEmpty(data.Subtitle))
            {
                Text subtitle = UiFactory.CreateText(_panel, "Subtitle", 24, TextAnchor.MiddleCenter, new Vector2(0f, 0.8f), new Vector2(1f, 0.84f));
                subtitle.text = data.Subtitle;
                subtitle.color = new Color(1f, 1f, 1f, 0.75f);
            }

            return headline.rectTransform;
        }

        // Column positions (fractions of the row's width), shared by the header and every row.
        private static readonly Vector2 RankColumn = new Vector2(0.03f, 0.1f);
        private static readonly Vector2 NameColumn = new Vector2(0.15f, 0.5f);
        private static readonly Vector2 DamageColumn = new Vector2(0.5f, 0.64f);
        private static readonly Vector2 KillsColumn = new Vector2(0.64f, 0.76f);
        private static readonly Vector2 HealthColumn = new Vector2(0.79f, 0.96f);
        private const float RowInset = 0.05f; // rows sit this far in from the panel's sides

        private void BuildTableHeader()
        {
            RectTransform header = UiFactory.CreateRect(_panel, "TableHeader", new Vector2(RowInset, TableHeaderTop - 0.035f), new Vector2(1f - RowInset, TableHeaderTop));
            HeaderLabel(header, "#", RankColumn, TextAnchor.MiddleCenter);
            HeaderLabel(header, "PLAYER", NameColumn, TextAnchor.MiddleLeft);
            HeaderLabel(header, "DAMAGE", DamageColumn, TextAnchor.MiddleCenter);
            HeaderLabel(header, "KILLS", KillsColumn, TextAnchor.MiddleCenter);
            HeaderLabel(header, "HEALTH", HealthColumn, TextAnchor.MiddleCenter);
            UiFactory.CreatePanel(header, "Rule", new Color(1f, 1f, 1f, 0.12f), new Vector2(0f, 0f), new Vector2(1f, 0f))
                .rectTransform.sizeDelta = new Vector2(0f, 2f);
        }

        private static void HeaderLabel(RectTransform parent, string text, Vector2 column, TextAnchor anchor)
        {
            Text label = UiFactory.CreateText(parent, text, 18, anchor, new Vector2(column.x, 0f), new Vector2(column.y, 1f));
            label.text = text;
            label.fontStyle = FontStyle.Bold;
            label.color = Muted;
        }

        private RowView BuildRow(ResultRow data, int place, float bottom, float top, out Image rim)
        {
            bool winner = place == 0 && data.Alive;
            RectTransform slot = UiFactory.CreateRect(_panel, "Row", new Vector2(RowInset, bottom), new Vector2(1f - RowInset, top));
            // The slot holds the place; the row inside it is what slides, so the layout never shifts.
            RectTransform root = UiFactory.CreateRect(slot, "Content", Vector2.zero, Vector2.one);
            var group = root.gameObject.AddComponent<CanvasGroup>();

            Image back = UiFactory.CreatePanel(root, "Back", winner ? WithAlpha(data.Color, 0.2f) : new Color(1f, 1f, 1f, 0.05f), Vector2.zero, Vector2.one);
            UiFactory.MakeRounded(back, 0.6f);
            rim = null;
            if (winner)
            {
                // A coloured edge on the left marks the winning row (pulsed in Update).
                rim = UiFactory.CreatePanel(root, "Rim", data.Color, new Vector2(0f, 0.12f), new Vector2(0f, 0.88f));
                rim.rectTransform.sizeDelta = new Vector2(6f, 0f);
                rim.rectTransform.anchoredPosition = new Vector2(3f, 0f);
                UiFactory.MakeRounded(rim, 0.3f);
            }

            // Place badge: a medal-coloured ball with the number on it. The fitter keeps it round at any row height.
            Image badge = UiFactory.CreatePanel(root, "Place", PlaceColor(place), new Vector2(Mid(RankColumn), 0.14f), new Vector2(Mid(RankColumn), 0.86f));
            badge.sprite = ProceduralSprites.ShadedBall;
            var fitter = badge.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.HeightControlsWidth;
            fitter.aspectRatio = 1f;
            Text number = UiFactory.CreateText(badge.rectTransform, "Number", 24, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            number.text = (place + 1).ToString();
            number.fontStyle = FontStyle.Bold;
            number.color = place < 3 ? new Color(0.1f, 0.08f, 0.05f) : Color.white; // dark on a medal, light on grey

            // Player colour swatch, then the name and its tag.
            Image swatch = UiFactory.CreatePanel(root, "Swatch", data.Color, new Vector2(NameColumn.x - 0.035f, 0.25f), new Vector2(NameColumn.x - 0.015f, 0.75f));
            UiFactory.MakeRounded(swatch, 0.25f);
            Text name = UiFactory.CreateText(root, "Name", 28, TextAnchor.MiddleLeft, new Vector2(NameColumn.x, 0f), new Vector2(NameColumn.y, 1f));
            name.text = string.IsNullOrEmpty(data.Tag) ? data.Name : $"{data.Name}  <size=18><color=#FFFFFF99>{data.Tag}</color></size>";
            name.fontStyle = winner ? FontStyle.Bold : FontStyle.Normal;
            name.horizontalOverflow = HorizontalWrapMode.Wrap;
            name.resizeTextForBestFit = true;
            name.resizeTextMinSize = 16;
            name.resizeTextMaxSize = 28;

            Text damage = Number(root, "Damage", DamageColumn, Color.white);
            Text kills = Number(root, "Kills", KillsColumn, data.Kills > 0 ? Gold : Color.white);

            RectTransform healthFill = null;
            float healthFraction = data.MaxHealth > 0 ? Mathf.Clamp01(data.Health / (float)data.MaxHealth) : 0f;
            if (data.Alive)
            {
                RectTransform bar = UiFactory.CreateGlossBar(root, "Health", new Vector2(HealthColumn.x, 0.3f), new Vector2(HealthColumn.y, 0.7f),
                    HealthColor(healthFraction), out _);
                healthFill = bar;
                Text value = UiFactory.CreateText(root, "HealthValue", 18, TextAnchor.MiddleCenter, new Vector2(HealthColumn.x, 0.3f), new Vector2(HealthColumn.y, 0.7f));
                value.text = data.Health.ToString();
                value.fontStyle = FontStyle.Bold;
            }
            else
            {
                Text gone = UiFactory.CreateText(root, "Out", 22, TextAnchor.MiddleCenter, new Vector2(HealthColumn.x, 0f), new Vector2(HealthColumn.y, 1f));
                gone.text = "DESTROYED";
                gone.fontStyle = FontStyle.Bold;
                gone.color = Out;
            }

            return new RowView
            {
                Root = root, Group = group, Damage = damage, Kills = kills, HealthFill = healthFill, Data = data,
                HealthFraction = healthFraction,
            };
        }

        private static Text Number(RectTransform row, string name, Vector2 column, Color color)
        {
            Text text = UiFactory.CreateText(row, name, 30, TextAnchor.MiddleCenter, new Vector2(column.x, 0f), new Vector2(column.y, 1f));
            text.fontStyle = FontStyle.Bold;
            text.color = color;
            text.text = "0";
            return text;
        }

        private void BuildAwards(List<ResultAward> awards)
        {
            if (awards.Count == 0) return;

            Text label = UiFactory.CreateText(_panel, "AwardsLabel", 18, TextAnchor.MiddleCenter, new Vector2(0f, 0.3f), new Vector2(1f, 0.335f));
            label.text = Common.Feel.Lively ? "AWARDS" : "WELL PLAYED";
            label.fontStyle = FontStyle.Bold;
            label.color = Muted;

            // Cards share the width evenly, however many there are.
            const float left = RowInset, right = 1f - RowInset, gap = 0.015f;
            float width = (right - left - gap * (awards.Count - 1)) / awards.Count;
            for (int i = 0; i < awards.Count; i++)
            {
                ResultAward award = awards[i];
                float x = left + i * (width + gap);
                RectTransform card = UiFactory.CreateRect(_panel, "Award", new Vector2(x, 0.145f), new Vector2(x + width, 0.29f));
                var group = card.gameObject.AddComponent<CanvasGroup>();
                Image back = UiFactory.CreatePanel(card, "Back", new Color(1f, 1f, 1f, 0.06f), Vector2.zero, Vector2.one);
                UiFactory.MakeRounded(back, 0.6f);
                Image top = UiFactory.CreatePanel(card, "Accent", WithAlpha(Gold, 0.85f), new Vector2(0.08f, 1f), new Vector2(0.92f, 1f));
                top.rectTransform.sizeDelta = new Vector2(0f, 3f);
                top.rectTransform.anchoredPosition = new Vector2(0f, -2f);

                Text title = UiFactory.CreateText(card, "Title", 18, TextAnchor.MiddleCenter, new Vector2(0.04f, 0.66f), new Vector2(0.96f, 0.94f));
                title.text = award.Title;
                title.fontStyle = FontStyle.Bold;
                title.color = Gold;
                FitLine(title, 11, 18);
                Text who = UiFactory.CreateText(card, "Winner", 24, TextAnchor.MiddleCenter, new Vector2(0.04f, 0.34f), new Vector2(0.96f, 0.66f));
                who.text = award.Winner;
                who.color = Color.Lerp(award.Color, Color.white, 0.2f);
                who.fontStyle = FontStyle.Bold;
                FitLine(who, 14, 24);
                Text value = UiFactory.CreateText(card, "Value", 18, TextAnchor.MiddleCenter, new Vector2(0.04f, 0.06f), new Vector2(0.96f, 0.34f));
                value.text = award.Value;
                value.color = new Color(1f, 1f, 1f, 0.7f);
                FitLine(value, 12, 18);
                _awards.Add(group);
            }
        }

        private CanvasGroup BuildFooter(List<(string Button, string Action)> prompts)
        {
            RectTransform footer = UiFactory.CreateRect(_panel, "Footer", new Vector2(0.1f, 0.035f), new Vector2(0.9f, 0.105f));
            var group = footer.gameObject.AddComponent<CanvasGroup>();
            float width = 1f / Mathf.Max(1, prompts.Count);
            for (int i = 0; i < prompts.Count; i++)
            {
                // A key cap with the button's name, then what it does.
                RectTransform slot = UiFactory.CreateRect(footer, "Prompt", new Vector2(i * width, 0f), new Vector2((i + 1) * width, 1f));
                Image key = UiFactory.CreatePanel(slot, "Key", new Color(1f, 1f, 1f, 0.14f), new Vector2(0.1f, 0.12f), new Vector2(0.42f, 0.88f));
                UiFactory.MakeRounded(key, 0.5f);
                Text button = UiFactory.CreateText(key.rectTransform, "Button", 22, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
                button.text = prompts[i].Button;
                button.fontStyle = FontStyle.Bold;
                FitLine(button, 12, 22);
                Text action = UiFactory.CreateText(slot, "Action", 26, TextAnchor.MiddleLeft, new Vector2(0.46f, 0f), new Vector2(1f, 1f));
                action.text = prompts[i].Action;
                action.fontStyle = FontStyle.Bold;
            }

            return group;
        }

        /// <summary>Shrinks a one-line label to fit its box instead of spilling out.</summary>
        private static void FitLine(Text text, int min, int max)
        {
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = min;
            text.resizeTextMaxSize = max;
        }

        private static Color PlaceColor(int place)
        {
            if (place == 0) return Gold;
            if (place == 1) return Silver;
            if (place == 2) return Bronze;
            return new Color(0.35f, 0.38f, 0.45f);
        }

        private static Color HealthColor(float fraction) => fraction > 0.5f
            ? Color.Lerp(new Color(1f, 0.85f, 0.3f), new Color(0.4f, 0.9f, 0.45f), (fraction - 0.5f) * 2f)
            : Color.Lerp(new Color(1f, 0.35f, 0.3f), new Color(1f, 0.85f, 0.3f), fraction * 2f);

        private static float Mid(Vector2 column) => (column.x + column.y) * 0.5f;
        private static Color WithAlpha(Color c, float a) => new Color(c.r, c.g, c.b, a);
        private static float EaseOutCubic(float t) => 1f - (1f - t) * (1f - t) * (1f - t);

        /// <summary>Overshoots a little past 1 and settles back: a springy "pop".</summary>
        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            float u = t - 1f;
            return 1f + c3 * u * u * u + c1 * u * u;
        }
    }
}
