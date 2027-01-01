using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;
using Random = UnityEngine.Random;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using FishNet.Connection;
using FishNet.Transporting;

[RequireComponent(typeof(StatSystem))]
public class Turret : NetworkBehaviour
{
    [Header("Parts")]
    public StatSystem statSystem;
    public TurretSystem turretSystem;

    [SerializeField]
    private Ship _ship;

    [SerializeField]
    private Transform _origin;
    public Transform platform;
    public Transform barrel;
    public Transform firePoint;
    private bool _active = true;

    [Header("Limits")]
    [SerializeField]
    protected LayerMask ignoreLayers;
    private float _currentYaw;
    private float _currentPitch;
    [SerializeField]
    private Vector3 _minAngles;

    [SerializeField]
    private Vector3 _maxAngles;

    [SerializeField]
    private float _rotateSpeed = 180f;

    [Header("Shooting")]

    [SerializeField]
    private int _maxAmmo;
    private int _ammo;
    private readonly SyncVar<int> _replicatedAmmo = new(-1);
    private readonly SyncVar<float> _replicatedHealth = new(-1f);

    [SerializeField]
    private float _maxShootDelta = 0.05f;
    [Tooltip("One bullet per _fireRate seconds.")]

    [SerializeField]
    private float _fireRate = 0.15f;
    private float _fireTimer;
    [Tooltip("How often to sync _ammo count with owner in Hz.")]

    [SerializeField]
    private float _ammoSyncRate = 2f;
    [SerializeField]
    protected GameObject projectilePrefab;

    [SerializeField]
    private GameObject _shootParticles;
    [SerializeField]
    protected float projectileSpeed = 50;
    [SerializeField]
    [Tooltip("-1 for no tracer. Otherwise, one tracer every tracerInterval shots.")]
    protected int tracerInterval = 3;
    protected int tracerCounter = 0;

    [SerializeField]
    private Transform _casingPoint;

    [SerializeField]
    private float _casingRandomness = 0.1f;

    [SerializeField]
    private GameObject _casingPrefab;

    [SerializeField]
    private float _casingSpeed = 5;

    private double _sqrClosestDistance = double.MaxValue;
    private double _fastestClosing = double.MinValue;
    private RadarTarget _bestOffTarget = null;
    private RadarTarget _bestDefTarget = null;
    public RadarTarget CurrentTarget { get; private set; }
    public int turnIndex;

    [Header("Targeting")]

    [SerializeField]
    [Range(0, 1)]
    [Tooltip("0=only use velocity to estimate target arrival time, 1=acceleration dominant estimate of arrival time")]
    private float _accelerationHeuristic = 0.5f;

    [SerializeField]
    private string _explosiveTag;

    public float explosionRadius = 20f;

    [HideInInspector]
    public Vector3 aimDirection;
    public bool WantsToShoot { get; private set; } = false;
    private bool _obstructed = false;

    public GameObject UIModel;

    [Header("Destruction")]

    [SerializeField]
    [Tooltip("Percent of health lost before enabling damaged particles.")]
    private float _damagedThreshold = 0.5f;

    [SerializeField]
    private ParticleSystem _damagedParticles;

    [SerializeField]
    private GameObject _aliveGameObject;

    [SerializeField]
    private GameObject _destroyedGameObject;

    private List<Collider> _ignoreColliders = new List<Collider>();

    [SerializeField]
    private bool _logError;
    private Queue<KeyValuePair<float, Vector3d>> predictions = new Queue<KeyValuePair<float, Vector3d>>();

    [SerializeField]
    private bool _overrideShoot = false;

    private bool _isOwnerOrOffline => IsOwner || IsOffline;
    private bool _hadTarget;

    public Action<int> OnAmmoChanged;
    public Action OnActiveChanged;
    public Action OnTargetChanged;
    public Action OnWantsToShootChanged;

    private void Awake()
    {
        statSystem = GetComponent<StatSystem>();
        if (IsOffline)
        {
            turretSystem.StartTargetSearch += ResetTargetSearch;
            turretSystem.CheckTarget += CheckTarget;
        }
        _ammo = _maxAmmo;
        if (float.IsFinite(_ammoSyncRate) && _ammoSyncRate > 0f)
        {
            _replicatedAmmo.UpdateSendRate(1f / _ammoSyncRate);
        }
    }

    private void OnDestroy()
    {
        if (!_isOwnerOrOffline)
        {
            return;
        }

        turretSystem.StartTargetSearch -= ResetTargetSearch;
        turretSystem.CheckTarget -= CheckTarget;
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        _replicatedAmmo.Value = _ammo;
        PublishHealth(statSystem.health);
        statSystem.HealthChanged += PublishHealth;
    }

