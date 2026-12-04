namespace Game.Platform
{
    /// <summary>Steam achievements, PlayStation trophies, Xbox achievements: all map onto this.</summary>
    public interface IAchievementService
    {
        void Unlock(string achievementId);
        bool IsUnlocked(string achievementId);
    }
}
