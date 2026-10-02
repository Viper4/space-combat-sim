using System;
using System.Collections;
using FishNet.Object;
using SpaceStuff;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Events;
using Random = UnityEngine.Random;

[RequireComponent(typeof(ScaledRigidbody), typeof(RadarTarget))]
public class Ship : NetworkBehaviour
{
    private static readonly int _startupHash = Animator.StringToHash("Startup");
    
    [Header("Ship")]
    public ScaledRigidbody scaledRigidbody;
    public RadarTarget radarTarget;
    public StatSystem statSystem;
    public Shields shields;
    
[FormerlySerializedAs("networkScaledObject")]
    [SerializeField]
    private NetworkScaledObject _networkScaledObject;
[FormerlySerializedAs("alertSystem")]
    [SerializeField]
    private AlertSystem _alertSystem;
[FormerlySerializedAs("minImpulse")]
    [SerializeField]
    [Tooltip("Minimum collision impulse for ship to take damage")]
    private float _minImpulse = 5f;
    // Need separate scales since unity's impulse calculation is different from our custom scaled space one
[FormerlySerializedAs("unityCollideImpulseScale")]
    [SerializeField]
    private double _unityCollideImpulseScale = 0.01;
[FormerlySerializedAs("scaledCollideImpulseScale")]
    [SerializeField]
    private double _scaledCollideImpulseScale = 0.01;
[FormerlySerializedAs("maxLocalZ")]
    [SerializeField]
    [Tooltip("Local Z position at the front tip of the ship")]
    private float _maxLocalZ;
[FormerlySerializedAs("minRamAttenuation")]
    [SerializeField]
    [Tooltip("Collisions at the front of the ship multiply damage by this.")]
    private float _minRamAttenuation = 0.5f;
[FormerlySerializedAs("maxRamAttenuation")]
    [SerializeField]
    [Tooltip("Collisions at the back of the ship multiply damage by this.")]
    private float _maxRamAttenuation = 1.0f;
    private TargetingSystem _targetingSystem;

    [Header("Startup")]
    [SerializeField]
    private bool _startedOnAwake;
[FormerlySerializedAs("batteryStartClip")]
    [SerializeField]
    private AudioClip _batteryStartClip;
[FormerlySerializedAs("batteryOnIndicator")]
    [SerializeField]
    private GameObject _batteryOnIndicator;
[FormerlySerializedAs("batteryOffIndicator")]
    [SerializeField]
    private GameObject _batteryOffIndicator;
[FormerlySerializedAs("beepClip")]
    [SerializeField]
    private AudioClip _beepClip;
[FormerlySerializedAs("APUStartClip")]
    [SerializeField]
    private AudioClip _APUStartClip;
[FormerlySerializedAs("shutdownClip")]
    [SerializeField]
    private AudioClip _shutdownClip;
[FormerlySerializedAs("engineOnClip")]
    [SerializeField]
    private AudioClip _engineOnClip;
[FormerlySerializedAs("engineStartClip")]
    [SerializeField]
    private AudioClip _engineStartClip;
[FormerlySerializedAs("engineAmbientVolume")]
    [SerializeField]
    private float _engineAmbientVolume = 0.7f;
[FormerlySerializedAs("APUOnTimeRange")]
    [SerializeField]
    private Vector2 _APUOnTimeRange;
[FormerlySerializedAs("batteryOnEmission")]
    [SerializeField]
    [Tooltip("Radius to add to this RadarTarget's passive emission while battery is on.")]
    private float _batteryOnEmission = 50f;
[FormerlySerializedAs("APUStartedEmission")]
    [SerializeField]
    [Tooltip("Radius to add to this RadarTarget's passive emission while APU is started.")]
    private float _APUStartedEmission = 500f;
[FormerlySerializedAs("engineCruiseEmission")]
    [SerializeField]
    [Tooltip("Radius to add to this RadarTarget's passive emission while engine is started and in cruise.")]
    private float _engineCruiseEmission = 750f;
[FormerlySerializedAs("engineHighGEmission")]
    [SerializeField]
    [Tooltip("Radius to add to this RadarTarget's passive emission while engine is started and in high-g.")]
    private float _engineHighGEmission = 1500f;
[FormerlySerializedAs("shieldsEmission")]
    [SerializeField]
    [Tooltip("Radius to add to this RadarTarget's passive emission while shields are active.")]
    private float _shieldsEmission = 2000f;

    [HideInInspector]
    public bool isStarted = false;
    private bool _isBatteryOn;
    private bool _isAPUOn;
    private Coroutine _APUOnRoutine;
    private Coroutine _APUStartupRoutine;
    private Coroutine _APUShutdownRoutine;
    private bool _isEngineOn;
    private bool _engineStarted;
    private Coroutine _engineOnRoutine;
    private Coroutine _engineStartupRoutine;

    public UnityEvent OnAPUOn;
    public UnityEvent OnAPUOff;
    public UnityEvent OnStartupStart;
    public UnityEvent OnStartupEnd;
    public UnityEvent OnShutdownStart;
    public UnityEvent OnShutdownEnd;
    public UnityEvent OnEngineStart;
    public UnityEvent OnEngineStop;

    [Header("HUD/UI")]
    public GameObject hologramPrefab;
[FormerlySerializedAs("velocityDirectionPivot")]
    [SerializeField]
    private Transform _velocityDirectionPivot;
[FormerlySerializedAs("speedText")]
    [SerializeField]
    private TextMeshProUGUI _speedText;

