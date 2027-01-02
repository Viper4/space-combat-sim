using SpaceStuff;
using UnityEngine;

public class TerrainChunk
{
    private TerrainChunk[] _children;
    private readonly ShapeGenerator _shapeGenerator;
    private readonly Vector3 _localPosition;
    private readonly float _width;
    private readonly int _maxLOD;
    private readonly int _detailLevel;
    private readonly int _filterResolution;
    private readonly int _colliderResolution;
    private readonly TerrainCubeFace _face;
    private readonly int _tilesPerAxis;
    private readonly int _tileX;
    private readonly int _tileY;
    private TerrainChunkObject _chunkObject;
    private Vector3[] _vertices;

    public TerrainChunk(ShapeGenerator shapeGenerator, ShapeSettings settings, TerrainCubeFace face, int x, int y, int rootLod)
        : this(shapeGenerator, face, x, y, rootLod, settings.meshFilterResolution,
            settings.meshColliderResolution, settings.levelOfDetail, 0)
    {
    }

    private TerrainChunk(ShapeGenerator shapeGenerator, TerrainCubeFace face, int x, int y, int tilesPerAxis,
        int filterResolution, int colliderResolution, int maxLod, int detailLevel)
    {
        _shapeGenerator = shapeGenerator;
        _face = face;
        _tilesPerAxis = tilesPerAxis;
        _tileX = x;
        _tileY = y;
        _filterResolution = filterResolution;
        _colliderResolution = colliderResolution;
        _maxLOD = maxLod;
        _detailLevel = detailLevel;
        _width = 1f / tilesPerAxis;
        _localPosition = TerrainTileAddress.GridCubePoint(face, tilesPerAxis, x, y, 2, 1, 1).ToVector3();
    }

    private Vector3 GetPointOnCubeSphere(int resolution, int x, int y) =>
        TerrainTileAddress.GridDirection(_face, _tilesPerAxis, _tileX, _tileY, resolution - 1, x, y).ToVector3();

    public void ConstructMesh()
    {
        if (_chunkObject == null)
        {
            return;
        }

        Mesh filterMesh = _chunkObject.meshFilter.sharedMesh; // Cant get shared mesh outside main thread
        _vertices = new Vector3[_filterResolution * _filterResolution]; // resolution _vertices on each side of the mesh
        int[] triangles = new int[(_filterResolution - 1) * (_filterResolution - 1) * 6]; // 2 triangles per square so (resolution - 1)^2 faces * 2 tris * 3 _vertices per tri
        int triangleIndex = 0;
        Vector2[] uv = filterMesh.uv;

        int i = 0;
        for (int y = 0; y < _filterResolution; y++)
        {
            for (int x = 0; x < _filterResolution; x++)
            {
                _vertices[i] = _shapeGenerator.EvaluatePointOnSphere(GetPointOnCubeSphere(_filterResolution, x, y));

                if (x != _filterResolution - 1 && y != _filterResolution - 1)
                {
                    triangles[triangleIndex] = i;
                    triangles[triangleIndex + 1] = i + _filterResolution + 1;
                    triangles[triangleIndex + 2] = i + _filterResolution;

                    triangles[triangleIndex + 3] = i;
                    triangles[triangleIndex + 4] = i + 1;
                    triangles[triangleIndex + 5] = i + _filterResolution + 1;
                    triangleIndex += 6;
                }
                i++;
            }
        }

        if (filterMesh == null)
        {
            return;
        }

        filterMesh.Clear();
        filterMesh.indexFormat = _vertices.Length > ushort.MaxValue
            ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        filterMesh.vertices = _vertices;
        filterMesh.triangles = triangles;
        filterMesh.RecalculateNormals();
        if (filterMesh.uv.Length == uv.Length)
        {
            filterMesh.uv = uv;
        }
    }

    public void ConstructMeshCollider()
    {
        if (_colliderResolution <= 0 || _shapeGenerator.Settings.fullBodyCollider)
        {
            return;
        }

        if (_chunkObject.meshCollider == null)
        {
            _chunkObject.meshCollider = _chunkObject.meshFilter.gameObject.AddComponent<MeshCollider>();
            _chunkObject.meshCollider.sharedMesh = new Mesh();
        }
        Mesh colliderMesh = _chunkObject.meshCollider.sharedMesh;
        Vector3[] colliderVertices = new Vector3[_colliderResolution * _colliderResolution];
        int[] triangles = new int[(_colliderResolution - 1) * (_colliderResolution - 1) * 6];
        int triangleIndex = 0;

        int i = 0;
        for (int y = 0; y < _colliderResolution; y++)
        {
            for (int x = 0; x < _colliderResolution; x++)
            {
                colliderVertices[i] = _shapeGenerator.EvaluatePointOnSphere(GetPointOnCubeSphere(_colliderResolution, x, y));

                if (x != _colliderResolution - 1 && y != _colliderResolution - 1)
                {
                    triangles[triangleIndex] = i;
                    triangles[triangleIndex + 1] = i + _colliderResolution + 1;
                    triangles[triangleIndex + 2] = i + _colliderResolution;

                    triangles[triangleIndex + 3] = i;
                    triangles[triangleIndex + 4] = i + 1;
                    triangles[triangleIndex + 5] = i + _colliderResolution + 1;
                    triangleIndex += 6;
                }
                i++;
            }
        }

        colliderMesh.Clear();
        colliderMesh.indexFormat = colliderVertices.Length > ushort.MaxValue
            ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
        colliderMesh.vertices = colliderVertices;
        colliderMesh.triangles = triangles;
        colliderMesh.RecalculateNormals();
        _chunkObject.meshCollider.convex = true;
    }

