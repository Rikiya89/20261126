using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Terraforge.Interaction
{
    public struct PickResult
    {
        /// <summary>Hit position in world/local space (Y includes exaggeration).</summary>
        public Vector3 World;
        public GeoPoint Geo;
        public double2 Raster;
        /// <summary>Bilinear raster elevation in metres (never exaggerated). NaN on NoData.</summary>
        public float Elevation;
        /// <summary>Degrees from the cached analysis arrays (nearest cell). NaN on NoData.</summary>
        public float Slope;
        /// <summary>Degrees clockwise from north, −1 for flat, NaN on NoData.</summary>
        public float Aspect;
        public int SectorIndex;
    }

    /// <summary>
    /// §3.6 picking: ray-march the heightfield (bilinear raster heights × exaggeration) at 0.5 × cell size,
    /// refine the crossing with 8 bisection steps. Reported values come from the raster and analysis arrays, never mesh vertices.
    /// </summary>
    public sealed class HeightfieldPicker
    {
        public const int BisectionSteps = 8;

        readonly DemRaster _raster;
        readonly RasterLocalMap _map;
        readonly NativeArray<float> _slope, _aspect;
        readonly SectorGrid _sectors;
        readonly float _hMin, _hMax;
        readonly double _step;

        public float Exaggeration = 1f;
        public RasterLocalMap Map => _map;
        public SectorGrid Sectors => _sectors;

        public HeightfieldPicker(DemRaster raster, RasterLocalMap map, NativeArray<float> slope, NativeArray<float> aspect,
                                 SectorGrid sectors, float elevationMin, float elevationMax)
        {
            _raster = raster;
            _map = map;
            _slope = slope;
            _aspect = aspect;
            _sectors = sectors;
            _hMin = elevationMin;
            _hMax = elevationMax;
            _step = 0.5 * math.min(map.MeanDx, map.MeanDy);
        }

        /// <summary>Signature-compatible with <see cref="CameraRig.SurfacePick"/>.</summary>
        public bool Raycast(Ray ray, out Vector3 hit)
        {
            bool ok = March(ray, out double3 p);
            hit = ok ? new Vector3((float)p.x, (float)p.y, (float)p.z) : default;
            return ok;
        }

        public bool Pick(Ray ray, out PickResult result)
        {
            result = default;
            if (!March(ray, out double3 p)) return false;
            result = Probe(p.x, p.z);
            result.World = new Vector3((float)p.x, (float)p.y, (float)p.z);
            return true;
        }

        /// <summary>Values at a local (east, north) position.</summary>
        public PickResult Probe(double x, double z)
        {
            double2 uv = _map.LocalToRaster(x, z);
            var r = new PickResult
            {
                Raster = uv,
                Geo = _raster.RasterToGeo(uv),
                Elevation = _raster.SampleBilinear(uv.x, uv.y),
                SectorIndex = _sectors != null ? _sectors.IndexOf(x, z) : -1,
            };
            int c = math.clamp((int)math.round(uv.x), 0, _raster.Width - 1);
            int row = math.clamp((int)math.round(uv.y), 0, _raster.Height - 1);
            int i = row * _raster.Width + c;
            r.Slope = _slope.IsCreated ? _slope[i] : float.NaN;
            r.Aspect = _aspect.IsCreated ? _aspect[i] : float.NaN;
            r.World = new Vector3((float)x, float.IsNaN(r.Elevation) ? 0f : r.Elevation * Exaggeration, (float)z);
            return r;
        }

        /// <summary>Surface height (exaggerated) at a local position, NaN outside the raster or on NoData.</summary>
        public double SurfaceY(double x, double z)
        {
            if (!_map.Contains(x, z)) return double.NaN;
            double2 uv = _map.LocalToRaster(x, z);
            return _raster.SampleBilinear(uv.x, uv.y) * (double)Exaggeration;
        }

        bool March(Ray ray, out double3 hit)
        {
            hit = default;
            double3 o = new double3(ray.origin.x, ray.origin.y, ray.origin.z);
            double3 d = math.normalize(new double3(ray.direction.x, ray.direction.y, ray.direction.z));
            double3 bmin = new double3(_map.MinX, _hMin * Exaggeration - 1.0, _map.MinZ);
            double3 bmax = new double3(_map.MaxX, _hMax * Exaggeration + 1.0, _map.MaxZ);
            if (!Slab(o, d, bmin, bmax, out double t0, out double t1)) return false;

            double tPrev = t0;
            double fPrev = F(o + d * t0);
            if (fPrev <= 0.0) { hit = o + d * t0; return true; }
            for (double t = t0 + _step; ; t += _step)
            {
                bool last = t >= t1;
                if (last) t = t1;
                double f = F(o + d * t);
                if (f <= 0.0)
                {
                    double a = tPrev, b = t;
                    for (int k = 0; k < BisectionSteps; k++)
                    {
                        double m = 0.5 * (a + b);
                        if (F(o + d * m) > 0.0) a = m; else b = m;
                    }
                    hit = o + d * (0.5 * (a + b));
                    return true;
                }
                if (!double.IsNaN(f)) tPrev = t;
                if (last) return false;
            }
        }

        /// <summary>Height of the ray above the surface; NaN (treated as "no surface") off-raster or on NoData.</summary>
        double F(double3 p)
        {
            double s = SurfaceY(p.x, p.z);
            return double.IsNaN(s) ? double.NaN : p.y - s;
        }

        static bool Slab(double3 o, double3 d, double3 bmin, double3 bmax, out double t0, out double t1)
        {
            t0 = 0.0;
            t1 = double.MaxValue;
            for (int a = 0; a < 3; a++)
            {
                if (math.abs(d[a]) < 1e-12)
                {
                    if (o[a] < bmin[a] || o[a] > bmax[a]) return false;
                    continue;
                }
                double inv = 1.0 / d[a];
                double ta = (bmin[a] - o[a]) * inv, tb = (bmax[a] - o[a]) * inv;
                if (ta > tb) (ta, tb) = (tb, ta);
                t0 = math.max(t0, ta);
                t1 = math.min(t1, tb);
                if (t0 > t1) return false;
            }
            return true;
        }
    }
}
