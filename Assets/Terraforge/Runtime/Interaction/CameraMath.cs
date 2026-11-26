
using UnityEngine;

namespace Terraforge.Interaction
{
    /// <summary>
    /// Pure camera maths for <see cref="CameraRig"/> (PLAN.md T1.6). No Camera or scene dependency, so EditMode tests cover it.
    /// Orientation convention: yaw 0 looks north (+Z), yaw 90 looks east (+X); pitch is the downward tilt, 90 = straight down.
    /// </summary>
    public static class CameraMath
    {
        public const float MinPitch = 5f;
        public const float MaxPitch = 90f;
        public const float MinDistance = 200f;
        public const float MaxDistance = 120000f;
        /// <summary>Fully orthographic cameras sit at least this far back so terrain behind the focus is never near-clipped.</summary>
        public const float OrthoStandoff = 50000f;

        public static float ClampPitch(float pitchDeg) => Mathf.Clamp(pitchDeg, MinPitch, MaxPitch);

        public static float ClampDistance(float d) => Mathf.Clamp(d, MinDistance, MaxDistance);

        /// <summary>Orthographic half-height that matches the perspective view height at the focus distance: d·tan(fov/2).</summary>
        public static float MatchedOrthoSize(float distance, float fovDeg) => distance * Mathf.Tan(0.5f * fovDeg * Mathf.Deg2Rad);

        /// <summary>Inverse of <see cref="MatchedOrthoSize"/>; used for the LOD distance of orthographic cameras.</summary>
        public static float DistanceForOrthoSize(float orthoSize, float fovDeg) => orthoSize / Mathf.Tan(0.5f * fovDeg * Mathf.Deg2Rad);

        /// <summary>World units per screen pixel on the focus plane (identical in both projections when the ortho size is matched).</summary>
        public static float WorldPerPixel(float distance, float fovDeg, float screenHeightPx) =>
            2f * MatchedOrthoSize(distance, fovDeg) / Mathf.Max(1f, screenHeightPx);

        public static Quaternion Orientation(float yawDeg, float pitchDeg) => Quaternion.Euler(pitchDeg, yawDeg, 0f);

        public static Vector3 CameraPosition(Vector3 focus, float yawDeg, float pitchDeg, float distance) =>
            focus - Orientation(yawDeg, pitchDeg) * Vector3.forward * distance;

        /// <summary>Recovers yaw/pitch/distance from a camera position looking at <paramref name="focus"/>.</summary>
        public static void FromPose(Vector3 position, Vector3 focus, out float yawDeg, out float pitchDeg, out float distance)
        {
            Vector3 f = focus - position;
            distance = f.magnitude;
            float horiz = new Vector2(f.x, f.z).magnitude;
            pitchDeg = Mathf.Atan2(-f.y, horiz) * Mathf.Rad2Deg;
            yawDeg = horiz > 1e-6f ? Mathf.Repeat(Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg, 360f) : 0f;
        }

        /// <summary>Ground-plane (XZ) right and forward unit vectors for a yaw, used by pan.</summary>
        public static void GroundAxes(float yawDeg, out Vector3 right, out Vector3 forward)
        {
            float y = yawDeg * Mathf.Deg2Rad;
            right = new Vector3(Mathf.Cos(y), 0f, -Mathf.Sin(y));
            forward = new Vector3(Mathf.Sin(y), 0f, Mathf.Cos(y));
        }

        public static float EaseInOutCubic(float t)
        {
            t = Mathf.Clamp01(t);
            return t < 0.5f ? 4f * t * t * t : 1f - 0.5f * Mathf.Pow(-2f * t + 2f, 3f);
        }

        /// <summary>
        /// Element-wise blend of matched perspective/orthographic matrices. Because the ortho size equals d·tan(fov/2),
        /// every point on the focus plane keeps the same screen position for any blend weight.
        /// </summary>
        public static Matrix4x4 BlendProjection(Matrix4x4 perspective, Matrix4x4 ortho, float w)
        {
            var m = new Matrix4x4();
            for (int i = 0; i < 16; i++) m[i] = Mathf.LerpUnclamped(perspective[i], ortho[i], w);
            return m;
        }

        /// <summary>
        /// Zoom toward a pivot (the world point under the cursor). <paramref name="factor"/> &lt; 1 zooms in.
        /// Orientation is unchanged; the result must keep <paramref name="pivot"/> at the same screen position,
        /// and the returned distance must lie in [MinDistance, MaxDistance].
        /// </summary>
        public static void ZoomAbout(Vector3 focus, float distance, Vector3 pivot, float factor,
                                     out Vector3 newFocus, out float newDistance)
        {
            newDistance = ClampDistance(distance * factor);
            float k = distance > 0f ? newDistance / distance : 1f;
            newFocus = pivot + (focus - pivot) * k;
        }
    }
}
