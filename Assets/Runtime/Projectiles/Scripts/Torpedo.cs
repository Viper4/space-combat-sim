using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;
using FishNet.Object;

[RequireComponent(typeof(ScaledRigidbody), typeof(RadarTarget))]
public class Torpedo : NetworkBehaviour
{
    [Header("Torpedo")]
    [SerializeField]
    private bool _launchOnAwake;
    private bool _active;
[FormerlySerializedAs("targetEmissionRadius")]
    [SerializeField]
    private float _targetEmissionRadius = 2000;
[FormerlySerializedAs("idleEmissionRadius")]
    [SerializeField]
    private float _idleEmissionRadius = 250;
[FormerlySerializedAs("collider")]
    [SerializeField]
    private CapsuleCollider _collider;
[FormerlySerializedAs("detonateTrigger")]
    [SerializeField]
    private ScaledCollider _detonateTrigger;
[FormerlySerializedAs("engineForce")]
    [SerializeField]
    private float _engineForce = 10000f;
[FormerlySerializedAs("thrusterForce")]
    [SerializeField]
    private float _thrusterForce = 100f;
[FormerlySerializedAs("proportionalGain")]
    [SerializeField]
    private float _proportionalGain = 16.0f;
[FormerlySerializedAs("integralGain")]
    [SerializeField]
    private float _integralGain = 0.0f;
[FormerlySerializedAs("derivativeGain")]
    [SerializeField]
    private float _derivativeGain = 4.0f;
[FormerlySerializedAs("rocketTrail")]
    [SerializeField]
    private GameObject _rocketTrail;
[FormerlySerializedAs("collideSpeedThreshold")]
    [SerializeField]
    [Tooltip("Collisions with a relative speed above this will detonate the torpedo.")]
    private float _collideSpeedThreshold = 100f;
[FormerlySerializedAs("triggerSpeedThreshold")]
    [SerializeField]
    [Tooltip("Triggers with a relative speed above this will detonate the torpedo.")]
    private float _triggerSpeedThreshold = 100f;
[FormerlySerializedAs("explosionPrefab")]
    [SerializeField]
    private GameObject _explosionPrefab;
[FormerlySerializedAs("explosionRadius")]
    [SerializeField]
    private float _explosionRadius = 15f;
[FormerlySerializedAs("explosionForce")]
    [SerializeField]
    private float _explosionForce = 100f;
[FormerlySerializedAs("minDamage")]
    [SerializeField]
    private float _minDamage = 25f;
[FormerlySerializedAs("maxDamage")]
    [SerializeField]
    private float _maxDamage = 75f;
[FormerlySerializedAs("ignoreLayers")]
    [SerializeField]
    private LayerMask _ignoreLayers;
[FormerlySerializedAs("target")]
    [SerializeField]
    private RadarTarget _target;
[FormerlySerializedAs("navigationConstant")]
    [SerializeField]
    private float _navigationConstant = 4f;
[FormerlySerializedAs("thrusterTorque")]
    [SerializeField]
    private float _thrusterTorque;

    private ScaledRigidbody _scaledRigidbody;
    private RadarTarget _thisRadarTarget;
    private float _engineAcceleration;
    private PIDController _xPID;
    private PIDController _yPID;
    private PIDController _zPID;
    private bool _canThrust;
    // Need to use this to prevent stack overflows
    private bool _detonating = false;
    private bool _IsServerOrOffline => IsServerInitialized || IsOffline;

    private void Awake()
    {
        _scaledRigidbody = GetComponent<ScaledRigidbody>();
        _thisRadarTarget = GetComponent<RadarTarget>();
        _thrusterTorque = _collider.height * _thrusterForce;
        _engineAcceleration = (float)(_engineForce / _scaledRigidbody.mass);
        if (IsOffline)
        {
            _scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
            _scaledRigidbody.OnScaledTriggerEnter += OnScaledTrigger;
        }

        _xPID = new PIDController(_proportionalGain, _integralGain, _derivativeGain);
        _yPID = new PIDController(_proportionalGain, _integralGain, _derivativeGain);
        _zPID = new PIDController(_proportionalGain, _integralGain, _derivativeGain);

        if (_launchOnAwake && _target != null)
        {
            Activate(_target, 0.1f, null, null);
        }
    }

