using SpaceStuff;
using UnityEngine;
using UnityEngine.Serialization;

[RequireComponent(typeof(ScaledRigidbody))]
public class Bullet : MonoBehaviour
{
    private ScaledRigidbody _scaledRigidbody;
    private bool _visualOnly;
    private bool _impacted;

    [SerializeField]
    [Tooltip("Additional damage to apply besides already calculated collision damage.")]
    private float _damageAmount = 10;
    [SerializeField]
    private float _destroyDelay = 5;

    private void Awake()
    {
        _scaledRigidbody = GetComponent<ScaledRigidbody>();
        if (_destroyDelay > 0)
        {
            Destroy(gameObject, _destroyDelay);
        }
        _scaledRigidbody.OnScaledCollisionEnter += OnScaledCollide;
    }

    private void OnDestroy()
    {
        _scaledRigidbody.OnScaledCollisionEnter -= OnScaledCollide;
    }

    internal void MakeVisualOnly()
    {
        _visualOnly = true;
        _scaledRigidbody.EnableScaledColliders(false);
        _scaledRigidbody.DestroyScaledColliders();
        _scaledRigidbody.attachedRigidbody.detectCollisions = false;
    }

    private void OnScaledCollide(ScaledSpacePhysics.CollisionInfo collisionInfo)
    {
        ResolveImpact(collisionInfo.transformB, collisionInfo.contactPoint);
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (collision.contactCount == 0 || _visualOnly)
        {
            return;
        }

        Vector3d realPoint = _scaledRigidbody.scaledTransform.TransformRenderPoint(collision.GetContact(0).point);
        ResolveImpact(collision.collider.transform, realPoint);
    }

    private void ResolveImpact(Transform target, Vector3d realPoint)
    {
        if (_impacted || _visualOnly || !StatSystem.HasCombatAuthority || target == null)
        {
            return;
        }

        _impacted = true;
        Torpedo torpedo = target.GetComponentInParent<Torpedo>();
        if (torpedo != null)
        {
            torpedo.Detonate(null);
        }
        else
        {
            Ship.ApplyImpact(target, _damageAmount, realPoint, false);
        }

        Destroy(gameObject);
    }
}
