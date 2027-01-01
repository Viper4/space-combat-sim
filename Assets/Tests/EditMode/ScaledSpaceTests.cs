using NUnit.Framework;
using SpaceStuff;
using Unity.PerformanceTesting;
using UnityEditor;
using UnityEngine;

public sealed class ScaledSpaceTests
{
    private GameObject _testObject;

    [TearDown]
    public void TearDown()
    {
        if (_testObject != null)
        {
            Object.DestroyImmediate(_testObject);
        }
    }

    [TestCase(false, 1f)]
    [TestCase(true, 64f)]
    public void RealToRenderConversionPreservesLocalOffsets(bool inScaledSpace, float scale)
    {
        // Arrange
        var offset = new Vector3(8f, -16f, 24f);
        ScaledTransform transform = CreateScaledTransform(inScaledSpace, scale);
        Vector3d realPoint = transform.realPosition + offset.ToVector3d();

        // Act
        Vector3 renderPoint = transform.TransformRealPoint(realPoint);

        // Assert
        Assert.That(renderPoint, Is.EqualTo(transform.transform.position + (offset / scale)));
    }

    [TestCase(false, 1f)]
    [TestCase(true, 64f)]
    public void RenderToRealConversionPreservesLocalOffsets(bool inScaledSpace, float scale)
    {
        // Arrange
        var offset = new Vector3(8f, -16f, 24f);
        ScaledTransform transform = CreateScaledTransform(inScaledSpace, scale);
        Vector3 renderPoint = transform.transform.position + (offset / scale);

        // Act
        Vector3d realPoint = transform.TransformRenderPoint(renderPoint);

        // Assert
        Assert.That(realPoint, Is.EqualTo(transform.realPosition + offset.ToVector3d()));
    }

    [TestCase(0.0)]
    [TestCase(-1.0)]
    [TestCase(double.PositiveInfinity)]
    [TestCase(double.NaN)]
    public void InvalidScaleFactorLeavesTheLastValidScaleInUse(double invalidScale)
    {
        // Arrange
        ScaledTransform transform = CreateScaledTransform(true, 64.0);

        // Act
        transform.SetScaleFactor(invalidScale);

        // Assert
        Assert.That(transform.GetScaleFactor(), Is.EqualTo(64.0));
    }

    [Test]
    public void NonFiniteRealPositionLeavesTheLastValidPositionInUse()
    {
        // Arrange
        ScaledTransform transform = CreateScaledTransform(false, 1.0);
        Vector3d original = transform.realPosition;

        // Act
        transform.realPosition = new Vector3d(1.0, double.NaN, 3.0);

        // Assert
        Assert.That(transform.realPosition, Is.EqualTo(original));
    }

    [Test]
    public void RigidbodyVelocityRejectsNonFiniteValues()
    {
        // Arrange
        var testObject = CreateTransientObject(typeof(ScaledRigidbody));
        var body = testObject.GetComponent<ScaledRigidbody>();
        var original = new Vector3d(3.0, -4.0, 0.0);
        body.velocity = original;

        // Act
        body.velocity = new Vector3d(double.PositiveInfinity, 0.0, 0.0);

        // Assert
        Assert.That(body.velocity, Is.EqualTo(original));
    }

    [Test]
    public void RigidbodyVelocityClampsHugeFiniteValuesWithoutChangingDirection()
    {
        // Arrange
        var body = CreateTransientObject(typeof(ScaledRigidbody)).GetComponent<ScaledRigidbody>();
        double speedLimit = ScaledSpacePhysics.SpeedOfLight;

        // Act
        body.velocity = new Vector3d(3e300, -4e300, 0.0);

        // Assert
        Assert.That(body.velocity.magnitude, Is.LessThan(speedLimit));
        Assert.That(body.velocity.magnitude, Is.EqualTo(speedLimit).Within(0.001));
        Assert.That(body.velocity.normalized.x, Is.EqualTo(0.6).Within(1e-12));
        Assert.That(body.velocity.normalized.y, Is.EqualTo(-0.8).Within(1e-12));
    }

    [TestCase(100.0, 10.0, 0.0, 10.0)]
    [TestCase(100.0, 0.0, 2.0, 10.0)]
    [TestCase(100.0, 10.0, -1.0, -1.0)]
    public void ArrivalTimeMatchesAnalyticResult(double distance, double closingSpeed, double closingAcceleration, double expected)
    {
        // Act
        double time = SpaceMath.CalculateArrivalTime(distance, closingSpeed, closingAcceleration);

        // Assert
        Assert.That(time, Is.EqualTo(expected).Within(1e-10));
    }