    private void OnDestroy()
    {
        _scaledRigidbody.OnScaledCollisionEnter -= OnScaledCollide;
        _scaledRigidbody.OnScaledTriggerEnter -= OnScaledTrigger;
    }

    public override void OnStartServer()
    {
        base.OnStartServer();
        
        _scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
        _scaledRigidbody.OnScaledTriggerEnter += OnScaledTrigger;
    }

    private void FixedUpdate()
    {
        if (!_active || _target == null)
        {
            SetRocketTrailActive(false);
            return;
        }

        Vector3d targetVelocity = _target.scaledRigidbody.velocity;
        Vector3d torpedoVelocity = _scaledRigidbody.velocity;
        Vector3d realTargetPosition = _target.scaledRigidbody.scaledTransform.realPosition;
        Vector3d realTorpedoPosition = _scaledRigidbody.scaledTransform.realPosition;

        Vector3d relativePosition = realTargetPosition - realTorpedoPosition;
        Vector3d relativeVelocity = targetVelocity - torpedoVelocity;
        double sqrDistance = relativePosition.sqrMagnitude;
        Vector3d targetDir = relativePosition / Math.Sqrt(sqrDistance);

        // Proportional Navigation Guidance to steer torpedo: a = cross(NV_r, omega)
        // omega = cross(R, V_r) / dot(R, R)
        // R = relative position
        Vector3d rotationVector = Vector3d.Cross(relativePosition, relativeVelocity) / sqrDistance;
        Vector3d pnAcceleration = Vector3d.Cross(_navigationConstant * relativeVelocity, rotationVector);

        // How perpendicular is the torpedo's velocity to the _target direction?
        // 0 = heading straight at _target, 1 = fully sideways (orbiting)
        Vector3d velocityDir = torpedoVelocity.normalized;
        double perpendicularFactor = 1.0 - Math.Abs(Vector3d.Dot(velocityDir, targetDir));

        // Blend a braking force into the acceleration, scaled by how sideways we are
        Vector3d brakeAcceleration = -velocityDir * _engineAcceleration * perpendicularFactor;
        Vector3d desiredAcceleration = targetDir * _engineAcceleration + pnAcceleration + brakeAcceleration;

        Vector3d desiredForce = desiredAcceleration * _scaledRigidbody.mass;
        if (_canThrust)
        {
            Vector3 localDesiredForce = transform.InverseTransformDirection(desiredForce.ToVector3());
        
            // Find maximum force in desiredForce direction while maintaining thrust limits
            float scale = float.PositiveInfinity;

            // X thruster
            float xMagnitude = Mathf.Abs(localDesiredForce.x);
            if (xMagnitude > 0f)
            {
                scale = Mathf.Min(scale, _thrusterForce / xMagnitude);
            }

            // Y thruster
            float yMagnitude = Mathf.Abs(localDesiredForce.y);
            if (yMagnitude > 0f)
            {
                scale = Mathf.Min(scale, _thrusterForce / yMagnitude);
            }

            // Z engine/thruster
            float zLimit = localDesiredForce.z >= 0f ? _engineForce : _thrusterForce;

            float zMagnitude = Mathf.Abs(localDesiredForce.z);
            if (zMagnitude > 0f)
            {
                scale = Mathf.Min(scale, zLimit / zMagnitude);
            }

            Vector3 localForce = localDesiredForce * scale;

            _scaledRigidbody.AddRelativeForce(localForce.ToVector3d(), ForceMode.Force);

            // Z axis stays the same — per-axis clamping is correct here
            if (localForce.z >= 0.0f)
            {
                SetRocketTrailActive(true);
                float trailScale = localForce.z / _engineForce;
                _rocketTrail.transform.localScale = Vector3.one * trailScale;
            }
            else
            {
                SetRocketTrailActive(false);
            }
        }
        else
        {
            SetRocketTrailActive(false);
        }

        // Rotate torpedo to align with desired force
        if (desiredForce.sqrMagnitude > 0.0001)
        {
            Vector3 desiredForward = desiredForce.normalized.ToVector3();

            Debug.DrawRay(transform.position, desiredForce.ToVector3(), Color.green);
            
            Vector3 worldRotationError = Vector3.Cross(transform.forward, desiredForward);

            Vector3 torque = new Vector3(
                _xPID.GetOutput(worldRotationError.x, _scaledRigidbody.angularVelocity.x, Time.fixedDeltaTime),
                _yPID.GetOutput(worldRotationError.y, _scaledRigidbody.angularVelocity.y, Time.fixedDeltaTime),
                _zPID.GetOutput(worldRotationError.z, _scaledRigidbody.angularVelocity.z, Time.fixedDeltaTime)
            );

            torque = Vector3.ClampMagnitude(torque, _thrusterTorque);

            _scaledRigidbody.AddTorque(torque, ForceMode.Force);
        }
    }

