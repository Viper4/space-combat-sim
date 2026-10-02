using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SpaceStuff;
using System;

[RequireComponent(typeof(MeshRenderer), typeof(ScaledTransform))]
public class SpaceLight : MonoBehaviour
{
    public ScaledTransform scaledTransform {get; private set;}
    private ScaledRigidbody _scaledRigidbody;
    private Material _materialClone;


[FormerlySerializedAs("worldLight")]
    [SerializeField]
    private Light _worldLight;
[FormerlySerializedAs("intensityMultiplier")]
    [SerializeField]
    private float _intensityMultiplier = 2f;
[FormerlySerializedAs("temperatureGradient")]
    [SerializeField]
    private Gradient _temperatureGradient;
[FormerlySerializedAs("gradientMinTemperature")]
    [SerializeField]
    private float _gradientMinTemperature = 1000f;
[FormerlySerializedAs("gradientMaxTemperature")]
    [SerializeField]
    private float _gradientMaxTemperature = 20000f;
[FormerlySerializedAs("cellTemperatureOffset")]
    [SerializeField]
    private float _cellTemperatureOffset = 1000f;
[FormerlySerializedAs("relativisticEffects")]
    [SerializeField]
    private bool _relativisticEffects;

    public float intensity;
    public float temperature;
    public Color baseColor {get; private set;}
    private Color _cellColor;
    private double _radius;
    private double _luminosity;
    private bool _initialized = false;
    private float _redStd;
    private float _greenStd;
    private float _blueStd;
    private float _violetStd;
    private float _beamingFactor;

    private void Awake()
    {
        Init();
    }

    public void Init()
    {
        if (_initialized)
            return;
        _initialized = true;
        scaledTransform = GetComponent<ScaledTransform>();
        TryGetComponent(out _scaledRigidbody);
        _materialClone = GetComponent<MeshRenderer>().material;
        if (_relativisticEffects)
        {
            _redStd = _materialClone.GetFloat("_RedStd");
            _greenStd = _materialClone.GetFloat("_GreenStd");
            _blueStd = _materialClone.GetFloat("_BlueStd");
            _violetStd = _materialClone.GetFloat("_VioletStd");
            _beamingFactor = _materialClone.GetFloat("_BeamingFactor");
        }
    }

    public void SetTemperature(float temperature, Color tint)
    {
        Init();
        this.temperature = temperature;
        float clampedTemp = Mathf.Clamp(temperature, _gradientMinTemperature, _gradientMaxTemperature);
        float t = Mathf.InverseLerp(_gradientMinTemperature, _gradientMaxTemperature, clampedTemp);
        baseColor = _temperatureGradient.Evaluate(t) * tint;
        float cellTemperature = Mathf.Clamp(_cellTemperatureOffset + temperature, _gradientMinTemperature, _gradientMaxTemperature);
        _cellColor = _temperatureGradient.Evaluate(Mathf.InverseLerp(_gradientMinTemperature, _gradientMaxTemperature, cellTemperature));
        _worldLight.color = baseColor;
        _radius = Math.Max(Math.Max(scaledTransform.realScale.x, scaledTransform.realScale.y), scaledTransform.realScale.z);
        _luminosity = 4.0 * Math.PI * _radius * _radius * SpaceMath.stefanBoltzmann * temperature * temperature * temperature * temperature;

        _radius = Math.Max(Math.Max(scaledTransform.realScale.x, scaledTransform.realScale.y), scaledTransform.realScale.z);

        double relativeLuminosity = Math.Pow(_radius, 2.0) * Math.Pow(temperature / 5778.0, 4.0);

        float colorIntensity = (float)Math.Log10(relativeLuminosity + 1.0) * _intensityMultiplier;

        _materialClone.SetColor("_BaseColor", baseColor * colorIntensity);
        _materialClone.SetColor("_CellColor", _cellColor * colorIntensity);
        UpdateLight();
    }

    private void OnDestroy()
    {
        Destroy(_materialClone);
    }

    private void FixedUpdate()
    {
        UpdateLight();
    }

    private void UpdateLight()
    {
        if (Camera.main == null || FloatingWorldOrigin.Instance == null)
            return;
        
        Vector3d realCamPosition = FloatingWorldOrigin.Instance.GetRealCameraPosition();
        Vector3d delta = realCamPosition - scaledTransform.realPosition;
        Vector3 direction = delta.normalized.ToVector3();
        if (direction.sqrMagnitude > 0.0001)
        {
            _worldLight.transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
        }

        // Inverse square law of light: f = L / (4piD^2)
        double sqrDistance = delta.sqrMagnitude;
        double irradiance = _luminosity / (4 * Math.PI * sqrDistance);
        intensity = (float)Math.Log10(irradiance + 1);
        if (intensity < float.Epsilon)
        {
            if (_worldLight.enabled)
                _worldLight.enabled = false;
        }
        else
        {
            if (!_worldLight.enabled)
                _worldLight.enabled = true;
            _worldLight.intensity = intensity;
        }
        if (_relativisticEffects)
        {
            Vector3d relativeVelocity = _scaledRigidbody.velocity - FloatingWorldOrigin.Instance.scaledRigidbody.velocity;
            Vector3d toStar = FloatingWorldOrigin.Instance.scaledTransform.realPosition - scaledTransform.realPosition;
            _worldLight.color = GetDopplerColor(baseColor, relativeVelocity, toStar.normalized);
        }
    }

