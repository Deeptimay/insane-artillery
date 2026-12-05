using System;
using System.Collections.Generic;
using Game.Core.Rules;
using Game.Core.Simulation;
using Game.Platform;
using Unity.Collections;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

namespace Game.Online
{
    /// <summary>
    /// IOnlineService using Multiplayer Services sessions (lobby, join codes, Relay) for matchmaking and
    /// Netcode for GameObjects named messages for the command relay.
    /// </summary>
    /// <remarks>
    /// No NetworkObjects or NetworkVariables are used: game state is never synchronised, only the match
    /// settings once and then ShotCommands. Each peer's deterministic simulation does the rest. Names (lobby)
    /// and aim previews (live barrels) also travel, but only for display.
    /// Relay means players never need to open ports, and it works the same on every platform (crossplay).
    /// </remarks>
    public sealed class NetcodeOnlineService : IOnlineService, IDisposable
    {
        private const string StartMessage = "artillery.start";
        private const string ShotRequestMessage = "artillery.shot-request";
        private const string ShotMessage = "artillery.shot";
        private const string NameMessage = "artillery.name";     // joiner -> host: my name
        private const string RosterMessage = "artillery.roster"; // host -> joiners: everyone's names
        private const string AimMessage = "artillery.aim";       // aim previews, relayed by the host
        private const int MessageCapacity = 1024;

        private readonly Dictionary<ulong, int> _seatByClient = new Dictionary<ulong, int>();
        private readonly Dictionary<ulong, string> _nameByClient = new Dictionary<ulong, string>();
        private readonly List<string> _lobbyNames = new List<string>();
        // Clients that have left. The disconnect callback may run before Netcode drops them from its list, and
        // client ids are never reused within a session, so they're filtered out of the roster explicitly.
        private readonly HashSet<ulong> _departed = new HashSet<ulong>();
        private string _localName = "";
        private NetworkManager _network;
        private ISession _session;
        private bool _handlersRegistered;

        // Bumped by Leave(). An async Host/Join that finishes after the player cancelled sees a different
        // number and throws its now-unwanted session away instead of silently staying connected.
        private int _attempt;

        public OnlineState State { get; private set; } = OnlineState.Offline;
        public bool IsHost { get; private set; }
        public string JoinCode => _session?.Code ?? "";
        public string LastError { get; private set; } = "";
        public int LocalLobbyIndex { get; private set; } = -1;

        public string LocalName
        {
            get => _localName;
            set
            {
                string clean = PlayerNameRules.Clean(value);
                if (clean == _localName) return;
                _localName = clean;
                if (_network != null && _network.IsServer) SendRoster();
                else SendName();
            }
        }

        public IReadOnlyList<string> LobbyNames
        {
            get
            {
                if (IsHost) RebuildHostRoster();
                return _lobbyNames;
            }
        }

        public int ConnectedPlayers
        {
            get
            {
                if (_network != null && _network.IsServer) return _network.ConnectedClientsIds.Count;
                return _session?.PlayerCount ?? 0;
            }
        }

        public event Action<OnlineMatchStart> MatchStarted;
        public event Action<int, ShotCommand> ShotRequested;
        public event Action<ShotCommand> ShotReceived;
        public event Action<int> SeatDisconnected;
        public event Action<AimPreview> AimReceived;

        public async void Host(int maxPlayers)
        {
            // async void is only acceptable for fire-and-forget entry points like this one; every failure
            // is caught and surfaced through State/LastError instead of being lost.
            if (State != OnlineState.Offline) return;
            State = OnlineState.Connecting;
            int attempt = _attempt;
            try
            {
                await SignInAsync();
                if (attempt != _attempt) return;
                EnsureNetworkManager();
                var options = new SessionOptions { MaxPlayers = maxPlayers, IsPrivate = true }.WithRelayNetwork();
                ISession session = await MultiplayerService.Instance.CreateSessionAsync(options);
                if (!Adopt(session, attempt)) return;
                IsHost = true;
                LocalLobbyIndex = 0;
                State = OnlineState.InLobby;
            }
            catch (Exception exception)
            {
                if (attempt == _attempt) Fail("Couldn't host: " + exception.Message);
            }
        }

