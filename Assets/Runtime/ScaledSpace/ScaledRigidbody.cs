using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;
using System.Collections.Generic;

[RequireComponent(typeof(Rigidbody), typeof(ScaledTransform))]
public class ScaledRigidbody : MonoBehaviour
{
    [Header("Runtime Identity")]
    private static uint _nextId;

    public uint id {get; private set;}
    public ScaledTransform scaledTransform {get; private set;}

    [Header("Constraints")]
[FormerlySerializedAs("freezePositionX")]
    [SerializeField]
    private bool _freezePositionX;
[FormerlySerializedAs("freezePositionY")]
    [SerializeField]
    private bool _freezePositionY;
[FormerlySerializedAs("freezePositionZ")]
    [SerializeField]
    private bool _freezePositionZ;
[FormerlySerializedAs("freezeRotationX")]
    [SerializeField]
    private bool _freezeRotationX;
[FormerlySerializedAs("freezeRotationY")]
    [SerializeField]
    private bool _freezeRotationY;
[FormerlySerializedAs("freezeRotationZ")]
    [SerializeField]
    private bool _freezeRotationZ;

    public RigidbodyConstraints constraints
    {
        get
        {
            RigidbodyConstraints result = RigidbodyConstraints.None;

            if (_freezePositionX)
                result |= RigidbodyConstraints.FreezePositionX;
            if (_freezePositionY)
                result |= RigidbodyConstraints.FreezePositionY;
            if (_freezePositionZ)
                result |= RigidbodyConstraints.FreezePositionZ;

            if (_freezeRotationX)
                result |= RigidbodyConstraints.FreezeRotationX;
            if (_freezeRotationY)
                result |= RigidbodyConstraints.FreezeRotationY;
            if (_freezeRotationZ)
                result |= RigidbodyConstraints.FreezeRotationZ;

            return result;
        }
        set
        {
            _freezePositionX = (value & RigidbodyConstraints.FreezePositionX) != 0;
            _freezePositionY = (value & RigidbodyConstraints.FreezePositionY) != 0;
            _freezePositionZ = (value & RigidbodyConstraints.FreezePositionZ) != 0;

            _freezeRotationX = (value & RigidbodyConstraints.FreezeRotationX) != 0;
            _freezeRotationY = (value & RigidbodyConstraints.FreezeRotationY) != 0;
            _freezeRotationZ = (value & RigidbodyConstraints.FreezeRotationZ) != 0;

            if (attachedRigidbody != null)
                attachedRigidbody.constraints = value;
        }
    }
    [Header("Simulation")]
[FormerlySerializedAs("overrideUnity")]
    [SerializeField]
    [Tooltip("Always use ScaledRigidbody if true.")]
    private bool _overrideUnity;
    private bool _collidersEnabled = true;

    private bool _active;
    public bool active
    {
        get
        {
            return _active;
        }
        set
        {
            if (attachedRigidbody == null)
                attachedRigidbody = GetComponent<Rigidbody>();

            if (_overrideUnity || (FloatingWorldOrigin.Instance != null && FloatingWorldOrigin.Instance.scaledRigidbody == this))
            {
                _active = true;
                attachedRigidbody.constraints = RigidbodyConstraints.FreezePosition | constraints;
                return;
            }

            _active = value;
            UpdateActive();
        }
    }

    [Header("Mass and Motion")]
[FormerlySerializedAs("mass")]
    [SerializeField]
    private double _mass;
    public double mass
    {
        get
        {
            return _mass;
        }
        set
        {
            if (value < 0.0000001)
                return;
            _mass = value;
            if (attachedRigidbody != null)
                attachedRigidbody.mass = (float)value;
        }
    }

[FormerlySerializedAs("isKinematic")]
    [SerializeField]
    private bool _isKinematic;
    public bool isKinematic
    {
        get
        {
            return _isKinematic;
        }
        set
        {
            _isKinematic = value;
            attachedRigidbody.isKinematic = value;
        }
    }

