using NUnit.Framework;
using SpaceStuff;
using UnityEngine;

public sealed class TerrainGenerationTests
{
    [Test]
    public void ReceivedSeedDrivesGeneratedMesh()
    {
        // Arrange
        var body = new GameObject("Terrain seed fixture");
        var shape = ScriptableObject.CreateInstance<ShapeSettings>();
        var colors = ScriptableObject.CreateInstance<ColorSettings>();
        var generator = body.AddComponent<CelestialBodyGenerator>();
        var receivedSeed = new Vector3(21.3f, 8.1f, -3.2f);
        var authoredFilter = new FilterSettings.SimplexNoiseSettings { scale = Vector3.one };
        var expectedFilter = new SimplexNoiseFilter(new FilterSettings.SimplexNoiseSettings
        {
            scale = authoredFilter.scale,
            seed = receivedSeed
        });
        shape.meshFilterResolution = 3;
        shape.filterLayers = new[]
        {
            new ShapeSettings.FilterLayer { filterSettings = new FilterSettings { simplexNoiseSettings = authoredFilter } }
        };
        colors.biomeColorSettings = new ColorSettings.BiomeColorSettings
        {
            biomes = new[] { new ColorSettings.BiomeColorSettings.Biome() },
            filter = new FilterSettings { simplexNoiseSettings = new FilterSettings.SimplexNoiseSettings() }
        };
        generator.originalShapeSettings = shape;
        generator.originalColorSettings = colors;
        generator.renderMask = CelestialBodyGenerator.FaceRenderMask.Top;

        try
        {
            // Act
            generator.Init(new[] { receivedSeed, Vector3.zero });
            generator.GenerateCelestialBody();

            // Assert
            Vector3[] vertices = body.GetComponentInChildren<MeshFilter>().sharedMesh.vertices;
            Assert.That(vertices[4].magnitude, Is.EqualTo(1f + expectedFilter.Evaluate(Vector3.up)).Within(0.00001f));
            Assert.That(generator.SurfaceSampler.SamplePositionMeters(Vector3d.up).y,
                Is.EqualTo(vertices[4].y).Within(0.00001));
            Assert.That(authoredFilter.seed, Is.EqualTo(Vector3.zero));
        }
        finally
        {
            foreach (MeshFilter mesh in body.GetComponentsInChildren<MeshFilter>())
                Object.DestroyImmediate(mesh.sharedMesh);

            Object.DestroyImmediate(body);
            Object.DestroyImmediate(colors);
            Object.DestroyImmediate(shape);
        }
    }

    [Test]
    public void CraterSamplesAreIndependentOfConstructionOrder()
    {
        // Arrange
        var settings = new FilterSettings.CraterSettings
        {
            seed = new Vector3(21f, 8f, -3f),
            scale = Vector3.one,
            craters = 32,
            minCraterRadius = 0.4f,
            maxCraterRadius = 0.7f,
            craterFloor = 0.6f
        };
        var server = new CraterFilter(settings);
        var observer = new CraterFilter(settings);
        Vector3[] directions = { Vector3.up, Vector3.right, Vector3.forward, Vector3.down };
        var expected = System.Array.ConvertAll(directions, server.Evaluate);

        // Act
        var actual = System.Array.ConvertAll(directions, observer.Evaluate);

        // Assert
        Assert.That(actual, Is.EqualTo(expected));
        Assert.That(actual, Has.Some.Not.EqualTo(0f));
    }

    [Test]
    public void ChangingSeedChangesCraterLayout()
    {
        // Arrange
        var settings = new FilterSettings.CraterSettings
        {
            scale = Vector3.one,
            craters = 32,
            minCraterRadius = 0.4f,
            maxCraterRadius = 0.7f,
            craterFloor = 0.6f
        };
        Vector3[] directions = { Vector3.up, Vector3.right, Vector3.forward, Vector3.down };
        var baseline = new CraterFilter(settings);
        var expected = System.Array.ConvertAll(directions, baseline.Evaluate);
        settings.seed = new Vector3(21f, 8f, -3f);

        // Act
        var reseeded = new CraterFilter(settings);

        // Assert
        Assert.That(System.Array.ConvertAll(directions, reseeded.Evaluate), Is.Not.EqualTo(expected));
    }
}
