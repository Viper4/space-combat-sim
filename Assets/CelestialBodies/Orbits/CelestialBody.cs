using FishNet.Object;
using SpaceStuff;
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityRandom = UnityEngine.Random;
using FishNet;

[RequireComponent(typeof(ScaledTransform), typeof(ScaledRigidbody))]
public class CelestialBody : NetworkBehaviour
{
    [Header("References")]
    private const double V = 4.0 / 3.0 * Math.PI;
    private const double SolarRadius = 6.957e8;
    private const double SolarMass = 1.989e30;

    [HideInInspector]
    public ScaledTransform scaledTransform;
    private ScaledRigidbody _scaledRigidbody;
    private CelestialBodyGenerator _generator;
    private SpaceLight _spaceLight;

    [Header("Generation")]
    [SerializeField]
    private int _originalLayer;
    public GenerationSettings generationSettings;
    [HideInInspector]
    public bool generationSettingsFoldout;

    [Header("Gravity")]
    [ConditionalHide("gravity")]
    public GravitySettings gravitySettings;
    [HideInInspector]
    public bool gravitySettingsFoldout;

    [Header("Orbit")]
    [SerializeField]
    private CelestialBody _orbitTarget;
    [SerializeField]
    private bool _tidallyLocked = false;
    [SerializeField]
    private bool _overrideRotationAxis = false;

    private float _temperature;
    private Vector3d _scale = Vector3d.zero;

    private bool _initialized;
    private bool _orbitSet;
    public bool pauseUpdates = false;
    private bool _hasBaryCenter;

    [Header("Runtime State")]
    private bool _isServerOrOffline => IsServerInitialized || IsOffline;

    private void Awake()
    {
        scaledTransform = GetComponent<ScaledTransform>();
        _scaledRigidbody = GetComponent<ScaledRigidbody>();
        TryGetComponent(out _generator);
        TryGetComponent(out _spaceLight);
        if (_generator != null && _generator.originalShapeSettings != null)
        {
            scaledTransform.UseTerrainSurface(_generator.originalShapeSettings.radius);
        }

        if (InstanceFinder.IsOffline || InstanceFinder.IsServerStarted)
        {
            Init();
        }

        if (gravitySettings != null && gravitySettings.applyGravity)
        {
            ScaledSpacePhysics.Instance.GravityStep += ApplyGravity;
        }
    }

    private void OnEnable()
    {
        // Need to start orbit coroutine separate from Init since FishNet disables and reenables GameObjects on network startup
        if (_orbitTarget != null && !_orbitSet)
        {
            StartCoroutine(SetOrbitalVelocity());
        }
    }

    public override void OnStartServer()
    {
        base.OnStartServer();

        if (_generator != null)
        {
            InitializeObserversRpc(_scale.x, _scale.y, _scale.z, _scaledRigidbody.mass, _generator.GetSeeds());
        }
        else
        {
            InitializeObserversRpc(_scale.x, _scale.y, _scale.z, _scaledRigidbody.mass, null);
        }

        Debug.Log(GameLog.ObjectLog(this, $"Sent init data to observers."));
    }

    private void OnDestroy()
    {
        if (ScaledSpacePhysics.Instance != null)
        {
            ScaledSpacePhysics.Instance.GravityStep -= ApplyGravity;
        }
    }