    public Rigidbody attachedRigidbody {get; private set;}

[FormerlySerializedAs("velocity")]
    [SerializeField]
    private Vector3d _velocity;
    public Vector3d velocity
    {
        get
        {
            return _velocity;
        }
        set
        {
            if (_freezePositionX)
            {
                value.x = 0.0;
            }
            if (_freezePositionY)
            {
                value.y = 0.0;
            }
            if (_freezePositionZ)
            {
                value.z = 0.0;
            }
            if (value.sqrMagnitude >= ScaledSpacePhysics.SpeedOfLight * ScaledSpacePhysics.SpeedOfLight)
            {
                _velocity = Vector3d.ClampMagnitude(value, ScaledSpacePhysics.SpeedOfLight - 0.0000001);
                if (!_active && FloatingWorldOrigin.Instance != null)
                {
                    Vector3 relativeVelocity = (_velocity - FloatingWorldOrigin.Instance.scaledRigidbody.velocity).ToVector3();
                    attachedRigidbody.linearVelocity = relativeVelocity;
                }
                return;
            }

            _velocity = value;
            if (!_active && FloatingWorldOrigin.Instance != null)
            {
                Vector3 relativeVelocity = (_velocity - FloatingWorldOrigin.Instance.scaledRigidbody.velocity).ToVector3();
                attachedRigidbody.linearVelocity = relativeVelocity;
            }
        }
    }

    private float _inverseFixedDeltaTime;
    private Vector3d _lastVelocity;
    public Vector3d acceleration;

    public Vector3 angularVelocity
    {
        get
        {
            return attachedRigidbody.angularVelocity;
        }
        set
        {
            if (_freezeRotationX)
            {
                value.x = 0.0f;
            }
            if (_freezeRotationY)
            {
                value.y = 0.0f;
            }
            if (_freezeRotationZ)
            {
                value.z = 0.0f;
            }
            
            if (value.sqrMagnitude > ScaledSpacePhysics.SpeedOfLight * ScaledSpacePhysics.SpeedOfLight)
                return;

            attachedRigidbody.angularVelocity = value;
        }
    }
    [Header("Gravity and Collision")]
[FormerlySerializedAs("affectedByGravity")]
    [SerializeField]
    private bool _affectedByGravity = true;
[FormerlySerializedAs("gravityAcceleration")]
    [SerializeField]
    private Vector3d _gravityAcceleration;

    public CollisionDetectionMode collisionDetection = CollisionDetectionMode.Discrete;

    /// <summary>
    /// Event fired when any ScaledCollider of this RB begins colliding with another RB in scaled space
    /// </summary>
    public event Action<ScaledSpacePhysics.CollisionInfo> OnScaledCollisionEnter;
    
    /// <summary>
    /// Event fired when any ScaledCollider of this RB stops colliding with another RB in scaled space
    /// </summary>
    public event Action<ScaledCollider, ScaledCollider> OnScaledCollisionExit;

    /// <summary>
    /// Event fired when another RB enters any trigger ScaledCollider under this RB
    /// </summary>
    public event Action<ScaledCollider, ScaledCollider> OnScaledTriggerEnter;
    
    /// <summary>
    /// Event fired when another RB exits any trigger ScaledCollider under this RB
    /// </summary>
    public event Action<ScaledCollider, ScaledCollider> OnScaledTriggerExit;

    public List<ScaledCollider> scaledColliders {get; private set;}

    private void Awake()
    {
        scaledTransform = GetComponent<ScaledTransform>();
        attachedRigidbody = GetComponent<Rigidbody>();
        attachedRigidbody.isKinematic = _isKinematic;

        // Force Unity's rigidbody to stop auto recalculating inertia tensor when enabling/disabling colliders
        Vector3 inertiaTensor = attachedRigidbody.inertiaTensor;
        Quaternion inertiaTensorRotation = attachedRigidbody.inertiaTensorRotation;
        attachedRigidbody.inertiaTensor = inertiaTensor;
        attachedRigidbody.inertiaTensorRotation = inertiaTensorRotation;
        
        UpdateActive();
        scaledColliders = new List<ScaledCollider>();
        id = _nextId++;
        _inverseFixedDeltaTime = 1f / Time.fixedDeltaTime;
        _lastVelocity = _velocity;

        if (_mass < 0.0000001)
            mass = 0.0000001;
    }

    private void OnValidate()
    {
        if (_mass < 0.0000001)
            mass = 0.0000001;
    }

    private void OnDestroy()
    {
        // Clear all event listeners
        OnScaledCollisionEnter = null;
        OnScaledCollisionExit = null;
        OnScaledTriggerEnter = null;
        OnScaledTriggerExit = null;
    }

