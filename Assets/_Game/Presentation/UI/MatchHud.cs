using System;
using System.Collections.Generic;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// In-match HUD: a card per player (health at a glance), a wind gauge, the aiming panel (weapon, angle dial,
    /// power and fuel bars), a banner for announcements, button hints and the pause/results overlay.
    /// The controller decides what to show; this class only lays it out and animates it.
    /// </summary>
    /// <remarks>
    /// Bars are drawn by moving an Image's anchors (0..1 of its parent) rather than scaling, so they stay crisp
    /// at every resolution. All sizes are in the 1920x1080 reference space of the CanvasScaler.
    /// </remarks>
    public sealed class MatchHud : IDisposable
    {
        private const float AnnouncementSeconds = 2f;

        /// <summary>Screen height fractions the HUD covers (aim panel + hints, player cards + turn label).</summary>
        public const float CoveredBottom = 0.18f;
        public const float CoveredTop = 0.13f;
        private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.11f, 0.82f);
        private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
        private const int FuelCells = 10;

        private sealed class CardView
        {
            public RectTransform Root;
            public Image Rim;
            public CanvasGroup Group;
            public Image Stripe;
            public Text Name;
            public Text Tag;
            public Text Health;
            public RectTransform HealthFill;
            public Image HealthFillImage;
            public float ShownHealth = -1f;
        }

        private sealed class AimView
        {
            public RectTransform Root;
            public Image Rim;
            public CanvasGroup Group;
            public Text Title;
            public Text Weapon;
            public Text Ammo;
            public RectTransform Needle;
            public Text Angle;
            public RectTransform PowerFill;
            public Image PowerFillImage;
            public Text Power;
            public GameObject FuelGroup;
            public Image[] FuelCells;
        }

        private readonly RectTransform _root;
        private readonly RectTransform _cardsArea;
        private readonly List<CardView> _cards = new List<CardView>();
        private readonly RectTransform _aimArea;
        private readonly List<AimView> _aimPanels = new List<AimView>();
        private const int WindChevronCount = 5;
        private readonly RectTransform _windLane;
        private readonly Image _windCalm;
        private readonly RectTransform[] _windChevrons;
        private readonly Image[] _windChevronImages;
        private readonly Image[] _windGlows;
        private readonly Image[] _windStreaks;
        private readonly Text _windWord;
        private float _windFraction;
        private ResultsView _results;
        private bool _windIsCalm = true;
        private float _windFlow;
        private readonly Text _windText;
        private readonly Text _turn;
        private readonly Text _hints;
        private readonly RectTransform _banner;
        private readonly Image _bannerBack;
        private readonly Text _announcement;
        private readonly GameObject _overlayShade;
        private readonly Text _overlay;
        private float _announcementTimer;
        private readonly Text _tip;
        private readonly EventFeed _feed;
        private float _tipTimer;
        private const float TipSeconds = 3.5f;

        // Several things can happen in one frame (a shot lands, the commentator speaks, the next turn starts, a
        // crate drops). Each banner stays up at least MinBannerSeconds; later ones wait their turn.
        private const float MinBannerSeconds = 1f;
        private const int MaxQueuedBanners = 3;
        private readonly Queue<(string message, Color color)> _queuedBanners = new Queue<(string, Color)>();

        public MatchHud(RectTransform parent)
        {
            _root = UiFactory.CreateRect(parent, "MatchHud", Vector2.zero, Vector2.one);

            _cardsArea = UiFactory.CreateRect(_root, "Cards", new Vector2(0.01f, 0.905f), new Vector2(0.72f, 0.99f));
            UiFactory.MakeSubCanvas(_cardsArea);

            // Wind gauge: an arrow that points the way the wind blows and grows with its strength, with chevrons
            // streaming past it (faster in stronger wind), the speed, and a word for how strong it is.
            RectTransform windPanel = UiFactory.CreateElevatedPanel(_root, "Wind", new Vector2(0.74f, 0.905f), new Vector2(0.99f, 0.99f), PanelColor);
            Text windLabel = UiFactory.CreateText(windPanel, "Label", 20, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.52f), new Vector2(0.3f, 0.95f));
            windLabel.text = "WIND";
            windLabel.color = new Color(1f, 1f, 1f, 0.7f);
            _windWord = UiFactory.CreateText(windPanel, "Strength", 20, TextAnchor.MiddleLeft, new Vector2(0.05f, 0.08f), new Vector2(0.3f, 0.52f));
            _windWord.fontStyle = FontStyle.Bold;
            FitText(_windWord, 12, 20);
            _windText = UiFactory.CreateText(windPanel, "Value", 30, TextAnchor.MiddleRight, new Vector2(0.78f, 0.1f), new Vector2(0.95f, 0.9f));
            _windText.fontStyle = FontStyle.Bold;
            FitText(_windText, 16, 30);

            RectTransform lane = UiFactory.CreateRect(windPanel, "ArrowLane", new Vector2(0.31f, 0.14f), new Vector2(0.77f, 0.86f));
            Image laneBack = UiFactory.CreatePanel(lane, "Lane", new Color(0.01f, 0.02f, 0.04f, 0.45f), Vector2.zero, Vector2.one);
            laneBack.sprite = ProceduralSprites.BarTrack;
            laneBack.type = Image.Type.Sliced;
            // The moving arrows are the whole indicator: how many, how big, how bright and how fast all follow the
            // wind's strength, and they stream the way it blows.
            _windChevrons = new RectTransform[WindChevronCount];
            _windChevronImages = new Image[WindChevronCount];
            _windGlows = new Image[WindChevronCount];
            _windStreaks = new Image[WindChevronCount];
            for (int i = 0; i < WindChevronCount; i++)
            {
                RectTransform slot = UiFactory.CreateRect(lane, "WindArrow", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f));
                // Children are drawn in order: streak and glow first, the arrow on top. All live in the arrow's
                // rotated space, where "behind" is +y (the sprite points down).
                _windStreaks[i] = UiFactory.CreatePanel(slot, "Streak", Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                _windStreaks[i].sprite = ProceduralSprites.SoftDot;
                _windGlows[i] = UiFactory.CreatePanel(slot, "Glow", Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                _windGlows[i].sprite = ProceduralSprites.SoftDot;
                Image chevron = UiFactory.CreatePanel(slot, "Chevron", Color.white, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
                chevron.sprite = ProceduralSprites.Chevron;
                chevron.rectTransform.sizeDelta = new Vector2(22f, 22f);
                _windChevrons[i] = slot;
                _windChevronImages[i] = chevron;
            }

            _windCalm = UiFactory.CreatePanel(lane, "Calm", new Color(1f, 1f, 1f, 0.6f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            _windCalm.sprite = ProceduralSprites.Ring;
            _windCalm.rectTransform.sizeDelta = new Vector2(26f, 26f);
            _windLane = lane;
            UiFactory.MakeSubCanvas(lane);

            _turn = UiFactory.CreateText(_root, "Turn", 24, TextAnchor.MiddleRight, new Vector2(0.6f, 0.87f), new Vector2(0.985f, 0.905f));
            _turn.color = new Color(1f, 1f, 1f, 0.85f);

            _aimArea = UiFactory.CreateRect(_root, "AimPanels", new Vector2(0.14f, 0.05f), new Vector2(0.86f, 0.175f));
            UiFactory.MakeSubCanvas(_aimArea);

            // Side feed for match news, just under the wind gauge and the practice/turn line.
            _feed = new EventFeed(_root, 0.84f);

            // Weapon tip: one line just above the aim panels, shown when a player picks a weapon.
            _tip = UiFactory.CreateText(_root, "WeaponTip", 24, TextAnchor.MiddleCenter, new Vector2(0.14f, 0.178f), new Vector2(0.86f, 0.215f));
            _tip.fontStyle = FontStyle.Bold;
            var tipOutline = _tip.gameObject.AddComponent<Outline>();
            tipOutline.effectColor = new Color(0f, 0f, 0f, 0.75f);
            tipOutline.effectDistance = new Vector2(2f, -2f);
            _tip.gameObject.SetActive(false);

            _hints = UiFactory.CreateText(_root, "Hints", 22, TextAnchor.MiddleCenter, new Vector2(0.02f, 0f), new Vector2(0.98f, 0.045f));
            _hints.color = new Color(1f, 1f, 1f, 0.8f);
            // The full control list is long on controllers ("Square / right stick ..."): shrink to fit, never clip.
            FitText(_hints, 14, 22);

            // Announcement banner: a dark stripe across the screen with large text that pops in.
            _bannerBack = UiFactory.CreatePanel(_root, "Banner", new Color(0f, 0f, 0f, 0.45f), new Vector2(0f, 0.67f), new Vector2(1f, 0.77f));
            _bannerBack.sprite = ProceduralSprites.BannerFade; // fades out towards the screen edges
            _banner = _bannerBack.rectTransform;
            _announcement = UiFactory.CreateText(_banner, "Announcement", 60, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one);
            _announcement.fontStyle = FontStyle.Bold;
            var outline = _announcement.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.7f);
            outline.effectDistance = new Vector2(3f, -3f);
            _banner.gameObject.SetActive(false);

            // Pause and results: the whole match dims behind a floating panel, so the panel is clearly in front.
            _overlayShade = UiFactory.CreateRect(_root, "Overlay", Vector2.zero, Vector2.one).gameObject;
            UiFactory.CreatePanel(_overlayShade.transform, "Dim", new Color(0f, 0f, 0.02f, 0.5f), Vector2.zero, Vector2.one);
            UiFactory.CreateElevatedPanel(_overlayShade.transform, "Panel", new Vector2(0.2f, 0.18f), new Vector2(0.8f, 0.82f),
                new Color(0.05f, 0.07f, 0.12f, 0.92f), new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.4f);
            _overlay = UiFactory.CreateText(_root, "Overlay", 40, TextAnchor.MiddleCenter, new Vector2(0.2f, 0.18f), new Vector2(0.8f, 0.82f));
            HideOverlay();
        }

        public void SetCards(IReadOnlyList<PlayerCardData> cards)
        {
            while (_cards.Count < cards.Count) _cards.Add(CreateCard());
            for (int i = 0; i < _cards.Count; i++)
            {
                CardView view = _cards[i];
                bool used = i < cards.Count;
                view.Root.gameObject.SetActive(used);
                if (!used) continue;

                // Cards share the bar evenly, up to a comfortable maximum width.
                float width = Mathf.Min(1f / cards.Count, 0.2f);
                view.Root.anchorMin = new Vector2(i * width, 0f);
                view.Root.anchorMax = new Vector2((i + 1) * width, 1f);
                FillCard(view, cards[i]);
            }
        }

        public void SetWind(float wind, float maxWind)
        {
            _windFraction = maxWind > 0f ? Mathf.Clamp(wind / maxWind, -1f, 1f) : 0f;
            float strength = Mathf.Abs(_windFraction);
            bool calm = Mathf.Abs(wind) < 0.05f;
            Color tint = WindColor(strength);

            UiFactory.SetText(_windText, calm ? "0" : Mathf.Abs(wind).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            UiFactory.SetText(_windWord, calm ? "CALM" : strength < 0.35f ? "LIGHT" : strength < 0.7f ? "BREEZY" : "STRONG");
            _windWord.color = tint;

            _windIsCalm = calm;
            _windCalm.gameObject.SetActive(calm);
        }

        /// <summary>Calm blue through yellow to a hot orange for a gale.</summary>
        private static Color WindColor(float strength) => strength < 0.5f
            ? Color.Lerp(new Color(0.55f, 0.85f, 1f), new Color(1f, 0.88f, 0.35f), strength * 2f)
            : Color.Lerp(new Color(1f, 0.88f, 0.35f), new Color(1f, 0.45f, 0.2f), (strength - 0.5f) * 2f);

        /// <summary>
        /// Arrows stream through the lane in the wind's direction: 2 in a light wind up to 5 in a gale, growing,
        /// brightening and speeding up with it. The wind is fixed per match, so the count never flickers.
        /// </summary>
        private void AnimateWind(float deltaTime)
        {
            float strength = Mathf.Abs(_windFraction);
            float direction = _windFraction < 0f ? -1f : 1f;
            _windFlow = Mathf.Repeat(_windFlow + deltaTime * Mathf.Lerp(0.3f, 1.6f, strength), 1f);
            float width = _windLane.rect.width;
            float laneHeight = Mathf.Max(16f, _windLane.rect.height);
            float size = Mathf.Min(laneHeight * 0.9f, Mathf.Lerp(16f, 30f, strength));
            int count = _windIsCalm ? 0 : Mathf.Clamp(2 + Mathf.RoundToInt(strength * 3f), 2, WindChevronCount);
            Color tint = WindColor(strength);
            float peakAlpha = Mathf.Lerp(0.55f, 1f, strength);
            for (int i = 0; i < WindChevronCount; i++)
            {
                bool show = i < count;
                if (_windChevrons[i].gameObject.activeSelf != show) _windChevrons[i].gameObject.SetActive(show);
                if (!show) continue;

                float t = Mathf.Repeat(_windFlow + i / (float)count, 1f);
                float x = direction > 0f ? t * width : (1f - t) * width;
                _windChevrons[i].anchoredPosition = new Vector2(x, 0f);
                _windChevronImages[i].rectTransform.sizeDelta = new Vector2(size, size);
                _windGlows[i].rectTransform.sizeDelta = new Vector2(size * 1.9f, size * 1.9f);
                // The streak lengthens with the wind, so a gale visibly rushes.
                float streak = size * Mathf.Lerp(0.6f, 2.2f, strength);
                _windStreaks[i].rectTransform.sizeDelta = new Vector2(size * 0.32f, streak);
                _windStreaks[i].rectTransform.anchoredPosition = new Vector2(0f, size * 0.2f + streak * 0.5f);
                // The chevron sprite points down: turned a quarter it points along the wind.
                _windChevrons[i].localRotation = Quaternion.Euler(0f, 0f, direction > 0f ? 90f : -90f);
                float fade = Mathf.Sin(t * Mathf.PI); // fade in at one end, out at the other
                _windChevronImages[i].color = new Color(tint.r, tint.g, tint.b, fade * peakAlpha);
                _windGlows[i].color = new Color(tint.r, tint.g, tint.b, fade * peakAlpha * 0.35f);
                _windStreaks[i].color = new Color(tint.r, tint.g, tint.b, fade * peakAlpha * Mathf.Lerp(0.15f, 0.4f, strength));
            }
        }

        public void SetTurn(string value) => UiFactory.SetText(_turn, value);
        public void SetHints(string value) => UiFactory.SetText(_hints, value);

        /// <summary>Zero panels hides the area (e.g. while a shell is flying).</summary>
        public void SetAimPanels(IReadOnlyList<AimPanelData> panels)
        {
            while (_aimPanels.Count < panels.Count) _aimPanels.Add(CreateAimPanel());
            float scale = panels.Count <= 1 ? 1f : panels.Count == 2 ? 0.9f : 0.75f;
            // Up to 4 panels share the middle; more spread across the whole width so none get cramped.
            bool wide = panels.Count > 4;
            _aimArea.anchorMin = new Vector2(wide ? 0.01f : 0.14f, _aimArea.anchorMin.y);
            _aimArea.anchorMax = new Vector2(wide ? 0.99f : 0.86f, _aimArea.anchorMax.y);
            for (int i = 0; i < _aimPanels.Count; i++)
            {
                AimView view = _aimPanels[i];
                bool used = i < panels.Count;
                view.Root.gameObject.SetActive(used);
                if (!used) continue;

                // One panel sits centred at a fixed width; several share the area side by side.
                if (panels.Count == 1)
                {
                    view.Root.anchorMin = new Vector2(0.2f, 0f);
                    view.Root.anchorMax = new Vector2(0.8f, 1f);
                }
                else
                {
                    view.Root.anchorMin = new Vector2(i / (float)panels.Count, 0f);
                    view.Root.anchorMax = new Vector2((i + 1) / (float)panels.Count, 1f);
                }

                view.Root.offsetMin = new Vector2(6f, 0f);
                view.Root.offsetMax = new Vector2(-6f, 0f);
                FillAim(view, panels[i], scale);
            }
        }

        public void Announce(string message) => Announce(message, Color.white);

        public void Announce(string message, Color color)
        {
            bool busy = _announcementTimer > AnnouncementSeconds - MinBannerSeconds;
            if (busy || _queuedBanners.Count > 0)
            {
                if (_queuedBanners.Count >= MaxQueuedBanners) _queuedBanners.Dequeue(); // stale news goes first
                _queuedBanners.Enqueue((message, color));
                return;
            }

            ShowBanner(message, color);
        }

        private void ShowBanner(string message, Color color)
        {
            _announcement.text = message;
            _announcement.color = color;
            _announcementTimer = AnnouncementSeconds;
            _banner.gameObject.SetActive(true);
        }

        /// <summary>Small news at the side of the screen (kills, respawns, pickups): never covers the battlefield.</summary>
        public void Notify(string message, Color accent) => _feed.Notify(message, accent);

        /// <summary>Replaces any tip showing (tips follow quick weapon cycling rather than queueing up).</summary>
        public void ShowTip(string message, Color color)
        {
            UiFactory.SetText(_tip, message);
            _tip.color = color;
            _tipTimer = TipSeconds;
            _tip.gameObject.SetActive(true);
        }

        public void ShowOverlay(string message)
        {
            UiFactory.SetText(_overlay, message);
            _overlay.gameObject.SetActive(true);
            _overlayShade.SetActive(true);
        }

        public void HideOverlay()
        {
            _overlay.gameObject.SetActive(false);
            _overlayShade.SetActive(false);
        }

        /// <summary>The end-of-match screen, on top of everything else; replaces any earlier one.</summary>
        public void ShowResults(ResultsData data, System.Action onFireworkBurst = null)
        {
            HideResults();
            _results = new ResultsView(_root, data, onFireworkBurst);
        }

        public void HideResults()
        {
            _results?.Dispose();
            _results = null;
        }

        public void Update(float deltaTime)
        {
            _results?.Update(deltaTime);
            _feed.Update(deltaTime);
            AnimateWind(deltaTime);

            if (_tipTimer > 0f)
            {
                _tipTimer -= deltaTime;
                Color tip = _tip.color;
                tip.a = Mathf.Clamp01(_tipTimer / 0.5f);
                _tip.color = tip;
                if (_tipTimer <= 0f) _tip.gameObject.SetActive(false);
            }

            if (_queuedBanners.Count > 0 && _announcementTimer <= AnnouncementSeconds - MinBannerSeconds)
            {
                (string message, Color color) next = _queuedBanners.Dequeue();
                ShowBanner(next.message, next.color);
            }

            if (_announcementTimer > 0f)
            {
                _announcementTimer -= deltaTime;
                float age = AnnouncementSeconds - _announcementTimer;
                // Pop in (overshoot, then settle), hold, then fade out.
                float pop = age < 0.18f ? Mathf.Lerp(1.35f, 1f, age / 0.18f) : 1f;
                float alpha = Mathf.Clamp01(_announcementTimer / 0.4f) * Mathf.Clamp01(age / 0.1f);
                _announcement.rectTransform.localScale = new Vector3(pop, pop, 1f);
                Color text = _announcement.color;
                text.a = alpha;
                _announcement.color = text;
                _bannerBack.color = new Color(0f, 0f, 0f, 0.45f * alpha);
                if (_announcementTimer <= 0f) _banner.gameObject.SetActive(false);
            }

            // Health bars slide down to their new value, so a hit is seen happening rather than just a jump.
            foreach (CardView card in _cards)
            {
                if (!card.Root.gameObject.activeSelf || card.ShownHealth < 0f) continue;
                card.HealthFill.anchorMax = new Vector2(card.ShownHealth, 1f);
            }
        }

        public void Dispose() => UnityEngine.Object.Destroy(_root.gameObject);

        private CardView CreateCard()
        {
            // The rim marks whose turn it is, in the player's colour (see Highlight).
            RectTransform root = UiFactory.CreateElevatedPanel(_cardsArea, "Card", Vector2.zero, Vector2.one, PanelColor, Gold,
                out Image rim, 1f);
            var view = new CardView { Root = root, Rim = rim, Group = root.gameObject.AddComponent<CanvasGroup>() };
            root.offsetMin = new Vector2(6f, 0f);
            root.offsetMax = new Vector2(-6f, 0f);

            view.Stripe = UiFactory.CreatePanel(root, "Stripe", Color.white, new Vector2(0f, 0.12f), new Vector2(0f, 0.88f));
            view.Stripe.rectTransform.offsetMin = new Vector2(8f, 0f);
            view.Stripe.rectTransform.offsetMax = new Vector2(16f, 0f);
            UiFactory.MakeRounded(view.Stripe, 0.3f);

            view.Name = UiFactory.CreateText(root, "Name", 24, TextAnchor.MiddleLeft, new Vector2(0f, 0.48f), new Vector2(0.75f, 1f));
            view.Name.rectTransform.offsetMin = new Vector2(24f, 0f);
            view.Name.fontStyle = FontStyle.Bold;
            view.Tag = UiFactory.CreateText(root, "Tag", 18, TextAnchor.MiddleRight, new Vector2(0.6f, 0.48f), new Vector2(1f, 1f));
            view.Tag.rectTransform.offsetMax = new Vector2(-10f, 0f);
            view.Tag.color = new Color(1f, 1f, 1f, 0.7f);

            view.HealthFill = UiFactory.CreateGlossBar(root, "HealthTrack", new Vector2(0f, 0.16f), new Vector2(0.72f, 0.42f),
                Color.green, out view.HealthFillImage);
            ((RectTransform)view.HealthFill.parent).offsetMin = new Vector2(24f, 0f);
            view.Health = UiFactory.CreateText(root, "HP", 20, TextAnchor.MiddleRight, new Vector2(0.72f, 0.05f), new Vector2(1f, 0.5f));
            view.Health.rectTransform.offsetMax = new Vector2(-10f, 0f);
            return view;
        }

        private static void FillCard(CardView view, PlayerCardData data)
        {
            Highlight(view.Root, view.Group, view.Rim, data.Color, data.Active, data.Alive, 1f);
            view.Stripe.color = data.Alive ? data.Color : new Color(0.4f, 0.4f, 0.4f);
            UiFactory.SetText(view.Name, UiFactory.Colorize(data.Name, data.Alive ? Color.white : new Color(0.6f, 0.6f, 0.6f)));
            UiFactory.SetText(view.Tag, data.Alive ? data.Tag : "OUT");
            UiFactory.SetText(view.Health, data.Alive ? data.Health.ToString() : "-");

            float target = data.MaxHealth > 0 ? Mathf.Clamp01(data.Health / (float)data.MaxHealth) : 0f;
            view.ShownHealth = view.ShownHealth < 0f ? target : Mathf.MoveTowards(view.ShownHealth, target, Time.unscaledDeltaTime * 0.8f);
            // Green when healthy, through yellow, to red when nearly gone.
            view.HealthFillImage.color = view.ShownHealth > 0.5f
                ? Color.Lerp(new Color(1f, 0.85f, 0.2f), new Color(0.35f, 0.9f, 0.4f), (view.ShownHealth - 0.5f) * 2f)
                : Color.Lerp(new Color(0.95f, 0.25f, 0.2f), new Color(1f, 0.85f, 0.2f), view.ShownHealth * 2f);
        }

        /// <summary>
        /// One rule for the top cards and the bottom panels, so they always agree: the active player is full
        /// brightness, a little larger, with a glowing rim in their colour; everyone else is dimmed with a faint rim;
        /// destroyed players fade further.
        /// </summary>
        private static void Highlight(RectTransform root, CanvasGroup group, Image rim, Color color, bool active, bool alive,
            float baseScale)
        {
            float size = baseScale * (active ? 1.03f : 0.97f);
            root.localScale = new Vector3(size, size, 1f);
            group.alpha = !alive ? 0.35f : active ? 1f : 0.6f;
            rim.enabled = true;
            float glow = active ? 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f) : 0.2f;
            Color tint = alive ? color : new Color(0.5f, 0.5f, 0.5f);
            rim.color = new Color(tint.r, tint.g, tint.b, glow);
        }

        private AimView CreateAimPanel()
        {
            // Rim in the player's colour (set in FillAim), so it's obvious whose controls these are.
            RectTransform root = UiFactory.CreateElevatedPanel(_aimArea, "AimPanel", Vector2.zero, Vector2.one, PanelColor,
                Color.white, out Image rim, 1.2f);
            var view = new AimView { Root = root, Rim = rim, Group = root.gameObject.AddComponent<CanvasGroup>() };

            // Three columns that never overlap: who + weapon | angle | power + fuel. Angle and power share one
            // pattern (small label and big value on top, a gauge below), so the two read the same way.
            view.Title = UiFactory.CreateText(root, "Title", 22, TextAnchor.UpperLeft, new Vector2(0.03f, 0.62f), new Vector2(0.37f, 0.95f));
            FitText(view.Title, 12, 22);
            view.Weapon = UiFactory.CreateText(root, "Weapon", 32, TextAnchor.MiddleLeft, new Vector2(0.03f, 0.27f), new Vector2(0.37f, 0.64f));
            view.Weapon.fontStyle = FontStyle.Bold;
            FitText(view.Weapon, 20, 32);
            view.Ammo = UiFactory.CreateText(root, "Ammo", 20, TextAnchor.UpperLeft, new Vector2(0.03f, 0.03f), new Vector2(0.37f, 0.28f));
            view.Ammo.color = new Color(1f, 1f, 1f, 0.7f);
            FitText(view.Ammo, 11, 20);

            // Label and value get separate boxes (shrinking if the panel is narrow) so they can never touch.
            Text angleLabel = UiFactory.CreateText(root, "AngleLabel", 18, TextAnchor.MiddleLeft, new Vector2(0.40f, 0.58f), new Vector2(0.475f, 0.92f));
            angleLabel.text = "ANGLE";
            angleLabel.color = new Color(1f, 1f, 1f, 0.7f);
            FitText(angleLabel, 10, 18);
            view.Angle = UiFactory.CreateText(root, "Angle", 26, TextAnchor.MiddleRight, new Vector2(0.475f, 0.58f), new Vector2(0.58f, 0.95f));
            view.Angle.fontStyle = FontStyle.Bold;
            FitText(view.Angle, 14, 26);

            // Angle gauge: the top half of a ring, centred in the column, with a needle pointing the way the
            // barrel does. A radial fill from 9 o'clock, clockwise, halfway round draws exactly the top half.
            Image dial = UiFactory.CreatePanel(root, "Dial", new Color(1f, 1f, 1f, 0.3f), new Vector2(0.49f, 0.1f), new Vector2(0.49f, 0.1f));
            dial.sprite = ProceduralSprites.Ring;
            dial.type = Image.Type.Filled;
            dial.fillMethod = Image.FillMethod.Radial360;
            dial.fillOrigin = (int)Image.Origin360.Left;
            dial.fillClockwise = true;
            dial.fillAmount = 0.5f;
            dial.rectTransform.sizeDelta = new Vector2(84f, 84f);
            Image baseLine = UiFactory.CreatePanel(dial.rectTransform, "Base", new Color(1f, 1f, 1f, 0.3f), new Vector2(0f, 0.5f), new Vector2(1f, 0.5f));
            baseLine.rectTransform.sizeDelta = new Vector2(0f, 2f);
            Image needle = UiFactory.CreatePanel(dial.rectTransform, "Needle", Gold, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            view.Needle = needle.rectTransform;
            view.Needle.pivot = new Vector2(0f, 0.5f);
            view.Needle.sizeDelta = new Vector2(38f, 5f);
            UiFactory.MakeRounded(needle, 0.3f);
            Image hub = UiFactory.CreatePanel(dial.rectTransform, "Hub", Gold, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f));
            hub.sprite = ProceduralSprites.SoftDot;
            hub.rectTransform.sizeDelta = new Vector2(14f, 14f);

            Text powerLabel = UiFactory.CreateText(root, "PowerLabel", 18, TextAnchor.MiddleLeft, new Vector2(0.61f, 0.58f), new Vector2(0.75f, 0.92f));
            powerLabel.text = "POWER";
            powerLabel.color = new Color(1f, 1f, 1f, 0.7f);
            FitText(powerLabel, 10, 18);
            view.Power = UiFactory.CreateText(root, "Power", 26, TextAnchor.MiddleRight, new Vector2(0.75f, 0.58f), new Vector2(0.97f, 0.95f));
            view.Power.fontStyle = FontStyle.Bold;
            FitText(view.Power, 14, 26);
            view.PowerFill = UiFactory.CreateGlossBar(root, "PowerBar", new Vector2(0.61f, 0.4f), new Vector2(0.97f, 0.58f),
                new Color(1f, 0.6f, 0.2f), out view.PowerFillImage);
            // Quarter marks on the groove, so a power can be judged and repeated at a glance.
            for (int q = 1; q < 4; q++)
            {
                Image tick = UiFactory.CreatePanel(view.PowerFill.parent, "Tick", new Color(0f, 0f, 0f, 0.45f),
                    new Vector2(q * 0.25f, 0.15f), new Vector2(q * 0.25f, 0.85f));
                tick.rectTransform.sizeDelta = new Vector2(2f, 0f);
            }

            view.FuelGroup = UiFactory.CreateRect(root, "Fuel", new Vector2(0.61f, 0.06f), new Vector2(0.97f, 0.36f)).gameObject;
            Text fuelLabel = UiFactory.CreateText(view.FuelGroup.transform, "FuelLabel", 16, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0.25f, 1f));
            fuelLabel.text = "FUEL";
            fuelLabel.color = new Color(1f, 1f, 1f, 0.7f);
            // Fuel as a row of cells, like a vehicle gauge: easy to read as "about half left".
            view.FuelCells = new Image[FuelCells];
            for (int i = 0; i < FuelCells; i++)
            {
                float from = 0.25f + 0.75f * i / FuelCells, to = 0.25f + 0.75f * (i + 1) / FuelCells;
                Image cell = UiFactory.CreatePanel(view.FuelGroup.transform, "Cell", Color.white, new Vector2(from, 0.28f), new Vector2(to, 0.72f));
                cell.sprite = ProceduralSprites.GlossBar;
                cell.type = Image.Type.Sliced;
                cell.pixelsPerUnitMultiplier = 4f; // small rounded ends at this size
                cell.rectTransform.offsetMin = new Vector2(1.5f, 0f);
                cell.rectTransform.offsetMax = new Vector2(-1.5f, 0f);
                view.FuelCells[i] = cell;
            }

            return view;
        }

        private static void FillAim(AimView view, AimPanelData data, float scale)
        {
            Highlight(view.Root, view.Group, view.Rim, data.Color, data.Active, data.Alive, scale);
            UiFactory.SetText(view.Title, UiFactory.Colorize(data.Title, data.Color));
            UiFactory.SetText(view.Weapon, data.Weapon);
            view.Weapon.color = data.WeaponColor.a > 0f ? data.WeaponColor : Color.white;
            // Reloading (practice) replaces the ammo line rather than covering the panel: it's about the weapon.
            if (data.Reloading)
            {
                UiFactory.SetText(view.Ammo, "RELOADING...");
                view.Ammo.color = new Color(1f, 0.85f, 0.4f, 0.55f + 0.45f * Mathf.PingPong(Time.unscaledTime * 3f, 1f));
            }
            else
            {
                UiFactory.SetText(view.Ammo, data.Ammo);
                view.Ammo.color = new Color(1f, 1f, 1f, 0.7f);
            }

            UiFactory.SetText(view.Angle, data.Angle + "°");
            view.Needle.localRotation = Quaternion.Euler(0f, 0f, data.Angle);
            UiFactory.SetText(view.Power, data.Power.ToString());
            float power = Mathf.Clamp01(data.Power / 100f);
            view.PowerFill.anchorMax = new Vector2(power, 1f);
            // Warmer as power rises: green for a lob, through yellow and orange, to red at full power.
            view.PowerFillImage.color = power < 0.5f
                ? Color.Lerp(new Color(0.45f, 0.85f, 0.4f), new Color(1f, 0.82f, 0.3f), power * 2f)
                : Color.Lerp(new Color(1f, 0.82f, 0.3f), new Color(1f, 0.38f, 0.22f), (power - 0.5f) * 2f);

            bool fuel = data.Fuel >= 0f;
            view.FuelGroup.SetActive(fuel);
            if (fuel)
            {
                int lit = Mathf.CeilToInt(Mathf.Clamp01(data.Fuel) * FuelCells - 0.001f);
                bool low = data.Fuel < 0.2f;
                // Running low: the last cells turn orange and blink.
                float blink = low ? 0.55f + 0.45f * Mathf.PingPong(Time.unscaledTime * 2.5f, 1f) : 1f;
                Color on = low ? new Color(1f, 0.55f, 0.2f, blink) : new Color(0.45f, 0.85f, 1f);
                for (int i = 0; i < FuelCells; i++)
                    view.FuelCells[i].color = i < lit ? on : new Color(1f, 1f, 1f, 0.1f);
            }
        }

        /// <summary>Shrinks long text (e.g. "Paint Bomb") to fit its box instead of spilling into the next column.</summary>
        private static void FitText(Text text, int min, int max)
        {
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = min;
            text.resizeTextMaxSize = max;
            text.horizontalOverflow = HorizontalWrapMode.Wrap;
        }

    }
}
