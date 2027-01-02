using System;
using System.Collections;
using System.IO;
using FishNet;
using UnityEngine;
using UnityEngine.SceneManagement;
using SpaceStuff;

[DefaultExecutionOrder(32000)]
public sealed class PlanetaryBenchmarkRunner : MonoBehaviour
{
    private const string LaunchArgument = "--redshift-benchmark";
    private const float FrameBudgetMs = 1000f / 60f;
    private const int WarmupFrames = 30;
    private const int FramesPerPhase = 180;
    private static PlanetaryBenchmarkRunner _active;
    private CelestialBody _body;
    private FloatingWorldOrigin _origin;
    private Ship _ship;
    private Camera _camera;
    private BenchmarkReport _report;
    private BenchmarkPhaseSamples _activeSamples;
    private readonly FrameTiming[] _timings = new FrameTiming[1];
    private double _referenceRadius;
    private bool _started;
    private bool _waiting;
    private bool _traceRunning;
    private int _routePhaseIndex;
    private float _routeAmount;
    private Vector3 _initialCameraPosition;
    private Quaternion _initialCameraRotation;
    private Vector3d _initialOriginPosition;
    private Vector3d _initialOriginVelocity;
    private Vector3 _initialOriginAngularVelocity;
    private Quaternion _initialOriginRotation;
    private float _initialTimeScale;
    private bool _timeScaleCaptured;
    private bool _cameraPoseCaptured;
    private string _abortReason;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartIfRequested()
    {
        if (Array.IndexOf(Environment.GetCommandLineArgs(), LaunchArgument) < 0 || _active != null) return;
        GameObject host = new("Planetary Benchmark Runner");
        DontDestroyOnLoad(host);
        _active = host.AddComponent<PlanetaryBenchmarkRunner>();
        _active.BeginReport();
        if (SceneManager.GetActiveScene().name == "MainScene") _active.QueueMainSceneStart();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (_traceRunning && SceneManager.GetActiveScene().name != "MainScene") _abortReason = "MainScene unloaded during the benchmark trace.";
        if (scene.name == "MainScene") QueueMainSceneStart();
    }

    private void QueueMainSceneStart()
    {
        if (_started || _waiting) return;
        _waiting = true;
        StartCoroutine(WaitForMainSceneReady());
    }

    public static void AddCounter(string phaseId, string counterName, long amount = 1)
    {
        if (_active != null && _active._activeSamples != null && string.Equals(_active._currentPhaseId, phaseId, StringComparison.Ordinal))
            _active._activeSamples.AddCounter(counterName, amount);
    }

    private string _currentPhaseId;

    private IEnumerator WaitForMainSceneReady()
    {
        for (int attempt = 0; attempt < 600; attempt++)
        {
            if (SceneManager.GetActiveScene().name != "MainScene")
            {
                _waiting = false;
                yield break;
            }
            _camera = Camera.main;
            if (_camera != null && !_cameraPoseCaptured)
            {
                _initialCameraPosition = _camera.transform.position;
                _initialCameraRotation = _camera.transform.rotation;
                _cameraPoseCaptured = true;
            }
            GameObject moon = GameObject.Find("Moon 1");
            _body = moon != null ? moon.GetComponent<CelestialBody>() : null;
            _origin = FloatingWorldOrigin.Instance;
            _ship = _origin != null ? _origin.GetComponent<Ship>() : null;
            if (!InstanceFinder.IsOffline)
            {
                SaveAbortedReport("The planetary benchmark is limited to an offline session.");
                yield break;
            }
            if (_camera != null && _origin != null && _origin.scaledTransform != null && _origin.scaledRigidbody != null && _ship != null && _body != null && _body.scaledTransform != null && _body.scaledTransform.realRadius > 0.0)
            {
                if (_ship.isStarted)
                {
                    SaveAbortedReport("The offline Gunship must be unpowered before the benchmark trace starts.");
                    yield break;
                }
                _started = true;
                _waiting = false;
                _referenceRadius = _body.scaledTransform.realRadius;
                _report.referenceRadiusMeters = _referenceRadius;
                _initialOriginPosition = _origin.scaledTransform.realPosition;
                _initialOriginVelocity = _origin.scaledRigidbody.velocity;
                _initialOriginAngularVelocity = _origin.scaledRigidbody.angularVelocity;
                _initialOriginRotation = _origin.transform.rotation;
                _initialTimeScale = Time.timeScale;
                _timeScaleCaptured = true;
                _report.initialTimeScale = _initialTimeScale;
                Time.timeScale = 0f;
                _report.timeScale = Time.timeScale;
                StartCoroutine(RunTrace());
                yield break;
            }

            yield return new WaitForSecondsRealtime(0.1f);
        }

        UnityEngine.Debug.LogError("Planetary benchmark timed out waiting for MainScene's MainCamera, owned floating origin, and initialized Moon 1.");
        _waiting = false;
        SaveAbortedReport("Timed out after 60 seconds waiting for MainScene's MainCamera, an owned floating origin, and initialized Moon 1.");
    }

