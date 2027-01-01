using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public static class FilterCreator
{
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