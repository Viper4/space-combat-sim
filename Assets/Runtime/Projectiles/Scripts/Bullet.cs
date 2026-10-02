using System.Collections;
using System.Collections.Generic;
using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;

/// <summary>
/// No need for NetworkBehaviour since we only sychronize the instantiation and let each client visually simulate the bullet.
/// Actual physics and effects of the bullet is handled by server only to determine hits/detonations/etc.
/// </summary>
[RequireComponent(typeof(ScaledRigidbody))]
public class Bullet : MonoBehaviour
{
    private ScaledRigidbody _scaledRigidbody;

[FormerlySerializedAs("damageAmount")]
    [SerializeField]
    [Tooltip("Additional damage to apply besides already calculated collision damage.")]
    private float _damageAmount = 10;
[FormerlySerializedAs("destroyDelay")]
    [SerializeField]
    private float _destroyDelay = 5;

    private void Awake()
    {
        _scaledRigidbody = GetComponent<ScaledRigidbody>();
        if(_destroyDelay > 0)
        {
            Destroy(gameObject, _destroyDelay);
        }
        _scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
    }

    private void OnDestroy()
    {
        _scaledRigidbody.OnScaledCollisionEnter -= OnScaledCollide;
    }

    private void OnScaledCollide(ScaledSpacePhysics.CollisionInfo collisionInfo)
    {
        switch(collisionInfo.transformB.tag)
        {
            case "Ship":
                Ship ship = collisionInfo.transformB.GetComponent<Ship>();
                ship.statSystem.Damage(_damageAmount);
                break;
            case "Torpedo":
                collisionInfo.transformB.GetComponent<Torpedo>().Detonate(null);
                break;
            case "Shields":
                collisionInfo.transformB.GetComponent<Shields>().Damage(_damageAmount, collisionInfo.contactPoint.ToVector3());
                break;
            default:
                if (collisionInfo.transformB.TryGetComponent<StatSystem>(out var statSystem))
                {
                    statSystem.Damage(_damageAmount);
                }
                break;
        }
        Destroy(gameObject);
    }

    private void OnCollisionEnter(Collision collision)
    {
        Vector3 contactPoint = collision.GetContact(0).point;
        switch(collision.transform.tag)
        {
            case "Ship":
                Ship ship = collision.transform.GetComponent<Ship>();
                ship.statSystem.Damage(_damageAmount);
                break;
            case "Torpedo":
                collision.transform.GetComponent<Torpedo>().Detonate(null);
                break;
            case "Shields":
                collision.transform.GetComponent<Shields>().Damage(_damageAmount, contactPoint);
                break;
            default:
                if (collision.transform.TryGetComponent<StatSystem>(out var statSystem))
                {
                    statSystem.Damage(_damageAmount);
                }
                break;
        }
        Destroy(gameObject);
    }
}