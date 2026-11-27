using Terraforge.Interaction;
using UnityEngine;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.App
{
    /// <summary>
    /// T5.1 reel timeline (PLAN.md §11.3): 300 frames at 30 fps = one 10 s loop, four 75-frame render-mode segments.
    /// Pure maths, no scene dependency, so EditMode tests cover it. Every camera term has an integer number of cycles per loop,
    /// so value and slope at u = 1 equal those at u = 0 and the loop seam is invisible.
    /// </summary>
    public static class ReelTimeline
    {
        public const int Fps = 30;
        public const int Frames = 300;
        public const int SegmentFrames = 75;

        public const float YawSwing = 12f;
        public const float PitchSwing = 3f;
        public const float DistSwing = 0.06f;
        public const float CursorMid = 0.5f;
        public const float CursorSwing = 0.4f;

        public static readonly TfRenderMode[] Modes =
        {
            TfRenderMode.Elevation, TfRenderMode.Slope, TfRenderMode.Aspect, TfRenderMode.Contours,
        };

        static int Wrap(int f) => ((f % Frames) + Frames) % Frames;

        /// <summary>Loop phase in [0, 1). Frame 300 ≡ frame 0.</summary>
        public static float U(int f) => Wrap(f) / (float)Frames;

        /// <summary>Segment index 0..3.</summary>
        public static int Segment(int f) => Wrap(f) / SegmentFrames;

        /// <summary>Frame within its segment, 0..74.</summary>
        public static int LocalFrame(int f) => Wrap(f) % SegmentFrames;

        /// <summary>Profile cursor in [0.1, 0.9]: starts at the western end, sweeps out and back once per loop.</summary>
        public static float Cursor(float u) => CursorMid - CursorSwing * Mathf.Cos(2f * Mathf.PI * u);

        /// <summary>
        /// Camera pose around the rig's home pose (§11.3):
        /// yaw = yaw0 + 12·sin(2πu), pitch = clamp(pitch0 + 3·sin(4πu)), dist = clamp(dist0·(1 + 0.06·cos(2πu))).
        /// Clamp with <see cref="CameraMath.ClampPitch"/> / <see cref="CameraMath.ClampDistance"/>.
        /// </summary>
        public static void Pose(float u, float yaw0, float pitch0, float dist0, out float yaw, out float pitch, out float dist)
        {
            float tau = 2f * Mathf.PI * u;
            yaw = yaw0 + YawSwing * Mathf.Sin(tau);
            pitch = CameraMath.ClampPitch(pitch0 + PitchSwing * Mathf.Sin(2f * tau));
            dist = CameraMath.ClampDistance(dist0 * (1f + DistSwing * Mathf.Cos(tau)));
        }
    }
}
