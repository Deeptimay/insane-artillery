using Game.Core.Rules;
using Game.Platform;
using Game.Presentation.App;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Online waiting room. The host sees the join code, who's connected, and can add CPU players and
    /// start; joiners wait for the host.
    /// </summary>
    public sealed class LobbyScreen : IScreen
    {
        private readonly GameBootstrap _app;
        private readonly IOnlineService _online;
        private readonly MenuPreferences _prefs;
        private readonly RectTransform _root;
        private readonly MenuBackdrop _backdrop;
        private readonly Text _body;
        private bool _started;

        public LobbyScreen(GameBootstrap app, bool host, string joinCode)
        {
            _app = app;
            _online = app.Online;
            _prefs = MenuPreferences.Load(app.Save);
            _backdrop = new MenuBackdrop(GameBootstrap.NewSeed());
            app.CameraRig.FitWorld(_backdrop.WorldSize);

            _root = UiFactory.CreateRect(app.UiRoot, "LobbyScreen", Vector2.zero, Vector2.one);
            // Same floating panel style as the main menu, so every screen feels like one game.
            UiFactory.CreateElevatedPanel(_root, "Panel", new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f),
                new Color(0.05f, 0.07f, 0.12f, 0.85f), new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.3f);
            _body = UiFactory.CreateText(_root, "Body", 40, TextAnchor.MiddleCenter, new Vector2(0.2f, 0.2f), new Vector2(0.8f, 0.8f));

            _online.MatchStarted += OnMatchStarted;
            if (host) _online.Host(MatchSettings.MaxPlayers);
            else _online.Join(joinCode);
        }

        public void Update(float deltaTime)
        {
            // Once the match has started this screen is about to be replaced; pressing Back now must not
            // leave the session the match is using.
            if (_started) return;

            IInputSource input = _app.Controls;
            if (input.BackPressed)
            {
                _online.Leave();
                _app.ShowMenu();
                return;
            }

            switch (_online.State)
            {
                case OnlineState.Connecting:
                    UiFactory.SetText(_body, $"Connecting...\n\n<size=28>{_app.Prompt(PromptAction.Back)}: cancel</size>");
                    break;
                case OnlineState.Failed:
                    UiFactory.SetText(_body, $"{_online.LastError}\n\n<size=28>{_app.Prompt(PromptAction.Back)}: back</size>");
                    break;
                case OnlineState.InLobby when _online.IsHost:
                    UpdateHost(input);
                    break;
                case OnlineState.InLobby:
                    UiFactory.SetText(_body, $"Joined!\nPlayers connected: {_online.ConnectedPlayers}\n\nWaiting for the host to start...\n\n<size=28>{_app.Prompt(PromptAction.Back)}: leave</size>");
                    break;
            }
        }

        public void Dispose()
        {
            _online.MatchStarted -= OnMatchStarted;
            Object.Destroy(_root.gameObject);
            _backdrop.Dispose();
        }

        private void UpdateHost(IInputSource input)
        {
            int humans = _online.ConnectedPlayers;
            int maxCpus = MatchSettings.MaxPlayers - humans;
            if (input.NavigatePressed.x != 0)
            {
                _prefs.onlineCpuPlayers = Mathf.Clamp(_prefs.onlineCpuPlayers + input.NavigatePressed.x, 0, maxCpus);
                _app.Sfx.Click();
            }

            int cpus = Mathf.Clamp(_prefs.onlineCpuPlayers, 0, maxCpus);
            int total = humans + cpus;
            bool canStart = total >= MatchSettings.MinPlayers;

            UiFactory.SetText(_body,
                $"Join code\n<size=90>{_online.JoinCode}</size>\n\n" +
                $"Players connected: {humans}\n" +
                $"<   CPU players: {cpus}   >\n\n" +
                (canStart ? $"<size=30>{_app.Prompt(PromptAction.Confirm)}: start match</size>\n" : "<size=30>Need at least 2 players (add a CPU or wait)</size>\n") +
                $"<size=28>{_app.Prompt(PromptAction.Back)}: close lobby</size>");

            if (!canStart || !input.ConfirmPressed) return;

            _prefs.Save(_app.Save);
            int cpuMask = 0;
            for (int seat = humans; seat < total; seat++) cpuMask |= 1 << seat;
            _online.StartMatch(new OnlineMatchStart(GameBootstrap.NewSeed(), total, _prefs.Terrain, _prefs.wind,
                cpuMask, _prefs.Difficulty, localSeat: 0));
        }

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
