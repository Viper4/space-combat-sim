using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using TMPro;

public class RadarIcon : MonoBehaviour
{
[FormerlySerializedAs("lineRenderer")]
    [SerializeField]
    private LineRenderer _lineRenderer;
[FormerlySerializedAs("newLinePosThreshold")]
    [SerializeField]
    private float _newLinePosThreshold;

    public Transform model;
    private MeshRenderer _modelMeshRenderer;
[FormerlySerializedAs("text3D")]
    [SerializeField]
    private TextMeshPro _text3D;

[FormerlySerializedAs("killTime")]
    [SerializeField]
    private float _killTime = 0.5f;
    private float _killTimer;

    private Color _baseColor;

    private bool _permanent = false;

    private void LateUpdate()
    {
        _killTimer -= Time.deltaTime;
        if (!_permanent && _killTimer <= 0)
        {
            Destroy(gameObject);
        }
        _text3D.transform.rotation = Quaternion.LookRotation(_text3D.transform.position - Camera.main.transform.position, Camera.main.transform.up);
    }

    public void Init(Vector3 position, Quaternion rotation, Color _baseColor, Color emission, string text, bool _permanent)
    {
        this._permanent = _permanent;
        this._baseColor = _baseColor;
        _modelMeshRenderer = model.GetComponent<MeshRenderer>();
        Material clonedMaterial = Instantiate(_modelMeshRenderer.sharedMaterial);
        clonedMaterial.color = _baseColor;
        clonedMaterial.SetColor("_EmissionColor", emission);
        _modelMeshRenderer.sharedMaterial = clonedMaterial;
        if (_lineRenderer != null)
        {
            _lineRenderer.sharedMaterial = clonedMaterial;
        }

        _killTimer = _killTime;
        _lineRenderer.positionCount = 2;
        UpdateIcon(position, rotation, text);
    }

    public void UpdateIcon(Vector3 position, Quaternion rotation, string text)
    {
        _killTimer = _killTime;

        transform.position = position;
        model.rotation = rotation;
        if (_lineRenderer != null)
        {
            _lineRenderer.SetPosition(0, new Vector3(0, -transform.localPosition.y, 0));
            _lineRenderer.SetPosition(1, Vector3.zero);
        }

        if (_text3D != null)
        {
            _text3D.text = text;
            _text3D.color = _baseColor;
        }
    }

    public void UpdateIcon(Vector3 position, string text)
    {
        _killTimer = _killTime;

        transform.position = position;
        if (_lineRenderer != null)
        {
            _lineRenderer.SetPosition(0, new Vector3(0, -transform.localPosition.y, 0));
            _lineRenderer.SetPosition(1, Vector3.zero);
        }

        if (_text3D != null)
        {
            _text3D.text = text;
            _text3D.color = _baseColor;
        }
    }

    public Color GetColor()
    {
        return _modelMeshRenderer.sharedMaterial.color;
    }

    public Color GetEmission()
    {
        return _modelMeshRenderer.sharedMaterial.GetColor("_EmissionColor");
    }

    public void SetColor(Color mainColor, Color emissionColor)
    {
        _modelMeshRenderer.sharedMaterial.color = mainColor;
        _modelMeshRenderer.sharedMaterial.SetColor("_EmissionColor", emissionColor);
        if (_lineRenderer != null)
        {
            _lineRenderer.sharedMaterial.color = mainColor;
            _lineRenderer.sharedMaterial.SetColor("_EmissionColor", emissionColor);
        }
    }
}