    [Header("Visual/Audio effects")]
[FormerlySerializedAs("effectsAnimator")]
    [SerializeField]
    private Animator _effectsAnimator;
[FormerlySerializedAs("startAudioSource")]
    [SerializeField]
    private AudioSource _startAudioSource;
[FormerlySerializedAs("ambientAudioSources")]
    [SerializeField]
    private AudioSource[] _ambientAudioSources;
[FormerlySerializedAs("minAmbientVolumes")]
    [SerializeField]
    private float[] _minAmbientVolumes;
[FormerlySerializedAs("maxAmbientVolumes")]
    [SerializeField]
    private float[] _maxAmbientVolumes;
[FormerlySerializedAs("startupTexts")]
    [SerializeField]
    private TextMeshProUGUI[] _startupTexts;


[FormerlySerializedAs("inertialEffects")]
    [SerializeField]
    private InertialEffects _inertialEffects;
[FormerlySerializedAs("thrusterAudioSource")]
    [SerializeField]
    private AudioSource _thrusterAudioSource;
[FormerlySerializedAs("thrusterVolumeScale")]
    [SerializeField]
    private float _thrusterVolumeScale = 1.0f;
[FormerlySerializedAs("engineAmbientAudioSource")]
    [SerializeField]
    private AudioSource _engineAmbientAudioSource;
[FormerlySerializedAs("engineAmbientShutdownTime")]
    [SerializeField]
    private float _engineAmbientShutdownTime = 2.5f;
[FormerlySerializedAs("engineAudioSource")]
    [SerializeField]
    private AudioSource _engineAudioSource;
[FormerlySerializedAs("engineVolumeScale")]
    [SerializeField]
    private float _engineVolumeScale = 0.8f;
[FormerlySerializedAs("rocketTrail")]
    [SerializeField]
    private GameObject _rocketTrail;
[FormerlySerializedAs("engineTrailScale")]
    [SerializeField]
    private float _engineTrailScale = 1.0f;
[FormerlySerializedAs("normalEngineClip")]
    [SerializeField]
    private AudioClip _normalEngineClip;
[FormerlySerializedAs("launchEngineClip")]
    [SerializeField]
    private AudioClip _launchEngineClip;

    [Header("Ship controls")]
[FormerlySerializedAs("engineCruiseAcc")]
    [SerializeField]
    private float _engineCruiseAcc = 4f;
[FormerlySerializedAs("engineHighGAcc")]
    [SerializeField]
    private float _engineHighGAcc = 14f;
[FormerlySerializedAs("thrusterCruiseAcc")]
    [SerializeField]
    private float _thrusterCruiseAcc = 1f;
[FormerlySerializedAs("thrusterHighGAcc")]
    [SerializeField]
    private float _thrusterHighGAcc = 4f;
[FormerlySerializedAs("thrusterRadiusX")]
    [SerializeField]
    [Tooltip("Thruster distance from ship's x axis (Pitch)")]
    private float _thrusterRadiusX = 6f;
[FormerlySerializedAs("thrusterRadiusY")]
    [SerializeField]
    [Tooltip("Thruster distance from ship's y axis (Yaw)")]
    private float _thrusterRadiusY = 6f;
[FormerlySerializedAs("thrusterRadiusZ")]
    [SerializeField]
    [Tooltip("Thruster distance from ship's z axis (Roll)")]
    private float _thrusterRadiusZ = 1.5f;
[FormerlySerializedAs("thrusterCruiseAngAcc")]
    [SerializeField]
    private Vector3 _thrusterCruiseAngAcc;
[FormerlySerializedAs("thrusterHighGAngAcc")]
    [SerializeField]
    private Vector3 _thrusterHighGAngAcc;
    private bool _rollMode = true;
    private bool _highGMode = false;

    private bool _autoStabilizeRot = false;
    private bool _autoStabilizePos = false;
    private bool _useRelativeVelocity = false;
    private Vector3 _stableVelocity;
    private Vector3 _stableLocalVelocity;
    private Vector3 _stableLocalAngularVelocity;

    private bool _matchTargetLinearVelocity = false;
    private bool _matchTargetAngularVelocity = false;
    private float _matchDistance = -1.0f;


[FormerlySerializedAs("autoD")]
    [SerializeField]
    [Range(0, 1000)]
    private float _autoP, _autoI, _autoD;
    private PIDController _xRotatePID;
    private PIDController _yRotatePID;
    private PIDController _zRotatePID;

    private PIDController _xMovePID;
    private PIDController _yMovePID;
    private PIDController _zMovePID;


[FormerlySerializedAs("matchDistanceD")]
    [SerializeField]
    [Range(0, 1000)]
    private float _matchDistanceP, _matchDistanceI, _matchDistanceD;
    private PIDController _matchDistancePID;

    private Vector3 _moveInput;
    private Vector3 _lookInput;

    private bool _moving = false;
    private bool _rotating = false;

    [Header("Fuel")]
[FormerlySerializedAs("idleFuelConsumption")]
    [SerializeField]
    [Tooltip("Fuel consumption rate while idling in kg/s.")]
    private float _idleFuelConsumption = 0.1f;
[FormerlySerializedAs("maxFuelConsumption")]
    [SerializeField]
    [Tooltip("Fuel consumption rate while at max thrust in kg/s.")]
    private float _maxFuelConsumption = 10f;
[FormerlySerializedAs("fuelConsumptionFactor")]
    [SerializeField]
    [Tooltip("Exponential factor in _fuel consumption formula.")]
    private float _fuelConsumptionFactor = 1.6f;
    private float _fuel;
[FormerlySerializedAs("maxFuel")]
    [SerializeField]
    [Tooltip("Max _fuel capacity in kg.")]
    private float _maxFuel = 5000f;
[FormerlySerializedAs("fuelIndicator")]
    [SerializeField]
    private SliderIndicator _fuelIndicator;
    private double _baseMass;

    private bool _IsOwnerOrOffline => IsOwner || IsOffline;

