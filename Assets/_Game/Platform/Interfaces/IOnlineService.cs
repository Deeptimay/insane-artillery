using System;
using Game.Core.Rules;

namespace Game.Platform
{
    /// <summary>
    /// Online play by command relay. Peers send only ShotCommands; the host checks each one and broadcasts
    /// it, and every peer (host included) applies commands in the order the host broadcast them.
    /// </summary>
    public interface IOnlineService
    {
        OnlineState State { get; }
        bool IsHost { get; }

        /// <summary>Code other players type to join; valid while hosting.</summary>
        string JoinCode { get; }

        /// <summary>Human players connected, including this one.</summary>
        int ConnectedPlayers { get; }

        string LastError { get; }

        void Host(int maxPlayers);
        void Join(string joinCode);
        void Leave();

        /// <summary>Host only. Assigns seats to connected players and tells everyone to start.</summary>
        void StartMatch(OnlineMatchStart settings);

        /// <summary>Asks the host to fire this shot for the local seat.</summary>
        void SendShot(ShotCommand command);

        /// <summary>Host only. Sends an approved shot to every peer, including the host itself.</summary>
        void BroadcastShot(ShotCommand command);

        /// <summary>Raised on every peer with that peer's own LocalSeat.</summary>
        event Action<OnlineMatchStart> MatchStarted;

        /// <summary>Host only: a peer wants to fire. Arguments: requesting seat, command.</summary>
        event Action<int, ShotCommand> ShotRequested;

        /// <summary>An approved shot to apply to the local simulation.</summary>
        event Action<ShotCommand> ShotReceived;

        /// <summary>Host only: the seat whose player disconnected mid-match.</summary>
        event Action<int> SeatDisconnected;
    }
}
