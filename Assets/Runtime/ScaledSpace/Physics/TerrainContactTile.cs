using System;
using SpaceStuff;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class TerrainContactTile : IDisposable
{
    private const int MaxCollisionResolution = 33;
    private readonly GameObject _root;
    private readonly Rigidbody _rigidbody;
    private readonly MeshCollider _collider;
    private readonly Mesh _mesh;
    private readonly Vector3d[] _inwardPlanes = new Vector3d[4];
    private Vector3d _anchor;
    private double _seamMarginMeters;
    private TerrainSurfaceSampler _sampler;
    private TerrainTileAddress _address;

    internal TerrainContactTile(Scene scene, int layer)
    {
        _root = new GameObject("Terrain contact tile") { layer = layer };
        SceneManager.MoveGameObjectToScene(_root, scene);
        _rigidbody = _root.AddComponent<Rigidbody>();
        _rigidbody.isKinematic = true;
        _rigidbody.useGravity = false;
        _collider = _root.AddComponent<MeshCollider>();
        _collider.enabled = false;
        _mesh = new Mesh { name = "Terrain contact tile" };
    }

    internal void Cook(TerrainSurfaceSampler sampler, TerrainTileAddress address, int resolution)
    {
        _collider.enabled = false;
        if (sampler == null)
            throw new ArgumentNullException(nameof(sampler));
        if (resolution < TerrainTileAddress.MinResolution || resolution > MaxCollisionResolution)
            throw new ArgumentOutOfRangeException(nameof(resolution));

        _sampler = null;
        _anchor = address.SampleAnchorMeters(sampler);
        var vertices = new Vector3[resolution * resolution];
        for (int y = 0; y < resolution; y++)
        {
            for (int x = 0; x < resolution; x++)
                vertices[(y * resolution) + x] = address.SampleLocalVertexMeters(sampler, _anchor, resolution, x, y);
        }

        int edge = resolution - 1;
        var triangles = new int[6 * edge * edge];
        int index = 0;
        for (int y = 0; y < edge; y++)
        {
            for (int x = 0; x < edge; x++)
            {
                int lowerLeft = (y * resolution) + x;
                int upperLeft = lowerLeft + resolution;
                triangles[index++] = lowerLeft;
                triangles[index++] = upperLeft + 1;
                triangles[index++] = upperLeft;
                triangles[index++] = lowerLeft;
                triangles[index++] = lowerLeft + 1;
                triangles[index++] = upperLeft + 1;
            }
        }

        Vector3d bottomLeft = address.SampleDirection(2, 0, 0);
        Vector3d bottomRight = address.SampleDirection(2, 1, 0);
        Vector3d topRight = address.SampleDirection(2, 1, 1);
        Vector3d topLeft = address.SampleDirection(2, 0, 1);
        _inwardPlanes[0] = InwardNormal(bottomLeft, bottomRight);
        _inwardPlanes[1] = InwardNormal(bottomRight, topRight);
        _inwardPlanes[2] = InwardNormal(topRight, topLeft);
        _inwardPlanes[3] = InwardNormal(topLeft, bottomLeft);
        _collider.sharedMesh = null;
        _mesh.Clear();
        _mesh.vertices = vertices;
        _mesh.triangles = triangles;
        _seamMarginMeters = Math.Max(0.001, _mesh.bounds.extents.magnitude * 0.00001);
        _collider.sharedMesh = _mesh;
        _address = address;
        _sampler = sampler;
    }

    // The caller owns eligibility, CCD, and contact routing. The sphere encloses the
    // whole moving hull for the step in the body's rotating frame.
    internal bool PrepareStep(TerrainSurfaceSampler sampler, TerrainTileAddress address, ulong fixedStep,
        in BodyFixedPose start, in BodyFixedPose end, Vector3d simulationOriginMeters,
        Vector3d sweptCenterBodyFixedMeters, double sweptRadiusMeters)
    {
        if (_sampler == null || !ReferenceEquals(_sampler, sampler) || !_address.Equals(address)
            || start.FixedStep != fixedStep || fixedStep == ulong.MaxValue || end.FixedStep != fixedStep + 1
            || !ContainsSweptSphere(sweptCenterBodyFixedMeters, sweptRadiusMeters))
        {
            _collider.enabled = false;
            return false;
        }

        Vector3d startCenter = start.RealCenterMeters - simulationOriginMeters;
        Vector3d endCenter = end.RealCenterMeters - simulationOriginMeters;
        if (!IsFinite(startCenter) || !IsFinite(endCenter))
        {
            _collider.enabled = false;
            return false;
        }

        Vector3 startPosition = GetLocalAnchor(start, startCenter);
        Vector3 endPosition = GetLocalAnchor(end, endCenter);
        if (!IsFinite(startPosition.ToVector3d()) || !IsFinite(endPosition.ToVector3d()))
        {
            _collider.enabled = false;
            return false;
        }

        if (_rigidbody.position != startPosition)
            _rigidbody.position = startPosition;
        if (_rigidbody.rotation != start.BodyToRealRotation)
            _rigidbody.rotation = start.BodyToRealRotation;
        _rigidbody.MovePosition(endPosition);
        _rigidbody.MoveRotation(end.BodyToRealRotation);
        _collider.enabled = true;
        return true;
    }

    private bool ContainsSweptSphere(Vector3d center, double radius)
    {
        if (!double.IsFinite(radius) || radius < 0.0 || !IsFinite(center))
            return false;

        // Do not assign contact exactly on a seam. This margin also absorbs float
        // rounding of the local mesh vertices at a tile edge.
        foreach (Vector3d normal in _inwardPlanes)
        {
            if (Vector3d.Dot(normal, center) <= radius + _seamMarginMeters)
                return false;
        }

        return true;
    }

    private Vector3d InwardNormal(Vector3d a, Vector3d b)
    {
        Vector3d normal = TerrainSurfaceSampler.Normalize(Vector3d.Cross(a, b));
        return Vector3d.Dot(normal, _anchor) > 0.0 ? normal : -normal;
    }

    private Vector3 GetLocalAnchor(in BodyFixedPose pose, Vector3d centerRelativeToOrigin)
    {
        var rebased = new BodyFixedPose(pose.FixedStep, centerRelativeToOrigin, pose.BodyToRealRotation,
            default, default);
        return rebased.BodyToRealPointMeters(_anchor).ToVector3();
    }

    private static bool IsFinite(Vector3d value) =>
        double.IsFinite(value.x) && double.IsFinite(value.y) && double.IsFinite(value.z);

    public void Dispose()
    {
        if (_root == null)
            return;

        _collider.enabled = false;
        _collider.sharedMesh = null;
        UnityEngine.Object.Destroy(_root);
        UnityEngine.Object.Destroy(_mesh);
    }
}
