using SpaceStuff;
using UnityEngine;

public class TerrainChunk
{
    private TerrainChunk[] _children;
    private ShapeGenerator _shapeGenerator;
    private Vector3 _localPosition;
    private float _width;
    private int _maxLOD;
    private int _detailLevel;
    private int _filterResolution;
    private int _colliderResolution;
    private Vector3 _localUp;
    private Vector3 _localRight;
    private Vector3 _localForward;
    private TerrainChunkObject _chunkObject;
    private Vector3[] _vertices;

    public TerrainChunk(ShapeGenerator _shapeGenerator, ShapeSettings settings, Vector3 _localUp, int row, int col, int rootLOD)
    {
        this._shapeGenerator = _shapeGenerator;
        _filterResolution = settings.meshFilterResolution;
        _colliderResolution = settings.meshColliderResolution;
        _width = 1f / rootLOD;
        _maxLOD = settings.levelOfDetail;
        _detailLevel = 0;
        this._localUp = _localUp;
        _localRight = new Vector3(_localUp.y, _localUp.z, _localUp.x);
        _localForward = Vector3.Cross(_localUp, _localRight);
        _localPosition = _localUp + (((((2f * row) + 1f) / rootLOD) - 1f) * _localRight) + (((((2f * col) + 1f) / rootLOD) - 1f) * _localForward);
        _localRight /= rootLOD;
        _localForward /= rootLOD;
    }

    public TerrainChunk(ShapeGenerator _shapeGenerator, Vector3 _localPosition, float _width, int _filterResolution, int _colliderResolution, int _maxLOD, int _detailLevel, Vector3 _localUp, Vector3 _localRight, Vector3 _localForward)
    {
        this._shapeGenerator = _shapeGenerator;
        this._localPosition = _localPosition;
        this._width = _width;
        this._filterResolution = _filterResolution;
        this._colliderResolution = _colliderResolution;
        this._maxLOD = _maxLOD;
        this._detailLevel = _detailLevel;
        this._localUp = _localUp;
        this._localRight = _localRight;
        this._localForward = _localForward;
    }

    private Vector3 GetPointOnCubeSphere(Vector2 percent)
    {
        /*Vector3 pointOnUnitCube = _localPosition + (2 * (percent.x - 0.5f) * _localRight + 2 * (percent.y - 0.5f) * _localForward);
        float x2 = pointOnUnitCube.x * pointOnUnitCube.x;
        float y2 = pointOnUnitCube.y * pointOnUnitCube.y;
        float z2 = pointOnUnitCube.z * pointOnUnitCube.z;
        Vector3 pointOnUnitSphere;
        pointOnUnitSphere.x = pointOnUnitCube.x * Mathf.Sqrt(1f - y2 / 2f - z2 / 2f + y2 * z2 / 3f);
        pointOnUnitSphere.y = pointOnUnitCube.y * Mathf.Sqrt(1f - x2 / 2f - z2 / 2f + x2 * z2 / 3f);
        pointOnUnitSphere.z = pointOnUnitCube.z * Mathf.Sqrt(1f - x2 / 2f - y2 / 2f + x2 * y2 / 3f);
        return pointOnUnitSphere;*/

        Vector3 pointOnUnitCube = _localPosition + ((2f * (percent.x - 0.5f) * _localRight) + (2f * (percent.y - 0.5f) * _localForward));
        return pointOnUnitCube.normalized;
    }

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
                _vertices[i] = _shapeGenerator.EvaluatePointOnSphere(GetPointOnCubeSphere(new Vector2(x, y) / (_filterResolution - 1)));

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
                colliderVertices[i] = _shapeGenerator.EvaluatePointOnSphere(GetPointOnCubeSphere(new Vector2(x, y) / (_colliderResolution - 1)));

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
                Vector3 vertexPosition = GetPointOnCubeSphere(new Vector2(x, y) / (_filterResolution - 1));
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
            float nextWidth = _width * 0.5f;
            Vector3 nextLocalRight = _localRight * 0.5f;
            Vector3 nextLocalForward = _localForward * 0.5f;
            _children[0] = new TerrainChunk(
                _shapeGenerator,
                _localPosition + nextLocalRight - nextLocalForward,
                nextWidth,
                _filterResolution, _colliderResolution, _maxLOD, _detailLevel + 1,
                _localUp, nextLocalRight, nextLocalForward); // Top left
            _children[1] = new TerrainChunk(
                _shapeGenerator,
                _localPosition + nextLocalRight + nextLocalForward,
                nextWidth,
                _filterResolution, _colliderResolution, _maxLOD, _detailLevel + 1,
                _localUp, nextLocalRight, nextLocalForward); // Top right
            _children[2] = new TerrainChunk(
                _shapeGenerator,
                _localPosition - nextLocalRight + nextLocalForward,
                nextWidth,
                _filterResolution, _colliderResolution, _maxLOD, _detailLevel + 1,
                _localUp, nextLocalRight, nextLocalForward); // Bottom right
            _children[3] = new TerrainChunk(
                _shapeGenerator,
                _localPosition - nextLocalRight - nextLocalForward,
                nextWidth,
                _filterResolution, _colliderResolution, _maxLOD, _detailLevel + 1,
                _localUp, nextLocalRight, nextLocalForward); // Bottom left
        }
    }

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