        public async void Join(string joinCode)
        {
            if (State != OnlineState.Offline) return;
            State = OnlineState.Connecting;
            int attempt = _attempt;
            try
            {
                await SignInAsync();
                if (attempt != _attempt) return;
                EnsureNetworkManager();
                ISession session = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode.Trim().ToUpperInvariant());
                if (!Adopt(session, attempt)) return;
                IsHost = false;
                State = OnlineState.InLobby;
            }
            catch (Exception exception)
            {
                if (attempt == _attempt) Fail("Couldn't join: " + exception.Message);
            }
        }

        public void Leave()
        {
            _attempt++;
            ISession session = _session;
            _session = null;
            if (session != null)
            {
                session.RemovedFromSession -= OnRemovedFromSession;
                session.Deleted -= OnRemovedFromSession;
                LeaveQuietly(session);
            }

            if (_network != null && _network.IsListening) _network.Shutdown();

            _seatByClient.Clear();
            _nameByClient.Clear();
            _departed.Clear();
            _lobbyNames.Clear();
            LocalLobbyIndex = -1;
            _handlersRegistered = false;
            IsHost = false;
            State = OnlineState.Offline;
            LastError = "";
        }

        public void StartMatch(OnlineMatchStart settings)
        {
            if (!IsHost || _network == null || !_network.IsServer) return;

            int cpuSeats = 0;
            for (int seat = 0; seat < settings.PlayerCount; seat++)
                if (settings.IsCpuSeat(seat)) cpuSeats++;
            int humanSeats = settings.PlayerCount - cpuSeats;

            // Host is seat 0; remote players fill the following seats in connection order. Anyone who joined
            // after the host decided the player count doesn't fit and is disconnected.
            _seatByClient.Clear();
            _seatByClient[_network.LocalClientId] = 0;
            int nextSeat = 1;
            var lateJoiners = new List<ulong>();
            foreach (ulong clientId in _network.ConnectedClientsIds)
            {
                if (clientId == _network.LocalClientId) continue;
                if (nextSeat < humanSeats) _seatByClient[clientId] = nextSeat++;
                else lateJoiners.Add(clientId);
            }

            foreach (ulong clientId in lateJoiners) _network.DisconnectClient(clientId);

            var names = new string[settings.PlayerCount];
            foreach (KeyValuePair<ulong, int> pair in _seatByClient)
                names[pair.Value] = pair.Key == _network.LocalClientId ? _localName : NameOf(pair.Key);
            settings = settings.WithNames(names);

            foreach (KeyValuePair<ulong, int> pair in _seatByClient)
            {
                if (pair.Key == _network.LocalClientId) continue;
                using (var writer = new FastBufferWriter(256, Allocator.Temp, MessageCapacity))
                {
                    WriteStart(writer, settings.ForSeat(pair.Value));
                    _network.CustomMessagingManager.SendNamedMessage(StartMessage, pair.Key, writer);
                }
            }

            LockSession();
            State = OnlineState.InMatch;
            MatchStarted?.Invoke(settings.ForSeat(0));
        }

        public void SendShot(ShotCommand command)
        {
            if (State != OnlineState.InMatch) return;

            if (IsHost)
            {
                ShotRequested?.Invoke(0, command);
                return;
            }

            using (var writer = new FastBufferWriter(32, Allocator.Temp))
            {
                WriteShot(writer, command);
                _network.CustomMessagingManager.SendNamedMessage(ShotRequestMessage, NetworkManager.ServerClientId, writer);
            }
        }

        public void BroadcastShot(ShotCommand command)
        {
            if (!IsHost || State != OnlineState.InMatch) return;

            foreach (ulong clientId in _seatByClient.Keys)
            {
                if (clientId == _network.LocalClientId) continue;
                using (var writer = new FastBufferWriter(32, Allocator.Temp))
                {
                    WriteShot(writer, command);
                    _network.CustomMessagingManager.SendNamedMessage(ShotMessage, clientId, writer);
                }
            }

            // The host applies its own broadcast directly, so it follows exactly the same path as clients.
            ShotReceived?.Invoke(command);
        }

