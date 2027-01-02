using System;
using System.Collections.Generic;
using SpaceStuff;

public enum TerrainRenderReadiness
{
    Missing,
    Pending,
    Ready
}

public readonly struct TerrainRenderView
{
    public Vector3d CameraPositionBodyFixedMeters { get; }
    public double FocalLengthPixels { get; }

    public TerrainRenderView(Vector3d cameraPositionBodyFixedMeters, double focalLengthPixels)
    {
        if (!IsFinite(cameraPositionBodyFixedMeters))
            throw new ArgumentOutOfRangeException(nameof(cameraPositionBodyFixedMeters));
        if (!double.IsFinite(focalLengthPixels) || focalLengthPixels <= 0)
            throw new ArgumentOutOfRangeException(nameof(focalLengthPixels));

        CameraPositionBodyFixedMeters = cameraPositionBodyFixedMeters;
        FocalLengthPixels = focalLengthPixels;
    }

    internal static bool IsFinite(Vector3d position) =>
        double.IsFinite(position.x) && double.IsFinite(position.y) && double.IsFinite(position.z);
}

public readonly struct TerrainRenderTile
{
    public bool Visible { get; }
    public TerrainRenderReadiness Readiness { get; }
    public Vector3d BoundsCenterBodyFixedMeters { get; }
    public double BoundsRadiusMeters { get; }
    public double GeometricErrorMeters { get; }

    public TerrainRenderTile(TerrainRenderReadiness readiness, Vector3d boundsCenterBodyFixedMeters,
        double boundsRadiusMeters, double geometricErrorMeters)
    {
        if ((uint)readiness > (uint)TerrainRenderReadiness.Ready)
            throw new ArgumentOutOfRangeException(nameof(readiness));
        if (!TerrainRenderView.IsFinite(boundsCenterBodyFixedMeters))
            throw new ArgumentOutOfRangeException(nameof(boundsCenterBodyFixedMeters));
        if (!double.IsFinite(boundsRadiusMeters) || boundsRadiusMeters < 0)
            throw new ArgumentOutOfRangeException(nameof(boundsRadiusMeters));
        if (!double.IsFinite(geometricErrorMeters) || geometricErrorMeters < 0)
            throw new ArgumentOutOfRangeException(nameof(geometricErrorMeters));

        Visible = true;
        Readiness = readiness;
        BoundsCenterBodyFixedMeters = boundsCenterBodyFixedMeters;
        BoundsRadiusMeters = boundsRadiusMeters;
        GeometricErrorMeters = geometricErrorMeters;
    }
}

public interface ITerrainRenderTileSource
{
    // Return default only for tiles wholly outside the view. Use one visibility and readiness snapshot per selection.
    TerrainRenderTile GetTile(TerrainTileAddress address, ulong generationVersion, in TerrainRenderView view);
}

public sealed class TerrainRenderSelector
{
    private const int FaceCount = (int)TerrainCubeFace.Back + 1;
    private const int ChildrenPerTile = 4;

    private readonly ulong _bodyId;
    private readonly ulong _generationVersion;
    private readonly int _maxLevel;
    private readonly int _maxDrawTiles;
    private readonly int _maxTileQueries;
    private readonly int _maxBuildRequests;
    private readonly double _splitPixels;
    private readonly double _mergePixels;

    private HashSet<TerrainTileAddress> _previousSplits = new HashSet<TerrainTileAddress>();
    private HashSet<TerrainTileAddress> _nextSplits = new HashSet<TerrainTileAddress>();
    private readonly HashSet<TerrainTileAddress> _drawTiles = new HashSet<TerrainTileAddress>();
    private readonly List<Candidate> _candidates = new List<Candidate>();
    private readonly List<Candidate> _visibleChildren = new List<Candidate>(ChildrenPerTile);
    private readonly List<Candidate> _missingRoots = new List<Candidate>(FaceCount);
    private readonly List<TerrainTileAddress> _renderTiles = new List<TerrainTileAddress>();
    private readonly List<TerrainTileAddress> _retainedTiles = new List<TerrainTileAddress>();
    private readonly List<TerrainTileAddress> _buildRequests = new List<TerrainTileAddress>();
    private static readonly IComparer<TerrainTileAddress> AddressOrder = Comparer<TerrainTileAddress>.Create(CompareAddress);
    private static readonly IComparer<Candidate> PriorityOrder = Comparer<Candidate>.Create(ComparePriority);
    private static readonly IComparer<Candidate> ReversePriorityOrder =
        Comparer<Candidate>.Create((left, right) => ComparePriority(right, left));