    private void Awake()
    {
        scaledRigidbody = GetComponent<ScaledRigidbody>();
        radarTarget = GetComponent<RadarTarget>();

        float mass = (float)scaledRigidbody.mass;
        Vector3 inertiaTensor = scaledRigidbody.attachedRigidbody.inertiaTensor;
        _thrusterCruiseAngAcc = new Vector3(
            _thrusterCruiseAcc * _thrusterRadiusX * mass / inertiaTensor.x,
            _thrusterCruiseAcc * _thrusterRadiusY * mass / inertiaTensor.y,
            _thrusterCruiseAcc * _thrusterRadiusZ * mass / inertiaTensor.z
        );

        _thrusterHighGAngAcc = new Vector3(
            _thrusterHighGAcc * _thrusterRadiusX * mass / inertiaTensor.x,
            _thrusterHighGAcc * _thrusterRadiusY * mass / inertiaTensor.y,
            _thrusterHighGAcc * _thrusterRadiusZ * mass / inertiaTensor.z
        );
        _xRotatePID = new PIDController(_autoP, _autoI, _autoD);
        _yRotatePID = new PIDController(_autoP, _autoI, _autoD);
        _zRotatePID = new PIDController(_autoP, _autoI, _autoD);

        _xMovePID = new PIDController(_autoP, _autoI, _autoD);
        _yMovePID = new PIDController(_autoP, _autoI, _autoD);
        _zMovePID = new PIDController(_autoP, _autoI, _autoD);

        _matchDistancePID = new PIDController(_matchDistanceP, _matchDistanceI, _matchDistanceD);
        if (IsOffline)
        {
            scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
        }
        _fuel = _maxFuel;
        _fuelIndicator.UpdateUI(_fuel, _maxFuel);

        _baseMass = scaledRigidbody.mass;

        if (TryGetComponent(out _targetingSystem))
        {
            _targetingSystem.OnTargetChange += SetTargetMatchDistance;
        }

        if (PlayerInfoRelay.Instance != null)
            PlayerInfoRelay.Instance.OnPlayerInfoChanged += UpdateShipName;

        if (_startedOnAwake)
        {
            SetBatteryOn(true);
            _isAPUOn = true;
            _isEngineOn = true;
            StartAPU();
            SetEngineStarted(true);
        }
        else if (IsOffline)
        {
            OnShutdownEnd?.Invoke(); // Update UI elements active state
        }
        UpdateNetworkMaxAcceleration();
    }

    public override void OnStartServer()
    {
        base.OnStartServer();

        scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
    }

    public override void OnStartClient()
    {
        base.OnStartClient();

        UpdateShipName();
        if (IsOwner)
        {
            OnShutdownEnd?.Invoke(); // Update UI elements active state
        }
    }

    private void OnDestroy()
    {
        scaledRigidbody.OnScaledCollisionEnter -= OnScaledCollide;
        if (_targetingSystem != null)
        {
            _targetingSystem.OnTargetChange -= SetTargetMatchDistance;
        }

        if (PlayerInfoRelay.Instance != null)
            PlayerInfoRelay.Instance.OnPlayerInfoChanged -= UpdateShipName;
    }

    private void UpdateShipName()
    {
        if (PlayerRegistry.TryGetPlayer(Owner.ClientId, out PlayerInfo playerInfo))
        {
            name = playerInfo.Username;
        }
    }

    private void ReadLocalInput()
    {
        _moveInput = Vector3.zero;
        _lookInput = Vector2.zero;
        if (GameManager.Instance.IsPaused)
            return;

        _moveInput = GameManager.Instance.inputActions.Player.Move.ReadValue<Vector3>();
        if (Cursor.lockState == CursorLockMode.Locked)
        {
            _lookInput = GameManager.Instance.inputActions.Player.Look.ReadValue<Vector2>();
            _lookInput *= GameManager.Instance.GetRangedSettingValue("Sensitivity") * GameManager.Instance.sensitivityScale;
        }
    }

    private float CalculateFuelBurn(double input, double maxInput)
    {
        float t = (float)Math.Pow(Math.Abs(input) / maxInput, _fuelConsumptionFactor);
        return Mathf.Lerp(0.0f, _maxFuelConsumption, t);
    }

