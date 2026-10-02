using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;

[RequireComponent(typeof(ScaledRigidbody))]
public class TuningTorpedo : MonoBehaviour
{
    public ScaledRigidbody scaledRigidbody;
    private bool _active;
    private bool _canThrust;

    [Header("Torpedo")]
    public bool killOnDetonate;
[FormerlySerializedAs("collider")]
    [SerializeField]
    private CapsuleCollider _collider;
[FormerlySerializedAs("scaledColliders")]
    [SerializeField]
    private ScaledCollider[] _scaledColliders;
[FormerlySerializedAs("detonateTrigger")]
    [SerializeField]
    private ScaledCollider _detonateTrigger;
[FormerlySerializedAs("engineForce")]
    [SerializeField]
    private float _engineForce = 10000f;
[FormerlySerializedAs("thrusterForce")]
    [SerializeField]
    private float _thrusterForce = 100f;

    public float proportionalGain = 16.0f;
    public float integralGain = 0.0f;
    public float derivativeGain = 4.0f;

    private PIDController _xPID;
    private PIDController _yPID;
    private PIDController _zPID;


[FormerlySerializedAs("rocketTrail")]
    [SerializeField]
    private GameObject _rocketTrail;

[FormerlySerializedAs("collideSpeedThreshold")]
    [SerializeField]
    [Tooltip("Collisions with a relative speed above this will detonate the torpedo.")]
    private float _collideSpeedThreshold = 100f;
[FormerlySerializedAs("explosionPrefab")]
    [SerializeField]
    private GameObject _explosionPrefab;
    
    
[FormerlySerializedAs("target")]
    [SerializeField]
    private RadarTarget _target;
    public float navigationConstant = 4f;
[FormerlySerializedAs("thrusterTorque")]
    [SerializeField]
    private float _thrusterTorque;
    private float _engineAcceleration;

    public Action<TuningTorpedo> OnDetonated;

[FormerlySerializedAs("alignmentWeight")]
    [SerializeField]
    private float _alignmentWeight = 1f;
[FormerlySerializedAs("angularSpeedWeight")]
    [SerializeField]
    private float _angularSpeedWeight = 0.1f;
[FormerlySerializedAs("timeWeight")]
    [SerializeField]
    private float _timeWeight = 1f;
[FormerlySerializedAs("detonateReward")]
    [SerializeField]
    private float _detonateReward = 100f;
    public float fitness;
    private float _startTime = -1f;
    private int _numDetonations = 0;

    public Vector3 desiredForward;

    private void Awake()
    {
        scaledRigidbody = GetComponent<ScaledRigidbody>();
        _thrusterTorque = _collider.height * _thrusterForce;
        _engineAcceleration = (float)(_engineForce / scaledRigidbody.mass);
        if (!killOnDetonate)
        {
            StartCoroutine(RemoveCollider(scaledRigidbody.attachedRigidbody.inertiaTensor, scaledRigidbody.attachedRigidbody.inertiaTensorRotation, scaledRigidbody.attachedRigidbody.centerOfMass));
            Destroy(_collider);
            foreach(ScaledCollider scaledCollider in _scaledColliders)
            {
                Destroy(scaledCollider);
            }
        }
        else
        {
            scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
            scaledRigidbody.OnScaledTriggerEnter += OnScaledTrigger;
        }

        _xPID = new PIDController(proportionalGain, integralGain, derivativeGain);
        _yPID = new PIDController(proportionalGain, integralGain, derivativeGain);
        _zPID = new PIDController(proportionalGain, integralGain, derivativeGain);
    }
    
    private IEnumerator RemoveCollider(Vector3 tensor, Quaternion tensorRot, Vector3 com)
    {
        yield return new WaitForFixedUpdate();
        scaledRigidbody.attachedRigidbody.inertiaTensor = tensor;
        scaledRigidbody.attachedRigidbody.inertiaTensorRotation = tensorRot;
        scaledRigidbody.attachedRigidbody.centerOfMass = com;
    }

    private void OnDestroy()
    {
        scaledRigidbody.OnScaledCollisionEnter -= OnScaledCollide;
        scaledRigidbody.OnScaledTriggerEnter -= OnScaledTrigger;
    }

    private void LateUpdate()
    {
        Debug.DrawRay(transform.position, desiredForward * 10f, Color.green);
    }

