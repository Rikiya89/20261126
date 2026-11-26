using System;
using Terraforge.Geo;

namespace Terraforge.Data
{
    /// <summary>Mirror of fuji_dem_z14.json written by Tools/fetch_gsi_dem.py (PLAN.md T0.4).</summary>
    [Serializable]
    public class DatasetMetadata
    {
        [Serializable]
        public class BBox
        {
            public double lat_min;
            public double lat_max;
            public double lon_min;
            public double lon_max;

            public GeoPoint Center => new GeoPoint((lat_min + lat_max) * 0.5, (lon_min + lon_max) * 0.5);
        }

        public string source;
        public string url_template;
        public int zoom;
        public int width;
        public int height;
        public long pixel_origin_x;
        public long pixel_origin_y;
        public BBox bbox_requested;
        public BBox bbox_actual;
        public double elevation_min;
        public double elevation_max;
        public int nodata_count;
        public float nodata_value = -9999f;
        public double mean_dx_m;
        public double mean_dy_m;
        public string format;
        public string crs;
        public string sha256;
        public string license;
        public string attribution;
        public string accessed_utc;
    }
}
