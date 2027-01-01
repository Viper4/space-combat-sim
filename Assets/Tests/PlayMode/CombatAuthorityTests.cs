using System.Collections;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class CombatAuthorityTests
{
    private GameObject _projectile;
    private GameObject _target;

    [UnityTearDown]
    public IEnumerator DisposeObjects()
    {
        if (_projectile != null)
        {
            Object.Destroy(_projectile);
        }

        if (_target != null)
        {
            Object.Destroy(_target);
        }

        yield return null;
    }

    [Test]
    public void BulletCollisionDamagesTheTargetParent()
    {
        // Arrange
        ScaledRigidbody body = CreateProjectile(out _);
        StatSystem stats = CreateTarget();
        var child = new GameObject("Target Collider");
        child.transform.SetParent(_target.transform);
        var contact = CreateContact(child.transform);

        // Act
        body.RaiseCollisionEnter(contact);

        // Assert
        Assert.That(stats.health, Is.EqualTo(90f));
    }

    [Test]
    public void BulletIgnoresDuplicateCollisionCallback()
    {
        // Arrange
        ScaledRigidbody body = CreateProjectile(out _);
        StatSystem stats = CreateTarget();
        var contact = CreateContact(_target.transform);
        body.RaiseCollisionEnter(contact);

        // Act
        body.RaiseCollisionEnter(contact);

        // Assert
        Assert.That(stats.health, Is.EqualTo(90f));
    }

    [UnityTest]
    public IEnumerator BulletIsDestroyedAfterImpact()
    {
        // Arrange
        ScaledRigidbody body = CreateProjectile(out _);
        CreateTarget();
        var contact = CreateContact(_target.transform);

        // Act
        body.RaiseCollisionEnter(contact);
        yield return null;

        // Assert
        Assert.That(_projectile == null, Is.True);
    }

    [Test]
    public void MakingBulletVisualOnlyDisablesUnityCollisions()
    {
        // Arrange
        ScaledRigidbody body = CreateProjectile(out Bullet bullet);

        // Act
        bullet.MakeVisualOnly();

        // Assert
        Assert.That(body.attachedRigidbody.detectCollisions, Is.False);
    }

    [Test]
    public void VisualBulletCollisionDoesNotDamageTarget()
    {
        // Arrange
        ScaledRigidbody body = CreateProjectile(out Bullet bullet);
        bullet.MakeVisualOnly();
        StatSystem stats = CreateTarget();
        var contact = CreateContact(_target.transform);

        // Act
        body.RaiseCollisionEnter(contact);

        // Assert
        Assert.That(stats.health, Is.EqualTo(100f));
    }

    [UnityTest]
    public IEnumerator VisualBulletSurvivesCollisionCallback()
    {
        // Arrange
        ScaledRigidbody body = CreateProjectile(out Bullet bullet);
        bullet.MakeVisualOnly();
        CreateTarget();
        var contact = CreateContact(_target.transform);

        // Act
        body.RaiseCollisionEnter(contact);
        yield return null;

        // Assert
        Assert.That(_projectile != null, Is.True);
    }

    [TestCase(float.NaN)]
    [TestCase(float.PositiveInfinity)]
    [TestCase(-10f)]
    public void InvalidDamageLeavesHealthUnchanged(float amount)
    {
        // Arrange
        StatSystem stats = CreateTarget();

        // Act
        stats.Damage(amount);

        // Assert
        Assert.That(stats.health, Is.EqualTo(100f));
    }

    [Test]
    public void LethalDamageReportsOverflow()
    {
        // Arrange
        StatSystem stats = CreateTarget();
        stats.OnDeath = new();
        float? overflow = null;
        stats.OnDeath.AddListener(amount => overflow = amount);

        // Act
        stats.Damage(125f);

        // Assert
        Assert.That(stats.health, Is.Zero);
        Assert.That(overflow, Is.EqualTo(25f));
    }

    [Test]
    public void DamageAfterDeathDoesNotPublishAnotherDeath()
    {
        // Arrange
        StatSystem stats = CreateTarget();
        stats.OnDeath = new();
        int deathCount = 0;
        stats.OnDeath.AddListener(_ => deathCount++);
        stats.Damage(125f);

        // Act
        stats.Damage(5f);

        // Assert
        Assert.That(deathCount, Is.EqualTo(1));
    }

    private StatSystem CreateTarget()
    {
        _target = new GameObject("Damageable Target");
        return _target.AddComponent<StatSystem>();
    }

    private static ScaledSpacePhysics.CollisionInfo CreateContact(Transform target) => new()
    {
        transformB = target,
        contactPoint = new Vector3d(1e12, 0d, 0d)
    };

    private ScaledRigidbody CreateProjectile(out Bullet bullet)
    {
        _projectile = new GameObject("Test Projectile");
        _projectile.AddComponent<SphereCollider>();
        bullet = _projectile.AddComponent<Bullet>();
        return _projectile.GetComponent<ScaledRigidbody>();
    }
}
