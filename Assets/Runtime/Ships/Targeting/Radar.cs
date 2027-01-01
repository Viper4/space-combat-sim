using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;
using FishNet.Object;
using FishNet.Connection;
using UnityEngine.UI;
using TMPro;
using FishNet.Transporting;

public class Radar : NetworkBehaviour
{
    public bool IsEnabled { get; private set; } = false;
    public bool IsActive => emitLevel > 0;

    [SerializeField]
    private Ship _ship;
    [SerializeField]
    private AlertSystem _alertSystem;
    [SerializeField]
    private RadarUI _radarUI;

    [SerializeField]
    [Tooltip("Maximum detection range of active radar at each emission level.")]
    private float[] _radarRanges;
    [SerializeField]
    [Tooltip("The smallest radius active radar can detect at the current emission level's maximum range.")]
    private float[] _minDetectRadii;
    public int emitLevel { get; private set; } = 0;
    private List<uint> _validTargets = new List<uint>();
    [SerializeField]
    private ScaledCollider _activeRadarTrigger;

    [Serializable]
    public struct ConfigSetting
    {
        public string tag;
        public Toggle detectToggle;
        public bool detectOn;

        public Toggle alertToggle;
        public bool alertOn;

        public Toggle killToggle;
        public bool killOn;

        public TMP_InputField killRadiusInput;
        public double killRadius;
    }

    [SerializeField]
    [Tooltip("Initial settings for radar configurations.")]
    private ConfigSetting[] _configInits;
    private Dictionary<string, ConfigSetting> radarConfigs = new Dictionary<string, ConfigSetting>();
    [SerializeField]
    private Color _onColor = Color.green;
    [SerializeField]
    private Color _offColor = Color.red;

    public int radarLocks { get; private set; } = 0;
    public int missileLocks { get; private set; } = 0;

    private bool _IsOwnerOrOffline => IsOwner || IsOffline;
    private bool _IsServerOrOffline => IsServerInitialized || IsOffline;
    public Action OnRadarLockChange;
    public Action OnMissileLockChange;

    private void Init()
    {
        if (_ship != null)
        {
            _ship.scaledRigidbody.OnScaledTriggerEnter += OnScaledTriggerEnter;
            _ship.scaledRigidbody.OnScaledTriggerExit += OnScaledTriggerExit;
            _ship.OnStartupEnd.AddListener(EnableRadar);
            _ship.OnShutdownStart.AddListener(DisableRadar);
            DisableRadar(); // Start disabled
        }

        if (!_IsOwnerOrOffline)
        {
            return;
        }

        for (int i = 0; i < _configInits.Length; i++)
        {
            string tag = _configInits[i].tag;
            radarConfigs.Add(tag, _configInits[i]);

            _configInits[i].alertToggle.onValueChanged.AddListener((x) => ToggleAlert(tag, x));
            _configInits[i].alertToggle.SetIsOnWithoutNotify(_configInits[i].detectOn && _configInits[i].alertOn);
            ToggleAlert(tag, _configInits[i].alertOn);

            _configInits[i].killToggle.onValueChanged.AddListener((x) => ToggleKill(tag, x));
            _configInits[i].killToggle.SetIsOnWithoutNotify(_configInits[i].detectOn && _configInits[i].killOn);
            ToggleKill(tag, _configInits[i].killOn);

            _configInits[i].detectToggle.onValueChanged.AddListener((x) => ToggleDetect(tag, x));
            _configInits[i].detectToggle.SetIsOnWithoutNotify(_configInits[i].detectOn);
            ToggleDetect(tag, _configInits[i].detectOn);

            _configInits[i].killRadiusInput.onEndEdit.AddListener((x) =>
            {
                if (double.TryParse(x, out double newRadius))
                {
                    SetKillRadius(tag, newRadius);
                }
            });
            _configInits[i].killRadiusInput.gameObject.SetActive(_configInits[i].detectOn && _configInits[i].killOn);
            _configInits[i].killRadiusInput.SetTextWithoutNotify(_configInits[i].killRadius.ToString());
        }
    }

    private void Start()
    {
        if (!IsOffline)
        {
            return;
        }

        Init();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner && !IsServerInitialized)
        {
            return;
        }