    [ObserversRpc(ExcludeServer = true, BufferLast = true)]
    private void SetRocketTrailActiveObserversRpc(bool _active)
    {
        if (_rocketTrail.activeSelf != _active)
            _rocketTrail.SetActive(_active);
    }

    private void SetRocketTrailActive(bool _active)
    {
        if(_rocketTrail.activeSelf != _active)
        {
            _rocketTrail.SetActive(_active);
            if (IsServerInitialized)
                SetRocketTrailActiveObserversRpc(_active);
        }
    }

    public void Activate(RadarTarget _target, float delay, ScaledRigidbody parentRB, Collider[] parentColliders)
    {
        if (!_IsServerOrOffline)
            return;
        this._target = _target;
        StartCoroutine(ActivateRoutine(delay, parentRB, parentColliders));
    }

    private IEnumerator ActivateRoutine(float delay, ScaledRigidbody parentRB, Collider[] parentColliders)
    {
        if (parentColliders != null)
        {
            foreach (Collider parentCollider in parentColliders)
                Physics.IgnoreCollision(parentCollider, _collider, true);
        }
        if (parentRB != null)
            parentRB.IgnoreScaledRigidbody(_scaledRigidbody, true);
        _active = true;
        yield return new WaitForSeconds(delay);
        if (parentColliders != null)
        {
            foreach (Collider parentCollider in parentColliders)
                Physics.IgnoreCollision(parentCollider, _collider, false);
        }
        if (parentRB != null)
            parentRB.IgnoreScaledRigidbody(_scaledRigidbody, false);
        _canThrust = true;
        if (_target == null)
        {
            _thisRadarTarget.SetEmissionTriggerRadius(_idleEmissionRadius);
        }
        else
        {
            _thisRadarTarget.SetEmissionTriggerRadius(_targetEmissionRadius);
            if (_thisRadarTarget.alertWhenTargeting && _target.attachedRadar != null)
                _target.attachedRadar.IncrementMissileLock(1);
        }
        _thisRadarTarget.SetEmissionActive(true);
    }

    public void SetTarget(RadarTarget newTarget)
    {
        if (!_IsServerOrOffline)
            return;
        if (_thisRadarTarget.alertWhenTargeting && _target != null && _target.attachedRadar != null)
            _target.attachedRadar.IncrementMissileLock(-1);
        _target = newTarget;
        if (_target == null)
        {
            _thisRadarTarget.SetEmissionTriggerRadius(_idleEmissionRadius);
        }
        else
        {
            _thisRadarTarget.SetEmissionTriggerRadius(_targetEmissionRadius);
            
            if (_thisRadarTarget.alertWhenTargeting && _target.attachedRadar != null)
                _target.attachedRadar.IncrementMissileLock(1);
        }

        if (_target == _thisRadarTarget)
        {
            Debug.Log(GameLog.ObjectLog(this, "Self destruct detonate."));
            Detonate(null);
        }
    }

    private float CalculateDamage(float sqrDistance)
    {
        // y = -(maxHeight / intercept^2) * x^2 + maxHeight + minHeight;
        return Mathf.Max(-(_maxDamage / (_explosionRadius * _explosionRadius)) * sqrDistance + _maxDamage + _minDamage, 0f);
    }

    private void InstantiateExplosion(Vector3d position, Vector3d hitVelocity, double hitMass)
    {
        ScaledTransform explosion = Instantiate(_explosionPrefab, transform.position, transform.rotation).GetComponent<ScaledTransform>();
        if (explosion.TryGetComponent<ScaledRigidbody>(out var explosionRB))
        {
            explosionRB.velocity = Vector3d.Lerp(hitVelocity, _scaledRigidbody.velocity, _scaledRigidbody.mass / (_scaledRigidbody.mass + hitMass));
        }
        explosion.realPosition = position;
        if (_scaledRigidbody.scaledTransform.inScaledSpace && explosion.TryGetComponent<AudioSource>(out var explosionAudio))
        {
            explosionAudio.enabled = false;
        }
    }

