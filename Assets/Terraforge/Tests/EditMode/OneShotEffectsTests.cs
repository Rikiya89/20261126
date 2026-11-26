using NUnit.Framework;
using Terraforge.Rendering;
using UnityEngine;

namespace Terraforge.Tests
{
    /// <summary>T3.2 / T3.3 timing: each effect plays once and rests (no looping ambient animation).</summary>
    public class OneShotEffectsTests
    {
        [Test]
        public void T3_2_Scan_ExpandsOnce_ThenHidden()
        {
            Assert.AreEqual(0f, OneShotEffects.ScanRadius01(0f), 1e-6f);
            Assert.AreEqual(1f, OneShotEffects.ScanRadius01(1f), 1e-6f);
            float prev = -1f;
            for (int i = 0; i <= 100; i++)
            {
                float r = OneShotEffects.ScanRadius01(i / 100f);
                Assert.GreaterOrEqual(r, prev, "radius is monotonic");
                prev = r;
            }
            Assert.AreEqual(1f, OneShotEffects.ScanAlpha(0.5f));
            Assert.AreEqual(0f, OneShotEffects.ScanAlpha(1f), "idle after one play");
            Assert.AreEqual(0f, OneShotEffects.ScanAlpha(3.7f), "never restarts by itself");
        }

        [Test]
        public void T3_3_Pulse_Once_ThenSolid()
        {
            Assert.AreEqual(0f, OneShotEffects.Pulse(0f));
            Assert.Greater(OneShotEffects.Pulse(0.5f), 0.5f);
            Assert.AreEqual(0f, OneShotEffects.Pulse(1f), "solid colour after the pulse");
            Assert.AreEqual(0f, OneShotEffects.Pulse(2.5f));
        }

        [Test]
        public void T3_2_CoverRadius_ReachesFarthestSectorCorner()
        {
            var rect = new Vector4(0f, 0f, 1000f, 1000f);
            Assert.AreEqual(Mathf.Sqrt(2f) * 1000f, OneShotEffects.CoverRadius(new Vector2(0f, 0f), rect), 1e-2f);
            Assert.AreEqual(Mathf.Sqrt(2f) * 500f, OneShotEffects.CoverRadius(new Vector2(500f, 500f), rect), 1e-2f);
            Assert.AreEqual(Mathf.Sqrt(900f * 900f + 700f * 700f), OneShotEffects.CoverRadius(new Vector2(100f, 300f), rect), 1e-2f);
        }
    }
}
