using System;
using SpaceStuff;
using UnityEngine;

public sealed class TerrainSurfaceSampler
{
    public const int AlgorithmVersion = 1;

    public ulong BodyId { get; }
    public ulong GenerationVersion { get; }
    // For an ellipsoid, elevation is measured relative to the largest reference semiaxis.
    public double ReferenceRadiusMeters { get; }

    private readonly Vector3d _axisScale;
    private readonly Vector3d _inverseAxisScale;
    private readonly Layer[] _layers;

    private readonly struct Layer
    {
        public readonly bool Enabled;
        public readonly bool Masked;
        public readonly IFilter Filter;

        public Layer(ShapeSettings.FilterLayer layer, Vector3? legacyScaleOverride)
        {
            Enabled = layer.enabled;
            Masked = layer.useFirstLayerAsMask;
            Vector3? scaleOverride = layer.applyScale && layer.filterSettings?.filterType != FilterSettings.EFilterType.Valley
                ? legacyScaleOverride : null;
            Filter = FilterCreator.CreateSnapshot(layer.filterSettings, scaleOverride);
        }
    }

    public TerrainSurfaceSampler(ulong bodyId, ulong generationVersion, double referenceRadiusMeters, ShapeSettings settings)
        : this(bodyId, generationVersion, Vector3d.one * referenceRadiusMeters, settings)
    {
    }

    internal TerrainSurfaceSampler(ulong bodyId, ulong generationVersion, Vector3d referenceRadiiMeters,
        ShapeSettings settings, Vector3? legacyScaleOverride = null)
    {
        if (bodyId == 0)
            throw new ArgumentOutOfRangeException(nameof(bodyId));
        if (generationVersion == 0)
            throw new ArgumentOutOfRangeException(nameof(generationVersion));
        if (!IsPositiveFinite(referenceRadiiMeters.x) || !IsPositiveFinite(referenceRadiiMeters.y)
            || !IsPositiveFinite(referenceRadiiMeters.z))
            throw new ArgumentOutOfRangeException(nameof(referenceRadiiMeters));
        if (settings == null)
            throw new ArgumentNullException(nameof(settings));

        BodyId = bodyId;
        GenerationVersion = generationVersion;
        ReferenceRadiusMeters = MaxComponentMagnitude(referenceRadiiMeters);
        _axisScale = referenceRadiiMeters / ReferenceRadiusMeters;
        _inverseAxisScale = new Vector3d(1 / _axisScale.x, 1 / _axisScale.y, 1 / _axisScale.z);
        if (!double.IsFinite(MaxComponentMagnitude(_inverseAxisScale)))
            throw new ArgumentOutOfRangeException(nameof(referenceRadiiMeters));

        _layers = new Layer[settings.filterLayers?.Length ?? 0];
        for (int i = 0; i < _layers.Length; i++)
        {
            ShapeSettings.FilterLayer layer = settings.filterLayers[i]
                ?? throw new ArgumentException("Terrain filter layers must be assigned.", nameof(settings));
            _layers[i] = new Layer(layer, legacyScaleOverride);
        }
    }

    public double SampleElevationMeters(Vector3d bodyFixedDirection)
    {
        (double baseRadius, double elevation) = SampleRadius(Normalize(bodyFixedDirection));
        return (baseRadius - ReferenceRadiusMeters) + elevation;
    }

    public Vector3d SamplePositionMeters(Vector3d bodyFixedDirection)
    {
        Vector3d direction = Normalize(bodyFixedDirection);
        (double baseRadius, double elevation) = SampleRadius(direction);
        return direction * (baseRadius + elevation);
    }

    public double SampleAltitudeMeters(Vector3d bodyFixedPositionMeters)
    {
        Vector3d direction = Normalize(bodyFixedPositionMeters);
        (double baseRadius, double elevation) = SampleRadius(direction);
        double distance = Vector3d.Dot(bodyFixedPositionMeters, direction);
        if (!double.IsFinite(distance))
            throw new ArgumentOutOfRangeException(nameof(bodyFixedPositionMeters));
        return (distance - baseRadius) - elevation;
    }

    public Vector3d SampleNormal(Vector3d bodyFixedDirection)
    {
        Vector3d direction = Normalize(bodyFixedDirection);
        Vector3d axis = Math.Abs(direction.y) < 0.9 ? Vector3d.up : Vector3d.right;
        Vector3d tangent = Normalize(Vector3d.Cross(axis, direction));
        Vector3d bitangent = Vector3d.Cross(direction, tangent);

        const double angularStep = 0.00001;
        Vector3d alongTangent = SamplePositionMeters(direction + (tangent * angularStep))
            - SamplePositionMeters(direction - (tangent * angularStep));
        Vector3d alongBitangent = SamplePositionMeters(direction + (bitangent * angularStep))
            - SamplePositionMeters(direction - (bitangent * angularStep));
        Vector3d normal = Normalize(Vector3d.Cross(Normalize(alongTangent), Normalize(alongBitangent)));
        return Vector3d.Dot(normal, direction) >= 0 ? normal : -normal;
    }

    private (double BaseRadius, double Elevation) SampleRadius(Vector3d direction)
    {
        Vector3d noiseDirection = direction;
        double baseRadius = ReferenceRadiusMeters;
        if (!_axisScale.Equals(Vector3d.one))
        {
            Vector3d unscaledDirection = new Vector3d(
                direction.x * _inverseAxisScale.x,
                direction.y * _inverseAxisScale.y,
                direction.z * _inverseAxisScale.z);
            double scale = MaxComponentMagnitude(unscaledDirection);
            Vector3d scaledDirection = unscaledDirection / scale;
            double length = scaledDirection.magnitude;
            noiseDirection = scaledDirection / length;
            baseRadius = (ReferenceRadiusMeters / scale) / length;
        }

        double elevation = SampleRelativeElevation(noiseDirection.ToVector3()) * baseRadius;
        if (!IsPositiveFinite(baseRadius + elevation))
            throw new InvalidOperationException("The terrain filters produced an invalid surface radius.");
        return (baseRadius, elevation);
    }

    internal float SampleRelativeElevation(Vector3 pointOnUnitSphere)
    {
        if (_layers.Length == 0)
            return 0f;

        Layer firstLayer = _layers[0];
        float firstValue = firstLayer.Filter.Evaluate(pointOnUnitSphere);
        float elevation = firstLayer.Enabled ? firstValue : 0f;
        for (int i = 1; i < _layers.Length; i++)
        {
            Layer layer = _layers[i];
            if (layer.Enabled)
                elevation += layer.Filter.Evaluate(pointOnUnitSphere) * (layer.Masked ? firstValue : 1f);
        }

        if (!float.IsFinite(elevation) || elevation <= -1f)
            throw new InvalidOperationException("The terrain filters produced an invalid relative elevation.");
        return elevation;
    }

    internal static Vector3d Normalize(Vector3d direction)
    {
        if (!double.IsFinite(direction.x) || !double.IsFinite(direction.y) || !double.IsFinite(direction.z))
            throw new ArgumentOutOfRangeException(nameof(direction));
        double scale = MaxComponentMagnitude(direction);
        if (scale == 0)
            throw new ArgumentOutOfRangeException(nameof(direction));

        Vector3d scaled = direction / scale;
        return scaled / scaled.magnitude;
    }

    private static double MaxComponentMagnitude(Vector3d value) =>
        Math.Max(Math.Abs(value.x), Math.Max(Math.Abs(value.y), Math.Abs(value.z)));

    private static bool IsPositiveFinite(double value) => value > 0 && double.IsFinite(value);
}