    private void Init()
    {
        switch (generationSettings.bodyType)
        {
            case GenerationSettings.BodyType.Planet:
                // Generate random _scale
                float randomX;
                float randomY;
                float randomZ;
                if (generationSettings.sphere)
                {
                    randomX = randomY = randomZ = UnityRandom.Range(generationSettings.scaleRange[0].x, generationSettings.scaleRange[1].x);
                }
                else
                {
                    // Prevent extremely elongated objects (pancakes/needles)
                    float randomXt = UnityRandom.value;
                    float randomYt = UnityRandom.value;
                    float randomZt = UnityRandom.value;
                    int buckets = 3;
                    float bucketSize = 1f / buckets;
                    for (int i = 0; i < buckets; i++)
                    {
                        if (randomXt < (i + 1) * bucketSize)
                        {
                            randomYt = UnityRandom.Range(i * bucketSize, (i + 1) * bucketSize);
                            randomZt = UnityRandom.Range(i * bucketSize, (i + 1) * bucketSize);
                            break;
                        }
                    }
                    randomX = Mathf.Lerp(generationSettings.scaleRange[0].x, generationSettings.scaleRange[1].x, randomXt);
                    randomY = Mathf.Lerp(generationSettings.scaleRange[0].y, generationSettings.scaleRange[1].y, randomYt);
                    randomZ = Mathf.Lerp(generationSettings.scaleRange[0].z, generationSettings.scaleRange[1].z, randomZt);
                }
                _scale = new Vector3d(randomX, randomY, randomZ);

                float density = UnityRandom.Range(generationSettings.densityRange.x, generationSettings.densityRange.y);
                _scaledRigidbody.mass = density * V * _scale.x * _scale.y * _scale.z;
                break;
            case GenerationSettings.BodyType.Star:
                GenerationSettings.StarTypeRule[] rules = generationSettings.starDistributions;

                float totalWeight = 0f;
                foreach (var rule in rules)
                {
                    totalWeight += Mathf.Max(0f, rule.weight);
                }

                float roll = UnityRandom.Range(0f, totalWeight);
                float cumulative = 0f;
                GenerationSettings.StarTypeRule picked = rules[^1];

                foreach (var rule in rules)
                {
                    cumulative += Mathf.Max(0f, rule.weight);
                    if (roll <= cumulative)
                    {
                        picked = rule;
                        break;
                    }
                }

                float t = UnityRandom.value;
                double massInSolarMasses = Mathf.Lerp(picked.minMass, picked.maxMass, t);
                _scaledRigidbody.mass = massInSolarMasses * SolarMass;

                _temperature = Mathf.Lerp(picked.minTemperature, picked.maxTemperature, t);

                double radiusInMeters;
                if (!picked.setRadius)
                {
                    // Mass-luminosity relation (empirical, main sequence only):
                    //   M < 0.43 M☉  →  L = 0.23 * M^2.3
                    //   0.43–2 M☉    →  L = M^4
                    //   2–55 M☉      →  L = 1.4 * M^3.5
                    //   M > 55 M☉    →  L ≈ 32000 * M (Eddington-limited)
                    double L_solar;
                    if (massInSolarMasses < 0.43)
                    {
                        L_solar = 0.23 * Math.Pow(massInSolarMasses, 2.3);
                    }
                    else if (massInSolarMasses < 2.0)
                    {
                        L_solar = Math.Pow(massInSolarMasses, 4.0);
                    }
                    else if (massInSolarMasses < 55.0)
                    {
                        L_solar = 1.4 * Math.Pow(massInSolarMasses, 3.5);
                    }
                    else
                    {
                        L_solar = 32000.0 * massInSolarMasses;
                    }

                    // Convert to watts: L☉ = 3.828e26 W
                    const double solarLuminosity = 3.828e26;
                    double luminosity = L_solar * solarLuminosity;

                    // R = sqrt(L / (4π σ T⁴))
                    radiusInMeters = Math.Sqrt(luminosity / (4.0 * Math.PI * SpaceMath.stefanBoltzmann * Math.Pow(_temperature, 4.0)));
                }
                else
                {
                    double radiusInSolarRadii = Mathf.Lerp(picked.minRadius, picked.maxRadius, t);
                    radiusInMeters = radiusInSolarRadii * SolarRadius;
                }

                _scale = new Vector3d(radiusInMeters, radiusInMeters, radiusInMeters);

                if (_spaceLight != null)
                {
                    Color tint = Color.white;
                    if (picked.starType == GenerationSettings.StarType.CarbonStar)
                    {
                        tint = new Color(1f, 0.1f, 0.1f, 1f);
                    }

                    _spaceLight.SetTemperature(_temperature, tint);

                    if (!InstanceFinder.IsOffline)
                    {
                        Debug.Log(GameLog.ObjectLog(this, "Sent temperature to observers."));
                        SetSpaceLightObserversRpc(_temperature, tint);
                    }
                }
                break;
            case GenerationSettings.BodyType.BlackHole:

                break;
            default:
                break;
        }

        scaledTransform.realScale = _scale;
        UpdatePlanetInertia();

        Vector3 min = generationSettings.initialAngularVelocityRange[0];
        Vector3 max = generationSettings.initialAngularVelocityRange[1];

        _scaledRigidbody.angularVelocity = new Vector3(UnityRandom.Range(min.x, max.x), UnityRandom.Range(min.y, max.y), UnityRandom.Range(min.z, max.z));

        if (_generator != null)
        {
            _generator.Init();
        }

        _initialized = true;

        Debug.Log(GameLog.ObjectLog(this, $"Initialized locally."));
    }

