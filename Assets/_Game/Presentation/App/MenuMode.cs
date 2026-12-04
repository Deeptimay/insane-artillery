namespace Game.Presentation.App
{
    /// <summary>How the player wants to play locally; picks sensible seats so most people never need Custom.</summary>
    public enum MenuMode
    {
        /// <summary>One human (any controller or keyboard) against CPU players.</summary>
        VsCpu,

        /// <summary>All humans, each on their own controller (or sharing one, if chosen).</summary>
        VsFriends,

        /// <summary>Any mix of humans and CPUs, set per player.</summary>
        Custom,

        /// <summary>No turns, no damage to players: test weapons on target dummies that respawn.</summary>
        Practice,
    }
}