        public void SendAim(AimPreview preview)
        {
            if (State != OnlineState.InMatch || _network == null) return;
            if (IsHost) RelayAim(preview, except: _network.LocalClientId);
            else SendAimTo(NetworkManager.ServerClientId, preview);
        }

        public void Dispose()
        {
            Leave();
            if (_network != null) UnityEngine.Object.Destroy(_network.gameObject);
            _network = null;
        }

        private static async System.Threading.Tasks.Task SignInAsync()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                var options = new InitializationOptions();

                // Each Editor or development-build instance gets its own anonymous identity, so two copies on
                // one machine (e.g. Multiplayer Play Mode) don't collide as "the same player".
                if (Application.isEditor || Debug.isDebugBuild)
                    options.SetProfile("dev" + UnityEngine.Random.Range(0, 1000000));

                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        private void EnsureNetworkManager()
        {
            if (_network != null) return;

            // Build it inactive so NetworkManager's Awake sees a complete config, then switch it on.
            var go = new GameObject("NetworkManager");
            go.SetActive(false);
            UnityEngine.Object.DontDestroyOnLoad(go);
            UnityTransport transport = go.AddComponent<UnityTransport>();
            _network = go.AddComponent<NetworkManager>();
            _network.NetworkConfig = new NetworkConfig { NetworkTransport = transport };
            go.SetActive(true);

            _network.OnServerStarted += RegisterHandlers;
            _network.OnClientStarted += RegisterHandlers;
            _network.OnClientStopped += _ => _handlersRegistered = false;
            _network.OnClientDisconnectCallback += OnClientDisconnected;
            _network.OnClientConnectedCallback += OnClientConnected;
        }