    private void ApplyForceAndTorque()
    {
        // Calculate local force to apply
        Vector3 desiredMove = Vector3.ClampMagnitude(_moveInput, 1f); // Prevent from _moving faster than max force allows
        _moving = desiredMove.x != 0 || desiredMove.y != 0 || desiredMove.z != 0;
        
        if (_autoStabilizePos)
        {
            Vector3 stableFinalLocalVel = desiredMove * (float)(scaledRigidbody.velocity.sqrMagnitude + 1.0);
            if (!_moving && _targetingSystem != null && _targetingSystem.LockedTarget != null)
            {
                bool shouldUpdateLocalVel = false;
                Vector3 desiredWorldVel = Vector3.zero;
                if (_matchTargetLinearVelocity)
                {
                    desiredWorldVel += _targetingSystem.LockedTarget.scaledRigidbody.velocity.ToVector3();
                    shouldUpdateLocalVel = true;
                }

                if (_matchDistance > 0)
                {
                    Vector3d toTarget = _targetingSystem.LockedTarget.scaledRigidbody.scaledTransform.realPosition - scaledRigidbody.scaledTransform.realPosition;
                    double distance = toTarget.magnitude;
                    double distanceError = distance - _matchDistance;
                    if (distance > 0.001)
                    {
                        Vector3 targetDirection = (toTarget / distance).ToVector3();
                        float closingSpeed = _matchDistancePID.GetOutput((float)distanceError, Time.fixedDeltaTime);
                        desiredWorldVel += targetDirection * closingSpeed;
                        shouldUpdateLocalVel = true;
                    }
                }

                if (shouldUpdateLocalVel)
                    stableFinalLocalVel += transform.InverseTransformDirection(desiredWorldVel);
            }
            else
            {
                // Add local desired move velocity for PID to move to
                if (_useRelativeVelocity)
                {
                    stableFinalLocalVel += _stableLocalVelocity;
                }
                else
                {
                    // _stableVelocity is in world coords, convert to local
                    stableFinalLocalVel += transform.InverseTransformDirection(_stableVelocity);
                }
            }

            Vector3 localVelocity = transform.InverseTransformDirection(scaledRigidbody.velocity.ToVector3());
            Vector3 error = stableFinalLocalVel - localVelocity;

            float fx = _xMovePID.GetOutput(error.x, Time.fixedDeltaTime);
            float fy = _yMovePID.GetOutput(error.y, Time.fixedDeltaTime);
            float fz = _zMovePID.GetOutput(error.z, Time.fixedDeltaTime);
            desiredMove = new Vector3(fx, fy, fz);
            desiredMove = Vector3.ClampMagnitude(desiredMove, 1f);
        }

        // Engine can only move ship forward so use engine for +z and thrusters for -z
        Vector3d finalAcc;
        if (_highGMode)
        {
            finalAcc = new Vector3d(
                desiredMove.x * _thrusterHighGAcc,
                desiredMove.y * _thrusterHighGAcc,
                desiredMove.z > 0 ? desiredMove.z * _engineHighGAcc : desiredMove.z * _thrusterHighGAcc
            );
        }
        else
        {
            finalAcc = new Vector3d(
                desiredMove.x * _thrusterCruiseAcc,
                desiredMove.y * _thrusterCruiseAcc,
                desiredMove.z > 0 ? desiredMove.z * _engineCruiseAcc : desiredMove.z * _thrusterCruiseAcc
            );
        }

        if (finalAcc.sqrMagnitude > 0.0001)
            scaledRigidbody.AddRelativeForce(finalAcc, ForceMode.Acceleration);

        _fuel -= (CalculateFuelBurn(finalAcc.x, _engineHighGAcc)
                + CalculateFuelBurn(finalAcc.y, _engineHighGAcc)
                + CalculateFuelBurn(finalAcc.z, _engineHighGAcc)) * Time.fixedDeltaTime;

        // Calculate local torque to apply
        Vector3d desiredRotate;

        // Rotation inputs for pitch and roll
        Vector2 desiredLook = Vector2.ClampMagnitude(_lookInput, 1f); // Prevent from _rotating faster than max torque allows
        desiredRotate = new Vector3d(-desiredLook.y, 0.0, 0.0);
        if (_rollMode)
            desiredRotate.z = -desiredLook.x;
        else
            desiredRotate.y = desiredLook.x;
        _rotating = _lookInput.x != 0 || _lookInput.y != 0;

        if (_autoStabilizeRot && !_rotating)
        {
            Vector3 localAngularVelocity = transform.InverseTransformDirection(scaledRigidbody.angularVelocity);
            Vector3 finalStableLocalAngVel = _stableLocalAngularVelocity;
            if (_matchTargetAngularVelocity && _targetingSystem != null && _targetingSystem.LockedTarget != null)
            {
                finalStableLocalAngVel = transform.InverseTransformDirection(_targetingSystem.LockedTarget.scaledRigidbody.angularVelocity);
            }
            Vector3 error = finalStableLocalAngVel - localAngularVelocity;

            float tx = _xRotatePID.GetOutput(error.x, Time.fixedDeltaTime);
            float ty = _yRotatePID.GetOutput(error.y, Time.fixedDeltaTime);
            float tz = _zRotatePID.GetOutput(error.z, Time.fixedDeltaTime);
            desiredRotate = new Vector3d(tx, ty, tz);
            desiredRotate = Vector3d.ClampMagnitude(desiredRotate, 1f);
        }

        Vector3d finalAngAcc;
        if (_highGMode)
        {
            finalAngAcc = new Vector3d(
                desiredRotate.x * _thrusterHighGAngAcc.x,
                desiredRotate.y * _thrusterHighGAngAcc.y,
                desiredRotate.z * _thrusterHighGAngAcc.z
            );
        }
        else
        {
            finalAngAcc = new Vector3d(
                desiredRotate.x * _thrusterCruiseAngAcc.x,
                desiredRotate.y * _thrusterCruiseAngAcc.y,
                desiredRotate.z * _thrusterCruiseAngAcc.z
            );
        }

        if (finalAngAcc.sqrMagnitude > double.Epsilon)
        {
            scaledRigidbody.AddRelativeTorque(finalAngAcc, ForceMode.Acceleration);
        }
        _fuel -= (CalculateFuelBurn(finalAngAcc.x, _thrusterHighGAngAcc.x) 
                + CalculateFuelBurn(finalAngAcc.y, _thrusterHighGAngAcc.y) 
                + CalculateFuelBurn(finalAngAcc.z, _thrusterHighGAngAcc.z)) * Time.fixedDeltaTime;

        if (_IsOwnerOrOffline)
        {
            UpdateOwnerEffects(finalAcc, desiredRotate, finalAngAcc);
        }
        else
        {
            UpdateServerEffects(finalAcc);
        }
    }

    private void FixedUpdate()
    {
        if (!_IsOwnerOrOffline && !IsServerInitialized)
            return;
        
        if (_IsOwnerOrOffline)
            ReadLocalInput();

        if (!isStarted)
        {
            if (_IsOwnerOrOffline)
            {
                UpdateOwnerEffects(Vector3d.zero, Vector3d.zero, Vector3d.zero);
            }
            else
            {
                UpdateServerEffects(Vector3d.zero);
            }
            return;
        }

        if (_engineStarted)
        {
            if (_IsOwnerOrOffline)
                ApplyForceAndTorque(); // NetworkScaledObject should handle syncing stuff to server
            _fuel -= _idleFuelConsumption * Time.fixedDeltaTime * 2f;
        }
        else
        {
            _fuel -= _idleFuelConsumption * Time.fixedDeltaTime;
            if (_IsOwnerOrOffline)
            {
                UpdateOwnerEffects(Vector3d.zero, Vector3d.zero, Vector3d.zero);
            }
            else
            {
                UpdateServerEffects(Vector3d.zero);
            }
        }
        
        if (_fuel <= 0f)
        {
            _fuel = 0f;
            Shutdown(true);
            SetBatteryOn(false);
        }
        scaledRigidbody.mass = _baseMass + _fuel;
    }
    
    [ObserversRpc(ExcludeServer = true, ExcludeOwner = true, BufferLast = true)]
    private void SetRocketTrailActiveObserversRpc(bool active)
    {
        if (_rocketTrail.activeSelf != active)
        {
            _rocketTrail.SetActive(active);
        }
    }

