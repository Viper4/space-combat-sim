using System.Collections;
using System.Collections.Generic;
using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(MeshRenderer))]
public class Atmosphere : MonoBehaviour
{
[FormerlySerializedAs("planet")]
    [SerializeField]
    private ScaledTransform _planet;
[FormerlySerializedAs("lightSource")]
    [SerializeField]
    private SpaceLight _lightSource;
    private MeshRenderer _meshRenderer;
[FormerlySerializedAs("sourceMaterial")]
    [SerializeField]
    private Material _sourceMaterial;
    private Material _material;

    private void OnValidate()
    {
        if(_lightSource != null)
        {
            Init();
            UpdateMaterial();
        }
    }

    void Start()
    {
        Init();
    }

    void Update()
    {
        UpdateMaterial();
    }

    private void Init()
    {
        if (_meshRenderer == null)
            _meshRenderer = GetComponent<MeshRenderer>();
        if (_material == null)
            _material = Instantiate(_sourceMaterial);
        _meshRenderer.sharedMaterial = _material;
    }

    private void UpdateMaterial()
    {
        if (_planet == null || _lightSource == null || _lightSource.scaledTransform == null)
            return;
        float radius = Mathf.Max(_planet.transform.localScale.x, _planet.transform.localScale.y, _planet.transform.localScale.z);
        _material.SetVector("_LightDirection", (_planet.realPosition - _lightSource.scaledTransform.realPosition).normalized.ToVector3());
        _material.SetColor("_LightColor", _lightSource.baseColor);
        _material.SetVector("_PlanetPosition", _planet.transform.position);
        _material.SetFloat("_PlanetRadius", radius);
        _material.SetFloat("_AtmosphereRadius", radius + 2);
    }
}