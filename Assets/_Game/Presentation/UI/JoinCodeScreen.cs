using Game.Platform;
using Game.Presentation.App;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Enter the host's join code: six boxes, filled by typing, pasting, or with a controller (Up/Down picks a
    /// character, Left/Right moves). Joins when Confirm is pressed with every box filled.
    /// </summary>
    public sealed class JoinCodeScreen : IScreen
    {
        // Multiplayer Services session codes (what the host's lobby shows) are always 6 characters.
        private const int CodeLength = 6;
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        private readonly GameBootstrap _app;
        private readonly RectTransform _root;
        private readonly MenuBackdrop _backdrop;
        private readonly TextEntry _entry;
        private readonly CharacterBoxes _boxes;
        private readonly Text _status;
        private readonly Text _help;
        private float _time;
        private float _warn;

        /// <param name="code">A code to start with: the last one tried, when coming back after a failed join.</param>
        public JoinCodeScreen(GameBootstrap app, string code)
        {
            _app = app;
            _backdrop = new MenuBackdrop(GameBootstrap.NewSeed(), app.Music, app.Sfx);
            app.CameraRig.FitWorld(_backdrop.WorldSize);

            _entry = new TextEntry(CodeLength, Alphabet, c =>
            {
                char upper = char.ToUpperInvariant(c);
                return Alphabet.IndexOf(upper) >= 0 ? upper : (char?)null;
            });
            _entry.Set(code);

            _root = UiFactory.CreateRect(app.UiRoot, "JoinCodeScreen", Vector2.zero, Vector2.one);
            UiFactory.CreateElevatedPanel(_root, "Panel", new Vector2(0.2f, 0.24f), new Vector2(0.8f, 0.76f),
                new Color(0.05f, 0.07f, 0.12f, 0.85f), new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.3f);
            Text step = UiFactory.CreateText(_root, "Step", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.67f), new Vector2(1f, 0.72f));
            step.text = "JOIN ONLINE  ·  STEP 2 OF 3";
            step.color = new Color(1f, 0.84f, 0.3f, 0.9f);
            Text title = UiFactory.CreateText(_root, "Title", 56, TextAnchor.MiddleCenter, new Vector2(0f, 0.6f), new Vector2(1f, 0.68f));
            title.text = "Enter the join code";
            Text sub = UiFactory.CreateText(_root, "Sub", 28, TextAnchor.MiddleCenter, new Vector2(0f, 0.55f), new Vector2(1f, 0.6f));
            sub.text = "The host sees it at the top of their lobby";
            sub.color = new Color(1f, 1f, 1f, 0.7f);
            _boxes = new CharacterBoxes(_root, CodeLength, new Vector2(0.32f, 0.42f), new Vector2(0.68f, 0.53f), 64);
            _status = UiFactory.CreateText(_root, "Status", 28, TextAnchor.MiddleCenter, new Vector2(0f, 0.36f), new Vector2(1f, 0.41f));
            _help = UiFactory.CreateText(_root, "Help", 26, TextAnchor.MiddleCenter, new Vector2(0f, 0.26f), new Vector2(1f, 0.36f));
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
                _app.ShowNameEntry(host: false);
                return;
            }

            if (!typed && input.ConfirmPressed)
            {
                if (_entry.IsFull)
                {
                    _app.Sfx.Confirm();
                    _app.ShowLobby(host: false, joinCode: _entry.Text);
                    return;
                }

                _warn = 2f;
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
            _boxes.Show(_entry.Text, _entry.IsFull ? -1 : _entry.Cursor, _time);

            string status;
            if (_entry.IsFull) status = UiFactory.Colorize($"Ready  ·  {_app.Prompt(PromptAction.Confirm)} to join", new Color(0.55f, 1f, 0.6f));
            else if (_warn > 0f) status = UiFactory.Colorize($"{CodeLength - _entry.Length} more to go", new Color(1f, 0.55f, 0.45f));
            else status = $"Playing as {UiFactory.Colorize(_app.Online.LocalName, new Color(1f, 0.84f, 0.3f))}";
            UiFactory.SetText(_status, status);

            // Paste is a keyboard shortcut; only mention it to keyboard players.
            string paste = _app.Controls.ActiveFamily == ControllerFamily.Keyboard ? "     Ctrl+V / ⌘V  paste" : "";
            UiFactory.SetText(_help,
                $"Type, or {_app.Prompt(PromptAction.Navigate)} ↑↓ letters  ←→ move     {_app.Prompt(PromptAction.Delete)}  delete{paste}\n" +
                $"{_app.Prompt(PromptAction.Confirm)}  join          {_app.Prompt(PromptAction.Cancel)}  back");
        }
    }
}
