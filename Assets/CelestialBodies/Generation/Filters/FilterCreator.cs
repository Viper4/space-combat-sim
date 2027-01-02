using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class FilterCreator
{
    internal static IFilter CreateSnapshot(FilterSettings settings, Vector3? scaleOverride)
    {
        FilterSettings.BaseSettings snapshot = settings?.ActiveSettings?.Copy()
            ?? throw new System.ArgumentException("A terrain filter requires active settings.", nameof(settings));
        if (scaleOverride.HasValue)
            snapshot.scale = scaleOverride.Value;
        if (!IsFinite(snapshot.seed) || !IsFinite(snapshot.scale) || !float.IsFinite(snapshot.strength))
            throw new System.ArgumentException("Filter seed, scale, and strength must be finite.", nameof(settings));

        return snapshot switch
        {
            FilterSettings.RidgeNoiseSettings ridge => new RidgeNoiseFilter(ridge),
            FilterSettings.PerlinNoiseSettings perlin => new PerlinNoiseFilter(perlin),
            FilterSettings.CraterSettings crater => new CraterFilter(crater),
            FilterSettings.ValleyNoiseSettings valley => new ValleyNoiseFilter(valley),
            FilterSettings.SimplexNoiseSettings simplex => new SimplexNoiseFilter(simplex),
            _ => throw new System.ArgumentOutOfRangeException(nameof(settings))
        };
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.x) && float.IsFinite(value.y) && float.IsFinite(value.z);

    public static IFilter CreateFilter(FilterSettings settings)
    {
        return settings.filterType switch
        {
            FilterSettings.EFilterType.Simplex => new SimplexNoiseFilter(settings.simplexNoiseSettings),
            FilterSettings.EFilterType.Ridge => new RidgeNoiseFilter(settings.ridgeNoiseSettings),
            FilterSettings.EFilterType.Perlin => new PerlinNoiseFilter(settings.perlinNoiseSettings),
            FilterSettings.EFilterType.Crater => new CraterFilter(settings.craterSettings),
            FilterSettings.EFilterType.Valley => new ValleyNoiseFilter(settings.valleyNoiseSettings),
            _ => null,
        };
    }
}