    private void BeginReport()
    {
        _report = new BenchmarkReport
        {
            runId = DateTime.UtcNow.ToString("yyyyMMddTHHmmssfffZ", System.Globalization.CultureInfo.InvariantCulture),
            buildRevision = Environment.GetEnvironmentVariable("REDSHIFT_BUILD_REVISION") ?? "unavailable",
            unityVersion = Application.unityVersion,
            deviceModel = SystemInfo.deviceModel,
            graphicsDevice = SystemInfo.graphicsDeviceName,
            processorModel = SystemInfo.processorType,
            graphicsApi = SystemInfo.graphicsDeviceType.ToString(),
            graphicsMemoryMb = SystemInfo.graphicsMemorySize,
            resolution = Screen.width + "x" + Screen.height,
            qualityLevel = QualitySettings.names[QualitySettings.GetQualityLevel()],
            fixedDeltaTime = Time.fixedDeltaTime,
            timeScale = Time.timeScale,
            targetFrameRate = Application.targetFrameRate,
            vSyncCount = QualitySettings.vSyncCount,
            frameCapMode = QualitySettings.vSyncCount > 0
                ? Application.targetFrameRate > 0 ? "v_sync_and_target_frame_rate" : "v_sync"
                : Application.targetFrameRate > 0 ? "target_frame_rate" : "uncapped",
            routeId = PlanetaryBenchmarkRoute.RouteId,
            referenceRadiusMeters = _referenceRadius,
            terrainMode = "legacy_globe",
            observerMotion = "offline_origin_rebase"
        };
    }

