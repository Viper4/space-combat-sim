using System;
using SpaceStuff;
using UnityEngine;

public enum TerrainCubeFace
{
    Top,
    Bottom,
    Right,
    Left,
    Front,
    Back
}

public readonly struct TerrainTileAddress : IEquatable<TerrainTileAddress>
{
    public const int MaxLevel = ShapeSettings.numSupportedLODS;
    public const int MinResolution = 2;
    public const int MaxResolution = 256;

    public ulong BodyId { get; }
    public TerrainCubeFace Face { get; }
    public int Level { get; }
    public int X { get; }
    public int Y { get; }

    public TerrainTileAddress(ulong bodyId, TerrainCubeFace face, int level, int x, int y)
    {
        if (bodyId == 0)
            throw new ArgumentOutOfRangeException(nameof(bodyId));
        if ((uint)face > (uint)TerrainCubeFace.Back)
            throw new ArgumentOutOfRangeException(nameof(face));
        if ((uint)level > MaxLevel)
            throw new ArgumentOutOfRangeException(nameof(level));
        int tilesPerAxis = 1 << level;
        if ((uint)x >= tilesPerAxis)
            throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= tilesPerAxis)
            throw new ArgumentOutOfRangeException(nameof(y));

        BodyId = bodyId;
        Face = face;
        Level = level;
        X = x;
        Y = y;
    }

    public Vector3d SampleDirection(int resolution, int sampleX, int sampleY)
    {
        ValidateAddress();
        ValidateResolution(resolution);
        if ((uint)sampleX >= resolution)
            throw new ArgumentOutOfRangeException(nameof(sampleX));
        if ((uint)sampleY >= resolution)
            throw new ArgumentOutOfRangeException(nameof(sampleY));
        return GridDirection(Face, 1 << Level, X, Y, resolution - 1, sampleX, sampleY);
    }

    public Vector3d SampleAnchorMeters(TerrainSurfaceSampler sampler)
    {
        ValidateSampler(sampler);
        return sampler.SamplePositionMeters(GridDirection(Face, 1 << Level, X, Y, 2, 1, 1));
    }

    public Vector3 SampleLocalVertexMeters(TerrainSurfaceSampler sampler, Vector3d bodyFixedAnchorMeters,
        int resolution, int sampleX, int sampleY)
    {
        ValidateSampler(sampler);
        Vector3 localVertex = (sampler.SamplePositionMeters(SampleDirection(resolution, sampleX, sampleY))
            - bodyFixedAnchorMeters).ToVector3();
        if (!float.IsFinite(localVertex.x) || !float.IsFinite(localVertex.y) || !float.IsFinite(localVertex.z))
            throw new ArgumentOutOfRangeException(nameof(bodyFixedAnchorMeters));
        return localVertex;
    }

    private void ValidateAddress()
    {
        if (BodyId == 0)
            throw new InvalidOperationException("The tile address has no body ID.");
    }

    private void ValidateSampler(TerrainSurfaceSampler sampler)
    {
        ValidateAddress();
        if (sampler == null)
            throw new ArgumentNullException(nameof(sampler));
        if (sampler.BodyId != BodyId)
            throw new ArgumentException("The sampler is for a different terrain body.", nameof(sampler));
    }

    internal static void ValidateResolution(int resolution)
    {
        if (resolution < MinResolution || resolution > MaxResolution)
            throw new ArgumentOutOfRangeException(nameof(resolution));
    }

    internal static Vector3d GridDirection(TerrainCubeFace face, int tilesPerAxis, int tileX, int tileY,
        int cellsPerTile, int sampleX, int sampleY) =>
        TerrainSurfaceSampler.Normalize(GridCubePoint(face, tilesPerAxis, tileX, tileY, cellsPerTile, sampleX, sampleY));

    internal static Vector3d GridCubePoint(TerrainCubeFace face, int tilesPerAxis, int tileX, int tileY,
        int cellsPerTile, int sampleX, int sampleY)
    {
        // Construct signed Cartesian numerators before division so adjacent faces evaluate a shared edge identically.
        long denominator = (long)tilesPerAxis * cellsPerTile;
        long u = (2L * (((long)tileX * cellsPerTile) + sampleX)) - denominator;
        long v = (2L * (((long)tileY * cellsPerTile) + sampleY)) - denominator;
        Vector3d numerator = face switch
        {
            TerrainCubeFace.Top => new Vector3d(u, denominator, -v),
            TerrainCubeFace.Bottom => new Vector3d(-u, -denominator, -v),
            TerrainCubeFace.Right => new Vector3d(denominator, -v, u),
            TerrainCubeFace.Left => new Vector3d(-denominator, -v, -u),
            TerrainCubeFace.Front => new Vector3d(-v, u, denominator),
            TerrainCubeFace.Back => new Vector3d(-v, -u, -denominator),
            _ => throw new ArgumentOutOfRangeException(nameof(face))
        };
        return numerator / denominator;
    }

    public bool Equals(TerrainTileAddress other) =>
        BodyId == other.BodyId && Face == other.Face && Level == other.Level && X == other.X && Y == other.Y;

    public override bool Equals(object obj) => obj is TerrainTileAddress other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(BodyId, Face, Level, X, Y);
}
