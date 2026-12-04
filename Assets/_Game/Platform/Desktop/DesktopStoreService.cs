namespace Game.Platform.Desktop
{
    /// <summary>Development stand-in: everything is owned. Steam's version will ask Steamworks.</summary>
    public sealed class DesktopStoreService : IStoreService
    {
        public bool OwnsContent(string contentId) => true;
    }
}