    public override void OnStopServer()
    {
        statSystem.HealthChanged -= PublishHealth;
        WantsToShoot = false;
        base.OnStopServer();
    }

    private void PublishHealth(float value) => _replicatedHealth.Value = value;

    private void ReplicateHealth(float previous, float value, bool asServer)
    {
        if (!asServer && !IsServerInitialized)
        {
            statSystem.ApplyReplicatedHealth(value);
        }
    }

    private void ReplicateAmmo(int previous, int value, bool asServer)
    {
        if (!asServer && !IsServerInitialized && value >= 0)
        {
            _ammo = value;
            OnAmmoChanged?.Invoke(_ammo);
        }
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        _replicatedAmmo.OnChange += ReplicateAmmo;
        _replicatedHealth.OnChange += ReplicateHealth;
        ReplicateAmmo(-1, _replicatedAmmo.Value, false);
        ReplicateHealth(-1f, _replicatedHealth.Value, false);
        if (!IsOwner)
        {
            return;
        }

        turretSystem.StartTargetSearch += ResetTargetSearch;
        turretSystem.CheckTarget += CheckTarget;
    }

    public override void OnStopClient()
    {
        _replicatedAmmo.OnChange -= ReplicateAmmo;
        _replicatedHealth.OnChange -= ReplicateHealth;
        base.OnStopClient();
    }

    private void Update()
    {
        if (!_active || !_ship.isStarted || !_isOwnerOrOffline || !_logError)
        {
            return;
        }

        if (CurrentTarget != null)
        {
            while (predictions.Count > 0 && Time.time >= predictions.Peek().Key)
            {
                KeyValuePair<float, Vector3d> prediction = predictions.Dequeue();

                Vector3d realTargetPos = CurrentTarget.scaledRigidbody.scaledTransform.realPosition;
                Vector3d error = realTargetPos - prediction.Value;

                Debug.Log($"{Time.time - prediction.Key} Turret prediction: " +
                        $"{prediction.Value}, actual: {realTargetPos}, " +
                        $"error: {error}, error distance: {error.magnitude}");
            }
        }
        else
        {
            predictions.Clear();
        }
    }

    private void FixedUpdate()
    {
        _fireTimer += Time.deltaTime;

        if (!_active || !_ship.isStarted)
        {
            return;
        }

        if (CurrentTarget != null)
        {
            if (_isOwnerOrOffline && !CurrentTarget.passivelyDetected && !CurrentTarget.activelyDetected)
            {
                CurrentTarget = null;
                _hadTarget = false;
                OnTargetChanged?.Invoke();
                return;
            }

            // Calculate aim direction needed to get a bullet fired at projectileSpeed to reach target's future position
            Vector3d realFirePoint = GetRealFirePoint();
            Vector3d targetPosition = CurrentTarget.scaledRigidbody.scaledTransform.GetStepStartRealPosition();
            Vector3d relativePosition = targetPosition - realFirePoint;

            Vector3d targetVelocity = CurrentTarget.scaledRigidbody.velocity;
            Vector3d relativeVelocity = targetVelocity - _ship.scaledRigidbody.velocity;

            // Assume the bullet's acceleration after getting fired is only from gravity
            Vector3d projectileAcceleration = _ship.scaledRigidbody.GetGravity();
            Vector3d relativeAcceleration = CurrentTarget.scaledRigidbody.acceleration - projectileAcceleration;

            // Maybe add noise or something to bulletTime
            double bulletTime = SpaceMath.CalculateProjectileTime(relativePosition, relativeVelocity, relativeAcceleration, projectileSpeed);
            Vector3d predictedRelativePos = relativePosition
                    + (relativeVelocity * bulletTime)
                    + (0.5 * bulletTime * bulletTime * relativeAcceleration);
            Vector3d direction = predictedRelativePos.normalized;
            Vector3d simulatedVelocity = _ship.scaledRigidbody.velocity + (direction * projectileSpeed);
            Vector3d simulatedPos = realFirePoint + (simulatedVelocity * bulletTime) + (0.5 * bulletTime * bulletTime * projectileAcceleration);
            aimDirection = direction.ToVector3();

            var prediction = new KeyValuePair<float, Vector3d>(Time.time + (float)bulletTime, simulatedPos);
            predictions.Enqueue(prediction);

            if (_isOwnerOrOffline && !WantsToShoot && !turretSystem.manualControl && (aimDirection - firePoint.forward).sqrMagnitude < _maxShootDelta * _maxShootDelta)
            {
                SetShootDesire(true);
            }
        }
        else if (_hadTarget) // This happens when the target is destroyed while the turret is still targeting it
        {
            OnTargetChanged?.Invoke();
            _hadTarget = false;
        }

        bool hasAimDirection = aimDirection.sqrMagnitude > 0.0001f;
        if (hasAimDirection)
        {
            Vector3 localDir = platform.parent.InverseTransformDirection(aimDirection);
            float targetYaw = Mathf.Atan2(localDir.x, localDir.z) * Mathf.Rad2Deg;
            targetYaw = Mathf.Clamp(SpaceMath.NormalizeAngle(targetYaw), _minAngles.y, _maxAngles.y);

            Quaternion yawRotation = Quaternion.Euler(0f, targetYaw, 0f);
            Vector3 yawSpaceDir = Quaternion.Inverse(yawRotation) * localDir;
            float targetPitch = -Mathf.Atan2(yawSpaceDir.y, yawSpaceDir.z) * Mathf.Rad2Deg;
            targetPitch = Mathf.Clamp(SpaceMath.NormalizeAngle(targetPitch), _minAngles.x, _maxAngles.x);

            _currentYaw = Mathf.MoveTowardsAngle(_currentYaw, targetYaw, _rotateSpeed * Time.fixedDeltaTime);
            _currentPitch = Mathf.MoveTowardsAngle(_currentPitch, targetPitch, _rotateSpeed * Time.fixedDeltaTime);

            platform.localRotation = Quaternion.Euler(0f, _currentYaw, 0f);
            barrel.localRotation = Quaternion.Euler(_currentPitch, 0f, 0f);
        }

        if (_isOwnerOrOffline)
        {
            // Owner
            if (_overrideShoot)
            {
                SetShootDesire(true);
            }
            else if (!turretSystem.manualControl)
            {
                if (CurrentTarget != null && hasAimDirection && (aimDirection - firePoint.forward).sqrMagnitude < _maxShootDelta * _maxShootDelta)
                {
                    SetShootDesire(true);
                }
                else
                {
                    SetShootDesire(false);
                }
            }
        }

        if (IsOffline || IsServerInitialized)
        {
            TryFire();
        }
    }