    public void AddCollider(ScaledCollider newCollider)
    {
        newCollider.enabled = _collidersEnabled;
        foreach(ScaledCollider collider in scaledColliders)
        {
            newCollider.IgnoreCollider(collider, true);
        }
        scaledColliders.Add(newCollider);
    }

    public void AddGravity(Vector3d gravity)
    {
        _gravityAcceleration += gravity;
    }

    public Vector3d GetGravity()
    {
        return _gravityAcceleration;
    }

    private void FixedUpdate()
    {
        if (_isKinematic || ScaledSpacePhysics.Instance == null)
            return;
        
        // Save collider positions before this frame's update to prepare for CCD checks
        foreach (ScaledCollider scaledCollider in scaledColliders)
        {
            scaledCollider.prevCenterPos = scaledCollider.GetRealCenter();
        }

        _gravityAcceleration = Vector3d.zero;
        if (_affectedByGravity)
        {
            ScaledSpacePhysics.Instance.InvokeGravityStep(this);
            AddForce(_gravityAcceleration, ForceMode.Acceleration);
        }

        float sqrAngularSpeed = attachedRigidbody.angularVelocity.sqrMagnitude;
        if (_active || _overrideUnity)
        {
            scaledTransform.realPosition += _velocity * Time.fixedDeltaTime;
        }

        if (_velocity.sqrMagnitude > 0.0001 || sqrAngularSpeed > 0.0001f)
        {
            ScaledSpacePhysics.Instance.UpdateGridPos(this);
        }

        acceleration = (_velocity - _lastVelocity) * _inverseFixedDeltaTime;
        _lastVelocity = _velocity;
    }

    private void UpdateActive()
    {
        if (_active)
        {
            attachedRigidbody.constraints = RigidbodyConstraints.FreezePosition | constraints;
            attachedRigidbody.linearVelocity = Vector3.zero;
        }
        else
        {
            attachedRigidbody.constraints = constraints;
            if (FloatingWorldOrigin.Instance != null)
            {
                // Floating origin stays static so need to use relative velocity
                Vector3 relativeVelocity = (_velocity - FloatingWorldOrigin.Instance.scaledRigidbody.velocity).ToVector3();
                attachedRigidbody.linearVelocity = relativeVelocity;
            }
        }
    }

    public void AddForce(Vector3d force, ForceMode forceMode)
    {
        if (_isKinematic)
            return;

        Vector3d newVelocity = forceMode switch
        {
            ForceMode.Impulse => _velocity + (force / _mass),
            ForceMode.VelocityChange => _velocity + force,
            ForceMode.Acceleration => _velocity + (force * Time.fixedDeltaTime),
            _ => _velocity + (force * (Time.fixedDeltaTime / _mass)),
        };
        if (newVelocity.sqrMagnitude < ScaledSpacePhysics.SpeedOfLight * ScaledSpacePhysics.SpeedOfLight)
        {
            _velocity = newVelocity;
            if (!_active && FloatingWorldOrigin.Instance != null)
            {
                Vector3 relativeVelocity = (_velocity - FloatingWorldOrigin.Instance.scaledRigidbody.velocity).ToVector3();
                attachedRigidbody.linearVelocity = relativeVelocity;
            }
        }
    }

    public void AddRelativeForce(Vector3d force, ForceMode forceMode)
    {
        if (_isKinematic)
            return;
        double globalX = transform.right.x * force.x + transform.up.x * force.y + transform.forward.x * force.z;
        double globalY = transform.right.y * force.x + transform.up.y * force.y + transform.forward.y * force.z;
        double globalZ = transform.right.z * force.x + transform.up.z * force.y + transform.forward.z * force.z;
        AddForce(new Vector3d(globalX, globalY, globalZ), forceMode);
    }

    public void AddTorque(Vector3 torque, ForceMode forceMode)
    {
        if (_isKinematic)
            return;

        attachedRigidbody.AddTorque(torque, forceMode);
    }

    public void AddRelativeTorque(Vector3d torque, ForceMode forceMode)
    {
        if (_isKinematic)
            return;

        attachedRigidbody.AddRelativeTorque(torque.ToVector3(), forceMode);
    }

