using System;
using Unity.Mathematics;

namespace Terraforge.Geo
{
    /// <summary>
    /// Local frame at an origin (PLAN.md §1, §3.1): +X east, +Y up, +Z north, metres, double precision.
    /// east = N(φ0)·cos φ0·(λ − λ0), north = M(φ0)·(φ − φ0). Error below 0.1% across the TERRAFORGE extent.
    /// </summary>
    public readonly struct LocalTangentPlane
    {
        const double Deg2Rad = Math.PI / 180.0;

        public readonly GeoPoint Origin;
        readonly double _eastPerRad;
        readonly double _northPerRad;

        public LocalTangentPlane(GeoPoint origin)
        {
            Origin = origin;
            double phi0 = origin.Lat * Deg2Rad;
            _eastPerRad = Ellipsoid.PrimeVerticalRadius(phi0) * Math.Cos(phi0);
            _northPerRad = Ellipsoid.MeridianRadius(phi0);
        }

        public double3 ToLocal(GeoPoint p, double height = 0.0) => new double3(
            _eastPerRad * (p.Lon - Origin.Lon) * Deg2Rad,
            height,
            _northPerRad * (p.Lat - Origin.Lat) * Deg2Rad);

        public GeoPoint ToGeo(double3 local) => new GeoPoint(
            Origin.Lat + local.z / _northPerRad / Deg2Rad,
            Origin.Lon + local.x / _eastPerRad / Deg2Rad);
    }
}
