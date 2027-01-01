using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using FishNet.Managing;
using FishNet.Transporting;
using FishNet.Transporting.Tugboat;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class LobbySceneTests
{
    private const string StartScenePath = "Assets/Scenes/StartScene.unity";
    private const string MainScenePath = "Assets/Scenes/MainScene.unity";
    private readonly List<LobbyManager.LobbyState> _states = new();
    private readonly List<string> _failures = new();
    private readonly List<Camera> _disabledCameras = new();
    private LobbyManager _lobby;
    private NetworkManager _network;
    private string _saveRoot;
    private string _previousSettingsDirectory;
    private bool _runInBackground;
    private int _targetFrameRate;
    private float _volume;
    private float _timeScale;
    private CursorLockMode _cursorLock;
    private bool _cursorVisible;
    private Random.State _randomState;

    [UnitySetUp]
    public IEnumerator LoadMenu()
    {
        _runInBackground = Application.runInBackground;
        _targetFrameRate = Application.targetFrameRate;
        _volume = AudioListener.volume;
        _timeScale = Time.timeScale;
        _cursorLock = Cursor.lockState;
        _cursorVisible = Cursor.visible;
        _randomState = Random.state;
        _states.Clear();
        _failures.Clear();

        _saveRoot = Path.Combine(Application.temporaryCachePath, "RedshiftPlayMode", System.Guid.NewGuid().ToString("N"));
        _previousSettingsDirectory = SaveSystem.SettingsDirectoryOverride;
        SaveSystem.SettingsDirectoryOverride = _saveRoot;
        Assert.That(Application.CanStreamedLevelBeLoaded(StartScenePath), Is.True);
        Assert.That(Application.CanStreamedLevelBeLoaded(MainScenePath), Is.True);
        AsyncOperation load = SceneManager.LoadSceneAsync(StartScenePath, LoadSceneMode.Single);
        yield return PlayModeWait.Until(() => load.isDone, "StartScene should load.");

        _lobby = LobbyManager.Instance;
        _network = Object.FindAnyObjectByType<NetworkManager>();
        Assert.That(_lobby != null && SceneLoader.Instance != null && _network != null, Is.True);
        Assert.That(_lobby.State, Is.EqualTo(LobbyManager.LobbyState.Disconnected));
        _lobby.OnStateChanged += _states.Add;
        _lobby.OnConnectionFailed += _failures.Add;
    }

    [UnityTearDown]
    public IEnumerator ClearSession()
    {
        foreach (Camera camera in _disabledCameras)
        {
            if (camera != null)
            {
                camera.enabled = true;
            }

        }
        _disabledCameras.Clear();

        if (_lobby != null)
        {
            _lobby.OnStateChanged -= _states.Add;
            _lobby.OnConnectionFailed -= _failures.Add;
            if (_lobby.State != LobbyManager.LobbyState.Disconnected)
            {
                _lobby.IntentionallyDisconnect();
                yield return PlayModeWait.Until(() => _lobby == null || _lobby.State == LobbyManager.LobbyState.Disconnected,
                    "The session should disconnect during teardown.");
            }
        }

        yield return null;
        Scene activeScene = SceneManager.GetActiveScene();
        if (activeScene.path is StartScenePath or MainScenePath)
        {
            Scene empty = SceneManager.CreateScene("Redshift Play Mode Cleanup");
            SceneManager.SetActiveScene(empty);
            AsyncOperation unload = SceneManager.UnloadSceneAsync(activeScene);
            yield return PlayModeWait.Until(() => unload.isDone, "The test scene should unload during teardown.");
        }

        if (_lobby != null)
        {
            Object.Destroy(_lobby.transform.root.gameObject);
        }
        if (GameManager.Instance != null)
        {
            Object.Destroy(GameManager.Instance.gameObject);
        }
        yield return null;

        SaveSystem.SettingsDirectoryOverride = _previousSettingsDirectory;
        if (Directory.Exists(_saveRoot))
        {
            Directory.Delete(_saveRoot, recursive: true);
        }

        Application.runInBackground = _runInBackground;
        Application.targetFrameRate = _targetFrameRate;
        AudioListener.volume = _volume;
        Time.timeScale = _timeScale;
        Cursor.lockState = _cursorLock;
        Cursor.visible = _cursorVisible;
        Random.state = _randomState;
    }

    [UnityTest]
    public IEnumerator StartingOfflineSpawnsOneLocalShipAndOrigin()
    {
        // Act
        _lobby.LoadSingleplayer();
        yield return WaitForShip(-1);

        // Assert
        Assert.That(_lobby.State, Is.EqualTo(LobbyManager.LobbyState.Offline));
        Assert.That(_network.IsOffline, Is.True);
        AssertSingleShipAndOrigin(-1);
    }

    [UnityTest]
    public IEnumerator LeavingOfflineSessionReturnsToCleanMenu()
    {
        // Arrange
        yield return StartOfflineGame();

        // Act
        _lobby.IntentionallyDisconnect();
        yield return WaitForMenu();

        // Assert
        AssertCleanMenu();
        Assert.That(_states, Is.EqualTo(new[]
        {
            LobbyManager.LobbyState.Offline,
            LobbyManager.LobbyState.Disconnecting,
            LobbyManager.LobbyState.Disconnected
        }));
    }

    [UnityTest]
    public IEnumerator RestartingOfflineSpawnsOneFreshShipAndOrigin()
    {
        // Arrange
        yield return StartOfflineGame();
        Ship previousShip = Object.FindAnyObjectByType<Ship>();
        _lobby.IntentionallyDisconnect();
        yield return WaitForMenu();

        // Act
        _lobby.LoadSingleplayer();
        yield return WaitForShip(-1);

        // Assert
        AssertSingleShipAndOrigin(-1);
        Assert.That(Object.FindAnyObjectByType<Ship>(), Is.Not.SameAs(previousShip));
    }

    [UnityTest]
    public IEnumerator MovingAwayFromOriginEntersScaledPhysicsWithoutMainCamera()
    {
        // Arrange
        yield return StartOfflineGame();
        DisableMainCameras();
        ScaledTransform body = CreateFrameProbe(500.0);
        yield return WaitForPhysicsFrame(body, expectLocal: true);

        // Act
        MoveFrameProbe(body, 6500.0);
        yield return WaitForPhysicsFrame(body, expectLocal: false);

        // Assert
        Assert.That(body.inScaledSpace, Is.True);
    }

    [UnityTest]
    public IEnumerator MovingTowardOriginEntersLocalPhysicsWithoutMainCamera()
    {
        // Arrange
        yield return StartOfflineGame();
        DisableMainCameras();
        ScaledTransform body = CreateFrameProbe(6500.0);
        yield return WaitForPhysicsFrame(body, expectLocal: false);

        // Act
        MoveFrameProbe(body, 500.0);
        yield return WaitForPhysicsFrame(body, expectLocal: true);

        // Assert
        Assert.That(body.inScaledSpace, Is.False);
    }

    [UnityTest]
    public IEnumerator StartingLoopbackHostAuthenticatesLocalPlayer()
    {
        // Arrange
        ConfigureLoopbackHost();

        // Act
        _lobby.HostPrivateLobby(maxPlayers: 2);
        yield return WaitForHost();

        // Assert
        Assert.That(_network.IsHostStarted, Is.True);
        Assert.That(PlayerRegistry.Players[LocalClientId].Username, Is.EqualTo("Test Pilot"));
    }

    [UnityTest]
    public IEnumerator StartingLoopbackHostSetsRosterCapacity()
    {
        // Arrange
        ConfigureLoopbackHost();

        // Act
        _lobby.HostPrivateLobby(maxPlayers: 2);
        yield return WaitForHost();

        // Assert
        Assert.That(PlayerInfoRelay.Instance.Capacity, Is.EqualTo(2));
    }

    [UnityTest]
    public IEnumerator StartingPrivateLoopbackHostHasNoPendingInviteLookup()
    {
        // Arrange
        ConfigureLoopbackHost();

        // Act
        _lobby.HostPrivateLobby(maxPlayers: 2);
        yield return WaitForHost();

        // Assert
        Assert.That(_lobby.IsInviteLookupPending, Is.False);
    }

    [UnityTest]
    public IEnumerator StartingHostedGameSpawnsOneOwnedShipAndOrigin()
    {
        // Arrange
        yield return StartLoopbackHost();
        int clientId = LocalClientId;

        // Act
        _lobby.StartHostedGame();
        yield return WaitForShip(clientId);

        // Assert
        AssertSingleShipAndOrigin(clientId);
        Ship ship = Object.FindAnyObjectByType<Ship>();
        Assert.That(ship.IsOwner && ship.IsServerInitialized, Is.True);
    }

    [UnityTest]
    public IEnumerator LeavingHostedGameReturnsToCleanMenu()
    {
        // Arrange
        yield return StartLoopbackHost();
        _lobby.StartHostedGame();
        yield return WaitForShip(LocalClientId);

        // Act
        _lobby.IntentionallyDisconnect();
        yield return WaitForMenu();

        // Assert
        AssertCleanMenu();
        Assert.That(PlayerInfoRelay.Instance == null, Is.True);
        Assert.That(PlayerRegistry.Players, Is.Empty);
        Assert.That(_states, Is.EqualTo(new[]
        {
            LobbyManager.LobbyState.Connecting,
            LobbyManager.LobbyState.Hosting,
            LobbyManager.LobbyState.Disconnecting,
            LobbyManager.LobbyState.Disconnected
        }));
    }

    private int LocalClientId => _network.ClientManager.Connection.ClientId;

    private IEnumerator StartOfflineGame()
    {
        _lobby.LoadSingleplayer();
        yield return WaitForShip(-1);
    }

    private void ConfigureLoopbackHost()
    {
        Transport transport = _network.TransportManager.Transport;
        Assert.That(transport, Is.TypeOf<Tugboat>());
        transport.SetServerBindAddress(IPAddress.Loopback.ToString(), IPAddressType.IPv4);
        transport.SetServerBindAddress(IPAddress.IPv6Loopback.ToString(), IPAddressType.IPv6);
        _lobby.SetPrivateLobbyPort(AllocateLoopbackPort());
        _lobby.SetPlayerUsername("Test Pilot");
    }

    private IEnumerator StartLoopbackHost()
    {
        ConfigureLoopbackHost();
        _lobby.HostPrivateLobby(maxPlayers: 2);
        yield return WaitForHost();
    }

    private IEnumerator WaitForHost()
    {
        yield return PlayModeWait.Until(() => _lobby.IsHosting || _failures.Count > 0,
            "The listen host should authenticate over loopback.");
        Assert.That(_failures, Is.Empty);
    }

    private void DisableMainCameras()
    {
        foreach (Camera camera in Object.FindObjectsByType<Camera>())
        {
            if (camera.enabled && camera.CompareTag("MainCamera"))
            {
                _disabledCameras.Add(camera);
                camera.enabled = false;
            }
        }

        Assert.That(Camera.main == null, Is.True);
    }

    private static ScaledTransform CreateFrameProbe(double distance)
    {
        var fixture = new GameObject("Frame transition test");
        var body = fixture.AddComponent<ScaledTransform>();
        MoveFrameProbe(body, distance);
        return body;
    }

    private static void MoveFrameProbe(ScaledTransform body, double distance)
    {
        body.realPosition = FloatingWorldOrigin.Instance.scaledTransform.realPosition + new Vector3d(0.0, distance, 0.0);
    }

    private static IEnumerator WaitForPhysicsFrame(ScaledTransform body, bool expectLocal) =>
        PlayModeWait.Until(() => body.UsesLocalPhysicsFrame == expectLocal && body.inScaledSpace != expectLocal,
            $"Expected physics frame selection with usesLocalPhysicsFrame={expectLocal}.", seconds: 5.0);

    private IEnumerator WaitForShip(int clientId)
    {
        yield return PlayModeWait.Until(() =>
        {
            var spawner = Object.FindAnyObjectByType<ShipSpawner>();
            return _failures.Count > 0 || (SceneManager.GetActiveScene().path == MainScenePath
                && !SceneLoader.Instance.IsLoading && spawner != null && spawner.GetPlayerShip(clientId) != null
                && FloatingWorldOrigin.Instance != null);
        }, "MainScene should finish loading and spawn the local player.");

        Assert.That(_failures, Is.Empty);
        yield return null;
    }

    private static void AssertSingleShipAndOrigin(int clientId)
    {
        Ship[] ships = Object.FindObjectsByType<Ship>();
        FloatingWorldOrigin[] origins = Object.FindObjectsByType<FloatingWorldOrigin>();
        Assert.That(ships, Has.Length.EqualTo(1));
        Assert.That(origins, Has.Length.EqualTo(1));
        var spawner = Object.FindAnyObjectByType<ShipSpawner>();
        Assert.That(spawner.GetPlayerShip(clientId), Is.SameAs(ships[0]));
        Assert.That(FloatingWorldOrigin.Instance, Is.SameAs(origins[0]));
        Assert.That(origins[0].gameObject, Is.SameAs(ships[0].gameObject));
    }

    private IEnumerator WaitForMenu()
    {
        yield return PlayModeWait.Until(
            () => _lobby.State == LobbyManager.LobbyState.Disconnected
                && SceneManager.GetActiveScene().path == StartScenePath
                && !SceneLoader.Instance.IsLoading,
            "Disconnect should finish and return to StartScene.");
        Assert.That(_failures, Is.Empty);
    }

    private void AssertCleanMenu()
    {
        Assert.That(_network.IsOffline, Is.True);
        Assert.That(Object.FindObjectsByType<Ship>(), Is.Empty);
        Assert.That(FloatingWorldOrigin.Instance == null, Is.True);
        Assert.That(SceneManager.GetSceneByPath(MainScenePath).isLoaded, Is.False);
    }

    private static ushort AllocateLoopbackPort()
    {
        using var ipv4 = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var endpoint = (IPEndPoint)ipv4.Client.LocalEndPoint;
        if (Socket.OSSupportsIPv6)
        {
            using var ipv6 = new UdpClient(new IPEndPoint(IPAddress.IPv6Loopback, endpoint.Port));
        }

        return (ushort)endpoint.Port;
    }
}
