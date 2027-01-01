using NUnit.Framework;
using SpaceStuff;
using UnityEngine;

public sealed class MovementSnapshotTests
{
    [TestCase(1u, 0u, true)]
    [TestCase(9u, 9u, false)]
    [TestCase(8u, 9u, false)]
    [TestCase(0u, uint.MaxValue, true)]
    [TestCase(uint.MaxValue, 0u, false)]
    public void TickOrderHandlesWraparound(uint candidate, uint previous, bool isNewer)
    {
        // Act
        bool result = NetworkScaledObject.IsNewerTick(candidate, previous);

        // Assert
        Assert.That(result, Is.EqualTo(isNewer));
    }

    [Test]
    public void SnapshotAcceptsValidReport()
    {
        // Arrange
        var spawn = CreateSpawnSnapshot();
        var report = spawn;
        report.Velocity = new Vector3(0f, 0f, 20f);

        // Act
        bool accepted = NetworkScaledObject.HasValidSnapshotValues(spawn, report);

        // Assert
        Assert.That(accepted, Is.True);
    }

    [Test]
    public void SnapshotRejectsNonFinitePosition()
    {
        // Arrange
        var spawn = CreateSpawnSnapshot();
        var report = spawn;
        report.RealPosition.x = double.NaN;

        // Act
        bool accepted = NetworkScaledObject.HasValidSnapshotValues(spawn, report);

        // Assert
        Assert.That(accepted, Is.False);
    }

    [Test]
    public void SnapshotRejectsChangedScale()
    {
        // Arrange
        var spawn = CreateSpawnSnapshot();
        var report = spawn;
        report.RealScale.x = 2d;

        // Act
        bool accepted = NetworkScaledObject.HasValidSnapshotValues(spawn, report);

        // Assert
        Assert.That(accepted, Is.False);
    }

    [Test]
    public void SnapshotRejectsNonNormalizedRotation()
    {
        // Arrange
        var spawn = CreateSpawnSnapshot();
        var report = spawn;
        report.Rotation = new Quaternion(0f, 0f, 0f, 0f);

        // Act
        bool accepted = NetworkScaledObject.HasValidSnapshotValues(spawn, report);

        // Assert
        Assert.That(accepted, Is.False);
    }

    [Test]
    public void SnapshotRejectsVelocityAtSpeedLimit()
    {
        // Arrange
        var spawn = CreateSpawnSnapshot();
        var report = spawn;
        report.Velocity.x = ScaledSpacePhysics.SpeedOfLight;

        // Act
        bool accepted = NetworkScaledObject.HasValidSnapshotValues(spawn, report);

        // Assert
        Assert.That(accepted, Is.False);
    }

    [Test]
    public void SnapshotRejectsNonFiniteAngularVelocity()
    {
        // Arrange
        var spawn = CreateSpawnSnapshot();
        var report = spawn;
        report.AngularVelocity.y = float.PositiveInfinity;

        // Act
        bool accepted = NetworkScaledObject.HasValidSnapshotValues(spawn, report);

        // Assert
        Assert.That(accepted, Is.False);
    }

    private static NetworkScaledObject.StateSnapshot CreateSpawnSnapshot() => new()
    {
        RealPosition = new Vector3d(1e12, -1e11, 0d),
        RealScale = Vector3d.one,
        Rotation = Quaternion.identity
    };
}
