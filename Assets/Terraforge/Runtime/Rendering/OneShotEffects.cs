using UnityEngine;

namespace Terraforge.Rendering
{
    /// <summary>
    /// Pure timing of the Phase-3 one-shot effects (T3.2 scan sweep, T3.3 contour pulse). Each plays once from phase 0 to 1
    /// and then rests; nothing loops. Phases are plain values so capture/benchmark drivers can freeze them deterministically.
    /// </summary>
    public static class OneShotEffects
    {
        public const float ScanSeconds = 1.2f;
        public const float PulseSeconds = 0.9f;

        /// <summary>Ring radius as a fraction of the final radius (ease-out cubic).</summary>
        public static float ScanRadius01(float phase)
        {
            float t = Mathf.Clamp01(phase);
            float u = 1f - t;
            return 1f - u * u * u;
        }

        /// <summary>Scan alpha: full while expanding, fades out over the last 25 %; 0 when finished.</summary>
        public static float ScanAlpha(float phase)
        {
            if (phase < 0f || phase >= 1f) return 0f;
            return phase < 0.75f ? 1f : 1f - (phase - 0.75f) / 0.25f;
        }

        /// <summary>Contour pulse: a single sine bump toward white, then 0 (solid line colour).</summary>
        public static float Pulse(float phase)
        {
            if (phase <= 0f || phase >= 1f) return 0f;
            return 0.85f * Mathf.Sin(phase * Mathf.PI);
        }

        /// <summary>Distance from <paramref name="p"/> to the farthest corner of rect (minX, minZ, maxX, maxZ).</summary>
        public static float CoverRadius(Vector2 p, Vector4 rect)
        {
            float dx = Mathf.Max(Mathf.Abs(p.x - rect.x), Mathf.Abs(p.x - rect.z));
            float dz = Mathf.Max(Mathf.Abs(p.y - rect.y), Mathf.Abs(p.y - rect.w));
            return Mathf.Sqrt(dx * dx + dz * dz);
        }
    }
}