    // Results are valid until the next selection. Keep retained ready tiles resident while their selection is active.
    public IReadOnlyList<TerrainTileAddress> RenderTiles { get; }
    public IReadOnlyList<TerrainTileAddress> RetainedTiles { get; }
    public IReadOnlyList<TerrainTileAddress> BuildRequests { get; }
    public int QueryCount { get; private set; }

    private readonly struct Candidate
    {
        public TerrainTileAddress Address { get; }
        public TerrainRenderReadiness Readiness { get; }
        public double ProjectedErrorPixels { get; }

        public Candidate(TerrainTileAddress address, TerrainRenderTile tile, in TerrainRenderView view)
        {
            Address = address;
            Readiness = tile.Readiness;
            double distance = (view.CameraPositionBodyFixedMeters - tile.BoundsCenterBodyFixedMeters).magnitude
                - tile.BoundsRadiusMeters;
            ProjectedErrorPixels = tile.GeometricErrorMeters == 0 ? 0
                : distance <= 0 ? double.PositiveInfinity
                : (tile.GeometricErrorMeters / distance) * view.FocalLengthPixels;
        }
    }

    public TerrainRenderSelector(ulong bodyId, ulong generationVersion, int maxLevel, int maxDrawTiles,
        int maxTileQueries, int maxBuildRequests, double splitPixels, double mergePixels)
    {
        if (bodyId == 0)
            throw new ArgumentOutOfRangeException(nameof(bodyId));
        if (generationVersion == 0)
            throw new ArgumentOutOfRangeException(nameof(generationVersion));
        if ((uint)maxLevel > TerrainTileAddress.MaxLevel)
            throw new ArgumentOutOfRangeException(nameof(maxLevel));
        if (maxDrawTiles < FaceCount)
            throw new ArgumentOutOfRangeException(nameof(maxDrawTiles));
        if (maxTileQueries < FaceCount)
            throw new ArgumentOutOfRangeException(nameof(maxTileQueries));
        if (maxBuildRequests < 0)
            throw new ArgumentOutOfRangeException(nameof(maxBuildRequests));
        if (!double.IsFinite(splitPixels) || splitPixels <= 0)
            throw new ArgumentOutOfRangeException(nameof(splitPixels));
        if (!double.IsFinite(mergePixels) || mergePixels < 0 || mergePixels >= splitPixels)
            throw new ArgumentOutOfRangeException(nameof(mergePixels));

        _bodyId = bodyId;
        _generationVersion = generationVersion;
        _maxLevel = maxLevel;
        _maxDrawTiles = maxDrawTiles;
        _maxTileQueries = maxTileQueries;
        _maxBuildRequests = maxBuildRequests;
        _splitPixels = splitPixels;
        _mergePixels = mergePixels;
        RenderTiles = _renderTiles.AsReadOnly();
        RetainedTiles = _retainedTiles.AsReadOnly();
        BuildRequests = _buildRequests.AsReadOnly();
    }