    private void FixedUpdate()
    {
        if (!_active || _target == null)
        {
            SetRocketTrailActive(false);
            return;
        }

        Vector3d targetVelocity = _target.scaledRigidbody.velocity;
        Vector3d torpedoVelocity = scaledRigidbody.velocity;
        Vector3d realTargetPosition = _target.scaledRigidbody.scaledTransform.realPosition;
        Vector3d realTorpedoPosition = scaledRigidbody.scaledTransform.realPosition;

        Vector3d relativePosition = realTargetPosition - realTorpedoPosition;
        Vector3d relativeVelocity = targetVelocity - torpedoVelocity;
        double sqrDistance = relativePosition.sqrMagnitude;
        Vector3d targetDir = relativePosition / Math.Sqrt(sqrDistance);

        // Proportional Navigation Guidance to steer torpedo: a = cross(NV_r, omega)
        // omega = cross(R, V_r) / dot(R, R)
        // R = relative position
        Vector3d rotationVector = Vector3d.Cross(relativePosition, relativeVelocity) / sqrDistance;
        Vector3d pnAcceleration = Vector3d.Cross(navigationConstant * relativeVelocity, rotationVector);

        // How perpendicular is the torpedo's velocity to the _target direction?
        // 0 = heading straight at _target, 1 = fully sideways (orbiting)
        Vector3d velocityDir = torpedoVelocity.normalized;
        double perpendicularFactor = 1.0 - Math.Abs(Vector3d.Dot(velocityDir, targetDir));

        // Blend a braking force into the acceleration, scaled by how sideways we are
        Vector3d brakeAcceleration = -velocityDir * _engineAcceleration * perpendicularFactor;
        Vector3d desiredAcceleration = targetDir * _engineAcceleration + pnAcceleration + brakeAcceleration;

        Vector3d desiredForce = desiredAcceleration * scaledRigidbody.mass;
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

            scaledRigidbody.AddRelativeForce(localForce.ToVector3d(), ForceMode.Force);
            // Debug.Log(GameLog.ObjectLog(this, $"Applying local force: {localForce} vs desired: {localDesiredForce}"));

            // Z axis stays the same — per-axis clamping is correct here
            if (localForce.z >= 0.0f)
            {
                SetRocketTrailActive(true);
                float trailScale = localForce.z / _engineForce;
                _rocketTrail.transform.localScale = Vector3.one * trailScale;
                fitness += trailScale * _alignmentWeight;
            }
            else
            {
                SetRocketTrailActive(false);
            }
            fitness -= (float)scaledRigidbody.angularVelocity.sqrMagnitude * _angularSpeedWeight;
        }
        else
        {
            SetRocketTrailActive(false);
        }

