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
        /// <summary>Tick within the owner's report stream, or sequence within the server's replication stream.</summary>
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
    [SerializeField]
    private bool _clientAuthoritative = false;

    [Tooltip("How many times per second to send state updates.")]
    [SerializeField]
    private float _sendRate = 20f;

    [SerializeField]
    private bool _interpolateTransform;

    [SerializeField]
    private bool _interpolateRigidbody;

    [SerializeField]
    private float _interpolationSpeed = 1f;

    [Header("Bandwidth reduction")]
    [Tooltip("Skip sending a tick's update if position hasn't changed by at least this much (real-space units) since the last send.")]
    [SerializeField]
    private float _positionChangeThreshold = 0.01f;

    [Tooltip("Skip sending a tick's update if the dot product between rotation and last send's rotation is less than this.")]
    [SerializeField]
    [Range(0f, 1f)]
    private float _rotationChangeThreshold = 0.99f; // Quaternion.dot of 1 = 0 degrees, 0 = 180 degrees, -1 = 360 degrees

    [Tooltip("Skip sending a tick's update if velocity/angular velocity haven't changed by at least this much since the last send.")]
    [SerializeField]
    private float _velocityChangeThreshold = 0.01f;

    [Header("Snap correction")]
    [Tooltip("If the receiver's current real-space position is farther than this from a newly received target, teleport straight to it instead of interpolating. Set to 0 or less to always interpolate (no snapping).")]
    [SerializeField]
    private double _snapPositionThreshold = 50.0;

    [Tooltip("If the dot product between the receiver's current rotation and a newly received target is less than this, snap straight to it instead of interpolating.")]
    [SerializeField]
    [Range(0f, 1f)]
    private float _snapRotationThreshold = 0.5f;

    [ConditionalHide("_clientAuthoritative")]
    [Header("Client-authoritative validation")]
    [Tooltip("Max acceleration (units/sec^2) allowed on each LOCAL axis in the positive direction.")]
    [SerializeField]
    private Vector3 _maxAccelerationPositive = new(10.0f, 10.0f, 100.0f);

    [ConditionalHide("_clientAuthoritative")]
    [Tooltip("Max acceleration (units/sec^2) allowed on each LOCAL axis in the negative direction.")]
    [SerializeField]
    private Vector3 _maxAccelerationNegative = new(10.0f, 10.0f, 10.0f);

    [ConditionalHide("_clientAuthoritative")]
    [Tooltip("Extra multiplier on max possible acceleration/distance, to give _leniency for lag/jitter.")]
    [SerializeField]
    private float _leniency = 1.5f;

    [ConditionalHide("_clientAuthoritative")]
    [Tooltip("Log details when a client-authoritative report is rejected. Leave off in normal play - this runs at send rate and allocates strings.")]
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

    private const double MaxReportIntervalSeconds = 0.5;
    private StateSnapshot _serverState;
    private StateSnapshot _observerTarget;
    private bool _hasObserverTarget;
    private uint _serverBaselineTick;
    private uint _ownerStartServerTick;
    private uint _lastOwnerTick;
    private uint _ownerRevision;
    private NetworkConnection _serverOwner;
    private uint _ownerStartTick;
    private bool _ownerHasBaseline;

    private StateSnapshot _lastSentState;
    private bool _hasSentState;

    private bool IsSender => (_clientAuthoritative && IsOwner) || (!_clientAuthoritative && IsServerInitialized);

    private void Awake()
    {
        _scaledTransform = GetComponent<ScaledTransform>();
        _scaledRigidbody = GetComponent<ScaledRigidbody>(); // may be null, that's fine
    }

    public override void OnStartNetwork()
    {
        base.OnStartNetwork();
        _hasObserverTarget = false;
        _hasSentState = false;
        _ownerHasBaseline = false;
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
        base.OnStartServer();
        _serverState = StateSnapshot.Capture(_scaledTransform, _scaledRigidbody, 0);
        _ownerRevision = 0;
        _lastOwnerTick = 0;
        _ownerStartServerTick = _serverBaselineTick = TimeManager.LocalTick;
        _serverOwner = Owner;
    }

    public override void OnOwnershipServer(NetworkConnection prevOwner)
    {
        base.OnOwnershipServer(prevOwner);
        if (!_clientAuthoritative || _serverOwner == Owner)
        {
            return;
        }

        _serverOwner = Owner;
        _hasSentState = false;
        ResetOwnerBaseline();
        if (Owner.IsValid && !Owner.IsHost && NetworkObject.Observers.Contains(Owner))
        {
            TargetForceState(Owner, _serverState, _ownerRevision, true);
        }
    }

    public override void OnOwnershipClient(NetworkConnection prevOwner)
    {
        base.OnOwnershipClient(prevOwner);
        if (!IsServerInitialized && !IsOwner)
        {
            _ownerHasBaseline = false;
        }
    }

    public override void OnSpawnServer(NetworkConnection connection)
    {
        base.OnSpawnServer(connection);
        if (connection.IsHost)
        {
            return;
        }

        bool ownerBaseline = _clientAuthoritative && connection == Owner;
        if (ownerBaseline)
        {
            ResetOwnerBaseline();
        }

        TargetForceState(connection, _serverState, _ownerRevision, ownerBaseline);
    }

    private void FixedUpdate()
    {
        if (IsOffline || IsServerInitialized || IsSender || !_hasObserverTarget)
        {
            return;
        }
        float t = Time.fixedDeltaTime * _interpolationSpeed;
        if (_interpolateTransform)
        {
            _scaledTransform.realPosition = Vector3d.MoveTowards(_scaledTransform.realPosition, _observerTarget.RealPosition, t);
            _scaledTransform.transform.localRotation = Quaternion.RotateTowards(_scaledTransform.transform.localRotation, _observerTarget.Rotation, t);
            _scaledTransform.realScale = Vector3d.MoveTowards(_scaledTransform.realScale, _observerTarget.RealScale, t);
        }

        if (_interpolateRigidbody && _scaledRigidbody != null)
        {
            _scaledRigidbody.velocity = Vector3d.MoveTowards(_scaledRigidbody.velocity, _observerTarget.Velocity.ToVector3d(), t);
            _scaledRigidbody.angularVelocity = Vector3.MoveTowards(_scaledRigidbody.angularVelocity, _observerTarget.AngularVelocity, t);
        }
    }

    private void OnTick()
    {
        uint tick = TimeManager.LocalTick;
        if (!IsSender || tick % _ticksPerSend != 0)
        {
            return;
        }

        bool remoteOwner = !IsServerInitialized;
        uint ownerTick = unchecked(tick - _ownerStartTick);
        if (remoteOwner && (!_ownerHasBaseline || ownerTick == 0))
        {
            return;
        }

        StateSnapshot snapshot = StateSnapshot.Capture(_scaledTransform, _scaledRigidbody, ownerTick);
        // Owner reports double as a heartbeat so loss or idling cannot leave the validation baseline stale.
        bool send = remoteOwner || ShouldSend(snapshot);
        if (!remoteOwner)
        {
            SetServerState(snapshot, send);
        }
        if (!send)
        {
            return;
        }
        _lastSentState = snapshot;
        _hasSentState = true;
        if (remoteOwner)
        {
            ServerReceiveState(snapshot, _ownerRevision);
        }
        else
        {
            ObserversReceiveState(_serverState);
        }
    }

    private void SetServerState(StateSnapshot state, bool advanceSequence)
    {
        state.Tick = advanceSequence ? unchecked(_serverState.Tick + 1) : _serverState.Tick;
        _serverState = state;
    }

    /// <summary>Dirty check so we don't burn bandwidth resending state that hasn't
    /// meaningfully changed since the last send.</summary>
    private bool ShouldSend(StateSnapshot current)
    {
        if (!_hasSentState)
        {
            return true;
        }

        if ((current.RealPosition - _lastSentState.RealPosition).ToVector3().sqrMagnitude > _positionChangeThreshold * _positionChangeThreshold)
        {
            return true;
        }

        if (Mathf.Abs(Quaternion.Dot(current.Rotation, _lastSentState.Rotation)) < _rotationChangeThreshold)
        {
            return true;
        }

        if ((current.Velocity - _lastSentState.Velocity).sqrMagnitude > _velocityChangeThreshold * _velocityChangeThreshold)
        {
            return true;
        }

        if ((current.AngularVelocity - _lastSentState.AngularVelocity).sqrMagnitude > _velocityChangeThreshold * _velocityChangeThreshold)
        {
            return true;
        }

        return false;
    }

    // --- Client-authoritative: Owner -> Server ---

    [ServerRpc]
    private void ServerReceiveState(StateSnapshot reported, uint revision, Channel channel = Channel.Unreliable, NetworkConnection sender = null)
    {
        if (!_clientAuthoritative || sender == null || sender != Owner || revision != _ownerRevision
            || !IsNewerTick(reported.Tick, _lastOwnerTick))
        {
            return;
        }

        uint serverTick = TimeManager.LocalTick;
        uint serverElapsedTicks = unchecked(serverTick - _serverBaselineTick);
        if (serverElapsedTicks == 0)
        {
            return;
        }

        uint ownerElapsedTicks = unchecked(reported.Tick - _lastOwnerTick);
        uint serverStreamTicks = unchecked(serverTick - _ownerStartServerTick);
        double elapsed = ownerElapsedTicks * TimeManager.TickDelta;
        if (elapsed > MaxReportIntervalSeconds
            || ownerElapsedTicks > (ulong)serverElapsedTicks + _ticksPerSend
            || IsNewerTick(reported.Tick, unchecked(serverStreamTicks + _ticksPerSend))
            || (_lastOwnerTick != 0 && ownerElapsedTicks < _ticksPerSend)
            || !IsPlausible(_serverState, reported, (float)elapsed))
        {
            ResetOwnerBaseline();
            ApplyState(_serverState);
            TargetForceState(sender, _serverState, _ownerRevision, true);
            ObserversReceiveState(_serverState, Channel.Reliable);
            return;
        }

        _lastOwnerTick = reported.Tick;
        _serverBaselineTick = serverTick;
        reported.Rotation = reported.Rotation.normalized;
        SetServerState(reported, true);
        ApplyState(_serverState);
        ObserversReceiveState(_serverState);
    }

    private void ResetOwnerBaseline()
    {
        _ownerRevision = unchecked(_ownerRevision + 1);
        _lastOwnerTick = 0;
        _ownerStartServerTick = _serverBaselineTick = TimeManager.LocalTick;
        SetServerState(_serverState, true);
    }

    private void ApplyState(StateSnapshot state)
    {
        state.ApplyTo(_scaledTransform);
        if (_scaledRigidbody != null)
        {
            state.ApplyTo(_scaledRigidbody);
        }
    }

    internal static bool IsNewerTick(uint candidate, uint previous) => unchecked((int)(candidate - previous)) > 0;

    private bool IsPlausible(StateSnapshot previous, StateSnapshot reported, float timeSinceLastUpdate)
    {
        if (!float.IsFinite(timeSinceLastUpdate) || timeSinceLastUpdate <= 0f || !HasValidSnapshotValues(previous, reported))
        {
            return false;
        }

        Vector3d gravity = _scaledRigidbody != null ? _scaledRigidbody.GetGravity() : Vector3d.zero;
        return IsAccelerationPlausible(previous, reported, gravity, timeSinceLastUpdate)
            && IsPositionDeltaPlausible(previous, reported, gravity, timeSinceLastUpdate);
    }

    internal static bool HasValidSnapshotValues(StateSnapshot previous, StateSnapshot reported)
    {
        double speedLimit = ScaledSpacePhysics.SpeedOfLight;
        Vector3d velocity = reported.Velocity.ToVector3d();
        float rotationNorm = Quaternion.Dot(reported.Rotation, reported.Rotation);
        if (!IsFinite(reported.RealPosition) || !IsFinite(reported.RealScale)
            || reported.RealScale.x <= 0 || reported.RealScale.y <= 0 || reported.RealScale.z <= 0
            || reported.RealScale.x != previous.RealScale.x || reported.RealScale.y != previous.RealScale.y
            || reported.RealScale.z != previous.RealScale.z
            || !IsFinite(velocity) || !IsFinite(reported.AngularVelocity.ToVector3d())
            || !float.IsFinite(rotationNorm) || Mathf.Abs(rotationNorm - 1f) > 0.01f
            || velocity.sqrMagnitude >= speedLimit * speedLimit)
        {
            return false;
        }

        return true;
    }

    private static bool IsFinite(Vector3d value) =>
        double.IsFinite(value.x) && double.IsFinite(value.y) && double.IsFinite(value.z);

    private bool IsAccelerationPlausible(StateSnapshot previous, StateSnapshot reported, Vector3d gravity, float timeSinceLastUpdate)
    {
        Vector3 worldVelocityDelta = reported.Velocity - previous.Velocity;
        worldVelocityDelta -= gravity.ToVector3() * timeSinceLastUpdate;
        Vector3 localVelocityDelta = WorldToLocal(worldVelocityDelta, previous.Rotation);

        bool plausible = IsWithinAxisLimit(localVelocityDelta.x, _maxAccelerationPositive.x, _maxAccelerationNegative.x, timeSinceLastUpdate)
            && IsWithinAxisLimit(localVelocityDelta.y, _maxAccelerationPositive.y, _maxAccelerationNegative.y, timeSinceLastUpdate)
            && IsWithinAxisLimit(localVelocityDelta.z, _maxAccelerationPositive.z, _maxAccelerationNegative.z, timeSinceLastUpdate);
        if (!plausible && _logRejectedUpdates)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Velocity delta not plausible: {worldVelocityDelta} | maxs: {_maxAccelerationPositive} {_maxAccelerationNegative}"));
        }

        return plausible;
    }

    private bool IsWithinAxisLimit(float velocityDelta, double maxPositiveAccel, double maxNegativeAccel, float timeSinceLastUpdate)
    {
        if (velocityDelta >= 0)
        {
            return velocityDelta <= maxPositiveAccel * timeSinceLastUpdate * _leniency;
        }
        else
        {
            return -velocityDelta <= maxNegativeAccel * timeSinceLastUpdate * _leniency;
        }
    }

    private bool IsPositionDeltaPlausible(StateSnapshot previous, StateSnapshot reported, Vector3d gravity, float timeSinceLastUpdate)
    {
        Vector3d localVelocity = WorldToLocal(previous.Velocity.ToVector3d(), previous.Rotation);

        Vector3d gravityDelta = 0.5f * timeSinceLastUpdate * timeSinceLastUpdate * gravity;
        Vector3d localPositionDelta = WorldToLocal(reported.RealPosition - previous.RealPosition - gravityDelta, previous.Rotation);
        bool plausible = IsWithinPositionLimit(localPositionDelta.x, localVelocity.x, _maxAccelerationPositive.x, _maxAccelerationNegative.x, timeSinceLastUpdate)
            && IsWithinPositionLimit(localPositionDelta.y, localVelocity.y, _maxAccelerationPositive.y, _maxAccelerationNegative.y, timeSinceLastUpdate)
            && IsWithinPositionLimit(localPositionDelta.z, localVelocity.z, _maxAccelerationPositive.z, _maxAccelerationNegative.z, timeSinceLastUpdate);
        if (!plausible && _logRejectedUpdates)
        {
            Debug.Log(GameLog.ObjectLog(this, $"Position delta not plausible: {localPositionDelta} | elapsed: {timeSinceLastUpdate}"));
        }

        return plausible;
    }

    private bool IsWithinPositionLimit(double displacement, double velocity, float positiveAcceleration, float negativeAcceleration, float elapsed)
    {
        // Network ticks can straddle a Unity fixed step at either end of the report interval.
        double earliestDrift = velocity * Mathf.Max(0f, elapsed - Time.fixedDeltaTime);
        double latestDrift = velocity * (elapsed + Time.fixedDeltaTime);
        double accelerationFactor = 0.5d * (elapsed + Time.fixedDeltaTime) * (elapsed + (2d * Time.fixedDeltaTime)) * _leniency;
        double positionTolerance = 0.01d + (System.Math.Abs(latestDrift) * 1e-7d);
        double minimum = System.Math.Min(earliestDrift, latestDrift) - (negativeAcceleration * accelerationFactor) - positionTolerance;
        double maximum = System.Math.Max(earliestDrift, latestDrift) + (positiveAcceleration * accelerationFactor) + positionTolerance;
        return displacement >= minimum && displacement <= maximum;
    }

    /// <summary>Projects a world-space Vector3 onto a rotation's local axes (same idea as
    /// Ship.AddRelativeForce's basis-vector projection, just the inverse direction).</summary>
    private static Vector3 WorldToLocal(Vector3 worldVector, Quaternion rotation)
    {
        Vector3 right = rotation * Vector3.right;
        Vector3 up = rotation * Vector3.up;
        Vector3 forward = rotation * Vector3.forward;

        return new Vector3(
            (worldVector.x * right.x) + (worldVector.y * right.y) + (worldVector.z * right.z),
            (worldVector.x * up.x) + (worldVector.y * up.y) + (worldVector.z * up.z),
            (worldVector.x * forward.x) + (worldVector.y * forward.y) + (worldVector.z * forward.z)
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
            (worldVector.x * right.x) + (worldVector.y * right.y) + (worldVector.z * right.z),
            (worldVector.x * up.x) + (worldVector.y * up.y) + (worldVector.z * up.z),
            (worldVector.x * forward.x) + (worldVector.y * forward.y) + (worldVector.z * forward.z)
        );
    }

    // --- Receiving state (both modes) ---

    [ObserversRpc]
    private void ObserversReceiveState(StateSnapshot state, Channel channel = Channel.Unreliable)
    {
        if (IsServerInitialized || IsSender || (_hasObserverTarget && !IsNewerTick(state.Tick, _observerTarget.Tick)))
        {
            return;
        }

        bool snap = ShouldSnap(state);
        _observerTarget = state;
        _hasObserverTarget = true;

        if (!_interpolateTransform || snap)
        {
            state.ApplyTo(_scaledTransform);
        }
        if ((!_interpolateRigidbody || snap) && _scaledRigidbody != null)
        {
            state.ApplyTo(_scaledRigidbody);
        }
    }

    /// <summary>Whether the gap between our current visual position/rotation and a newly
    /// received target is large enough that we should teleport instead of interpolating.
    /// Only meaningful when _interpolateTransform is on - otherwise state is always applied
    /// directly anyway.</summary>
    private bool ShouldSnap(StateSnapshot incoming)
    {
        if (!_interpolateTransform)
        {
            return false;
        }

        if (_snapPositionThreshold > 0.0)
        {
            if ((_scaledTransform.realPosition - incoming.RealPosition).sqrMagnitude > _snapPositionThreshold * _snapPositionThreshold)
            {
                return true;
            }
        }

        if (_snapRotationThreshold > 0f)
        {
            if (Mathf.Abs(Quaternion.Dot(_scaledTransform.transform.localRotation, incoming.Rotation)) < _snapRotationThreshold)
            {
                return true;
            }
        }

        return false;
    }

    [TargetRpc(ValidateTarget = false)]
    private void TargetForceState(NetworkConnection connection, StateSnapshot state, uint revision, bool ownerBaseline)
    {
        if (IsServerInitialized || (_hasObserverTarget && IsNewerTick(_observerTarget.Tick, state.Tick)))
        {
            return;
        }

        if (ownerBaseline)
        {
            if (_ownerHasBaseline && !IsNewerTick(revision, _ownerRevision))
            {
                return;
            }

            _ownerRevision = revision;
            _ownerStartTick = TimeManager.LocalTick;
            _ownerHasBaseline = true;
        }
        _observerTarget = state;
        _hasObserverTarget = true;
        ApplyState(state);
    }
}