    public void Select(ITerrainRenderTileSource source, in TerrainRenderView view)
    {
        if (source == null)
            throw new ArgumentNullException(nameof(source));
        if (view.FocalLengthPixels <= 0)
            throw new ArgumentOutOfRangeException(nameof(view));

        QueryCount = 0;
        _nextSplits.Clear();
        _drawTiles.Clear();
        _candidates.Clear();
        _renderTiles.Clear();
        _retainedTiles.Clear();
        _buildRequests.Clear();
        _missingRoots.Clear();

        for (int face = 0; face < FaceCount; face++)
        {
            var address = new TerrainTileAddress(_bodyId, (TerrainCubeFace)face, 0, 0, 0);
            if (!TryGetCandidate(source, address, view, out Candidate root))
                continue;
            if (root.Readiness == TerrainRenderReadiness.Ready)
                AddReadyTile(root);
            else if (root.Readiness == TerrainRenderReadiness.Missing)
                _missingRoots.Add(root);
        }
        RequestMissingTiles(_missingRoots);

        while (_candidates.Count > 0 && _maxTileQueries - QueryCount >= ChildrenPerTile)
        {
            Candidate parent = _candidates[^1];
            _candidates.RemoveAt(_candidates.Count - 1);
            TryRefine(source, parent.Address, view);
        }

        _renderTiles.AddRange(_drawTiles);
        _renderTiles.Sort(AddressOrder);
        (_previousSplits, _nextSplits) = (_nextSplits, _previousSplits);
    }

    private void TryRefine(ITerrainRenderTileSource source, TerrainTileAddress parent, in TerrainRenderView view)
    {
        _visibleChildren.Clear();
        bool allReady = true;
        for (int y = 0; y < 2; y++)
        {
            for (int x = 0; x < 2; x++)
            {
                var address = new TerrainTileAddress(_bodyId, parent.Face, parent.Level + 1,
                    (2 * parent.X) + x, (2 * parent.Y) + y);
                if (TryGetCandidate(source, address, view, out Candidate child))
                {
                    _visibleChildren.Add(child);
                    allReady &= child.Readiness == TerrainRenderReadiness.Ready;
                }
            }
        }

        if (_visibleChildren.Count == 0 || _visibleChildren.Count - 1 > _maxDrawTiles - _drawTiles.Count)
            return;

        _nextSplits.Add(parent);
        if (!allReady)
        {
            RequestMissingTiles(_visibleChildren);
            return;
        }

        _drawTiles.Remove(parent);
        foreach (Candidate child in _visibleChildren)
            AddReadyTile(child);
    }

    private bool TryGetCandidate(ITerrainRenderTileSource source, TerrainTileAddress address,
        in TerrainRenderView view, out Candidate candidate)
    {
        QueryCount++;
        TerrainRenderTile tile = source.GetTile(address, _generationVersion, view);
        candidate = tile.Visible ? new Candidate(address, tile, view) : default;
        return tile.Visible;
    }

    private void AddReadyTile(Candidate tile)
    {
        _drawTiles.Add(tile.Address);
        _retainedTiles.Add(tile.Address);

        double threshold = _previousSplits.Contains(tile.Address) ? _mergePixels : _splitPixels;
        if (tile.Address.Level < _maxLevel && tile.ProjectedErrorPixels > threshold)
        {
            int index = _candidates.BinarySearch(tile, ReversePriorityOrder);
            _candidates.Insert(~index, tile);
        }
    }

    private void RequestMissingTiles(List<Candidate> tiles)
    {
        if (_buildRequests.Count == _maxBuildRequests)
            return;

        tiles.Sort(PriorityOrder);
        foreach (Candidate tile in tiles)
        {
            if (tile.Readiness == TerrainRenderReadiness.Missing)
                _buildRequests.Add(tile.Address);
            if (_buildRequests.Count == _maxBuildRequests)
                return;
        }
    }

    private static int ComparePriority(Candidate left, Candidate right)
    {
        int order = right.ProjectedErrorPixels.CompareTo(left.ProjectedErrorPixels);
        return order != 0 ? order : CompareAddress(left.Address, right.Address);
    }

    private static int CompareAddress(TerrainTileAddress left, TerrainTileAddress right)
    {
        int order = ((int)left.Face).CompareTo((int)right.Face);
        if (order == 0)
            order = left.Level.CompareTo(right.Level);
        if (order == 0)
            order = left.Y.CompareTo(right.Y);
        return order == 0 ? left.X.CompareTo(right.X) : order;
    }
}
