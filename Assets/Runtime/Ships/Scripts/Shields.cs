using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Events;

[RequireComponent(typeof(StatSystem))]
public class Shields : MonoBehaviour
{
    public bool IsActive {get; private set;}

    private StatSystem _statSystem;
[FormerlySerializedAs("ship")]
    [SerializeField]
    private Ship _ship;
[FormerlySerializedAs("protectedStatSystem")]
    [SerializeField]
    [Tooltip("The thing this shield is protecting.")]
    private StatSystem _protectedStatSystem;
[FormerlySerializedAs("alertSystem")]
    [SerializeField]
    private AlertSystem _alertSystem;


[FormerlySerializedAs("colliderObject")]
    [SerializeField]
    private GameObject _colliderObject;
    private MeshRenderer _shieldRenderer;
    private Material _shieldMaterial;
    private Collider _shieldCollider;

[FormerlySerializedAs("dieTime")]
    [SerializeField]
    private float _dieTime = 0.5f;
[FormerlySerializedAs("minAlpha")]
    [SerializeField]
    private float _minAlpha = 0.1f;
[FormerlySerializedAs("maxAlpha")]
    [SerializeField]
    private float _maxAlpha = 1.0f;
[FormerlySerializedAs("minRadius")]
    [SerializeField]
    private float _minRadius = 0f;
[FormerlySerializedAs("maxRadius")]
    [SerializeField]
    private float _maxRadius = 0.5f;
[FormerlySerializedAs("shieldRippleEffect")]
    [SerializeField]
    private GameObject _shieldRippleEffect;
[FormerlySerializedAs("damageAfterDeath")]
    [SerializeField]
    private bool _damageAfterDeath = false;
[FormerlySerializedAs("damageDurationScale")]
    [SerializeField]
    private float _damageDurationScale = 0.01f;
[FormerlySerializedAs("damageMagnitudeScale")]
    [SerializeField]
    private float _damageMagnitudeScale = 0.005f;


[FormerlySerializedAs("OnActivate")]
    [SerializeField]
    private UnityEvent _OnActivate;
[FormerlySerializedAs("OnDeactivate")]
    [SerializeField]
    private UnityEvent _OnDeactivate;


    // Start is called before the first frame update
    void Start()
    {
        _statSystem = GetComponent<StatSystem>();
        _statSystem.OnDeath.AddListener(OnDeath);
        _shieldRenderer = _colliderObject.GetComponent<MeshRenderer>();
        _shieldMaterial = _shieldRenderer.material; // Clone material
        _shieldCollider = _colliderObject.GetComponent<Collider>();
        _colliderObject.SetActive(IsActive);
        if (_alertSystem != null)
        {
            _alertSystem.SetAlert("Shields", false);
        }
    }

    private void OnDestroy()
    {
        // Cleanup cloned material to avoid memory leaks
        if (_shieldMaterial != null)
        {
            Destroy(_shieldMaterial);
        }
    }

    public void ToggleShields(int state)
    {
        if (_statSystem.health <= 0 || (_ship != null && !_ship.isStarted))
            return;
        TrySetActive(state == 1);
    }

    private void TrySetActive(bool value)
    {
        if (IsActive == value)
            return;
        if (value)
        {
            if (_statSystem.health <= 0f)
                return;
            IsActive = true;
            _colliderObject.SetActive(true);
            _OnActivate?.Invoke();
            return;
        }
        IsActive = false;
        _colliderObject.SetActive(false);
        _OnDeactivate?.Invoke();
    }

    public void Damage(float amount, Vector3 origin)
    {
        if (IsActive)
        {
            Vector3 colliderPoint = _shieldCollider.ClosestPoint(origin);
            // Shields are up, damage the shield
            ShieldRipple ripple = Instantiate(_shieldRippleEffect, _colliderObject.transform).GetComponent<ShieldRipple>();
            ripple.Init(colliderPoint, amount * _damageDurationScale, _maxAlpha, _minAlpha, _maxRadius, _minRadius, amount * _damageMagnitudeScale);

            _statSystem.Damage(amount);
        }
        else
        {
            // Shields are down, damage the protected stat system
            if (_protectedStatSystem != null)
                _protectedStatSystem.Damage(amount);
        }
    }

    private void OnDeath(float remainingDamage)
    {
        IsActive = false;
        _colliderObject.SetActive(false);
        if (_damageAfterDeath && _protectedStatSystem != null)
            _protectedStatSystem.Damage(remainingDamage);
        StartCoroutine(DieAnimation());
        if (_alertSystem != null)
        {
            _alertSystem.SetAlert("Shields", true);
        }
    }

    private IEnumerator DieAnimation()
    {
        float timer = 0f;
        while(timer < _dieTime)
        {
            timer += Time.deltaTime;
            _shieldMaterial.SetFloat("_Alpha", timer / _dieTime);
            yield return null;
        }
        _shieldRenderer.enabled = false;
    }
}