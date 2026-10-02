using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;
using Random = UnityEngine.Random;
using FishNet.Object;
using FishNet.Connection;
using FishNet.Transporting;

[RequireComponent(typeof(StatSystem))]
public class Turret : NetworkBehaviour
{
    [Header("Parts")]
    public StatSystem statSystem;
    public TurretSystem turretSystem;
[FormerlySerializedAs("ship")]
    [SerializeField]
    private Ship _ship;
[FormerlySerializedAs("origin")]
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
[FormerlySerializedAs("minAngles")]
    [SerializeField]
    private Vector3 _minAngles;
[FormerlySerializedAs("maxAngles")]
    [SerializeField]
    private Vector3 _maxAngles;
[FormerlySerializedAs("rotateSpeed")]
    [SerializeField]
    private float _rotateSpeed = 180f;

    [Header("Shooting")]
[FormerlySerializedAs("maxAmmo")]
    [SerializeField]
    private int _maxAmmo;
    private int _ammo;
    private int _lastAmmo; // _ammo during the last sync
[FormerlySerializedAs("maxShootDelta")]
    [SerializeField]
    private float _maxShootDelta = 0.05f;
    [Tooltip("One bullet per _fireRate seconds.")]
[FormerlySerializedAs("fireRate")]
    [SerializeField]
    private float _fireRate = 0.15f;
    private float _fireTimer;
    [Tooltip("How often to sync _ammo count with owner in Hz.")]
[FormerlySerializedAs("ammoSyncRate")]
    [SerializeField]
    private float _ammoSyncRate = 2f;
    private float _invSyncRate;
    private float _syncTimer;
    [SerializeField]
    protected GameObject projectilePrefab;
[FormerlySerializedAs("shootParticles")]
    [SerializeField]
    private GameObject _shootParticles;
    [SerializeField]
    protected float projectileSpeed = 50;
    [SerializeField]
    [Tooltip("-1 for no tracer. Otherwise, one tracer every tracerInterval shots.")]
    protected int tracerInterval = 3;
    protected int tracerCounter = 0;

[FormerlySerializedAs("casingPoint")]
    [SerializeField]
    private Transform _casingPoint;
[FormerlySerializedAs("casingRandomness")]
    [SerializeField]
    private float _casingRandomness = 0.1f;
[FormerlySerializedAs("casingPrefab")]
    [SerializeField]
    private GameObject _casingPrefab;
[FormerlySerializedAs("casingSpeed")]
    [SerializeField]
    private float _casingSpeed = 5;

    private double _sqrClosestDistance = double.MaxValue;
    private double _fastestClosing = double.MinValue;
    private RadarTarget _bestOffTarget = null;
    private RadarTarget _bestDefTarget = null;
    public RadarTarget CurrentTarget {get; private set;}
    public int turnIndex;

    [Header("Targeting")]
[FormerlySerializedAs("accelerationHeuristic")]
    [SerializeField]
    [Range(0, 1)]
    [Tooltip("0=only use velocity to estimate target arrival time, 1=acceleration dominant estimate of arrival time")]
    private float _accelerationHeuristic = 0.5f;
[FormerlySerializedAs("explosiveTag")]
    [SerializeField]
    private string _explosiveTag;

    public float explosionRadius = 20f;

    [HideInInspector]
    public Vector3 aimDirection;
    public bool WantsToShoot {get; private set;} = false;
    private bool _obstructed = false;

    public GameObject UIModel;

    [Header("Destruction")]
[FormerlySerializedAs("damagedThreshold")]
    [SerializeField]
    [Tooltip("Percent of health lost before enabling damaged particles.")]
    private float _damagedThreshold = 0.5f;
[FormerlySerializedAs("damagedParticles")]
    [SerializeField]
    private ParticleSystem _damagedParticles;
[FormerlySerializedAs("aliveGameObject")]
    [SerializeField]
    private GameObject _aliveGameObject;
[FormerlySerializedAs("destroyedGameObject")]
    [SerializeField]
    private GameObject _destroyedGameObject;

