using System.Linq;
using FishNet.Managing;
using FishNet.Object;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class AssetWiringTests
{
    private const string _startScenePath = "Assets/Scenes/StartScene.unity";
    private const string _mainScenePath = "Assets/Scenes/MainScene.unity";
    private const string _gunshipPrefabPath = "Assets/Runtime/Ships/Gunship.prefab";
    private const string _bulletPrefabPath = "Assets/Runtime/Projectiles/Bullets/5.56 Bullet.prefab";
    private const string _torpedoPrefabPath = "Assets/Runtime/Projectiles/Torpedoes/Torpedo.prefab";
    private const string _atmospherePrefabPath = "Assets/CelestialBodies/Prefabs/Atmosphere.prefab";
    private Scene _previewScene;

    [TearDown]
    public void ClosePreviewScene()
    {
        if (_previewScene.IsValid())
            _ = EditorSceneManager.ClosePreviewScene(_previewScene);
        _previewScene = default;
    }

    [Test]
    public void FirstEnabledBuildSceneIsStartScene()
    {
        // Act
        string firstScene = EditorBuildSettings.scenes.FirstOrDefault(scene => scene.enabled)?.path;

        // Assert
        Assert.That(firstScene, Is.EqualTo(_startScenePath));
    }

    [Test]
    public void MainSceneIsEnabledInBuild()
    {
        // Act
        bool enabled = EditorBuildSettings.scenes.Any(scene => scene.enabled && scene.path == _mainScenePath);

        // Assert
        Assert.That(enabled, Is.True);
    }

    [TestCase(_startScenePath, typeof(LobbyUI))]
    [TestCase(_startScenePath, typeof(GameManager))]
    [TestCase(_startScenePath, typeof(ScaledSpacePhysics))]
    [TestCase(_startScenePath, typeof(ScaledSpaceVisuals))]
    [TestCase(_startScenePath, typeof(NetworkManager))]
    [TestCase(_startScenePath, typeof(SceneLoader))]
    [TestCase(_startScenePath, typeof(LobbyManager))]
    [TestCase(_mainScenePath, typeof(CelestialBody))]
    public void SceneContainsRequiredComponent(string path, System.Type componentType)
    {
        // Arrange
        OpenPreviewScene(path);

        // Act
        Component component = _previewScene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren(componentType, true))
            .FirstOrDefault();

        // Assert
        Assert.That(component, Is.Not.Null);
    }

    [TestCase(_gunshipPrefabPath, typeof(Rigidbody))]
    [TestCase(_gunshipPrefabPath, typeof(ScaledRigidbody))]
    [TestCase(_gunshipPrefabPath, typeof(ScaledTransform))]
    [TestCase(_gunshipPrefabPath, typeof(Ship))]
    [TestCase(_gunshipPrefabPath, typeof(NetworkObject))]
    [TestCase(_gunshipPrefabPath, typeof(NetworkScaledObject))]
    [TestCase(_gunshipPrefabPath, typeof(FloatingWorldOrigin))]
    [TestCase(_bulletPrefabPath, typeof(Rigidbody))]
    [TestCase(_bulletPrefabPath, typeof(ScaledRigidbody))]
    [TestCase(_bulletPrefabPath, typeof(ScaledTransform))]
    [TestCase(_bulletPrefabPath, typeof(Bullet))]
    [TestCase(_torpedoPrefabPath, typeof(Rigidbody))]
    [TestCase(_torpedoPrefabPath, typeof(ScaledRigidbody))]
    [TestCase(_torpedoPrefabPath, typeof(ScaledTransform))]
    [TestCase(_torpedoPrefabPath, typeof(Torpedo))]
    [TestCase(_torpedoPrefabPath, typeof(NetworkObject))]
    [TestCase(_torpedoPrefabPath, typeof(NetworkScaledObject))]
    public void PrefabRootContainsRequiredComponent(string path, System.Type componentType)
    {
        // Arrange
        GameObject prefab = LoadPrefab(path);

        // Act
        Component component = prefab.GetComponent(componentType);

        // Assert
        Assert.That(component, Is.Not.Null);
    }

    [TestCase(typeof(Collider))]
    [TestCase(typeof(ScaledCollider))]
    public void BulletContainsRequiredCollider(System.Type componentType)
    {
        // Arrange
        GameObject prefab = LoadPrefab(_bulletPrefabPath);

        // Act
        Component collider = prefab.GetComponentInChildren(componentType, true);

        // Assert
        Assert.That(collider, Is.Not.Null);
    }

    [Test]
    public void StartSceneLobbyReferencesRosterRelay()
    {
        // Arrange
        OpenPreviewScene(_startScenePath);
        var lobby = FindInScene<LobbyManager>();

        // Act
        var relay = ReadReference<NetworkObject>(lobby, "_playerInfoRelayPrefab");

        // Assert
        Assert.That(relay.GetComponent<PlayerInfoRelay>(), Is.Not.Null);
    }

    [TestCase("_start")]
    [TestCase("_end")]
    public void StartScenePreviewReferencesItsPathEndpoint(string fieldName)
    {
        // Arrange
        OpenPreviewScene(_startScenePath);
        var preview = FindInScene<PreviewRendering>();

        // Act
        var endpoint = ReadReference<Transform>(preview, fieldName);

        // Assert
        Assert.That(endpoint.gameObject.scene, Is.EqualTo(_previewScene));
    }

    [Test]
    public void AtmospherePrefabReferencesAuthoredMaterial()
    {
        // Arrange
        GameObject prefab = LoadPrefab(_atmospherePrefabPath);
        var atmosphere = prefab.GetComponent<Atmosphere>();

        // Act
        var material = ReadReference<Material>(atmosphere, "_sourceMaterial");

        // Assert
        Assert.That(AssetDatabase.GetAssetPath(material), Is.EqualTo("Assets/Runtime/Shared/Materials/Atmosphere.mat"));
    }

    [TestCase("Point Radar Icon")]
    [TestCase("Real Scale Radar Icon")]
    [TestCase("Ship Radar Icon")]
    public void RadarIconPrefabReferencesItsLineRenderer(string prefabName)
    {
        // Arrange
        GameObject prefab = LoadPrefab($"Assets/Runtime/Ships/Hud/{prefabName}.prefab");
        var radarIcon = prefab.GetComponent<RadarIcon>();

        // Act
        var renderer = ReadReference<LineRenderer>(radarIcon, "_lineRenderer");

        // Assert
        Assert.That(renderer, Is.SameAs(prefab.GetComponentInChildren<LineRenderer>(true)));
    }

    [TestCase("_planet", typeof(ScaledTransform))]
    [TestCase("_lightSource", typeof(SpaceLight))]
    public void MainSceneAtmosphereResolvesNestedPrefabOverride(string fieldName, System.Type componentType)
    {
        // Arrange
        OpenPreviewScene(_mainScenePath);
        var atmosphere = FindInScene<Atmosphere>();

        // Act
        var reference = ReadReference<Component>(atmosphere, fieldName);

        // Assert
        Assert.That(reference, Is.InstanceOf(componentType));
        Assert.That(reference.gameObject.scene, Is.EqualTo(_previewScene));
    }

    [Test]
    public void MainSceneSpawnerReferencesGunshipPrefab()
    {
        // Arrange
        OpenPreviewScene(_mainScenePath);
        var spawner = FindInScene<ShipSpawner>();

        // Act
        var prefab = ReadReference<NetworkObject>(spawner, "_shipPrefab");

        // Assert
        Assert.That(AssetDatabase.GetAssetPath(prefab), Is.EqualTo(_gunshipPrefabPath));
    }

    [Test]
    public void GunshipReferencesItsOwnSnapshotComponent()
    {
        // Arrange
        GameObject prefab = LoadPrefab(_gunshipPrefabPath);
        var ship = prefab.GetComponent<Ship>();

        // Act
        var snapshot = ReadReference<NetworkScaledObject>(ship, "_networkScaledObject");

        // Assert
        Assert.That(snapshot, Is.SameAs(prefab.GetComponent<NetworkScaledObject>()));
    }

    [Test]
    public void GunshipReferencesAlertSystemInItsHierarchy()
    {
        // Arrange
        GameObject prefab = LoadPrefab(_gunshipPrefabPath);
        var ship = prefab.GetComponent<Ship>();

        // Act
        var alerts = ReadReference<AlertSystem>(ship, "_alertSystem");

        // Assert
        Assert.That(alerts.transform.IsChildOf(prefab.transform), Is.True);
    }

    [Test]
    public void TorpedoReferencesItsRootImpactCollider()
    {
        // Arrange
        GameObject prefab = LoadPrefab(_torpedoPrefabPath);
        var torpedo = prefab.GetComponent<Torpedo>();

        // Act
        var collider = ReadReference<CapsuleCollider>(torpedo, "_collider");

        // Assert
        Assert.That(collider.gameObject, Is.SameAs(prefab));
    }

    [Test]
    public void TorpedoDetonationColliderUsesTriggersInBothPhysicsFrames()
    {
        // Arrange
        GameObject prefab = LoadPrefab(_torpedoPrefabPath);
        var torpedo = prefab.GetComponent<Torpedo>();

        // Act
        var trigger = ReadReference<ScaledCollider>(torpedo, "_detonateTrigger");

        // Assert
        Assert.That(trigger.isTrigger, Is.True);
        Assert.That(trigger.GetComponent<Collider>()?.isTrigger, Is.True);
    }

    [Test]
    public void TorpedoReferencesExplosionAsset()
    {
        // Arrange
        GameObject prefab = LoadPrefab(_torpedoPrefabPath);
        var torpedo = prefab.GetComponent<Torpedo>();

        // Act
        var explosion = ReadReference<GameObject>(torpedo, "_explosionPrefab");

        // Assert
        Assert.That(AssetDatabase.Contains(explosion), Is.True);
    }

    [Test]
    public void MainSceneSpawnerHasOneRadiusPerSpawnCenter()
    {
        // Arrange
        OpenPreviewScene(_mainScenePath);
        using var spawner = new SerializedObject(FindInScene<ShipSpawner>());

        // Act
        var centers = spawner.FindProperty("_spawnCenters");
        var radii = spawner.FindProperty("_spawnRadii");

        // Assert
        Assert.That(centers, Is.Not.Null);
        Assert.That(radii, Is.Not.Null);
        Assert.That(centers.arraySize, Is.Positive);
        Assert.That(radii.arraySize, Is.EqualTo(centers.arraySize));
    }

    [Test]
    public void MainSceneSpawnRadiiAreFiniteAndNonNegative()
    {
        // Arrange
        OpenPreviewScene(_mainScenePath);
        using var spawner = new SerializedObject(FindInScene<ShipSpawner>());

        // Act
        var radii = spawner.FindProperty("_spawnRadii");

        // Assert
        Assert.That(radii, Is.Not.Null);
        for (int i = 0; i < radii.arraySize; i++)
        {
            double radius = radii.GetArrayElementAtIndex(i).doubleValue;
            Assert.That(double.IsFinite(radius) && radius >= 0.0, Is.True, $"Spawn region {i} has an invalid radius.");
        }
    }

    private void OpenPreviewScene(string path)
    {
        _previewScene = EditorSceneManager.OpenPreviewScene(path);
        Assert.That(_previewScene.isLoaded, Is.True, path);
    }

    private static GameObject LoadPrefab(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Assert.That(prefab, Is.Not.Null, path);
        return prefab;
    }

    private T FindInScene<T>() where T : Component
    {
        T component = _previewScene.GetRootGameObjects()
            .SelectMany(root => root.GetComponentsInChildren<T>(true))
            .FirstOrDefault();
        Assert.That(component, Is.Not.Null, typeof(T).Name);
        return component;
    }

    private static T ReadReference<T>(Component component, string fieldName) where T : Object
    {
        Assert.That(component, Is.Not.Null);
        using var serializedComponent = new SerializedObject(component);
        SerializedProperty property = serializedComponent.FindProperty(fieldName);
        Assert.That(property, Is.Not.Null, $"{component.GetType().Name}.{fieldName}");
        Assert.That(property.objectReferenceValue, Is.InstanceOf<T>(), $"{component.GetType().Name}.{fieldName}");
        return (T)property.objectReferenceValue;
    }
}