    [TestCase(100.0, 20.0, 40.0, 5.0)]
    [TestCase(100.0, -20.0, 30.0, 2.0)]
    [TestCase(100.0, 40.0, 20.0, -1.0)]
    public void ProjectileInterceptAccountsForTargetVelocity(double distance, double targetVelocity, double projectileSpeed, double expected)
    {
        // Act
        double time = SpaceMath.CalculateProjectileTime(
            new Vector3d(distance, 0.0, 0.0),
            new Vector3d(targetVelocity, 0.0, 0.0),
            Vector3d.zero,
            projectileSpeed);

        // Assert
        Assert.That(time, Is.EqualTo(expected).Within(1e-10));
    }

    [Test]
    public void ProjectileInterceptAllowsForLateralTorpedoMotionFromAMovingShip()
    {
        // Arrange
        Vector3d muzzle = new(1e12, -1e12, 1e12);
        Vector3d target = muzzle + new Vector3d(80d, 0d, 0d);
        Vector3d shipVelocity = new(20d, -10d, 0d);
        Vector3d targetVelocity = new(20d, 50d, 0d);

        // Act
        double time = SpaceMath.CalculateProjectileTime(
            target - muzzle, targetVelocity - shipVelocity, Vector3d.zero, 100d);

        // Assert
        Assert.That(time, Is.EqualTo(1d).Within(1e-10));
    }

    [Test, Performance]
    public void RealToRenderConversionThroughput()
    {
        // Arrange
        const int pointsPerBatch = 1024;
        const float scale = 64f;
        ScaledTransform transform = CreateScaledTransform(true, scale);
        Vector3d origin = transform.realPosition;
        Vector3 result = default;
        var group = new SampleGroup("Real to render conversions (1,024 per batch)", SampleUnit.Millisecond);

        // Act
        Measure.Method(() =>
        {
            for (int i = 0; i < pointsPerBatch; i++)
                result = transform.TransformRealPoint(origin + new Vector3d(i, -i, 0.0));
        })
            .SampleGroup(group)
            .WarmupCount(5)
            .MeasurementCount(15)
            .Run();

        // Assert
        var lastOffset = new Vector3(pointsPerBatch - 1, 1 - pointsPerBatch, 0f);
        Assert.That(result, Is.EqualTo(transform.transform.position + (lastOffset / scale)));
    }

    [Test, Performance]
    public void RenderToRealConversionThroughput()
    {
        // Arrange
        const int pointsPerBatch = 1024;
        const float scale = 64f;
        ScaledTransform transform = CreateScaledTransform(true, scale);
        Vector3 renderOrigin = transform.transform.position;
        Vector3d result = default;
        var group = new SampleGroup("Render to real conversions (1,024 per batch)", SampleUnit.Millisecond);

        // Act
        Measure.Method(() =>
        {
            for (int i = 0; i < pointsPerBatch; i++)
                result = transform.TransformRenderPoint(renderOrigin + new Vector3(i, -i, 0f) / scale);
        })
            .SampleGroup(group)
            .WarmupCount(5)
            .MeasurementCount(15)
            .Run();

        // Assert
        var lastOffset = new Vector3d(pointsPerBatch - 1, 1 - pointsPerBatch, 0.0);
        Assert.That(result, Is.EqualTo(transform.realPosition + lastOffset));
    }

    private ScaledTransform CreateScaledTransform(bool inScaledSpace, double scale)
    {
        GameObject testObject = CreateTransientObject(typeof(ScaledTransform));
        var transform = testObject.GetComponent<ScaledTransform>();
        transform.transform.position = new Vector3(16f, -32f, 64f);
        transform.realPosition = new Vector3d(4e12, -2e12, 1e12);
        transform.inScaledSpace = inScaledSpace;
        transform.SetScaleFactor(scale);
        return transform;
    }

    private GameObject CreateTransientObject(System.Type componentType)
    {
        _testObject = EditorUtility.CreateGameObjectWithHideFlags(
            "Scaled Space Test",
            HideFlags.HideAndDontSave,
            componentType);
        return _testObject;
    }
}