    private List<Collider> _ignoreColliders = new List<Collider>();

[FormerlySerializedAs("test")]
    [SerializeField]
    private bool _logError;
    private Queue<KeyValuePair<float, Vector3d>> predictions = new Queue<KeyValuePair<float, Vector3d>>();

[FormerlySerializedAs("overrideShoot")]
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
        SetCurrentAmmo(_maxAmmo);
        _invSyncRate = 1f / _ammoSyncRate;
    }

    private void OnDestroy()
    {
        if (!_isOwnerOrOffline)
            return;
        turretSystem.StartTargetSearch -= ResetTargetSearch;
        turretSystem.CheckTarget -= CheckTarget;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsOwner)
            return;
        turretSystem.StartTargetSearch += ResetTargetSearch;
        turretSystem.CheckTarget += CheckTarget;
    }

    private void Update()
    {
        if (!_active || !_ship.isStarted || !_isOwnerOrOffline || !_logError)
            return;
        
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
            return;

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
            Vector3d realFirePoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(firePoint.position);
            Vector3d realTargetPos = CurrentTarget.scaledRigidbody.scaledTransform.realPosition;
            Vector3d relativePosition = realTargetPos - realFirePoint;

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
            Vector3d simulatedVelocity = _ship.scaledRigidbody.velocity + direction * projectileSpeed;
            Vector3d simulatedPos = realFirePoint + simulatedVelocity * bulletTime + 0.5 * bulletTime * bulletTime * projectileAcceleration;
            aimDirection = direction.ToVector3();

            var prediction = new KeyValuePair<float, Vector3d>(Time.time + (float)bulletTime, simulatedPos);
            predictions.Enqueue(prediction);

            if (_isOwnerOrOffline && !WantsToShoot && !turretSystem.manualControl && (aimDirection - firePoint.forward).sqrMagnitude < _maxShootDelta * _maxShootDelta)
                SetShootDesire(true);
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
            TryFire();
        }
        else if (IsServerInitialized)
        {
            // Server
            TryFire();
            if (_syncTimer > _invSyncRate)
            {
                _syncTimer = 0f;
                if (_lastAmmo != _ammo)
                {
                    SetAmmoCountTargetRpc(Owner, _ammo);
                    _lastAmmo = _ammo;
                }
            }
            _syncTimer += Time.fixedDeltaTime;
        }
        else
        {
            // Observer
            TryFire();
        }
    }

    [ServerRpc]
    private void ServerReceiveTarget(int objectId, Channel channel = Channel.Unreliable)
    {
        if (objectId == -1)
        {
            CurrentTarget = null;
            ObserversReceiveTarget(-1);
            return;
        }
        if (!ClientManager.Objects.Spawned.TryGetValue(objectId, out var networkObject))
        {
            Debug.LogError(GameLog.NetworkObjectNotFound(this, "ServerReceiveTarget", objectId));
            return;
        }
        if (!networkObject.TryGetComponent<RadarTarget>(out var radarTarget))
        {
            Debug.LogError(GameLog.ComponentNotFound(this, "ServerReceiveTarget", networkObject, "RadarTarget"));
            return;
        }
        CurrentTarget = radarTarget;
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
            else
            {
                ServerReceiveTarget(radarTarget.NetworkObject.ObjectId);
            }
        }
    }

    private void TryFire()
    {
        if (WantsToShoot && CanShoot() && turretSystem.RequestToShoot(turnIndex))
        {
            if (IsOffline || IsServerInitialized)
            {
                FireRealBullet();
            }
            else
            {
                FireVisualBullet();
            }
            _fireTimer = 0f;
        }
    }

    public bool CanShoot()
    {
        return _active && !_obstructed && _ammo > 0 && _fireTimer > _fireRate;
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
            return;
        if (!target.passivelyDetected && !target.activelyDetected)
            return;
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

            double estimatedClosingTime = distance / (incomingVelocity + _accelerationHeuristic * incomingAcceleration * distance);
            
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
    private void SetShootServerRpc(bool shoot)
    {
        WantsToShoot = shoot;
        if (WantsToShoot)
        {
            // Need to update _obstructed bool on server
            GetRaycastHit(out _);
        }
    }

    [TargetRpc]
    private void SetAmmoCountTargetRpc(NetworkConnection conn, int ammo)
    {
        _ammo = ammo;
        OnAmmoChanged?.Invoke(_ammo);
    }

    public void SetShootDesire(bool shoot)
    {
        if (!_isOwnerOrOffline)
            return;
        if (WantsToShoot == shoot)
            return;
        WantsToShoot = shoot;
        if (WantsToShoot)
            GetRaycastHit(out _); // Update _obstructed
        if (IsOwner)
            SetShootServerRpc(shoot);
        OnWantsToShootChanged?.Invoke();
    }

    /// <summary>
    /// Shoot a bullet purely for visual effect. This is for non-server clients to maintain server authority for physics.
    /// </summary>
    private void FireVisualBullet()
    {
        Vector3d realBulletPoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(firePoint.position);
        // Retarded hack needed to prevent ScaledTransform from running Awake() and overriding transform.position with a zero Vector realPosition
        firePoint.gameObject.SetActive(false);
        ScaledRigidbody projectileRB = Instantiate(projectilePrefab, firePoint.position, firePoint.rotation, firePoint).GetComponent<ScaledRigidbody>();
        ScaledTransform projectileScaledTransform = projectileRB.GetComponent<ScaledTransform>();
        projectileScaledTransform.realPosition = realBulletPoint;
        
        firePoint.gameObject.SetActive(true);
        projectileRB.transform.SetParent(null);
        // These methods need ScaledRigidbody to be initialized, so we call Awake() by setting it _active before calling these
        projectileRB.velocity = _ship.scaledRigidbody.velocity + (firePoint.forward * projectileSpeed).ToVector3d();
        projectileRB.DestroyScaledColliders(); // Server takes authority over simulating physics

        Collider projectileCollider = projectileRB.GetComponent<Collider>();
        foreach(Collider collider in _ignoreColliders)
        {
            Physics.IgnoreCollision(projectileCollider, collider, true);
        }
        
        if (projectileRB.TryGetComponent<TrailRenderer>(out var trailRenderer))
        {
            if (tracerInterval == -1 || tracerCounter < tracerInterval)
            {
                trailRenderer.enabled = false;
                tracerCounter++;
            }
            else
            {
                trailRenderer.enabled = true;
                tracerCounter = 0;
            }
        }

        if (_ship.scaledRigidbody.scaledTransform.visible && _shootParticles != null)
        {
            Instantiate(_shootParticles, firePoint.position, firePoint.rotation, transform).GetComponent<ScaledRigidbody>();
        }

        if (_casingPoint != null && _casingPrefab != null)
        {
            Vector3d realCasingPoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(_casingPoint.position);
            ScaledRigidbody casingRigidbody = Instantiate(_casingPrefab, _casingPoint.position, _casingPoint.rotation).GetComponent<ScaledRigidbody>();
            casingRigidbody.scaledTransform.realPosition = realCasingPoint;
            casingRigidbody.angularVelocity = Random.insideUnitSphere * _casingRandomness;
            casingRigidbody.velocity = _ship.scaledRigidbody.velocity + ((_casingPoint.up + Random.insideUnitSphere * _casingRandomness) * _casingSpeed).ToVector3d();
        }
    }

    private void FireRealBullet()
    {
        _ammo--;
        Vector3d realBulletPoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(firePoint.position);
        // Retarded hack needed to prevent ScaledTransform from running Awake() and overriding transform.position with a zero Vector realPosition
        firePoint.gameObject.SetActive(false);
        ScaledRigidbody projectileRB = Instantiate(projectilePrefab, firePoint.position, firePoint.rotation, firePoint).GetComponent<ScaledRigidbody>();
        ScaledTransform projectileScaledTransform = projectileRB.GetComponent<ScaledTransform>();
        projectileScaledTransform.realPosition = realBulletPoint;

        firePoint.gameObject.SetActive(true);
        projectileRB.transform.SetParent(null);
        // These methods need ScaledRigidbody to be initialized, so we call Awake() by setting it _active before calling these
        projectileRB.velocity = _ship.scaledRigidbody.velocity + (firePoint.forward * projectileSpeed).ToVector3d();
        projectileRB.IgnoreScaledRigidbody(_ship.scaledRigidbody, true);

        Collider projectileCollider = projectileRB.GetComponent<Collider>();
        foreach(Collider collider in _ignoreColliders)
        {
            Physics.IgnoreCollision(projectileCollider, collider, true);
        }

        if (projectileRB.TryGetComponent<TrailRenderer>(out var trailRenderer))
        {
            if (tracerCounter >= tracerInterval)
            {
                trailRenderer.enabled = true;
                tracerCounter = 0;
            }
            else
            {
                trailRenderer.enabled = false;
                tracerCounter++;
            }
        }

        if (_ship.scaledRigidbody.scaledTransform.visible && _shootParticles != null)
        {
            Instantiate(_shootParticles, firePoint.position, firePoint.rotation, transform).GetComponent<ScaledRigidbody>();
        }

        if (_casingPoint != null && _casingPrefab != null)
        {
            Vector3d realCasingPoint = _ship.scaledRigidbody.scaledTransform.TransformRenderPoint(_casingPoint.position);
            ScaledRigidbody casingRigidbody = Instantiate(_casingPrefab, _casingPoint.position, _casingPoint.rotation).GetComponent<ScaledRigidbody>();
            casingRigidbody.scaledTransform.realPosition = realCasingPoint;
            casingRigidbody.angularVelocity = Random.insideUnitSphere * _casingRandomness;
            casingRigidbody.velocity = _ship.scaledRigidbody.velocity + ((_casingPoint.up + Random.insideUnitSphere * _casingRandomness) * _casingSpeed).ToVector3d();
        }

        if (_isOwnerOrOffline)
        {
            OnAmmoChanged?.Invoke(_ammo);
        }
        else if (IsServerInitialized)
        {
            // Synchronize _ammo count with owner
            SetAmmoCountTargetRpc(Owner, _ammo);
        }
    }

    public bool GetRaycastHit(out RaycastHit hit)
    {
        bool gotHit = Physics.Raycast(_origin.position, _origin.forward, out hit, Mathf.Infinity, ~ignoreLayers, QueryTriggerInteraction.Ignore);
        _obstructed = gotHit && hit.transform == _ship.transform;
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
        _ammo = Mathf.Clamp(value, 0, _maxAmmo);
    }

    public int GetMaxAmmo()
    {
        return _maxAmmo;
    }

    [ServerRpc]
    private void ServerReceiveActive(bool active)
    {
        _active = active;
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
            ServerReceiveActive(active);
        _active = active;
        OnActiveChanged?.Invoke();
    }

    public bool GetActive()
    {
        return _active;
    }

    public void SetActiveSilent(bool active)
    {
        this._active = active;
    }
}