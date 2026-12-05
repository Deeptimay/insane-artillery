namespace Game.Presentation.UI
{
    /// <summary>Things the player is told to press, independent of which device they hold.</summary>
    public enum PromptAction
    {
        Confirm,
        Back,
        Navigate,
        Fire,
        Fine,
        PreviousWeapon,
        NextWeapon,
        Pause,
        Aim,
        Power,
        Drive,
        FlipAim,

        /// <summary>Delete a typed character (text fields).</summary>
        Delete,

        /// <summary>Leave a text-entry screen. Same as Back on controllers; Esc on a keyboard, where Backspace deletes.</summary>
        Cancel,
    }
}