        private void RegisterHandlers()
        {
            if (_handlersRegistered || _network.CustomMessagingManager == null) return;
            _handlersRegistered = true;

            _network.CustomMessagingManager.RegisterNamedMessageHandler(StartMessage, OnStartMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(ShotRequestMessage, OnShotRequestMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(ShotMessage, OnShotMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(NameMessage, OnNameMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(RosterMessage, OnRosterMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(AimMessage, OnAimMessage);
        }

        /// <returns>False if the player cancelled while this session was being created; it's then left.</returns>
        private bool Adopt(ISession session, int attempt)
        {
            if (attempt != _attempt)
            {
                LeaveQuietly(session);
                if (_network != null && _network.IsListening) _network.Shutdown();
                return false;
            }

            _session = session;

            // The session may have started Netcode before our event hooks ran; register now just in case.
            RegisterHandlers();
            _session.RemovedFromSession += OnRemovedFromSession;
            _session.Deleted += OnRemovedFromSession;
            return true;
        }

        private void OnRemovedFromSession()
        {
            if (State != OnlineState.Offline) Fail("The session ended.");
        }

        private void OnClientDisconnected(ulong clientId)
        {
            if (State == OnlineState.Offline) return;

            if (IsHost)
            {
                _nameByClient.Remove(clientId);
                _departed.Add(clientId);
                if (State == OnlineState.InLobby) SendRoster();
                if (_seatByClient.TryGetValue(clientId, out int seat))
                {
                    _seatByClient.Remove(clientId);
                    if (State == OnlineState.InMatch) SeatDisconnected?.Invoke(seat);
                }

                return;
            }

            Fail("Lost connection to the host.");
        }

        private void OnClientConnected(ulong clientId)
        {
            // IsServer, not IsHost: the host's own connection fires while CreateSessionAsync is still running,
            // before IsHost is set.
            if (_network == null) return;
            if (_network.IsServer) SendRoster(); // a new face in the lobby (their name follows shortly)
            else if (clientId == _network.LocalClientId) SendName();
        }

        /// <summary>Joiner: tells the host what this player is called.</summary>
        private void SendName()
        {
            if (_network == null || _network.IsServer || !_network.IsConnectedClient) return;
            using (var writer = new FastBufferWriter(64, Allocator.Temp, MessageCapacity))
            {
                writer.WriteValueSafe(_localName);
                _network.CustomMessagingManager.SendNamedMessage(NameMessage, NetworkManager.ServerClientId, writer);
            }
        }

        private void OnNameMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (_network == null || !_network.IsServer) return;
            reader.ReadValueSafe(out string name);
            _nameByClient[senderClientId] = PlayerNameRules.Clean(name);
            SendRoster();
        }

        /// <summary>Host: the lobby's names in seat order (host first, then by connection, as StartMatch seats them).</summary>
        private void RebuildHostRoster()
        {
            _lobbyNames.Clear();
            if (_network == null || !_network.IsServer) return;
            _lobbyNames.Add(_localName);
            foreach (ulong clientId in _network.ConnectedClientsIds)
                if (IsJoiner(clientId)) _lobbyNames.Add(NameOf(clientId));
        }

        private bool IsJoiner(ulong clientId) => clientId != _network.LocalClientId && !_departed.Contains(clientId);

        private string NameOf(ulong clientId) => _nameByClient.TryGetValue(clientId, out string name) ? name : "";

        /// <summary>Host: sends every joiner the current list, and where they are in it.</summary>
        private void SendRoster()
        {
            if (_network == null || !_network.IsServer) return;
            RebuildHostRoster();
            int index = 1;
            foreach (ulong clientId in _network.ConnectedClientsIds)
            {
                if (!IsJoiner(clientId)) continue;
                using (var writer = new FastBufferWriter(256, Allocator.Temp, MessageCapacity))
                {
                    writer.WriteValueSafe(index++);
                    writer.WriteValueSafe(_lobbyNames.Count);
                    foreach (string name in _lobbyNames) writer.WriteValueSafe(name ?? "");
                    _network.CustomMessagingManager.SendNamedMessage(RosterMessage, clientId, writer);
                }
            }
        }

        private void OnRosterMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (IsHost || senderClientId != NetworkManager.ServerClientId) return;
            reader.ReadValueSafe(out int yourIndex);
            reader.ReadValueSafe(out int count);
            _lobbyNames.Clear();
            for (int i = 0; i < Mathf.Clamp(count, 0, 16); i++)
            {
                reader.ReadValueSafe(out string name);
                _lobbyNames.Add(PlayerNameRules.Clean(name));
            }

            LocalLobbyIndex = yourIndex;
        }

        private void OnAimMessage(ulong senderClientId, FastBufferReader reader)
        {
            AimPreview preview = ReadAim(reader);
            if (IsHost)
            {
                // A joiner may only preview its own seat: the seat comes from who sent it, not from the message.
                if (State != OnlineState.InMatch || !_seatByClient.TryGetValue(senderClientId, out int seat)) return;
                RelayAim(new AimPreview(seat, preview.TurnNumber, preview.AngleDegrees, preview.Power, preview.WeaponId),
                    except: senderClientId);
                return;
            }

            if (senderClientId == NetworkManager.ServerClientId) AimReceived?.Invoke(preview);
        }

        /// <summary>Host: passes a preview to every joiner except its sender, and shows it here too if it isn't ours.</summary>
        private void RelayAim(AimPreview preview, ulong except)
        {
            foreach (ulong clientId in _seatByClient.Keys)
                if (clientId != except && clientId != _network.LocalClientId) SendAimTo(clientId, preview);
            if (except != _network.LocalClientId) AimReceived?.Invoke(preview);
        }

        private void SendAimTo(ulong clientId, AimPreview preview)
        {
            using (var writer = new FastBufferWriter(32, Allocator.Temp))
            {
                writer.WriteValueSafe(preview.Seat);
                writer.WriteValueSafe(preview.TurnNumber);
                writer.WriteValueSafe(preview.AngleDegrees);
                writer.WriteValueSafe(preview.Power);
                writer.WriteValueSafe(preview.WeaponId);
                // Unreliable: a newer preview replaces a lost one, so resending would only add delay.
                _network.CustomMessagingManager.SendNamedMessage(AimMessage, clientId, writer, NetworkDelivery.UnreliableSequenced);
            }
        }

        private static AimPreview ReadAim(FastBufferReader reader)
        {
            reader.ReadValueSafe(out int seat);
            reader.ReadValueSafe(out int turn);
            reader.ReadValueSafe(out int angle);
            reader.ReadValueSafe(out int power);
            reader.ReadValueSafe(out int weapon);
            return new AimPreview(seat, turn, angle, power, weapon);
        }

        private void OnStartMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (IsHost || senderClientId != NetworkManager.ServerClientId) return;

            OnlineMatchStart start = ReadStart(reader);
            State = OnlineState.InMatch;
            MatchStarted?.Invoke(start);
        }

        private void OnShotRequestMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (!IsHost || !_seatByClient.TryGetValue(senderClientId, out int seat)) return;
            ShotRequested?.Invoke(seat, ReadShot(reader));
        }

        private void OnShotMessage(ulong senderClientId, FastBufferReader reader)
        {
            if (IsHost || senderClientId != NetworkManager.ServerClientId) return;
            ShotReceived?.Invoke(ReadShot(reader));
        }

        private void LockSession()
        {
            // Stop strangers joining a match in progress. Failure here isn't fatal, so don't await it.
            if (_session == null || !_session.IsHost) return;
            IHostSession host = _session.AsHost();
            host.IsLocked = true;
            _ = host.SavePropertiesAsync();
        }

        private static async void LeaveQuietly(ISession session)
        {
            try
            {
                await session.LeaveAsync();
            }
            catch (Exception exception)
            {
                Debug.LogWarning("Leaving session failed: " + exception.Message);
            }
        }

        private void Fail(string message)
        {
            Debug.LogWarning(message);
            LastError = message;
            State = OnlineState.Failed;
        }

        private static void WriteShot(FastBufferWriter writer, ShotCommand command)
        {
            writer.WriteValueSafe(command.TurnNumber);
            writer.WriteValueSafe(command.AngleDegrees);
            writer.WriteValueSafe(command.Power);
            writer.WriteValueSafe(command.WeaponId);
            writer.WriteValueSafe(command.DriveColumns);
        }

        private static ShotCommand ReadShot(FastBufferReader reader)
        {
            reader.ReadValueSafe(out int turn);
            reader.ReadValueSafe(out int angle);
            reader.ReadValueSafe(out int power);
            reader.ReadValueSafe(out int weapon);
            reader.ReadValueSafe(out int drive);
            return new ShotCommand(turn, angle, power, weapon, drive);
        }

        private static void WriteStart(FastBufferWriter writer, OnlineMatchStart start)
        {
            writer.WriteValueSafe(start.Seed);
            writer.WriteValueSafe(start.PlayerCount);
            writer.WriteValueSafe((int)start.Terrain);
            writer.WriteValueSafe(start.WindEnabled);
            writer.WriteValueSafe(start.CpuSeatMask);
            writer.WriteValueSafe((int)start.CpuDifficulty);
            writer.WriteValueSafe(start.LocalSeat);
            writer.WriteValueSafe(start.Names.Length);
            foreach (string name in start.Names) writer.WriteValueSafe(name ?? "");
        }

        private static OnlineMatchStart ReadStart(FastBufferReader reader)
        {
            reader.ReadValueSafe(out ulong seed);
            reader.ReadValueSafe(out int playerCount);
            reader.ReadValueSafe(out int terrain);
            reader.ReadValueSafe(out bool wind);
            reader.ReadValueSafe(out int cpuMask);
            reader.ReadValueSafe(out int difficulty);
            reader.ReadValueSafe(out int localSeat);
            reader.ReadValueSafe(out int nameCount);
            var names = new string[Mathf.Clamp(nameCount, 0, MatchSettings.MaxPlayers)];
            for (int i = 0; i < names.Length; i++)
            {
                reader.ReadValueSafe(out string name);
                names[i] = PlayerNameRules.Clean(name);
            }

            return new OnlineMatchStart(seed, playerCount, (TerrainStyle)terrain, wind, cpuMask, (CpuDifficulty)difficulty,
                localSeat, names);
        }
    }
}
