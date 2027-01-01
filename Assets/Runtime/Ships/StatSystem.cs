using System;
using FishNet;
using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Events;

public class StatSystem : MonoBehaviour
{
    public bool immune = false;

    public float health = 100;
    public float maxHealth = 100;

    [SerializeField]
    private Animation _damageAnimation;
    public SliderIndicator healthIndicator;

    [SerializeField]
    private ParticleSystem _damageParticles;

    public UnityEvent<float> OnHealthChanged;
    public UnityEvent<float> OnDeath;

    internal static bool HasCombatAuthority => InstanceFinder.IsOffline || InstanceFinder.IsServerStarted;

    internal event Action<float> HealthChanged;

    private float _lastDamageTime = float.NegativeInfinity;
    [SerializeField]
    private float _damageCooldown = 0.5f;

    private void Start()
    {
        if (healthIndicator != null)
        {
            healthIndicator.UpdateUI(health, maxHealth);
        }
    }

    public void Damage(float amount)
    {
        if (!HasCombatAuthority || immune || health <= 0f || !float.IsFinite(amount) || amount <= 0f)
        {
            return;
        }

        float remainingHealth = health - amount;
        SetHealth(Mathf.Max(remainingHealth, 0f), Mathf.Max(-remainingHealth, 0f));
    }

    public void Heal(float amount)
    {
        if (!HasCombatAuthority || !float.IsFinite(amount) || amount <= 0f)
        {
            return;
        }

        SetHealth(Mathf.Min(health + amount, maxHealth), 0f);
    }

    internal void ApplyReplicatedHealth(float value)
    {
        if (float.IsFinite(value) && value >= 0f)
        {
            SetHealth(value, 0f);
        }
    }

    private void SetHealth(float value, float excessDamage)
    {
        float previous = health;
        if (value == previous)
        {
            return;
        }

        health = value;
        if (healthIndicator != null)
        {
            healthIndicator.UpdateUI(health, maxHealth);
        }

        HealthChanged?.Invoke(health);
        if (previous > 0f && health <= 0f)
        {
            OnDeath?.Invoke(excessDamage);
        }
        if (health < previous && Time.time - _lastDamageTime >= _damageCooldown)
        {
            _lastDamageTime = Time.time;
            if (_damageAnimation != null)
            {
                _damageAnimation.Play();
            }
        }
        OnHealthChanged?.Invoke(health - previous);
    }

    public void DestroyTarget(GameObject targetGO)
    {
        if (HasCombatAuthority)
        {
            Destroy(targetGO);
        }
    }
}