using System.Collections.Generic;
using SpaceStuff;
using UnityEngine;

[RequireComponent(typeof(ScaledTransform), typeof(CelestialBodyGenerator))]
public sealed class TerrainRenderStreamer : MonoBehaviour, ITerrainRenderTileSource
{
    private const int Resolution = 17;
    private const int MaxLevel = 12;
    private const int MaxResidentTiles = 64;
    private const int FaceCount = (int)TerrainCubeFace.Back + 1;
    private const double ActivationRadiusRatio = 1.25;
    private const int PerimeterCount = 4 * (Resolution - 1);
    private static readonly int[] Perimeter = CreatePerimeter();
    private static readonly int[] Indices = CreateIndices();
    private readonly Dictionary<TerrainTileAddress, Mesh> _meshes = new();
    private readonly HashSet<TerrainTileAddress> _pinned = new();
    private readonly List<Renderer> _suppressedLegacy = new();
    private readonly Vector3[] _vertices = new Vector3[(Resolution * Resolution) + PerimeterCount];
    private readonly Vector2[] _uv = new Vector2[(Resolution * Resolution) + PerimeterCount];
    private ScaledTransform _scaled;
    private CelestialBodyGenerator _generator;
    private TerrainSurfaceSampler _sampler;
    private TerrainRenderSelector _selector;
    private Renderer[] _legacyTracking;
    private int _readyRootCount;

    internal int SubmittedTileCount { get; private set; }
    internal int ResidentTileCount => _meshes.Count;

    private void Awake()
    {
        _scaled = GetComponent<ScaledTransform>();
        _generator = GetComponent<CelestialBodyGenerator>();
    }

    private void LateUpdate()
    {
        SubmittedTileCount = 0;
        TerrainSurfaceSampler sampler = _generator.generated ? _generator.SurfaceSampler : null;
        if (_sampler != sampler)
        {
            ResetTiles();
            _sampler = sampler;
        }

        Camera camera = Camera.main;
        FloatingWorldOrigin origin = FloatingWorldOrigin.Instance;
        ColorGenerator colors = _generator.SurfaceColors;
        if (sampler == null || camera == null || origin == null || colors?.materialInstance == null || !_scaled.visible)
        {
            RestoreLegacy();
            return;
        }

        var pose = new BodyFixedPose(0UL, _scaled.realPosition, transform.rotation, Vector3d.zero, Vector3d.zero);
        Vector3d cameraPosition = pose.RealToBodyPointMeters(origin.GetRealCameraPosition());
        double radius = sampler.ReferenceRadiusMeters;
        if (cameraPosition.magnitude > radius * ActivationRadiusRatio || camera.orthographic || camera.pixelHeight == 0)
        {
            RestoreLegacy();
            return;
        }

        double focalLengthPixels = camera.pixelHeight / (2.0 * System.Math.Tan(camera.fieldOfView * Mathf.Deg2Rad * 0.5));
        _selector ??= new TerrainRenderSelector(sampler.BodyId, sampler.GenerationVersion,
            MaxLevel, 36, 70, 1, 4.0, 2.0);
        bool hasRootCoverage = _readyRootCount == FaceCount;
        _selector.Select(this, new TerrainRenderView(cameraPosition, focalLengthPixels));
        BuildRequestedMesh(colors);

        // The roots cover the full globe. Keep legacy rendering until the selected generation has complete coverage.
        if (!hasRootCoverage)
        {
            RestoreLegacy();
            return;
        }

        var render = new RenderParams(colors.materialInstance)
        {
            layer = _scaled.inScaledSpace ? _scaled.scaledSpaceLayer : gameObject.layer,
            shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On,
            receiveShadows = true
        };
        Matrix4x4 matrix = transform.localToWorldMatrix;
        foreach (TerrainTileAddress address in _selector.RenderTiles)
        {
            Graphics.RenderMesh(render, _meshes[address], 0, matrix);
            SubmittedTileCount++;
        }
        SuppressLegacy();
    }

    TerrainRenderTile ITerrainRenderTileSource.GetTile(TerrainTileAddress address, ulong generationVersion, in TerrainRenderView view)
    {
        double radius = _sampler.ReferenceRadiusMeters;
        double angularWidth = 1.0 / (1 << address.Level);
        Vector3d direction = address.SampleDirection(3, 1, 1);
        return new TerrainRenderTile(_meshes.ContainsKey(address) ? TerrainRenderReadiness.Ready : TerrainRenderReadiness.Missing,
            direction * radius, 1.5 * radius * angularWidth, radius * angularWidth / (4.0 * (Resolution - 1)));
    }

