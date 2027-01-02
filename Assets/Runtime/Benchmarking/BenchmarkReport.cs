using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class BenchmarkReport
{
    public string schemaVersion = "1";
    public string runStatus = "complete";
    public string abortReason;
    public string runId;
    public string buildRevision;
    public string unityVersion;
    public string deviceModel;
    public string processorModel;
    public string graphicsApi;
    public int graphicsMemoryMb;
    public string graphicsDevice;
    public string resolution;
    public string qualityLevel;
    public float fixedDeltaTime;
    public float timeScale;
    public float initialTimeScale;
    public int targetFrameRate;
    public int vSyncCount;
    public string frameCapMode;
    public string routeId;
    public double referenceRadiusMeters;
    public string terrainMode;
    public string observerMotion;
    public List<BenchmarkPhaseResult> phases = new();
}

[Serializable]
public sealed class BenchmarkPhaseResult
{
    public string phaseId;
    public string workloadType;
    public int sampleCount;
    public string status;
    public bool synthetic;
    public string unavailableReason;
    public float[] frameTimesMs = Array.Empty<float>();
    public float frameTimeP50Ms;
    public float frameTimeP95Ms;
    public float frameTimeP99Ms;
    public int framesOverBudget;
    public bool mainThreadTimingAvailable;
    public float mainThreadP50Ms;
    public float mainThreadP95Ms;
    public bool renderThreadTimingAvailable;
    public float renderThreadP50Ms;
    public float renderThreadP95Ms;
    public bool gpuTimingAvailable;
    public float gpuP50Ms;
    public float gpuP95Ms;
    public bool fixedStepTimingAvailable;
    public float fixedStepP50Ms;
    public float fixedStepP95Ms;
    public List<BenchmarkCounter> counters = new();
}

[Serializable]
public sealed class BenchmarkCounter
{
    public string name;
    public long value;
}

public sealed class BenchmarkPhaseSamples
{
    private readonly List<float> _frameTimes = new();
    private readonly List<float> _mainThreadTimes = new();
    private readonly List<float> _renderThreadTimes = new();
    private readonly List<float> _gpuTimes = new();
    private readonly List<float> _fixedStepTimes = new();
    private readonly Dictionary<string, long> _counters = new(StringComparer.Ordinal);

    public void AddFrame(float frameTimeMs, float mainThreadMs, float renderThreadMs, float? gpuMs, float fixedStepMs)
    {
        if (float.IsFinite(frameTimeMs) && frameTimeMs >= 0f) _frameTimes.Add(frameTimeMs);
        if (float.IsFinite(mainThreadMs) && mainThreadMs > 0f) _mainThreadTimes.Add(mainThreadMs);
        if (float.IsFinite(renderThreadMs) && renderThreadMs > 0f) _renderThreadTimes.Add(renderThreadMs);
        if (gpuMs.HasValue && float.IsFinite(gpuMs.Value) && gpuMs.Value >= 0f) _gpuTimes.Add(gpuMs.Value);
        if (float.IsFinite(fixedStepMs) && fixedStepMs > 0f) _fixedStepTimes.Add(fixedStepMs);
    }

    public void AddCounter(string name, long amount = 1)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Counter name is required.", nameof(name));
        _counters.TryGetValue(name, out long current);
        _counters[name] = checked(current + amount);
    }

    public BenchmarkPhaseResult CreateResult(string phaseId, float frameBudgetMs, bool unavailable = false, string reason = null, bool synthetic = false, string workloadType = "camera_trace")
    {
        if (string.IsNullOrWhiteSpace(phaseId)) throw new ArgumentException("Phase ID is required.", nameof(phaseId));
        if (!float.IsFinite(frameBudgetMs) || frameBudgetMs <= 0f) throw new ArgumentOutOfRangeException(nameof(frameBudgetMs));
        float[] frames = _frameTimes.ToArray();
        return new BenchmarkPhaseResult
        {
            phaseId = phaseId,
            workloadType = workloadType,
            status = unavailable ? "unavailable" : frames.Length == 0 ? "empty" : "measured",
            synthetic = synthetic,
            sampleCount = frames.Length,
            unavailableReason = unavailable ? (reason ?? "Unsupported by this benchmark mode.") : null,
            frameTimesMs = frames,
            frameTimeP50Ms = Percentile(frames, 0.50f),
            frameTimeP95Ms = Percentile(frames, 0.95f),
            frameTimeP99Ms = Percentile(frames, 0.99f),
            framesOverBudget = CountAbove(frames, frameBudgetMs),
            mainThreadTimingAvailable = _mainThreadTimes.Count > 0,
            mainThreadP50Ms = Percentile(_mainThreadTimes, 0.50f),
            mainThreadP95Ms = Percentile(_mainThreadTimes, 0.95f),
            renderThreadTimingAvailable = _renderThreadTimes.Count > 0,
            renderThreadP50Ms = Percentile(_renderThreadTimes, 0.50f),
            renderThreadP95Ms = Percentile(_renderThreadTimes, 0.95f),
            gpuTimingAvailable = _gpuTimes.Count > 0,
            gpuP50Ms = Percentile(_gpuTimes, 0.50f),
            gpuP95Ms = Percentile(_gpuTimes, 0.95f),
            fixedStepTimingAvailable = _fixedStepTimes.Count > 0,
            fixedStepP50Ms = Percentile(_fixedStepTimes, 0.50f),
            fixedStepP95Ms = Percentile(_fixedStepTimes, 0.95f),
            counters = ToCounters()
        };
    }

    private List<BenchmarkCounter> ToCounters()
    {
        var results = new List<BenchmarkCounter>(_counters.Count);
        foreach (KeyValuePair<string, long> counter in _counters)
            results.Add(new BenchmarkCounter { name = counter.Key, value = counter.Value });
        results.Sort((left, right) => string.CompareOrdinal(left.name, right.name));
        return results;
    }

    private static int CountAbove(IReadOnlyList<float> values, float limit)
    {
        int count = 0;
        for (int i = 0; i < values.Count; i++) if (values[i] > limit) count++;
        return count;
    }

    private static float Percentile(IReadOnlyList<float> values, float percentile)
    {
        if (values.Count == 0) return 0f;
        var sorted = new List<float>(values.Count);
        for (int i = 0; i < values.Count; i++) sorted.Add(values[i]);
        sorted.Sort();
        int index = Mathf.Clamp(Mathf.CeilToInt(percentile * sorted.Count) - 1, 0, sorted.Count - 1);
        return sorted[index];
    }
}
