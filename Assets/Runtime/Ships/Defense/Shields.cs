using System.Collections;
using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Events;

[RequireComponent(typeof(StatSystem))]
public class Shields : MonoBehaviour
{
    public bool IsActive { get; private set; }

    private StatSystem _statSystem;
    internal StatSystem Stats => _statSystem;
    [SerializeField]
    private Ship _ship;
    [SerializeField]
    [Tooltip("The thing this shield is protecting.")]
    private StatSystem _protectedStatSystem;
    [SerializeField]
    private AlertSystem _alertSystem;

    [SerializeField]
    private GameObject _colliderObject;
    private MeshRenderer _shieldRenderer;
    private Material _shieldMaterial;
    private Collider _shieldCollider;

    [SerializeField]
    private float _dieTime = 0.5f;
    [SerializeField]
    private float _minAlpha = 0.1f;
    [SerializeField]
    private float _maxAlpha = 1.0f;
    [SerializeField]
    private float _minRadius = 0f;
    [SerializeField]
    private float _maxRadius = 0.5f;
    [SerializeField]
    private GameObject _shieldRippleEffect;
    [SerializeField]
    private bool _damageAfterDeath = false;
    [SerializeField]
    private float _damageDurationScale = 0.01f;
    [SerializeField]
    private float _damageMagnitudeScale = 0.005f;

    [SerializeField]
    private UnityEvent _OnActivate;
    [SerializeField]
    private UnityEvent _OnDeactivate;

    private void Awake()
    {
        _statSystem = GetComponent<StatSystem>();
        _statSystem.OnDeath.AddListener(OnDeath);
        _shieldRenderer = _colliderObject.GetComponent<MeshRenderer>();
        _shieldMaterial = _shieldRenderer.material; // Clone material
        _shieldCollider = _colliderObject.GetComponent<Collider>();
        _colliderObject.SetActive(IsActive);
    }

    private void Start()
    {
        if (_alertSystem != null)
        {
            _alertSystem.SetAlert("Shields", false);
        }
    }

    private void OnDestroy()
    {
        _statSystem.OnDeath?.RemoveListener(OnDeath);
        // Cleanup cloned material to avoid memory leaks
        if (_shieldMaterial != null)
        {
            Destroy(_shieldMaterial);
        }
    }

    public void ToggleShields(int state)
    {
        if (state != 0 && state != 1)
        {
            return;
        }

        if (_ship != null)
        {
            _ship.RequestShieldState(state == 1);
        }
        else if (StatSystem.HasCombatAuthority)
        {
            SetActive(state == 1);
        }
    }

    internal void SetActive(bool value)
    {
        if (IsActive == value || (value && _statSystem.health <= 0f))
        {
            return;
        }

        IsActive = value;
        _colliderObject.SetActive(value);
        if (value)
        {
            _OnActivate?.Invoke();
        }
        else
        {
            _OnDeactivate?.Invoke();
        }
    }

    internal void ApplyImpact(float amount, Vector3d realPoint)
    {
        if (!StatSystem.HasCombatAuthority)
        {
            return;
        }

        if (IsActive)
        {
            ShowHit(amount, realPoint);
            if (_ship != null)
            {
                _ship.PublishShieldHit(amount, realPoint);
            }

            _statSystem.Damage(amount);
        }
        else
        {
            if (_protectedStatSystem != null)
            {
                _protectedStatSystem.Damage(amount);
            }
        }
    }

    internal void ShowHit(float amount, Vector3d realPoint)
    {
        ScaledTransform scaledTransform = _ship != null ? _ship.scaledRigidbody.scaledTransform : GetComponentInParent<ScaledTransform>();
        if (scaledTransform == null || _shieldRippleEffect == null || !IsActive)
        {
            return;
        }

        Vector3 renderPoint = scaledTransform.TransformRealPoint(realPoint);
        if (!float.IsFinite(renderPoint.x) || !float.IsFinite(renderPoint.y) || !float.IsFinite(renderPoint.z))
        {
            return;
        }

        Vector3 colliderPoint = _shieldCollider.ClosestPoint(renderPoint);
        ShieldRipple ripple = Instantiate(_shieldRippleEffect, _colliderObject.transform).GetComponent<ShieldRipple>();
        ripple.Init(colliderPoint, amount * _damageDurationScale, _maxAlpha, _minAlpha, _maxRadius, _minRadius, amount * _damageMagnitudeScale);
    }

    private void OnDeath(float remainingDamage)
    {
        SetActive(false);
        if (_ship != null)
        {
            _ship.PublishShieldDeath();
        }

        if (_damageAfterDeath && _protectedStatSystem != null && StatSystem.HasCombatAuthority)
        {
            _protectedStatSystem.Damage(remainingDamage);
        }

        StartCoroutine(DieAnimation());
        if (_alertSystem != null)
        {
            _alertSystem.SetAlert("Shields", true);
        }
    }

    private IEnumerator DieAnimation()
    {
        float timer = 0f;
        while (timer < _dieTime)
        {
            timer += Time.deltaTime;
            _shieldMaterial.SetFloat("_Alpha", timer / _dieTime);
            yield return null;
        }
        _shieldRenderer.enabled = false;
    }
}