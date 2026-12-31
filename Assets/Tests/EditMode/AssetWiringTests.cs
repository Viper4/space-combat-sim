using System.Linq;
using FishNet.Managing;
using FishNet.Object;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Redshift.Tests.EditMode
{
    public sealed class AssetWiringTests
    {
        private const string _startScenePath = "Assets/Scenes/StartScene.unity";
        private const string _mainScenePath = "Assets/Scenes/MainScene.unity";
        private const string _gunshipPrefabPath = "Assets/Runtime/Ships/Prefabs/Gunship.prefab";
        private const string _bulletPrefabPath = "Assets/Runtime/Projectiles/Prefabs/5.56 Bullet.prefab";
        private const string _torpedoPrefabPath = "Assets/Runtime/Projectiles/Prefabs/Torpedo.prefab";

        [Test]
        public void BuildOpensStartSceneAndIncludesMainScene()
        {
            string[] enabledScenes = EditorBuildSettings.scenes
                .Where(scene => scene.enabled)
                .Select(scene => scene.path)
                .ToArray();

            Assert.That(enabledScenes, Is.Not.Empty);
            Assert.That(enabledScenes[0], Is.EqualTo(_startScenePath));
            Assert.That(enabledScenes, Does.Contain(_mainScenePath));
        }

        [Test]
        public void StartSceneHasLobbyNetworkAndScaledSpaceServices()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene(_startScenePath);
            try
            {
                Assert.That(scene.isLoaded, Is.True);
                Assert.That(FindInScene<LobbyUI>(scene), Is.Not.Null);
                Assert.That(FindInScene<GameManager>(scene), Is.Not.Null);
                Assert.That(FindInScene<ScaledSpacePhysics>(scene), Is.Not.Null);
                Assert.That(FindInScene<ScaledSpaceVisuals>(scene), Is.Not.Null);
                Assert.That(FindInScene<NetworkManager>(scene), Is.Not.Null);
                Assert.That(FindInScene<SceneLoader>(scene), Is.Not.Null);

                LobbyManager lobby = FindInScene<LobbyManager>(scene);
                Assert.That(lobby, Is.Not.Null);
                var relay = ReadReference<NetworkObject>(lobby, "_playerInfoRelayPrefab");
                Assert.That(relay.GetComponent<PlayerInfoRelay>(), Is.Not.Null);
            }
            finally
            {
                _ = EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void MainSceneHasCelestialBodiesAndConfiguredGunshipSpawnRegions()
        {
            Scene scene = EditorSceneManager.OpenPreviewScene(_mainScenePath);
            try
            {
                Assert.That(scene.isLoaded, Is.True);
                Assert.That(FindInScene<CelestialBody>(scene), Is.Not.Null);

                ShipSpawner spawner = FindInScene<ShipSpawner>(scene);
                Assert.That(spawner, Is.Not.Null);
                var prefab = ReadReference<NetworkObject>(spawner, "_shipPrefab");
                Assert.That(AssetDatabase.GetAssetPath(prefab), Is.EqualTo(_gunshipPrefabPath));

                using var serializedSpawner = new SerializedObject(spawner);
                SerializedProperty centers = serializedSpawner.FindProperty("_spawnCenters");
                SerializedProperty radii = serializedSpawner.FindProperty("_spawnRadii");
                Assert.That(centers, Is.Not.Null);
                Assert.That(radii, Is.Not.Null);
                Assert.That(centers.arraySize, Is.Positive);
                Assert.That(radii.arraySize, Is.EqualTo(centers.arraySize));
                for (int i = 0; i < radii.arraySize; i++)
                {
                    double radius = radii.GetArrayElementAtIndex(i).doubleValue;
                    Assert.That(double.IsFinite(radius) && radius >= 0.0, Is.True, $"Spawn region {i} has an invalid radius.");
                }
            }
            finally
            {
                _ = EditorSceneManager.ClosePreviewScene(scene);
            }
        }

        [Test]
        public void GunshipHasNetworkAndPhysicsComponentsAndWiredShipReferences()
        {
            GameObject prefab = LoadPrefab(_gunshipPrefabPath);
            var ship = prefab.GetComponent<Ship>();
            var networkScaledObject = prefab.GetComponent<NetworkScaledObject>();

            Assert.That(ship, Is.Not.Null);
            Assert.That(prefab.GetComponent<NetworkObject>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<FloatingWorldOrigin>(), Is.Not.Null);
            Assert.That(networkScaledObject, Is.Not.Null);
            Assert.That(ReadReference<NetworkScaledObject>(ship, "_networkScaledObject"), Is.SameAs(networkScaledObject));
            Assert.That(ReadReference<AlertSystem>(ship, "_alertSystem").transform.IsChildOf(prefab.transform), Is.True);
        }

        [Test]
        public void BulletHasDamageScriptAndBothCollisionRepresentations()
        {
            GameObject prefab = LoadPrefab(_bulletPrefabPath);

            Assert.That(prefab.GetComponent<Bullet>(), Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren<Collider>(true), Is.Not.Null);
            Assert.That(prefab.GetComponentInChildren<ScaledCollider>(true), Is.Not.Null);
        }

        [Test]
        public void TorpedoHasNetworkComponentsAndWiredImpactAndDetonationReferences()
        {
            GameObject prefab = LoadPrefab(_torpedoPrefabPath);
            var torpedo = prefab.GetComponent<Torpedo>();

            Assert.That(torpedo, Is.Not.Null);
            Assert.That(prefab.GetComponent<NetworkObject>(), Is.Not.Null);
            Assert.That(prefab.GetComponent<NetworkScaledObject>(), Is.Not.Null);
            Assert.That(ReadReference<CapsuleCollider>(torpedo, "_collider").gameObject, Is.SameAs(prefab));
            var detonationTrigger = ReadReference<ScaledCollider>(torpedo, "_detonateTrigger");
            Assert.That(detonationTrigger.isTrigger, Is.True);
            Assert.That(detonationTrigger.GetComponent<Collider>()?.isTrigger, Is.True);
            Assert.That(AssetDatabase.Contains(ReadReference<GameObject>(torpedo, "_explosionPrefab")), Is.True);
        }

        private static GameObject LoadPrefab(string path)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            Assert.That(prefab, Is.Not.Null, path);
            Assert.That(prefab.GetComponent<Rigidbody>(), Is.Not.Null, path);
            Assert.That(prefab.GetComponent<ScaledRigidbody>(), Is.Not.Null, path);
            Assert.That(prefab.GetComponent<ScaledTransform>(), Is.Not.Null, path);
            return prefab;
        }

        private static T FindInScene<T>(Scene scene) where T : Component =>
            scene.GetRootGameObjects()
                .SelectMany(root => root.GetComponentsInChildren<T>(true))
                .FirstOrDefault();

        private static T ReadReference<T>(Component component, string fieldName) where T : Object
        {
            using var serializedComponent = new SerializedObject(component);
            SerializedProperty property = serializedComponent.FindProperty(fieldName);
            Assert.That(property, Is.Not.Null, $"{component.GetType().Name}.{fieldName}");
            Assert.That(property.objectReferenceValue, Is.InstanceOf<T>(), $"{component.GetType().Name}.{fieldName}");
            return (T)property.objectReferenceValue;
        }
    }
}
