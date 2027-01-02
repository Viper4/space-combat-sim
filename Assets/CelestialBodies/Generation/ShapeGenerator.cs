using UnityEngine;

public class ShapeGenerator
{
    public ShapeSettings Settings { get; private set; }
    public TerrainSurfaceSampler SurfaceSampler { get; private set; }
    public MinMax ElevationMinMax { get; private set; }
    private float _legacyRadius;

    public void UpdateSettings(ShapeSettings settings, TerrainSurfaceSampler surfaceSampler)
    {
        Settings = settings;
        SurfaceSampler = surfaceSampler;
        _legacyRadius = settings.radius;
    }

    public void ResetElevationRange() => ElevationMinMax = new MinMax();

    public Vector3 EvaluatePointOnSphere(Vector3 pointOnUnitSphere)
    {
        float radius = (1f + SurfaceSampler.SampleRelativeElevation(pointOnUnitSphere)) * _legacyRadius;
        ElevationMinMax.AddValue(radius);
        return radius * pointOnUnitSphere;
    }
}
