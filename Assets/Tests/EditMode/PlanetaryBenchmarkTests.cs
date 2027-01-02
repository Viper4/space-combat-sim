using NUnit.Framework;
using SpaceStuff;

public sealed class PlanetaryBenchmarkTests
{
    [Test]
    public void FixedSamplesProduceFramePercentilesAndCounters()
    {
        // Arrange
        var samples = new BenchmarkPhaseSamples();
        samples.AddFrame(40f, 8f, 6f, null, -1f);
        samples.AddFrame(10f, 3f, 4f, null, -1f);
        samples.AddFrame(30f, 5f, 7f, null, -1f);
        samples.AddFrame(20f, 4f, 5f, null, -1f);
        samples.AddCounter("coverage_miss");
        samples.AddCounter("coverage_miss", 2);

        // Act
        BenchmarkPhaseResult result = samples.CreateResult("low_altitude_pass", 16.67f);

        // Assert
        Assert.That(result.status, Is.EqualTo("measured"));
        Assert.That(result.sampleCount, Is.EqualTo(4));
        Assert.That(result.frameTimesMs, Is.EqualTo(new[] { 40f, 10f, 30f, 20f }));
        Assert.That(result.frameTimeP50Ms, Is.EqualTo(20f));
        Assert.That(result.frameTimeP95Ms, Is.EqualTo(40f));
        Assert.That(result.frameTimeP99Ms, Is.EqualTo(40f));
        Assert.That(result.framesOverBudget, Is.EqualTo(3));
        Assert.That(result.gpuTimingAvailable, Is.False);
        Assert.That(result.fixedStepTimingAvailable, Is.False);
        Assert.That(result.counters, Has.Count.EqualTo(1));
        Assert.That(result.counters[0].value, Is.EqualTo(3));
    }

    [Test]
    public void EmptyAndUnavailablePhasesRemainExplicit()
    {
        // Arrange
        var samples = new BenchmarkPhaseSamples();

        // Act
        BenchmarkPhaseResult empty = samples.CreateResult("orbit_flyby", 16.67f);
        BenchmarkPhaseResult unavailable = samples.CreateResult("legacy_touchdown_physics", 16.67f, true, "No legacy physics replay.");

        // Assert
        Assert.That(empty.status, Is.EqualTo("empty"));
        Assert.That(empty.sampleCount, Is.Zero);
        Assert.That(empty.frameTimesMs, Is.Empty);
        Assert.That(empty.frameTimeP50Ms, Is.Zero);
        Assert.That(empty.framesOverBudget, Is.Zero);
        Assert.That(empty.gpuTimingAvailable, Is.False);
        Assert.That(unavailable.status, Is.EqualTo("unavailable"));
        Assert.That(unavailable.unavailableReason, Is.EqualTo("No legacy physics replay."));
    }

    [Test]
    public void OrbitFlybyRouteKeepsItsFixedRadiusAndIdentity()
    {
        // Arrange
        Vector3d center = new(12.0, -7.0, 4.0);

        // Act
        Vector3d start = PlanetaryBenchmarkRoute.GetRealCameraPosition(center, 100.0, 0, 0f);
        Vector3d end = PlanetaryBenchmarkRoute.GetRealCameraPosition(center, 100.0, 0, 1f);

        // Assert
        Assert.That(PlanetaryBenchmarkRoute.RouteId, Is.EqualTo("moon_fixed_synthetic_v1"));
        Assert.That(PlanetaryBenchmarkRoute.PhaseIds[0], Is.EqualTo("orbit_flyby"));
        Assert.That((start - center).magnitude, Is.EqualTo(1300.0).Within(0.01));
        Assert.That((end - center).magnitude, Is.EqualTo(1300.0).Within(0.01));
        Assert.That(start.x, Is.LessThan(center.x));
        Assert.That(end.x, Is.GreaterThan(center.x));
    }
}
