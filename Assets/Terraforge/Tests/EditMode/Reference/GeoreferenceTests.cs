// PROTECTED (PLAN.md §8): G1–G4 georeference tests. Never edit to make a check pass.
using System;
using NUnit.Framework;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Collections;
using Unity.Mathematics;

namespace Terraforge.Tests.Reference
{
    public class GeoreferenceTests
    {
        const double HaversineR = 6371008.8;
        const double Deg2Rad = Math.PI / 180.0;

        DemRaster _raster;
        DatasetMetadata _meta;

        [OneTimeSetUp]
        public void LoadDataset()
        {
            _raster = DemLoader.Load(DemLoader.DefaultDirectory, Allocator.Persistent, out _meta);
        }

        [OneTimeTearDown]
        public void Dispose() => _raster?.Dispose();

        static double Haversine(GeoPoint a, GeoPoint b)
        {
            double p1 = a.Lat * Deg2Rad, p2 = b.Lat * Deg2Rad;
            double dp = p2 - p1, dl = (b.Lon - a.Lon) * Deg2Rad;
            double h = Math.Sin(dp / 2) * Math.Sin(dp / 2) + Math.Cos(p1) * Math.Cos(p2) * Math.Sin(dl / 2) * Math.Sin(dl / 2);
            return 2 * HaversineR * Math.Asin(Math.Sqrt(h));
        }

        int ArgmaxIndex(out float max)
        {
            int best = -1;
            max = float.NegativeInfinity;
            for (int i = 0; i < _raster.Heights.Length; i++)
            {
                if (_raster.NoDataMask[i] != 0) continue;
                float h = _raster.Heights[i];
                if (h > max) { max = h; best = i; }
            }
            return best;
        }

        double RowPhi(int r) => WebMercator.PixelToLat(_raster.PixelOriginY + r + 0.5) * Deg2Rad;

        // Reference Horn (1981) slope per §3.1 / §3.2, independent of the analysis code.
        double HornSlopeDeg(int c, int r)
        {
            int W = _raster.Width, H = _raster.Height;
            float At(int cc, int rr) => _raster.Get(math.clamp(cc, 0, W - 1), math.clamp(rr, 0, H - 1));

            double phi = RowPhi(r);
            double dx = Ellipsoid.PrimeVerticalRadius(phi) * Math.Cos(phi) * WebMercator.DeltaLambda;
            double dphi = r == 0 ? RowPhi(0) - RowPhi(1)
                        : r == H - 1 ? RowPhi(H - 2) - RowPhi(H - 1)
                        : (RowPhi(r - 1) - RowPhi(r + 1)) / 2.0;
            double dy = Ellipsoid.MeridianRadius(phi) * dphi;

            double a = At(c - 1, r - 1), b = At(c, r - 1), cc0 = At(c + 1, r - 1);
            double d = At(c - 1, r), f = At(c + 1, r);
            double g = At(c - 1, r + 1), h = At(c, r + 1), i = At(c + 1, r + 1);
            double dzdx = ((cc0 + 2 * f + i) - (a + 2 * d + g)) / (8 * dx);
            double dzdy = ((a + 2 * b + cc0) - (g + 2 * h + i)) / (8 * dy);
            return Math.Atan(Math.Sqrt(dzdx * dzdx + dzdy * dzdy)) / Deg2Rad;
        }

        [Test]
        public void G1_ArgmaxElevation_Within300mOfFujiSummit()
        {
            int idx = ArgmaxIndex(out _);
            Assert.GreaterOrEqual(idx, 0, "no valid cells");
            GeoPoint p = _raster.CellCenterGeo(idx % _raster.Width, idx / _raster.Width);
            double d = Haversine(p, new GeoPoint(35.3606, 138.7275));
            Assert.Less(d, 300.0, $"argmax at {p} is {d:F1} m from the summit");
        }

        [Test]
        public void G2_MaxElevation_Between3740And3780()
        {
            ArgmaxIndex(out float max);
            Assert.That(max, Is.InRange(3740f, 3780f));
        }

        [Test]
        public void G3_LakeYamanaka_MedianElevationAndFlatness()
        {
            double2 uv = _raster.GeoToRaster(new GeoPoint(35.415, 138.865));
            int c0 = (int)Math.Round(uv.x), r0 = (int)Math.Round(uv.y);
            Assert.That(c0, Is.InRange(2, _raster.Width - 3));
            Assert.That(r0, Is.InRange(2, _raster.Height - 3));

            var values = new float[25];
            double slopeSum = 0;
            int k = 0;
            for (int dr = -2; dr <= 2; dr++)
            for (int dc = -2; dc <= 2; dc++)
            {
                Assert.IsFalse(_raster.IsNoData(c0 + dc, r0 + dr), "NoData in lake window");
                values[k++] = _raster.Get(c0 + dc, r0 + dr);
                slopeSum += HornSlopeDeg(c0 + dc, r0 + dr);
            }
            Array.Sort(values);
            float median = values[12];
            double meanSlope = slopeSum / 25.0;
            Assert.That(median, Is.InRange(975f, 990f), "median elevation");
            Assert.Less(meanSlope, 2.0, "mean slope (deg)");
        }

        [Test]
        public void G4_LocalFrame_OrientationScaleAndRoundTrip()
        {
            GeoPoint o = _meta.bbox_actual.Center;
            var ltp = new LocalTangentPlane(o);

            double3 n = ltp.ToLocal(new GeoPoint(o.Lat + 0.01, o.Lon));
            Assert.AreEqual(1109.5, n.z, 2.0, "+0.01° lat → +Z (north)");
            Assert.AreEqual(0.0, n.x, 1e-6, "+0.01° lat has no east component");

            double3 e = ltp.ToLocal(new GeoPoint(o.Lat, o.Lon + 0.01));
            Assert.AreEqual(909.0, e.x, 2.0, "+0.01° lon → +X (east)");
            Assert.AreEqual(0.0, e.z, 1e-6, "+0.01° lon has no north component");

            var bb = _meta.bbox_actual;
            for (int i = 0; i <= 10; i++)
            for (int j = 0; j <= 10; j++)
            {
                var p = new GeoPoint(bb.lat_min + (bb.lat_max - bb.lat_min) * i / 10.0,
                                     bb.lon_min + (bb.lon_max - bb.lon_min) * j / 10.0);
                GeoPoint q = ltp.ToGeo(ltp.ToLocal(p));
                Assert.Less(Math.Abs(q.Lat - p.Lat), 1e-9, $"lat round trip at {p}");
                Assert.Less(Math.Abs(q.Lon - p.Lon), 1e-9, $"lon round trip at {p}");
            }
        }
    }
}