    public void UpdateUVs(ColorGenerator colorGenerator)
    {
        if (_chunkObject == null || _chunkObject.meshFilter == null)
        {
            return;
        }

        Vector2[] uv = new Vector2[_filterResolution * _filterResolution];
        int i = 0;
        for (int y = 0; y < _filterResolution; y++)
        {
            for (int x = 0; x < _filterResolution; x++)
            {
                Vector3 vertexPosition = GetPointOnCubeSphere(_filterResolution, x, y);
                // uv[i] = new Vector2(x, y);
                uv[i] = new Vector2(colorGenerator.BiomePercentFromPoint(vertexPosition), 0f);
                // uv[i] = Vector2.one;
                i++;
            }
        }
        _chunkObject.meshFilter.sharedMesh.uv = uv;
    }

    private bool IsBoundsVisible(Camera camera, Vector3 centerPoint)
    {
        // Check if inside camera frustum
        Plane[] planes = new Plane[6];
        GeometryUtility.CalculateFrustumPlanes(camera, planes);

        if (!GeometryUtility.TestPlanesAABB(planes, _chunkObject.meshRenderer.bounds))
        {
            return false;
        }

        // Horizon test
        Bounds chunkBounds = _chunkObject.meshRenderer.bounds;
        Vector3 boundsMin = chunkBounds.min;
        Vector3 boundsMax = chunkBounds.max;

        Vector3[] testPoints = new Vector3[9];

        testPoints[0] = chunkBounds.center;
        testPoints[1] = boundsMin;
        testPoints[2] = boundsMax;
        testPoints[3] = new Vector3(boundsMin.x, boundsMax.y, boundsMin.z);
        testPoints[4] = new Vector3(boundsMin.x, boundsMax.y, boundsMax.z);
        testPoints[5] = new Vector3(boundsMax.x, boundsMin.y, boundsMin.z);
        testPoints[6] = new Vector3(boundsMax.x, boundsMin.y, boundsMax.z);
        testPoints[7] = new Vector3(boundsMax.x, boundsMax.y, boundsMin.z);
        testPoints[8] = new Vector3(boundsMin.x, boundsMin.y, boundsMax.z);
        Vector3 toCamera;
        Vector3 surfaceNormal;
        for (int i = 0; i < 8; i++)
        {
            toCamera = (camera.transform.position - testPoints[i]).normalized;
            surfaceNormal = (testPoints[i] - centerPoint).normalized;
            if (Vector3.Dot(surfaceNormal, toCamera) > 0f)
            {
                return true;
            }
        }
        return false;
    }

    private bool IsPointVisible(Camera camera, Vector3 renderPoint, Vector3 centerPoint)
    {
        // Check if inside camera frustum
        Vector3 viewport = camera.WorldToViewportPoint(renderPoint);

        if (viewport.z <= 0f ||
            viewport.x < 0f || viewport.x > 1f ||
            viewport.y < 0f || viewport.y > 1f)
        {
            return false;
        }

        // Horizon test
        Vector3 toCamera = (camera.transform.position - renderPoint).normalized;
        Vector3 surfaceNormal = (renderPoint - centerPoint).normalized;
        return Vector3.Dot(surfaceNormal, toCamera) > 0f;
    }

    public void RecursiveSetActive(bool active)
    {
        if (_chunkObject != null && _chunkObject.gameObject.activeSelf != active)
        {
            _chunkObject.gameObject.SetActive(active);
        }

        if (_children == null || _children.Length == 0)
        {
            return;
        }

        foreach (TerrainChunk child in _children)
        {
            if (child == null)
            {
                continue;
            }

            child.RecursiveSetActive(active);
        }
    }

    public void GenerateEmptyTree(Transform parent, ColorGenerator colorGenerator)
    {
        if (_chunkObject == null)
        {
            GameObject meshGO = new GameObject("Mesh (" + _detailLevel + " LOD)");
            meshGO.transform.SetParent(parent, false);
            _chunkObject = meshGO.AddComponent<TerrainChunkObject>();
            _chunkObject.Init(this);
            _chunkObject.gameObject.layer = parent.gameObject.layer;
        }

        if (!_chunkObject.gameObject.activeSelf)
        {
            _chunkObject.gameObject.SetActive(true);
        }

        _chunkObject.meshRenderer.sharedMaterial = colorGenerator.materialInstance;
        _chunkObject.meshFilter.sharedMesh = new Mesh();
    }

