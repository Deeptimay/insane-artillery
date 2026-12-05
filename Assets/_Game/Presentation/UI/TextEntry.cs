using System;
using System.Text;
using Game.Platform;
using UnityEngine;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Editable text for screens without a mouse-driven text box: type on a keyboard, paste, or with a controller
    /// press Up/Down to pick the character under the cursor and Left/Right to move. Shared by the name and join
    /// code screens, so both behave the same.
    /// </summary>
    /// <remarks>
    /// Typing overwrites the character under the cursor and moves on, like filling in boxes on a form.
    /// </remarks>
    public sealed class TextEntry
    {
        private readonly StringBuilder _text = new StringBuilder();
        private readonly string _pickerAlphabet;
        private readonly Func<char, char?> _accept;

        /// <param name="maxLength">Most characters allowed.</param>
        /// <param name="pickerAlphabet">What Up/Down cycles through on a controller.</param>
        /// <param name="accept">Turns a typed character into the one to store (e.g. upper case), or null to refuse it.</param>
        public TextEntry(int maxLength, string pickerAlphabet, Func<char, char?> accept)
        {
            MaxLength = maxLength;
            _pickerAlphabet = pickerAlphabet;
            _accept = accept;
        }

        public int MaxLength { get; }
        public string Text => _text.ToString();
        public int Length => _text.Length;

        /// <summary>The character position being edited; equals <see cref="MaxLength"/> when every box is full.</summary>
        public int Cursor { get; private set; }

        public bool IsFull => _text.Length >= MaxLength;

        /// <summary>Replaces the text (from saved settings or the clipboard), keeping only accepted characters.</summary>
        public void Set(string value)
        {
            _text.Clear();
            foreach (char raw in value ?? "")
            {
                if (_text.Length >= MaxLength) break;
                char? c = _accept(raw);
                if (c.HasValue) _text.Append(c.Value);
            }

            Cursor = _text.Length;
        }

        /// <summary>Applies this frame's input.</summary>
        /// <param name="typed">True if characters were typed this frame. Letters like W/A/S/D and Space are also
        /// navigation and confirm keys, so callers must not treat this frame's Confirm as a confirm when set.</param>
        /// <returns>True if the text or cursor changed (for a click sound).</returns>
        public bool Update(IInputSource input, out bool typed)
        {
            typed = false;
            bool changed = false;

            if (input.PastePressed)
            {
                Set(GUIUtility.systemCopyBuffer);
                typed = true;
                return true;
            }

            foreach (char raw in input.ConsumeTypedText())
            {
                char? c = _accept(raw);
                if (!c.HasValue || Cursor >= MaxLength) continue;
                if (Cursor < _text.Length) _text[Cursor] = c.Value;
                else _text.Append(c.Value);
                Cursor++;
                typed = changed = true;
            }

            if (input.DeletePressed && _text.Length > 0)
            {
                // Backspace: remove the character before the cursor (or the first one, at the very start).
                int at = Mathf.Clamp(Cursor - 1, 0, _text.Length - 1);
                _text.Remove(at, 1);
                Cursor = Mathf.Clamp(at, 0, _text.Length);
                changed = true;
            }

            if (!typed) changed |= Navigate(input.NavigatePressed);
            return changed;
        }

        private bool Navigate(Vector2Int direction)
        {
            bool changed = false;
            if (direction.x != 0)
            {
                int last = Mathf.Min(_text.Length, MaxLength - 1);
                int next = Mathf.Clamp(Mathf.Min(Cursor, last) + direction.x, 0, last);
                changed = next != Cursor;
                Cursor = next;
            }

            if (direction.y != 0 && _pickerAlphabet.Length > 0)
            {
                Cursor = Mathf.Min(Cursor, MaxLength - 1);
                if (Cursor >= _text.Length)
                {
                    // A new box: start at the beginning of the alphabet going up, or the end going down.
                    _text.Append(direction.y > 0 ? _pickerAlphabet[0] : _pickerAlphabet[_pickerAlphabet.Length - 1]);
                }
                else
                {
                    int index = Mathf.Max(0, _pickerAlphabet.IndexOf(_text[Cursor]));
                    _text[Cursor] = _pickerAlphabet[(index + direction.y + _pickerAlphabet.Length) % _pickerAlphabet.Length];
                }

                changed = true;
            }

            return changed;
        }
    }
}
