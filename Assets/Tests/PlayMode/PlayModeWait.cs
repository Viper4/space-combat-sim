using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;

namespace Redshift.Tests.PlayMode
{
    internal static class PlayModeWait
    {
        internal static IEnumerator Until(Func<bool> condition, string expectation, double seconds = 30.0)
        {
            double deadline = Time.realtimeSinceStartupAsDouble + seconds;
            while (!condition() && Time.realtimeSinceStartupAsDouble < deadline)
            {
                yield return null;
            }

            Assert.That(condition(), Is.True, expectation);
        }
    }
}
