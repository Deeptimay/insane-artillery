using System.Text;
using Game.Presentation.App;
using Game.Presentation.Common;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Enter a join code by typing, or with a controller: Up/Down picks a character, Left/Right moves.
    /// </summary>
    public sealed class JoinCodeScreen : IScreen
    {
        private const int MaxLength = 8;
        private const int MinLength = 4;
        private const string Alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

        private readonly GameBootstrap _app;
        private readonly RectTransform _root;
        private readonly MenuBackdrop _backdrop;
        private readonly Text _code;
        private readonly Text _help;
        private readonly StringBuilder _chars = new StringBuilder();
        private int _cursor;

        public JoinCodeScreen(GameBootstrap app)
        {
            _app = app;
            _backdrop = new MenuBackdrop(GameBootstrap.NewSeed());
            app.CameraRig.FitWorld(_backdrop.WorldSize);

            _root = UiFactory.CreateRect(app.UiRoot, "JoinCodeScreen", Vector2.zero, Vector2.one);
            // Same floating panel style as the main menu, so every screen feels like one game.
            UiFactory.CreateElevatedPanel(_root, "Panel", new Vector2(0.2f, 0.25f), new Vector2(0.8f, 0.75f),
                new Color(0.05f, 0.07f, 0.12f, 0.85f), new Color(1f, 0.84f, 0.3f, 0.35f), out _, 1.3f);
            Text title = UiFactory.CreateText(_root, "Title", 56, TextAnchor.MiddleCenter, new Vector2(0f, 0.6f), new Vector2(1f, 0.72f));
            title.text = "Enter join code";
            _code = UiFactory.CreateText(_root, "Code", 90, TextAnchor.MiddleCenter, new Vector2(0f, 0.42f), new Vector2(1f, 0.58f));
            _help = UiFactory.CreateText(_root, "Help", 28, TextAnchor.MiddleCenter, new Vector2(0f, 0.27f), new Vector2(1f, 0.4f));
            _help.color = new Color(1f, 1f, 1f, 0.8f);
            Render();
        }

        public void Update(float deltaTime)
        {
            string typed = _app.Controls.ConsumeTypedText();
            bool typedSomething = false;
            foreach (char raw in typed)
            {
                char c = char.ToUpperInvariant(raw);
                if (Alphabet.IndexOf(c) < 0 || _cursor >= MaxLength) continue;
                if (_cursor < _chars.Length) _chars[_cursor] = c;
                else _chars.Append(c);
                _cursor = Mathf.Min(_cursor + 1, MaxLength - 1);
                typedSomething = true;
            }

            // Letters like W/A/S/D are also navigation keys; when they were typed, don't also navigate.
            if (!typedSomething) Navigate(_app.Controls.NavigatePressed);

            if (_app.Controls.BackPressed && !typedSomething)
            {
                if (_chars.Length == 0)
                {
                    _app.ShowMenu();
                    return;
                }

                _chars.Length--;
                _cursor = Mathf.Min(_cursor, _chars.Length);
            }
            else if (_app.Controls.ConfirmPressed && !typedSomething && _chars.Length >= MinLength)
            {
                _app.Sfx.Confirm();
                _app.ShowLobby(host: false, joinCode: _chars.ToString());
                return;
            }

            Render();
        }

        public void Dispose()
        {
            Object.Destroy(_root.gameObject);
            _backdrop.Dispose();
        }

        private void Navigate(Vector2Int direction)
        {
            if (direction.x != 0)
            {
                _cursor = Mathf.Clamp(_cursor + direction.x, 0, Mathf.Min(_chars.Length, MaxLength - 1));
                _app.Sfx.Click();
            }

            if (direction.y != 0)
            {
                if (_cursor >= _chars.Length) _chars.Append('A');
                else
                {
                    int index = Alphabet.IndexOf(_chars[_cursor]);
                    _chars[_cursor] = Alphabet[(index + direction.y + Alphabet.Length) % Alphabet.Length];
                }

                _app.Sfx.Click();
            }
        }

        private void Render()
        {
            var text = new StringBuilder();
            for (int i = 0; i < MaxLength; i++)
            {
                string c = i < _chars.Length ? _chars[i].ToString() : "_";
                text.Append(i == _cursor ? UiFactory.Colorize(c, new Color(1f, 0.84f, 0.3f)) : c);
                if (i < MaxLength - 1) text.Append(' ');
            }

            UiFactory.SetText(_code, text.ToString());
            UiFactory.SetText(_help,
                $"Type the code, or {_app.Prompt(PromptAction.Navigate)} up/down to pick letters and left/right to move\n" +
                $"{_app.Prompt(PromptAction.Confirm)}: join     {_app.Prompt(PromptAction.Back)}: delete (or go back when empty)");
        }
    }
}
