namespace Game.Platform
{
    /// <summary>
    /// Platform-neutral achievement names. Each platform implementation maps these to its own ids
    /// (Steam API names, trophy ids), so gameplay code never sees platform ids.
    /// </summary>
    public static class AchievementIds
    {
        public const string FirstVictory = "first_victory";
        public const string Demolition = "demolition";
    }
}
