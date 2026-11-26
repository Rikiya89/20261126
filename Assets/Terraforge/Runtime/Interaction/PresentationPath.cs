using UnityEngine;

namespace Terraforge.Interaction
{
    /// <summary>
    /// T3.7 cinematic orbit, precomputed once on entering presentation mode: one slow 360° revolution per
    /// <see cref="PeriodSeconds"/> around the home focus, with gentle pitch and distance swells. Samples are interpolated
    /// linearly and the camera rig's critically damped smoothing does the rest.
    /// </summary>
    public sealed class PresentationPath
    {
        public const float PeriodSeconds = 120f;
        public const int Samples = 720;
        public const float PitchMid = 32f, PitchSwing = 7f;
        public const float DistanceMid = 26000f, DistanceSwing = 5000f;

        readonly float[] _yaw = new float[Samples + 1], _pitch = new float[Samples + 1], _dist = new float[Samples + 1];
        public readonly Vector3 Focus;

        public PresentationPath(Vector3 focus, float startYaw)
        {
            Focus = focus;
            for (int i = 0; i <= Samples; i++)
            {
                float u = (float)i / Samples;
                _yaw[i] = startYaw + 360f * u; // unwrapped, so interpolation never jumps at 360 → 0
                _pitch[i] = PitchMid + PitchSwing * Mathf.Sin(2f * Mathf.PI * 2f * u);
                _dist[i] = DistanceMid + DistanceSwing * Mathf.Sin(2f * Mathf.PI * u);
            }
        }

        public void Sample(float seconds, out float yaw, out float pitch, out float distance)
        {
            float u = Mathf.Repeat(seconds / PeriodSeconds, 1f) * Samples;
            int i = Mathf.Min((int)u, Samples - 1);
            float f = u - i;
            yaw = Mathf.Repeat(Mathf.Lerp(_yaw[i], _yaw[i + 1], f), 360f);
            pitch = Mathf.Lerp(_pitch[i], _pitch[i + 1], f);
            distance = Mathf.Lerp(_dist[i], _dist[i + 1], f);
        }
    }
}