    [ObserversRpc(ExcludeServer = true, ExcludeOwner = true)]
    private void SetRocketTrailScaleObserversRpc(float scale)
    {
        _rocketTrail.transform.localScale = scale * Vector3.one;
    }

    private void UpdateServerEffects(Vector3d finalAcc)
    {
        // Visual effects for force
        bool hasForce = finalAcc.sqrMagnitude > 0.0001;

        if (hasForce && finalAcc.z > 0.0)
        {
            // Main engine effects
            float t = (float)finalAcc.z / _engineHighGAcc;
            if (!_rocketTrail.activeSelf)
            {
                _rocketTrail.SetActive(true);
                SetRocketTrailActiveObserversRpc(true);
            }
            float scale = t * _engineTrailScale;
            _rocketTrail.transform.localScale = scale * Vector3.one;
            SetRocketTrailScaleObserversRpc(scale);
        }
        else if (_rocketTrail.activeSelf)
        {
            _rocketTrail.SetActive(false);
            SetRocketTrailActiveObserversRpc(false);
        }
    }

    private void UpdateOwnerEffects(Vector3d finalAcc, Vector3d desiredRotate, Vector3d finalAngAcc)
    {
        _fuelIndicator.UpdateUI(_fuel, _maxFuel);
        if (_alertSystem != null)
        {
            float fuelPercent = _fuel / _maxFuel;
            if (fuelPercent < 0.05f)
            {
                _alertSystem.SetAlert("Bingo Fuel", true);
            }
            else if (fuelPercent < 0.25f)
            {
                _alertSystem.SetAlert("Low Fuel", true);
            }
            else
            {
                _alertSystem.SetAlert("Low Fuel", false);
                _alertSystem.SetAlert("Bingo Fuel", false);
            }
        }
        // Visual effects for force
        bool hasForce = finalAcc.sqrMagnitude > 0.0001;
        bool usingThrusters =
                Math.Abs(finalAcc.x) > 0.001 ||
                Math.Abs(finalAcc.y) > 0.001 ||
                finalAcc.z < 0.0;
        if (hasForce)
        {
            bool usingMainEngine = finalAcc.z > 0.0;

            // Thruster audio
            if (usingThrusters)
            {
                double magnitude = finalAcc.magnitude;

                _thrusterAudioSource.transform.localPosition = new Vector3(
                    -(float)(finalAcc.x / magnitude) * _thrusterRadiusX,
                    -(float)(finalAcc.y / magnitude) * _thrusterRadiusY,
                    -(float)(finalAcc.z / magnitude) * _thrusterRadiusZ
                );
                _thrusterAudioSource.volume = (float)magnitude / _thrusterHighGAcc * _thrusterVolumeScale;
            }

            // Main engine effects
            if (usingMainEngine)
            {
                float t = (float)finalAcc.z / _engineHighGAcc;
                if (!_rocketTrail.activeSelf)
                {
                    _rocketTrail.SetActive(true);
                }
                _rocketTrail.transform.localScale = t * _engineTrailScale * Vector3.one;
                _engineAudioSource.clip = _highGMode ? _launchEngineClip : _normalEngineClip;
                _engineAudioSource.volume = t * _engineVolumeScale;
                if (!_engineAudioSource.isPlaying)
                    _engineAudioSource.Play();
            }
            else if (_rocketTrail.activeSelf)
            {
                _engineAudioSource.volume = 0f;
                _rocketTrail.SetActive(false);
            }
        }
        else if (_rocketTrail.activeSelf)
        {
            _engineAudioSource.volume = 0f;
            _rocketTrail.SetActive(false);
        }
        
        // Audio effects for torque
        bool hasTorque = desiredRotate.sqrMagnitude > 0.0001;
        if (hasTorque)
        {
            if (!hasForce)
            {
                _thrusterAudioSource.transform.position = transform.position;
                _thrusterAudioSource.volume = (float)desiredRotate.magnitude * _thrusterVolumeScale;
            }
            else
            {
                _thrusterAudioSource.volume = Mathf.Max(_thrusterAudioSource.volume, (float)desiredRotate.magnitude * _thrusterVolumeScale);
            }
        }
        else if (!usingThrusters)
        {
            _thrusterAudioSource.volume = 0f;
        }

        // Update speed HUD UI
        _speedText.text = "SPD " + SpaceMath.SpeedToFormattedString(scaledRigidbody.velocity.magnitude, "F2");
        if (scaledRigidbody.velocity != Vector3d.zero)
            _velocityDirectionPivot.rotation = Quaternion.LookRotation(scaledRigidbody.velocity.ToVector3(), transform.up);

        // Update inertial effects
        if (_inertialEffects != null)
        {
            _inertialEffects.UpdateEffects(finalAcc.ToVector3(), finalAngAcc.ToVector3(), transform.InverseTransformDirection(scaledRigidbody.angularVelocity));
        }
    }

    private void ApplyDamageLocally(float damage, Vector3 contactPoint)
    {
        if (shields != null)
            shields.Damage(damage, contactPoint);
        else
            statSystem.Damage(damage);
    }

    [ObserversRpc]
    private void ApplyCollideDamageToObservers(float damage, Vector3 contactPoint)
    {
        ApplyDamageLocally(damage, contactPoint);
    }