        // Rotate torpedo to align with desired force
        if (desiredForce.sqrMagnitude > 0.0001)
        {
            desiredForward = desiredForce.normalized.ToVector3();
            
            Vector3 worldRotationError = Vector3.Cross(transform.forward, desiredForward);

            Vector3 torque = new Vector3(
                _xPID.GetOutput(worldRotationError.x, scaledRigidbody.angularVelocity.x, Time.fixedDeltaTime),
                _yPID.GetOutput(worldRotationError.y, scaledRigidbody.angularVelocity.y, Time.fixedDeltaTime),
                _zPID.GetOutput(worldRotationError.z, scaledRigidbody.angularVelocity.z, Time.fixedDeltaTime)
            );

            torque = Vector3.ClampMagnitude(torque, _thrusterTorque);

            scaledRigidbody.AddTorque(torque, ForceMode.Force);

            // // Convert the angular error into the torpedo's LOCAL space.
            // // localRotationError.x = rotation around local X axis
            // // localRotationError.y = rotation around local Y axis
            // // localRotationError.z = rotation around local Z axis
            // Vector3 localRotationError = transform.InverseTransformDirection(worldRotationError);

            // // PID controllers now operate on local rotational axes.
            // Vector3 localTorque = new Vector3(
            //     _xPID.GetOutput(localRotationError.x, Time.fixedDeltaTime),
            //     _yPID.GetOutput(localRotationError.y, Time.fixedDeltaTime),
            //     0f
            // );

            // // Convert the PID output into torque.
            // localTorque *= _thrusterTorque;

            // // Limit the total available torque.
            // localTorque = Vector3.ClampMagnitude(localTorque, _thrusterTorque);

            // // Apply torque in LOCAL SPACE.
            // scaledRigidbody.AddRelativeTorque(localTorque.ToVector3d(), ForceMode.Force);
        }
    }

    private void SetRocketTrailActive(bool _active)
    {
        if(_rocketTrail.activeSelf != _active)
        {
            _rocketTrail.SetActive(_active);
        }
    }

    public void Activate(RadarTarget _target, float delay)
    {
        fitness = 0f;
        _startTime = Time.time;
        _numDetonations = 0;

        this._target = _target;
        StartCoroutine(ActivateRoutine(delay));
    }

    private IEnumerator ActivateRoutine(float delay)
    {
        _active = true;
        yield return new WaitForSeconds(delay);
        _canThrust = true;
        if (killOnDetonate)
        {
            _collider.enabled = true;
            scaledRigidbody.EnableScaledColliders(true);
        }
    }

    private void InstantiateExplosion(Vector3d position, Vector3d hitVelocity, double hitMass)
    {
        if (scaledRigidbody.scaledTransform.visible)
        {
            ScaledTransform explosion = Instantiate(_explosionPrefab, transform.position, transform.rotation).GetComponent<ScaledTransform>();
            if (explosion.TryGetComponent<ScaledRigidbody>(out var explosionRB))
            {
                explosionRB.velocity = Vector3d.Lerp(hitVelocity, scaledRigidbody.velocity, scaledRigidbody.mass / (scaledRigidbody.mass + hitMass));
            }
            explosion.realPosition = position;
            if (scaledRigidbody.scaledTransform.inScaledSpace && explosion.TryGetComponent<AudioSource>(out var explosionAudio))
            {
                explosionAudio.enabled = false;
            }
        }
    }

    public void Detonate(ScaledRigidbody collidedRB)
    {
        if (!_active)
            return;
        _numDetonations++;
        fitness += _detonateReward * _numDetonations - (Time.time - _startTime) * _timeWeight;
        OnDetonated?.Invoke(this);
        Vector3d hitVelocity = collidedRB == null ? Vector3d.zero : collidedRB.velocity;
        Vector3d explosionPoint = scaledRigidbody.scaledTransform.realPosition;
        double hitMass = collidedRB == null ? 0.0 : collidedRB.mass;

        InstantiateExplosion(explosionPoint, hitVelocity, hitMass);

        if (killOnDetonate)
        {
            _active = false;
            _canThrust = false;
            gameObject.SetActive(false);
        }
    }

    private void OnScaledCollide(ScaledSpacePhysics.CollisionInfo collisionInfo)
    {
        Vector3d velocityA = collisionInfo.colliderA == null ? Vector3d.zero : collisionInfo.colliderA.scaledRigidbody.velocity;
        Vector3d velocityB = collisionInfo.colliderB == null ? Vector3d.zero : collisionInfo.colliderB.scaledRigidbody.velocity;
        Vector3d relativeVelocity = velocityA - velocityB;
        bool isTarget = _target != null && collisionInfo.colliderB.scaledRigidbody == _target.scaledRigidbody;

        if (isTarget || relativeVelocity.sqrMagnitude > _collideSpeedThreshold * _collideSpeedThreshold)
        {
            // Debug.Log(GameLog.ObjectLog(this, $"Scaled collide detonate with {collisionInfo.colliderB.name}."));
            Detonate(collisionInfo.colliderB.scaledRigidbody);
        }
    }

    private void OnScaledTrigger(ScaledCollider source, ScaledCollider other)
    {
        if (_target == null || source.id != _detonateTrigger.id)
            return;
        if (other.scaledRigidbody == _target.scaledRigidbody || other.transform == _target.transform)
        {
            // Debug.Log(GameLog.ObjectLog(this, $"Scaled trigger detonate with {other.name}."));
            Detonate(other.scaledRigidbody);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        bool rbIsNull = collision.rigidbody == null;
        ScaledRigidbody otherDoubleRB = rbIsNull ? collision.transform.GetComponent<ScaledRigidbody>() : collision.rigidbody.GetComponent<ScaledRigidbody>();
        Vector3d velocityB = Vector3d.zero;
        if (otherDoubleRB == null)
        {
            if (!rbIsNull)
                velocityB = collision.rigidbody.linearVelocity.ToVector3d();
        }
        else
        {
            velocityB = otherDoubleRB.velocity;
        }
        Vector3d relativeVelocity = scaledRigidbody.velocity - velocityB;
        if (relativeVelocity.sqrMagnitude > _collideSpeedThreshold * _collideSpeedThreshold)
        {
            // Debug.Log(GameLog.ObjectLog(this, $"Unity collide detonate with {collision.gameObject.name}."));
            Detonate(otherDoubleRB);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_target == null)
            return;
        if (scaledRigidbody.scaledTransform.inScaledSpace || other.isTrigger)
            return;

        if (other.transform == _target.transform || (other.transform.TryGetComponent<RadarTarget>(out var otherTarget) && otherTarget.GetID() == _target.GetID()))
        {
            // Debug.Log(GameLog.ObjectLog(this, $"Unity trigger detonate with {other.name}."));
            Detonate(other.GetComponent<ScaledRigidbody>());
        }
    }

    public void SetPIDGains(float proportional, float integral, float derivative)
    {
        proportionalGain = Mathf.Max(0f, proportional);
        integralGain = Mathf.Max(0f, integral);
        derivativeGain = Mathf.Max(0f, derivative);

        _xPID = new PIDController(proportionalGain, integralGain, derivativeGain);
        _yPID = new PIDController(proportionalGain, integralGain, derivativeGain);
        _zPID = new PIDController(proportionalGain, integralGain, derivativeGain);
    }
}