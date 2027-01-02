using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SpaceStuff;

public sealed class TerrainRenderSelectorTests
{
    private const ulong BodyId = 21;
    private const ulong GenerationVersion = 4;
    private static readonly TerrainTileAddress Top = Address(TerrainCubeFace.Top, 0);
    private static readonly TerrainTileAddress[] TopChildren =
    {
        Address(TerrainCubeFace.Top, 1, 0, 0),
        Address(TerrainCubeFace.Top, 1, 1, 0),
        Address(TerrainCubeFace.Top, 1, 0, 1),
        Address(TerrainCubeFace.Top, 1, 1, 1)
    };

    [Test]
    public void PendingChildrenKeepTheReadyParentVisible()
    {
        // Arrange
        var source = new TileSource();
        source.Readiness[TopChildren[0]] = TerrainRenderReadiness.Ready;
        source.Readiness[TopChildren[1]] = TerrainRenderReadiness.Pending;
        var selector = CreateSelector();

        // Act
        selector.Select(source, View(50));

        // Assert
        Assert.That(selector.RenderTiles, Is.EqualTo(new[] { Top }));
        Assert.That(selector.RetainedTiles, Is.EqualTo(new[] { Top }));
        Assert.That(selector.BuildRequests, Is.EqualTo(new[] { TopChildren[2], TopChildren[3] }));
    }

    [Test]
    public void AllVisibleChildrenReplaceTheParentTogether()
    {
        // Arrange
        var source = new TileSource();
        source.HiddenTiles.Add(TopChildren[3]);
        foreach (TerrainTileAddress child in TopChildren.Take(3))
            source.Readiness[child] = TerrainRenderReadiness.Ready;
        var selector = CreateSelector();

        // Act
        selector.Select(source, View(50));

        // Assert
        Assert.That(selector.RenderTiles, Is.EqualTo(TopChildren.Take(3)));
        Assert.That(selector.RetainedTiles, Does.Contain(Top));
        Assert.That(selector.BuildRequests, Is.Empty);
    }

    [Test]
    public void DrawCapKeepsTheEntireReadyParent()
    {
        // Arrange
        var source = new TileSource { AllFacesVisible = true, ChildrenReady = true };
        var selector = CreateSelector(maxDrawTiles: 6);

        // Act
        selector.Select(source, View(50));

        // Assert
        Assert.That(selector.RenderTiles.Count, Is.EqualTo(6));
        Assert.That(selector.RenderTiles.All(tile => tile.Level == 0), Is.True);
        Assert.That(selector.BuildRequests, Is.Empty);
    }

    [Test]
    public void QueryCapCannotPublishOrRequestAPartialSplit()
    {
        // Arrange
        var source = new TileSource { ChildrenReady = true };
        var selector = CreateSelector(maxTileQueries: 9);

        // Act
        selector.Select(source, View(50));

        // Assert
        Assert.That(selector.QueryCount, Is.EqualTo(6));
        Assert.That(source.Queries.Count, Is.EqualTo(6));
        Assert.That(selector.RenderTiles, Is.EqualTo(new[] { Top }));
        Assert.That(selector.BuildRequests, Is.Empty);
    }

    [Test]
    public void MissingRootsRequestWorkWithinBudgetAndClaimNoCoverage()
    {
        // Arrange
        var source = new TileSource { AllFacesVisible = true, RootReadiness = TerrainRenderReadiness.Missing };
        var selector = CreateSelector(maxBuildRequests: 2);

        // Act
        selector.Select(source, View(50));

        // Assert
        Assert.That(selector.RenderTiles, Is.Empty);
        Assert.That(selector.RetainedTiles, Is.Empty);
        Assert.That(selector.BuildRequests, Is.EqualTo(new[] { Top, Address(TerrainCubeFace.Bottom, 0) }));
        Assert.That(selector.QueryCount, Is.EqualTo(6));
    }

    [Test]
    public void FixedViewTraceUsesDifferentThresholdsForSplittingAndMerging()
    {
        // Arrange
        var source = new TileSource { ChildrenReady = true };
        var selector = CreateSelector();
        double[] distances = { 50, 125, 200, 125, 50 };

        // Act
        var tilesPerStep = new List<int>();
        foreach (double distance in distances)
        {
            selector.Select(source, View(distance));
            tilesPerStep.Add(selector.RenderTiles.Count);
        }

        // Assert
        Assert.That(tilesPerStep, Is.EqualTo(new[] { 4, 4, 1, 1, 4 }));
    }

    [Test]
    public void ProjectedErrorUsesDistanceToTheBoundingSphere()
    {
        // Arrange
        var source = new TileSource { ChildrenReady = true, BoundsRadiusMeters = 10 };
        var selector = CreateSelector();

        // Act
        selector.Select(source, View(100));

        // Assert
        Assert.That(selector.RenderTiles, Is.EqualTo(TopChildren));
    }

