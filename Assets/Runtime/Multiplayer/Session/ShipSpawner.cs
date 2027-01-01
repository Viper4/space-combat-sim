using System.Collections.Generic;
using FishNet;
using FishNet.Connection;
using FishNet.Managing;
using FishNet.Managing.Scened;
using FishNet.Object;
using FishNet.Transporting;
using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;

public class ShipSpawner : MonoBehaviour
{
    private const int SpawnAttempts = 100;
    private const float SpawnRetryDelay = 0.5f;

    [Header("Spawn")]
    [FormerlySerializedAs("shipPrefab")]
    [SerializeField]
    private NetworkObject _shipPrefab;
    [FormerlySerializedAs("spawnCenters")]
    [SerializeField]
    private Vector3d[] _spawnCenters;
    [FormerlySerializedAs("spawnRadii")]
    [SerializeField]
    private double[] _spawnRadii;
    [FormerlySerializedAs("bufferRadius")]
    [SerializeField]
    private double _bufferRadius = 100.0;
    [FormerlySerializedAs("collisionLayers")]
    [SerializeField]
    private LayerMask _collisionLayers;

    private readonly Dictionary<int, (NetworkConnection Connection, NetworkObject Object, Ship Ship)> _playerShips = new();
    private readonly Dictionary<int, NetworkConnection> _pending = new();
    private readonly List<NetworkConnection> _spawnBatch = new();
    private NetworkManager _manager;
    private bool _offlineSpawnPending;
    private int _nextSpawnIndex;
    private float _nextSpawnTime;

    private void OnEnable()
    {
        _manager = InstanceFinder.NetworkManager;
        _offlineSpawnPending = InstanceFinder.IsOffline &&
            (LobbyManager.Instance == null || LobbyManager.Instance.State is
                LobbyManager.LobbyState.Offline or LobbyManager.LobbyState.Disconnected) &&
            GetPlayerShip(-1) == null;

        if (_manager == null || !_manager.IsServerStarted)
        {
            return;
        }

        _manager.SceneManager.OnClientPresenceChangeEnd += HandlePresenceChange;
        _manager.SceneManager.OnClientLoadedStartScenes += HandleLoadedStartScenes;
        _manager.ServerManager.OnRemoteConnectionState += HandleConnectionState;
        _manager.ServerManager.OnServerConnectionState += HandleServerState;

        foreach (NetworkConnection connection in _manager.ServerManager.Clients.Values)
        {
            QueueSpawn(connection);
        }
    }

    private void OnDisable()
    {
        if (_manager != null)
        {
            _manager.SceneManager.OnClientPresenceChangeEnd -= HandlePresenceChange;
            _manager.SceneManager.OnClientLoadedStartScenes -= HandleLoadedStartScenes;
            _manager.ServerManager.OnRemoteConnectionState -= HandleConnectionState;
            _manager.ServerManager.OnServerConnectionState -= HandleServerState;
        }

        foreach (var entry in _playerShips.Values)
        {
            if (entry.Connection != null)
            {
                Despawn(entry.Object);
            }
        }

        _playerShips.TryGetValue(-1, out var offlineShip);
        _playerShips.Clear();
        if (offlineShip.Object != null)
        {
            _playerShips.Add(-1, offlineShip);
        }

        _pending.Clear();
    }

    private void Start()
    {
        if (_shipPrefab == null || !_shipPrefab.TryGetComponent<Ship>(out _) ||
            !_shipPrefab.TryGetComponent<ScaledTransform>(out _) ||
            !double.IsFinite(_bufferRadius) || _bufferRadius < 0.0 ||
            _spawnCenters is not { Length: > 0 } || _spawnRadii?.Length != _spawnCenters.Length)
        {
            Debug.LogError("ShipSpawner requires a ship prefab, spawn regions and a valid clearance radius.", this);
            enabled = false;
            return;
        }

        for (int i = 0; i < _spawnCenters.Length; i++)
        {
            if (double.IsFinite(_spawnCenters[i].sqrMagnitude) &&
                double.IsFinite(_spawnRadii[i]) && _spawnRadii[i] >= 0.0)
            {
                continue;
            }

            Debug.LogError($"ShipSpawner region {i} has an invalid position or radius.", this);
            enabled = false;
            return;
        }
    }

    private void Update()
    {
        if ((!_offlineSpawnPending && _pending.Count == 0) || Time.unscaledTime < _nextSpawnTime ||
            ScaledSpacePhysics.Instance == null)
        {
            return;
        }

        if (_offlineSpawnPending)
        {
            if (!InstanceFinder.IsOffline)
            {
                _offlineSpawnPending = false;
            }
            else if (TrySpawn(null))
            {
                _offlineSpawnPending = false;
            }
        }

        _spawnBatch.AddRange(_pending.Values);
        foreach (NetworkConnection connection in _spawnBatch)
        {
            if (!IsReady(connection) || TrySpawn(connection))
            {
                _pending.Remove(connection.ClientId);
            }
        }
        _spawnBatch.Clear();

        _nextSpawnTime = Time.unscaledTime + SpawnRetryDelay;
    }

