using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(ScaledTransform))]
public class NetworkScaledObject : NetworkBehaviour
{
    /// <summary>Everything needed to describe this object's physical state at a point in time.</summary>
    public struct StateSnapshot
    {
        /// <summary>FishNet local tick this snapshot was captured on. Used to discard
        /// out-of-order/duplicate/stale updates when arriving over an unreliable channel.</summary>
        public uint Tick;
        public Vector3d RealPosition;
        public Vector3d RealScale;
        public Quaternion Rotation;
        public Vector3 Velocity; // float to reduce bytes sent over network
        public Vector3 AngularVelocity;

        /// <summary>Reads the current live state from this object's ScaledTransform/ScaledRigidbody.</summary>
        public static StateSnapshot Capture(ScaledTransform st, ScaledRigidbody rb, uint tick)
        {
            return new StateSnapshot
            {
                Tick = tick,
                RealPosition = st.realPosition,
                RealScale = st.realScale,
                Rotation = st.transform.localRotation,
                Velocity = rb != null ? rb.velocity.ToVector3() : Vector3.zero,
                AngularVelocity = rb != null ? rb.angularVelocity : Vector3.zero
            };
        }

        public readonly void ApplyTo(ScaledTransform st)
        {
            st.realPosition = RealPosition;
            st.realScale = RealScale;
            st.transform.localRotation = Rotation;
        }

        public readonly void ApplyTo(ScaledRigidbody rb)
        {
            rb.velocity = Velocity.ToVector3d();
            rb.angularVelocity = AngularVelocity;
        }
    }

    [Tooltip("If true, the Owner simulates locally and reports state to the server for validation. If false, the server is the sole simulator and just broadcasts its state.")]
[FormerlySerializedAs("clientAuthoritative")]
    [SerializeField]
    private bool _clientAuthoritative = false;

    [Tooltip("How many times per second to send state updates.")]
[FormerlySerializedAs("sendRate")]
    [SerializeField]
    private float _sendRate = 20f;

[FormerlySerializedAs("interpolateTransform")]
    [SerializeField]
    private bool _interpolateTransform;

[FormerlySerializedAs("interpolateRigidbody")]
    [SerializeField]
    private bool _interpolateRigidbody;

[FormerlySerializedAs("interpolationSpeed")]
    [SerializeField]
    private float _interpolationSpeed = 1f;

    [Header("Bandwidth reduction")]
    [Tooltip("Skip sending a tick's update if position hasn't changed by at least this much (real-space units) since the last send.")]
[FormerlySerializedAs("positionChangeThreshold")]
    [SerializeField]
    private float _positionChangeThreshold = 0.01f;

    [Tooltip("Skip sending a tick's update if the dot product between rotation and last send's rotation is less than this.")]
[FormerlySerializedAs("rotationChangeThreshold")]
    [SerializeField]
    [Range(0f, 1f)]
    private float _rotationChangeThreshold = 0.99f; // Quaternion.dot of 1 = 0 degrees, 0 = 180 degrees, -1 = 360 degrees

    [Tooltip("Skip sending a tick's update if velocity/angular velocity haven't changed by at least this much since the last send.")]
[FormerlySerializedAs("velocityChangeThreshold")]
    [SerializeField]
    private float _velocityChangeThreshold = 0.01f;

    [Header("Snap correction")]
    [Tooltip("If the receiver's current real-space position is farther than this from a newly received target, teleport straight to it instead of interpolating. Set to 0 or less to always interpolate (no snapping).")]
[FormerlySerializedAs("snapPositionThreshold")]
    [SerializeField]
    private double _snapPositionThreshold = 50.0;
 
    [Tooltip("If the dot product between the receiver's current rotation and a newly received target is less than this, snap straight to it instead of interpolating.")]
[FormerlySerializedAs("snapRotationThreshold")]
    [SerializeField]
    [Range(0f, 1f)]
    private float _snapRotationThreshold = 0.5f;

    [ConditionalHide("_clientAuthoritative")]
    [Header("Client-authoritative validation")]
    [Tooltip("Max acceleration (units/sec^2) allowed on each LOCAL axis in the positive direction.")]
[FormerlySerializedAs("maxAccelerationPositive")]
    [SerializeField]
    private Vector3 _maxAccelerationPositive = new(10.0f, 10.0f, 100.0f);

    [ConditionalHide("_clientAuthoritative")]
    [Tooltip("Max acceleration (units/sec^2) allowed on each LOCAL axis in the negative direction.")]
[FormerlySerializedAs("maxAccelerationNegative")]
    [SerializeField]
    private Vector3 _maxAccelerationNegative = new(10.0f, 10.0f, 10.0f);

