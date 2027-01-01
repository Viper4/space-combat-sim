using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class TerrainChunkObject : MonoBehaviour
{
    private TerrainChunk _chunk;
    public MeshFilter meshFilter;
    public MeshCollider meshCollider;
    public MeshRenderer meshRenderer;

    public void Init(TerrainChunk _chunk)
    {
        this._chunk = _chunk;
        meshFilter = gameObject.AddComponent<MeshFilter>();
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
    }
}