    private float VisibilityWindow(float wavelength)
    {
        // Visible spectrum is from 380nm to 740nm
        const float MIN_WAVELENGTH = 380.0f;
        const float MAX_WAVELENGTH = 740.0f;
        const float VISIBLE_SPECTRUM_EXTRA = 20.0f; // Go a little past the boundaries for a better fade to black+alpha fade
        const float BUFFER = 50.0f;

        float lowRamp = Mathf.SmoothStep(
            MIN_WAVELENGTH - VISIBLE_SPECTRUM_EXTRA,
            MIN_WAVELENGTH + BUFFER,
            wavelength);

        float highRamp = 1f - Mathf.SmoothStep(
            MAX_WAVELENGTH - BUFFER,
            MAX_WAVELENGTH + VISIBLE_SPECTRUM_EXTRA,
            wavelength);

        return Mathf.Clamp01(lowRamp * highRamp);
    }

    private static float Gaussian(float wavelength, float center, float std)
    {
        float x = (wavelength - center) / Mathf.Max(std, 0.001f);
        return Mathf.Exp(-0.5f * x * x);
    }

    private Color GetDopplerColor(Color color, Vector3d relativeVelocity, Vector3d viewDir)
    {
        const float RED_WAVELENGTH   = 650.0f;
        const float GREEN_WAVELENGTH = 540.0f;
        const float BLUE_WAVELENGTH  = 475.0f;
        const float VIOLET_WAVELENGTH = 380.0f;

        double relativeSpeedSquared = relativeVelocity.sqrMagnitude;

        double relativeBetaSquared = Math.Min(relativeSpeedSquared / (ScaledSpacePhysics.SpeedOfLight * ScaledSpacePhysics.SpeedOfLight), 1.0 - 1e-6);

        double relativeBeta = Math.Sqrt(relativeBetaSquared);
        double relativeSpeed = Math.Sqrt(relativeSpeedSquared);

        Vector3d relativeVelocityDir = relativeVelocity / Math.Max(relativeSpeed, 1e-6);

        double cosTheta = Vector3d.Dot(relativeVelocityDir, -viewDir);

        // Same formula as the HLSL.
        double invDopplerFactor = Math.Abs(
            Math.Sqrt(1.0 - relativeBetaSquared) /
            (1.0 - relativeBeta * cosTheta));

        float brightness = Mathf.Pow(
            (float)(1.0 / invDopplerFactor),
            _beamingFactor);

        Vector3 rgb = new Vector3(
            Mathf.Max(color.r, 0f),
            Mathf.Max(color.g, 0f),
            Mathf.Max(color.b, 0f));

        float shiftedR = RED_WAVELENGTH * (float)invDopplerFactor;
        float shiftedG = GREEN_WAVELENGTH * (float)invDopplerFactor;
        float shiftedB = BLUE_WAVELENGTH * (float)invDopplerFactor;

        float visR = VisibilityWindow(shiftedR);
        float visG = VisibilityWindow(shiftedG);
        float visB = VisibilityWindow(shiftedB);

        float visibility = Mathf.Max(visR, Mathf.Max(visG, visB));

        float r =
            Gaussian(shiftedR, RED_WAVELENGTH, _redStd) * rgb.x +
            Gaussian(shiftedG, RED_WAVELENGTH, _redStd) * rgb.y +
            Gaussian(shiftedB, RED_WAVELENGTH, _redStd) * rgb.z;

        float g =
            Gaussian(shiftedR, GREEN_WAVELENGTH, _greenStd) * rgb.x +
            Gaussian(shiftedG, GREEN_WAVELENGTH, _greenStd) * rgb.y +
            Gaussian(shiftedB, GREEN_WAVELENGTH, _greenStd) * rgb.z;

        float b =
            Gaussian(shiftedR, BLUE_WAVELENGTH, _blueStd) * rgb.x +
            Gaussian(shiftedG, BLUE_WAVELENGTH, _blueStd) * rgb.y +
            Gaussian(shiftedB, BLUE_WAVELENGTH, _blueStd) * rgb.z;

        // Violet contribution.
        float violet =
            Gaussian(shiftedR, VIOLET_WAVELENGTH, _violetStd) * rgb.x;

        r += violet * 0.2f;
        b += violet * 1.0f;

        return new Color(
            Mathf.Max(r, 0f) * brightness,
            Mathf.Max(g, 0f) * brightness,
            Mathf.Max(b, 0f) * brightness,
            color.a * visibility
        );
    }
}