    private void BuildRequestedMesh(ColorGenerator colors)
    {
        if (_selector.BuildRequests.Count == 0)
            return;

        TerrainTileAddress address = _selector.BuildRequests[0];
        if (_meshes.Count >= MaxResidentTiles)
        {
            _pinned.Clear();
            foreach (TerrainTileAddress retained in _selector.RetainedTiles)
                _pinned.Add(retained);

            TerrainTileAddress victim = default;
            foreach (TerrainTileAddress existing in _meshes.Keys)
            {
                if (existing.Level > 0 && !_pinned.Contains(existing))
                {
                    victim = existing;
                    break;
                }
            }
            if (victim.BodyId == 0)
                return;

            Destroy(_meshes[victim]);
            _meshes.Remove(victim);
        }

        RenderTileMesh(address, colors);
        if (address.Level == 0)
            _readyRootCount++;
    }

    private void RenderTileMesh(TerrainTileAddress address, ColorGenerator colors)
    {
        Vector3d scale = _scaled.realScale;
        float referenceObjectRadius = (float)(_sampler.ReferenceRadiusMeters / System.Math.Max(scale.x, System.Math.Max(scale.y, scale.z)));
        for (int y = 0; y < Resolution; y++)
        {
            for (int x = 0; x < Resolution; x++)
            {
                int index = (y * Resolution) + x;
                Vector3 direction = address.SampleDirection(Resolution, x, y).ToVector3();
                float height = (1f + _sampler.SampleRelativeElevation(direction)) * referenceObjectRadius;
                _vertices[index] = direction * height;
                _uv[index] = new Vector2(colors.BiomePercentFromPoint(direction), 0);
            }
        }

        // Visual skirts cover mixed-resolution edges without changing the sampled gameplay surface.
        float skirtFactor = 1f - (0.04f / (1 << address.Level));
        for (int edge = 0; edge < PerimeterCount; edge++)
        {
            int surfaceIndex = Perimeter[edge];
            _vertices[(Resolution * Resolution) + edge] = _vertices[surfaceIndex] * skirtFactor;
            _uv[(Resolution * Resolution) + edge] = _uv[surfaceIndex];
        }

        var mesh = new Mesh { name = "Streamed Terrain Tile", vertices = _vertices, triangles = Indices, uv = _uv };
        mesh.RecalculateNormals();
        mesh.UploadMeshData(true);
        _meshes.Add(address, mesh);
    }

    private void SuppressLegacy()
    {
        if (_legacyTracking == _scaled.trackedRenderers)
            return;

        RestoreLegacy();
        _legacyTracking = _scaled.trackedRenderers;
        if (_legacyTracking == null)
            return;

        foreach (Renderer renderer in _legacyTracking)
        {
            if (renderer == null || renderer.forceRenderingOff || !renderer.TryGetComponent<TerrainChunkObject>(out _))
                continue;

            renderer.forceRenderingOff = true;
            _suppressedLegacy.Add(renderer);
        }
    }

    private void RestoreLegacy()
    {
        foreach (Renderer renderer in _suppressedLegacy)
        {
            if (renderer != null)
                renderer.forceRenderingOff = false;
        }
        _suppressedLegacy.Clear();
        _legacyTracking = null;
    }

    private void ResetTiles()
    {
        RestoreLegacy();
        foreach (Mesh mesh in _meshes.Values)
            Destroy(mesh);
        _meshes.Clear();
        _selector = null;
        _readyRootCount = 0;
    }

    private void OnDisable()
    {
        ResetTiles();
        SubmittedTileCount = 0;
    }

    private static int[] CreatePerimeter()
    {
        var indices = new int[PerimeterCount];
        int cellCount = Resolution - 1;
        for (int i = 0; i < cellCount; i++)
        {
            indices[i] = i;
            indices[cellCount + i] = (i * Resolution) + cellCount;
            indices[(2 * cellCount) + i] = (cellCount * Resolution) + (cellCount - i);
            indices[(3 * cellCount) + i] = (cellCount - i) * Resolution;
        }
        return indices;
    }

    private static int[] CreateIndices()
    {
        int cellCount = Resolution - 1;
        var indices = new int[6 * ((cellCount * cellCount) + PerimeterCount)];
        int index = 0;
        for (int y = 0; y < cellCount; y++)
        {
            for (int x = 0; x < cellCount; x++)
            {
                int start = (y * Resolution) + x;
                indices[index++] = start;
                indices[index++] = start + Resolution + 1;
                indices[index++] = start + Resolution;
                indices[index++] = start;
                indices[index++] = start + 1;
                indices[index++] = start + Resolution + 1;
            }
        }
        for (int edge = 0; edge < PerimeterCount; edge++)
        {
            int next = (edge + 1) % PerimeterCount;
            int lowerEdge = (Resolution * Resolution) + edge;
            int lowerNext = (Resolution * Resolution) + next;
            indices[index++] = Perimeter[edge];
            indices[index++] = lowerEdge;
            indices[index++] = Perimeter[next];
            indices[index++] = Perimeter[next];
            indices[index++] = lowerEdge;
            indices[index++] = lowerNext;
        }
        return indices;
    }
}
