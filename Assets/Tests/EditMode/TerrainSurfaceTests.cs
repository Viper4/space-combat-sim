using System;
using System.Collections.Generic;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;
using Object = UnityEngine.Object;

public sealed class TerrainSurfaceTests
{
    private const ulong BodyId = 13;
    private const double RadiusMeters = 6_400_000;
    private ShapeSettings _settings;

    [SetUp]
    public void CreateSettings()
    {
        _settings = ScriptableObject.CreateInstance<ShapeSettings>();
        _settings.filterLayers = Array.Empty<ShapeSettings.FilterLayer>();
    }

    [TearDown]
    public void DestroySettings() => Object.DestroyImmediate(_settings);

    [Test]
    public void SamplersRetainTheirSeedAndLayerSettings()
    {
        // Arrange
        var noise = new FilterSettings.SimplexNoiseSettings
        {
            scale = Vector3.one,
            seed = new Vector3(21.3f, 8.1f, -3.2f)
        };
        var layer = new ShapeSettings.FilterLayer
        {
            filterSettings = new FilterSettings { simplexNoiseSettings = noise }
        };
        _settings.filterLayers = new[] { layer };
        var server = new TerrainSurfaceSampler(BodyId, 1, RadiusMeters, _settings);
        var observer = new TerrainSurfaceSampler(BodyId, 1, RadiusMeters, _settings);
        double expected = (double)new SimplexNoiseFilter(noise).Evaluate(Vector3.up) * RadiusMeters;

        // Act
        noise.seed = Vector3.zero;
        var reseeded = new TerrainSurfaceSampler(BodyId, 2, RadiusMeters, _settings);
        layer.enabled = false;
        noise.strength = 0;

        // Assert
        Assert.That(server.SampleElevationMeters(Vector3d.up), Is.EqualTo(expected));
        Assert.That(observer.SampleElevationMeters(Vector3d.up), Is.EqualTo(expected));
        Assert.That(reseeded.SampleElevationMeters(Vector3d.up), Is.Not.EqualTo(expected));
    }

    [Test]
    public void DisabledFirstLayerStillMasksLaterLayersAsInLegacyTerrain()
    {
        // Arrange
        var noise = new FilterSettings.SimplexNoiseSettings { scale = Vector3.one };
        _settings.filterLayers = new[]
        {
            new ShapeSettings.FilterLayer
            {
                enabled = false,
                filterSettings = new FilterSettings { simplexNoiseSettings = noise }
            },
            new ShapeSettings.FilterLayer
            {
                useFirstLayerAsMask = true,
                filterSettings = new FilterSettings { simplexNoiseSettings = noise }
            }
        };
        var sampler = new TerrainSurfaceSampler(BodyId, 1, RadiusMeters, _settings);
        double firstValue = new SimplexNoiseFilter(noise).Evaluate(Vector3.up);
        double expectedElevation = firstValue * firstValue * RadiusMeters;
        const double floatUnitRoundoff = 1.0 / (1 << 24);

        // Act
        double elevation = sampler.SampleElevationMeters(Vector3d.up);

        // Assert
        Assert.That(elevation, Is.EqualTo(expectedElevation).Within(expectedElevation * floatUnitRoundoff));
    }

    [Test]
    public void AltitudeAndNormalAreBodyFixed()
    {
        // Arrange
        var sampler = new TerrainSurfaceSampler(BodyId, 1, RadiusMeters, _settings);
        Vector3d radial = new Vector3d(2, 3, 7).normalized;

        // Act
        double altitude = sampler.SampleAltitudeMeters(radial * (RadiusMeters + 6));
        Vector3d normal = sampler.SampleNormal(radial);

        // Assert
        Assert.That(altitude, Is.EqualTo(6).Within(1e-8));
        Assert.That((normal - radial).magnitude, Is.LessThan(1e-9));
    }