    [ObserversRpc(ExcludeServer = true, BufferLast = true)]
    private void InitializeObserversRpc(double scaleX, double scaleY, double scaleZ, double mass, Vector3[] seeds)
    {
        Debug.Log(GameLog.ObjectLog(this, $"Initializing using server data."));
        scaledTransform.realScale = new Vector3d(scaleX, scaleY, scaleZ);
        _scaledRigidbody.mass = mass;
        UpdatePlanetInertia();
        if (_generator != null)
        {
            _generator.Init(seeds);
        }

        _initialized = true;
    }

    private void UpdatePlanetInertia()
    {
        if (generationSettings.bodyType == GenerationSettings.BodyType.Planet && _generator != null
            && _generator.originalShapeSettings != null)
            _scaledRigidbody.SetEllipsoidInertia(scaledTransform.realScale * _generator.originalShapeSettings.radius);
    }

    [ObserversRpc(ExcludeServer = true, BufferLast = true)]
    private void SetSpaceLightObserversRpc(float _temperature, Color tint)
    {
        if (_spaceLight != null)
        {
            _spaceLight.SetTemperature(_temperature, tint);
        }

        Debug.Log(GameLog.ObjectLog(this, $"Setting temperature using server data."));
    }

    public bool IsInitialized()
    {
        return _initialized;
    }

    public void SetBaryCenter()
    {
        _hasBaryCenter = true;
    }

    public void SetOrbit(CelestialBody toOrbit)
    {
        _orbitTarget = toOrbit;
        StartCoroutine(SetOrbitalVelocity());
    }

