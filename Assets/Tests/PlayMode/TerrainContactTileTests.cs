using System;
using System.Collections;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public sealed class TerrainContactTileTests
{
    private const double RadiusMeters = 1000.0;
    private const float StepSeconds = 0.02f;
    private readonly TerrainTileAddress _address = new(1, TerrainCubeFace.Top, 3, 3, 3);
    private readonly Vector3d _bodyCenter = new(4e12, 2e12, -3e12);
    private Scene _scene;
    private ShapeSettings _settings;
    private TerrainSurfaceSampler _sampler;
    private TerrainContactTile _tile;
    private Vector3d _anchor;
    private Vector3d _origin;
    private Vector3 _up;

    [SetUp]
    public void CookTerrainTile()
    {
        _scene = SceneManager.CreateScene(nameof(TerrainContactTileTests), new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        _settings = ScriptableObject.CreateInstance<ShapeSettings>();
        _settings.filterLayers = Array.Empty<ShapeSettings.FilterLayer>();
        _sampler = new TerrainSurfaceSampler(1, 1, RadiusMeters, _settings);
        _anchor = _address.SampleAnchorMeters(_sampler);
        _origin = _bodyCenter + _anchor;
        _up = TerrainSurfaceSampler.Normalize(_anchor).ToVector3();
        _tile = new TerrainContactTile(_scene, 0);
        _tile.Cook(_sampler, _address, 17);
    }

    [UnityTearDown]
    public IEnumerator UnloadFixture()
    {
        _tile.Dispose();
        Object.Destroy(_settings);
        AsyncOperation unload = SceneManager.UnloadSceneAsync(_scene);
        yield return PlayModeWait.Until(() => unload.isDone, "Contact tile fixture should unload.", seconds: 5d);
    }

    [Test]
    public void MatchingTileOwnsNativeContactAtARebasedSurface()
    {
        // Arrange
        const float hullRadius = 0.5f;
        var hullObject = new GameObject("Terrain contact hull");
        SceneManager.MoveGameObjectToScene(hullObject, _scene);
        hullObject.transform.position = _up * 1.25f;
        var hull = hullObject.AddComponent<Rigidbody>();
        hull.useGravity = false;
        hullObject.AddComponent<SphereCollider>().radius = hullRadius;
        PhysicsScene physics = _scene.GetPhysicsScene();

        // Act
        int eligibleSteps = 0;
        for (ulong step = 0; step < 100; step++)
        {
            if (Prepare(_sampler, step, step, _anchor + hull.position.ToVector3d(), 2.0))
                eligibleSteps++;
            hull.AddForce(-10f * _up, ForceMode.Acceleration);
            physics.Simulate(StepSeconds);
        }

        // Assert
        Assert.That(eligibleSteps, Is.EqualTo(100));
        Assert.That(Vector3.Dot(hull.position, _up), Is.EqualTo(hullRadius).Within(0.025f));
        Assert.That(Vector3.Dot(hull.linearVelocity, _up), Is.EqualTo(0f).Within(0.05f));
    }

    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(false, true)]
    public void UncoveredOrStaleStepDisablesThePreviouslyReadyCollider(bool staleStep, bool staleGeneration)
    {
        // Arrange
        Assert.That(Prepare(_sampler, 0, 0, _anchor, 1.0), Is.True);
        PhysicsScene physics = _scene.GetPhysicsScene();
        physics.Simulate(StepSeconds);
        Assert.That(physics.Raycast(_up * 2f, -_up, 3f), Is.True);
        TerrainSurfaceSampler sampler = staleGeneration ? new TerrainSurfaceSampler(1, 2, RadiusMeters, _settings) : _sampler;
        Vector3d center = staleStep || staleGeneration ? _anchor : _sampler.SamplePositionMeters(_address.SampleDirection(2, 0, 0));

        // Act
        bool accepted = Prepare(sampler, 1, staleStep ? 0UL : 1UL, center, 1.0);
        physics.Simulate(StepSeconds);

        // Assert
        Assert.That(accepted, Is.False);
        Assert.That(physics.Raycast(_up * 2f, -_up, 3f), Is.False);
    }

    private bool Prepare(TerrainSurfaceSampler sampler, ulong step, ulong poseStep, Vector3d center, double radius)
    {
        var start = new BodyFixedPose(poseStep, _bodyCenter, Quaternion.identity, default, default);
        var end = new BodyFixedPose(poseStep + 1, _bodyCenter, Quaternion.identity, default, default);
        return _tile.PrepareStep(sampler, _address, step, start, end, _origin, center, radius);
    }
}
