using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Terraforge.Analysis
{
    /// <summary>
    /// Horn (1981) 3×3 slope and aspect (PLAN.md §3.2). One index per cell, row 0 = north.
    /// Borders replicate edge values (clamped indices). If any of the 9 window cells is NoData,
    /// every output for that cell is NaN (NoData propagates).
    /// </summary>
    [BurstCompile(CompileSynchronously = true, FloatMode = FloatMode.Strict, FloatPrecision = FloatPrecision.High)]
    public struct DerivativesJob : IJobParallelFor
    {
        public const double FlatThresholdDeg = 1.0;
        public const float FlatAspect = -1f;

        public int Width;
        public int Height;
        [ReadOnly] public NativeArray<float> Heights;
        [ReadOnly] public NativeArray<byte> NoDataMask;
        [ReadOnly] public NativeArray<double> Dx;
        [ReadOnly] public NativeArray<double> Dy;

        /// <summary>Degrees, [0, 90).</summary>
        [WriteOnly] public NativeArray<float> Slope;
        /// <summary>Downslope direction, degrees clockwise from north in [0, 360); −1 when slope &lt; 1°.</summary>
        [WriteOnly] public NativeArray<float> Aspect;
        /// <summary>(∂h/∂x east, ∂h/∂y north), dimensionless.</summary>
        [WriteOnly] public NativeArray<float2> Gradient;

        public void Execute(int index)
        {
            int r = index / Width;
            int c = index - r * Width;
            int c0 = math.max(c - 1, 0), c2 = math.min(c + 1, Width - 1);
            int r0 = math.max(r - 1, 0), r2 = math.min(r + 1, Height - 1);
            int n = r0 * Width, m = r * Width, s = r2 * Width;

            if ((NoDataMask[n + c0] | NoDataMask[n + c] | NoDataMask[n + c2] |
                 NoDataMask[m + c0] | NoDataMask[m + c] | NoDataMask[m + c2] |
                 NoDataMask[s + c0] | NoDataMask[s + c] | NoDataMask[s + c2]) != 0)
            {
                Slope[index] = float.NaN;
                Aspect[index] = float.NaN;
                Gradient[index] = new float2(float.NaN, float.NaN);
                return;
            }

            double a = Heights[n + c0], b = Heights[n + c], cc = Heights[n + c2];
            double d = Heights[m + c0], f = Heights[m + c2];
            double g = Heights[s + c0], h = Heights[s + c], i = Heights[s + c2];

            double dzdx = ((cc + 2 * f + i) - (a + 2 * d + g)) / (8 * Dx[r]);
            double dzdy = ((a + 2 * b + cc) - (g + 2 * h + i)) / (8 * Dy[r]);
            double slope = math.degrees(math.atan(math.sqrt(dzdx * dzdx + dzdy * dzdy)));

            double aspect = FlatAspect;
            if (slope >= FlatThresholdDeg)
            {
                aspect = math.degrees(math.atan2(-dzdx, -dzdy));
                if (aspect < 0) aspect += 360.0;
                if (aspect >= 360.0) aspect -= 360.0;
            }

            Slope[index] = (float)slope;
            Aspect[index] = (float)aspect;
            Gradient[index] = new float2((float)dzdx, (float)dzdy);
        }
    }

    /// <summary>float → IEEE half bits for one-time texture upload.</summary>
    [BurstCompile(CompileSynchronously = true)]
    public struct HalfPackJob : IJobParallelFor
    {
        [ReadOnly] public NativeArray<float> Slope;
        [ReadOnly] public NativeArray<float2> Gradient;
        [WriteOnly] public NativeArray<ushort> SlopeHalf;
        [WriteOnly, NativeDisableParallelForRestriction] public NativeArray<ushort> GradientHalf;

        public void Execute(int i)
        {
            SlopeHalf[i] = (ushort)math.f32tof16(Slope[i]);
            float2 gr = Gradient[i];
            GradientHalf[2 * i] = (ushort)math.f32tof16(gr.x);
            GradientHalf[2 * i + 1] = (ushort)math.f32tof16(gr.y);
        }
    }
}
