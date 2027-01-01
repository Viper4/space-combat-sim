using System.Collections.Generic;
using System.Collections.ObjectModel;
using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Transporting;
using UnityEngine;

public class PlayerInfoRelay : NetworkBehaviour
{
    private const float UsernameUpdateInterval = 0.25f;

    private sealed class Participant
    {
        public NetworkConnection Connection { get; }
        public string PendingUsername;
        public float NextUsernameUpdate;

        public Participant(NetworkConnection connection)
        {
            Connection = connection;
        }
    }

    public static PlayerInfoRelay Instance { get; private set; }
    public IReadOnlyDictionary<int, PlayerInfo> Players { get; private set; }
    public int Capacity => _capacity.Value;

    private readonly SyncDictionary<int, PlayerInfo> _players = new();
    private readonly SyncVar<int> _capacity = new();
    private readonly Dictionary<int, Participant> _participants = new();
    private NetworkConnection _hostConnection;
    private int _hostCapacity;

    internal void ConfigureHost(int capacity, NetworkConnection hostConnection)
    {
        _hostCapacity = capacity;
        _hostConnection = hostConnection;
    }

    public override void OnStartNetwork()
    {
        Instance = this;
        Players = new ReadOnlyDictionary<int, PlayerInfo>(_players);
        _players.OnChange += HandleRosterChange;
        _capacity.OnChange += HandleCapacityChange;
    }

    public override void OnStartServer()
    {
        _capacity.Value = _hostCapacity;
        ServerManager.OnAuthenticationResult += HandleAuthentication;
        ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;

        Admit(_hostConnection);
        foreach (NetworkConnection connection in new List<NetworkConnection>(ServerManager.Clients.Values))
        {
            Admit(connection);
        }
    }

    public override void OnStartClient()
    {
        SubmitUsername(LobbyManager.Instance != null ? LobbyManager.Instance.GetLocalUsername() : null);
        PlayerRegistry.NotifyChanged();
    }

    public override void OnStopServer()
    {
        ServerManager.OnAuthenticationResult -= HandleAuthentication;
        ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
        _participants.Clear();
        _hostConnection = null;
        _hostCapacity = 0;
    }

    public override void OnStopNetwork()
    {
        _players.OnChange -= HandleRosterChange;
        _capacity.OnChange -= HandleCapacityChange;
        if (Instance == this)
        {
            Instance = null;
            PlayerRegistry.NotifyChanged();
        }
    }

    internal void SetCapacity(int capacity)
    {
        if (IsServerInitialized)
        {
            _capacity.Value = Mathf.Max(0, capacity);
        }
    }

    internal bool IsAdmitted(NetworkConnection connection)
    {
        return IsServerInitialized && TryGetParticipant(connection, out _);
    }

    internal void SubmitUsername(string username)
    {
        if (IsServerInitialized)
        {
            RequestUsername(username, LocalConnection);
        }
        else if (IsClientInitialized)
        {
            RequestUsernameServerRpc(username);
        }
    }

    [ServerRpc(RequireOwnership = false)]
    private void RequestUsernameServerRpc(string username, NetworkConnection sender = null)
    {
        RequestUsername(username, sender);
    }

    private void RequestUsername(string username, NetworkConnection sender)
    {
        if (!TryGetParticipant(sender, out Participant participant) ||
            !PlayerInfo.TryNormalizeUsername(username, sender.ClientId, out string normalized))
        {
            return;
        }

        participant.PendingUsername = normalized;
        ApplyPendingUsername(participant, Time.unscaledTime);
    }

    private void Update()
    {
        if (!IsServerInitialized)
        {
            return;
        }

        float now = Time.unscaledTime;
        foreach (Participant participant in _participants.Values)
        {
            ApplyPendingUsername(participant, now);
        }
    }

    private void ApplyPendingUsername(Participant participant, float now)
    {
        string username = participant.PendingUsername;
        if (username == null || now < participant.NextUsernameUpdate || !participant.Connection.IsActive)
        {
            return;
        }

        participant.PendingUsername = null;
        int clientId = participant.Connection.ClientId;
        PlayerInfo info = _players[clientId];
        if (info.Username == username)
        {
            return;
        }

        participant.NextUsernameUpdate = now + UsernameUpdateInterval;
        info.Username = username;
        _players[clientId] = info;
    }

    private bool TryGetParticipant(NetworkConnection connection, out Participant participant)
    {
        participant = null;
        return IsCurrentAuthenticatedConnection(connection) &&
            _participants.TryGetValue(connection.ClientId, out participant) &&
            ReferenceEquals(participant.Connection, connection);
    }

    private bool IsCurrentAuthenticatedConnection(NetworkConnection connection)
    {
        return connection != null && connection.IsActive && connection.IsAuthenticated &&
            ServerManager.Clients.TryGetValue(connection.ClientId, out NetworkConnection current) &&
            ReferenceEquals(current, connection);
    }

    private void Admit(NetworkConnection connection)
    {
        if (!IsCurrentAuthenticatedConnection(connection) || _participants.ContainsKey(connection.ClientId))
        {
            return;
        }

        if (Capacity > 0 && _participants.Count >= Capacity)
        {
            ServerManager.Kick(connection, KickReason.Unset);
            return;
        }

        int clientId = connection.ClientId;
        PlayerInfo info = PlayerInfo.Default(clientId);
        if (ReferenceEquals(connection, _hostConnection) &&
            PlayerInfo.TryNormalizeUsername(LobbyManager.Instance != null ? LobbyManager.Instance.GetLocalUsername() : null, clientId, out string username))
        {
            info.Username = username;
        }

        _participants.Add(clientId, new Participant(connection));
        _players.Add(clientId, info);
    }

    private void HandleAuthentication(NetworkConnection connection, bool authenticated)
    {
        if (authenticated)
        {
            Admit(connection);
        }
    }

    private void HandleRemoteConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        int clientId = connection.ClientId;
        if (args.ConnectionState != RemoteConnectionState.Stopped ||
            !_participants.TryGetValue(clientId, out Participant participant) ||
            !ReferenceEquals(participant.Connection, connection))
        {
            return;
        }

        _participants.Remove(clientId);
        _players.Remove(clientId);
    }

    private void HandleRosterChange(SyncDictionaryOperation operation, int clientId, PlayerInfo info, bool asServer)
    {
        if (asServer || (!IsServerInitialized && operation == SyncDictionaryOperation.Complete))
        {
            PlayerRegistry.NotifyChanged();
        }
    }

    private void HandleCapacityChange(int previous, int next, bool asServer)
    {
        if (asServer || !IsServerInitialized)
        {
            PlayerRegistry.NotifyChanged();
        }
    }
}
