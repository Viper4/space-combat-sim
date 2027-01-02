using System;

public interface ITerrainSweepClearance
{
    /// <summary>
    /// Bounds the signed hull clearance in meters along one fixed-step trajectory.
    /// The lower bound covers the whole closed interval. The upper bound applies at
    /// its end, where zero counts as contact. Both bounds use the same hull, terrain,
    /// and moving body trajectory over step fractions in [0, 1]. A non-finite bound is unavailable.
    /// </summary>
    (double LowerBoundMeters, double EndUpperBoundMeters) GetBounds(double startFraction, double endFraction);
}

public enum TerrainSweepOutcome
{
    Unresolved,
    Clear,
    Hit
}

public readonly struct TerrainSweepResult
{
    public TerrainSweepOutcome Outcome { get; }

    /// <summary>Inclusive end of the proven clear prefix, if any.</summary>
    public double? ClearThroughFraction { get; }

    /// <summary>Confirmed contact at this fraction, within the selected interval width of first contact.</summary>
    public double? HitFraction { get; }

    internal TerrainSweepResult(TerrainSweepOutcome outcome, double? clearThroughFraction, double? hitFraction)
    {
        Outcome = outcome;
        ClearThroughFraction = clearThroughFraction;
        HitFraction = hitFraction;
    }
}

public static class TerrainSweep
{
    /// <summary>
    /// Visits earlier intervals first. An unresolved interval stops the search even
    /// if a later endpoint overlaps. The query budget includes the initial pose.
    /// </summary>
    public static TerrainSweepResult Query(ITerrainSweepClearance clearance, int maxQueries, int maxSubdivisionDepth)
    {
        if (clearance is null)
            throw new ArgumentNullException(nameof(clearance));
        if (maxQueries < 1)
            throw new ArgumentOutOfRangeException(nameof(maxQueries));
        if (maxSubdivisionDepth is < 0 or > 52)
            throw new ArgumentOutOfRangeException(nameof(maxSubdivisionDepth));

        int remainingQueries = maxQueries - 1;
        double? clearThroughFraction = null;
        double? hitFraction = null;

        var (initialLower, initialUpper) = clearance.GetBounds(0.0, 0.0);
        if (!BoundsAreConsistent(initialLower, initialUpper))
            return default;
        if (double.IsFinite(initialUpper) && initialUpper <= 0.0)
            return new TerrainSweepResult(TerrainSweepOutcome.Hit, null, 0.0);
        if (double.IsFinite(initialLower) && initialLower > 0.0)
            clearThroughFraction = 0.0;

        TerrainSweepOutcome outcome = Visit(0.0, 1.0, maxSubdivisionDepth);
        return new TerrainSweepResult(outcome, clearThroughFraction, hitFraction);

        TerrainSweepOutcome Visit(double startFraction, double endFraction, int remainingDepth)
        {
            if (remainingQueries == 0)
                return TerrainSweepOutcome.Unresolved;

            remainingQueries--;
            var (lower, endUpper) = clearance.GetBounds(startFraction, endFraction);
            if (!BoundsAreConsistent(lower, endUpper))
                return TerrainSweepOutcome.Unresolved;
            if (double.IsFinite(lower) && lower > 0.0)
            {
                clearThroughFraction = endFraction;
                return TerrainSweepOutcome.Clear;
            }

            if (remainingDepth == 0)
            {
                if (!double.IsFinite(endUpper) || endUpper > 0.0)
                    return TerrainSweepOutcome.Unresolved;

                hitFraction = endFraction;
                return TerrainSweepOutcome.Hit;
            }

            double midpoint = (startFraction + endFraction) * 0.5;
            TerrainSweepOutcome earlier = Visit(startFraction, midpoint, remainingDepth - 1);
            if (earlier != TerrainSweepOutcome.Clear)
                return earlier;

            return Visit(midpoint, endFraction, remainingDepth - 1);
        }
    }

    private static bool BoundsAreConsistent(double lowerBound, double endUpperBound)
    {
        return !double.IsFinite(lowerBound) || !double.IsFinite(endUpperBound) || lowerBound <= endUpperBound;
    }
}
