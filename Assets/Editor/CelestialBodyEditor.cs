using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;

[CustomEditor(typeof(CelestialBody))]
public class CelestialBodyEditor : Editor
{
    private CelestialBody celestialBody;
    private Editor generationEditor;
    private Editor gravityEditor;

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();

        DrawSettingsEditor(celestialBody.generationSettings, ref celestialBody.generationSettingsFoldout, ref generationEditor);
        DrawSettingsEditor(celestialBody.gravitySettings, ref celestialBody.gravitySettingsFoldout, ref gravityEditor);
    }

    private void DrawSettingsEditor(Object settings, ref bool foldout, ref Editor editor)
    {
        if (settings != null)
        {
            foldout = EditorGUILayout.InspectorTitlebar(foldout, settings);
            if (foldout)
            {
                CreateCachedEditor(settings, null, ref editor);
                editor.OnInspectorGUI();
            }
        }
    }

    private void OnEnable()
    {
        celestialBody = (CelestialBody)target;
    }
}