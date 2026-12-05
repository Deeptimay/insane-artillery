using System;
using System.Collections.Generic;
using Game.Core.Rules;

namespace Game.Platform
{
    /// <summary>
    /// Online play by command relay. Peers send only ShotCommands; the host checks each one and broadcasts
    /// it, and every peer (host included) applies commands in the order the host broadcast them.
    /// </summary>
    /// <remarks>
    /// Besides commands, two kinds of display-only data travel: player names (in the lobby) and aim previews
    /// (while aiming). Neither is simulation state, and neither changes what the simulation does.
    /// </remarks>
    public interface IOnlineService
    {
        OnlineState State { get; }
        bool IsHost { get; }

        /// <summary>Code other players type to join; valid while hosting.</summary>
        string JoinCode { get; }

        /// <summary>Human players connected, including this one.</summary>
        int ConnectedPlayers { get; }

        string LastError { get; }

        /// <summary>
        /// This player's name as others will see it. Set before Host or Join; changing it in the lobby updates
        /// everyone's list.
        /// </summary>
        string LocalName { get; set; }

        /// <summary>
        /// Names of everyone in the lobby, in seat order (the host first). Empty entries are players whose name
        /// hasn't arrived yet. Kept up to date for joiners by the host.
        /// </summary>
        IReadOnlyList<string> LobbyNames { get; }

        /// <summary>Index of this player in <see cref="LobbyNames"/>, or -1 if not known yet.</summary>
        int LocalLobbyIndex { get; }

        void Host(int maxPlayers);
        void Join(string joinCode);
        void Leave();

        /// <summary>Host only. Assigns seats to connected players and tells everyone to start.</summary>
        void StartMatch(OnlineMatchStart settings);

        /// <summary>Asks the host to fire this shot for the local seat.</summary>
        void SendShot(ShotCommand command);

        /// <summary>Host only. Sends an approved shot to every peer, including the host itself.</summary>
        void BroadcastShot(ShotCommand command);

        /// <summary>
        /// Shares where a seat this machine controls is aiming (its player, or the host's CPUs). Unreliable and
        /// cheap: sent often, and a lost one simply isn't shown.
        /// </summary>
        void SendAim(AimPreview preview);

        /// <summary>Another machine's aim preview, already checked by the host to come from that seat's owner.</summary>
        event Action<AimPreview> AimReceived;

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
