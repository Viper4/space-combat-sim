using NUnit.Framework;
using SpaceStuff;
using Unity.PerformanceTesting;
using UnityEditor;
using UnityEngine;

namespace Redshift.Tests.EditMode
{
    public sealed class ScaledSpaceTests
    {
        private GameObject _testObject;

        [TearDown]
        public void TearDown()
        {
            if (_testObject != null)
            {
                Object.DestroyImmediate(_testObject);
            }
        }

        [TestCase(false, 1f)]
        [TestCase(true, 64f)]
        public void PointConversionsPreserveLocalOffsetsAtLargeCoordinates(bool inScaledSpace, float scale)
        {
            var offset = new Vector3(8f, -16f, 24f);
            ScaledTransform transform = CreateScaledTransform(inScaledSpace, scale);
            Vector3d realPoint = transform.realPosition + offset.ToVector3d();
            Vector3 expectedRenderPoint = transform.transform.position + (offset / scale);

            Assert.That(transform.TransformRealPoint(realPoint), Is.EqualTo(expectedRenderPoint));
            Assert.That(transform.TransformRenderPoint(expectedRenderPoint), Is.EqualTo(realPoint));
        }

        [TestCase(0.0)]
        [TestCase(-1.0)]
        [TestCase(double.PositiveInfinity)]
        [TestCase(double.NaN)]
        public void InvalidScaleFactorLeavesTheLastValidScaleInUse(double invalidScale)
        {
            ScaledTransform transform = CreateScaledTransform(true, 64.0);
            transform.SetScaleFactor(invalidScale);

            Assert.That(transform.GetScaleFactor(), Is.EqualTo(64.0));
        }

        [Test]
        public void NonFiniteRealPositionLeavesTheLastValidPositionInUse()
        {
            ScaledTransform transform = CreateScaledTransform(false, 1.0);
            Vector3d original = transform.realPosition;

            transform.realPosition = new Vector3d(1.0, double.NaN, 3.0);

            Assert.That(transform.realPosition, Is.EqualTo(original));
        }

        [Test]
        public void RigidbodyVelocityRejectsNonFiniteValuesAndClampsHugeFiniteValues()
        {
            var testObject = CreateTransientObject(typeof(ScaledRigidbody));
            var body = testObject.GetComponent<ScaledRigidbody>();
            var original = new Vector3d(3.0, -4.0, 0.0);
            body.velocity = original;

            body.velocity = new Vector3d(double.PositiveInfinity, 0.0, 0.0);

            Assert.That(body.velocity, Is.EqualTo(original));

            body.velocity = new Vector3d(3e300, -4e300, 0.0);

            double speedLimit = ScaledSpacePhysics.SpeedOfLight;
            Assert.That(body.velocity.magnitude, Is.LessThan(speedLimit));
            Assert.That(body.velocity.magnitude, Is.EqualTo(speedLimit).Within(0.001));
            Assert.That(body.velocity.normalized.x, Is.EqualTo(0.6).Within(1e-12));
            Assert.That(body.velocity.normalized.y, Is.EqualTo(-0.8).Within(1e-12));
        }

        [TestCase(100.0, 10.0, 0.0, 10.0)]
        [TestCase(100.0, 0.0, 2.0, 10.0)]
        [TestCase(100.0, 10.0, -1.0, -1.0)]
        public void ArrivalTimeMatchesAnalyticResult(double distance, double closingSpeed, double closingAcceleration, double expected)
        {
            double time = SpaceMath.CalculateArrivalTime(distance, closingSpeed, closingAcceleration);

            Assert.That(time, Is.EqualTo(expected).Within(1e-10));
        }

        [TestCase(100.0, 20.0, 40.0, 5.0)]
        [TestCase(100.0, -20.0, 30.0, 2.0)]
        [TestCase(100.0, 40.0, 20.0, -1.0)]
        public void ProjectileInterceptAccountsForTargetVelocity(double distance, double targetVelocity, double projectileSpeed, double expected)
        {
            double time = SpaceMath.CalculateProjectileTime(
                new Vector3d(distance, 0.0, 0.0),
                new Vector3d(targetVelocity, 0.0, 0.0),
                Vector3d.zero,
                projectileSpeed);

            Assert.That(time, Is.EqualTo(expected).Within(1e-10));
        }

        [Test, Performance]
        public void RenderAndRealPointConversionThroughput()
        {
            const int pointsPerBatch = 1024;
            ScaledTransform transform = CreateScaledTransform(true, 64.0);
            Vector3d origin = transform.realPosition;
            Vector3d result = default;
            var group = new SampleGroup("Scaled point round trips (1,024 per batch)", SampleUnit.Millisecond);

            Measure.Method(() =>
            {
                for (int i = 0; i < pointsPerBatch; i++)
                {
                    Vector3d point = origin + new Vector3d(i, -i, 0.0);
                    result = transform.TransformRenderPoint(transform.TransformRealPoint(point));
                }
            })
                .SampleGroup(group)
                .WarmupCount(5)
                .MeasurementCount(15)
                .Run();

            Assert.That(result, Is.EqualTo(origin + new Vector3d(pointsPerBatch - 1, 1 - pointsPerBatch, 0.0)));
        }

        private ScaledTransform CreateScaledTransform(bool inScaledSpace, double scale)
        {
            GameObject testObject = CreateTransientObject(typeof(ScaledTransform));
            var transform = testObject.GetComponent<ScaledTransform>();
            transform.transform.position = new Vector3(16f, -32f, 64f);
            transform.realPosition = new Vector3d(4e12, -2e12, 1e12);
            transform.inScaledSpace = inScaledSpace;
            transform.SetScaleFactor(scale);
            return transform;
        }

        private GameObject CreateTransientObject(System.Type componentType)
        {
            _testObject = EditorUtility.CreateGameObjectWithHideFlags(
                "Scaled Space Test",
                HideFlags.HideAndDontSave,
                componentType);
            return _testObject;
        }
    }
}
