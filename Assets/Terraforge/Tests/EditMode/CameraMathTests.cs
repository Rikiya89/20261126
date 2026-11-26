using System.Linq;
using NUnit.Framework;
using Terraforge.Editor;
using Terraforge.Interaction;
using Terraforge.Terrain;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Terraforge.Tests
{
    /// <summary>T1.6: pure camera maths (pitch clamp, matched ortho size, blend invariance) and the §6 input asset.</summary>
    public class CameraMathTests
    {
        const float Fov = 45f;

        // ---- required checks ---------------------------------------------------------------------

        [TestCase(-30f, CameraMath.MinPitch)]
        [TestCase(0f, CameraMath.MinPitch)]
        [TestCase(4.99f, CameraMath.MinPitch)]
        [TestCase(5f, 5f)]
        [TestCase(32.4f, 32.4f)]
        [TestCase(90f, 90f)]
        [TestCase(90.01f, CameraMath.MaxPitch)]
        [TestCase(135f, CameraMath.MaxPitch)]
        public void T1_6_PitchClamp(float input, float expected) =>
            Assert.AreEqual(expected, CameraMath.ClampPitch(input), 1e-6f);

        [TestCase(1000f, 45f, 414.213562f)]
        [TestCase(1000f, 90f, 1000f)]
        [TestCase(30793.67f, 45f, 12755.26f)]
        public void T1_6_MatchedOrthoSize_IsHalfHeightAtFocusDistance(float d, float fov, float expected)
        {
            float size = CameraMath.MatchedOrthoSize(d, fov);
            Assert.AreEqual(expected, size, expected * 1e-5f);
            Assert.AreEqual(d, CameraMath.DistanceForOrthoSize(size, fov), d * 1e-5f, "inverse");
        }

        [Test]
        public void T1_6_MatchedOrtho_FocusPlaneProjectsIdentically_ForEveryBlend()
        {
            const float d = 12000f, aspect = 16f / 9f, near = 10f, far = 200000f;
            float size = CameraMath.MatchedOrthoSize(d, Fov);
            Matrix4x4 persp = Matrix4x4.Perspective(Fov, aspect, near, far);
            Matrix4x4 ortho = Matrix4x4.Ortho(-size * aspect, size * aspect, -size, size, near, far);

            var pts = new[] { new Vector3(0f, 0f, -d), new Vector3(3000f, -1500f, -d), new Vector3(-size * aspect, size, -d) };
            foreach (Vector3 v in pts)
            {
                Vector2 reference = Ndc(persp, v);
                foreach (float w in new[] { 0f, 0.1f, 0.5f, 0.77f, 1f })
                {
                    Vector2 got = Ndc(CameraMath.BlendProjection(persp, ortho, w), v);
                    Assert.AreEqual(reference.x, got.x, 1e-5f, $"x at w={w} v={v}");
                    Assert.AreEqual(reference.y, got.y, 1e-5f, $"y at w={w} v={v}");
                }
            }
            // Off the focus plane the two projections must differ, otherwise the check above is vacuous.
            var off = new Vector3(3000f, -1500f, -2f * d);
            Assert.Greater(Mathf.Abs(Ndc(persp, off).x - Ndc(ortho, off).x), 0.05f);
        }

        [Test]
        public void T1_6_LodDistance_OfMatchedOrthoCamera_EqualsFocusDistance()
        {
            var go = new GameObject("tf-test-cam") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var cam = go.AddComponent<Camera>();
                cam.fieldOfView = Fov;
                cam.orthographic = true;
                cam.orthographicSize = CameraMath.MatchedOrthoSize(25000f, Fov);
                Assert.AreEqual(25000f, TerrainRenderer.LodDistance(cam, new Bounds(Vector3.zero, Vector3.one)), 0.5f);
            }
            finally { Object.DestroyImmediate(go); }
        }

        // ---- orientation / pose --------------------------------------------------------------------

        [Test]
        public void T1_6_TopView_LooksDown_NorthUp()
        {
            Quaternion q = CameraMath.Orientation(0f, CameraMath.MaxPitch);
            AssertVec(Vector3.down, q * Vector3.forward, 1e-5f, "forward");
            AssertVec(Vector3.forward, q * Vector3.up, 1e-5f, "screen up = +Z north");
            AssertVec(Vector3.right, q * Vector3.right, 1e-5f, "screen right = +X east");
        }

        [Test]
        public void T1_6_Yaw90_LooksEast()
        {
            Vector3 f = CameraMath.Orientation(90f, 0f) * Vector3.forward;
            AssertVec(Vector3.right, f, 1e-5f, "yaw 90 → +X");
        }

        [Test]
        public void T1_6_FromPose_RoundTripsSceneHomePose()
        {
            Vector3 pos = SceneBuilder.InitialCameraPosition, focus = SceneBuilder.InitialCameraTarget;
            CameraMath.FromPose(pos, focus, out float yaw, out float pitch, out float dist);
            Assert.AreEqual(0f, yaw, 1e-4f);
            Assert.AreEqual(Mathf.Atan2(16500f, 26000f) * Mathf.Rad2Deg, pitch, 1e-3f);
            Assert.AreEqual(Mathf.Sqrt(16500f * 16500f + 26000f * 26000f), dist, 0.05f);
            AssertVec(pos, CameraMath.CameraPosition(focus, yaw, pitch, dist), 0.05f, "position");
        }

        [TestCase(0f)] [TestCase(37f)] [TestCase(180f)] [TestCase(291.5f)]
        public void T1_6_GroundAxes_MatchCameraAxesProjected(float yaw)
        {
            CameraMath.GroundAxes(yaw, out Vector3 right, out Vector3 forward);
            Quaternion q = CameraMath.Orientation(yaw, 40f);
            AssertVec(q * Vector3.right, right, 1e-5f, "right");
            Vector3 f = q * Vector3.forward; f.y = 0f;
            AssertVec(f.normalized, forward, 1e-5f, "forward");
        }

        [Test]
        public void T1_6_EaseInOutCubic_EndpointsMidpointMonotonic()
        {
            Assert.AreEqual(0f, CameraMath.EaseInOutCubic(0f));
            Assert.AreEqual(1f, CameraMath.EaseInOutCubic(1f));
            Assert.AreEqual(0.5f, CameraMath.EaseInOutCubic(0.5f), 1e-6f);
            float prev = 0f;
            for (int i = 1; i <= 100; i++)
            {
                float e = CameraMath.EaseInOutCubic(i / 100f);
                Assert.GreaterOrEqual(e, prev);
                prev = e;
            }
        }

        // ---- §6 input map asset --------------------------------------------------------------------

        [TestCase("Point", "<Pointer>/position")]
        [TestCase("Look", "<Pointer>/delta")]
        [TestCase("Primary", "<Mouse>/leftButton")]
        [TestCase("Pan", "<Mouse>/rightButton")]
        [TestCase("Pan", "<Mouse>/middleButton")]
        [TestCase("Zoom", "<Mouse>/scroll/y")]
        [TestCase("Shift", "<Keyboard>/shift")]
        [TestCase("ToggleProjection", "<Keyboard>/o")]
        [TestCase("ResetCamera", "<Keyboard>/r")]
        [TestCase("FocusSelection", "<Keyboard>/f")]
        [TestCase("TopView", "<Keyboard>/t")]
        [TestCase("Presentation", "<Keyboard>/p")]
        [TestCase("Fullscreen", "<Keyboard>/f11")]
        public void T1_6_InputActions_HaveSection6Bindings(string action, string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<InputActionAsset>(SceneBuilder.InputActionsPath);
            Assert.IsNotNull(asset, SceneBuilder.InputActionsPath);
            InputAction a = asset.FindActionMap(CameraRig.ActionMapName, true).FindAction(action, true);
            Assert.IsTrue(a.bindings.Any(b => b.path == path), $"{action} lacks {path}");
        }

        // ---- ZoomAbout contract (user contribution) ------------------------------------------------

        static readonly Vector3 F0 = new Vector3(100f, 1500f, 200f);
        static readonly Vector3 Pivot = new Vector3(2500f, 1200f, 3000f);
        const float Yaw0 = 30f, Pitch0 = 40f;

        [TestCase(10000f, 0.85f)]
        [TestCase(10000f, 1f / 0.85f)]
        [TestCase(10000f, 0.3f)]
        [TestCase(250f, 0.5f)]       // clamps at MinDistance
        [TestCase(100000f, 1.6f)]    // clamps at MaxDistance
        public void ZoomAbout_PivotStaysOnSameViewRay_Perspective(float d, float factor)
        {
            Vector3 cam0 = CameraMath.CameraPosition(F0, Yaw0, Pitch0, d);
            CameraMath.ZoomAbout(F0, d, Pivot, factor, out Vector3 f1, out float d1);
            Vector3 cam1 = CameraMath.CameraPosition(f1, Yaw0, Pitch0, d1);
            AssertVec((Pivot - cam0).normalized, (Pivot - cam1).normalized, 1e-4f, "pivot direction from camera");
        }

        [TestCase(10000f, 0.85f)]
        [TestCase(250f, 0.5f)]
        [TestCase(100000f, 1.6f)]
        public void ZoomAbout_PivotKeepsScreenPosition_Orthographic(float d, float factor)
        {
            Quaternion q = CameraMath.Orientation(Yaw0, Pitch0);
            CameraMath.ZoomAbout(F0, d, Pivot, factor, out Vector3 f1, out float d1);
            Vector2 s0 = OrthoScreen(q, F0, d, Pivot), s1 = OrthoScreen(q, f1, d1, Pivot);
            Assert.AreEqual(s0.x, s1.x, 1e-4f, "x");
            Assert.AreEqual(s0.y, s1.y, 1e-4f, "y");
        }

        [TestCase(10000f, 0.85f, 8500f)]
        [TestCase(10000f, 2f, 20000f)]
        [TestCase(250f, 0.5f, CameraMath.MinDistance)]
        [TestCase(100000f, 1.6f, CameraMath.MaxDistance)]
        public void ZoomAbout_DistanceScalesAndClamps(float d, float factor, float expected)
        {
            CameraMath.ZoomAbout(F0, d, Pivot, factor, out _, out float d1);
            Assert.AreEqual(expected, d1, expected * 1e-5f);
        }

        [Test]
        public void ZoomAbout_PivotAtFocus_OnlyDistanceChanges()
        {
            CameraMath.ZoomAbout(F0, 10000f, F0, 0.5f, out Vector3 f1, out float d1);
            AssertVec(F0, f1, 1e-3f, "focus");
            Assert.AreEqual(5000f, d1, 1e-2f);
        }

        [Test]
        public void ZoomAbout_AlreadyAtLimit_IsNoOp()
        {
            CameraMath.ZoomAbout(F0, CameraMath.MinDistance, Pivot, 0.5f, out Vector3 f1, out float d1);
            AssertVec(F0, f1, 1e-3f, "focus must not slide when the distance cannot change");
            Assert.AreEqual(CameraMath.MinDistance, d1, 1e-3f);
        }

        // ---- helpers -------------------------------------------------------------------------------

        static Vector2 Ndc(Matrix4x4 m, Vector3 view)
        {
            Vector4 c = m * new Vector4(view.x, view.y, view.z, 1f);
            return new Vector2(c.x / c.w, c.y / c.w);
        }

        /// <summary>Normalised ortho screen coords: offset from the camera axis in units of the matched half-height.</summary>
        static Vector2 OrthoScreen(Quaternion q, Vector3 focus, float d, Vector3 p)
        {
            float size = CameraMath.MatchedOrthoSize(d, Fov);
            Vector3 rel = p - focus;
            return new Vector2(Vector3.Dot(rel, q * Vector3.right), Vector3.Dot(rel, q * Vector3.up)) / size;
        }

        static void AssertVec(Vector3 expected, Vector3 actual, float tol, string what)
        {
            Assert.AreEqual(expected.x, actual.x, tol, $"{what}.x");
            Assert.AreEqual(expected.y, actual.y, tol, $"{what}.y");
            Assert.AreEqual(expected.z, actual.z, tol, $"{what}.z");
        }
    }
}
