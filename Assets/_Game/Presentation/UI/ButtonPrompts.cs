using Game.Platform;

namespace Game.Presentation.UI
{
    /// <summary>
    /// Names the button for an action on the device family the player is holding, so a DualSense player
    /// reads "Cross" and "Circle", never "A" and "B". Words rather than glyphs for now; icon sprites can
    /// replace these strings once there's art.
    /// </summary>
    public static class ButtonPrompts
    {
        public static string For(ControllerFamily family, PromptAction action)
        {
            switch (family)
            {
                case ControllerFamily.PlayStation: return PlayStation(action);
                case ControllerFamily.Nintendo: return Nintendo(action);
                case ControllerFamily.Keyboard: return Keyboard(action);
                default: return Xbox(action);
            }
        }

        private static string PlayStation(PromptAction action)
        {
            switch (action)
            {
                case PromptAction.Confirm: return "Cross";
                case PromptAction.Back: return "Circle";
                case PromptAction.Navigate: return "D-pad";
                case PromptAction.Fire: return "Cross / R2";
                case PromptAction.Fine: return "Square / right stick";
                case PromptAction.PreviousWeapon: return "L1";
                case PromptAction.NextWeapon: return "R1";
                case PromptAction.Pause: return "Options";
                case PromptAction.Aim: return "Left stick ↑↓";
                case PromptAction.Drive: return "D-pad ←→";
                case PromptAction.FlipAim: return "Triangle";
                case PromptAction.Delete: return "Square";
                case PromptAction.Cancel: return "Circle";
                default: return "Left stick ←→";
            }
        }

        private static string Xbox(PromptAction action)
        {
            switch (action)
            {
                case PromptAction.Confirm: return "A";
                case PromptAction.Back: return "B";
                case PromptAction.Navigate: return "D-pad";
                case PromptAction.Fire: return "A / RT";
                case PromptAction.Fine: return "X / right stick";
                case PromptAction.PreviousWeapon: return "LB";
                case PromptAction.NextWeapon: return "RB";
                case PromptAction.Pause: return "Menu";
                case PromptAction.Aim: return "Left stick ↑↓";
                case PromptAction.Drive: return "D-pad ←→";
                case PromptAction.FlipAim: return "Y";
                case PromptAction.Delete: return "X";
                case PromptAction.Cancel: return "B";
                default: return "Left stick ←→";
            }
        }

        // Input System maps by physical position, so the bottom face button (Switch "B") confirms.
        private static string Nintendo(PromptAction action)
        {
            switch (action)
            {
                case PromptAction.Confirm: return "B";
                case PromptAction.Back: return "A";
                case PromptAction.Navigate: return "D-pad";
                case PromptAction.Fire: return "B / ZR";
                case PromptAction.Fine: return "Y / right stick";
                case PromptAction.PreviousWeapon: return "L";
                case PromptAction.NextWeapon: return "R";
                case PromptAction.Pause: return "+";
                case PromptAction.Aim: return "Left stick ↑↓";
                case PromptAction.Drive: return "D-pad ←→";
                case PromptAction.FlipAim: return "X";
                case PromptAction.Delete: return "Y";
                case PromptAction.Cancel: return "A";
                default: return "Left stick ←→";
            }
        }

        private static string Keyboard(PromptAction action)
        {
            switch (action)
            {
                case PromptAction.Confirm: return "Enter";
                case PromptAction.Back: return "Backspace";
                case PromptAction.Navigate: return "Arrows";
                case PromptAction.Fire: return "Space";
                case PromptAction.Fine: return "Shift";
                case PromptAction.PreviousWeapon: return "Q";
                case PromptAction.NextWeapon: return "E";
                case PromptAction.Pause: return "Esc";
                case PromptAction.Aim: return "↑ ↓ / W S";
                case PromptAction.Drive: return "Z C";
                case PromptAction.FlipAim: return "F";
                case PromptAction.Delete: return "Backspace";
                case PromptAction.Cancel: return "Esc";
                default: return "← → / A D";
            }
        }
    }
}
