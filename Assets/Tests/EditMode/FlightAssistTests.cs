using NUnit.Framework;
using SpaceStuff;
using UnityEngine;

public sealed class FlightAssistTests
{
    [TestCase(10d, 8d, 2f)]
    [TestCase(8d, 10d, -2f)]
    public void DistanceCorrectionUsesRealSpaceOffset(double separation, double desiredDistance, float expectedSpeed)
    {
        // Arrange
        Vector3d ship = new(1e12, 0d, 0d);
        Vector3d target = new(1e12 + separation, 0d, 0d);
        PIDController controller = new(1f, 0f, 0f);

        // Act
        bool hasCorrection = FlightAssist.TryGetDistanceCorrection(
            ship, target, desiredDistance, controller, 0.02f, out Vector3 correction);

        // Assert
        Assert.That(hasCorrection, Is.True);
        Assert.That(correction, Is.EqualTo(Vector3.right * expectedSpeed));
    }

    [Test]
    public void OverlappingPositionsProduceNoDistanceCorrection()
    {
        // Arrange
        PIDController controller = new(1f, 0f, 0f);

        // Act
        bool hasCorrection = FlightAssist.TryGetDistanceCorrection(
            Vector3d.zero, Vector3d.zero, 10d, controller, 0.02f, out Vector3 correction);

        // Assert
        Assert.That(hasCorrection, Is.False);
        Assert.That(correction, Is.EqualTo(Vector3.zero));
    }
}
