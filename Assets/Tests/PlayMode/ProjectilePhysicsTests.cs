#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using FishNet.Managing;
using FishNet.Managing.Object;
using FishNet.Managing.Server;
using FishNet.Object;
using NUnit.Framework;
using SpaceStuff;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class ProjectilePhysicsTests
{
    private const string BulletPath = "Assets/Runtime/Projectiles/Bullets/5.56 Bullet.prefab";
    private const string TorpedoPath = "Assets/Runtime/Projectiles/Torpedoes/Torpedo.prefab";
    private const string NetworkManagerPath = "Assets/Runtime/Multiplayer/Session/NetworkManager.prefab";
    private const double FarDistance = 6500d;
    private const double BulletTravelPerStep = 12d;
    private const double TorpedoTravelPerStep = 6d;

    private Scene _playModeScene;
    private Scene _fixtureScene;
    private ScaledSpacePhysics _physics;
    private ScaledRigidbody _origin;
    private GameObject _staging;
    private GameObject _torpedoPrefab;
    private SinglePrefabObjects _spawnablePrefabs;
    private ScaledRigidbody _bullet;
    private ScaledRigidbody _torpedo;

    [SetUp]
    public void CreatePhysicsFixture()
    {
        Assert.That(ScaledSpacePhysics.Instance == null, Is.True, "The fixture needs its own scaled physics service.");
        Assert.That(FloatingWorldOrigin.Instance == null, Is.True, "The fixture needs its own floating origin.");

        _playModeScene = SceneManager.GetActiveScene();
        _fixtureScene = SceneManager.CreateScene(nameof(ProjectilePhysicsTests));
        Assert.That(SceneManager.SetActiveScene(_fixtureScene), Is.True);
        _physics = new GameObject("Scaled Physics").AddComponent<ScaledSpacePhysics>();
        var origin = new GameObject("Origin").AddComponent<FloatingWorldOrigin>();
        _origin = origin.scaledRigidbody;
        _origin.attachedRigidbody.useGravity = false;
        _origin.scaledTransform.realPosition = new Vector3d(1e8, -1e8, 1e8);

        _staging = new GameObject("Inactive Muzzle");
        _staging.SetActive(false);
        InitializeOfflineNetwork();
    }

    [UnityTearDown]
    public IEnumerator UnloadFixtureScene()
    {
        if (!_fixtureScene.IsValid() || !_fixtureScene.isLoaded)
        {

            yield break;
        }

        if (_playModeScene.IsValid() && _playModeScene.isLoaded)
        {
            SceneManager.SetActiveScene(_playModeScene);
        }

        AsyncOperation unload = SceneManager.UnloadSceneAsync(_fixtureScene);
        yield return PlayModeWait.Until(() => unload.isDone, "Projectile fixture should unload.", seconds: 5d);
        Object.Destroy(_spawnablePrefabs);
        _spawnablePrefabs = null;
        _fixtureScene = default;
    }

    [UnityTest]
    public IEnumerator FastCrossingDetonatesNearbyMovingTorpedoWithAuthoredSettings()
    {
        // Arrange
        yield return ArrangeCrossing(100d, expectLocalFrame: true);

        // Act
        LaunchCrossing();
        yield return WaitForImpact();

        // Assert
        Assert.That(ExplosionCount(), Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator PhysXCcdDetonatesMovingTorpedoWithoutScaledColliders()
    {
        // Arrange
        yield return ArrangeCrossing(100d, expectLocalFrame: true);
        _bullet.EnableScaledColliders(false);
        _torpedo.EnableScaledColliders(false);
        _bullet.attachedRigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        _torpedo.attachedRigidbody.collisionDetectionMode = CollisionDetectionMode.Continuous;
        _torpedo.scaledTransform.realPosition = _origin.scaledTransform.realPosition + new Vector3d(103d, 0d, 0d);

        // Act
        _bullet.velocity = new Vector3d(BulletTravelPerStep / Time.fixedDeltaTime, 0d, 0d);
        _torpedo.velocity = new Vector3d(-TorpedoTravelPerStep / Time.fixedDeltaTime, 0d, 0d);
        yield return WaitForImpact();

        // Assert
        Assert.That(ExplosionCount(), Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ScaledSphereSweepDetonatesDistantMovingTorpedoBetweenEndpoints()
    {
        // Arrange
        yield return ArrangeCrossing(FarDistance, expectLocalFrame: false);

        // Act
        LaunchCrossing();
        yield return WaitForImpact();

        // Assert
        Assert.That(ExplosionCount(), Is.EqualTo(1));
    }

    [UnityTest]
    public IEnumerator ScaledSphereSweepDoesNotHitWhereTorpedoUsedToBe()
    {
        // Arrange
        yield return ArrangeCrossing(FarDistance, expectLocalFrame: false);
        _bullet.scaledTransform.realPosition += new Vector3d(0d, -TorpedoTravelPerStep / 2d, 0d);
        long firstStep = _physics.ContactStep;
        Vector3d intersection = _torpedo.scaledTransform.realPosition;

        // Act
        LaunchCrossing();
        yield return PlayModeWait.Until(() => _physics.ContactStep >= firstStep + 2,
            "The completed crossing should have been checked for contacts.", seconds: 5d);

        // Assert
        Assert.That(_torpedo != null, Is.True);
        Assert.That(_bullet != null, Is.True);
        Assert.That(_bullet.scaledTransform.realPosition.x, Is.GreaterThan(intersection.x));
        Assert.That(_torpedo.scaledTransform.realPosition.y, Is.GreaterThan(intersection.y));
    }

    [UnityTest]
    public IEnumerator FixedStepPublishesLatestTorpedoPoseBeforeForceApplication()
    {
        // Arrange
        _torpedo = Spawn(TorpedoPath, new Vector3d(100d, 0d, 0d));
        yield return null;
        Assert.That(_torpedo.scaledTransform.HasLocalCollisionGeometry, Is.True);
        Vector3d origin = _origin.scaledTransform.realPosition;
        Vector3d start = _torpedo.scaledTransform.realPosition;
        double sampledError = double.PositiveInfinity;
        bool sampled = false;

        void SamplePose(ScaledRigidbody body)
        {
            if (body != _torpedo || sampled)
            {
                return;
            }

            Vector3d solvedPosition = origin + body.attachedRigidbody.position.ToVector3d();
            if (solvedPosition.y - start.y < TorpedoTravelPerStep / 2d)
            {
                return;
            }

            sampledError = (body.scaledTransform.realPosition - solvedPosition).magnitude;
            sampled = true;
        }

        _physics.GravityStep += SamplePose;

        // Act
        try
        {
            _torpedo.velocity = new Vector3d(0d, TorpedoTravelPerStep / Time.fixedDeltaTime, 0d);
            yield return PlayModeWait.Until(() => sampled,
                "A moving local torpedo should publish a pose from a completed PhysX step.", seconds: 5d);
        }
        finally
        {
            _physics.GravityStep -= SamplePose;
        }

        // Assert
        Assert.That(sampledError, Is.LessThan(0.001d), "Fixed-step consumers should read the completed PhysX pose.");
    }

    [UnityTest]
    public IEnumerator BulletTrailStaysOnLaunchLineInMovingOriginFrame()
    {
        // Arrange
        var camera = new GameObject("Tracer Camera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 50f;
        camera.transform.position = new Vector3(25f, 0f, -20f);
        _bullet = Spawn(BulletPath, new Vector3d(25d, 0d, 0d));
        Assert.That(_bullet.scaledTransform.HasLocalCollisionGeometry, Is.True);
        var trail = _bullet.GetComponent<TrailRenderer>();
        trail.enabled = true;
        trail.emitting = true;
        trail.time = 0.5f;

        Vector3 launchPoint = _bullet.transform.position;
        Vector3 direction = new Vector3(4f, 3f, 0f).normalized;
        Vector3d originVelocity = new(41d, -32d, 0d);

        // Act
        _origin.velocity = originVelocity;
        _bullet.velocity = originVelocity + (direction * 300f).ToVector3d();
        yield return PlayModeWait.Until(() => trail.positionCount >= 3,
            "The tracer should publish positions across several rendered frames.", seconds: 3d);
        var positions = new Vector3[trail.positionCount];
        int count = trail.GetPositions(positions);

        // Assert
        Assert.That(count, Is.GreaterThanOrEqualTo(3));
        Assert.That((positions[count - 1] - positions[0]).magnitude, Is.GreaterThan(1f));
        for (int i = 0; i < count; i++)
        {
            float sidewaysDrift = Vector3.Cross(direction, positions[i] - launchPoint).magnitude;
            Assert.That(sidewaysDrift, Is.LessThan(0.005f), $"Tracer point {i} left its launch line.");
        }
    }

    [UnityTest]
    public IEnumerator ScaledSphereSweepDoesNotSpinCenteredAsteroidProxy()
    {
        // Arrange
        ScaledRigidbody bullet = CreateCollisionSphere("Bullet proxy", new Vector3d(6494d, 0d, 0d), 0.02f, 0.01d);
        ScaledRigidbody asteroid = CreateCollisionSphere("Asteroid proxy", new Vector3d(6500d, -3d, 0d), 1f, 1000d);
        bool hit = false;
        asteroid.OnScaledCollisionEnter += _ => hit = true;
        yield return null;

        // Act
        bullet.velocity = new Vector3d(12d / Time.fixedDeltaTime, 0d, 0d);
        asteroid.velocity = new Vector3d(0d, 6d / Time.fixedDeltaTime, 0d);
        yield return PlayModeWait.Until(() => hit, "The scaled proxies should collide.", seconds: 5d);
        yield return null;

        // Assert
        Assert.That(asteroid.angularVelocity.magnitude, Is.LessThan(0.001f));
    }

    [UnityTest]
    public IEnumerator ScaledRamTransfersMomentumToHeavyAsteroidProxy()
    {
        // Arrange
        ScaledRigidbody ship = CreateCollisionSphere("Ship proxy", new Vector3d(6494d, 0d, 0d), 1f, 25000d);
        ScaledRigidbody asteroid = CreateCollisionSphere("Asteroid proxy", new Vector3d(6500d, 0d, 0d), 1f, 250000d);
        bool hit = false;
        ship.OnScaledCollisionEnter += _ => hit = true;
        yield return null;
        double approachSpeed = 12d / Time.fixedDeltaTime;

        // Act
        ship.velocity = new Vector3d(approachSpeed, 0d, 0d);
        yield return PlayModeWait.Until(() => hit, "The scaled proxies should collide.", seconds: 5d);

        // Assert
        Assert.That(ship.velocity.x, Is.LessThan(approachSpeed));
        Assert.That(asteroid.velocity.x, Is.GreaterThan(0d));
        Assert.That((ship.mass * ship.velocity.x) + (asteroid.mass * asteroid.velocity.x),
            Is.EqualTo(ship.mass * approachSpeed).Within(0.01d));
    }

    private ScaledRigidbody CreateCollisionSphere(string name, Vector3d offset, float radius, double mass)
    {
        var sphere = new GameObject(name);
        sphere.AddComponent<SphereCollider>().radius = radius;
        var body = sphere.AddComponent<ScaledRigidbody>();
        body.attachedRigidbody.useGravity = false;
        body.mass = mass;
        body.scaledTransform.realPosition = _origin.scaledTransform.realPosition + offset;
        body.collisionDetection = CollisionDetectionMode.Continuous;
        sphere.AddComponent<ScaledCollider>().SetRadius(radius);
        return body;
    }

    private IEnumerator ArrangeCrossing(double distance, bool expectLocalFrame)
    {
        _bullet = Spawn(BulletPath, new Vector3d(distance - (BulletTravelPerStep / 2d), 0d, 0d));
        _torpedo = Spawn(TorpedoPath, new Vector3d(distance, -TorpedoTravelPerStep / 2d, 0d));
        yield return null;

        Assert.That(_bullet.scaledTransform.HasLocalCollisionGeometry, Is.EqualTo(expectLocalFrame));
        Assert.That(_torpedo.scaledTransform.HasLocalCollisionGeometry, Is.EqualTo(expectLocalFrame));
        Assert.That(_bullet.scaledTransform.UsesLocalPhysicsFrame, Is.EqualTo(expectLocalFrame));
        Assert.That(_torpedo.scaledTransform.UsesLocalPhysicsFrame, Is.EqualTo(expectLocalFrame));
    }

    private void LaunchCrossing()
    {
        double step = Time.fixedDeltaTime;
        _bullet.velocity = new Vector3d(BulletTravelPerStep / step, 0d, 0d);
        _torpedo.velocity = new Vector3d(0d, TorpedoTravelPerStep / step, 0d);
    }

    private ScaledRigidbody Spawn(string path, Vector3d originOffset)
    {
        GameObject prefab = path == TorpedoPath ? _torpedoPrefab : AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(prefab, Is.Not.Null, path);
        Vector3 muzzlePosition = originOffset.ToVector3();
        _staging.transform.position = muzzlePosition;
        GameObject clone = Object.Instantiate(prefab, muzzlePosition, Quaternion.identity, _staging.transform);
        clone.GetComponent<ScaledTransform>().realPosition = _origin.scaledTransform.realPosition + originOffset;
        _staging.SetActive(true);
        clone.transform.SetParent(null, true);
        _staging.SetActive(false);
        return clone.GetComponent<ScaledRigidbody>();
    }

    private void InitializeOfflineNetwork()
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(TorpedoPath);
        Assert.That(prefab, Is.Not.Null);
        var templates = new GameObject("Projectile Templates");
        templates.SetActive(false);
        _torpedoPrefab = Object.Instantiate(prefab, templates.transform);
        _torpedoPrefab.name = prefab.name;

        _spawnablePrefabs = ScriptableObject.CreateInstance<SinglePrefabObjects>();
        _spawnablePrefabs.AddObject(_torpedoPrefab.GetComponent<NetworkObject>(), initializeAdded: false);

        GameObject networkPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(NetworkManagerPath);
        Assert.That(networkPrefab, Is.Not.Null);
        GameObject networkRoot = Object.Instantiate(networkPrefab, templates.transform);
        while (networkRoot.transform.childCount > 0)
        {
            networkRoot.transform.GetChild(0).SetParent(templates.transform, false);
        }

        networkRoot.GetComponent<ServerManager>().SetStartOnHeadless(false);
        var manager = networkRoot.GetComponent<NetworkManager>();
        manager.SpawnablePrefabs = _spawnablePrefabs;
        using var settings = new SerializedObject(manager);
        settings.FindProperty("_dontDestroyOnLoad").boolValue = false;
        settings.FindProperty("_runInBackground").boolValue = Application.runInBackground;
        settings.ApplyModifiedPropertiesWithoutUndo();
        networkRoot.transform.SetParent(null, false);
        Assert.That(manager.Initialized && manager.IsOffline, Is.True);
    }

    private IEnumerator WaitForImpact() =>
        PlayModeWait.Until(() => _bullet == null && _torpedo == null,
            "The bullet should hit and detonate the torpedo during the crossing.", seconds: 3d);

    private int ExplosionCount() => _fixtureScene.GetRootGameObjects().Count(root => root.name == "Explosion 2(Clone)");
}
#endif
