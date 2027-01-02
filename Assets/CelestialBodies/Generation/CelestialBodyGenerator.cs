using System;
using SpaceStuff;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.Serialization;
using Random = UnityEngine.Random;

[RequireComponent(typeof(ScaledTransform))]
public class CelestialBodyGenerator : MonoBehaviour
{
    [Header("Generation Settings")]
    public bool autoUpdate = true;
    public enum FaceRenderMask
    {
        All,
        Top,
        Bottom,
        Left,
        Right,
        Front,
        Back
    }
    public FaceRenderMask renderMask;

    [Header("Generation Assets")]
    public ShapeSettings originalShapeSettings;
    private ShapeSettings _shapeSettings;
    public ColorSettings originalColorSettings;
    private ColorSettings _colorSettings;
    [SerializeField]
    private bool _cloneSettings;

    [HideInInspector]
    public bool shapeSettingsFoldout;
    [HideInInspector]
    public bool colorSettingsFoldout;

    [Header("Runtime State")]
    private ShapeGenerator _shapeGenerator;
    private ColorGenerator _colorGenerator;
    private static long _nextLocalSurfaceBodyId;
    private ulong _localSurfaceBodyId;
    private ulong _surfaceGenerationVersion;

    // This component assigns a local body ID. Replication supplies seeds through Init.
    public TerrainSurfaceSampler SurfaceSampler => _shapeGenerator?.SurfaceSampler;
    internal ColorGenerator SurfaceColors => _colorGenerator;

    [SerializeField]
    [Range(1, 32)]
    private int _rootLOD = 1;
    private TerrainChunk[] _rootChunks;

    [SerializeField]
    private bool _randomSeed;
    [SerializeField]
    private Vector2 _seedRange = new Vector2(-999, 999);

    public bool generated { get; private set; } = false;

    // runtime reference to the generated single-body collider GameObject (if used)
    private GameObject _fullBodyColliderObject = null;

    private ScaledTransform _scaledTransform;

    private Vector3[] _currentSeeds = null;

    private void InitRootChunks()
    {
        _rootChunks = new TerrainChunk[6 * _rootLOD * _rootLOD];

        int arrayIndex = 0;
        for (int i = 0; i < 6; i++)
        {
            for (int r = 0; r < _rootLOD; r++)
            {
                for (int c = 0; c < _rootLOD; c++)
                {
                    _rootChunks[arrayIndex] = new TerrainChunk(_shapeGenerator, _shapeSettings, (TerrainCubeFace)i, r, c, _rootLOD);
                    if (renderMask == FaceRenderMask.All || (int)renderMask - 1 == i)
                    {
                        _rootChunks[arrayIndex].GenerateEmptyTree(transform, _colorGenerator);
                    }

                    arrayIndex++;
                }
            }
        }
    }

    public void Init(Vector3[] seeds = null)
    {
        _shapeGenerator = new ShapeGenerator();
        _colorGenerator = new ColorGenerator();
        _scaledTransform = GetComponent<ScaledTransform>();
        Material bodyMaterial;
        if (_cloneSettings || Application.isPlaying || seeds != null)
        {
            _shapeSettings = Instantiate(originalShapeSettings);
            _colorSettings = Instantiate(originalColorSettings);
            bodyMaterial = _colorSettings.material != null ? Instantiate(_colorSettings.material) : null;
        }
        else
        {
            _shapeSettings = originalShapeSettings;
            _colorSettings = originalColorSettings;
            bodyMaterial = _colorSettings.material;
        }
        ValidateMeshSettings();
        if (seeds != null)
        {
            _currentSeeds = CopyValidatedSeeds(seeds);
            ApplyFilterSeeds();
        }
        else
        {
            _currentSeeds = new Vector3[_shapeSettings.filterLayers.Length + 1];
            if (_randomSeed)
            {
                RandomizeSeeds();
            }
            else
            {
                for (int i = 0; i < _shapeSettings.filterLayers.Length; i++)
                    _currentSeeds[i] = _shapeSettings.filterLayers[i].filterSettings.ActiveSettings.seed;

                _currentSeeds[^1] = _colorSettings.biomeColorSettings.filter.ActiveSettings.seed;
            }
        }

        UpdateShapeSampler();
        _colorGenerator.UpdateSettings(_colorSettings, bodyMaterial);
        InitRootChunks();
    }

    public void DestroyGeneratedChunks()
    {
        // Destroy any generated mesh children (chunk mesh objects)
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (child.name.Contains("Mesh"))
            {
                if (Application.isEditor)
                {
                    DestroyImmediate(child.gameObject);
                }
                else
                {
                    Destroy(child.gameObject);
                }
            }
        }
        // Remove any full-body collider object if present
        RemoveFullBodyCollider();