    [ObserversRpc(ExcludeServer = true)]
    private void DetonateObserversRpc(Vector3d position, int hitNetId)
    {
        if (_detonating)
            return;
        _detonating = true;
        Vector3d hitVelocity = Vector3d.zero;
        double hitMass = 0.0;
        if (hitNetId != -1)
        {
            if (ClientManager.Objects.Spawned.TryGetValue(hitNetId, out var networkObject))
            {
                if (networkObject.TryGetComponent<ScaledRigidbody>(out var hitRB))
                {
                    hitVelocity = hitRB.velocity;
                    hitMass = hitRB.mass;
                }
                else
                {
                    Debug.LogWarning(GameLog.ComponentNotFound(this, "DetonateObserversRpc", networkObject, "ScaledRigidbody"));
                }
            }
            else
            {
                Debug.LogWarning(GameLog.NetworkObjectNotFound(this, "DetonateObserversRpc", hitNetId));
            }
        }
        InstantiateExplosion(position, hitVelocity, hitMass);
    }

    public void Detonate(ScaledRigidbody collidedRB)
    {
        if (!_IsServerOrOffline)
            return;
        if (_detonating) // Prevent stack overflow
            return;
        _detonating = true;
        Vector3d hitVelocity = collidedRB == null ? Vector3d.zero : collidedRB.velocity;
        Vector3d explosionPoint = _scaledRigidbody.scaledTransform.realPosition;
        double hitMass = collidedRB == null ? 0.0 : collidedRB.mass;
        if (!IsOffline)
        {
            int hitNetId = -1;
            if (collidedRB != null && collidedRB.TryGetComponent<NetworkObject>(out var hitNetworkObject))
            {
                hitNetId = hitNetworkObject.ObjectId;
            }
            DetonateObserversRpc(explosionPoint, hitNetId);
        }

        InstantiateExplosion(explosionPoint, hitVelocity, hitMass);

        HashSet<Transform> hitTransforms = new HashSet<Transform>();
        List<ScaledCollider> overlapColliders = ScaledSpacePhysics.Instance.GetOverlapSphere(explosionPoint, _explosionRadius, ~_ignoreLayers, true);
        foreach(ScaledCollider collider in overlapColliders)
        {
            ScaledRigidbody otherRB = collider.scaledRigidbody;
            if (otherRB == _scaledRigidbody || hitTransforms.Contains(otherRB.transform))
                continue;
            float damage = CalculateDamage((float)(collider.GetRealCenter() - explosionPoint).sqrMagnitude);
            switch (collider.tag)
            {
                case "Ship":
                    Ship ship = otherRB.GetComponent<Ship>();

                    // Apply damage
                    if (ship.shields != null)
                    {
                        ship.shields.Damage(damage, ship.scaledRigidbody.scaledTransform.TransformRealPoint(_scaledRigidbody.scaledTransform.realPosition));
                    }
                    else
                    {
                        ship.statSystem.Damage(damage);
                    }

                    // Apply force
                    otherRB.AddExplosionForce(_explosionForce, explosionPoint, _explosionRadius, 0, ForceMode.Impulse);
                    break;
                case "Torpedo":
                    Torpedo otherTorpedo = otherRB.GetComponent<Torpedo>();
                    if (otherTorpedo != this)
                    {
                        double distance = (otherTorpedo._scaledRigidbody.scaledTransform.realPosition - _scaledRigidbody.scaledTransform.realPosition).sqrMagnitude;
                        float percent = (float)(distance / (_explosionRadius * _explosionRadius));
                        otherTorpedo.DelayedDetonate(collidedRB, 0.125f * percent);
                    }
                    break;
                case "Shields": // Should work fine for ship shields too
                    // Apply damage
                    otherRB.GetComponent<Shields>().Damage(damage, otherRB.scaledTransform.TransformRealPoint(explosionPoint));

                    // Apply force
                    otherRB.AddExplosionForce(_explosionForce, explosionPoint, _explosionRadius, 0, ForceMode.Impulse);
                    break;
                case "Projectile":
                    // Bullets and projectiles are super lightweight, so just destroy them
                    Destroy(otherRB.gameObject);
                    break;
                default:
                    // Apply damage
                    if (otherRB.TryGetComponent<StatSystem>(out var statSystem))
                        statSystem.Damage(damage);

                    // Apply force
                    otherRB.AddExplosionForce(_explosionForce, explosionPoint, _explosionRadius, 0, ForceMode.Impulse);
                    break;
            }

            hitTransforms.Add(otherRB.transform);
        }

        if (_target != null && _target.attachedRadar != null)
            _target.attachedRadar.IncrementMissileLock(-1);

        if (!IsOffline)
            ServerManager.Despawn(NetworkObject);
        Destroy(gameObject);
    }

