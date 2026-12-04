namespace Game.Platform
{
    public enum OnlineState
    {
        Offline,
        Connecting,

        /// <summary>In a session, waiting for the host to start.</summary>
        InLobby,

        InMatch,

        /// <summary>Something went wrong; see IOnlineService.LastError. Call Leave to reset.</summary>
        Failed,
    }
}
