namespace Game.Platform
{
    /// <summary>
    /// Small named text blobs (settings, unlocked achievements). Consoles have their own save APIs with
    /// size limits and user accounts, which is why gameplay never touches files directly.
    /// </summary>
    public interface ISaveService
    {
        bool TryLoad(string key, out string data);
        void Save(string key, string data);
    }
}
