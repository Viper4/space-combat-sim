using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class SimplexNoiseFilter : IFilter
{
    private Noise noise = new Noise();
    private FilterSettings.SimplexNoiseSettings settings;

    public SimplexNoiseFilter(FilterSettings.SimplexNoiseSettings settings)
    {
        this.settings = settings;
    }

    public float Evaluate(Vector3 point)
    {
        point = new Vector3(point.x * settings.scale.x, point.y * settings.scale.y, point.z * settings.scale.z);
        float noiseValue = 0;
        float frequency = settings.baseRoughness;
        float amplitude = 1;

        for (int i = 0; i < settings.layers; i++)
        {
            float value = noise.Evaluate((point * frequency) + settings.seed);
            noiseValue += (value + 1) * 0.5f * amplitude;
            frequency *= settings.roughness;
            amplitude *= settings.persistence;
        }
        noiseValue = Mathf.Max(0, noiseValue - settings.minValue);
        return noiseValue * settings.strength;
    }
}