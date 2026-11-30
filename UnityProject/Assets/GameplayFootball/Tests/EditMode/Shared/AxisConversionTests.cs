using GameplayFootball.Blunted;
using GameplayFootball.Utils;
using NUnit.Framework;
using Vector3 = GameplayFootball.Blunted.Vector3;
using Quaternion = GameplayFootball.Blunted.Quaternion;

namespace GameplayFootball.Tests
{
    public class AxisConversionTests
    {
        [Test]
        public void RotationConversionCommutesWithVectorConversion()
        {
            var rng = new MersenneTwister19937(777);
            for (int n = 0; n < 2000; n++)
            {
                Quaternion q = new Quaternion(rng.NextUniformReal01() * 2 - 1, rng.NextUniformReal01() * 2 - 1,
                                              rng.NextUniformReal01() * 2 - 1, rng.NextUniformReal01() * 2 - 1).GetNormalized();
                Vector3 v = new Vector3(rng.NextUniformReal01() * 20 - 10, rng.NextUniformReal01() * 20 - 10, rng.NextUniformReal01() * 20 - 10);

                // Quaternion * Vector3 uses the standard Hamilton formula, identical to UnityEngine.Quaternion * Vector3.
                Vector3 expected = AxisConversion.ToUnityAxes(q * v);
                Vector3 actual = AxisConversion.ToUnityAxes(q) * AxisConversion.ToUnityAxes(v);

                Assert.AreEqual(expected.x, actual.x, 1e-4f);
                Assert.AreEqual(expected.y, actual.y, 1e-4f);
                Assert.AreEqual(expected.z, actual.z, 1e-4f);
            }
        }

        [Test]
        public void UpAxisMapsToUnityUp()
        {
            Vector3 up = AxisConversion.ToUnityAxes(new Vector3(0, 0, 1));
            Assert.AreEqual(new Vector3(0, 1, 0), up);
        }

        [Test]
        public void FixedStepClockRunsAt100Hz()
        {
            var clock = new FixedStepClock();
            int total = 0;
            for (int i = 0; i < 60; i++) total += clock.Advance(1.0 / 60.0); // one second at 60 fps
            Assert.That(total, Is.InRange(99, 100));
            Assert.That(clock.Alpha, Is.InRange(0f, 1f));
        }
    }
}