    private IEnumerator RunTrace()
    {
        _traceRunning = true;
        for (int phaseIndex = 0; phaseIndex < PlanetaryBenchmarkRoute.PhaseIds.Length; phaseIndex++)
        {
            _currentPhaseId = PlanetaryBenchmarkRoute.PhaseIds[phaseIndex];
            _activeSamples = null;
            for (int i = 0; i < WarmupFrames; i++)
            {
                _routePhaseIndex = phaseIndex;
                _routeAmount = i / (float)WarmupFrames;
                yield return null;
                if (BenchmarkAborted())
                {
                    SaveAbortedReport();
                    yield break;
                }
            }

            _activeSamples = new BenchmarkPhaseSamples();
            FrameTimingManager.CaptureFrameTimings();
            for (int i = 0; i < FramesPerPhase; i++)
            {
                _routePhaseIndex = phaseIndex;
                _routeAmount = i / (float)(FramesPerPhase - 1);
                yield return null;
                if (BenchmarkAborted())
                {
                    SaveAbortedReport();
                    yield break;
                }
                FrameTimingManager.CaptureFrameTimings();
                uint count = FrameTimingManager.GetLatestTimings(1, _timings);
                float? gpuMs = count > 0 && _timings[0].gpuFrameTime > 0 ? (float)_timings[0].gpuFrameTime : null;
                float mainMs = count > 0 ? (float)_timings[0].cpuMainThreadFrameTime : 0f;
                float renderMs = count > 0 ? (float)_timings[0].cpuRenderThreadFrameTime : 0f;
                _activeSamples.AddFrame(Time.unscaledDeltaTime * 1000f, mainMs, renderMs, gpuMs, -1f);
            }

            bool syntheticNearSurface = PlanetaryBenchmarkRoute.IsSyntheticNearSurfacePhase(phaseIndex);
            _report.phases.Add(_activeSamples.CreateResult(_currentPhaseId, FrameBudgetMs, synthetic: true,
                workloadType: syntheticNearSurface ? "synthetic_near_surface_camera_flyby" : "synthetic_camera_flyby"));
        }

        _traceRunning = false;
        _currentPhaseId = null;
        _activeSamples = null;
        var unavailable = new BenchmarkPhaseSamples();
        _report.phases.Add(unavailable.CreateResult("legacy_collision_readiness", FrameBudgetMs, true, "Legacy globe has no terrain-tile collider readiness data.", workloadType: "terrain_collision"));
        _report.phases.Add(unavailable.CreateResult("legacy_terrain_sweep", FrameBudgetMs, true, "Legacy globe has no terrain sweep query.", workloadType: "terrain_collision"));
        _report.phases.Add(unavailable.CreateResult("legacy_touchdown_physics", FrameBudgetMs, true, "The trace moves only the render camera and does not simulate a ship touchdown.", workloadType: "physics"));
        SaveReport();
    }

    private bool BenchmarkAborted() => _abortReason != null || SceneManager.GetActiveScene().name != "MainScene";

    private void SaveAbortedReport()
    {
        _traceRunning = false;
        _report.runStatus = "aborted";
        _report.abortReason = _abortReason ?? "MainScene is no longer active.";
        _currentPhaseId = null;
        _activeSamples = null;
        SaveReport();
    }

    private void SaveAbortedReport(string reason)
    {
        _traceRunning = false;
        _report.runStatus = "aborted";
        _report.abortReason = reason;
        SaveReport();
    }

    private void SaveReport()
    {
        RestoreOrigin();
        if (_camera != null && _cameraPoseCaptured) _camera.transform.SetPositionAndRotation(_initialCameraPosition, _initialCameraRotation);
        string outputPath = Path.Combine(Application.persistentDataPath, "RedshiftBenchmarks", "planetary-" + _report.runId + ".json");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath));
        File.WriteAllText(outputPath, JsonUtility.ToJson(_report));
        UnityEngine.Debug.Log("Planetary benchmark report written to " + outputPath);
        enabled = false;
    }

    private void Update()
    {
        if (!_traceRunning) return;
        if (_camera == null || _body == null || _origin == null || _ship == null || _ship.isStarted)
        {
            _abortReason = "The offline benchmark observer or unpowered Gunship became unavailable.";
            return;
        }
        Vector3d realCameraPosition = PlanetaryBenchmarkRoute.GetRealCameraPosition(_body.scaledTransform.realPosition, _referenceRadius, _routePhaseIndex, _routeAmount);
        _origin.scaledTransform.realPosition = realCameraPosition;
        _origin.scaledRigidbody.velocity = Vector3d.zero;
        _origin.scaledRigidbody.angularVelocity = Vector3.zero;
    }

    private void LateUpdate()
    {
        if (!_traceRunning || _camera == null || _body == null) return;
        _camera.transform.position = Vector3.zero;
        _camera.transform.LookAt(_body.transform.position);
    }

    private void RestoreOrigin()
    {
        if (_started && _origin != null && _origin.scaledTransform != null && _origin.scaledRigidbody != null)
        {
            _origin.scaledTransform.realPosition = _initialOriginPosition;
            _origin.transform.rotation = _initialOriginRotation;
            _origin.scaledRigidbody.velocity = _initialOriginVelocity;
            _origin.scaledRigidbody.angularVelocity = _initialOriginAngularVelocity;
        }
        if (_timeScaleCaptured) Time.timeScale = _initialTimeScale;
    }
}
