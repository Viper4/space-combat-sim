using SpaceStuff;
using UnityEngine;

internal static class FlightAssist
{
    internal static bool TryGetDistanceCorrection(
        Vector3d shipRealPosition, Vector3d targetRealPosition, double desiredDistance,
        PIDController controller, float fixedDeltaTime, out Vector3 worldVelocityCorrection)
    {
        worldVelocityCorrection = Vector3.zero;
        Vector3d targetOffset = targetRealPosition - shipRealPosition;
        double distance = targetOffset.magnitude;
        if (!(distance > 0.001))
        {

            return false;
        }

        Vector3 targetDirection = (targetOffset / distance).ToVector3();
        float closingSpeed = controller.GetOutput((float)(distance - desiredDistance), fixedDeltaTime);
        worldVelocityCorrection = targetDirection * closingSpeed;
        return true;
    }
}