    private bool IsReady(NetworkConnection connection)
    {
        return _manager != null && _manager.IsServerStarted &&
            connection != null && connection.LoadedStartScenes(asServer: true) &&
            connection.Scenes.Contains(gameObject.scene) &&
            PlayerInfoRelay.Instance != null && PlayerInfoRelay.Instance.IsAdmitted(connection);
    }

    private void QueueSpawn(NetworkConnection connection)
    {
        if (IsReady(connection) && GetPlayerShip(connection) == null)
        {
            _pending[connection.ClientId] = connection;
        }
    }

    private void HandlePresenceChange(ClientPresenceChangeEventArgs args)
    {
        if (args.Scene != gameObject.scene)
        {
            return;
        }

        if (args.Added)
        {
            QueueSpawn(args.Connection);
        }
        else
        {
            RemovePlayerShip(args.Connection);
        }
    }

    private void HandleLoadedStartScenes(NetworkConnection connection, bool asServer)
    {
        if (asServer)
        {
            QueueSpawn(connection);
        }
    }

    private void HandleConnectionState(NetworkConnection connection, RemoteConnectionStateArgs args)
    {
        if (args.ConnectionState == RemoteConnectionState.Stopped)
        {
            RemovePlayerShip(connection);
        }
    }

    private void HandleServerState(ServerConnectionStateArgs args)
    {
        if (args.ConnectionState != LocalConnectionState.Stopped)
        {
            return;
        }

        _pending.Clear();
        _playerShips.Clear();
    }

    private bool TrySpawn(NetworkConnection connection)
    {
        int clientId = connection?.ClientId ?? -1;
        if (_playerShips.TryGetValue(clientId, out var existing) && existing.Object != null)
        {
            return true;
        }

        if (!TryGetSpawnPoint(out Vector3d position, out Quaternion rotation))
        {
            return false;
        }

        NetworkObject shipObject = Instantiate(_shipPrefab);
        shipObject.name = connection == null ? "Player" : PlayerRegistry.Players[clientId].Username;
        shipObject.GetComponent<ScaledTransform>().realPosition = position;
        shipObject.transform.rotation = rotation;
        if (connection != null)
        {
            _manager.ServerManager.Spawn(shipObject, connection, gameObject.scene);
            if (!shipObject.IsSpawned)
            {
                Destroy(shipObject.gameObject);
                return false;
            }
        }

        _playerShips[clientId] = (connection, shipObject, shipObject.GetComponent<Ship>());
        return true;
    }

    private void RemovePlayerShip(NetworkConnection connection)
    {
        int clientId = connection.ClientId;
        if (_pending.TryGetValue(clientId, out NetworkConnection queued) && ReferenceEquals(queued, connection))
        {
            _pending.Remove(clientId);
        }

        if (_playerShips.TryGetValue(clientId, out var entry) && ReferenceEquals(entry.Connection, connection))
        {
            _playerShips.Remove(clientId);
            Despawn(entry.Object);
        }
    }

    private void Despawn(NetworkObject shipObject)
    {
        if (shipObject != null && shipObject.IsSpawned && _manager != null && _manager.IsServerStarted)
        {
            _manager.ServerManager.Despawn(shipObject);
        }
    }

    private bool TryGetSpawnPoint(out Vector3d position, out Quaternion rotation)
    {
        for (int i = 0; i < SpawnAttempts; i++)
        {
            int index = _nextSpawnIndex;
            _nextSpawnIndex = (_nextSpawnIndex + 1) % _spawnCenters.Length;
            Vector3d candidate = _spawnCenters[index] + (Random.insideUnitSphere.ToVector3d() * _spawnRadii[index]);

            if (!double.IsFinite(candidate.sqrMagnitude) ||
                ScaledSpacePhysics.Instance.CheckSphere(candidate, _bufferRadius, _collisionLayers, true) ||
                OverlapsPlayerShip(candidate))
            {
                continue;
            }

            position = candidate;
            rotation = Random.rotation;
            return true;
        }

        position = default;
        rotation = default;
        return false;
    }

    private bool OverlapsPlayerShip(Vector3d position)
    {
        // A ship instantiated in this batch may not have registered in the scaled grid yet.
        double minDistanceSquared = _bufferRadius * _bufferRadius;
        foreach (var entry in _playerShips.Values)
        {
            if (entry.Ship != null &&
                (entry.Ship.scaledRigidbody.scaledTransform.realPosition - position).sqrMagnitude <= minDistanceSquared)
            {
                return true;
            }
        }

        return false;
    }

    public Ship GetPlayerShip(NetworkConnection connection)
    {
        return connection != null && _playerShips.TryGetValue(connection.ClientId, out var entry) &&
            ReferenceEquals(entry.Connection, connection) ? entry.Ship : null;
    }

    public Ship GetPlayerShip(int clientId)
    {
        return _playerShips.TryGetValue(clientId, out var entry) ? entry.Ship : null;
    }

    public void RespawnPlayer(NetworkConnection connection)
    {
        if (!IsReady(connection))
        {
            return;
        }

        RemovePlayerShip(connection);
        QueueSpawn(connection);
    }
}
