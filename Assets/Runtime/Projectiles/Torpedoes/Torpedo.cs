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
    [SerializeField]
    private float _targetEmissionRadius = 2000;
    [SerializeField]
    private float _idleEmissionRadius = 250;
    [SerializeField]
    private CapsuleCollider _collider;
    [SerializeField]
    private ScaledCollider _detonateTrigger;
    [SerializeField]
    private float _engineForce = 10000f;
    [SerializeField]
    private float _thrusterForce = 100f;
    [SerializeField]
    private float _proportionalGain = 16.0f;
    [SerializeField]
    private float _integralGain = 0.0f;
    [SerializeField]
    private float _derivativeGain = 4.0f;
    [SerializeField]
    private GameObject _rocketTrail;
    [SerializeField]
    [Tooltip("Collisions with a relative speed above this will detonate the torpedo.")]
    private float _collideSpeedThreshold = 100f;
    [SerializeField]
    [Tooltip("Triggers with a relative speed above this will detonate the torpedo.")]
    private float _triggerSpeedThreshold = 100f;
    [SerializeField]
    private GameObject _explosionPrefab;
    [SerializeField]
    private float _explosionRadius = 15f;
    [SerializeField]
    private float _explosionForce = 100f;
    [SerializeField]
    private float _minDamage = 25f;
    [SerializeField]
    private float _maxDamage = 75f;
    [SerializeField]
    private LayerMask _ignoreLayers;
    [SerializeField]
    private RadarTarget _target;
    [SerializeField]
    private float _navigationConstant = 4f;
    [SerializeField]
    private float _thrusterTorque;

    private ScaledRigidbody _scaledRigidbody;
    private RadarTarget _thisRadarTarget;
    private float _engineAcceleration;
    private PIDController _xPID;
    private PIDController _yPID;
    private PIDController _zPID;
    private bool _canThrust;
    private bool _detonating;
    private bool _detonationScheduled;
    private Radar _alertedRadar;
    private ScaledRigidbody _launchBody;
    private Collider[] _launchColliders;
    private bool _IsServerOrOffline => IsServerInitialized || IsOffline;

    private void Awake()
    {
        _scaledRigidbody = GetComponent<ScaledRigidbody>();
        _thisRadarTarget = GetComponent<RadarTarget>();
        _thrusterTorque = _collider.height * _thrusterForce;
        _engineAcceleration = (float)(_engineForce / _scaledRigidbody.mass);
        _scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
        _scaledRigidbody.OnScaledTriggerEnter += OnScaledTrigger;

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
        if (_alertedRadar != null)
        {
            _alertedRadar.IncrementMissileLock(-1);
        }

        ReleaseLaunchCollisions();
    }

    public override void OnStartClient()
    {
        base.OnStartClient();
        if (!IsServerInitialized)
        {
            _scaledRigidbody.EnableScaledColliders(false);
            _scaledRigidbody.attachedRigidbody.detectCollisions = false;
        }
    }

    private void FixedUpdate()
    {
        if (!_IsServerOrOffline || _detonating)
        {
            return;
        }

        if (!_active || _target == null || _target.scaledRigidbody == null)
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
        if (!double.IsFinite(sqrDistance) || sqrDistance <= 0.0001)
        {
            return;
        }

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
        Vector3d desiredAcceleration = (targetDir * _engineAcceleration) + pnAcceleration + brakeAcceleration;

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

            Vector3 localForce = float.IsFinite(scale) ? localDesiredForce * scale : Vector3.zero;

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
        {
            _rocketTrail.SetActive(_active);
        }
    }

    private void SetRocketTrailActive(bool _active)
    {
        if (_rocketTrail.activeSelf != _active)
        {
            _rocketTrail.SetActive(_active);
            if (IsServerInitialized)
            {
                SetRocketTrailActiveObserversRpc(_active);
            }
        }
    }

    public void Activate(RadarTarget target, float delay, ScaledRigidbody parentRB, Collider[] parentColliders)
    {
        if (!_IsServerOrOffline || _active || !float.IsFinite(delay) || delay < 0f)
        {
            return;
        }

        _target = target;
        StartCoroutine(ActivateRoutine(delay, parentRB, parentColliders));
    }

    private IEnumerator ActivateRoutine(float delay, ScaledRigidbody parentRB, Collider[] parentColliders)
    {
        _launchBody = parentRB;
        _launchColliders = parentColliders;
        if (parentColliders != null)
        {
            foreach (Collider parentCollider in parentColliders)
            {
                if (parentCollider != null)
                {
                    Physics.IgnoreCollision(parentCollider, _collider, true);
                }
            }
        }
        if (parentRB != null)
        {
            parentRB.IgnoreScaledRigidbody(_scaledRigidbody, true);
        }

        _active = true;
        yield return new WaitForSeconds(delay);
        ReleaseLaunchCollisions();
        _canThrust = true;
        UpdateTargetEmission();
        _thisRadarTarget.SetEmissionActive(true);
    }

    private void ReleaseLaunchCollisions()
    {
        if (_launchColliders != null)
        {
            foreach (Collider parentCollider in _launchColliders)
            {
                if (parentCollider != null && _collider != null)
                {
                    Physics.IgnoreCollision(parentCollider, _collider, false);
                }
            }
            _launchColliders = null;
        }
        if (_launchBody != null && _scaledRigidbody != null)
        {
            _launchBody.IgnoreScaledRigidbody(_scaledRigidbody, false);
        }

        _launchBody = null;
    }

    public void SetTarget(RadarTarget target)
    {
        if (!_IsServerOrOffline || _detonating || target == _target || target == _thisRadarTarget)
        {
            return;
        }

        _target = target;
        if (_canThrust)
        {
            UpdateTargetEmission();
        }
    }

    private void UpdateTargetEmission()
    {
        _thisRadarTarget.SetEmissionTriggerRadius(_target == null ? _idleEmissionRadius : _targetEmissionRadius);
        Radar targetRadar = _thisRadarTarget.alertWhenTargeting && _target != null ? _target.attachedRadar : null;
        SetAlertedRadar(targetRadar);
    }

    private void SetAlertedRadar(Radar radar)
    {
        if (_alertedRadar == radar)
        {
            return;
        }

        if (_alertedRadar != null)
        {
            _alertedRadar.IncrementMissileLock(-1);
        }

        _alertedRadar = radar;
        if (_alertedRadar != null)
        {
            _alertedRadar.IncrementMissileLock(1);
        }
    }

    private float CalculateDamage(float sqrDistance)
    {
        // y = -(maxHeight / intercept^2) * x^2 + maxHeight + minHeight;
        return Mathf.Max((-(_maxDamage / (_explosionRadius * _explosionRadius)) * sqrDistance) + _maxDamage + _minDamage, 0f);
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
        {
            return;
        }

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
        if (!_IsServerOrOffline || _detonating)
        {
            return;
        }

        _detonating = true;
        SetAlertedRadar(null);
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

        if (float.IsFinite(_explosionRadius) && _explosionRadius > 0f && ScaledSpacePhysics.Instance != null)
        {
            ApplyExplosion(explosionPoint, collidedRB);
        }

        if (!IsOffline)
        {
            ServerManager.Despawn(NetworkObject);
        }

        Destroy(gameObject);
    }

    private void ApplyExplosion(Vector3d explosionPoint, ScaledRigidbody collidedRB)
    {
        Dictionary<ScaledRigidbody, double> closestHits = new();
        foreach (ScaledCollider collider in ScaledSpacePhysics.Instance.GetOverlapSphere(explosionPoint, _explosionRadius, ~_ignoreLayers, true))
        {
            ScaledRigidbody body = collider.scaledRigidbody;
            if (body == null || body == _scaledRigidbody)
            {
                continue;
            }

            Ship ship = body.GetComponentInParent<Ship>();
            if (ship != null)
            {
                body = ship.scaledRigidbody;
            }

            double centerDistance = (collider.GetRealCenter() - explosionPoint).magnitude;
            double distance = Math.Max(0.0, centerDistance - collider.GetRadius());
            if (!double.IsFinite(distance))
            {
                continue;
            }

            if (!closestHits.TryGetValue(body, out double currentDistance) || distance < currentDistance)
            {
                closestHits[body] = distance;
            }
        }

        foreach (KeyValuePair<ScaledRigidbody, double> hit in closestHits)
        {
            ScaledRigidbody body = hit.Key;
            double distance = hit.Value;
            if (body.TryGetComponent(out Torpedo torpedo))
            {
                torpedo.DelayedDetonate(collidedRB, 0.125f * (float)(distance / _explosionRadius));
            }
            else if (body.CompareTag("Projectile"))
            {
                Destroy(body.gameObject);
            }
            else
            {
                float damage = CalculateDamage((float)(distance * distance));
                Ship.ApplyImpact(body.transform, damage, explosionPoint, true);
                body.AddExplosionForce(_explosionForce, explosionPoint, _explosionRadius, 0f, ForceMode.Impulse);
            }
        }
    }

    private IEnumerator DetonateDelayRoutine(ScaledRigidbody collidedRB, float delay)
    {
        yield return new WaitForSeconds(delay);
        Detonate(collidedRB);
    }

    public void DelayedDetonate(ScaledRigidbody collidedRB, float delay)
    {
        if (!_IsServerOrOffline || _detonating || _detonationScheduled || !float.IsFinite(delay) || delay < 0f)
        {
            return;
        }

        _detonationScheduled = true;
        StartCoroutine(DetonateDelayRoutine(collidedRB, delay));
    }

    private void ResolveContact(ScaledRigidbody otherBody, Vector3d relativeVelocity, bool proximity)
    {
        if (!_IsServerOrOffline || !_active || _detonating)
        {
            return;
        }

        bool isTarget = otherBody != null && _target != null && otherBody == _target.scaledRigidbody;
        double speedSquared = relativeVelocity.sqrMagnitude;
        if (!double.IsFinite(speedSquared))
        {
            return;
        }

        bool shouldDetonate = proximity
            ? isTarget && speedSquared > _triggerSpeedThreshold * _triggerSpeedThreshold
            : isTarget || speedSquared > _collideSpeedThreshold * _collideSpeedThreshold;
        if (shouldDetonate)
        {
            Detonate(otherBody);
        }
    }

    private void OnScaledCollide(ScaledSpacePhysics.CollisionInfo collisionInfo)
    {
        ScaledRigidbody otherBody = collisionInfo.colliderB != null ? collisionInfo.colliderB.scaledRigidbody : null;
        Vector3d otherVelocity = otherBody != null ? otherBody.velocity : Vector3d.zero;
        ResolveContact(otherBody, _scaledRigidbody.velocity - otherVelocity, false);
    }

    private void OnScaledTrigger(ScaledCollider source, ScaledCollider other)
    {
        if (source != _detonateTrigger || other.isTrigger || other.scaledRigidbody == null)
        {
            return;
        }

        ResolveContact(other.scaledRigidbody, _scaledRigidbody.velocity - other.scaledRigidbody.velocity, true);
    }

    private void OnCollisionEnter(Collision collision)
    {
        ScaledRigidbody otherBody = collision.collider.GetComponentInParent<ScaledRigidbody>();
        Vector3d relativeVelocity = otherBody != null
            ? _scaledRigidbody.velocity - otherBody.velocity
            : collision.relativeVelocity.ToVector3d();
        ResolveContact(otherBody, relativeVelocity, false);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (!_scaledRigidbody.scaledTransform.UsesLocalPhysicsFrame || other.isTrigger)
        {
            return;
        }

        ScaledRigidbody otherBody = other.GetComponentInParent<ScaledRigidbody>();
        if (otherBody != null)
        {
            ResolveContact(otherBody, _scaledRigidbody.velocity - otherBody.velocity, true);
        }
    }
}
