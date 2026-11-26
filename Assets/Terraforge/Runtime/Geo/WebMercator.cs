using System;

namespace Terraforge.Geo
{
    /// <summary>Spherical Web Mercator global pixel coordinates at a fixed zoom (PLAN.md §3.1).</summary>
    public static class WebMercator
    {
        public const int Zoom = 14;
        public const double N = 256.0 * (1 << Zoom);
        public const double DeltaLambda = 2.0 * Math.PI / N;

        public static double PixelToLon(double px) => px / N * 360.0 - 180.0;

        public static double PixelToLat(double py) =>
            Math.Atan(Math.Sinh(Math.PI * (1.0 - 2.0 * py / N))) * (180.0 / Math.PI);

        public static double LonToPixel(double lon) => (lon + 180.0) / 360.0 * N;

        public static double LatToPixel(double lat)
        {
            double phi = lat * (Math.PI / 180.0);
            return (1.0 - Asinh(Math.Tan(phi)) / Math.PI) * 0.5 * N;
        }

        public static GeoPoint PixelToGeo(double px, double py) => new GeoPoint(PixelToLat(py), PixelToLon(px));

        static double Asinh(double x) => Math.Log(x + Math.Sqrt(x * x + 1.0));
    }
}
