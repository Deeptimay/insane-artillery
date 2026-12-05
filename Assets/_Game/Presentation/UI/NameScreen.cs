using Game.Platform;
using Game.Presentation.App;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// "What's your name?" before hosting or joining online. Prefilled with the name used last time, so a
    /// returning player only presses Confirm.
    /// </summary>
    public sealed class NameScreen : IScreen
    {
        private const string PickerAlphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789 ";

        private readonly GameBootstrap _app;
        private readonly bool _host;
        private readonly MenuPreferences _prefs;
        private readonly RectTransform _root;
        private readonly MenuBackdrop _backdrop;
        private readonly TextEntry _entry;
        private readonly CharacterBoxes _boxes;
        private readonly Text _hint;
        private readonly Text _help;
        private float _time;
        private float _warn;

        /// <param name="host">Where to go next: the host's lobby, or the join code screen.</param>
        public NameScreen(GameBootstrap app, bool host)
        {
            _app = app;
            _host = host;
            _prefs = MenuPreferences.Load(app.Save);
            _backdrop = new MenuBackdrop(GameBootstrap.NewSeed(), app.Music, app.Sfx);
            app.CameraRig.FitWorld(_backdrop.WorldSize);

            _entry = new TextEntry(PlayerNameRules.MaxLength, PickerAlphabet,
                c => PlayerNameRules.IsAllowed(c) ? c : (char?)null);
            _entry.Set(_prefs.playerName);

            _root = UiFactory.CreateRect(app.UiRoot, "NameScreen", Vector2.zero, Vector2.one);
            UiFactory.CreateElevatedPanel(_root, "Panel", new Vector2(0.18f, 0.27f), new Vector2(0.82f, 0.73f),
                new Color(0.05f, 0.07f, 0.12f, 0.85f), new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.3f);
            Text step = UiFactory.CreateText(_root, "Step", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.64f), new Vector2(1f, 0.69f));
            step.text = host ? "HOST ONLINE  ·  STEP 1 OF 2" : "JOIN ONLINE  ·  STEP 1 OF 3";
            step.color = new Color(1f, 0.84f, 0.3f, 0.9f);
            Text title = UiFactory.CreateText(_root, "Title", 56, TextAnchor.MiddleCenter, new Vector2(0f, 0.57f), new Vector2(1f, 0.65f));
            title.text = "What's your name?";
            _boxes = new CharacterBoxes(_root, PlayerNameRules.MaxLength, new Vector2(0.22f, 0.46f), new Vector2(0.78f, 0.54f), 40);
            _hint = UiFactory.CreateText(_root, "Hint", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.4f), new Vector2(1f, 0.45f));
            _help = UiFactory.CreateText(_root, "Help", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.29f), new Vector2(1f, 0.39f));
            _help.color = new Color(1f, 1f, 1f, 0.8f);
            Render();
        }

        public void Update(float deltaTime)
        {
            _backdrop.Update(deltaTime);
            _time += deltaTime;
            _warn = Mathf.Max(0f, _warn - deltaTime);
            IInputSource input = _app.Controls;

            // Delete first: Backspace is also a Back key, and here it must only delete.
            bool deleting = input.DeletePressed;
            if (_entry.Update(input, out bool typed)) _app.Sfx.Click();

            if (!deleting && !typed && input.BackPressed)
            {
                _app.ShowMenu();
                return;
            }

            if (!typed && input.ConfirmPressed)
            {
                string name = PlayerNameRules.Clean(_entry.Text);
                if (name.Length == 0)
                {
                    _warn = 2f;
                }
                else
                {
                    _prefs.playerName = name;
                    _prefs.Save(_app.Save);
                    _app.Online.LocalName = name;
                    _app.Sfx.Confirm();
                    if (_host) _app.ShowLobby(host: true, joinCode: null);
                    else _app.ShowJoinCode("");
                    return;
                }
            }

            Render();
        }

        public void Dispose()
        {
            Object.Destroy(_root.gameObject);
            _backdrop.Dispose();
        }

        private void Render()
        {
            _boxes.Show(_entry.Text, _entry.Cursor, _time);
            UiFactory.SetText(_hint, _warn > 0f
                ? UiFactory.Colorize("Type a name first", new Color(1f, 0.55f, 0.45f))
                : "Other players see this name in the lobby and the match");
            UiFactory.SetText(_help,
                $"Type, or {_app.Prompt(PromptAction.Navigate)} ↑↓ letters  ←→ move     {_app.Prompt(PromptAction.Delete)}  delete\n" +
                $"{_app.Prompt(PromptAction.Confirm)}  continue          {_app.Prompt(PromptAction.Cancel)}  back");
        }
    }
}
