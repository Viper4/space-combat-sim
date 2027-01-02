using SpaceStuff;
using UnityEngine;

public static class PlanetaryBenchmarkRoute
{
    public const string RouteId = "moon_fixed_synthetic_v1";
    public static readonly string[] PhaseIds = { "orbit_flyby", "fast_descent", "low_altitude_pass", "surface_traverse", "low_altitude_return", "ascent_flyby" };

    public static Vector3d GetRealCameraPosition(Vector3d bodyCenter, double radius, int phaseIndex, float amount)
    {
        if (radius <= 0.0 || !double.IsFinite(radius)) throw new System.ArgumentOutOfRangeException(nameof(radius));
        if (phaseIndex < 0 || phaseIndex >= PhaseIds.Length) throw new System.ArgumentOutOfRangeException(nameof(phaseIndex));
        amount = Mathf.Clamp01(amount);

        Vector3 startDirection;
        Vector3 endDirection;
        float startAltitude;
        float endAltitude;
        switch (phaseIndex)
        {
            case 0: startDirection = new Vector3(-0.7f, 0.25f, 0.65f); endDirection = new Vector3(0.7f, 0.25f, 0.65f); startAltitude = 12f; endAltitude = 12f; break;
            case 1: startDirection = new Vector3(-0.15f, 0.3f, 0.95f); endDirection = new Vector3(0f, 0.25f, 1f); startAltitude = 8f; endAltitude = 0.5f; break;
            case 2: startDirection = new Vector3(-0.8f, 0.1f, 0.6f); endDirection = new Vector3(0.8f, 0.1f, 0.6f); startAltitude = 0.25f; endAltitude = 0.25f; break;
            case 3: startDirection = new Vector3(-0.4f, 0.02f, 0.9f); endDirection = new Vector3(0.4f, 0.02f, 0.9f); startAltitude = 0.02f; endAltitude = 0.02f; break;
            case 4: startDirection = Vector3.forward; endDirection = Vector3.forward; startAltitude = 0.15f; endAltitude = 0.05f; break;
            default: startDirection = Vector3.forward; endDirection = new Vector3(0.25f, 0.4f, 0.88f); startAltitude = 0.05f; endAltitude = 8f; break;
        }

        Vector3 direction = Vector3.Slerp(startDirection.normalized, endDirection.normalized, amount).normalized;
        float altitude = Mathf.Lerp(startAltitude, endAltitude, amount);
        return bodyCenter + direction.ToVector3d() * (radius * (1.0 + altitude));
    }

    public static bool IsSyntheticNearSurfacePhase(int phaseIndex) => phaseIndex is >= 2 and <= 5;
}
