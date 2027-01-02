using System.Collections;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public sealed class TerrainMovingProxyTests
{
    private const float StepSeconds = 0.02f;
    private const float HullRadiusMeters = 0.5f;
    private const float VerticalSpeedMetersPerSecond = 0.5f;
    private const float SpinRadiansPerSecond = 0.05f;
    private const int SettlingSteps = 30;
    private const int MovingSteps = 20;

    private Scene _scene;
    private PhysicsScene _physics;
    private Mesh _terrainMesh;

    [SetUp]
    public void CreateFixtureScene()
    {
        _scene = SceneManager.CreateScene(nameof(TerrainMovingProxyTests), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        _physics = _scene.GetPhysicsScene();
        _terrainMesh = new Mesh
        {
            vertices = new[]
            {
                new Vector3(-8f, 0f, -8f),
                new Vector3(-8f, 0f, 8f),
                new Vector3(8f, 0f, 8f),
                new Vector3(8f, 0f, -8f)
            },
            triangles = new[] { 0, 1, 2, 0, 2, 3 }
        };
    }

    [UnityTearDown]
    public IEnumerator UnloadFixtureScene()
    {
        if (_scene.IsValid() && _scene.isLoaded)
        {
            AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
            yield return PlayModeWait.Until(() => unload.isDone, "Moving terrain fixture should unload.", seconds: 5d);
        }

        Object.Destroy(_terrainMesh);
    }

    [Test]
    public void MovingTerrainProxyCarriesHullAtItsSurfaceNormalVelocity()
    {
        // Arrange
        ContactPair pair = CreateContactPair(Vector3.zero);
        Settle(pair);

        // Act
        for (int step = 1; step <= MovingSteps; step++)
        {
            pair.CommandStep(step);
            _physics.Simulate(StepSeconds);
        }

        // Assert
        AssertSurfaceContact(pair, MovingSteps);
        Assert.That(pair.Hull.position.y, Is.GreaterThan(0.65f));
    }

    [Test]
    public void MovingTerrainProxyPreservesNativeContactAcrossOriginRebase()
    {
        // Arrange
        ContactPair control = CreateContactPair(new Vector3(-64f, 0f, 0f));
        ContactPair rebased = CreateContactPair(new Vector3(64f, 0f, 0f));
        Settle(control, rebased);
        for (int step = 1; step <= MovingSteps; step++)
        {
            control.CommandStep(step);
            rebased.CommandStep(step);
            _physics.Simulate(StepSeconds);
        }

        // Act
        rebased.Rebase(new Vector3(128f, -64f, 32f));

        // Assert
        for (int step = MovingSteps + 1; step <= 2 * MovingSteps; step++)
        {
            control.CommandStep(step);
            rebased.CommandStep(step);
            _physics.Simulate(StepSeconds);

            Vector3 expectedOffset = control.Hull.position - control.Terrain.position;
            Vector3 rebasedOffset = rebased.Hull.position - rebased.Terrain.position;
            Assert.That(Vector3.Distance(rebasedOffset, expectedOffset), Is.LessThan(0.02f), $"Relative position at step {step}.");
            Assert.That(Vector3.Distance(rebased.Hull.linearVelocity, control.Hull.linearVelocity),
                Is.LessThan(0.05f), $"Hull velocity at step {step}.");
            AssertSurfaceContact(rebased, step);
        }
    }

    private ContactPair CreateContactPair(Vector3 origin)
    {
        Rigidbody terrain = CreateRigidbody("Moving terrain proxy", origin);
        terrain.isKinematic = true;
        MeshCollider meshCollider = terrain.gameObject.AddComponent<MeshCollider>();
        meshCollider.convex = false;
        meshCollider.sharedMesh = _terrainMesh;

        Rigidbody hull = CreateRigidbody("Dynamic hull", origin + new Vector3(2f, HullRadiusMeters + 0.05f, 1f));
        hull.gameObject.AddComponent<SphereCollider>().radius = HullRadiusMeters;
        return new ContactPair(terrain, hull, origin);
    }

    private Rigidbody CreateRigidbody(string objectName, Vector3 position)
    {
        var bodyObject = new GameObject(objectName);
        SceneManager.MoveGameObjectToScene(bodyObject, _scene);
        bodyObject.transform.position = position;
        Rigidbody body = bodyObject.AddComponent<Rigidbody>();
        body.useGravity = false;
        return body;
    }

    private void Settle(params ContactPair[] pairs)
    {
        for (int step = 0; step < SettlingSteps; step++)
        {
            foreach (ContactPair pair in pairs)
            {
                pair.ApplyGravity();
            }

            _physics.Simulate(StepSeconds);
        }
    }

    private static void AssertSurfaceContact(ContactPair pair, int step)
    {
        Vector3 normal = pair.Terrain.rotation * Vector3.up;
        float hullDistance = Vector3.Dot(pair.Hull.position - pair.Terrain.position, normal);
        Vector3 contactPoint = pair.Hull.position - (hullDistance * normal);
        Vector3d translation = new(0.0, VerticalSpeedMetersPerSecond, 0.0);
        Vector3d spin = new(0.0, 0.0, SpinRadiansPerSecond);
        BodyFixedPose pose = new((ulong)step, pair.Terrain.position.ToVector3d(), pair.Terrain.rotation, translation, spin);
        Vector3 surfaceVelocity = pose.RealVelocityAtRealPointMetersPerSecond(contactPoint.ToVector3d()).ToVector3();

        Assert.That(hullDistance, Is.EqualTo(HullRadiusMeters).Within(0.025f), $"Surface separation at step {step}.");
        Assert.That(Vector3.Dot(pair.Hull.linearVelocity - surfaceVelocity, normal),
            Is.EqualTo(0f).Within(0.05f), $"Surface-relative normal velocity at step {step}.");
    }

    private sealed class ContactPair
    {
        private Vector3 _origin;

        public Rigidbody Terrain { get; }
        public Rigidbody Hull { get; }

        public ContactPair(Rigidbody terrain, Rigidbody hull, Vector3 origin)
        {
            Terrain = terrain;
            Hull = hull;
            _origin = origin;
        }

        public void ApplyGravity()
        {
            Hull.AddForce(Vector3.down * 10f, ForceMode.Acceleration);
        }

        public void CommandStep(int step)
        {
            float time = step * StepSeconds;
            Terrain.MovePosition(_origin + (VerticalSpeedMetersPerSecond * time * Vector3.up));
            Terrain.MoveRotation(Quaternion.AngleAxis(SpinRadiansPerSecond * time * Mathf.Rad2Deg, Vector3.forward));
            ApplyGravity();
        }

        public void Rebase(Vector3 offset)
        {
            _origin -= offset;
            Terrain.position -= offset;
            Hull.position -= offset;
        }
    }
}
