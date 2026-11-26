using System.Globalization;

namespace Terraforge.UI
{
    /// <summary>§5 number formats. Every UI string with a number goes through here (centralised for future localisation).</summary>
    public static class Format
    {
        public const string NoData = "NO DATA";
        public const string Flat = "FLAT";
        public const string Dash = "—";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly string[] Cardinals = { "N", "NE", "E", "SE", "S", "SW", "W", "NW" };

        public static string Lat(double lat) => double.IsNaN(lat) ? NoData : (lat >= 0 ? $"{lat.ToString("F5", Inv)}° N" : $"{(-lat).ToString("F5", Inv)}° S");
        public static string Lon(double lon) => double.IsNaN(lon) ? NoData : (lon >= 0 ? $"{lon.ToString("F5", Inv)}° E" : $"{(-lon).ToString("F5", Inv)}° W");
        public static string Elevation(double h) => double.IsNaN(h) ? NoData : $"{h.ToString("F1", Inv)} m";
        public static string SignedMetres(double h) => double.IsNaN(h) ? NoData : $"{(h >= 0 ? "+" : "−")}{System.Math.Abs(h).ToString("F1", Inv)} m";
        public static string Degrees(double d) => double.IsNaN(d) ? NoData : $"{d.ToString("F1", Inv)}°";
        public static string Percent(double f) => double.IsNaN(f) ? NoData : $"{(f * 100.0).ToString("F1", Inv)} %";
        public static string Exaggeration(float e) => $"{e.ToString("F1", Inv)}×";

        public static string Cardinal(double aspectDeg) => Cardinals[(int)System.Math.Floor(((aspectDeg % 360.0) + 22.5) / 45.0) % 8];

        public static string Aspect(double aspectDeg)
        {
            if (double.IsNaN(aspectDeg)) return NoData;
            if (aspectDeg < 0) return Flat;
            return $"{aspectDeg.ToString("F1", Inv)}° {Cardinal(aspectDeg)}";
        }

        public static string Distance(double m)
        {
            if (double.IsNaN(m)) return NoData;
            return m >= 1000.0 ? $"{(m / 1000.0).ToString("F2", Inv)} km" : $"{m.ToString("F0", Inv)} m";
        }

        /// <summary>Scale-bar label: nice round values without trailing zeros ("2 km", "500 m", "0.5 km" never occurs).</summary>
        public static string ScaleBar(double m)
        {
            if (double.IsNaN(m)) return NoData;
            return m >= 1000.0 ? $"{(m / 1000.0).ToString("0.##", Inv)} km" : $"{m.ToString("0.##", Inv)} m";
        }

        public static string Band(double lo, double hi) => $"{lo.ToString("F0", Inv)}–{hi.ToString("F0", Inv)} m";

        public static string Integer(long n) => n.ToString("N0", Inv);
        public static string Number(double v, string fmt) => v.ToString(fmt, Inv);
    }
}