        generated = false;
        _rootChunks = null;
    }

    public bool UpdateQuadTrees(Camera camera)
    {
        bool updateGenerated = false;
        Vector3d realCamPos = FloatingWorldOrigin.Instance.scaledTransform.realPosition + camera.transform.position.ToVector3d();

        foreach (TerrainChunk rootChunk in _rootChunks)
        {
            updateGenerated |= rootChunk.UpdateTree(realCamPos, _scaledTransform, _colorGenerator);
        }
        return updateGenerated;
    }

    public void GenerateCelestialBody(bool randomizeSeeds = false, bool inEditor = false)
    {
        if (!inEditor && _currentSeeds == null)
        {
            return;
        }

        if (randomizeSeeds)
        {
            RandomizeSeeds();
            UpdateShapeSampler();
            _colorGenerator.UpdateSettings(_colorSettings, _colorGenerator.materialInstance);
        }

        if (_rootChunks == null)
        {
            InitRootChunks();
        }

        GenerateMeshes();
        GenerateColors();
        generated = true;
    }

    private void ValidateMeshSettings()
    {
        if (_rootLOD < 1 || _rootLOD > 32)
            throw new ArgumentOutOfRangeException(nameof(_rootLOD));
        if (_shapeSettings.levelOfDetail < 0 || _shapeSettings.levelOfDetail > TerrainTileAddress.MaxLevel)
            throw new ArgumentOutOfRangeException(nameof(_shapeSettings.levelOfDetail));
        TerrainTileAddress.ValidateResolution(_shapeSettings.meshFilterResolution);
        if (_shapeSettings.meshColliderResolution != 0)
            TerrainTileAddress.ValidateResolution(_shapeSettings.meshColliderResolution);
    }

    private void UpdateShapeSampler()
    {
        if (!float.IsFinite(_shapeSettings.radius) || _shapeSettings.radius <= 0f)
            throw new ArgumentOutOfRangeException(nameof(_shapeSettings.radius));
        if (_localSurfaceBodyId == 0)
            _localSurfaceBodyId = (ulong)Interlocked.Increment(ref _nextLocalSurfaceBodyId);

        Vector3d realScale = _scaledTransform.realScale;
        ulong nextVersion = _surfaceGenerationVersion + 1;
        var sampler = new TerrainSurfaceSampler(_localSurfaceBodyId, nextVersion,
            realScale * _shapeSettings.radius, _shapeSettings, realScale.ToVector3());
        _shapeGenerator.UpdateSettings(_shapeSettings, sampler);
        _surfaceGenerationVersion = nextVersion;
    }

    private Vector3[] CopyValidatedSeeds(Vector3[] seeds)
    {
        if (seeds == null || seeds.Length != _shapeSettings.filterLayers.Length + 1)
            throw new ArgumentException("Expected a seed for each shape filter and the biome filter.", nameof(seeds));

        foreach (Vector3 seed in seeds)
        {
            if (!float.IsFinite(seed.x) || !float.IsFinite(seed.y) || !float.IsFinite(seed.z))
                throw new ArgumentException("Terrain seeds must be finite.", nameof(seeds));
        }

        return (Vector3[])seeds.Clone();
    }

    private void ApplyFilterSeeds()
    {
        for (int i = 0; i < _shapeSettings.filterLayers.Length; i++)
            _shapeSettings.filterLayers[i].filterSettings.ActiveSettings.seed = _currentSeeds[i];

        _colorSettings.biomeColorSettings.filter.ActiveSettings.seed = _currentSeeds[^1];
    }

    private void RandomizeSeeds()
    {
        for (int i = 0; i < _currentSeeds.Length; i++)
            _currentSeeds[i] = RandomSeed();

        ApplyFilterSeeds();
    }

    private Vector3 RandomSeed()
    {
        return new Vector3(Random.Range(_seedRange.x, _seedRange.y), Random.Range(_seedRange.x, _seedRange.y), Random.Range(_seedRange.x, _seedRange.y));
    }

    public void OnShapeSettingsUpdated()
    {
        if (autoUpdate)
        {
            if (_shapeGenerator != null)
                UpdateShapeSampler();
            GenerateCelestialBody(); // Meshes get reset when changing LOD or mesh size
        }
    }

    public void OnColorSettingsUpdated()
    {
        if (autoUpdate)
        {
            GenerateColors();
        }
    }

    private void GenerateMeshes()
    {
        _shapeGenerator.ResetElevationRange();
        // Always construct visual meshes for each root chunk as before.
        for (int i = 0; i < 6 * _rootLOD * _rootLOD; i++)
        {
            int faceIndex = i / (_rootLOD * _rootLOD);
            if (renderMask == FaceRenderMask.All || (int)renderMask - 1 == faceIndex)
            {
                _rootChunks[i].ConstructMesh();
            }
        }

        // Handle colliders according to settings and the new toggle.
        if (_shapeSettings.meshColliderResolution > 0)
        {
            if (_shapeSettings.fullBodyCollider)
            {
                BuildFullBodyCollider();
            }
            else
            {
                // Legacy per-chunk collider generation (unchanged)
                for (int i = 0; i < 6 * _rootLOD * _rootLOD; i++)
                {
                    int faceIndex = i / (_rootLOD * _rootLOD);
                    if (renderMask == FaceRenderMask.All || (int)renderMask - 1 == faceIndex)
                    {
                        _rootChunks[i].ConstructMeshCollider();
                    }
                }
            }
        }
        else
        {
            // No colliders requested: ensure any full-body collider is removed when resolution is zero
            RemoveFullBodyCollider();
        }

        _colorGenerator.UpdateElevation(_shapeGenerator.ElevationMinMax);
    }

    /* TODO:
     * Add option to apply coloring based on random noise instead of elevation and/or biome
     */
    public void GenerateColors()
    {
        _colorGenerator.UpdateColors();
        for (int i = 0; i < 6 * _rootLOD * _rootLOD; i++)
        {
            int faceIndex = i / (_rootLOD * _rootLOD);
            if (renderMask == FaceRenderMask.All || (int)renderMask - 1 == faceIndex)
            {
                _rootChunks[i].UpdateUVs(_colorGenerator);
            }
        }
    }

    /// <summary>
    /// Build a single MeshCollider for the entire celestial body using the cube-to-sphere sampling
    /// driven by _shapeSettings.meshColliderResolution. This replaces per-chunk colliders when enabled.
    /// </summary>
    private void BuildFullBodyCollider()
    {
        // Clean up any existing one first
        RemoveFullBodyCollider();

        int res = _shapeSettings.meshColliderResolution;
        if (res <= 0 || _shapeGenerator == null || _shapeSettings == null)
        {
            return;
        }

        List<Vector3> verts = new List<Vector3>(6 * res * res);
        List<int> tris = new List<int>();

        for (int f = 0; f < 6; f++)
        {
            int faceVertexStart = verts.Count;

            // build vertices for this face (row-major as in TerrainChunk)
            for (int y = 0; y < res; y++)
            {
                for (int x = 0; x < res; x++)
                {
                    Vector3 pointOnUnitSphere = TerrainTileAddress.GridDirection((TerrainCubeFace)f, 1, 0, 0, res - 1, x, y).ToVector3();
                    Vector3 vertex = _shapeGenerator.EvaluatePointOnSphere(pointOnUnitSphere);
                    verts.Add(vertex);
                }
            }

            // build triangles for this face using the vertices just added
            for (int y = 0; y < res - 1; y++)
            {
                for (int x = 0; x < res - 1; x++)
                {
                    int i = faceVertexStart + (y * res) + x;
                    // triangle 1
                    tris.Add(i);
                    tris.Add(i + res + 1);
                    tris.Add(i + res);
                    // triangle 2
                    tris.Add(i);
                    tris.Add(i + 1);
                    tris.Add(i + res + 1);
                }
            }
        }

        Mesh colliderMesh = new Mesh
        {
            indexFormat = verts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16
        };
        colliderMesh.SetVertices(verts);
        colliderMesh.SetTriangles(tris, 0);
        colliderMesh.RecalculateNormals();

        // Create a child object to hold the collider so it can be cleaned up easily

        _fullBodyColliderObject = new GameObject("FullBodyCollider");
        _fullBodyColliderObject.transform.SetParent(transform, false);
        _fullBodyColliderObject.layer = gameObject.layer;
        MeshCollider mc = _fullBodyColliderObject.AddComponent<MeshCollider>();
        mc.sharedMesh = colliderMesh;
        mc.convex = true;
    }

    private void RemoveFullBodyCollider()
    {
        if (_fullBodyColliderObject == null)
        {
            return;
        }

        if (Application.isEditor)
        {
            DestroyImmediate(_fullBodyColliderObject);
        }
        else
        {
            Destroy(_fullBodyColliderObject);
        }

        _fullBodyColliderObject = null;
    }

    public Vector3[] GetSeeds()
    {
        return _currentSeeds;
    }

    public void SetSeeds(Vector3[] seeds)
    {
        _currentSeeds = CopyValidatedSeeds(seeds);
        DestroyGeneratedChunks();
        ApplyFilterSeeds();
        UpdateShapeSampler();
        _colorGenerator.UpdateSettings(_colorSettings, _colorGenerator.materialInstance);
    }
}