    [Test]
    public void EllipsoidRoundTripReproducesTheLegacyScaledSurface()
    {
        // Arrange
        var noise = new FilterSettings.SimplexNoiseSettings
        {
            scale = Vector3.one,
            seed = new Vector3(21.3f, 8.1f, -3.2f)
        };
        _settings.filterLayers = new[]
        {
            new ShapeSettings.FilterLayer { filterSettings = new FilterSettings { simplexNoiseSettings = noise } }
        };
        var radii = new Vector3d(12, 20, 7);
        var sampler = new TerrainSurfaceSampler(BodyId, 1, radii, _settings);
        Vector3d localDirection = new Vector3d(2, 3, 7).normalized;
        Vector3d physicalDirection = Vector3d.Scale(localDirection, radii);
        var filter = new SimplexNoiseFilter(noise);
        Vector3d expected = physicalDirection * (1.0 + filter.Evaluate(localDirection.ToVector3()));

        // Act
        Vector3d sampledPosition = sampler.SamplePositionMeters(physicalDirection);

        // Assert
        Assert.That((sampledPosition - expected).magnitude, Is.LessThan(1e-10));
    }

    [Test]
    public void CubeFaceSeamsAndCornersHaveExactlyMatchingDirections()
    {
        // Arrange
        const int resolution = 17;
        var directions = new Dictionary<Vector3d, int>();

        // Act
        foreach (TerrainCubeFace face in Enum.GetValues(typeof(TerrainCubeFace)))
        {
            var tile = new TerrainTileAddress(BodyId, face, 0, 0, 0);
            for (int y = 0; y < resolution; y++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    if (x != 0 && x != resolution - 1 && y != 0 && y != resolution - 1)
                        continue;

                    Vector3d direction = tile.SampleDirection(resolution, x, y);
                    directions.TryGetValue(direction, out int count);
                    directions[direction] = count + 1;
                }
            }
        }

