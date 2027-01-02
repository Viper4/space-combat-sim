using System;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;

public sealed class BodyFixedPoseTests
{
    [Test]
    public void PositionRoundTripRetainsDoublePrecisionAwayFromOrigin()
    {
        // Arrange
        Vector3d center = new(4e12, -2e12, 1e12);
        Vector3d bodyPoint = new(20_000_000.125, -7.375, 11.75);
        BodyFixedPose pose = new(42, center, new Quaternion(0f, 3f, 0f, 3f), default, default);

        // Act
        Vector3d realPoint = pose.BodyToRealPointMeters(bodyPoint);
        Vector3d recovered = pose.RealToBodyPointMeters(realPoint);

        // Assert
        Assert.That(pose.FixedStep, Is.EqualTo(42UL));
        Assert.That((realPoint - center - new Vector3d(11.75, -7.375, -20_000_000.125)).magnitude, Is.LessThan(0.001));
        Assert.That((recovered - bodyPoint).magnitude, Is.LessThan(0.001));
    }

    [Test]
    public void SurfaceVelocityMatchesCentralDifferenceForTranslationAndSpin()
    {
        // Arrange
        const double dt = 0.001;
        const double spin = 0.2;
        Vector3d center = new(100, 200, -300);
        Vector3d velocity = new(12, -3, 4);
        Vector3d angularVelocity = new(0, spin, 0);
        Vector3d bodyPoint = new(100, 12, -50);
        Quaternion rotation = Quaternion.AngleAxis(31f, Vector3.right);
        float stepAngle = (float)(spin * dt * Mathf.Rad2Deg);
        BodyFixedPose previous = new(9, center - (velocity * dt), Quaternion.AngleAxis(-stepAngle, Vector3.up) * rotation, velocity, angularVelocity);
        BodyFixedPose current = new(10, center, rotation, velocity, angularVelocity);
        BodyFixedPose next = new(11, center + (velocity * dt), Quaternion.AngleAxis(stepAngle, Vector3.up) * rotation, velocity, angularVelocity);
        Vector3d realPoint = current.BodyToRealPointMeters(bodyPoint);
        Vector3d difference = (next.BodyToRealPointMeters(bodyPoint) - previous.BodyToRealPointMeters(bodyPoint)) / (2 * dt);

        // Act
        Vector3d actual = current.RealVelocityAtRealPointMetersPerSecond(realPoint);

        // Assert
        Assert.That((actual - difference).magnitude, Is.LessThan(0.0001));
    }

    [Test]
    public void TranslatingOriginPreservesBodyPointAndSurfaceVelocity()
    {
        // Arrange
        Vector3d center = new(4e12, -2e12, 1e12);
        Vector3d realPoint = center + new Vector3d(1200.25, -540.5, 50.5);
        Vector3d rebase = new(4e12 - 16, -2e12 + 32, 1e12 - 48);
        Vector3d velocity = new(12, -3, 4);
        Vector3d angularVelocity = new(0, 0.2, 0);
        Quaternion rotation = Quaternion.AngleAxis(31f, Vector3.right);
        BodyFixedPose original = new(10, center, rotation, velocity, angularVelocity);
        BodyFixedPose rebased = new(10, center - rebase, rotation, velocity, angularVelocity);

        // Act
        Vector3d recovered = rebased.RealToBodyPointMeters(realPoint - rebase);
        Vector3d surfaceVelocity = rebased.RealVelocityAtRealPointMetersPerSecond(realPoint - rebase);

        // Assert
        Assert.That(recovered, Is.EqualTo(original.RealToBodyPointMeters(realPoint)));
        Assert.That(surfaceVelocity, Is.EqualTo(original.RealVelocityAtRealPointMetersPerSecond(realPoint)));
    }

    [TestCase(0f)]
    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    public void InvalidOrientationIsRejected(float invalidComponent)
    {
        // Act // Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => new BodyFixedPose(
            1, default, new Quaternion(invalidComponent, 0f, 0f, 0f), default, default));
    }

    [Test]
    public void NonFiniteCenterIsRejected()
    {
        // Act // Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => new BodyFixedPose(
            1, new Vector3d(double.NaN, 0, 0), Quaternion.identity, default, default));
    }

    [Test]
    public void DefaultPoseHasIdentityRotation()
    {
        // Arrange
        BodyFixedPose pose = default;
        Vector3d point = new(1, -3, 2);

        // Act
        Vector3d realPoint = pose.BodyToRealPointMeters(point);

        // Assert
        Assert.That(pose.BodyToRealRotation, Is.EqualTo(Quaternion.identity));
        Assert.That(realPoint, Is.EqualTo(point));
    }
}