    private void OnScaledCollide(ScaledSpacePhysics.CollisionInfo collisionInfo)
    {
        if (!IsServerInitialized && !IsOffline)
            return;

        // if (collisionInfo.transformB.CompareTag("Projectile") || collisionInfo.transformB.CompareTag("Torpedo"))
        //     return;

        double sqrImpulse = _scaledCollideImpulseScale * collisionInfo.impulse.sqrMagnitude / (scaledRigidbody.mass * scaledRigidbody.mass);
        if (sqrImpulse < _minImpulse * _minImpulse)
            return;

        // Ram attenuation
        Vector3d relativeCollisionPoint = collisionInfo.contactPoint - scaledRigidbody.scaledTransform.realPosition;
        float t = Mathf.Clamp01((-(float)relativeCollisionPoint.z + _maxLocalZ) / (2f * _maxLocalZ));
        float attenuation = Mathf.Lerp(_minRamAttenuation, _maxRamAttenuation, t);
        float damage = (float)(attenuation * sqrImpulse);

        Vector3 renderContactPoint = (collisionInfo.contactPoint - FloatingWorldOrigin.Instance.scaledTransform.realPosition).ToVector3();
        if (!IsOffline)
            ApplyCollideDamageToObservers(damage, renderContactPoint);
        else
            ApplyDamageLocally(damage, renderContactPoint);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (!IsServerInitialized && !IsOffline)
            return;

        // if (collision.transform.CompareTag("Projectile") || collision.transform.CompareTag("Torpedo"))
        //     return;

        Vector3 impulse = collision.impulse;
        double sqrImpulse = _unityCollideImpulseScale * impulse.sqrMagnitude / (scaledRigidbody.mass * scaledRigidbody.mass);
        if (sqrImpulse < _minImpulse * _minImpulse)
            return;

        ContactPoint contact = collision.GetContact(0);
        if (contact.separation < 0f)
        {
            Vector3 direction = collision.transform.position - transform.position;
            scaledRigidbody.scaledTransform.realPosition += (direction.normalized * contact.separation).ToVector3d();
        }

        // Ram attenuation
        Vector3 relativeCollisionPoint = contact.point - transform.position;
        float t = Mathf.Clamp01((-relativeCollisionPoint.z + _maxLocalZ) / (2f * _maxLocalZ));
        float attenuation = Mathf.Lerp(_minRamAttenuation, _maxRamAttenuation, t);
        float damage = (float)(attenuation * Math.Sqrt(sqrImpulse));
        if (!IsOffline)
            ApplyCollideDamageToObservers(damage, contact.point);
        else
            ApplyDamageLocally(damage, contact.point);
    }

    [ServerRpc]
    private void SendAutoRotStabilizationToServer(bool _autoStabilizeRot)
    {
        this._autoStabilizeRot = _autoStabilizeRot;
    }

    public void SetAutoRotStabilization(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _autoStabilizeRot = state == 1;
        if (IsOwner)
            SendAutoRotStabilizationToServer(_autoStabilizeRot);
    }

    [ServerRpc]
    private void SendAutoPosStabilizationToServer(bool _autoStabilizePos)
    {
        this._autoStabilizePos = _autoStabilizePos;
    }

    public void SetAutoPosStabilization(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _autoStabilizePos = state == 1;
        if (IsOwner)
            SendAutoPosStabilizationToServer(_autoStabilizePos);
    }

    [ServerRpc]
    private void SendRelativeVelocityToServer(bool _useRelativeVelocity)
    {
        this._useRelativeVelocity = _useRelativeVelocity;
    }

    public void ToggleRelativeVelocity(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _useRelativeVelocity = state == 1;
        if (IsOwner)
            SendRelativeVelocityToServer(_useRelativeVelocity);
    }

    public void SetStableConfiguration(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        if (state == 0)
        {
            _stableVelocity = Vector3.zero;
            _stableLocalVelocity = Vector3.zero;
            _stableLocalAngularVelocity = Vector3.zero;
        }
        else
        {
            if (_useRelativeVelocity)
            {
                _stableLocalVelocity = transform.InverseTransformDirection(scaledRigidbody.velocity.ToVector3());
            }
            else
            {
                _stableVelocity = scaledRigidbody.velocity.ToVector3();
            }
            _stableLocalAngularVelocity = transform.InverseTransformDirection(scaledRigidbody.angularVelocity);
        }
    }

    [ServerRpc]
    private void SendRollYawToggleToServer(bool _rollMode)
    {
        this._rollMode = _rollMode;
    }

    public void ToggleRollYaw(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _rollMode = state == 0;
        if (IsOwner)
            SendRollYawToggleToServer(_rollMode);
    }

    private void UpdateNetworkMaxAcceleration()
    {
        Vector3 negativeMax;
        Vector3 positiveMax;
        if (_highGMode)
        {
            negativeMax = Vector3.one * _thrusterHighGAcc;
            positiveMax = negativeMax;
            positiveMax.z = _engineHighGAcc;
        }
        else
        {
            negativeMax = Vector3.one * _thrusterCruiseAcc;
            positiveMax = negativeMax;
            positiveMax.z = _engineCruiseAcc;
        }
        _networkScaledObject.SetMaxAcceleration(positiveMax, negativeMax);
    }

    [ServerRpc]
    private void SetHighGModeServerRpc(bool _highGMode)
    {
        this._highGMode = _highGMode;
        UpdateNetworkMaxAcceleration();
        UpdatePassiveEmission();
    }

    public void ToggleHighGMode(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _highGMode = state == 1;
        if (IsOwner)
            SetHighGModeServerRpc(_highGMode);
        UpdatePassiveEmission();
    }

    [ServerRpc]
    private void SetMatchTargetAngularVelocityServerRpc(bool value)
    {
        this._matchTargetLinearVelocity = value;
    }

    public void ToggleMatchTargetAngularVelocity(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _matchTargetAngularVelocity = state == 1;
        if (IsOwner)
            SetMatchTargetAngularVelocityServerRpc(_matchTargetAngularVelocity);
    }

    [ServerRpc]
    private void SetMatchTargetLinearVelocityServerRpc(bool value)
    {
        this._matchTargetLinearVelocity = value;
    }

    public void ToggleMatchTargetLinearVelocity(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        _matchTargetLinearVelocity = state == 1;
        if (IsOwner)
            SetMatchTargetLinearVelocityServerRpc(_matchTargetLinearVelocity);
    }

    [ServerRpc]
    private void SetMatchTargetDistance(float distance)
    {
        this._matchDistance = distance;
    }

