namespace Game.Platform
{
    /// <summary>
    /// Which kind of device the player last used, so on-screen prompts can name the right buttons
    /// ("Cross" on a DualSense, "A" on an Xbox pad, "Space" on a keyboard).
    /// </summary>
    public enum ControllerFamily
    {
        Keyboard,
        PlayStation,
        Xbox,
        Nintendo,

        /// <summary>Any other gamepad; prompts use Xbox-style names, the most common convention.</summary>
        Generic,
    }
}