    private void IncreaseLOD()
    {
        if (_chunkObject != null && _chunkObject.gameObject.activeSelf)
        {
            _chunkObject.gameObject.SetActive(false);
        }

        if (_children == null || _children.Length == 0)
        {
            _children = new TerrainChunk[4];
            _children[0] = CreateChild(1, 0);
            _children[1] = CreateChild(1, 1);
            _children[2] = CreateChild(0, 1);
            _children[3] = CreateChild(0, 0);
        }
    }

    private TerrainChunk CreateChild(int xOffset, int yOffset) =>
        new TerrainChunk(_shapeGenerator, _face, (2 * _tileX) + xOffset, (2 * _tileY) + yOffset,
            2 * _tilesPerAxis, _filterResolution, _colliderResolution, _maxLOD, _detailLevel + 1);

    public void GenerateTree(Vector3d realCamPos, ScaledTransform parent, ColorGenerator colorGenerator)
    {
        Vector3 worldRenderPos = parent.transform.TransformPoint(_localPosition);
        double sqrDistance = (realCamPos - parent.TransformRenderPoint(worldRenderPos)).sqrMagnitude;
        double realWidth = _width * parent.realRadius;

        if (_detailLevel >= 0 && _detailLevel < _maxLOD && sqrDistance < 4.0 * realWidth * realWidth)
        {
            // Camera is close enough to this chunk which is also visible to the cam
            // so we need to increase the LOD so generate _children with higher LOD in this chunk
            IncreaseLOD();

            foreach (TerrainChunk chunk in _children)
            {
                chunk.GenerateTree(realCamPos, parent, colorGenerator);
            }
        }
        else
        {
            // Just use this chunk's LOD
            if (_chunkObject == null)
            {
                GameObject meshGO = new GameObject("Mesh (" + _detailLevel + " LOD)");
                meshGO.transform.SetParent(parent.transform, false);
                _chunkObject = meshGO.AddComponent<TerrainChunkObject>();
                _chunkObject.Init(this);
                _chunkObject.gameObject.layer = parent.gameObject.layer;
            }

            if (!_chunkObject.gameObject.activeSelf)
            {
                _chunkObject.gameObject.SetActive(true);
            }

            _chunkObject.meshRenderer.sharedMaterial = colorGenerator.materialInstance;
            _chunkObject.meshFilter.sharedMesh = new Mesh();
            ConstructMesh();
            ConstructMeshCollider();
            UpdateUVs(colorGenerator);
        }
    }

    /// <summary>
    /// Generates/activates higher LOD child chunks depending on screen size of this body relative to camera, otherwise it just generates/activates this chunk
    /// </summary>
    /// <param name="sqrScreenSize"></param>
    /// <param name="parent"></param>
    /// <param name="colorGenerator"></param>
    /// <returns>Whether the chunk generated new chunks</returns>
    public bool UpdateTree(Vector3d realCamPos, ScaledTransform parent, ColorGenerator colorGenerator)
    {
        Vector3 worldRenderPos;
        bool isVisible;
        if (_chunkObject != null)
        {
            worldRenderPos = _chunkObject.meshRenderer.bounds.center;
            isVisible = IsBoundsVisible(Camera.main, parent.transform.position);
            // isVisible = IsMeshVisible(Camera.main, parent.transform, parent.transform.position, out worldRenderPos);
        }
        else
        {
            worldRenderPos = parent.transform.TransformPoint(_localPosition);
            isVisible = IsPointVisible(Camera.main, worldRenderPos, parent.transform.position);
        }

        double sqrDistance = (realCamPos - parent.TransformRenderPoint(worldRenderPos)).sqrMagnitude;
        double realWidth = _width * parent.realRadius;

        if (isVisible && _detailLevel >= 0 && _detailLevel < _maxLOD && sqrDistance < 4.0 * realWidth * realWidth)
        {
            // Camera is close enough to this chunk which is also visible to the cam
            // so we need to increase the LOD so generate _children with higher LOD in this chunk
            IncreaseLOD();

            bool generated = false;
            foreach (TerrainChunk chunk in _children)
            {
                generated |= chunk.UpdateTree(realCamPos, parent, colorGenerator);
            }
            return generated;
        }
        else
        {
            // Just use this chunk's LOD
            if (_chunkObject == null)
            {
                GameObject meshGO = new GameObject("Mesh (" + _detailLevel + " LOD)");
                meshGO.transform.SetParent(parent.transform, false);
                _chunkObject = meshGO.AddComponent<TerrainChunkObject>();
                _chunkObject.Init(this);
                _chunkObject.gameObject.layer = parent.gameObject.layer;
                _chunkObject.meshFilter.sharedMesh = new Mesh();
                _chunkObject.meshRenderer.sharedMaterial = colorGenerator.materialInstance;
                ConstructMesh();
                ConstructMeshCollider();
                UpdateUVs(colorGenerator);
                return true;
            }
            if (_chunkObject != null && !_chunkObject.gameObject.activeSelf)
            {
                _chunkObject.gameObject.SetActive(true);
            }

            if (_children != null && _children.Length > 0)
            {
                foreach (TerrainChunk chunk in _children)
                {
                    chunk.RecursiveSetActive(false);
                }
            }
            return false;
        }
    }
}