    private void SetTargetMatchDistance()
    {
        if (!_IsOwnerOrOffline)
            return;
        if (_matchDistance < 0)
            return;
        if (_targetingSystem != null && _targetingSystem.LockedTarget != null)
        {
            _matchDistance = (float)(_targetingSystem.LockedTarget.scaledRigidbody.scaledTransform.realPosition - scaledRigidbody.scaledTransform.realPosition).magnitude;
            if (IsOwner)
                SetMatchTargetDistance(_matchDistance);
        }
    }

    public void ToggleMatchTargetDistance(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        if (state == 0)
        {
            _matchDistance = -1;
        }
        else
        {
            _matchDistance = 0;
            SetTargetMatchDistance();
        }
    }

    public void ToggleBattery(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        if (state == 0)
        {
            if (isStarted)
            {
                Shutdown(true);
            }
            SetBatteryOn(false);
        }
        else
        {
            if (_fuel <= 0f)
                return;
            _startAudioSource.PlayOneShot(_batteryStartClip);
            SetBatteryOn(true);
        }
    }

    public void ToggleAPU(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        switch (state)
        {
            case 0:
                if (isStarted)
                {
                    Shutdown(false);
                }
                else
                {
                    if (_APUOnRoutine != null)
                    {
                        StopCoroutine(_APUOnRoutine);
                        _APUOnRoutine = null;
                    }
                    if (_APUStartupRoutine != null)
                    {
                        StopCoroutine(_APUStartupRoutine);
                        _APUStartupRoutine = null;
                    }
                    _isAPUOn = false;
                    OnAPUOff?.Invoke();
                }
                break;
            case 1:
                if (!_isBatteryOn || isStarted || _APUStartupRoutine != null)
                    return;
                _APUOnRoutine ??= StartCoroutine(TurnAPUOn());
                break;
            case 2:
                StartAPU();
                break;
        }
    }

    public void ToggleEngine(int state)
    {
        if (!_IsOwnerOrOffline)
            return;
        switch (state)
        {
            case 0:
                if (_engineStarted)
                {
                    ShutdownEngine();
                }
                else
                {
                    if (_engineOnRoutine != null)
                    {
                        StopCoroutine(_engineOnRoutine);
                        _engineOnRoutine = null;
                    }
                    if (_engineStartupRoutine != null)
                    {
                        StopCoroutine(_engineStartupRoutine);
                        _engineStartupRoutine = null;
                    }
                    _isEngineOn = false;
                }
                break;
            case 1:
                if (_engineStarted || !isStarted)
                    return;
                _engineOnRoutine ??= StartCoroutine(EngineOnRoutine());
                break;
            case 2:
                StartEngine();
                break;
        }
    }

    public void UpdatePassiveEmission()
    {
        float emissionRadius = 0f;
        if (_isBatteryOn)
            emissionRadius += _batteryOnEmission;
        if (isStarted)
            emissionRadius += _APUStartedEmission;
        if (_engineStarted)
            emissionRadius += _highGMode ? _engineHighGEmission : _engineCruiseEmission;
        if (shields.IsActive)
            emissionRadius += _shieldsEmission;
        if (emissionRadius <= 0)
        {
            radarTarget.SetEmissionActive(false);
            Debug.Log(GameLog.ObjectLog(this, $"Disabled passive emission trigger."));
        }
        else
        {
            radarTarget.SetEmissionActive(true);
            radarTarget.SetEmissionTriggerRadius(emissionRadius);
            Debug.Log(GameLog.ObjectLog(this, $"Updated passive emission radius to {emissionRadius}."));
        }
    }

    [ServerRpc]
    private void ServerReceiveBatteryOn(bool value)
    {
        _isBatteryOn = value;
        UpdatePassiveEmission();
    }

    [ServerRpc]
    private void ServerReceiveStarted(bool value)
    {
        isStarted = value;
        if (!value)
            _isAPUOn = false;
        UpdatePassiveEmission();
        ObserversReceiveStarted(value);
    }

    [ServerRpc]
    private void ServerReceiveEngineOn(bool value)
    {
        _engineStarted = value;
        if (!value)
            _isEngineOn = false;
        UpdatePassiveEmission();
    }

    [ObserversRpc(ExcludeOwner = true, ExcludeServer = true)]
    private void ObserversReceiveStarted(bool value)
    {
        isStarted = value;
    }

    private void SetBatteryOn(bool value)
    {
        if (_isBatteryOn == value)
            return;
        _isBatteryOn = value;
        _batteryOnIndicator.SetActive(value);
        _batteryOffIndicator.SetActive(!value);
        UpdatePassiveEmission();
        if (IsOwner && !IsServerInitialized)
            ServerReceiveBatteryOn(value);
    }

    private void SetAPUStarted(bool value)
    {
        isStarted = value;
        if (!value)
            _isAPUOn = false;
        UpdatePassiveEmission();
        if (IsOwner && !IsServerInitialized)
            ServerReceiveStarted(value);
    }

    private void SetEngineStarted(bool value)
    {
        _engineStarted = value;
        if (!value)
            _isEngineOn = false;
        UpdatePassiveEmission();
        if (IsOwner && !IsServerInitialized)
            ServerReceiveEngineOn(value);
    }

    private IEnumerator TurnAPUOn()
    {
        if (_fuel <= 0f)
            yield break;
        _startAudioSource.clip = _beepClip;
        _startAudioSource.Play();
        yield return new WaitForSeconds(Random.Range(_APUOnTimeRange.x, _APUOnTimeRange.y));
        _startAudioSource.PlayOneShot(_beepClip);
        _isAPUOn = true;
        _APUOnRoutine = null;
        OnAPUOn?.Invoke();
    }