    [ConditionalHide("_clientAuthoritative")]
    [Tooltip("Extra multiplier on max possible acceleration/distance, to give _leniency for lag/jitter.")]
[FormerlySerializedAs("leniency")]
    [SerializeField]
    private float _leniency = 1.5f;

    [ConditionalHide("_clientAuthoritative")]
    [Tooltip("Log details when a client-authoritative report is rejected. Leave off in normal play - this runs at send rate and allocates strings.")]
[FormerlySerializedAs("logRejectedUpdates")]
    [SerializeField]
    private bool _logRejectedUpdates = false;

    /// <summary>
    /// Lets the object's controller (e.g. Ship swapping cruise/combat mode) change how much
    /// thrust is considered legitimate on each local axis. Positive/negative let a single
    /// engine, like a main engine that only pushes +Z, have an asymmetric limit.
    /// </summary>
    public void SetMaxAcceleration(Vector3 positive, Vector3 negative)
    {
        _maxAccelerationPositive = positive;
        _maxAccelerationNegative = negative;
    }

    private ScaledTransform _scaledTransform;
    private ScaledRigidbody _scaledRigidbody; // optional - null if this object has no physics
    private uint _ticksPerSend = 1;

    /// <summary>The client/server's last accepted/simulated state. This is what corrections are sent from.</summary>
    private StateSnapshot _targetState;
    private bool _receivedInitState;

    /// <summary>Last state actually sent over the network (used for the dirty check, distinct
    /// from _targetState which also tracks locally-simulated state on the sender).</summary>
    private StateSnapshot _lastSentState;
    private bool _hasSentState;

    private bool _isSender => (_clientAuthoritative && IsOwner) || (!_clientAuthoritative && IsServerInitialized);

