using NUnit.Framework;
using Terraforge.App;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.Tests
{
    /// <summary>T5.1 reel timeline (PLAN.md §11.7): segment mapping, loop continuity, value ranges.</summary>
    public class ReelTests
    {
        const float Y0 = 40f, P0 = 35f, D0 = 30000f;

        static void P(int f, out float y, out float p, out float d) =>
            ReelTimeline.Pose(ReelTimeline.U(f), Y0, P0, D0, out y, out p, out d);

        [Test]
        public void R1_Segments_LocalFrames_AndModeOrder()
        {
            int[][] seg = { new[] { 0, 0 }, new[] { 74, 0 }, new[] { 75, 1 }, new[] { 149, 1 }, new[] { 150, 2 }, new[] { 225, 3 }, new[] { 299, 3 }, new[] { 300, 0 }, new[] { -1, 3 } };
            foreach (int[] c in seg) Assert.AreEqual(c[1], ReelTimeline.Segment(c[0]), $"Segment({c[0]})");
            Assert.AreEqual(74, ReelTimeline.LocalFrame(74));
            Assert.AreEqual(0, ReelTimeline.LocalFrame(75));
            Assert.AreEqual(0f, ReelTimeline.U(300), 0f);
            CollectionAssert.AreEqual(
                new[] { TfRenderMode.Elevation, TfRenderMode.Slope, TfRenderMode.Aspect, TfRenderMode.Contours },
                ReelTimeline.Modes);
        }

        [Test]
        public void R2_LoopSeam_StepEqualsRegularStep_InMagnitude()
        {
            P(299, out float y299, out float p299, out float d299);
            P(0, out float y0, out float p0, out float d0);
            P(1, out float y1, out float p1, out float d1);
            AssertSameStep(System.Math.Abs(y0 - y299), System.Math.Abs(y1 - y0), "yaw");
            AssertSameStep(System.Math.Abs(p0 - p299), System.Math.Abs(p1 - p0), "pitch");
            AssertSameStep(System.Math.Abs(d0 - d299), System.Math.Abs(d1 - d0), "dist");
        }

        static void AssertSameStep(double seam, double regular, string what)
        {
            double tol = System.Math.Max(0.01, 0.02 * regular);
            Assert.AreEqual(regular, seam, tol, $"{what}: seam step {seam} vs regular step {regular}");
        }

        [Test]
        public void R3_Ranges_OverAllFrames()
        {
            const float eps = 1e-3f;
            for (int f = 0; f < ReelTimeline.Frames; f++)
            {
                P(f, out float y, out float p, out float d);
                Assert.LessOrEqual(System.Math.Abs(y - Y0), 12f + eps, $"yaw f={f}");
                Assert.That(p, Is.InRange(32f - eps, 38f + eps), $"pitch f={f}");
                Assert.That(d, Is.InRange(28200f - eps, 31800f + eps), $"dist f={f}");
                float c = ReelTimeline.Cursor(ReelTimeline.U(f));
                Assert.That(c, Is.InRange(0.1f - 1e-6f, 0.9f + 1e-6f), $"cursor f={f}");
            }
            Assert.AreEqual(0.1f, ReelTimeline.Cursor(0f), 1e-6f);
            Assert.AreEqual(0.9f, ReelTimeline.Cursor(0.5f), 1e-6f);
        }
    }
}