    private IEnumerator DetonateDelayRoutine(ScaledRigidbody collidedRB, float delay)
    {
        yield return new WaitForSeconds(delay);
        Detonate(collidedRB);
    }

    public void DelayedDetonate(ScaledRigidbody collidedRB, float delay)
    {
        if (!_IsServerOrOffline)
            return;
        if (_detonating) // Prevent stack overflow
            return;
        Debug.Log(GameLog.ObjectLog(this, "Delayed detonate."));
        StartCoroutine(DetonateDelayRoutine(collidedRB, delay));
    }

    private void OnScaledCollide(ScaledSpacePhysics.CollisionInfo collisionInfo)
    {
        Vector3d velocityA = collisionInfo.colliderA == null ? Vector3d.zero : collisionInfo.colliderA.scaledRigidbody.velocity;
        Vector3d velocityB = collisionInfo.colliderB == null ? Vector3d.zero : collisionInfo.colliderB.scaledRigidbody.velocity;
        Vector3d relativeVelocity = velocityA - velocityB;
        bool isTarget = false;
        if (_target != null)
        {
            isTarget = collisionInfo.colliderB.scaledRigidbody == _target.scaledRigidbody;
        }

        if (isTarget || relativeVelocity.sqrMagnitude > _collideSpeedThreshold * _collideSpeedThreshold)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Scaled collide detonate with {collisionInfo.colliderB.name}."));
            Detonate(collisionInfo.colliderB.scaledRigidbody);
        }
    }

    private void OnScaledTrigger(ScaledCollider source, ScaledCollider other)
    {
        if (_target == null || source.id != _detonateTrigger.id || other.isTrigger)
            return;
        if (other.scaledRigidbody == _target.scaledRigidbody || other.transform == _target.transform)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Scaled trigger detonate with {other.name}."));
            Detonate(other.scaledRigidbody);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        bool rbIsNull = collision.rigidbody == null;
        ScaledRigidbody otherDoubleRB = rbIsNull ? collision.transform.GetComponent<ScaledRigidbody>() : collision.rigidbody.GetComponent<ScaledRigidbody>();
        Vector3d velocityB = Vector3d.zero;
        bool isTarget = false;
        if (_target != null)
        {
            if (otherDoubleRB == null)
            {
                if (!rbIsNull)
                    velocityB = collision.rigidbody.linearVelocity.ToVector3d();
                isTarget = collision.transform == _target.transform;
            }
            else
            {
                velocityB = otherDoubleRB.velocity;
                isTarget = otherDoubleRB == _target.scaledRigidbody;
            }
        }
        
        Vector3d relativeVelocity = _scaledRigidbody.velocity - velocityB;
        if (isTarget || relativeVelocity.sqrMagnitude > _collideSpeedThreshold * _collideSpeedThreshold)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Unity collide detonate with {collision.gameObject.name}."));
            Detonate(otherDoubleRB);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_target == null || _scaledRigidbody.scaledTransform.inScaledSpace || other.isTrigger)
            return;

        if (other.attachedRigidbody == _target.scaledRigidbody.attachedRigidbody || (other.attachedRigidbody.TryGetComponent<RadarTarget>(out var otherTarget) && otherTarget.GetID() == _target.GetID()))
        {
            ScaledRigidbody otherDoubleRB = other.attachedRigidbody.GetComponent<ScaledRigidbody>();
            Vector3d velocityB = otherDoubleRB == null ? other.attachedRigidbody.linearVelocity.ToVector3d() : otherDoubleRB.velocity;
            if ((velocityB - _scaledRigidbody.velocity).sqrMagnitude <= _triggerSpeedThreshold * _triggerSpeedThreshold)
                return;
            Debug.Log(GameLog.ObjectLog(this, $"Unity trigger detonate with {other.name}."));
            Detonate(otherDoubleRB);
        }
    }
}