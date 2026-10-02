using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Rendering;

[RequireComponent(typeof(LensFlareComponentSRP))]
public class DynamicLensFlare : MonoBehaviour
{
    private LensFlareComponentSRP _lensFlare;


[FormerlySerializedAs("spaceLight")]
    [SerializeField]
    private SpaceLight _spaceLight;
[FormerlySerializedAs("lightScaledTransform")]
    [SerializeField]
    private ScaledTransform _lightScaledTransform;
[FormerlySerializedAs("occlusionLayers")]
    [SerializeField]
    private LayerMask _occlusionLayers;
[FormerlySerializedAs("numSamples")]
    [SerializeField]
    [Tooltip("Total number of linecasts to average over.")]
    private int _numSamples = 4;
[FormerlySerializedAs("samplesPerFrame")]
    [SerializeField]
    [Tooltip("Linecasts per frame.")]
    private int _samplesPerFrame = 1;
[FormerlySerializedAs("bucketIntensity")]
    [SerializeField]
    private bool _bucketIntensity = false;
[FormerlySerializedAs("buckets")]
    [SerializeField]
    [ConditionalHide("_bucketIntensity")]
    [Tooltip("Splits intensity into this many _buckets to smooth out noise.")]
    private int _buckets = 4;
[FormerlySerializedAs("intensitySpeed")]
    [SerializeField]
    private float _intensitySpeed = 1f;
[FormerlySerializedAs("brightnessRange")]
    [SerializeField]
    private Vector2 _brightnessRange;
[FormerlySerializedAs("scaleRange")]
    [SerializeField]
    private Vector2 _scaleRange;
[FormerlySerializedAs("distanceRange")]
    [SerializeField]
    private Vector2 _distanceRange;
[FormerlySerializedAs("temperatureScale")]
    [SerializeField]
    private float _temperatureScale;

    private int[] _samples;
    private int _sampleIndex = 0;
    private int _bucketSize;

    private void Start()
    {
        _lensFlare = GetComponent<LensFlareComponentSRP>();
        _samples = new int[_numSamples];
        _bucketSize = _numSamples / _buckets;
    }

    private void FixedUpdate()
    {
        if (FloatingWorldOrigin.Instance == null || Camera.main == null)
            return;
            
        Vector3d realCamPosition = FloatingWorldOrigin.Instance.GetRealCameraPosition();
        double sqrDistance = (_lightScaledTransform.realPosition - realCamPosition).sqrMagnitude;
        if (!_lightScaledTransform.visible || sqrDistance > _distanceRange.y * _distanceRange.y || sqrDistance < _distanceRange.x * _distanceRange.x)
        {
            // Too close or too far so disable lens flare
            _lensFlare.enabled = false;
            _lensFlare.intensity = 0f;
            return;
        }

        for (int i = 0; i < _samplesPerFrame; i++)
        {
            Vector3 randomEdge = _lightScaledTransform.transform.position + _lightScaledTransform.transform.localScale.x * 0.5f * Random.onUnitSphere;
            Vector3 direction = randomEdge - Camera.main.transform.position;
            Ray ray = new Ray(Camera.main.transform.position, direction);
            if (Physics.Raycast(ray, out RaycastHit hit, _lightScaledTransform.scaledSpaceThreshold * 2f, _occlusionLayers, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.gameObject.layer == _lightScaledTransform.scaledSpaceLayer)
                {
                    double otherSqrDistance = (hit.transform.GetComponent<ScaledTransform>().realPosition - realCamPosition).sqrMagnitude;
                    if (otherSqrDistance < sqrDistance) // Object should be in front of this light relative to camera
                    {
                        _samples[_sampleIndex] = 1;
                        Debug.DrawLine(ray.origin, hit.point, Color.red, Time.fixedDeltaTime);

                    }
                    else
                    {
                        _samples[_sampleIndex] = 0;
                        Debug.DrawLine(ray.origin, hit.point, Color.green, Time.fixedDeltaTime);
                    }
                }
                else
                {
                    _samples[_sampleIndex] = 1;
                    Debug.DrawLine(ray.origin, hit.point, Color.red, Time.fixedDeltaTime);
                }
            }
            else
            {
                _samples[_sampleIndex] = 0;
                Debug.DrawRay(ray.origin, ray.direction * 9999f, Color.green, Time.fixedDeltaTime);
            }
            _sampleIndex = (_sampleIndex + 1) % _numSamples;
        }

        int numOccluded = 0;
        for (int i = 0; i < _numSamples; i++)
        {
            numOccluded += _samples[i];
        }

        if (numOccluded >= _numSamples)
        {
            _lensFlare.enabled = false;
            _lensFlare.intensity = 0f;
        }
        else
        {
            float fraction;
            if (_bucketIntensity)
            {
                int bucket = 0;
                for (int i = 1; i < _buckets; i++)
                {
                    if (numOccluded < (i + 1) * _bucketSize)
                    {
                        bucket = i;
                        break;
                    }
                }
                fraction = 1f - ((float)bucket / (_buckets - 1));
            }
            else
            {
                fraction = 1f - (float)numOccluded / _numSamples;
            }

            _lensFlare.enabled = true;
            float t = (float)((sqrDistance - _distanceRange.x * _distanceRange.x) / (_distanceRange.y * _distanceRange.y - _distanceRange.x * _distanceRange.x));
            float targetIntensity = Mathf.Lerp(_brightnessRange.x, _brightnessRange.y, t) * _spaceLight.temperature * _temperatureScale * fraction;
            _lensFlare.intensity = Mathf.Lerp(_lensFlare.intensity, targetIntensity, Time.fixedDeltaTime * _intensitySpeed);
            _lensFlare.scale = Mathf.Lerp(_scaleRange.x, _scaleRange.y, t);
        }
    }
}