        // Assert
        Assert.That(directions.Values, Has.Exactly(8).EqualTo(3));
        Assert.That(directions.Values, Has.Exactly(12 * (resolution - 2)).EqualTo(2));
        Assert.That(directions.Count, Is.EqualTo(8 + (12 * (resolution - 2))));
    }

    [Test]
    public void AlignedSamplesMatchAcrossTileLevelsAndResolutions()
    {
        // Arrange
        var parent = new TerrainTileAddress(BodyId, TerrainCubeFace.Top, 2, 1, 1);
        var child = new TerrainTileAddress(BodyId, TerrainCubeFace.Top, 3, 2, 2);

        // Act
        Vector3d parentDirection = parent.SampleDirection(13, 2, 4);
        Vector3d childDirection = child.SampleDirection(7, 2, 4);

        // Assert
        Assert.That(childDirection, Is.EqualTo(parentDirection));
    }

    [Test]
    public void SharedProjectionPreservesLegacyMappingWithAnArbitraryRootGrid()
    {
        // Arrange
        Vector3[] upAxes = { Vector3.up, Vector3.down, Vector3.right, Vector3.left, Vector3.forward, Vector3.back };
        const int rootLod = 3;
        const int cells = 31;
        const int rootX = 2, rootY = 1, sampleX = 11, sampleY = 6;

        // Act / Assert
        for (int face = 0; face < upAxes.Length; face++)
        {
            Vector3 up = upAxes[face];
            Vector3 right = new Vector3(up.y, up.z, up.x);
            Vector3 forward = Vector3.Cross(up, right);
            float u = ((2f * (rootX + ((float)sampleX / cells))) / rootLod) - 1f;
            float v = ((2f * (rootY + ((float)sampleY / cells))) / rootLod) - 1f;
            Vector3 legacyDirection = (up + (u * right) + (v * forward)).normalized;
            Vector3 direction = TerrainTileAddress.GridDirection((TerrainCubeFace)face, rootLod,
                rootX, rootY, cells, sampleX, sampleY).ToVector3();
            Assert.That((direction - legacyDirection).magnitude, Is.LessThan(2e-7f));
        }
    }

    [Test]
    public void TileLocalFloatVerticesRetainSubcentimeterSpacing()
    {
        // Arrange
        const int level = TerrainTileAddress.MaxLevel;
        const int resolution = TerrainTileAddress.MaxResolution;
        int tileIndex = (1 << (level - 1)) + 1_000_000;
        var tile = new TerrainTileAddress(BodyId, TerrainCubeFace.Right, level, tileIndex, tileIndex);
        var sampler = new TerrainSurfaceSampler(BodyId, 1, RadiusMeters, _settings);
        Vector3d anchor = tile.SampleAnchorMeters(sampler);
        Vector3d a = sampler.SamplePositionMeters(tile.SampleDirection(resolution, 100, 100));
        Vector3d b = sampler.SamplePositionMeters(tile.SampleDirection(resolution, 101, 100));

        // Act
        Vector3 localA = tile.SampleLocalVertexMeters(sampler, anchor, resolution, 100, 100);
        Vector3 localB = tile.SampleLocalVertexMeters(sampler, anchor, resolution, 101, 100);

        // Assert
        double separation = (b - a).magnitude;
        Assert.That(separation, Is.InRange(0.001, 0.01));
        Assert.That((localB - localA).magnitude, Is.EqualTo(separation).Within(1e-8));
        Assert.That((b.ToVector3() - a.ToVector3()).magnitude, Is.EqualTo(0f));
    }

    [Test]
    public void QueryMeasuresRadialInterpolationErrorAtATriangleCentroid()
    {
        // Arrange
        var sampler = new TerrainSurfaceSampler(BodyId, 1, 100, _settings);
        var tile = new TerrainTileAddress(BodyId, TerrainCubeFace.Top, 0, 0, 0);
        Vector3d a = sampler.SamplePositionMeters(tile.SampleDirection(2, 0, 0));
        Vector3d b = sampler.SamplePositionMeters(tile.SampleDirection(2, 1, 1));
        Vector3d c = sampler.SamplePositionMeters(tile.SampleDirection(2, 0, 1));
        Vector3d centroid = (a + b + c) / 3;

        // Act
        double error = -sampler.SampleAltitudeMeters(centroid);

        // Assert
        Assert.That(error, Is.EqualTo(100 - centroid.magnitude).Within(1e-10));
        Assert.That(error, Is.GreaterThan(0));
    }

    [TestCase(1)]
    [TestCase(257)]
    public void SampleRejectsInvalidResolution(int resolution)
    {
        // Act / Assert
        var tile = new TerrainTileAddress(BodyId, TerrainCubeFace.Top, 0, 0, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => tile.SampleDirection(resolution, 0, 0));
    }

    [Test]
    public void AddressRejectsTileOutsideItsFace()
    {
        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainTileAddress(BodyId, TerrainCubeFace.Top, 2, 4, 1));
    }

    [Test]
    public void SampleRejectsInvalidGridIndex()
    {
        // Act / Assert
        var tile = new TerrainTileAddress(BodyId, TerrainCubeFace.Top, 0, 0, 0);
        Assert.Throws<ArgumentOutOfRangeException>(() => tile.SampleDirection(2, 2, 0));
    }

    [TestCase(0)]
    [TestCase(-1)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void SamplerRejectsInvalidRadius(double radius)
    {
        // Act / Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => new TerrainSurfaceSampler(BodyId, 1, radius, _settings));
    }

    [TestCase(0)]
    [TestCase(double.NaN)]
    [TestCase(double.PositiveInfinity)]
    public void SamplerRejectsInvalidDirection(double y)
    {
        // Act / Assert
        var sampler = new TerrainSurfaceSampler(BodyId, 1, RadiusMeters, _settings);
        Assert.Throws<ArgumentOutOfRangeException>(() => sampler.SampleElevationMeters(new Vector3d(0, y, 0)));
    }
}
