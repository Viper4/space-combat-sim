using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Ship))]
public class TorpedoSystem : NetworkBehaviour
{
    private Ship _ship;
    private TargetingSystem _targetingSystem;
    [SerializeField]
    private AudioManipulation _launchAudio;

    [SerializeField]
    private TorpedoPoint[] _torpedoPoints;
    [SerializeField]
    private Image[] _torpedoIcons;
    [SerializeField]
    private Color _baseUIColor;
    [SerializeField]
    private Animation _bayDoorAnimation;
    [SerializeField]
    private float _launchCooldown = 0.25f;
    private bool _torpedoBayDoorOpen;
    private double _nextLaunchTime;
    private readonly SyncVar<bool> _bayDoorOpen = new();
    private readonly SyncList<bool> _loadedSlots = new();
    private Torpedo[] _launchedTorpedoes;
    private InputAction _launchAction;
    private RadarTarget _requestedTarget;
    private bool _targetChangePending;

    private bool IsOwnerOrOffline => IsOwner || IsOffline;

    private void Awake()
    {
        _ship = GetComponent<Ship>();
        _targetingSystem = GetComponent<TargetingSystem>();
        _launchedTorpedoes = new Torpedo[_torpedoPoints.Length];
    }

    private void Start()
    {
        if (IsOffline)
        {
            AddInputHandlers();
        }
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        _nextLaunchTime = 0;
        _loadedSlots.Clear();
        foreach (TorpedoPoint point in _torpedoPoints)
        {
            _loadedSlots.Add(point.hasTorpedo);
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        _bayDoorOpen.OnChange += OnBayDoorChanged;
        _loadedSlots.OnChange += OnLoadedSlotsChanged;
        SetBayDoor(_bayDoorOpen.Value);
        RefreshLoadedSlots();
        if (IsOwner)
        {
            AddInputHandlers();
        }
    }

    public override void OnStopClient()
    {
        _bayDoorOpen.OnChange -= OnBayDoorChanged;
        _loadedSlots.OnChange -= OnLoadedSlotsChanged;
        RemoveInputHandlers();
        base.OnStopClient();
    }

    private void AddInputHandlers()
    {
        if (_launchAction != null || GameManager.Instance == null)
        {
            return;
        }

        _targetingSystem.OnTargetChange += SetTarget;
        _launchAction = GameManager.Instance.inputActions.Player.Secondary;
        _launchAction.performed += TryLaunchTorpedo;
    }

    private void RemoveInputHandlers()
    {
        if (_launchAction == null)
        {
            return;
        }

        _targetingSystem.OnTargetChange -= SetTarget;
        _launchAction.performed -= TryLaunchTorpedo;
        _launchAction = null;
    }

    private void OnDestroy() => RemoveInputHandlers();

    private bool IsOwnerRequest(NetworkConnection sender) => sender != null && sender.IsActive && sender.ClientId == OwnerId;

    private void OnBayDoorChanged(bool previous, bool open, bool asServer)
    {
        if (!asServer && !IsServerInitialized)
        {
            SetBayDoor(open);
        }
    }

    private void SetBayDoor(bool open)
    {
        if (_torpedoBayDoorOpen == open)
        {
            return;
        }

        _torpedoBayDoorOpen = open;
        _bayDoorAnimation.Play(open ? "OpenTorpedoBay" : "CloseTorpedoBay");
    }

    [ServerRpc]
    private void SetBayDoorServerRpc(bool open, NetworkConnection sender = null)
    {
        if (IsOwnerRequest(sender))
        {
            SetAuthoritativeBayDoor(open);
        }
    }

    private void SetAuthoritativeBayDoor(bool open)
    {
        if (open && !_ship.isStarted)
        {
            return;
        }

        SetBayDoor(open);
        if (IsServerInitialized)
        {
            _bayDoorOpen.Value = open;
        }
    }

    public void TorpedoBaySwitch(int state)
    {
        if (!IsOwnerOrOffline || (state != 0 && state != 1) || !_ship.isStarted)
        {
            return;
        }

        bool open = state == 1;
        if (IsOffline || IsServerInitialized)
        {
            SetAuthoritativeBayDoor(open);
        }
        else
        {
            SetBayDoorServerRpc(open);
        }
    }

    private void OnLoadedSlotsChanged(SyncListOperation operation, int index, bool previous, bool loaded, bool asServer)
    {
        if (!asServer && !IsServerInitialized && operation == SyncListOperation.Complete)
        {
            RefreshLoadedSlots();
        }
    }

    private void RefreshLoadedSlots()
    {
        for (int i = 0; i < _loadedSlots.Count && i < _torpedoPoints.Length; i++)
        {
            _torpedoPoints[i].SetLoaded(_loadedSlots[i]);
            UpdateTorpedoUI(i, _loadedSlots[i]);
        }
    }

    [ObserversRpc(ExcludeServer = true)]
    private void PlayLaunchObserversRpc() => _launchAudio.ResetPlay(true);

    [ServerRpc]
    private void LaunchTorpedoServerRpc(int targetObjectId, NetworkConnection sender = null)
    {
        if (IsOwnerRequest(sender) && TryResolveTarget(targetObjectId, out RadarTarget target))
        {
            LaunchTorpedo(target);
        }
    }

    private void LaunchTorpedo(RadarTarget target)
    {
        double now = Time.timeAsDouble;
        if (!_ship.isStarted || !_torpedoBayDoorOpen || now < _nextLaunchTime)
        {
            return;
        }

        for (int i = 0; i < _torpedoPoints.Length; i++)
        {
            TorpedoPoint point = _torpedoPoints[i];
            if (!point.hasTorpedo)
            {
                continue;
            }

            Torpedo torpedo = point.LaunchTorpedo(_ship.scaledRigidbody.velocity, _ship.scaledRigidbody.angularVelocity, target, i, _ship.radarTarget.team);
            if (torpedo == null)
            {
                return;
            }

            _launchedTorpedoes[i] = torpedo;
            _nextLaunchTime = now + Mathf.Max(_launchCooldown, Time.fixedDeltaTime);
            _launchAudio.ResetPlay(true);
            if (IsServerInitialized)
            {
                _loadedSlots[i] = false;
                PlayLaunchObserversRpc();
            }
            UpdateTorpedoUI(i, false);
            return;
        }
    }

    private void TryLaunchTorpedo(InputAction.CallbackContext context)
    {
        if (!IsOwnerOrOffline || !_ship.isStarted || !_torpedoBayDoorOpen)
        {
            return;
        }

        RadarTarget target = _targetingSystem.LockedTarget;
        if (IsOffline)
        {
            LaunchTorpedo(target);
        }
        else if (target == null || target.NetworkObject != null)
        {
            LaunchTorpedoServerRpc(target == null ? -1 : target.NetworkObject.ObjectId);
        }
    }

    private void UpdateTorpedoUI(int index, bool active)
    {
        if (IsOwnerOrOffline && index < _torpedoIcons.Length)
        {
            _torpedoIcons[index].color = active ? _baseUIColor : Color.black;
        }
    }

    private bool TryResolveTarget(int objectId, out RadarTarget target)
    {
        target = null;
        if (objectId == -1)
        {
            return true;
        }

        Radar radar = _ship.radarTarget.attachedRadar;
        if (!_ship.isStarted || radar == null || !radar.TryResolveWeaponTarget(objectId, out target))
        {
            return false;
        }

        foreach (Torpedo torpedo in _launchedTorpedoes)
        {
            if (torpedo != null && torpedo.gameObject == target.gameObject)
            {
                return false;
            }
        }

        return true;
    }

    [ServerRpc]
    private void SetTargetServerRpc(int targetObjectId, NetworkConnection sender = null)
    {
        if (!IsOwnerRequest(sender) || !TryResolveTarget(targetObjectId, out RadarTarget target))
        {
            return;
        }

        _requestedTarget = target;
        _targetChangePending = true;
    }

    private void FixedUpdate()
    {
        if (!_targetChangePending || !IsServerInitialized)
        {
            return;
        }

        _targetChangePending = false;
        SetLaunchedTorpedoTargets(_requestedTarget);
    }

    private void SetLaunchedTorpedoTargets(RadarTarget target)
    {
        foreach (Torpedo torpedo in _launchedTorpedoes)
        {
            if (torpedo != null)
            {
                torpedo.SetTarget(target);
            }
        }
    }

    private void SetTarget()
    {
        if (!IsOwnerOrOffline)
        {
            return;
        }

        RadarTarget target = _targetingSystem.LockedTarget;
        if (IsOffline)
        {
            SetLaunchedTorpedoTargets(target);
        }
        else if (target == null || target.NetworkObject != null)
        {
            SetTargetServerRpc(target == null ? -1 : target.NetworkObject.ObjectId);
        }
    }
}
