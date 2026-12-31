using System.Collections;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;
using UnityEngine.TestTools;

namespace Redshift.Tests.PlayMode
{
    public sealed class CombatAuthorityTests
    {
        private GameObject _projectile;
        private GameObject _target;

        [UnityTearDown]
        public IEnumerator DisposeObjects()
        {
            if (_projectile != null)
                Object.Destroy(_projectile);
            if (_target != null)
                Object.Destroy(_target);
            yield return null;
        }

        [UnityTest]
        public IEnumerator BulletAppliesDamageOnlyOnceThroughRepeatedCollisionCallbacks()
        {
            ScaledRigidbody projectileBody = CreateProjectile(out _);
            _target = new GameObject("Damageable Target");
            var stats = _target.AddComponent<StatSystem>();
            var child = new GameObject("Target Collider");
            child.transform.SetParent(_target.transform);

            var contact = new ScaledSpacePhysics.CollisionInfo
            {
                transformB = child.transform,
                contactPoint = new Vector3d(1e12, 0.0, 0.0)
            };

            projectileBody.RaiseCollisionEnter(contact);
            projectileBody.RaiseCollisionEnter(contact);

            Assert.That(stats.health, Is.EqualTo(90f));
            yield return null;
            Assert.That(_projectile == null, Is.True);
        }

        [UnityTest]
        public IEnumerator VisualBulletDisablesContactsAndCannotDamage()
        {
            ScaledRigidbody projectileBody = CreateProjectile(out Bullet bullet);
            _target = new GameObject("Damageable Target");
            var stats = _target.AddComponent<StatSystem>();

            bullet.MakeVisualOnly();
            projectileBody.RaiseCollisionEnter(new ScaledSpacePhysics.CollisionInfo
            {
                transformB = _target.transform,
                contactPoint = Vector3d.zero
            });

            Assert.That(projectileBody.attachedRigidbody.detectCollisions, Is.False);
            Assert.That(stats.health, Is.EqualTo(100f));
            yield return null;
            Assert.That(_projectile != null, Is.True);
        }

        [Test]
        public void DamageRejectsInvalidAmountsAndPublishesOneDeathWithPositiveOverflow()
        {
            _target = new GameObject("Damageable Target");
            var stats = _target.AddComponent<StatSystem>();
            stats.OnDeath = new();
            int deathCount = 0;
            float overflow = 0f;
            stats.OnDeath.AddListener(amount =>
            {
                deathCount++;
                overflow = amount;
            });

            stats.Damage(float.NaN);
            stats.Damage(float.PositiveInfinity);
            stats.Damage(-10f);
            Assert.That(stats.health, Is.EqualTo(100f));

            stats.Damage(125f);
            stats.Damage(5f);

            Assert.That(stats.health, Is.Zero);
            Assert.That(deathCount, Is.EqualTo(1));
            Assert.That(overflow, Is.EqualTo(25f));
        }

        private ScaledRigidbody CreateProjectile(out Bullet bullet)
        {
            _projectile = new GameObject("Test Projectile");
            _projectile.AddComponent<SphereCollider>();
            bullet = _projectile.AddComponent<Bullet>();
            return _projectile.GetComponent<ScaledRigidbody>();
        }
    }
}
