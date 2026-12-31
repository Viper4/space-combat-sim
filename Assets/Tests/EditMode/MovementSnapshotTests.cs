using NUnit.Framework;
using SpaceStuff;
using UnityEngine;

namespace Redshift.Tests.EditMode
{
    public sealed class MovementSnapshotTests
    {
        [TestCase(1u, 0u, true)]
        [TestCase(9u, 9u, false)]
        [TestCase(8u, 9u, false)]
        [TestCase(0u, uint.MaxValue, true)]
        [TestCase(uint.MaxValue, 0u, false)]
        public void SequenceRejectsStaleOrDuplicateReportsAcrossWrap(uint candidate, uint previous, bool isNewer)
        {
            Assert.That(NetworkScaledObject.IsNewerTick(candidate, previous), Is.EqualTo(isNewer));
        }

        [Test]
        public void SnapshotRequiresFiniteValuesNormalizedRotationAndUnchangedScale()
        {
            NetworkScaledObject.StateSnapshot spawn = new()
            {
                RealPosition = new Vector3d(1e12, -1e11, 0d),
                RealScale = Vector3d.one,
                Rotation = Quaternion.identity
            };
            NetworkScaledObject.StateSnapshot report = spawn;
            report.Velocity = new Vector3(0f, 0f, 20f);
            Assert.That(NetworkScaledObject.HasValidSnapshotValues(spawn, report), Is.True);

            report.RealPosition.x = double.NaN;
            Assert.That(NetworkScaledObject.HasValidSnapshotValues(spawn, report), Is.False);
            report = spawn;
            report.RealScale.x = 2d;
            Assert.That(NetworkScaledObject.HasValidSnapshotValues(spawn, report), Is.False);
            report = spawn;
            report.Rotation = new Quaternion(0f, 0f, 0f, 0f);
            Assert.That(NetworkScaledObject.HasValidSnapshotValues(spawn, report), Is.False);
            report = spawn;
            report.Velocity.x = ScaledSpacePhysics.SpeedOfLight;
            Assert.That(NetworkScaledObject.HasValidSnapshotValues(spawn, report), Is.False);
            report = spawn;
            report.AngularVelocity.y = float.PositiveInfinity;
            Assert.That(NetworkScaledObject.HasValidSnapshotValues(spawn, report), Is.False);
        }
    }
}
