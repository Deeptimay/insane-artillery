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
    /// settings once and then ShotCommands. Each peer's deterministic simulation does the rest.
    /// Relay means players never need to open ports, and it works the same on every platform (crossplay).
    /// </remarks>
    public sealed class NetcodeOnlineService : IOnlineService, IDisposable
    {
        private const string StartMessage = "artillery.start";
        private const string ShotRequestMessage = "artillery.shot-request";
        private const string ShotMessage = "artillery.shot";

        private readonly Dictionary<ulong, int> _seatByClient = new Dictionary<ulong, int>();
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

            foreach (KeyValuePair<ulong, int> pair in _seatByClient)
            {
                if (pair.Key == _network.LocalClientId) continue;
                using (var writer = new FastBufferWriter(64, Allocator.Temp))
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
        }

        private void RegisterHandlers()
        {
            if (_handlersRegistered || _network.CustomMessagingManager == null) return;
            _handlersRegistered = true;

            _network.CustomMessagingManager.RegisterNamedMessageHandler(StartMessage, OnStartMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(ShotRequestMessage, OnShotRequestMessage);
            _network.CustomMessagingManager.RegisterNamedMessageHandler(ShotMessage, OnShotMessage);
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
                if (_seatByClient.TryGetValue(clientId, out int seat))
                {
                    _seatByClient.Remove(clientId);
                    if (State == OnlineState.InMatch) SeatDisconnected?.Invoke(seat);
                }

                return;
            }

            Fail("Lost connection to the host.");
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
            return new OnlineMatchStart(seed, playerCount, (TerrainStyle)terrain, wind, cpuMask, (CpuDifficulty)difficulty, localSeat);
        }
    }
}