    [ServerRpc]
    private void ServerReceiveTarget(int objectId, NetworkConnection sender = null)
    {
        if (sender == null || !sender.IsActive || sender.ClientId != OwnerId)
        {
            return;
        }

        RadarTarget target = null;
        if (objectId != -1 && (!_ship.isStarted || (_ship.radarTarget.attachedRadar == null || !_ship.radarTarget.attachedRadar.TryResolveWeaponTarget(objectId, out target))))
        {
            return;
        }

        CurrentTarget = target;
        ObserversReceiveTarget(objectId);
    }

    [ObserversRpc(ExcludeServer = true, ExcludeOwner = true)]
    private void ObserversReceiveTarget(int objectId, Channel channel = Channel.Unreliable)
    {
        if (objectId == -1)
        {
            CurrentTarget = null;
            return;
        }
        if (!ClientManager.Objects.Spawned.TryGetValue(objectId, out var networkObject))
        {
            Debug.LogError(GameLog.NetworkObjectNotFound(this, "ObserversReceiveTarget", objectId));
            return;
        }
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogError(GameLog.ComponentNotFound(this, "ObserversReceiveTarget", networkObject, "RadarTarget"));
            return;
        }
        CurrentTarget = radarTarget;
    }

    public void SetTarget(RadarTarget radarTarget)
    {
        CurrentTarget = radarTarget;
        if (IsOwner)
        {
            if (radarTarget == null)
            {
                ServerReceiveTarget(-1);
            }
            else if (radarTarget.NetworkObject != null)
            {
                ServerReceiveTarget(radarTarget.NetworkObject.ObjectId);
            }
        }
    }

    private void TryFire()
    {
        if (!WantsToShoot)
        {
            return;
        }

        GetRaycastHit(out _);
        if (!CanShoot() || !turretSystem.RequestToShoot(turnIndex))
        {
            return;
        }

        SetCurrentAmmo(_ammo - 1);
        FireBullet(false);
        if (IsServerInitialized)
        {
            FireBulletObserversRpc();
        }

        _fireTimer = 0f;
    }

    public bool CanShoot()
    {
        return _active && _ship.isStarted && statSystem.health > 0f && !_obstructed && _ammo > 0 && _fireTimer > _fireRate;
    }

    private void ResetTargetSearch()
    {
        _fastestClosing = double.MaxValue;
        _sqrClosestDistance = double.MaxValue;
        _bestOffTarget = null;
        _bestDefTarget = null;
    }

    private void CheckTarget(RadarTarget target, bool inKillRadius)
    {
        if (!_isOwnerOrOffline || turretSystem.manualControl)
        {
            return;
        }

        if (!target.passivelyDetected && !target.activelyDetected)
        {
            return;
        }

        Vector3d realFirePoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(firePoint.position);
        Vector3d relativePosition = target.scaledRigidbody.scaledTransform.realPosition - realFirePoint;
        double distance = relativePosition.magnitude;
        Vector3d direction = relativePosition / distance;
        if (Physics.Raycast(_origin.position, direction.ToVector3(), out RaycastHit hit, (float)distance, ~ignoreLayers, QueryTriggerInteraction.Ignore) && hit.transform != target.transform)
        {
            // Obstructed view
            return;
        }
        if (turretSystem.IsOffensive(target))
        {
            // Use offensive strategy against target
            double sqrDistance = relativePosition.sqrMagnitude;
            if (sqrDistance < _sqrClosestDistance)
            {
                _bestOffTarget = target;
                _sqrClosestDistance = sqrDistance;
            }
        }
        else if (turretSystem.IsDefensive(target))
        {
            // Use defensive strategy against target
            // Dont want to use closingVelocity and closingAcceleration since we only want to consider the intention of the target, not if the _ship is moving towards it
            double incomingVelocity = -Vector3d.Dot(target.scaledRigidbody.velocity, direction);
            double incomingAcceleration = -Vector3d.Dot(target.scaledRigidbody.acceleration, direction);

            double estimatedClosingTime = distance / (incomingVelocity + (_accelerationHeuristic * incomingAcceleration * distance));

            if (!inKillRadius && estimatedClosingTime < 0)
            {
                // Ignore since it's not coming at us
                return;
            }

            if (estimatedClosingTime < _fastestClosing && (distance > explosionRadius || !target.CompareTag(_explosiveTag)))
            {
                _bestDefTarget = target;
                _fastestClosing = estimatedClosingTime;
            }
        }
        RadarTarget prevTarget = CurrentTarget;
        if (_bestDefTarget != null)
        {
            CurrentTarget = _bestDefTarget;
            _hadTarget = true;
        }
        else if (_bestOffTarget != null)
        {
            CurrentTarget = _bestOffTarget;
            _hadTarget = true;
        }
        else
        {
            CurrentTarget = null;
            _hadTarget = false;
        }

        if (prevTarget != CurrentTarget)
        {
            // Update HUD Object's turretsTargeting metric
            if (prevTarget != null)
            {
                prevTarget.turretsTargeting--;
                HUDSystem.Instance.SetTurretsTargeting(prevTarget.GetID(), prevTarget.turretsTargeting);
            }
            if (CurrentTarget != null)
            {
                CurrentTarget.turretsTargeting++;
                HUDSystem.Instance.SetTurretsTargeting(CurrentTarget.GetID(), CurrentTarget.turretsTargeting);
            }
            OnTargetChanged?.Invoke();
        }
    }

    [ServerRpc]
    private void SetShootServerRpc(bool shoot, NetworkConnection sender = null)
    {
        if (sender == null || !sender.IsActive || sender.ClientId != OwnerId)
        {
            return;
        }

        WantsToShoot = shoot && _active && _ship.isStarted && statSystem.health > 0f;
    }

    public void SetShootDesire(bool shoot)
    {
        if (!_isOwnerOrOffline)
        {
            return;
        }

        if (WantsToShoot == shoot)
        {
            return;
        }

        WantsToShoot = shoot;
        if (WantsToShoot)
        {
            GetRaycastHit(out _); // Update _obstructed
        }

        if (IsOwner && !IsServerInitialized)
        {
            SetShootServerRpc(shoot);
        }

        OnWantsToShootChanged?.Invoke();
    }

    [ObserversRpc(ExcludeServer = true)]
    private void FireBulletObserversRpc()
    {
        FireBullet(true);
    }

    private void FireBullet(bool visualOnly)
    {
        Vector3d realBulletPoint = GetRealFirePoint();
        firePoint.gameObject.SetActive(false);
        ScaledRigidbody projectile = Instantiate(projectilePrefab, firePoint.position, firePoint.rotation, firePoint).GetComponent<ScaledRigidbody>();
        projectile.GetComponent<ScaledTransform>().realPosition = realBulletPoint;

        firePoint.gameObject.SetActive(true);
        projectile.transform.SetParent(null);
        projectile.velocity = _ship.scaledRigidbody.velocity + (firePoint.forward * projectileSpeed).ToVector3d();
        if (Time.inFixedTimeStep)
            projectile.scaledTransform.PreparePhysicsStep();

        if (visualOnly)
        {
            projectile.GetComponent<Bullet>().MakeVisualOnly();
        }
        else
        {
            projectile.IgnoreScaledRigidbody(_ship.scaledRigidbody, true);
            Collider projectileCollider = projectile.GetComponent<Collider>();
            foreach (Collider collider in _ignoreColliders)
            {
                if (collider != null)
                {
                    Physics.IgnoreCollision(projectileCollider, collider, true);
                }
            }
        }

        if (projectile.TryGetComponent(out TrailRenderer trailRenderer))
        {
            trailRenderer.enabled = tracerInterval >= 0 && tracerCounter >= tracerInterval;
            tracerCounter = trailRenderer.enabled ? 0 : tracerCounter + 1;
        }

        if (_ship.scaledRigidbody.scaledTransform.visible && _shootParticles != null)
        {
            Instantiate(_shootParticles, firePoint.position, firePoint.rotation, transform);
        }

        if (_casingPoint != null && _casingPrefab != null)
        {
            Vector3d realCasingPoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(_casingPoint.position);
            ScaledRigidbody casing = Instantiate(_casingPrefab, _casingPoint.position, _casingPoint.rotation).GetComponent<ScaledRigidbody>();
            casing.scaledTransform.realPosition = realCasingPoint;
            casing.angularVelocity = Random.insideUnitSphere * _casingRandomness;
            casing.velocity = _ship.scaledRigidbody.velocity + ((_casingPoint.up + (Random.insideUnitSphere * _casingRandomness)) * _casingSpeed).ToVector3d();
        }
    }

    private Vector3d GetRealFirePoint()
    {
        ScaledTransform shipPose = _ship.scaledRigidbody.scaledTransform;
        Vector3d realFirePoint = shipPose.TransformRenderPoint(firePoint.position);
        return Time.inFixedTimeStep
            ? shipPose.GetStepStartRealPosition() + (realFirePoint - shipPose.realPosition)
            : realFirePoint;
    }

    public bool GetRaycastHit(out RaycastHit hit)
    {
        bool gotHit = Physics.Raycast(_origin.position, _origin.forward, out hit, Mathf.Infinity, ~ignoreLayers, QueryTriggerInteraction.Ignore);
        _obstructed = gotHit && hit.transform.GetComponentInParent<Ship>() == _ship;
        return gotHit;
    }

    public void TryPlayDamagedParticles()
    {
        if (_damagedParticles != null && !_damagedParticles.isPlaying && statSystem.health / statSystem.maxHealth < _damagedThreshold)
        {
            _damagedParticles.Play();
        }
    }

    public void OnDeath()
    {
        _aliveGameObject.SetActive(false);
        _destroyedGameObject.SetActive(true);
    }

    public void Repair(float healAmount)
    {
        if (!StatSystem.HasCombatAuthority || !float.IsFinite(healAmount) || healAmount <= 0f)
        {
            return;
        }

        statSystem.Heal(healAmount);
        _aliveGameObject.SetActive(true);
        _destroyedGameObject.SetActive(false);
        TryPlayDamagedParticles();
    }

    public void AddIgnoredCollider(Collider collider)
    {
        _ignoreColliders.Add(collider);
    }

    public int GetCurrentAmmo()
    {
        return _ammo;
    }

    public void SetCurrentAmmo(int value)
    {
        if (!StatSystem.HasCombatAuthority)
        {
            return;
        }

        int ammo = Mathf.Clamp(value, 0, _maxAmmo);
        if (ammo == _ammo)
        {
            return;
        }

        _ammo = ammo;
        if (IsServerInitialized)
        {
            _replicatedAmmo.Value = _ammo;
        }

        OnAmmoChanged?.Invoke(_ammo);
    }

    public int GetMaxAmmo()
    {
        return _maxAmmo;
    }

    [ServerRpc]
    private void ServerReceiveActive(bool active, NetworkConnection sender = null)
    {
        if (sender == null || !sender.IsActive || sender.ClientId != OwnerId)
        {
            return;
        }

        _active = active;
        if (!active)
        {
            WantsToShoot = false;
        }

        ObserversReceiveActive(active);
    }

    [ObserversRpc(ExcludeOwner = true, ExcludeServer = true)]
    private void ObserversReceiveActive(bool active)
    {
        _active = active;
    }

    public void SetActive(bool active)
    {
        if (IsOwner && _active != active)
        {
            ServerReceiveActive(active);
        }

        _active = active;
        OnActiveChanged?.Invoke();
    }

    public bool GetActive()
    {
        return _active;
    }

    public void SetActiveSilent(bool active)
    {
        _active = active;
    }
}