    private void Awake()
    {
        _scaledTransform = GetComponent<ScaledTransform>();
        _scaledRigidbody = GetComponent<ScaledRigidbody>(); // may be null, that's fine
    }

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        _ticksPerSend = (uint)Mathf.Max(1, Mathf.RoundToInt(TimeManager.TickRate / _sendRate));
        TimeManager.OnTick += OnTick;
    }

    public override void OnStopNetwork()
    {
        base.OnStopNetwork();
        TimeManager.OnTick -= OnTick;
    }

    public override void OnStartServer()
    {
        _targetState = StateSnapshot.Capture(_scaledTransform, _scaledRigidbody, TimeManager.LocalTick);
    }

    public override void OnSpawnServer(NetworkConnection connection)
    {
        base.OnSpawnServer(connection);
        if (connection.IsHost)
            return;
        // Late joiner: give them the current state immediately instead of waiting for the next tick.
        TargetForceState(connection, _targetState);
    }

    private void FixedUpdate()
    {
        if (IsOffline || _isSender)
            return;
        float t = Time.fixedDeltaTime * _interpolationSpeed;
        if (_interpolateTransform)
        {
            Vector3d.MoveTowards(_scaledTransform.realPosition, _targetState.RealPosition, t);
            _scaledTransform.realPosition = Vector3d.MoveTowards(_scaledTransform.realPosition, _targetState.RealPosition, t);
            _scaledTransform.transform.localRotation = Quaternion.RotateTowards(_scaledTransform.transform.localRotation, _targetState.Rotation, t);
            _scaledTransform.realScale = Vector3d.MoveTowards(_scaledTransform.realScale, _targetState.RealScale, t);
        }

        if (_interpolateRigidbody && _scaledRigidbody != null)
        {
            _scaledRigidbody.velocity = Vector3d.MoveTowards(_scaledRigidbody.velocity, _targetState.Velocity.ToVector3d(), t);
            _scaledRigidbody.angularVelocity = Vector3.MoveTowards(_scaledRigidbody.angularVelocity, _targetState.AngularVelocity, t);
        }
    }

    private void OnTick()
    {
        if (!_isSender)
            return;
        if (TimeManager.LocalTick % _ticksPerSend != 0)
            return;

        var snapshot = StateSnapshot.Capture(_scaledTransform, _scaledRigidbody, TimeManager.LocalTick);
        _targetState = snapshot;

        if (!ShouldSend(snapshot))
            return;

        _lastSentState = snapshot;
        _hasSentState = true;

        if (_clientAuthoritative)
        {
            // Owner simulates locally and reports up. Server never sends here on its own
            // initiative - it only responds when it receives a report (see ServerReceiveState).
            if (IsOwner)
            {
                if (!IsServerInitialized)
                    ServerReceiveState(snapshot); // Server will then send to observers
                else
                    ObserversReceiveState(snapshot);
            }
        }
        else if (IsServerInitialized)
        {
            // Server simulates and broadcasts to everyone, including the owner if any.
            ObserversReceiveState(snapshot);
        }
    }

    /// <summary>Dirty check so we don't burn bandwidth resending state that hasn't
    /// meaningfully changed since the last send.</summary>
    private bool ShouldSend(StateSnapshot current)
    {
        if (!_hasSentState)
            return true;

        if ((current.RealPosition - _lastSentState.RealPosition).ToVector3().sqrMagnitude > _positionChangeThreshold * _positionChangeThreshold)
            return true;
        if (Mathf.Abs(Quaternion.Dot(current.Rotation, _lastSentState.Rotation)) < _rotationChangeThreshold)
            return true;
        if ((current.Velocity - _lastSentState.Velocity).sqrMagnitude > _velocityChangeThreshold * _velocityChangeThreshold)
            return true;
        if ((current.AngularVelocity - _lastSentState.AngularVelocity).sqrMagnitude > _velocityChangeThreshold * _velocityChangeThreshold)
            return true;

        return false;
    }

    // --- Client-authoritative: Owner -> Server ---

    [ServerRpc]
    private void ServerReceiveState(StateSnapshot reported, Channel channel = Channel.Unreliable)
    {
        if (reported.Tick <= _targetState.Tick)
            return; // stale, duplicate, or out-of-order report arriving late - discard it

        float dt = (reported.Tick - _targetState.Tick) * (float)TimeManager.TickDelta;

        if (!_receivedInitState || IsPlausible(_targetState, reported, dt))
        {
            _receivedInitState = true;
            // Accept: adopt the owner's reported state as the server's own, then tell everyone else.
            _targetState = reported;
            if (!_interpolateTransform)
                reported.ApplyTo(_scaledTransform);
            if (!_interpolateRigidbody && _scaledRigidbody != null)
                reported.ApplyTo(_scaledRigidbody);
            ObserversReceiveState(_targetState, Channel.Unreliable);
        }
        else
        {
            // Reject: ignore the report entirely, correct the owner back to server truth, and
            // make sure everyone else also has the correct (server) state.
            TargetForceState(Owner, _targetState);
            ObserversReceiveState(_targetState);
        }
    }

    private bool IsPlausible(StateSnapshot previous, StateSnapshot reported, float timeSinceLastUpdate)
    {
        if (reported.Velocity.sqrMagnitude > ScaledSpacePhysics.SpeedOfLight * ScaledSpacePhysics.SpeedOfLight)
            return false;
        if (!IsAccelerationPlausible(previous, reported, timeSinceLastUpdate))
            return false;
        if (!IsPositionDeltaPlausible(previous, reported, timeSinceLastUpdate))
            return false;

        return true;
    }

    private bool IsAccelerationPlausible(StateSnapshot previous, StateSnapshot reported, float timeSinceLastUpdate)
    {
        Vector3 worldVelocityDelta = reported.Velocity - previous.Velocity;
        worldVelocityDelta -= _scaledRigidbody.GetGravity().ToVector3() * timeSinceLastUpdate; // Remove velocity change due to gravity to only consider the acceleration the owner tried applying
        Vector3 localVelocityDelta = WorldToLocal(worldVelocityDelta, previous.Rotation);

        bool plausible = IsWithinAxisLimit(localVelocityDelta.x, _maxAccelerationPositive.x, _maxAccelerationNegative.x, timeSinceLastUpdate)
            && IsWithinAxisLimit(localVelocityDelta.y, _maxAccelerationPositive.y, _maxAccelerationNegative.y, timeSinceLastUpdate)
            && IsWithinAxisLimit(localVelocityDelta.z, _maxAccelerationPositive.z, _maxAccelerationNegative.z, timeSinceLastUpdate);
        if (!plausible && _logRejectedUpdates)
            Debug.Log(GameLog.ObjectLog(this, $"Velocity delta not plausible: {worldVelocityDelta} | maxs: {_maxAccelerationPositive} {_maxAccelerationNegative}"));

        return plausible;
    }

    private bool IsWithinAxisLimit(float velocityDelta, double maxPositiveAccel, double maxNegativeAccel, float timeSinceLastUpdate)
    {
        if (velocityDelta >= 0)
            return velocityDelta <= maxPositiveAccel * timeSinceLastUpdate * _leniency;
        else
            return -velocityDelta <= maxNegativeAccel * timeSinceLastUpdate * _leniency;
    }

    private bool IsPositionDeltaPlausible(StateSnapshot previous, StateSnapshot reported, float timeSinceLastUpdate)
    {
        Vector3 localVelocity = WorldToLocal(previous.Velocity, previous.Rotation);

        float maxDeltaX = GetMaxPositionDelta(localVelocity.x, _maxAccelerationPositive.x, _maxAccelerationNegative.x, timeSinceLastUpdate);
        float maxDeltaY = GetMaxPositionDelta(localVelocity.y, _maxAccelerationPositive.y, _maxAccelerationNegative.y, timeSinceLastUpdate);
        float maxDeltaZ = GetMaxPositionDelta(localVelocity.z, _maxAccelerationPositive.z, _maxAccelerationNegative.z, timeSinceLastUpdate);

        Vector3d gravityDelta = 0.5f * timeSinceLastUpdate * timeSinceLastUpdate * _scaledRigidbody.GetGravity();
        Vector3d localPositionDelta = WorldToLocal(reported.RealPosition - previous.RealPosition - gravityDelta, previous.Rotation);
        // Allow position deltas where the object accelerated with max acceleration in any direction between the previous state and reported state
        bool plausible = System.Math.Abs(localPositionDelta.x) <= maxDeltaX
            && System.Math.Abs(localPositionDelta.y) <= maxDeltaY
            && System.Math.Abs(localPositionDelta.z) <= maxDeltaZ;
        if (!plausible && _logRejectedUpdates)
            Debug.Log(GameLog.ObjectLog(this, $"Position delta not plausible: {localPositionDelta} | maxs: {maxDeltaX} {maxDeltaY} {maxDeltaZ}"));

        return plausible;
    }

    private float GetMaxPositionDelta(float localVelocity, float maxPositiveAcceleration, float maxNegativeAcceleration, float time)
    {
        float positiveDelta = localVelocity * time + 0.5f * maxPositiveAcceleration * time * time;
        float negativeDelta = localVelocity * time - 0.5f * maxNegativeAcceleration * time * time;

        return Mathf.Max(Mathf.Abs(positiveDelta), Mathf.Abs(negativeDelta)) * _leniency;
    }

    /// <summary>Projects a world-space Vector3 onto a rotation's local axes (same idea as
    /// Ship.AddRelativeForce's basis-vector projection, just the inverse direction).</summary>
    private static Vector3 WorldToLocal(Vector3 worldVector, Quaternion rotation)
    {
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 forward = rotation * Vector3.forward;

        return new Vector3(
            worldVector.x * right.x + worldVector.y * right.y + worldVector.z * right.z,
            worldVector.x * up.x + worldVector.y * up.y + worldVector.z * up.z,
            worldVector.x * forward.x + worldVector.y * forward.y + worldVector.z * forward.z
        );
    }

    /// <summary>Projects a world-space Vector3d onto a rotation's local axes (same idea as
    /// Ship.AddRelativeForce's basis-vector projection, just the inverse direction).</summary>
    private static Vector3d WorldToLocal(Vector3d worldVector, Quaternion rotation)
    {
        Vector3d right = Vector3d.right.Rotate(rotation);
        Vector3d up = Vector3d.up.Rotate(rotation);
        Vector3d forward = Vector3d.forward.Rotate(rotation);

        return new Vector3d(
            worldVector.x * right.x + worldVector.y * right.y + worldVector.z * right.z,
            worldVector.x * up.x + worldVector.y * up.y + worldVector.z * up.z,
            worldVector.x * forward.x + worldVector.y * forward.y + worldVector.z * forward.z
        );
    }

    // --- Receiving state (both modes) ---

    [ObserversRpc]
    private void ObserversReceiveState(StateSnapshot state, Channel channel = Channel.Unreliable)
    {
        if (_isSender)
            return;
        if (state.Tick <= _targetState.Tick)
            return; // discard out-of-order/duplicate/old data - only the most recent state matters
 
        bool snap = ShouldSnap(state);
        _targetState = state;
 
        if (!_interpolateTransform || snap)
            _targetState.ApplyTo(_scaledTransform);
        if (!_interpolateRigidbody && _scaledRigidbody != null)
            _targetState.ApplyTo(_scaledRigidbody);

    }

    /// <summary>Whether the gap between our current visual position/rotation and a newly
    /// received target is large enough that we should teleport instead of interpolating.
    /// Only meaningful when _interpolateTransform is on - otherwise state is always applied
    /// directly anyway.</summary>
    private bool ShouldSnap(StateSnapshot incoming)
    {
        if (!_interpolateTransform)
            return false;
 
        if (_snapPositionThreshold > 0.0)
        {
            if ((_scaledTransform.realPosition - incoming.RealPosition).sqrMagnitude > _snapPositionThreshold * _snapPositionThreshold)
                return true;
        }
 
        if (_snapRotationThreshold > 0f)
        {
            if (Mathf.Abs(Quaternion.Dot(_scaledTransform.transform.localRotation, incoming.Rotation)) < _snapRotationThreshold)
                return true;
        }
 
        return false;
    }


    [TargetRpc(ValidateTarget = false)]
    private void TargetForceState(NetworkConnection connection, StateSnapshot state)
    {
        _targetState = state;
        _targetState.ApplyTo(_scaledTransform);
        if (_scaledRigidbody != null)
            _targetState.ApplyTo(_scaledRigidbody);
    }
}