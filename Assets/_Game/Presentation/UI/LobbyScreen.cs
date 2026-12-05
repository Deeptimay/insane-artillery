using System.Collections.Generic;
using Game.Core.Rules;
using Game.Platform;
using Game.Presentation.App;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Online waiting room. Everyone sees the join code and the list of players (name, colour, who's the host,
    /// which one is you). The host also sets how many CPUs join and starts the match; joiners see who they're
    /// waiting for.
    /// </summary>
    public sealed class LobbyScreen : IScreen
    {
        private static readonly Color Gold = new Color(1f, 0.84f, 0.3f);
        private static readonly Color Faint = new Color(1f, 1f, 1f, 0.35f);

        private readonly GameBootstrap _app;
        private readonly IOnlineService _online;
        private readonly MenuPreferences _prefs;
        private readonly bool _host;
        private readonly string _joinCode;
        private readonly RectTransform _root;
        private readonly MenuBackdrop _backdrop;
        private readonly RectTransform _content;
        private readonly Text _status;
        private readonly Text _title;
        private readonly CharacterBoxes _code;
        private readonly Text _codeNote;
        private readonly Text _playersHeader;
        private readonly PlayerRow[] _rows = new PlayerRow[MatchSettings.MaxPlayers];
        private readonly Text _side;
        private readonly Text _footer;
        private bool _copied;
        private bool _started;
        private float _time;

        private sealed class PlayerRow
        {
            public Image Swatch;
            public Text Name;
            public Text Tag;
        }

        public LobbyScreen(GameBootstrap app, bool host, string joinCode)
        {
            _app = app;
            _online = app.Online;
            _host = host;
            _joinCode = joinCode ?? "";
            _prefs = MenuPreferences.Load(app.Save);
            _backdrop = new MenuBackdrop(GameBootstrap.NewSeed(), app.Music, app.Sfx);
            app.CameraRig.FitWorld(_backdrop.WorldSize);

            _root = UiFactory.CreateRect(app.UiRoot, "LobbyScreen", Vector2.zero, Vector2.one);
            UiFactory.CreateElevatedPanel(_root, "Panel", new Vector2(0.15f, 0.1f), new Vector2(0.85f, 0.9f),
                new Color(0.05f, 0.07f, 0.12f, 0.85f), new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.3f);

            Text step = UiFactory.CreateText(_root, "Step", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.84f), new Vector2(1f, 0.88f));
            step.text = host ? "HOST ONLINE  ·  STEP 2 OF 2" : "JOIN ONLINE  ·  STEP 3 OF 3";
            step.color = new Color(Gold.r, Gold.g, Gold.b, 0.9f);
            _title = UiFactory.CreateText(_root, "Title", 52, TextAnchor.MiddleCenter, new Vector2(0f, 0.77f), new Vector2(1f, 0.84f));

            // While connecting or after a failure, only a status message shows.
            _status = UiFactory.CreateText(_root, "Status", 36, TextAnchor.MiddleCenter, new Vector2(0.2f, 0.3f), new Vector2(0.8f, 0.7f));
            _status.horizontalOverflow = HorizontalWrapMode.Wrap;

            _content = UiFactory.CreateRect(_root, "Content", Vector2.zero, Vector2.one);
            Text codeLabel = UiFactory.CreateText(_content, "CodeLabel", 24, TextAnchor.MiddleCenter, new Vector2(0f, 0.72f), new Vector2(1f, 0.76f));
            codeLabel.text = "JOIN CODE";
            codeLabel.color = Faint;
            _code = new CharacterBoxes(_content, 6, new Vector2(0.37f, 0.63f), new Vector2(0.63f, 0.72f), 54);
            _codeNote = UiFactory.CreateText(_content, "CodeNote", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.58f), new Vector2(1f, 0.62f));

            _playersHeader = UiFactory.CreateText(_content, "PlayersHeader", 26, TextAnchor.MiddleLeft, new Vector2(0.2f, 0.52f), new Vector2(0.5f, 0.56f));
            for (int i = 0; i < _rows.Length; i++)
            {
                float top = 0.515f - i * 0.04f;
                RectTransform row = UiFactory.CreateRect(_content, "Row", new Vector2(0.2f, top - 0.035f), new Vector2(0.5f, top));
                var swatch = UiFactory.CreatePanel(row, "Swatch", Color.white, new Vector2(0f, 0.15f), new Vector2(0.045f, 0.85f));
                UiFactory.MakeRounded(swatch, 0.5f);
                _rows[i] = new PlayerRow
                {
                    Swatch = swatch,
                    Name = UiFactory.CreateText(row, "Name", 30, TextAnchor.MiddleLeft, new Vector2(0.07f, 0f), new Vector2(0.75f, 1f)),
                    Tag = UiFactory.CreateText(row, "Tag", 22, TextAnchor.MiddleRight, new Vector2(0.75f, 0f), new Vector2(1f, 1f)),
                };
            }

            _side = UiFactory.CreateText(_content, "Side", 30, TextAnchor.UpperLeft, new Vector2(0.55f, 0.2f), new Vector2(0.82f, 0.56f));
            _side.horizontalOverflow = HorizontalWrapMode.Wrap;
            _footer = UiFactory.CreateText(_root, "Footer", 28, TextAnchor.MiddleCenter, new Vector2(0f, 0.12f), new Vector2(1f, 0.18f));

            // The name step normally sets this already; this covers any other way into the lobby.
            if (string.IsNullOrEmpty(_online.LocalName)) _online.LocalName = _prefs.playerName;
            _online.MatchStarted += OnMatchStarted;
            if (host) _online.Host(MatchSettings.MaxPlayers);
            else _online.Join(_joinCode);
        }

        public void Update(float deltaTime)
        {
            _backdrop.Update(deltaTime);
            // Once the match has started this screen is about to be replaced; pressing Back now must not
            // leave the session the match is using.
            if (_started) return;
            _time += deltaTime;

            IInputSource input = _app.Controls;
            if (input.BackPressed)
            {
                bool failed = _online.State == OnlineState.Failed;
                _online.Leave();
                // A failed join goes back to the code (it may just be a typo); anything else back to the menu.
                if (failed && !_host) _app.ShowJoinCode(_joinCode);
                else _app.ShowMenu();
                return;
            }

            switch (_online.State)
            {
                case OnlineState.Connecting:
                    ShowStatus(_host ? "Creating your lobby" : "Joining", $"Connecting{Dots()}", "cancel");
                    break;
                case OnlineState.Failed:
                    ShowStatus("Couldn't connect", UiFactory.Colorize(_online.LastError, new Color(1f, 0.6f, 0.5f)) +
                        (_host ? "" : "\n\n<size=28>Check the code with the host and try again.</size>"),
                        _host ? "back" : "edit the code");
                    break;
                case OnlineState.InLobby:
                    ShowLobby(input);
                    break;
            }
        }

        public void Dispose()
        {
            _online.MatchStarted -= OnMatchStarted;
            Object.Destroy(_root.gameObject);
            _backdrop.Dispose();
        }

        private void ShowStatus(string title, string message, string backLabel)
        {
            _content.gameObject.SetActive(false);
            _status.gameObject.SetActive(true);
            UiFactory.SetText(_title, title);
            UiFactory.SetText(_status, message);
            UiFactory.SetText(_footer, $"{_app.Prompt(PromptAction.Back)}  {backLabel}");
        }

        private void ShowLobby(IInputSource input)
        {
            _content.gameObject.SetActive(true);
            _status.gameObject.SetActive(false);

            IReadOnlyList<string> names = _online.LobbyNames;
            int humans = _host ? names.Count : Mathf.Max(names.Count, _online.ConnectedPlayers);
            string hostName = names.Count > 0 && names[0].Length > 0 ? names[0] : "the host";

            string code = _online.JoinCode;
            if (_host && !_copied && code.Length > 0)
            {
                // Saves the host retyping it into a chat message.
                GUIUtility.systemCopyBuffer = code;
                _copied = true;
            }

            _code.Show(code, -1, _time);
            UiFactory.SetText(_title, _host ? "Your lobby" : $"In {hostName}'s lobby");
            UiFactory.SetText(_codeNote, _host
                ? UiFactory.Colorize("Copied to your clipboard  ·  send it to your friends", new Color(0.55f, 1f, 0.6f))
                : UiFactory.Colorize("You're in!", new Color(0.55f, 1f, 0.6f)));

            int cpus = 0;
            if (_host)
            {
                int maxCpus = MatchSettings.MaxPlayers - humans;
                if (input.NavigatePressed.x != 0)
                {
                    _prefs.onlineCpuPlayers = Mathf.Clamp(_prefs.onlineCpuPlayers + input.NavigatePressed.x, 0, maxCpus);
                    _app.Sfx.Click();
                }

                cpus = Mathf.Clamp(_prefs.onlineCpuPlayers, 0, maxCpus);
            }

            FillRows(names, humans, cpus);
            int total = humans + cpus;
            UiFactory.SetText(_playersHeader, UiFactory.Colorize($"PLAYERS  {total}/{MatchSettings.MaxPlayers}", Faint));

            if (_host)
            {
                bool canStart = total >= MatchSettings.MinPlayers;
                UiFactory.SetText(_side,
                    UiFactory.Colorize("MATCH\n", Faint) +
                    $"CPU players   {UiFactory.Colorize("◀", Gold)} {cpus} {UiFactory.Colorize("▶", Gold)}\n" +
                    $"Terrain   {_prefs.Terrain}\n" +
                    $"Wind   {(_prefs.wind ? "On" : "Off")}\n\n" +
                    UiFactory.Colorize("Change terrain and wind in the main menu.", Faint));
                UiFactory.SetText(_footer, canStart
                    ? $"{UiFactory.Colorize(_app.Prompt(PromptAction.Confirm), Gold)}  start match     " +
                      $"{_app.Prompt(PromptAction.Navigate)} ←→  CPU players     {_app.Prompt(PromptAction.Back)}  close lobby"
                    : $"Waiting for a friend to join, or add a CPU with {_app.Prompt(PromptAction.Navigate)} ←→     " +
                      $"{_app.Prompt(PromptAction.Back)}  close lobby");

                if (canStart && input.ConfirmPressed) StartMatch(humans, cpus);
            }
            else
            {
                UiFactory.SetText(_side,
                    UiFactory.Colorize("MATCH\n", Faint) +
                    $"Waiting for {UiFactory.Colorize(hostName, Gold)} to start{Dots()}\n\n" +
                    UiFactory.Colorize("The host picks the terrain and may add CPU players.", Faint));
                UiFactory.SetText(_footer, $"{_app.Prompt(PromptAction.Back)}  leave");
            }
        }

        /// <summary>Humans in seat order (colour = seat colour in the match), then the host's CPUs, then open slots.</summary>
        private void FillRows(IReadOnlyList<string> names, int humans, int cpus)
        {
            for (int i = 0; i < _rows.Length; i++)
            {
                PlayerRow row = _rows[i];
                string name, tag;
                Color color = PlayerColors.Get(i);
                if (i < humans)
                {
                    string chosen = i < names.Count ? names[i] : "";
                    name = chosen.Length > 0 ? chosen : UiFactory.Colorize("joining...", Faint);
                    bool me = i == _online.LocalLobbyIndex;
                    tag = i == 0 ? (me ? "HOST · YOU" : "HOST") : me ? "YOU" : "";
                }
                else if (i < humans + cpus)
                {
                    name = $"CPU {i - humans + 1}";
                    tag = _prefs.Difficulty.ToString().ToUpperInvariant() + " CPU";
                }
                else
                {
                    name = UiFactory.Colorize(_host ? "open" : "", Faint);
                    tag = "";
                    color = new Color(1f, 1f, 1f, _host ? 0.1f : 0f);
                }

                row.Swatch.color = color;
                UiFactory.SetText(row.Name, name);
                UiFactory.SetText(row.Tag, UiFactory.Colorize(tag, tag.Contains("YOU") ? Gold : Faint));
            }
        }

        private void StartMatch(int humans, int cpus)
        {
            _prefs.Save(_app.Save);
            int total = humans + cpus;
            int cpuMask = 0;
            for (int seat = humans; seat < total; seat++) cpuMask |= 1 << seat;
            _online.StartMatch(new OnlineMatchStart(GameBootstrap.NewSeed(), total, _prefs.Terrain, _prefs.wind,
                cpuMask, _prefs.Difficulty, localSeat: 0));
        }

        private string Dots() => new string('.', 1 + (int)(_time * 2f) % 3);

        /// <summary>
        /// Build the match immediately (inside the network callback) so it is already listening when the
        /// first shot arrives. GameBootstrap swaps screens between frames, so this is safe.
        /// </summary>
        private void OnMatchStarted(OnlineMatchStart start)
        {
            _started = true;
            _app.StartOnlineMatch(start);
        }
    }
}