    public void AddForceAtPosition(Vector3d force, Vector3d position, ForceMode forceMode)
    {
        if (_isKinematic)
            return;

        Vector3d center = scaledTransform.realPosition;

        AddForce(force, forceMode);

        // Torque = r x F
        Vector3d leverArm = position - center;

        Vector3d torque = new Vector3d(
            leverArm.y * force.z - leverArm.z * force.y,
            leverArm.z * force.x - leverArm.x * force.z,
            leverArm.x * force.y - leverArm.y * force.x
        );

        AddTorque(torque.ToVector3(), forceMode);
    }

    public void AddExplosionForce(float explosionForce, Vector3d explosionPosition, float explosionRadius, float upwardsModifier = 0f, ForceMode forceMode = ForceMode.Force)
    {
        if (_isKinematic)
            return;

        Vector3d center = scaledTransform.realPosition;

        Vector3d adjustedExplosionPos = explosionPosition - Vector3d.up * upwardsModifier;

        Vector3d offset = center - adjustedExplosionPos;

        double distance = offset.magnitude;

        if (distance < 0.0001)
        {
            offset = transform.up.ToVector3d();
            distance = 0;
        }
        else
        {
            offset /= distance;
        }

        double attenuation = explosionRadius <= 0 ? 1.0 : Math.Max(0.0, 1.0 - distance / explosionRadius);

        if (attenuation <= 0)
            return;

        Vector3d force = offset * (explosionForce * attenuation);

        // Apply at explosion center to generate torque
        AddForceAtPosition(force, adjustedExplosionPos, forceMode);
    }

    /// <summary>
    /// Internal method called by ScaledSpacePhysics to raise collision enter event
    /// </summary>
    internal void RaiseCollisionEnter(ScaledSpacePhysics.CollisionInfo collision)
    {
        OnScaledCollisionEnter?.Invoke(collision);
    }

    /// <summary>
    /// Internal method called by ScaledSpacePhysics to raise collision exit event
    /// </summary>
    internal void RaiseCollisionExit(ScaledCollider source, ScaledCollider other)
    {
        OnScaledCollisionExit?.Invoke(source, other);
    }

    /// <summary>
    /// Internal method called by ScaledSpacePhysics to raise collision enter event
    /// </summary>
    internal void RaiseTriggerEnter(ScaledCollider source, ScaledCollider other)
    {
        OnScaledTriggerEnter?.Invoke(source, other);
    }

    /// <summary>
    /// Internal method called by ScaledSpacePhysics to raise collision exit event
    /// </summary>
    internal void RaiseTriggerExit(ScaledCollider source, ScaledCollider other)
    {
        OnScaledTriggerExit?.Invoke(source, other);
    }

    public void IgnoreScaledRigidbody(ScaledRigidbody other, bool ignore)
    {
        foreach (ScaledCollider collider in scaledColliders)
        {
            foreach (ScaledCollider otherCollider in other.scaledColliders)
            {
                collider.IgnoreCollider(otherCollider, ignore);
            }
        }
    }

    public void DestroyScaledColliders()
    {
        for(int i = scaledColliders.Count - 1; i >= 0; i--)
        {
            Destroy(scaledColliders[i]);
        }
    }

    public void EnableScaledColliders(bool value)
    {
        for(int i = 0; i < scaledColliders.Count; i++)
        {
            scaledColliders[i].enabled = value;
        }
        _collidersEnabled = value;
    }

    private void OnCollisionStay(Collision collision)
    {
        if (_isKinematic || !_active)
            return;

        // Need to handle collisions between unity colliders and scaled rigidbodies
        ContactPoint contact = collision.GetContact(0);
        Vector3d realContactPoint = scaledTransform.TransformRenderPoint(contact.point);

        if (contact.separation < 0)
        {
            Vector3d correctionDirection = scaledTransform.realPosition - realContactPoint;
            scaledTransform.realPosition += correctionDirection.normalized * (contact.separation * 2.0f);
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (_isKinematic || !_active)
            return;

        // Need to handle collisions between unity colliders and scaled rigidbodies
        ContactPoint contact = collision.GetContact(0);
        Vector3d realContactPoint = scaledTransform.TransformRenderPoint(contact.point);

        if (contact.separation < 0)
        {
            Vector3d correctionDirection = scaledTransform.realPosition - realContactPoint;
            scaledTransform.realPosition += correctionDirection.normalized * (contact.separation * 2.0f);
        }

        AddForceAtPosition(collision.impulse.ToVector3d(), realContactPoint, ForceMode.Impulse);
    }
}