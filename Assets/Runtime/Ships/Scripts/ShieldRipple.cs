using System.Collections;
using UnityEngine;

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

    float timer = 0;

    private void Start()
    {
        _rippleMaterial = GetComponent<MeshRenderer>().material;
    }

    private void Update()
    {
        float t = timer / _duration;
        _rippleMaterial.SetVector("_Center", transform.TransformPoint(_localPoint));
        _rippleMaterial.SetFloat("_Alpha", Mathf.Lerp(_maxAlpha, _minAlpha, t));
        _rippleMaterial.SetFloat("_Radius", Mathf.Lerp(_maxRadius, _minRadius, t) * _magnitude);
        timer += Time.deltaTime;

        if (timer > _duration)
        {
            Destroy(gameObject);
        }
    }

    public void Init(Vector3 point, float _duration, float _maxAlpha, float _minAlpha, float _maxRadius, float _minRadius, float _magnitude)
    {
        _localPoint = transform.InverseTransformPoint(point);
        this._duration = _duration;
        this._maxAlpha = _maxAlpha;
        this._minAlpha = _minAlpha;
        this._maxRadius = _maxRadius;
        this._minRadius = _minRadius;
        this._magnitude = _magnitude;
    }
}