    /* shipMass * g = (shipMass * v^2) / distance
     * v = sqrt(distance * g)
     */
    private IEnumerator SetOrbitalVelocity()
    {
        yield return new WaitUntil(_orbitTarget.IsInitialized);

        Vector3d posA = scaledTransform.realPosition;
        Vector3d posB = _orbitTarget.scaledTransform.realPosition;
        Vector3d toCenter = posB - posA;
        double distance = toCenter.magnitude;
        if (_orbitTarget._orbitTarget == this)
        {
            if (_orbitSet)
            {
                yield break;
            }
            // Handle binary systems
            double massA = _scaledRigidbody.mass;
            double massB = _orbitTarget._scaledRigidbody.mass;
            Vector3d barycenter = ((posA * massA) + (posB * massB)) / (massA + massB);

            Vector3d rA = posA - barycenter;
            Vector3d rB = posB - barycenter;

            // orbital plane
            Vector3d axis = transform.up.ToVector3d();

            // Make sure axis isn't parallel to the separation vector
            if (Math.Abs(Vector3d.Dot(axis, toCenter.normalized)) > 0.99)
            {
                axis = transform.right.ToVector3d();
            }

            axis = axis.normalized;

            Vector3d dirA = Vector3d.Cross(axis, rA).normalized;
            Vector3d dirB = Vector3d.Cross(axis, rB).normalized;

            // Angular velocity of the binary system
            double omega = Math.Sqrt(
                SpaceMath.gravitation * (massA + massB) /
                Math.Pow(distance, 3)
            );

            double orbitalSpeedA = omega * rA.magnitude;
            double orbitalSpeedB = omega * rB.magnitude;

            // double gA = _orbitTarget.CalculateGravityAcceleration(posA);
            // double gB = CalculateGravityAcceleration(posB);

            // double orbitalSpeedA = Math.Sqrt(rA.magnitude * gA);
            // double orbitalSpeedB = Math.Sqrt(rB.magnitude * gB);

            Vector3d vA = dirA * orbitalSpeedA;
            Vector3d vB = dirB * orbitalSpeedB;

            _scaledRigidbody.velocity = vA;
            _orbitTarget._scaledRigidbody.velocity = vB;
            if (vA != _scaledRigidbody.velocity)
            {
                Debug.LogWarning(GameLog.ObjectLog(this, $"Reached speed limit when attempting to set orbital velocity for a binary system."));
            }
            if (vB != _orbitTarget._scaledRigidbody.velocity)
            {
                Debug.LogWarning(GameLog.ObjectLog(this, $"{_orbitTarget.name} reached speed limit when attempting to set orbital velocity for a binary system."));
            }
            _orbitSet = true;
            _orbitTarget._orbitSet = true;
            SetBaryCenter();
            _orbitTarget.SetBaryCenter();
            Debug.Log(GameLog.ObjectLog(this, $"Updated velocity to {_scaledRigidbody.velocity} {_scaledRigidbody.velocity.magnitude} m/s and {_orbitTarget.name}'s velocity to {_orbitTarget._scaledRigidbody.velocity} {_orbitTarget._scaledRigidbody.velocity.magnitude} m/s to orbit {_orbitTarget.name} for a binary system."));
            yield break;
        }

        yield return new WaitUntil(() => _orbitTarget._orbitSet);

        // Treat A as secondary body, B as primary
        Vector3 rotationAxis;
        // Get rotation axis to orbit in the direction of spin
        if (_orbitTarget._scaledRigidbody.angularVelocity.sqrMagnitude < 0.0000001)
        {
            rotationAxis = _orbitTarget.transform.up;
        }
        else
        {
            rotationAxis = _orbitTarget._scaledRigidbody.angularVelocity.normalized;
        }
        Vector3 perpendicular = Vector3.Cross(toCenter.ToVector3(), rotationAxis).normalized;

        double g = _orbitTarget.CalculateGravityAcceleration(scaledTransform.realPosition);

        Vector3d orbitVelocity = Math.Sqrt(distance * g) * perpendicular.ToVector3d();

        if (!_orbitTarget._hasBaryCenter)
        {
            // Inherit target's velocity to handle nested orbits
            orbitVelocity += _orbitTarget._scaledRigidbody.velocity;
        }
        _scaledRigidbody.velocity = orbitVelocity;
        if (orbitVelocity != _scaledRigidbody.velocity)
        {
            Debug.LogWarning(GameLog.ObjectLog(this, $"Reached speed limit when attempting to set orbital velocity."));
        }
        Debug.Log(GameLog.ObjectLog(this, $"Updated velocity to {_scaledRigidbody.velocity} {_scaledRigidbody.velocity.magnitude} m/s to orbit {_orbitTarget.name}."));

        if (_tidallyLocked)
        {
            // Set angular velocity so the body is always facing the orbit target
            float angularSpeed = (float)(orbitVelocity.magnitude / distance);
            Vector3 newRotationAxis;
            if (_overrideRotationAxis)
            {
                newRotationAxis = Vector3d.Cross(toCenter, orbitVelocity).normalized.ToVector3();
            }
            else
            {
                newRotationAxis = transform.up;
            }

            _scaledRigidbody.angularVelocity = newRotationAxis * angularSpeed;
        }
        _orbitSet = true;
    }

