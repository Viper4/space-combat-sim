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

    public uint id { get; private set; }
    public ScaledTransform scaledTransform { get; private set; }

    [Header("Constraints")]
    [SerializeField]
    private bool _freezePositionX;
    [SerializeField]
    private bool _freezePositionY;
    [SerializeField]
    private bool _freezePositionZ;
    [SerializeField]
    private bool _freezeRotationX;
    [SerializeField]
    private bool _freezeRotationY;
    [SerializeField]
    private bool _freezeRotationZ;

    public RigidbodyConstraints constraints
    {
        get
        {
            RigidbodyConstraints result = RigidbodyConstraints.None;

            if (_freezePositionX)
            {
                result |= RigidbodyConstraints.FreezePositionX;
            }

            if (_freezePositionY)
            {
                result |= RigidbodyConstraints.FreezePositionY;
            }

            if (_freezePositionZ)
            {
                result |= RigidbodyConstraints.FreezePositionZ;
            }

            if (_freezeRotationX)
            {
                result |= RigidbodyConstraints.FreezeRotationX;
            }

            if (_freezeRotationY)
            {
                result |= RigidbodyConstraints.FreezeRotationY;
            }

            if (_freezeRotationZ)
            {
                result |= RigidbodyConstraints.FreezeRotationZ;
            }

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
            {
                attachedRigidbody.constraints = value;
            }
        }
    }
    [Header("Simulation")]
    [SerializeField]
    [Tooltip("Always use ScaledRigidbody if true.")]
    private bool _overrideUnity;
    private bool _collidersEnabled = true;
    private LayerMask _unityExcludedLayers;
    private Vector3d _unityFrameVelocity;
    private Vector3 _lastWrittenUnityVelocity;
    private bool _hasWrittenUnityVelocity;

    public bool active { get; private set; }

    [Header("Mass and Motion")]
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
            if (!double.IsFinite(value) || value < 0.0000001 || value > float.MaxValue)
            {
                return;
            }

            _mass = value;
            if (attachedRigidbody != null)
            {
                attachedRigidbody.mass = (float)value;
            }
        }
    }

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

    public Rigidbody attachedRigidbody { get; private set; }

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
            if (!double.IsFinite(value.x) || !double.IsFinite(value.y) || !double.IsFinite(value.z))
            {
                return;
            }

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
            double speedLimit = ScaledSpacePhysics.SpeedOfLight;
            double maxComponent = Math.Max(Math.Abs(value.x), Math.Max(Math.Abs(value.y), Math.Abs(value.z)));
            if (maxComponent >= speedLimit)
            {
                value = (value / maxComponent).normalized * (speedLimit - 0.0000001);
            }
            else if (value.sqrMagnitude >= speedLimit * speedLimit)
            {
                value = Vector3d.ClampMagnitude(value, speedLimit - 0.0000001);
            }

            _velocity = value;
            WriteUnityVelocity();
        }
    }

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
            {
                return;
            }

            attachedRigidbody.angularVelocity = value;
        }
    }
    [Header("Gravity and Collision")]
    [SerializeField]
    private bool _affectedByGravity = true;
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

    public List<ScaledCollider> scaledColliders { get; private set; }

    private void Awake()
    {
        scaledTransform = GetComponent<ScaledTransform>();
        attachedRigidbody = GetComponent<Rigidbody>();
        attachedRigidbody.isKinematic = _isKinematic;
        attachedRigidbody.maxLinearVelocity = Math.Max(attachedRigidbody.maxLinearVelocity, 2f * ScaledSpacePhysics.SpeedOfLight);
        _unityExcludedLayers = attachedRigidbody.excludeLayers;
        active = true;

        // Force Unity's rigidbody to stop auto recalculating inertia tensor when enabling/disabling colliders
        Vector3 inertiaTensor = attachedRigidbody.inertiaTensor;
        Quaternion inertiaTensorRotation = attachedRigidbody.inertiaTensorRotation;
        attachedRigidbody.inertiaTensor = inertiaTensor;
        attachedRigidbody.inertiaTensorRotation = inertiaTensorRotation;

        scaledColliders = new List<ScaledCollider>();
        id = _nextId++;
        _lastVelocity = _velocity;

        if (!double.IsFinite(_mass) || _mass < 0.0000001 || _mass > float.MaxValue)
        {
            mass = 0.0000001;
        }
    }

    private void OnValidate()
    {
        if (_mass < 0.0000001)
        {
            mass = 0.0000001;
        }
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
        foreach (ScaledCollider collider in scaledColliders)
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
        float deltaTime = Time.fixedDeltaTime;
        if (_isKinematic || ScaledSpacePhysics.Instance == null || !float.IsFinite(deltaTime) || deltaTime <= 0f)
        {
            return;
        }

        _gravityAcceleration = Vector3d.zero;
        if (_affectedByGravity)
        {
            ScaledSpacePhysics.Instance.InvokeGravityStep(this);
            AddForce(_gravityAcceleration, ForceMode.Acceleration);
        }

        float sqrAngularSpeed = attachedRigidbody.angularVelocity.sqrMagnitude;
        if (active)
        {
            scaledTransform.realPosition += _velocity * deltaTime;
        }

        if (_velocity.sqrMagnitude > 0.0001 || sqrAngularSpeed > 0.0001f)
        {
            ScaledSpacePhysics.Instance.UpdateGridPos(this);
        }

        acceleration = (_velocity - _lastVelocity) / deltaTime;
        _lastVelocity = _velocity;
    }

    internal void SelectPhysicsFrame(bool useLocalFrame, bool isOrigin)
    {
        active = !useLocalFrame || isOrigin || _overrideUnity;
        RigidbodyConstraints nativeConstraints = active ? RigidbodyConstraints.FreezePosition | constraints : constraints;
        if (attachedRigidbody.constraints != nativeConstraints)
        {
            attachedRigidbody.constraints = nativeConstraints;
        }

        // Keep distant colliders available to presentation raycasts while excluding all PhysX contacts.
        LayerMask excludedLayers = useLocalFrame ? _unityExcludedLayers : (LayerMask)~0;
        if (attachedRigidbody.excludeLayers.value != excludedLayers.value)
        {
            attachedRigidbody.excludeLayers = excludedLayers;
        }

        if (active && !_isKinematic && attachedRigidbody.linearVelocity != Vector3.zero)
        {
            attachedRigidbody.linearVelocity = Vector3.zero;
        }
    }

    internal void CaptureUnityVelocity()
    {
        if (!_hasWrittenUnityVelocity)
        {
            return;
        }

        Vector3d change = attachedRigidbody.linearVelocity.ToVector3d() - _lastWrittenUnityVelocity.ToVector3d();
        _hasWrittenUnityVelocity = false;
        if (change != Vector3d.zero)
        {
            velocity = _velocity + change;
        }
    }

    internal void PrepareUnityVelocity(Vector3d frameVelocity)
    {
        _unityFrameVelocity = frameVelocity;
        WriteUnityVelocity();
    }

    private void WriteUnityVelocity()
    {
        if (active || _isKinematic || attachedRigidbody == null)
        {
            return;
        }

        _lastWrittenUnityVelocity = (_velocity - _unityFrameVelocity).ToVector3();
        if (!attachedRigidbody.linearVelocity.Equals(_lastWrittenUnityVelocity))
        {
            attachedRigidbody.linearVelocity = _lastWrittenUnityVelocity;
        }

        _hasWrittenUnityVelocity = true;
    }

    public void AddForce(Vector3d force, ForceMode forceMode)
    {
        if (_isKinematic)
        {
            return;
        }

        Vector3d newVelocity = forceMode switch
        {
            ForceMode.Impulse => _velocity + (force / _mass),
            ForceMode.VelocityChange => _velocity + force,
            ForceMode.Acceleration => _velocity + (force * Time.fixedDeltaTime),
            _ => _velocity + (force * (Time.fixedDeltaTime / _mass)),
        };
        if (newVelocity.sqrMagnitude < ScaledSpacePhysics.SpeedOfLight * ScaledSpacePhysics.SpeedOfLight)
        {
            velocity = newVelocity;
        }
    }

    public void AddRelativeForce(Vector3d force, ForceMode forceMode)
    {
        if (_isKinematic)
        {
            return;
        }

        double globalX = (transform.right.x * force.x) + (transform.up.x * force.y) + (transform.forward.x * force.z);
        double globalY = (transform.right.y * force.x) + (transform.up.y * force.y) + (transform.forward.y * force.z);
        double globalZ = (transform.right.z * force.x) + (transform.up.z * force.y) + (transform.forward.z * force.z);
        AddForce(new Vector3d(globalX, globalY, globalZ), forceMode);
    }

    public void AddTorque(Vector3 torque, ForceMode forceMode)
    {
        if (_isKinematic)
        {
            return;
        }

        attachedRigidbody.AddTorque(torque, forceMode);
    }

    public void AddRelativeTorque(Vector3d torque, ForceMode forceMode)
    {
        if (_isKinematic)
        {
            return;
        }

        attachedRigidbody.AddRelativeTorque(torque.ToVector3(), forceMode);
    }

    public void AddForceAtPosition(Vector3d force, Vector3d position, ForceMode forceMode)
    {
        if (_isKinematic)
        {
            return;
        }

        Vector3d center = scaledTransform.realPosition;

        AddForce(force, forceMode);

        // Torque = r x F
        Vector3d leverArm = position - center;

        Vector3d torque = new Vector3d(
            (leverArm.y * force.z) - (leverArm.z * force.y),
            (leverArm.z * force.x) - (leverArm.x * force.z),
            (leverArm.x * force.y) - (leverArm.y * force.x)
        );

        AddTorque(torque.ToVector3(), forceMode);
    }

    internal void ApplyContactImpulse(Vector3d impulse, Vector3d leverArm)
    {
        AddForce(impulse, ForceMode.Impulse);
        Vector3 torque = Vector3d.Cross(leverArm, impulse).ToVector3();
        if (float.IsFinite(torque.x) && float.IsFinite(torque.y) && float.IsFinite(torque.z))
            AddTorque(torque, ForceMode.Impulse);
    }

    internal void SetEllipsoidInertia(Vector3d radii)
    {
        double factor = _mass / 5d;
        Vector3d squared = new(radii.x * radii.x, radii.y * radii.y, radii.z * radii.z);
        Vector3 inertia = new(
            (float)(factor * (squared.y + squared.z)),
            (float)(factor * (squared.x + squared.z)),
            (float)(factor * (squared.x + squared.y)));
        if (float.IsFinite(inertia.x) && float.IsFinite(inertia.y) && float.IsFinite(inertia.z)
            && inertia.x > 0f && inertia.y > 0f && inertia.z > 0f)
        {
            attachedRigidbody.inertiaTensorRotation = Quaternion.identity;
            attachedRigidbody.inertiaTensor = inertia;
        }
    }

    public void AddExplosionForce(float explosionForce, Vector3d explosionPosition, float explosionRadius, float upwardsModifier = 0f, ForceMode forceMode = ForceMode.Force)
    {
        if (_isKinematic)
        {
            return;
        }

        Vector3d center = scaledTransform.realPosition;

        Vector3d adjustedExplosionPos = explosionPosition - (Vector3d.up * upwardsModifier);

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

        double attenuation = explosionRadius <= 0 ? 1.0 : Math.Max(0.0, 1.0 - (distance / explosionRadius));

        if (attenuation <= 0)
        {
            return;
        }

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
        for (int i = scaledColliders.Count - 1; i >= 0; i--)
        {
            Destroy(scaledColliders[i]);
        }
    }

    public void EnableScaledColliders(bool value)
    {
        for (int i = 0; i < scaledColliders.Count; i++)
        {
            scaledColliders[i].enabled = value;
        }
        _collidersEnabled = value;
    }

    private void OnCollisionStay(Collision collision)
    {
        RecordNativeContact(collision);
        if (_isKinematic || !active || !scaledTransform.UsesLocalPhysicsFrame)
        {
            return;
        }

        // Need to handle collisions between unity colliders and scaled rigidbodies
        ContactPoint contact = collision.GetContact(0);
        if (contact.separation < 0)
        {
            scaledTransform.realPosition -= contact.normal.ToVector3d() * contact.separation;
        }
    }

    private void OnCollisionEnter(Collision collision)
    {
        RecordNativeContact(collision);
        if (_isKinematic || !active || !scaledTransform.UsesLocalPhysicsFrame)
        {
            return;
        }

        // Need to handle collisions between unity colliders and scaled rigidbodies
        ContactPoint contact = collision.GetContact(0);
        Vector3d realContactPoint = scaledTransform.TransformRenderPoint(contact.point);

        if (contact.separation < 0)
        {
            scaledTransform.realPosition -= contact.normal.ToVector3d() * contact.separation;
        }

        AddForceAtPosition(collision.impulse.ToVector3d(), realContactPoint, ForceMode.Impulse);
    }

    private void RecordNativeContact(Collision collision)
    {
        if (collision.contactCount > 0 && scaledTransform.UsesLocalPhysicsFrame && ScaledSpacePhysics.Instance != null)
            ScaledSpacePhysics.Instance.RecordNativeContact(this, collision.collider.GetComponentInParent<ScaledRigidbody>());
    }
}
