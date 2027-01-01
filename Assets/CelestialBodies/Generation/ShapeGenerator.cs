using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class ShapeGenerator
{
    public ShapeSettings Settings { get; private set; }
    private IFilter[] _filters;
    public MinMax elevationMinMax;

    public void UpdateSettings(ShapeSettings settings)
    {
        Settings = settings;
        _filters = new IFilter[settings.filterLayers.Length];
        for (int i = 0; i < _filters.Length; i++)
        {
            _filters[i] = FilterCreator.CreateFilter(settings.filterLayers[i].filterSettings);
        }
        elevationMinMax = new MinMax();
    }

    public Vector3 EvaluatePointOnSphere(Vector3 pointOnUnitSphere)
    {
        float firstLayerValue = 0;
        float elevation = 0;

        if (_filters.Length > 0)
        {
            firstLayerValue = _filters[0].Evaluate(pointOnUnitSphere);
            if (Settings.filterLayers[0].enabled)
            {
                elevation = firstLayerValue;
            }
        }

        for (int i = 1; i < _filters.Length; i++)
        {
            if (Settings.filterLayers[i].enabled)
            {
                float mask = Settings.filterLayers[i].useFirstLayerAsMask ? firstLayerValue : 1f;
                elevation += _filters[i].Evaluate(pointOnUnitSphere) * mask;
            }
        }
        elevation = (1f + elevation) * Settings.radius;
        elevationMinMax.AddValue(elevation);
        return elevation * pointOnUnitSphere;
    }
}