    private void UpdateTidalLock()
    {
        if (!_tidallyLocked || _orbitTarget == null || _overrideRotationAxis)
        {
            return;
        }

        Vector3d up = transform.up.ToVector3d();

        // Desired forward direction toward parent.
        Vector3d desiredForward = (_orbitTarget.scaledTransform.realPosition - scaledTransform.realPosition).normalized;

        // Project onto plane perpendicular to spin axis.
        desiredForward -= up * Vector3d.Dot(desiredForward, up);

        if (desiredForward.sqrMagnitude < 1e-10)
        {
            return;
        }

        desiredForward.Normalize();

        // Current forward projected onto same plane.
        Vector3d currentForward = transform.forward.ToVector3d();
        currentForward -= up * Vector3d.Dot(currentForward, up);
        currentForward.Normalize();

        // Signed angle around the spin axis.
        double angle = Math.Atan2(Vector3d.Dot(up, Vector3d.Cross(currentForward, desiredForward)), Vector3d.Dot(currentForward, desiredForward));

        // Orbital angular speed.
        double distance = (_orbitTarget.scaledTransform.realPosition - scaledTransform.realPosition).magnitude;

        double g = _orbitTarget.CalculateGravityAcceleration(scaledTransform.realPosition);

        double orbitalAngularSpeed = Math.Sqrt(g / distance);

        // Small correction to eliminate drift.
        const double correctionGain = 0.5;

        _scaledRigidbody.angularVelocity = (up * (orbitalAngularSpeed + (angle * correctionGain))).ToVector3();
    }

    private void FixedUpdate()
    {
        if (!_initialized || pauseUpdates)
        {
            return;
        }

        if (_isServerOrOffline && _tidallyLocked && !_overrideRotationAxis)
        {
            UpdateTidalLock();
        }

        if (_generator == null)
        {
            return;
        }

        Camera camera = Camera.main;
        bool needsLocalTerrain = scaledTransform.UsesLocalPhysicsFrame;
        bool needsRenderedTerrain = camera != null && FloatingWorldOrigin.Instance != null && scaledTransform.visible;
        if (needsLocalTerrain || needsRenderedTerrain)
        {
            if (!_generator.generated && generationSettings.autoGenerate)
            {
                _generator.GenerateCelestialBody();
                scaledTransform.ResetVisualComponents(_originalLayer);
                scaledTransform.UpdateVisualComponents();
                scaledTransform.UpdateRealRadius();
            }

            if (_generator.generated && !generationSettings.simple && needsRenderedTerrain)
            {
                if (_generator.UpdateQuadTrees(camera))
                {
                    scaledTransform.ResetVisualComponents(_originalLayer);
                    scaledTransform.UpdateVisualComponents();
                    scaledTransform.UpdateRealRadius();
                }
            }
        }
        else
        {
            if (_generator.generated)
            {
                _generator.DestroyGeneratedChunks();
            }
        }
    }

    public void ApplyGravity(ScaledRigidbody other)
    {
        if (!gravitySettings.applyGravity || other.id == _scaledRigidbody.id || (gravitySettings.affectedLayers.value & (1 << other.gameObject.layer)) == 0)
        {
            return;
        }

        Vector3d gravityDirection = (scaledTransform.realPosition - other.scaledTransform.realPosition).normalized;
        double acceleration = CalculateGravityAcceleration(other.scaledTransform.realPosition);

        other.AddGravity(gravityDirection * acceleration);
    }

    public double CalculateGravityAcceleration(Vector3d point)
    {
        // g = (Gm)/r^2
        // m = mass of body
        // r = distance between centers
        return SpaceMath.gravitation * _scaledRigidbody.mass / (scaledTransform.realPosition - point).sqrMagnitude;
    }
}
