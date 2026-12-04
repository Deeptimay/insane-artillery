namespace Game.Platform
{
    /// <summary>Ownership of optional content (DLC). Unused until there is DLC, but platforms must provide it.</summary>
    public interface IStoreService
    {
        bool OwnsContent(string contentId);
    }
}
