using System;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Mathematics;

namespace Terraforge.Analysis
{
    /// <summary>§3.4 metrics. All values DERIVED from bilinear DEM samples; NaN when not computable.</summary>
    public struct ProfileMetrics
    {
        public double Distance;
        public double Min, Max, Relief;
        /// <summary>h_B − h_A, signed.</summary>
        public double NetDh;
        /// <summary>Mean over segments of atan(|Δh|/Δs), degrees.</summary>
        public double MeanSlopeDeg;
        /// <summary>atan(|h_B − h_A| / D), degrees.</summary>
        public double NetGradeDeg;
        public int Samples, ValidSamples;

        public static ProfileMetrics Compute(double[] distance, float[] elevation)
        {
            int n = elevation.Length;
            var m = new ProfileMetrics
            {
                Samples = n,
                Distance = n > 0 ? distance[n - 1] : 0.0,
                Min = double.NaN, Max = double.NaN, Relief = double.NaN,
                NetDh = double.NaN, MeanSlopeDeg = double.NaN, NetGradeDeg = double.NaN,
            };
            if (n == 0) return m;
            double mn = double.PositiveInfinity, mx = double.NegativeInfinity, slopeSum = 0;
            int valid = 0, segs = 0;
            for (int i = 0; i < n; i++)
            {
                double h = elevation[i];
                if (double.IsNaN(h)) continue;
                valid++;
                mn = Math.Min(mn, h);
                mx = Math.Max(mx, h);
                if (i > 0 && !float.IsNaN(elevation[i - 1]))
                {
                    double ds = distance[i] - distance[i - 1];
                    if (ds > 0) { slopeSum += Math.Atan(Math.Abs(h - elevation[i - 1]) / ds); segs++; }
                }
            }
            m.ValidSamples = valid;
            if (valid > 0) { m.Min = mn; m.Max = mx; m.Relief = mx - mn; }
            if (segs > 0) m.MeanSlopeDeg = slopeSum / segs * (180.0 / Math.PI);
            double hA = elevation[0], hB = elevation[n - 1];
            if (!double.IsNaN(hA) && !double.IsNaN(hB))
            {
                m.NetDh = hB - hA;
                if (m.Distance > 0) m.NetGradeDeg = Math.Atan(Math.Abs(hB - hA) / m.Distance) * (180.0 / Math.PI);
            }
            return m;
        }
    }

    public sealed class Profile
    {
        public GeoPoint A, B;
        /// <summary>Local (east, north) of A and B, metres.</summary>
        public double2 LocalA, LocalB;
        public double Step;
        public double[] Distance;
        public float[] Elevation;
        /// <summary>Local (east, north) of each sample.</summary>
        public double2[] Local;
        public ProfileMetrics Metrics;
        public int Count => Elevation.Length;
    }

    /// <summary>
    /// §3.4 sampling: a straight line in the local frame, uniform step = min(dx, dy) at the midpoint latitude,
    /// N = ceil(D/step) + 1 samples including both endpoints, bilinear interpolation in raster space.
    /// </summary>
    public static class ProfileSampler
    {
        public static Profile Sample(DemRaster raster, LocalTangentPlane frame, GridSpacing spacing, GeoPoint a, GeoPoint b)
        {
            double3 la = frame.ToLocal(a), lb = frame.ToLocal(b);
            double2 pa = la.xz, pb = lb.xz;
            double d = math.distance(pa, pb);

            double2 mid = 0.5 * (pa + pb);
            GeoPoint gMid = frame.ToGeo(new double3(mid.x, 0, mid.y));
            int row = math.clamp((int)math.round(raster.GeoToRaster(gMid).y), 0, spacing.Rows - 1);
            double step = math.min(spacing.Dx[row], spacing.Dy[row]);

            int n = d > 0 ? (int)math.ceil(d / step) + 1 : 1;
            var p = new Profile
            {
                A = a, B = b, LocalA = pa, LocalB = pb, Step = step,
                Distance = new double[n], Elevation = new float[n], Local = new double2[n],
            };
            for (int i = 0; i < n; i++)
            {
                double t = n > 1 ? (double)i / (n - 1) : 0.0;
                double2 l = i == 0 ? pa : i == n - 1 ? pb : math.lerp(pa, pb, t);
                GeoPoint g = i == 0 ? a : i == n - 1 ? b : frame.ToGeo(new double3(l.x, 0, l.y));
                double2 uv = raster.GeoToRaster(g);
                p.Local[i] = l;
                p.Distance[i] = d * t;
                p.Elevation[i] = raster.SampleBilinear(uv.x, uv.y);
            }
            p.Metrics = ProfileMetrics.Compute(p.Distance, p.Elevation);
            return p;
        }
    }
}
