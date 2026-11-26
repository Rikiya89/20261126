using NUnit.Framework;
using Terraforge.App;
using Terraforge.Interaction;
using UnityEngine;

namespace Terraforge.Tests
{
    /// <summary>T3.7 presentation path: periodic, continuous, within the rig's pitch and distance limits.</summary>
    public class PresentationTests
    {
        [Test]
        public void T3_7_Path_PeriodicContinuousAndClamped()
        {
            var p = new PresentationPath(new Vector3(100f, 1500f, -200f), startYaw: 350f);
            p.Sample(0f, out float y0, out float pi0, out float d0);
            p.Sample(PresentationPath.PeriodSeconds, out float y1, out float pi1, out float d1);
            Assert.AreEqual(Mathf.Repeat(350f, 360f), y0, 1e-3f, "starts at the current yaw");
            Assert.AreEqual(0f, Mathf.DeltaAngle(y0, y1), 1e-2f, "periodic yaw");
            Assert.AreEqual(pi0, pi1, 1e-3f);
            Assert.AreEqual(d0, d1, 1e-1f);
            float prevYaw = y0, prevPitch = pi0, prevDist = d0;
            for (float t = 0.05f; t <= 2f * PresentationPath.PeriodSeconds; t += 0.05f)
            {
                p.Sample(t, out float y, out float pi, out float d);
                Assert.Less(Mathf.Abs(Mathf.DeltaAngle(prevYaw, y)), 0.5f, $"yaw continuous at t={t}");
                Assert.Less(Mathf.Abs(pi - prevPitch), 0.1f, "pitch continuous");
                Assert.Less(Mathf.Abs(d - prevDist), 20f, "distance continuous");
                Assert.AreEqual(pi, CameraMath.ClampPitch(pi), 1e-4f, "pitch within rig clamp");
                Assert.AreEqual(d, CameraMath.ClampDistance(d), 1e-2f, "distance within rig clamp");
                prevYaw = y; prevPitch = pi; prevDist = d;
            }
        }

        [Test]
        public void T3_7_PresentationState_TogglesAndRaisesOnce()
        {
            var s = new AppState();
            int raised = 0;
            s.Changed += c => { if ((c & AppStateChange.Presentation) != 0) raised++; };
            s.SetPresentation(true);
            s.SetPresentation(true);
            s.SetPresentation(false);
            Assert.AreEqual(2, raised);
            Assert.IsFalse(s.Presentation);
        }
    }
}
