using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.UI;
using SpaceStuff;
using UnityEngine.InputSystem;
using FishNet.Object;
using FishNet;

[RequireComponent(typeof(Ship))]
public class TorpedoSystem : NetworkBehaviour
{
    private Ship _ship;
    private TargetingSystem _targetingSystem;
[FormerlySerializedAs("launchAudio")]
    [SerializeField]
    private AudioManipulation _launchAudio;


[FormerlySerializedAs("torpedoPoints")]
    [SerializeField]
    private TorpedoPoint[] _torpedoPoints;
[FormerlySerializedAs("torpedoIcons")]
    [SerializeField]
    private Image[] _torpedoIcons;
[FormerlySerializedAs("baseUIColor")]
    [SerializeField]
    private Color _baseUIColor;
[FormerlySerializedAs("bayDoorAnimation")]
    [SerializeField]
    private Animation _bayDoorAnimation;
[FormerlySerializedAs("launchCooldown")]
    [SerializeField]
    private float _launchCooldown = 0.25f;
    private bool _torpedoBayDoorOpen = false;
    private bool _canLaunch = true;

    private Torpedo[] _launchedTorpedoes;

    private bool _IsOwnerOrOffline => IsOwner || IsOffline;

    private bool _initialized = false;

    private void Start()
    {
        _ship = GetComponent<Ship>();
        _launchedTorpedoes = new Torpedo[_torpedoPoints.Length];
        if (IsOffline)
            Init();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner)
            return;
        Init();
    }

    private void Init()
    {
        if (_initialized)
            return;
        if (TryGetComponent(out _targetingSystem))
            _targetingSystem.OnTargetChange += SetTarget;
        GameManager.Instance.inputActions.Player.Secondary.performed += TryLaunchTorpedo;
        _initialized = true;
    }

    private void OnDestroy()
    {
        if (_targetingSystem != null)
            _targetingSystem.OnTargetChange -= SetTarget;
        GameManager.Instance.inputActions.Player.Secondary.performed -= TryLaunchTorpedo;
    }

    [ObserversRpc(ExcludeOwner = true)]
    private void ToggleBayDoorObserversRpc(bool open)
    {
        _torpedoBayDoorOpen = open;
        if (open)
        {
            _bayDoorAnimation.Play("OpenTorpedoBay");
        }
        else
        {
            _bayDoorAnimation.Play("CloseTorpedoBay");
        }
    }

    [ServerRpc]
    private void ToggleBayDoorServerRpc(bool open)
    {
        ToggleBayDoorObserversRpc(open);
    }

    public void TorpedoBaySwitch(int state)
    {
        if (!_IsOwnerOrOffline || !_ship.isStarted)
            return;
        _torpedoBayDoorOpen = state == 1;
        if (_torpedoBayDoorOpen)
        {
            _bayDoorAnimation.Play("OpenTorpedoBay");
        }
        else
        {
            _bayDoorAnimation.Play("CloseTorpedoBay");
        }
        if (!IsOffline)
            ToggleBayDoorServerRpc(_torpedoBayDoorOpen);
    }

    private void LaunchTorpedo(int i, RadarTarget lockedTarget)
    {
        _launchAudio.ResetPlay(true);

        if (IsOffline || IsServerInitialized)
            _launchedTorpedoes[i] = _torpedoPoints[i].LaunchTorpedo(_ship.scaledRigidbody.velocity, _ship.scaledRigidbody.angularVelocity, lockedTarget, i, _ship.radarTarget.team);
        UpdateTorpedoUI(i, false);
        if (lockedTarget == null)
            Debug.Log(GameLog.ObjectLog(this, "Launched torpedo with no target."));
        else
            Debug.Log(GameLog.ObjectLog(this, $"Launched torpedo at {lockedTarget.name}."));
    }

    private void LaunchTorpedo(int i, int targetObjectId)
    {
        if (targetObjectId == -1)
        {
            LaunchTorpedo(i, null);
            return;
        }
        NetworkObject networkObject;
        if (IsClientInitialized)
        {
            if (!ClientManager.Objects.Spawned.TryGetValue(targetObjectId, out networkObject))
            {
                Debug.LogWarning(GameLog.NetworkObjectNotFound(this, $"LaunchTorpedo at {targetObjectId}", targetObjectId));
                LaunchTorpedo(i, null);
                return;
            }
        }
        else if (IsServerInitialized)
        {
            if (!ServerManager.Objects.Spawned.TryGetValue(targetObjectId, out networkObject))
            {
                Debug.LogWarning(GameLog.NetworkObjectNotFound(this, $"LaunchTorpedo at {targetObjectId}", targetObjectId));
                LaunchTorpedo(i, null);
                return;
            }
        }
        else
        {
            Debug.LogWarning(GameLog.ObjectLog(this, "Cannot launch torpedo using network object ID as neither client nor server are _initialized."));
            return;
        }
        
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogWarning(GameLog.ComponentNotFound(this, $"LaunchTorpedo at {targetObjectId} ({networkObject.name})", networkObject, "RadarTarget"));
            LaunchTorpedo(i, null);
            return;
        }
        LaunchTorpedo(i, radarTarget);
    }

    [ObserversRpc(ExcludeServer = true)]
    private void LaunchTorpedoObserversRpc(int i, int targetObjectId)
    {
        LaunchTorpedo(i, targetObjectId);
    }

    [ServerRpc]
    private void LaunchTorpedoServerRpc(int targetObjectId)
    {
        if (!_torpedoBayDoorOpen || !_canLaunch)
            return;
        for (int i = 0; i < _torpedoPoints.Length; i++)
        {
            if (_torpedoPoints[i].hasTorpedo)
            {
                LaunchTorpedoObserversRpc(i, targetObjectId);
                LaunchTorpedo(i, targetObjectId);
                break;
            }
        }
        StartCoroutine(LaunchCooldown());
    }

    private void TryLaunchTorpedo(InputAction.CallbackContext context)
    {
        if (!_torpedoBayDoorOpen || !_canLaunch || !_ship.isStarted)
            return;
        if (IsOffline)
        {
            for (int i = 0; i < _torpedoPoints.Length; i++)
            {
                if (_torpedoPoints[i].hasTorpedo)
                {
                    LaunchTorpedo(i, _targetingSystem.LockedTarget);
                    break;
                }
            }
            StartCoroutine(LaunchCooldown());
        }
        else if (IsOwner)
        {
            if (_targetingSystem.LockedTarget == null)
            {
                LaunchTorpedoServerRpc(-1);
            }
            else if (!_targetingSystem.LockedTarget.TryGetComponent<NetworkObject>(out var targetNetworkObject))
            {
                Debug.LogWarning(GameLog.ComponentNotFound(this, "TryLaunchTorpedo at lockedTarget", _targetingSystem.LockedTarget, "NetworkObject"));
                LaunchTorpedoServerRpc(-1);
            }
            else
            {
                LaunchTorpedoServerRpc(targetNetworkObject.ObjectId);
            }
            if (!IsServerInitialized)
                StartCoroutine(LaunchCooldown());
        }
    }

    private IEnumerator LaunchCooldown()
    {
        _canLaunch = false;
        yield return new WaitForSeconds(_launchCooldown);
        _canLaunch = true;
    }

    public void UpdateTorpedoUI(int torpedoIndex, bool active)
    {
        if (!_IsOwnerOrOffline)
            return;
        _torpedoIcons[torpedoIndex].color = active ? _baseUIColor : Color.black;
    }

    [ServerRpc]
    private void SetTargetNullServerRpc()
    {
        for (int i = 0; i < _launchedTorpedoes.Length; i++)
        {
            if (_launchedTorpedoes[i] == null)
                continue;
            _launchedTorpedoes[i].SetTarget(null);
        }
    }

    [ServerRpc]
    private void SetTargetServerRpc(int targetObjectId)
    {
        if (!ServerManager.Objects.Spawned.TryGetValue(targetObjectId, out NetworkObject targetNetObject))
        {
            Debug.LogWarning(GameLog.NetworkObjectNotFound(this, "SetTargetServerRpc", targetObjectId));
            return;
        }

        if (!targetNetObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogWarning(GameLog.ComponentNotFound(this, "SetTargetServerRpc", targetNetObject, "RadarTarget"));
            return;
        }

        for (int i = 0; i < _launchedTorpedoes.Length; i++)
        {
            if (_launchedTorpedoes[i] == null)
                continue;
            _launchedTorpedoes[i].SetTarget(radarTarget);
        }
    }

    private void SetTarget()
    {
        if (!_IsOwnerOrOffline)
            return;
        
        if (IsOffline)
        {
            for (int i = 0; i < _launchedTorpedoes.Length; i++)
            {
                if (_launchedTorpedoes[i] == null)
                    continue;
                _launchedTorpedoes[i].SetTarget(_targetingSystem.LockedTarget);
            }
        }
        else if (IsOwner)
        {
            if (_targetingSystem.LockedTarget == null)
            {
                SetTargetNullServerRpc();
            }
            else
            {
                if (!_targetingSystem.LockedTarget.TryGetComponent<NetworkObject>(out var targetNetObject))
                {
                    Debug.LogWarning(GameLog.ComponentNotFound(this, "SetTarget to lockedTarget", _targetingSystem.LockedTarget, "NetworkObject"));
                    return;
                }
                SetTargetServerRpc(targetNetObject.ObjectId);
            }
        }
    }
}