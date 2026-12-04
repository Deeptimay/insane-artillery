namespace Game.Platform.Desktop
{
    /// <summary>
    /// Feedback state shared by every input source: one vibration setting, so toggling it affects all
    /// controllers, and one rumble mixer, so sources never fight over the same motors.
    /// </summary>
    public sealed class FeedbackSettings
    {
        public bool RumbleEnabled = true;
        public readonly RumbleMixer Mixer = new RumbleMixer();
    }
}