    [Test]
    public void CameraAwaySkipsInvisibleTilesAndReturningReusesReadyTiles()
    {
        // Arrange
        var source = new TileSource { ChildrenReady = true };
        var selector = CreateSelector();

        // Act
        selector.Select(source, View(50));
        TerrainTileAddress[] firstSelection = selector.RenderTiles.ToArray();
        selector.Select(source, View(-50));
        int awayQueries = selector.QueryCount;
        int awayRequests = selector.BuildRequests.Count;
        int awayDraws = selector.RenderTiles.Count;
        selector.Select(source, View(50));

        // Assert
        Assert.That(awayQueries, Is.EqualTo(6));
        Assert.That(awayRequests, Is.Zero);
        Assert.That(awayDraws, Is.Zero);
        Assert.That(firstSelection, Is.EqualTo(TopChildren));
        Assert.That(selector.RenderTiles, Is.EqualTo(firstSelection));
        Assert.That(selector.BuildRequests, Is.Empty);
    }

    [TestCase(false)]
    [TestCase(true)]
    public void QueryAndRequestPriorityIsDeterministic(bool bottomHasHigherError)
    {
        // Arrange
        var source = new TileSource
        {
            AllFacesVisible = true,
            BottomFaceExtraErrorMeters = bottomHasHigherError ? 1 : 0
        };
        var selector = CreateSelector(maxTileQueries: 10, maxBuildRequests: 3);
        TerrainCubeFace preferredFace = bottomHasHigherError ? TerrainCubeFace.Bottom : TerrainCubeFace.Top;
        TerrainTileAddress[] expectedRequests =
        {
            Address(preferredFace, 1, 0, 0),
            Address(preferredFace, 1, 1, 0),
            Address(preferredFace, 1, 0, 1)
        };

        // Act
        selector.Select(source, View(50));
        TerrainTileAddress[] firstRequests = selector.BuildRequests.ToArray();
        selector.Select(source, View(50));

        // Assert
        Assert.That(selector.QueryCount, Is.EqualTo(10));
        Assert.That(firstRequests, Is.EqualTo(expectedRequests));
        Assert.That(selector.BuildRequests, Is.EqualTo(firstRequests));
    }

    private static TerrainRenderSelector CreateSelector(int maxDrawTiles = 12, int maxTileQueries = 30, int maxBuildRequests = 4) =>
        new TerrainRenderSelector(BodyId, GenerationVersion, maxLevel: 1, maxDrawTiles, maxTileQueries,
            maxBuildRequests, splitPixels: 10, mergePixels: 6);

    private static TerrainRenderView View(double cameraDistanceMeters) =>
        new TerrainRenderView(Vector3d.forward * cameraDistanceMeters, focalLengthPixels: 1000);

    private static TerrainTileAddress Address(TerrainCubeFace face, int level, int x = 0, int y = 0) =>
        new TerrainTileAddress(BodyId, face, level, x, y);

    private sealed class TileSource : ITerrainRenderTileSource
    {
        public readonly List<TerrainTileAddress> Queries = new List<TerrainTileAddress>();
        public readonly HashSet<TerrainTileAddress> HiddenTiles = new HashSet<TerrainTileAddress>();
        public readonly Dictionary<TerrainTileAddress, TerrainRenderReadiness> Readiness =
            new Dictionary<TerrainTileAddress, TerrainRenderReadiness>();
        public bool AllFacesVisible { get; set; }
        public bool ChildrenReady { get; set; }
        public double BoundsRadiusMeters { get; set; }
        public double BottomFaceExtraErrorMeters { get; set; }
        public TerrainRenderReadiness RootReadiness { get; set; } = TerrainRenderReadiness.Ready;

        public TerrainRenderTile GetTile(TerrainTileAddress address, ulong generationVersion, in TerrainRenderView view)
        {
            Assert.That(generationVersion, Is.EqualTo(GenerationVersion));
            Queries.Add(address);
            if (view.CameraPositionBodyFixedMeters.z < 0 || HiddenTiles.Contains(address)
                || (!AllFacesVisible && address.Face != TerrainCubeFace.Top))
                return default;

            if (!Readiness.TryGetValue(address, out TerrainRenderReadiness state))
                state = address.Level == 0 ? RootReadiness
                    : ChildrenReady ? TerrainRenderReadiness.Ready : TerrainRenderReadiness.Missing;

            double errorMeters = address.Face == TerrainCubeFace.Bottom ? 1 + BottomFaceExtraErrorMeters : 1;
            return new TerrainRenderTile(state, Vector3d.zero, BoundsRadiusMeters, errorMeters);
        }
    }
}
