using System;
using NUnit.Framework;
using SpaceStuff;
using UnityEngine;

public sealed class TerrainSweepTests
{
    [Test]
    public void FastSweepFindsMeterScaleRidgeBetweenClearEndpoints()
    {
        // Arrange
        const double sweepMeters = 1_048_576.0;
        const double firstContactMeters = 201_233.5;
        FixtureClearance clearance = CreateRidge(sweepMeters, 201_235.5, 4.0, 2.0, 4.0);

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 64, maxSubdivisionDepth: 20);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Hit));
        Assert.That(result.ClearThroughFraction * sweepMeters, Is.EqualTo(201_233.0));
        Assert.That(result.HitFraction * sweepMeters, Is.InRange(firstContactMeters, firstContactMeters + 1.0));
    }

    [TestCase(2.0, TerrainSweepOutcome.Hit)]
    [TestCase(1.999, TerrainSweepOutcome.Clear)]
    public void GrazingRidgeResolvesFromContactOrPositiveClearance(double heightMeters, TerrainSweepOutcome expected)
    {
        // Arrange
        FixtureClearance clearance = CreateRidge(1_000.0, 500.0, 2.0, 2.0, heightMeters);

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 64, maxSubdivisionDepth: 10);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(expected));
        if (expected == TerrainSweepOutcome.Hit)
        {
            Assert.That(result.HitFraction, Is.EqualTo(0.5));
        }
        else
        {
            Assert.That(result.ClearThroughFraction, Is.EqualTo(1.0));
            Assert.That(result.HitFraction, Is.Null);
        }
    }

    [Test]
    public void InitialHullOverlapReturnsContactWithoutSafePose()
    {
        // Arrange
        FixtureClearance clearance = CreateRidge(100.0, 0.0, 2.0, 1.0, 2.0);

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 1, maxSubdivisionDepth: 10);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Hit));
        Assert.That(result.HitFraction, Is.EqualTo(0.0));
        Assert.That(result.ClearThroughFraction, Is.Null);
    }

    [Test]
    public void EarliestRidgeWinsOverLaterEndpointOverlap()
    {
        // Arrange
        FixtureClearance earlier = CreateRidge(100.0, 25.0, 2.0, 1.0, 2.0);
        FixtureClearance later = CreateRidge(100.0, 100.0, 10.0, 1.0, 3.0);
        FixtureClearance clearance = Combine(earlier, later);

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 64, maxSubdivisionDepth: 10);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Hit));
        Assert.That(result.ClearThroughFraction, Is.LessThan(0.24));
        Assert.That(result.HitFraction, Is.InRange(0.24, 0.24 + (1.0 / 1024.0)));
    }

    [Test]
    public void UnwitnessedGrazingRemainsUnresolvedBeforeLaterOverlap()
    {
        // Arrange
        FixtureClearance grazing = CreateRidge(100.0, 37.5, 1.0, 1.0, 1.0);
        FixtureClearance later = CreateRidge(100.0, 100.0, 10.0, 1.0, 2.0);
        FixtureClearance clearance = Combine(grazing, later);

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 64, maxSubdivisionDepth: 2);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Unresolved));
        Assert.That(result.ClearThroughFraction, Is.EqualTo(0.25));
        Assert.That(result.HitFraction, Is.Null);
    }

    [Test]
    public void ExhaustedBudgetReturnsOnlyVerifiedPrefix()
    {
        // Arrange
        FixtureClearance clearance = CreateRidge(100.0, 100.0, 10.0, 1.0, 2.0);

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 3, maxSubdivisionDepth: 10);

        // Assert
        Assert.That(clearance.QueryCount, Is.EqualTo(3));
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Unresolved));
        Assert.That(result.ClearThroughFraction, Is.EqualTo(0.5));
        Assert.That(result.HitFraction, Is.Null);
    }

    [Test]
    public void NonFiniteBoundsCannotProveInitialSafetyOrContact()
    {
        // Arrange
        FixtureClearance clearance = new((_, _) => (double.PositiveInfinity, double.NegativeInfinity));

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 2, maxSubdivisionDepth: 0);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Unresolved));
        Assert.That(result.ClearThroughFraction, Is.Null);
        Assert.That(result.HitFraction, Is.Null);
    }

    [Test]
    public void FindsContactWithMoundOnTranslatingRotatingBody()
    {
        // Arrange
        const double combinedRadiusMeters = 5.0;
        const double poseErrorMeters = 0.00001;
        double firstContactFraction = Math.Asin((164.0 - 25.0) / 160.0) / Math.PI;
        Vector3d initialCenter = new(120.0, 200.0, 350.0);
        Vector3d stepTranslation = new(8.0, -6.0, 4.0);
        Vector3d initialHullCenter = initialCenter + new Vector3d(0.0, 0.0, 10.0);
        Vector3d bodyFixedMoundCenter = new(8.0, 0.0, 0.0);
        FixtureClearance clearance = new((start, end) =>
        {
            // The centers translate together. The 10 m and 8 m offsets align at mid-step.
            double closest = Math.Clamp(0.5, start, end);
            double minDistance = Math.Sqrt(164.0 - (160.0 * Math.Sin(Math.PI * closest)));
            Vector3d translation = stepTranslation * end;
            double halfAngle = -0.5 * Math.PI * end;
            Quaternion rotation = new(0f, (float)Math.Sin(halfAngle), 0f, (float)Math.Cos(halfAngle));
            BodyFixedPose endPose = new(3, initialCenter + translation, rotation,
                stepTranslation, new Vector3d(0.0, -Math.PI, 0.0));
            Vector3d localHullCenter = endPose.RealToBodyPointMeters(initialHullCenter + translation);
            double endDistance = (localHullCenter - bodyFixedMoundCenter).magnitude;
            return (minDistance - combinedRadiusMeters - poseErrorMeters,
                endDistance - combinedRadiusMeters + poseErrorMeters);
        });

        // Act
        TerrainSweepResult result = TerrainSweep.Query(clearance, maxQueries: 64, maxSubdivisionDepth: 10);

        // Assert
        Assert.That(result.Outcome, Is.EqualTo(TerrainSweepOutcome.Hit));
        Assert.That(result.ClearThroughFraction, Is.LessThan(firstContactFraction));
        Assert.That(result.HitFraction, Is.InRange(firstContactFraction, firstContactFraction + (1.0 / 1024.0)));
    }

    private static FixtureClearance CreateRidge(
        double sweepMeters, double ridgeCenterMeters, double halfWidthMeters, double baseClearanceMeters, double heightMeters)
    {
        return new FixtureClearance((start, end) =>
        {
            double closestMeters = Math.Clamp(ridgeCenterMeters, start * sweepMeters, end * sweepMeters);
            return (ClearanceAt(closestMeters), ClearanceAt(end * sweepMeters));
        });

        double ClearanceAt(double distanceMeters)
        {
            double heightFraction = Math.Max(0.0, 1.0 - (Math.Abs(distanceMeters - ridgeCenterMeters) / halfWidthMeters));
            return baseClearanceMeters - (heightMeters * heightFraction);
        }
    }

    private static FixtureClearance Combine(FixtureClearance first, FixtureClearance second)
    {
        return new FixtureClearance((start, end) =>
        {
            var (firstLower, firstUpper) = first.GetBounds(start, end);
            var (secondLower, secondUpper) = second.GetBounds(start, end);
            return (Math.Min(firstLower, secondLower), Math.Min(firstUpper, secondUpper));
        });
    }

    private sealed class FixtureClearance : ITerrainSweepClearance
    {
        private readonly Func<double, double, (double, double)> _getBounds;

        public int QueryCount { get; private set; }

        public FixtureClearance(Func<double, double, (double, double)> getBounds)
        {
            _getBounds = getBounds;
        }

        public (double LowerBoundMeters, double EndUpperBoundMeters) GetBounds(double startFraction, double endFraction)
        {
            QueryCount++;
            return _getBounds(startFraction, endFraction);
        }
    }
}
