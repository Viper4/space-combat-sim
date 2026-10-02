using UnityEngine;
using UnityEngine.Serialization;
using UnityEngine.Events;

public class StatSystem : MonoBehaviour
{
    public bool immune = false;

    public float health = 100;
    public float maxHealth = 100;


[FormerlySerializedAs("damageAnimation")]
    [SerializeField]
    private Animation _damageAnimation;
    public SliderIndicator healthIndicator;


[FormerlySerializedAs("damageParticles")]
    [SerializeField]
    private ParticleSystem _damageParticles;

    public UnityEvent<float> OnHealthChanged;
    public UnityEvent<float> OnDeath;

    // Prevent lag from excessive event calls or excessive slider value changes, and allow for smooth animation
    private float _lastDamageTime = 0;
[FormerlySerializedAs("damageCooldown")]
    [SerializeField]
    private float _damageCooldown = 0.5f;

    private void Start()
    {
        if (healthIndicator != null)
            healthIndicator.UpdateUI(health, maxHealth);
    }

    public void Damage(float amount)
    {
        if (immune || health <= 0)
            return;
        health -= amount;

        if (health <= 0)
        {
            OnDeath?.Invoke(health);
            health = 0;
            if (healthIndicator != null)
                healthIndicator.UpdateUI(health, maxHealth);
        }

        if (Time.time - _lastDamageTime < _damageCooldown)
            return;
        _damageCooldown = Time.time;

        if (_damageAnimation != null)
        {
            _damageAnimation.Play();
        }
        if (healthIndicator != null)
            healthIndicator.UpdateUI(health, maxHealth);
        OnHealthChanged?.Invoke(-amount);
    }

    public void Heal(float amount)
    {
        health += amount;
        health = Mathf.Clamp(health, 0, maxHealth);
        healthIndicator.UpdateUI(health, maxHealth);
        OnHealthChanged?.Invoke(amount);
    }

    public void DestroyTarget(GameObject GO)
    {
        Destroy(GO);
    }
}