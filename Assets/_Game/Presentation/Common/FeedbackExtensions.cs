using Game.Platform;

namespace Game.Presentation.Common
{
    /// <summary>Controller rumble scaled by <see cref="Feel"/>: gameplay asks for a rumble, the feel decides how strong.</summary>
    public static class FeedbackExtensions
    {
        public static void Felt(this IControllerFeedback feedback, float low, float high, float seconds) =>
            feedback.Rumble(low * Feel.Rumble, high * Feel.Rumble, seconds);
    }
}
