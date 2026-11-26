using System;

namespace Terraforge.Geo
{
    /// <summary>WGS84 radii of curvature (PLAN.md §3.1). Angles in radians, results in metres.</summary>
    public static class Ellipsoid
    {
        public const double A = 6378137.0;
        public const double E2 = 0.00669437999014;

        public static double MeridianRadius(double phi)
        {
            double s = Math.Sin(phi);
            return A * (1.0 - E2) / Math.Pow(1.0 - E2 * s * s, 1.5);
        }

        public static double PrimeVerticalRadius(double phi)
        {
            double s = Math.Sin(phi);
            return A / Math.Sqrt(1.0 - E2 * s * s);
        }
    }
}
