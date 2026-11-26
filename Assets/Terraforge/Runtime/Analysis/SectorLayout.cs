using Terraforge.Data;
using Terraforge.Geo;
using Unity.Mathematics;

namespace Terraforge.Analysis
{
    /// <summary>Sector frame (PLAN.md §3.5): 1 km cells in the local frame, north-aligned, anchored at the bbox NW corner.</summary>
    public static class SectorLayout
    {
        public const double CellSizeM = 1000.0;

        /// <summary>Local (east, north) of the actual bbox's NW corner (lat_max, lon_min). Not the mesh edge, which sits on pixel centres.</summary>
        public static double2 NorthWestLocal(DatasetMetadata.BBox bbox, LocalTangentPlane frame)
        {
            double3 p = frame.ToLocal(new GeoPoint(bbox.lat_max, bbox.lon_min));
            return new double2(p.x, p.z);
        }
    }
}
