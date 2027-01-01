using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;
using System.Collections.Generic;
using System.Collections;

public class ScaledSpaceVisuals : MonoBehaviour
{
    [Header("Shader Properties")]
    public static readonly string ObserverVelocityID = "_ObserverVelocity";
    public static readonly string SourceVelocityID = "_SourceVelocity";
    public static readonly string SpeedOfLightID = "_SpeedOfLight";
    public static readonly string BaseColorID = "_BaseColor";

    public static ScaledSpaceVisuals Instance;

    private List<ScaledTransform> _scaledTransforms = new List<ScaledTransform>();
    private float _lastUpdateTime;
    private bool _updating = false;

    [Header("Scale Factor")]
    [SerializeField]
    private bool _dynamicScaleFactor;
    [SerializeField]
    [ConditionalHide("_dynamicScaleFactor")]
    [Tooltip("Minimum distance from camera in render space (transform).")]
    private double _minRenderDistance = 0.1;
    [SerializeField]
    [ConditionalHide("_dynamicScaleFactor")]
    [Tooltip("Maximum distance from camera in render space (transform).")]
    private double _maxRenderDistance = 1500.0;
    [SerializeField]
    private float _pollTime;
    [SerializeField]
    private bool _nonlinearRemap = true;
    [SerializeField]
    [ConditionalHide("_nonlinearRemap")]
    [Tooltip("k=1 logarithmic remapping, k>1 spreads nearby objects and bunches far ones, k<1 spreads far objects and bunches nearby ones")]
    private double _power = 1.0;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        UpdateScaleFactors();
    }

    private void OnDestroy()
    {
        StopAllCoroutines();
    }

    private void Update()
    {
        if (Time.time - _lastUpdateTime > _pollTime)
        {
            UpdateScaleFactors();
        }
    }

    private void FixedUpdate()
    {
        if (FloatingWorldOrigin.Instance == null || RenderSettings.skybox == null)
        {
            return;
        }

        RenderSettings.skybox.SetVector(ObserverVelocityID, FloatingWorldOrigin.Instance.scaledRigidbody.velocity.ToVector3());
    }

    public void RegisterScaledTransform(ScaledTransform scaledTransform)
    {
        scaledTransform.index = _scaledTransforms.Count;
        _scaledTransforms.Add(scaledTransform);
    }

    public void UnregisterScaledTransform(ScaledTransform scaledTransform)
    {
        int index = scaledTransform.index;
        if (index < 0 || index > _scaledTransforms.Count - 1)
        {
            return;
        }

        int lastIndex = _scaledTransforms.Count - 1;
        ScaledTransform last = _scaledTransforms[lastIndex];

        // Replace with scaledTransform at end of list for fast removal and maintain indices
        _scaledTransforms[index] = last;
        last.index = index;
        _scaledTransforms.RemoveAt(lastIndex);
        scaledTransform.index = -1;
    }

    private IEnumerator UpdateScaleFactorsRoutine()
    {
        _updating = true;
        while (FloatingWorldOrigin.Instance == null || Camera.main == null)
        {
            yield return new WaitForFixedUpdate();
        }

        _lastUpdateTime = Time.time;

        // Find min and max real distance
        double minSqrDistance = double.MaxValue;
        double maxSqrDistance = -1.0;
        Vector3d renderCamPos = Camera.main.transform.position.ToVector3d();
        Vector3d realCamPos = FloatingWorldOrigin.Instance.scaledTransform.realPosition + renderCamPos;
        foreach (ScaledTransform scaledTransform in _scaledTransforms)
        {
            if (!scaledTransform.visible || !scaledTransform.inScaledSpace)
            {
                continue;
            }

            Vector3d offset = scaledTransform.realPosition - realCamPos; // Unscaled offset from camera to object
            double sqrDistance = offset.sqrMagnitude;

            if (sqrDistance < minSqrDistance)
            {
                minSqrDistance = sqrDistance;
            }

            if (sqrDistance > maxSqrDistance)
            {
                maxSqrDistance = sqrDistance;
            }
        }

        if (maxSqrDistance < 0.0)
        {
            _updating = false;
            yield break;
        }

        double minDistance = Math.Sqrt(minSqrDistance);
        double maxDistance = Math.Sqrt(maxSqrDistance);

        // Anchor the scale factor on the NEAREST object so it sits as close to the
        // camera as the near render bound allows. A larger scale factor pulls
        // everything closer (renderDistance = realDistance / scaleFactor), so this
        // is the largest scale factor that keeps the nearest object in bounds.
        double globalScaleFactor = minDistance / _minRenderDistance;
        double testMaxRenderDistance = maxDistance / globalScaleFactor;
        if (testMaxRenderDistance <= _maxRenderDistance) // Farthest object still fits
        {
            foreach (ScaledTransform scaledTransform in _scaledTransforms)
            {
                scaledTransform.SetScaleFactor(globalScaleFactor);
            }
            Debug.Log(GameLog.ObjectLog(this, $"Updated scale factors to global factor: {globalScaleFactor}"));
            _updating = false;
            yield break;
        }

        // Calculate scale factors individually with min/max remap to preserve visual order
        if (_nonlinearRemap)
        {
            double logMin = Math.Log(minDistance);
            double logMax = Math.Log(maxDistance);
            foreach (ScaledTransform scaledTransform in _scaledTransforms)
            {
                if (!scaledTransform.visible || !scaledTransform.inScaledSpace)
                {
                    continue;
                }

                double distance = (scaledTransform.realPosition - realCamPos).magnitude;
                // y = _minRenderDistance+(max-min)((log(x)-log(minReal))/(log(maxReal)-log(minReal)))^k
                double t = Math.Pow((Math.Log(distance) - logMin) / (logMax - logMin), _power);
                double renderDistance = _minRenderDistance + ((_maxRenderDistance - _minRenderDistance) * t);

                scaledTransform.SetScaleFactor(distance / renderDistance);
            }
        }
        else
        {
            foreach (ScaledTransform scaledTransform in _scaledTransforms)
            {
                if (!scaledTransform.visible || !scaledTransform.inScaledSpace)
                {
                    continue;
                }

                double distance = (scaledTransform.realPosition - realCamPos).magnitude;
                double t = (distance - minDistance) / (maxDistance - minDistance);
                double renderDistance = _minRenderDistance + ((_maxRenderDistance - _minRenderDistance) * t);
                scaledTransform.SetScaleFactor(distance / renderDistance);
            }
        }
        _updating = false;
        Debug.Log(GameLog.ObjectLog(this, "Updated scale factors"));
    }

    public void UpdateScaleFactors()
    {
        if (_updating)
        {
            return;
        }

        StartCoroutine(UpdateScaleFactorsRoutine());
    }
}
