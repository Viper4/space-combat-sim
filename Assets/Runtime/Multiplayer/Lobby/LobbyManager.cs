using System;
using System.Collections;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Serialization;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

public class LobbyManager : MonoBehaviour
{
    private const string MenuScene = "StartScene";
    private const string GameScene = "MainScene";
    private const float AddressLookupTimeout = 5f;
    private const int InviteLookupTimeout = 5;

    [Header("Main Server")]
    [FormerlySerializedAs("mainServerAddress")]
    [SerializeField]
    private string _mainServerAddress;
    [FormerlySerializedAs("mainServerPort")]
    [SerializeField]
    private ushort _mainServerPort = 7770;

    [Header("Private Lobby")]
    [FormerlySerializedAs("privateServerPort")]
    [SerializeField]
    private ushort _privateServerPort = 7771;
    [FormerlySerializedAs("playerInfoRelayPrefab")]
    [SerializeField]
    private NetworkObject _playerInfoRelayPrefab;

    [Header("Connection Diagnostics")]
    [Tooltip("Timeout in seconds for client connection and authentication.")]
    [FormerlySerializedAs("connectionTimeoutSeconds")]
    [SerializeField]
    private float _connectionTimeoutSeconds = 5f;
    [FormerlySerializedAs("kickWindowSeconds")]
    [SerializeField]
    private float _kickWindowSeconds = 2f;

    public enum LobbyState
    {
        Disconnected,
        Connecting,
        Hosting,
        Connected,
        Disconnecting,
        Offline
    }

    private enum ConnectTarget
    {
        MainServer,
        PrivateLobby,
        LocalHost
    }

    public static LobbyManager Instance { get; private set; }
    public LobbyState State { get; private set; } = LobbyState.Disconnected;
    public bool IsHosting => State == LobbyState.Hosting;
    public string InviteCode { get; private set; }
    public bool IsInviteLookupPending { get; private set; }

    public event Action<LobbyState> OnStateChanged;
    public event Action<string> OnConnectionFailed;
    public event Action<string> OnInviteCodeReady;
    public event Action<int, int> OnPlayerCountChanged;

    private NetworkManager _networkManager;
    private Transport Transport => _networkManager.TransportManager.Transport;
    private NetworkObject _hostRelay;
    private UnityWebRequest _inviteRequest;
    private int _sessionVersion;
    private int _maxPlayers;
    private string _localUsername;
    private bool _gameStartRequested;

