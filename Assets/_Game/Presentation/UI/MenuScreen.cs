using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Platform;
using Game.Presentation.App;
using Game.Presentation.Common;
using Game.Presentation.Terrain;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Main menu. The first row picks how to play (vs CPU, vs friends, or custom); the rows below change
    /// to match, so the common cases need only a couple of presses.
    /// </summary>
    public sealed class MenuScreen : IScreen
    {
        private static readonly string[] DifficultyNames = { "Easy", "Normal", "Hard" };
        private static readonly string[] ModeNames = { "Vs CPU", "Vs friends", "Custom", "Practice" };
        private static readonly string[] ModeBlurbs =
        {
            "Take on computer-controlled tanks",
            "Couch battle: everyone on one screen",
            "Mix humans and CPUs any way you like",
            "Free fire on target dummies, no turns",
        };
        private const float IntroSeconds = 0.7f;
        private static readonly Color PanelColor = new Color(0.05f, 0.07f, 0.12f, 0.82f);
        private const int MaxPracticePlayers = 4;
        private const int TerrainChoices = (int)TerrainStyle.Flat + 1;

        private readonly GameBootstrap _app;
        private readonly MenuPreferences _prefs;
        private readonly RectTransform _root;
        private readonly MenuDemoBattle _backdrop;
        private readonly MenuList _list;
        private readonly Text _footer;
        private readonly Text _title;
        private readonly Text _blurb;
        private readonly RectTransform _panel;
        private readonly CanvasGroup _fade;
        private float _age;

        // Left alone, the menu fades away so the landscape and the quiet demo battle fill the screen.
        private const float IdleSeconds = 30f;
        private float _idle;
        private float _presence = 1f;   // 1 menu fully shown .. 0 stepped aside

        public MenuScreen(GameBootstrap app)
        {
            _app = app;
            _prefs = MenuPreferences.Load(app.Save);
            // A live CPU battle plays behind the menu (created first, so the menu draws on top of it).
            _backdrop = new MenuDemoBattle(app);

            _root = UiFactory.CreateRect(app.UiRoot, "MenuScreen", Vector2.zero, Vector2.one);
            // A CanvasGroup fades a whole UI hierarchy at once: used for the entrance animation.
            _fade = _root.gameObject.AddComponent<CanvasGroup>();
            _fade.alpha = 0f;

            // Soft dark bands top and bottom keep the title and footer readable over any sky.
            UiFactory.CreatePanel(_root, "TopShade", new Color(0f, 0f, 0f, 0.28f), new Vector2(0f, 0.76f), Vector2.one);
            UiFactory.CreatePanel(_root, "BottomShade", new Color(0f, 0f, 0f, 0.35f), Vector2.zero, new Vector2(1f, 0.06f));

            _title = UiFactory.CreateText(_root, "Title", 118, TextAnchor.MiddleCenter, new Vector2(0f, 0.83f), new Vector2(1f, 0.97f));
            _title.text = Spaced(GameBootstrap.DisplayName.ToUpperInvariant());
            _title.fontStyle = FontStyle.Bold;
            _title.color = new Color(1f, 0.86f, 0.38f);
            // Two outlines plus the drop shadow give the title a thick, poster-like edge.
            AddOutline(_title, new Color(0.25f, 0.12f, 0.02f, 1f), 4f);
            AddOutline(_title, new Color(0f, 0f, 0f, 0.5f), 7f);

            Text tagline = UiFactory.CreateText(_root, "Tagline", 30, TextAnchor.MiddleCenter, new Vector2(0f, 0.77f), new Vector2(1f, 0.83f));
            tagline.text = "Tank battles for 2 to 8 players  -  couch or online";
            tagline.color = new Color(1f, 1f, 1f, 0.85f);

            // A panel floating above the battle: drop shadow, faint gold rim, body lit from above.
            _panel = UiFactory.CreateElevatedPanel(_root, "Panel", new Vector2(0.28f, 0.08f), new Vector2(0.72f, 0.74f),
                PanelColor, new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.3f);

            _blurb = UiFactory.CreateText(_panel, "Blurb", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.93f), new Vector2(1f, 0.99f));
            _blurb.color = new Color(1f, 0.92f, 0.7f, 0.9f);
            _blurb.fontStyle = FontStyle.Italic;

            RectTransform rows = UiFactory.CreateRect(_panel, "Rows", new Vector2(0f, 0.02f), new Vector2(1f, 0.92f));
            rows.offsetMin = new Vector2(18f, 0f);
            rows.offsetMax = new Vector2(-18f, 0f);

            _footer = UiFactory.CreateText(_root, "Footer", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0.06f));
            _footer.color = new Color(1f, 1f, 1f, 0.8f);
            app.Feedback.StopRumble();
            app.Feedback.SetLightColor(Color.white);

            _list = new MenuList(rows);
            _list.Add(new MenuRow(() => $"Mode: {ModeNames[_prefs.mode]}", change: d =>
                _prefs.mode = (_prefs.mode + d + ModeNames.Length) % ModeNames.Length));

            AddVsCpuRows();
            AddVsFriendsRows();
            AddCustomRows();
            AddPracticeRows();

            // Shared by every mode, practice included. Random picks a new landscape for each match.
            _list.Add(new MenuRow(() => $"Terrain: {TerrainLook.Name(_prefs.Terrain)}", change: d =>
                _prefs.terrain = (_prefs.terrain + d + TerrainChoices) % TerrainChoices));
            _list.Add(new MenuRow(() => $"Wind: {(_prefs.wind ? "On" : "Off")}", change: _ => _prefs.wind = !_prefs.wind));
            _list.Add(new MenuRow(() => $"Vibration: {(_prefs.vibration ? "On" : "Off")}", change: _ =>
            {
                _prefs.vibration = !_prefs.vibration;
                _app.Feedback.RumbleEnabled = _prefs.vibration;
                _app.Feedback.Felt(0.4f, 0.4f, 0.15f); // let the player feel the setting they just chose
            }));
            _list.Add(new MenuRow(() => $"Feel: {(_prefs.lively ? "Lively" : "Calm")}", change: _ =>
            {
                // Calm: no shake, soft flashes and rounded sounds. Lively: the full punch.
                _prefs.lively = !_prefs.lively;
                Feel.Lively = _prefs.lively;
            }));
            _list.Add(new MenuRow(() => UiFactory.Colorize("<b>START MATCH</b>", new Color(0.55f, 1f, 0.55f)), activate: StartLocal));
            _list.Add(new MenuRow(() => " ", visible: () => true)); // spacer
            _list.Add(new MenuRow(() => "Host online match", activate: () => { SavePrefs(); _app.ShowNameEntry(host: true); }));
            _list.Add(new MenuRow(() => "Join online match", activate: () => { SavePrefs(); _app.ShowNameEntry(host: false); }));
            _list.Add(new MenuRow(() => "Quit", activate: _app.Quit));
            _list.Render();
        }

        public void Update(float deltaTime)
        {
            _backdrop.Update(deltaTime);
            bool woke = UpdateIdle(deltaTime);
            Animate(deltaTime);
            if (woke) return; // the press that brings the menu back shouldn't also change a setting

            bool changed = _list.Update(_app.Controls, out bool activated);
            if (activated) return; // the screen may have been replaced
            if (changed) _app.Sfx.Click();
            _list.Render(deltaTime);
            UiFactory.SetText(_blurb, ModeBlurbs[_prefs.mode]);

            int pads = _app.Inputs.GamepadCount;
            string connected = pads == 1 ? "1 controller connected" : $"{pads} controllers connected";
            UiFactory.SetText(_footer,
                $"{connected}     {_app.Prompt(PromptAction.Navigate)}: choose and change     {_app.Prompt(PromptAction.Confirm)}: select");
        }

        public void Dispose()
        {
            Object.Destroy(_root.gameObject);
            _backdrop.Dispose();
        }

        /// <returns>True when this frame's input woke a faded menu (the input is then used up).</returns>
        private bool UpdateIdle(float deltaTime)
        {
            IInputSource input = _app.Controls;
            bool any = input.ConfirmPressed || input.BackPressed || input.PausePressed || input.FirePressed ||
                       input.NextWeaponPressed || input.PreviousWeaponPressed || input.DeletePressed ||
                       input.NavigatePressed != Vector2Int.zero ||
                       Mathf.Abs(input.AimAxis) > 0.2f || Mathf.Abs(input.PowerAxis) > 0.2f;

            bool woke = any && _presence < 0.9f;
            _idle = any ? 0f : _idle + deltaTime;
            // Fades out over a slow 4 s, comes back in half a second.
            float target = _idle > IdleSeconds ? 0f : 1f;
            _presence = Mathf.MoveTowards(_presence, target, deltaTime / (target < _presence ? 4f : 0.5f));
            return woke;
        }

        /// <summary>Entrance: fade in while the panel rises into place; afterwards the title gently breathes.</summary>
        private void Animate(float deltaTime)
        {
            _age += deltaTime;
            float t = Mathf.Clamp01(_age / IntroSeconds);
            float ease = 1f - Mathf.Pow(1f - t, 3f); // ease-out: fast start, soft landing
            _fade.alpha = ease * _presence;
            _panel.anchoredPosition = new Vector2(0f, (1f - ease) * -60f);

            float breathe = 1f + Mathf.Sin(_age * 1.6f) * 0.015f;
            float drop = (1f - ease) * 40f;
            _title.rectTransform.localScale = new Vector3(breathe, breathe, 1f);
            _title.rectTransform.anchoredPosition = new Vector2(0f, drop);
        }

        private static void AddOutline(Text text, Color color, float size)
        {
            var outline = text.gameObject.AddComponent<Outline>();
            outline.effectColor = color;
            outline.effectDistance = new Vector2(size, -size);
        }

        /// <summary>Letter spacing for the logo; the built-in Text component has no tracking setting.</summary>
        private static string Spaced(string text) => string.Join(" ", text.ToCharArray());

        private void AddVsCpuRows()
        {
            bool Visible() => _prefs.Mode == MenuMode.VsCpu;

            _list.Add(new MenuRow(() => $"CPU opponents: {_prefs.cpuOpponents}", visible: Visible, change: d =>
                _prefs.cpuOpponents = Mathf.Clamp(_prefs.cpuOpponents + d, 1, MatchSettings.MaxPlayers - 1)));
            _list.Add(new MenuRow(DifficultyLabel, visible: Visible, change: ChangeDifficulty));
            _list.Add(new MenuRow(() => Dim("You play with any controller or the keyboard"), visible: Visible));
        }

        private void AddVsFriendsRows()
        {
            bool Visible() => _prefs.Mode == MenuMode.VsFriends;

            _list.Add(new MenuRow(() => $"Players: {_prefs.friendCount}", visible: Visible, change: d =>
                _prefs.friendCount = Mathf.Clamp(_prefs.friendCount + d, MatchSettings.MinPlayers, MatchSettings.MaxPlayers)));
            _list.Add(new MenuRow(() => $"Controllers: {(_prefs.shareController ? "Share one (pass it on)" : "One each")}",
                visible: Visible, change: _ => _prefs.shareController = !_prefs.shareController));

            // Show exactly who holds what before starting, so nobody grabs the wrong controller.
            for (int i = 0; i < MatchSettings.MaxPlayers; i++)
            {
                int seat = i;
                _list.Add(new MenuRow(() => Dim(PlayerName(seat) + " - " + DeviceLabel(seat)),
                    visible: () => Visible() && seat < _prefs.friendCount));
            }
        }

        private void AddCustomRows()
        {
            bool Visible() => _prefs.Mode == MenuMode.Custom;

            _list.Add(new MenuRow(() => $"Players: {_prefs.playerCount}", visible: Visible, change: d =>
                _prefs.playerCount = Mathf.Clamp(_prefs.playerCount + d, MatchSettings.MinPlayers, MatchSettings.MaxPlayers)));

            for (int i = 0; i < MatchSettings.MaxPlayers; i++)
            {
                int seat = i;
                _list.Add(new MenuRow(
                    () => PlayerName(seat) + ": " + (_prefs.IsCpu(seat) ? "CPU" : "Human - " + DeviceLabel(seat)),
                    change: _ => _prefs.SetCpu(seat, !_prefs.IsCpu(seat)),
                    visible: () => Visible() && seat < _prefs.playerCount));
            }

            _list.Add(new MenuRow(DifficultyLabel, visible: Visible, change: ChangeDifficulty));
        }

        private void AddPracticeRows()
        {
            bool Visible() => _prefs.Mode == MenuMode.Practice;

            _list.Add(new MenuRow(() => $"Players: {_prefs.practicePlayers}", visible: Visible, change: d =>
            {
                _prefs.practicePlayers = Mathf.Clamp(_prefs.practicePlayers + d, 1, MaxPracticePlayers);
                _prefs.practiceDummies = Mathf.Min(_prefs.practiceDummies, MatchSettings.MaxPlayers - _prefs.practicePlayers);
            }));
            _list.Add(new MenuRow(() => $"Target dummies: {_prefs.practiceDummies}", visible: Visible, change: d =>
                _prefs.practiceDummies = Mathf.Clamp(_prefs.practiceDummies + d, 1, MatchSettings.MaxPlayers - _prefs.practicePlayers)));
            _list.Add(new MenuRow(() => Dim("Fire any time, unlimited ammo, no damage to you"), visible: Visible));

            for (int i = 0; i < MaxPracticePlayers; i++)
            {
                int seat = i;
                _list.Add(new MenuRow(() => Dim(PlayerName(seat) + " - " + DeviceLabel(seat)),
                    visible: () => Visible() && seat < _prefs.practicePlayers));
            }
        }

        private string DifficultyLabel() => $"CPU skill: {DifficultyNames[_prefs.cpuDifficulty]}";

        private void ChangeDifficulty(int direction) =>
            _prefs.cpuDifficulty = (_prefs.cpuDifficulty + direction + DifficultyNames.Length) % DifficultyNames.Length;

        private static string PlayerName(int seat) => UiFactory.Colorize($"Player {seat + 1}", PlayerColors.Get(seat));

        private static string Dim(string text) => $"<size=24><color=#FFFFFFAA>{text}</color></size>";

        private SeatKind[] CurrentSeats()
        {
            switch (_prefs.Mode)
            {
                case MenuMode.VsCpu:
                {
                    var seats = new SeatKind[_prefs.cpuOpponents + 1];
                    for (int i = 1; i < seats.Length; i++) seats[i] = SeatKind.Cpu;
                    seats[0] = SeatKind.LocalHuman;
                    return seats;
                }

                case MenuMode.VsFriends:
                    return new SeatKind[_prefs.friendCount]; // all LocalHuman (the enum's default)

                case MenuMode.Practice:
                {
                    // Humans first, then dummies: MatchSettings treats the last DummyCount seats as dummies.
                    var seats = new SeatKind[_prefs.practicePlayers + _prefs.practiceDummies];
                    for (int i = _prefs.practicePlayers; i < seats.Length; i++) seats[i] = SeatKind.Dummy;
                    return seats;
                }

                default:
                {
                    var seats = new SeatKind[_prefs.playerCount];
                    for (int i = 0; i < seats.Length; i++) seats[i] = _prefs.IsCpu(i) ? SeatKind.Cpu : SeatKind.LocalHuman;
                    return seats;
                }
            }
        }

        private bool ShareControllers => _prefs.Mode == MenuMode.VsFriends && _prefs.shareController;

        /// <summary>Which controller this human will use, worked out exactly as the match will do it.</summary>
        private string DeviceLabel(int seat)
        {
            SeatInput input = ControllerAssignment.Assign(CurrentSeats(), _app.Inputs, ShareControllers)[seat];
            return input == null ? "" : input.IsShared ? "shares the controller" : input.DeviceName;
        }

        private void StartLocal()
        {
            SavePrefs();
            _app.Sfx.Confirm();

            SeatKind[] seats = CurrentSeats();
            bool practice = _prefs.Mode == MenuMode.Practice;
            var settings = new MatchSettings(GameBootstrap.NewSeed(), seats.Length, _prefs.Terrain, _prefs.wind,
                practice: practice, dummyCount: practice ? _prefs.practiceDummies : 0);
            _app.StartLocalMatch(settings, seats, _prefs.Difficulty, ShareControllers);
        }

        private void SavePrefs() => _prefs.Save(_app.Save);
    }
}