    private IEnumerator APUStartup()
    {
        if (_fuel <= 0f)
            yield break;
        yield return new WaitUntil(() => _isAPUOn);
        OnStartupStart?.Invoke();
        _startAudioSource.clip = _APUStartClip;
        _startAudioSource.Play();
        _effectsAnimator.SetTrigger(_startupHash);
        for(int i = 0; i < _startupTexts.Length; i++)
        {
            _startupTexts[i].text = "INITIALIZING...";
        }
        yield return new WaitForEndOfFrame();
        AnimatorStateInfo animatorStateInfo = _effectsAnimator.GetCurrentAnimatorStateInfo(0);
        float t = animatorStateInfo.normalizedTime;
        while (animatorStateInfo.IsName("Startup") && t < 1f)
        {
            for (int i = 0; i < _ambientAudioSources.Length; i++)
            {
                _ambientAudioSources[i].volume = Mathf.Lerp(_minAmbientVolumes[i], _maxAmbientVolumes[i], t);
            }
            yield return new WaitForEndOfFrame();
            animatorStateInfo = _effectsAnimator.GetCurrentAnimatorStateInfo(0);
            t = animatorStateInfo.normalizedTime;
        }
        for (int i = 0; i < _ambientAudioSources.Length; i++)
        {
            _ambientAudioSources[i].volume = _maxAmbientVolumes[i];
        }
        SetAPUStarted(true);
        _APUStartupRoutine = null;
        OnStartupEnd?.Invoke();
    }

    private IEnumerator ShutdownAPURoutine(bool instant)
    {
        OnShutdownStart?.Invoke();
        _startAudioSource.clip = _shutdownClip;
        _startAudioSource.Play();
        ShutdownEngine();
        if (instant)
        {
            for (int i = 0; i < _ambientAudioSources.Length; i++)
            {
                _ambientAudioSources[i].volume = 0;
            }
            SetAPUStarted(false);
            _APUShutdownRoutine = null;
            OnShutdownEnd?.Invoke();
            OnAPUOff?.Invoke();
            yield break;
        }
        for(int i = 0; i < _startupTexts.Length; i++)
        {
            _startupTexts[i].text = "SHUTTING DOWN...";
        }
        _effectsAnimator.SetTrigger("Shutdown");
        yield return new WaitForEndOfFrame();
        AnimatorStateInfo animatorStateInfo = _effectsAnimator.GetCurrentAnimatorStateInfo(0);
        float t = animatorStateInfo.normalizedTime;
        while (animatorStateInfo.IsName("Shutdown") && t < 1f)
        {
            for (int i = 0; i < _ambientAudioSources.Length; i++)
            {
                _ambientAudioSources[i].volume = Mathf.Lerp(_maxAmbientVolumes[i], _minAmbientVolumes[i], t);
            }
            yield return new WaitForEndOfFrame();
            animatorStateInfo = _effectsAnimator.GetCurrentAnimatorStateInfo(0);
            t = animatorStateInfo.normalizedTime;
        }
        for (int i = 0; i < _ambientAudioSources.Length; i++)
        {
            _ambientAudioSources[i].volume = 0;
        }
        SetAPUStarted(false);
        _APUShutdownRoutine = null;
        OnShutdownEnd?.Invoke();
        OnAPUOff?.Invoke();
    }

    public void StartAPU()
    {
        if (!_IsOwnerOrOffline || !_isBatteryOn || isStarted || _APUStartupRoutine != null || _fuel <= 0f)
            return;
        _APUStartupRoutine = StartCoroutine(APUStartup());
    }

    private void ResetAllCoroutines()
    {
        StopAllCoroutines();
        _APUOnRoutine = null;
        _APUStartupRoutine = null;
        _engineOnRoutine = null;
        _engineStartupRoutine = null;
    }

    public void Shutdown(bool instant)
    {
        if (!_IsOwnerOrOffline || !isStarted || _APUShutdownRoutine != null)
            return;
        ResetAllCoroutines();
        _APUShutdownRoutine = StartCoroutine(ShutdownAPURoutine(instant));
    }

    private IEnumerator EngineOnRoutine()
    {
        if (_fuel <= 0f)
            yield break;
        _startAudioSource.PlayOneShot(_beepClip);
        _startAudioSource.clip = _engineOnClip;
        _startAudioSource.Play();
        yield return new WaitWhile(() => _startAudioSource.isPlaying);
        _startAudioSource.PlayOneShot(_beepClip);
        _isEngineOn = true;
        _engineOnRoutine = null;
    }

    private IEnumerator EngineStartRoutine()
    {
        if (_fuel <= 0f)
            yield break;
        yield return new WaitUntil(() => _isEngineOn);
        _engineAmbientAudioSource.PlayOneShot(_engineStartClip, 0.9f);
        float timer = 0f;
        _engineAmbientAudioSource.volume = 0f;
        _engineAmbientAudioSource.pitch = 1f;
        _engineAmbientAudioSource.Play();
        while(timer < _engineStartClip.length)
        {
            timer += Time.deltaTime;
            _engineAmbientAudioSource.volume = _engineAmbientVolume * timer / _engineStartClip.length;
            yield return null;
        }
        SetEngineStarted(true);
        _engineStartupRoutine = null;
        OnEngineStart?.Invoke();
    }

    private void StartEngine()
    {
        if (!_IsOwnerOrOffline || !isStarted || _engineStarted || _engineStartupRoutine != null || _fuel <= 0f)
            return;
        StartCoroutine(EngineStartRoutine());
    }

    private IEnumerator SlowDownEngineAudio()
    {
        float timer = 0f;
        while(timer < _engineAmbientShutdownTime)
        {
            timer += Time.deltaTime;
            float t = 1f - timer / _engineAmbientShutdownTime;
            _engineAmbientAudioSource.volume = _engineAmbientVolume * t;
            _engineAmbientAudioSource.pitch = t;
            yield return null;
        }
        _engineAmbientAudioSource.Stop();
    }

    private void ShutdownEngine()
    {
        if (!_IsOwnerOrOffline || !_engineStarted)
            return;
        if (_engineStartupRoutine != null)
        {
            StopCoroutine(_engineStartupRoutine);
            _engineStartupRoutine = null;
        }
        StartCoroutine(SlowDownEngineAudio());
        SetEngineStarted(false);
        OnEngineStop?.Invoke();
    }
}