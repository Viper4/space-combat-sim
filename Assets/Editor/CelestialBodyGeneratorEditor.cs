using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(CelestialBodyGenerator))]
public class CelestialBodyGeneratorEditor : Editor
{
    private CelestialBodyGenerator _celestialBody;
    private Editor _shapeEditor;
    private Editor _colorEditor;

    public override void OnInspectorGUI()
    {
        using (var check = new EditorGUI.ChangeCheckScope())
        {
            base.OnInspectorGUI();

            if (_celestialBody.autoUpdate && check.changed)
            {
                _celestialBody.GetComponent<ScaledTransform>();
                _celestialBody.GenerateCelestialBody(inEditor: true);
            }
        }

        if (GUILayout.Button("Generate"))
        {
            _celestialBody.GenerateCelestialBody(inEditor: true);
        }

        if (GUILayout.Button("Generate Random"))
        {
            _celestialBody.GenerateCelestialBody(randomizeSeeds: true, inEditor: true);
        }

        if (GUILayout.Button("Generate Colors"))
        {
            _celestialBody.GenerateColors();
        }

        DrawSettingsEditor(_celestialBody.originalShapeSettings, _celestialBody.OnShapeSettingsUpdated, ref _celestialBody.shapeSettingsFoldout, ref _shapeEditor);
        DrawSettingsEditor(_celestialBody.originalColorSettings, _celestialBody.OnColorSettingsUpdated, ref _celestialBody.colorSettingsFoldout, ref _colorEditor);
    }

    private void DrawSettingsEditor(Object settings, System.Action onSettingsUpdated, ref bool foldout, ref Editor editor)
    {
        if (settings != null)
        {
            foldout = EditorGUILayout.InspectorTitlebar(foldout, settings);
            using (var check = new EditorGUI.ChangeCheckScope())
            {
                if (foldout)
                {
                    CreateCachedEditor(settings, null, ref editor);
                    editor.OnInspectorGUI();

                    if (check.changed)
                    {
                        if (onSettingsUpdated != null)
                        {
                            onSettingsUpdated();
                        }
                    }
                }
            }
        }
    }

    private void OnEnable()
    {
        _celestialBody = (CelestialBodyGenerator)target;
    }
}