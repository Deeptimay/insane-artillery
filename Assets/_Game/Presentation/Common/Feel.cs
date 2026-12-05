namespace Game.Presentation.Common
{
    /// <summary>
    /// How strongly the game hits the senses. The game is calm by default: no camera shake or zoom punches,
    /// soft controller rumble, gentle flashes and rounded-off sounds, so any screen is a restful place to be.
    /// "Lively" (a menu setting) brings back the full punch for players who want it.
    /// </summary>
    /// <remarks>
    /// One static switch read by the camera, effects and audio, so the whole presentation agrees. It only
    /// changes how things look and sound, never the simulation.
    /// </remarks>
    public static class Feel
    {
        public static bool Lively { get; set; }

        /// <summary>Camera shake and zoom punches.</summary>
        public static float Motion => Lively ? 1f : 0f;

        /// <summary>Controller rumble strength.</summary>
        public static float Rumble => Lively ? 1f : 0.35f;

        /// <summary>Brightness of light flashes: blasts lighting the ground, lightning lighting the sky.</summary>
        public static float Flash => Lively ? 1f : 0.45f;

        /// <summary>Loudness of battle sounds relative to music and nature.</summary>
        public static float Impact => Lively ? 1f : 0.6f;
    }
}
