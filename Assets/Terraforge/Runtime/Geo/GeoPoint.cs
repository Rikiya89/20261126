using System;

namespace Terraforge.Geo
{
    [Serializable]
    public struct GeoPoint : IEquatable<GeoPoint>
    {
        public double Lat;
        public double Lon;

        public GeoPoint(double lat, double lon)
        {
            Lat = lat;
            Lon = lon;
        }

        public bool Equals(GeoPoint other) => Lat.Equals(other.Lat) && Lon.Equals(other.Lon);
        public override bool Equals(object obj) => obj is GeoPoint g && Equals(g);
        public override int GetHashCode() => HashCode.Combine(Lat, Lon);
        public override string ToString() => $"{Lat:F5}N {Lon:F5}E";
    }
}