        Init();
    }

    private void OnDestroy()
    {
        if (_ship != null)
        {
            _ship.OnStartupEnd.RemoveListener(EnableRadar);
            _ship.OnShutdownStart.RemoveListener(DisableRadar);
            for (int i = 0; i < _configInits.Length; i++)
            {
                // Not good to remove all listeners, but we can probably assume radar being destroyed means the radar config UI gets destroyed too
                _configInits[i].detectToggle.onValueChanged.RemoveAllListeners();

                _configInits[i].alertToggle.onValueChanged.RemoveAllListeners();

                _configInits[i].killToggle.onValueChanged.RemoveAllListeners();
                _configInits[i].killRadiusInput.onEndEdit.RemoveAllListeners();
            }
        }
    }

    private void FixedUpdate()
    {
        if (!IsEnabled || !IsActive)
        {
            return;
        }

        for (int i = _validTargets.Count - 1; i >= 0; i--)
        {
            uint targetId = _validTargets[i];
            if (!RadarRegistry.TryGet(targetId, out var radarTarget))
            {
                SwapRemoveValidTargetAt(i);
                continue;
            }
            if (radarConfigs.TryGetValue(radarTarget.tag, out var config) && !config.detectOn)
            {
                continue;
            }

            Vector3d relativePosition = radarTarget.scaledRigidbody.scaledTransform.realPosition - _ship.scaledRigidbody.scaledTransform.realPosition;
            double sqrDistance = relativePosition.sqrMagnitude;

            double maxRange = _radarRanges[emitLevel];
            double minRadiusAtMaxRange = _minDetectRadii[emitLevel];

            // Inverse square law falloff
            double minimumDetectableRadius = minRadiusAtMaxRange * sqrDistance / (maxRange * maxRange);
            double effectiveRadius = radarTarget.GetEffectiveRadarRadius();
            if (effectiveRadius < minimumDetectableRadius)
            {
                radarTarget.activelyDetected = false;
                continue;
            }
            if (!radarTarget.activelyDetected)
            {
                radarTarget.activelyDetected = true;
                TryContactAlert(radarTarget);
            }
        }
    }

    private void EnableRadar()
    {
        IsEnabled = true;
        SetActiveEmissionLevel(emitLevel);
    }

    private void DisableRadar()
    {
        IsEnabled = false;
        _activeRadarTrigger.enabled = false;
        foreach (uint targetId in _validTargets)
        {
            if (!RadarRegistry.TryGet(targetId, out var radarTarget))
            {
                continue;
            }

            radarTarget.radarIndex = -1;
            radarTarget.collidersInActiveRadar = 0;
            radarTarget.passivelyDetected = false;
            radarTarget.activelyDetected = false;
        }
        _validTargets.Clear();
    }

    [ServerRpc]
    private void SetActiveEmissionLevelServerRpc(int level, NetworkConnection sender = null)
    {
        if (sender != null && sender.IsActive && sender.ClientId == OwnerId)
        {
            ApplyEmissionLevel(level);
        }
    }

    private bool ApplyEmissionLevel(int level)
    {
        if (level < 0 || level >= _radarRanges.Length)
        {
            return false;
        }

        emitLevel = level;
        _activeRadarTrigger.enabled = IsActive;
        _activeRadarTrigger.SetRadius(_radarRanges[emitLevel]);
        return true;
    }

    public void SetActiveEmissionLevel(int state)
    {
        if (!_IsOwnerOrOffline || !ApplyEmissionLevel(state))
        {
            return;
        }

        if (_radarUI != null)
        {
            _radarUI.SetRange();
        }

        if (!IsOffline && !IsServerInitialized)
        {
            SetActiveEmissionLevelServerRpc(state);
        }
    }

    internal bool TryResolveWeaponTarget(int objectId, out RadarTarget target)
    {
        target = null;
        if (!IsServerInitialized || !ServerManager.Objects.Spawned.TryGetValue(objectId, out NetworkObject networkObject)
            || !networkObject.TryGetComponent(out RadarTarget candidate) || candidate == _ship.radarTarget
            || candidate.scaledRigidbody == null)
        {
            return false;
        }

        Vector3d separation = candidate.scaledRigidbody.scaledTransform.realPosition - _ship.scaledRigidbody.scaledTransform.realPosition;
        double distanceSquared = separation.sqrMagnitude;
        double activeRange = _radarRanges[emitLevel] + candidate.scaledRigidbody.scaledTransform.realRadius;
        double passiveRange = candidate.GetEmissionTriggerRadius() + _ship.scaledRigidbody.scaledTransform.realRadius;
        if (!double.IsFinite(distanceSquared) || (!(activeRange > 0 && IsActive && distanceSquared <= activeRange * activeRange)
            && !(passiveRange > 0 && candidate.GetEmissionTriggerRadius() >= 0 && distanceSquared <= passiveRange * passiveRange)))
        {
            return false;
        }

        target = candidate;
        return true;
    }

    private void TryContactAlert(RadarTarget radarTarget)
    {
        if (_alertSystem != null && radarConfigs.TryGetValue(radarTarget.tag, out var config) && config.alertOn)
        {
            if (radarTarget.alertWhenTargeting)
            {
                _alertSystem.NewContact();
            }
            else
            {
                _alertSystem.NewSpecialContact();
            }
        }
    }

    private bool AddValidTarget(RadarTarget radarTarget)
    {
        if (radarTarget.GetID() == _ship.radarTarget.GetID() || radarTarget.radarIndex >= 0)
        {
            return false;
        }

        radarTarget.radarIndex = _validTargets.Count;
        _validTargets.Add(radarTarget.GetID());
        Debug.Log(GameLog.ObjectLog(this, $"Added valid target {radarTarget.name}."));
        return true;
    }

    private void SwapRemoveValidTargetAt(int index)
    {
        // Swap item at index with item and end of list then pop the list for fast removal
        int lastIndex = _validTargets.Count - 1;
        if (index != lastIndex)
        {
            uint lastId = _validTargets[lastIndex];
            _validTargets[index] = lastId;

            if (RadarRegistry.TryGet(lastId, out var lastRadarTarget))
            {
                lastRadarTarget.radarIndex = index;
            }
            else
            {
                Debug.LogWarning(GameLog.DictionaryValueNotFound(this, "SwapRemoveValidTargetAt", lastId.ToString(), "RadarTarget", "RadarRegistry"));
            }
        }
        _validTargets.RemoveAt(lastIndex);
    }

    private void RemoveValidTarget(RadarTarget radarTarget)
    {
        int index = radarTarget.radarIndex;
        if (index < 0 || index >= _validTargets.Count)
        {
            if (!_validTargets.Remove(radarTarget.GetID()))
            {
                Debug.LogWarning(GameLog.ListItemNotFound(this, "RemoveValidTarget", radarTarget.GetID() + $"({radarTarget.name})", "_validTargets"));
            }

            radarTarget.radarIndex = -1;
            radarTarget.passivelyDetected = false;
            radarTarget.activelyDetected = false;
            radarTarget.collidersInActiveRadar = 0;
            return;
        }
        SwapRemoveValidTargetAt(index);
        radarTarget.radarIndex = -1;
        radarTarget.passivelyDetected = false;
        radarTarget.activelyDetected = false;
        radarTarget.collidersInActiveRadar = 0;
        Debug.Log(GameLog.ObjectLog(this, $"Removed valid target {radarTarget.name}."));
    }

    public void AddPassiveTarget(RadarTarget radarTarget)
    {
        if (!radarTarget.passivelyDetected)
        {
            radarTarget.passivelyDetected = true;
        }
        if (AddValidTarget(radarTarget))
        {
            TryContactAlert(radarTarget);
        }
    }

    public void RemovePassiveTarget(RadarTarget radarTarget)
    {
        if (!radarTarget.passivelyDetected)
        {
            return;
        }

        radarTarget.passivelyDetected = false;
        if (radarTarget.collidersInActiveRadar > 0)
        {
            return; // Still being actively detected, dont remove it
        }

        RemoveValidTarget(radarTarget);
    }

    [TargetRpc]
    private void AddPassiveTargetRpc(NetworkConnection conn, int objectId, Channel channel = Channel.Unreliable)
    {
        if (!ClientManager.Objects.Spawned.TryGetValue(objectId, out var networkObject))
        {
            Debug.LogWarning(GameLog.NetworkObjectNotFound(this, "AddPassiveTargetRpc", objectId));
            return;
        }
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogWarning(GameLog.ComponentNotFound(this, "AddPassiveTargetRpc", networkObject, "RadarTarget"));
            return;
        }
        AddPassiveTarget(radarTarget);
    }

    [TargetRpc]
    private void RemovePassiveTargetRpc(NetworkConnection conn, int objectId, Channel channel = Channel.Unreliable)
    {
        if (!ClientManager.Objects.Spawned.TryGetValue(objectId, out var networkObject))
        {
            Debug.LogWarning(GameLog.NetworkObjectNotFound(this, "RemovePassiveTargetRpc", objectId));
            return;
        }
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogWarning(GameLog.ComponentNotFound(this, "RemovePassiveTargetRpc", networkObject, "RadarTarget"));
            return;
        }
        RemovePassiveTarget(radarTarget);
    }

    public void StartPing(int sourceObjectId)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        Debug.Log(GameLog.ObjectLog(this, $"Pinging to add {sourceObjectId} as passive target to owner {OwnerId}."));
        AddPassiveTargetRpc(Owner, sourceObjectId);
    }

    public void StopPing(int sourceObjectId)
    {
        if (!IsServerInitialized)
        {
            return;
        }

        Debug.Log(GameLog.ObjectLog(this, $"Pinging to remove {sourceObjectId} as passive target to owner {OwnerId}."));
        RemovePassiveTargetRpc(Owner, sourceObjectId);
    }

    private void AddActiveTarget(RadarTarget radarTarget)
    {
        radarTarget.collidersInActiveRadar++;

        AddValidTarget(radarTarget);
    }

    private void RemoveActiveTarget(RadarTarget radarTarget)
    {
        radarTarget.collidersInActiveRadar--;
        if (radarTarget.collidersInActiveRadar > 0)
        {
            return;
        }

        radarTarget.collidersInActiveRadar = 0;

        if (radarTarget.passivelyDetected)
        {
            return; // Still being passively detected dont remove it
        }

        RemoveValidTarget(radarTarget);
    }

    [TargetRpc]
    private void AddActiveTargetRpc(NetworkConnection conn, int objectId, Channel channel = Channel.Unreliable)
    {
        if (!ClientManager.Objects.Spawned.TryGetValue(objectId, out var networkObject))
        {
            Debug.LogWarning(GameLog.NetworkObjectNotFound(this, "AddActiveTargetRpc", objectId));
            return;
        }
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogWarning(GameLog.ComponentNotFound(this, "AddActiveTargetRpc", networkObject, "RadarTarget"));
            return;
        }
        AddActiveTarget(radarTarget);
    }

    [TargetRpc]
    private void RemoveActiveTargetRpc(NetworkConnection conn, int objectId, Channel channel = Channel.Unreliable)
    {
        if (!ClientManager.Objects.Spawned.TryGetValue(objectId, out var networkObject))
        {
            Debug.LogWarning(GameLog.NetworkObjectNotFound(this, "RemoveActiveTargetRpc", objectId));
            return;
        }
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogWarning(GameLog.ComponentNotFound(this, "RemoveActiveTargetRpc", networkObject, "RadarTarget"));
            return;
        }
        Debug.Log(GameLog.ObjectLog(this, $"Received network object id {objectId} to remove as active target."));
        RemoveActiveTarget(radarTarget);
    }

    private void OnScaledTriggerEnter(ScaledCollider source, ScaledCollider other)
    {
        if (!_IsServerOrOffline || source.id != _activeRadarTrigger.id)
        {
            return;
        }

        if (!other.scaledRigidbody.TryGetComponent(out RadarTarget otherRadarTarget))
        {
            return;
        }

        if (_IsOwnerOrOffline)
        {
            AddActiveTarget(otherRadarTarget);
        }
        else
        {
            AddActiveTargetRpc(Owner, otherRadarTarget.NetworkObject.ObjectId);
        }
        // Add to the other radar's passive list
        if (IsServerInitialized && otherRadarTarget.attachedRadar != null)
        {
            otherRadarTarget.attachedRadar.StartPing(NetworkObject.ObjectId);
        }
    }

    private void OnScaledTriggerExit(ScaledCollider source, ScaledCollider other)
    {
        if (!_IsServerOrOffline || source.id != _activeRadarTrigger.id)
        {
            return;
        }

        if (!other.scaledRigidbody.TryGetComponent(out RadarTarget otherRadarTarget))
        {
            return;
        }

        if (_IsOwnerOrOffline)
        {
            RemoveActiveTarget(otherRadarTarget);
        }
        else
        {
            RemoveActiveTargetRpc(Owner, otherRadarTarget.NetworkObject.ObjectId);
        }
        // Remove from the other radar's passive detections
        if (otherRadarTarget.attachedRadar != null)
        {
            otherRadarTarget.attachedRadar.StopPing(NetworkObject.ObjectId);
        }
    }

    public bool IsDetectOn(string tag)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return false;
        }

        return config.detectOn;
    }

    private void ToggleDetect(string tag, bool value)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return;
        }

        config.detectOn = value;
        Transform frontElement = config.detectToggle.transform.GetChild(2);
        frontElement.GetComponent<Image>().color = value ? _onColor : _offColor;
        frontElement.GetChild(0).GetComponent<TextMeshProUGUI>().text = value ? "ON" : "OFF";
        radarConfigs[tag] = config;

        config.alertToggle.gameObject.SetActive(value);
        config.killToggle.gameObject.SetActive(value);
        config.killRadiusInput.gameObject.SetActive(value && config.killOn);
    }

    public bool IsAlertOn(string tag)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return false;
        }

        return config.alertOn;
    }

    private void ToggleAlert(string tag, bool value)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return;
        }

        config.alertOn = value;
        Transform frontElement = config.alertToggle.transform.GetChild(2);
        frontElement.GetComponent<Image>().color = value ? _onColor : _offColor;
        frontElement.GetChild(0).GetComponent<TextMeshProUGUI>().text = value ? "ON" : "OFF";
        radarConfigs[tag] = config;
    }

    public bool IsKillOn(string tag)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return false;
        }

        return config.killOn;
    }

    private void ToggleKill(string tag, bool value)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return;
        }

        config.killOn = value;
        Transform frontElement = config.killToggle.transform.GetChild(2);
        frontElement.GetComponent<Image>().color = value ? _onColor : _offColor;
        frontElement.GetChild(0).GetComponent<TextMeshProUGUI>().text = value ? "ON" : "OFF";
        radarConfigs[tag] = config;
        config.killRadiusInput.gameObject.SetActive(value);
    }

    public double GetKillRadius(string tag, double defaultValue = -1.0)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return defaultValue;
        }

        return config.killRadius;
    }

    public void SetKillRadius(string tag, double radius)
    {
        if (!radarConfigs.TryGetValue(tag, out var config))
        {
            return;
        }

        config.killRadius = radius;
        radarConfigs[tag] = config;
    }

    public float GetCurrentRange()
    {
        return _radarRanges[emitLevel];
    }

    private Radar _lockedRadar;

    internal void RequestRadarLock(RadarTarget target)
    {
        if (!_IsOwnerOrOffline)
        {
            return;
        }

        if (IsOffline)
        {
            SetRadarLock(target != null ? target.attachedRadar : null);
        }
        else
        {
            int objectId = target != null && target.NetworkObject != null ? target.NetworkObject.ObjectId : -1;
            RequestRadarLockServerRpc(objectId);
        }
    }

    [ServerRpc]
    private void RequestRadarLockServerRpc(int objectId, NetworkConnection sender = null)
    {
        if (sender == null || !sender.IsActive || sender.ClientId != OwnerId)
        {
            return;
        }

        if (objectId == -1)
        {
            SetRadarLock(null);
        }
        else if (_ship.isStarted && TryResolveWeaponTarget(objectId, out RadarTarget target))
        {
            SetRadarLock(target.attachedRadar);
        }
    }

    public override void OnStopServer()
    {
        SetRadarLock(null);
        base.OnStopServer();
    }

    private void SetRadarLock(Radar target)
    {
        if (target == _lockedRadar)
        {
            return;
        }

        if (_lockedRadar != null)
        {
            _lockedRadar.IncrementRadarLock(-1);
        }

        _lockedRadar = target;
        if (_lockedRadar != null)
        {
            _lockedRadar.IncrementRadarLock(1);
        }
    }

    [TargetRpc]
    private void SetRadarLocksTargetRpc(NetworkConnection connection, int count)
    {
        radarLocks = count;
        OnRadarLockChange?.Invoke();
    }

    private void IncrementRadarLock(int amount)
    {
        radarLocks = Mathf.Max(0, radarLocks + amount);
        if (_IsOwnerOrOffline)
        {
            OnRadarLockChange?.Invoke();
        }
        else if (IsServerInitialized && Owner.IsActive)
        {
            SetRadarLocksTargetRpc(Owner, radarLocks);
        }
    }

    [TargetRpc]
    private void SetMissileLocksTargetRpc(NetworkConnection connection, int count)
    {
        missileLocks = count;
        OnMissileLockChange?.Invoke();
    }

    internal void IncrementMissileLock(int amount)
    {
        if (!_IsServerOrOffline)
        {
            return;
        }

        missileLocks = Mathf.Max(0, missileLocks + amount);
        if (_IsOwnerOrOffline)
        {
            OnMissileLockChange?.Invoke();
        }
        else if (IsServerInitialized && Owner.IsActive)
        {
            SetMissileLocksTargetRpc(Owner, missileLocks);
        }
    }

    public IEnumerable<RadarTarget> GetAllDetectedTargets()
    {
        for (int i = _validTargets.Count - 1; i >= 0; i--)
        {
            uint targetId = _validTargets[i];
            if (!RadarRegistry.TryGet(targetId, out var radarTarget))
            {
                continue; // FixedUpdate will remove them next update
            }

            if (radarConfigs.TryGetValue(radarTarget.tag, out var config) && !config.detectOn)
            {
                continue;
            }

            if (!radarTarget.passivelyDetected && !radarTarget.activelyDetected)
            {
                continue;
            }

            yield return radarTarget;
        }
    }
}