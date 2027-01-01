using System.Collections;
using UnityEngine;

[RequireComponent(typeof(MeshRenderer))]
public class ShieldRipple : MonoBehaviour
{
    private Material _rippleMaterial;

    private Vector3 _localPoint;
    private float _duration = 0.5f;
    private float _maxAlpha = 1.0f;
    private float _minAlpha = 0.1f;
    private float _maxRadius = 1.0f;
    private float _minRadius = 0.1f;
    private float _magnitude = 1.0f;

    private float _timer = 0;

    private void Start()
    {
        _rippleMaterial = GetComponent<MeshRenderer>().material;
    }

    private void Update()
    {
        float t = _timer / _duration;
        _rippleMaterial.SetVector("_Center", transform.TransformPoint(_localPoint));
        _rippleMaterial.SetFloat("_Alpha", Mathf.Lerp(_maxAlpha, _minAlpha, t));
        _rippleMaterial.SetFloat("_Radius", Mathf.Lerp(_maxRadius, _minRadius, t) * _magnitude);
        _timer += Time.deltaTime;

        if (_timer > _duration)
        {
            Destroy(gameObject);
        }
    }

    public void Init(Vector3 point, float duration, float maxAlpha, float minAlpha, float maxRadius, float minRadius, float magnitude)
    {
        _localPoint = transform.InverseTransformPoint(point);
        _duration = duration;
        _maxAlpha = maxAlpha;
        _minAlpha = minAlpha;
        _maxRadius = maxRadius;
        _minRadius = minRadius;
        _magnitude = magnitude;
    }
}