    private ConnectTarget _connectTarget;
    private string _lastAttemptedAddress;
    private ushort _lastAttemptedPort;
    private float _connectionStartTime;
    private bool _transportConnected;
    private float _connectedStartTime;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        _networkManager = GetComponentInParent<NetworkManager>();
        if (transform.parent == null)
        {
            DontDestroyOnLoad(gameObject);
        }
    }

    private void OnEnable()
    {
        if (Instance != this || _networkManager == null)
        {
            return;
        }

        _networkManager.ClientManager.OnClientConnectionState += HandleClientState;
        _networkManager.ClientManager.OnAuthenticated += HandleClientAuthenticated;
        _networkManager.ServerManager.OnServerConnectionState += HandleServerState;
        PlayerRegistry.Changed += UpdatePlayerCount;
    }

    private void OnDisable()
    {
        if (Instance != this)
        {
            return;
        }

        CancelAsyncWork();
        StopAllCoroutines();
        if (_networkManager != null && _networkManager.TransportManager != null)
        {
            _networkManager.ClientManager.OnClientConnectionState -= HandleClientState;
            _networkManager.ClientManager.OnAuthenticated -= HandleClientAuthenticated;
            _networkManager.ServerManager.OnServerConnectionState -= HandleServerState;

            if (State != LobbyState.Disconnected)
            {
                StopSessionTransport();
            }
        }

        PlayerRegistry.Changed -= UpdatePlayerCount;
        _gameStartRequested = false;
        State = LobbyState.Disconnected;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    public void LoadSingleplayer()
    {
        if (!CanBeginSession())
        {
            return;
        }

        SetState(LobbyState.Offline);
        if (State == LobbyState.Offline && !SceneLoader.Instance.TryBeginOfflineLoad(GameScene))
        {
            EndSession("Could not load the game scene.");
        }
    }

    public void ConnectToMainServer()
    {
        BeginJoin(_mainServerAddress, _mainServerPort, ConnectTarget.MainServer);
    }

    public void HostPrivateLobby(int maxPlayers = 0)
    {
        if (!CanBeginSession())
        {
            return;
        }

        if (_privateServerPort == 0)
        {
            InvokeConnectionFail("Invalid port number. Port must be between 1 and 65535.");
            return;
        }

        if (_playerInfoRelayPrefab == null)
        {
            InvokeConnectionFail("Hosting is unavailable because the player relay is missing.");
            return;
        }

        _maxPlayers = Mathf.Max(0, maxPlayers);
        int version = BeginConnectionAttempt(ConnectTarget.LocalHost, "localhost", _privateServerPort);
        StartCoroutine(StartHosting(version, _privateServerPort));
    }

    public void StartHostedGame()
    {
        if (!IsHosting || _gameStartRequested || !_networkManager.IsServerStarted ||
            SceneLoader.Instance.IsLoading || UnitySceneManager.GetActiveScene().name != MenuScene)
        {
            return;
        }

        if (!Application.CanStreamedLevelBeLoaded(GameScene))
        {
            InvokeConnectionFail("Could not load the game scene.");
            return;
        }

        _gameStartRequested = true;
        _networkManager.SceneManager.LoadGlobalScenes(new SceneLoadData(GameScene)
        {
            ReplaceScenes = ReplaceOption.All
        });
    }

    public void SetPrivateLobbyPort(ushort port)
    {
        _privateServerPort = port;
    }

    public ushort GetPrivateLobbyPort()
    {
        return _privateServerPort;
    }

    public void SetMaxPlayersAsHost(int maxPlayers)
    {
        if (!IsHosting)
        {
            return;
        }

        _maxPlayers = Mathf.Max(0, maxPlayers);
        if (PlayerInfoRelay.Instance != null)
        {
            PlayerInfoRelay.Instance.SetCapacity(_maxPlayers);
        }
    }

    public void UpdatePlayerCount()
    {
        PlayerInfoRelay relay = PlayerInfoRelay.Instance;
        OnPlayerCountChanged?.Invoke(PlayerRegistry.Players.Count, relay != null ? relay.Capacity : 0);
    }

    public string GetLocalUsername()
    {
        return _localUsername;
    }

    public void SetPlayerUsername(string username)
    {
        _localUsername = username;
        PlayerInfoRelay relay = PlayerInfoRelay.Instance;
        if (relay != null && relay.IsClientInitialized)
        {
            relay.SubmitUsername(username);
        }
    }

    public void JoinByInviteCode(string code)
    {
        if (!CanBeginSession())
        {
            return;
        }

        if (!TryDecodeInviteCode(code, out string address, out ushort port))
        {
            InvokeConnectionFail("Invalid invite code. Double-check and try again.");
            return;
        }

        BeginJoin(address, port, ConnectTarget.PrivateLobby);
    }

    public void JoinByAddress(string address, ushort port)
    {
        BeginJoin(address, port, ConnectTarget.PrivateLobby);
    }

    public void IntentionallyDisconnect()
    {
        EndSession();
    }

    public static string GenerateInviteCode(string ip, ushort port)
    {
        byte[] raw = Encoding.UTF8.GetBytes($"{ip}:{port}");
        return Convert.ToBase64String(raw).TrimEnd('=');
    }

    public static bool TryDecodeInviteCode(string code, out string ip, out ushort port)
    {
        ip = null;
        port = 0;
        code = code?.Trim();
        if (string.IsNullOrEmpty(code) || code.Length > 512)
        {
            return false;
        }

        string decoded;
        try
        {
            string padded = code.PadRight(code.Length + ((4 - (code.Length % 4)) % 4), '=');
            decoded = Encoding.UTF8.GetString(Convert.FromBase64String(padded));
        }
        catch (FormatException)
        {
            return false;
        }

        int colon = decoded.LastIndexOf(':');
        if (colon <= 0 || !ushort.TryParse(decoded.Substring(colon + 1), out ushort decodedPort) || decodedPort == 0)
        {
            return false;
        }

        string address = decoded.Substring(0, colon);
        if (!IsValidAddress(address))
        {
            return false;
        }

        ip = address;
        port = decodedPort;
        return true;
    }

    private bool CanBeginSession()
    {
        return isActiveAndEnabled && State == LobbyState.Disconnected && _networkManager != null &&
            SceneLoader.Instance != null && !SceneLoader.Instance.IsLoading &&
            Transport.GetConnectionState(false) == LocalConnectionState.Stopped &&
            Transport.GetConnectionState(true) == LocalConnectionState.Stopped;
    }

    private void BeginJoin(string address, ushort port, ConnectTarget target)
    {
        if (!CanBeginSession())
        {
            return;
        }

        address = address?.Trim();
        if (port == 0 || !IsValidAddress(address))
        {
            InvokeConnectionFail(target == ConnectTarget.MainServer
                ? "The main server address or port is not configured."
                : "Enter a valid server address and a port between 1 and 65535.");
            return;
        }

        _maxPlayers = 0;
        int version = BeginConnectionAttempt(target, address, port);
        StartCoroutine(ConnectToAddress(version, address, port));
    }

    private int BeginConnectionAttempt(ConnectTarget target, string address, ushort port)
    {
        int version = ++_sessionVersion;
        _connectTarget = target;
        _lastAttemptedAddress = address;
        _lastAttemptedPort = port;
        _connectionStartTime = Time.realtimeSinceStartup;
        _transportConnected = false;
        SetState(LobbyState.Connecting);
        return version;
    }

    private bool IsCurrentAttempt(int version)
    {
        return version == _sessionVersion && State == LobbyState.Connecting;
    }

    private IEnumerator StartHosting(int version, ushort port)
    {
        if (!IsCurrentAttempt(version))
        {
            yield break;
        }

        if (!_networkManager.ServerManager.StartConnection(port))
        {
            EndSession("Could not start the host server. Check that the port is available.");
            yield break;
        }

        float deadline = Time.realtimeSinceStartup + _connectionTimeoutSeconds;
        while (IsCurrentAttempt(version) && !_networkManager.IsServerStarted && Time.realtimeSinceStartup < deadline)
        {
            yield return null;
        }

        if (!IsCurrentAttempt(version))
        {
            yield break;
        }

        if (!_networkManager.IsServerStarted)
        {
            EndSession("The host server did not finish starting.");
            yield break;
        }

        yield return StartClientAndWait(version, "localhost", port);
    }

    private IEnumerator ConnectToAddress(int version, string address, ushort port)
    {
        if (!IsCurrentAttempt(version))
        {
            yield break;
        }

        if (!IPAddress.TryParse(address, out IPAddress resolvedAddress))
        {
            Task<IPAddress> resolution = Task.Run(() => ResolveAddress(address));
            float deadline = Time.realtimeSinceStartup + AddressLookupTimeout;
            while (IsCurrentAttempt(version) && !resolution.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            if (!IsCurrentAttempt(version))
            {
                yield break;
            }

            resolvedAddress = resolution.IsCompletedSuccessfully ? resolution.Result : null;
            if (resolvedAddress == null)
            {
                EndSession(_connectTarget == ConnectTarget.MainServer
                    ? "Could not resolve the main server address."
                    : $"Could not resolve the server address \"{address}\".");
                yield break;
            }
        }

        yield return StartClientAndWait(version, resolvedAddress.ToString(), port);
    }

    private static bool IsValidAddress(string address)
    {
        return !string.IsNullOrEmpty(address) &&
            (IPAddress.TryParse(address, out _) || Uri.CheckHostName(address) == UriHostNameType.Dns);
    }

    private static IPAddress ResolveAddress(string address)
    {
        try
        {
            IPAddress[] addresses = Dns.GetHostAddresses(address);
            IPAddress ipv4 = Array.Find(addresses, ip => ip.AddressFamily == AddressFamily.InterNetwork);
            return ipv4 ?? Array.Find(addresses, ip => ip.AddressFamily == AddressFamily.InterNetworkV6);
        }
        catch (SocketException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    private IEnumerator StartClientAndWait(int version, string address, ushort port)
    {
        if (!IsCurrentAttempt(version))
        {
            yield break;
        }

        _connectionStartTime = Time.realtimeSinceStartup;
        if (!_networkManager.ClientManager.StartConnection(address, port))
        {
            EndSession("Could not start the client connection.");
            yield break;
        }

        while (IsCurrentAttempt(version) && Time.realtimeSinceStartup - _connectionStartTime < _connectionTimeoutSeconds)
        {
            yield return null;
        }

        if (IsCurrentAttempt(version))
        {
            EndSession(GetConnectFailure());
        }
    }

    private void HandleClientState(ClientConnectionStateArgs args)
    {
        if (State == LobbyState.Connecting && args.ConnectionState == LocalConnectionState.Started)
        {
            _transportConnected = true;
            _connectedStartTime = Time.realtimeSinceStartup;
        }
        else if (args.ConnectionState == LocalConnectionState.Stopped)
        {
            if (State == LobbyState.Connecting)
            {
                EndSession(GetConnectFailure());
            }
            else if (State == LobbyState.Connected || State == LobbyState.Hosting)
            {
                EndSession("Lost connection to the server.");
            }
        }
    }

    private void HandleClientAuthenticated()
    {
        if (State != LobbyState.Connecting)
        {
            return;
        }

        if (_connectTarget != ConnectTarget.LocalHost)
        {
            SetState(LobbyState.Connected);
            UpdatePlayerCount();
            return;
        }

        if (!_networkManager.IsServerStarted)
        {
            EndSession("The host server stopped during startup.");
            return;
        }

        _hostRelay = Instantiate(_playerInfoRelayPrefab);
        if (!_hostRelay.TryGetComponent(out PlayerInfoRelay relay))
        {
            EndSession("Could not start the host player relay.");
            return;
        }
        relay.ConfigureHost(_maxPlayers, _networkManager.ClientManager.Connection);
        _networkManager.ServerManager.Spawn(_hostRelay);
        if (!_hostRelay.IsSpawned)
        {
            EndSession("Could not start the host player relay.");
            return;
        }

        IsInviteLookupPending = !IsLoopbackOnly();
        int version = _sessionVersion;
        SetState(LobbyState.Hosting);
        UpdatePlayerCount();
        if (version == _sessionVersion && IsInviteLookupPending)
        {
            StartCoroutine(FetchInviteCode(version, _lastAttemptedPort));
        }
    }

    private bool IsLoopbackOnly()
    {
        return IPAddress.TryParse(Transport.GetServerBindAddress(IPAddressType.IPv4), out IPAddress ipv4)
            && IPAddress.IsLoopback(ipv4)
            && IPAddress.TryParse(Transport.GetServerBindAddress(IPAddressType.IPv6), out IPAddress ipv6)
            && IPAddress.IsLoopback(ipv6);
    }

    private void HandleServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState != LocalConnectionState.Stopped || _connectTarget != ConnectTarget.LocalHost)
        {
            return;
        }

        if (State == LobbyState.Connecting)
        {
            EndSession("Could not start the host server. Check that the port is available.");
        }
        else if (State == LobbyState.Hosting)
        {
            EndSession("The host server stopped.");
        }
    }

    private IEnumerator FetchInviteCode(int version, ushort port)
    {
        UnityWebRequest request = UnityWebRequest.Get("https://api.ipify.org");
        _inviteRequest = request;
        request.timeout = InviteLookupTimeout;
        yield return request.SendWebRequest();
        if (_inviteRequest != request)
        {
            yield break;
        }

        _inviteRequest = null;
        using (request)
        {
            if (version != _sessionVersion || !IsHosting)
            {
                yield break;
            }

            if (request.result == UnityWebRequest.Result.Success &&
                IPAddress.TryParse(request.downloadHandler.text.Trim(), out IPAddress address))
            {
                InviteCode = GenerateInviteCode(address.ToString(), port);
            }
        }

        IsInviteLookupPending = false;
        OnInviteCodeReady?.Invoke(InviteCode);
    }

    private string GetConnectFailure()
    {
        if (_connectTarget == ConnectTarget.LocalHost)
        {
            return "Could not connect to the local host.";
        }

        bool isMain = _connectTarget == ConnectTarget.MainServer;
        string target = isMain ? "the main server" : $"{_lastAttemptedAddress}:{_lastAttemptedPort}";
        float now = Time.realtimeSinceStartup;
        if (_transportConnected && now - _connectedStartTime < _kickWindowSeconds)
        {
            return $"The connection to {target} was rejected. The server may be full.";
        }

        if (now - _connectionStartTime >= _connectionTimeoutSeconds - 0.5f)
        {
            return $"The connection to {target} timed out.";
        }

        return $"Could not connect to {target}.";
    }

    private void EndSession(string reason = null)
    {
        if (!isActiveAndEnabled || State == LobbyState.Disconnecting)
        {
            return;
        }

        CancelAsyncWork();
        SetState(LobbyState.Disconnecting);
        StartCoroutine(FinishSession(reason));
    }

    private void CancelAsyncWork()
    {
        ++_sessionVersion;
        if (_inviteRequest != null)
        {
            _inviteRequest.Abort();
            _inviteRequest.Dispose();
            _inviteRequest = null;
        }
        InviteCode = null;
        IsInviteLookupPending = false;
    }

    private IEnumerator FinishSession(string reason)
    {
        // Leave FishNet's connection callback before stopping the other local socket.
        yield return null;
        StopSessionTransport();

        SceneLoader loader = SceneLoader.Instance;
        while (Transport.GetConnectionState(false) != LocalConnectionState.Stopped ||
            Transport.GetConnectionState(true) != LocalConnectionState.Stopped ||
            (loader != null && loader.IsLoading))
        {
            yield return null;
        }

        if (UnitySceneManager.GetActiveScene().name != MenuScene)
        {
            if (loader != null && loader.TryBeginOfflineLoad(MenuScene))
            {
                while (loader.IsLoading)
                {
                    yield return null;
                }
            }
            else
            {
                reason ??= "Could not return to the main menu.";
            }
        }

        if (UnitySceneManager.GetActiveScene().name == MenuScene)
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        _gameStartRequested = false;
        int version = _sessionVersion;
        SetState(LobbyState.Disconnected);
        if (reason != null && version == _sessionVersion)
        {
            InvokeConnectionFail(reason);
        }
    }

    private void StopSessionTransport()
    {
        LocalConnectionState serverState = Transport.GetConnectionState(true);
        if (_hostRelay != null)
        {
            if (_hostRelay.IsSpawned && serverState == LocalConnectionState.Started)
            {
                _networkManager.ServerManager.Despawn(_hostRelay);
            }
            else if (!_hostRelay.IsSpawned)
            {
                Destroy(_hostRelay.gameObject);
            }

            _hostRelay = null;
        }

        if (serverState == LocalConnectionState.Started || serverState == LocalConnectionState.Starting)
        {
            _networkManager.ServerManager.StopConnection(sendDisconnectMessage: true);
        }

        LocalConnectionState clientState = Transport.GetConnectionState(false);
        if (clientState == LocalConnectionState.Started || clientState == LocalConnectionState.Starting)
        {
            _networkManager.ClientManager.StopConnection();
        }
    }

    private void SetState(LobbyState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        OnStateChanged?.Invoke(state);
    }

    private void InvokeConnectionFail(string reason)
    {
        OnConnectionFailed?.Invoke(reason);
    }
}
