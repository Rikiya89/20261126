using System;
using NUnit.Framework;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Collections;
using Unity.Mathematics;

namespace Terraforge.Tests
{
    /// <summary>T1.9 (C1, C2) contours and T1.10 (P1–P3) profiles.</summary>
    public class ContourProfileTests
    {
        // Real dataset pixel origin, so synthetic rasters carry real georeferencing.
        const long OriginX = 3712880, OriginY = 1614054;

        // ---- contours ------------------------------------------------------------------------------

        static ContourSet Cone(int n, float level, out NativeArray<float> h, out NativeArray<byte> nd)
        {
            h = new NativeArray<float>(n * n, Allocator.Persistent);
            nd = new NativeArray<byte>(n * n, Allocator.Persistent);
            float c0 = (n - 1) * 0.5f;
            for (int r = 0; r < n; r++)
            for (int c = 0; c < n; c++)
                h[r * n + c] = math.sqrt((c - c0) * (c - c0) + (r - c0) * (r - c0));
            return ContourExtractor.Extract(h, nd, n, n, new[] { level }, Allocator.Persistent);
        }

        [Test]
        public void C1_Cone_EveryVertexAtRadius50()
        {
            using ContourSet s = Cone(161, 50f, out var h, out var nd);
            try
            {
                Assert.Greater(s.Points.Length, 100);
                for (int i = 0; i < s.Points.Length; i++)
                {
                    float2 p = s.Points[i];
                    Assert.AreEqual(50.0, math.length(p - new float2(80f, 80f)), 0.5, $"vertex {i} {p}");
                }
            }
            finally { h.Dispose(); nd.Dispose(); }
        }

        [Test]
        public void C2_Cone_ExactlyOneClosedLoop_NoNaN()
        {
            using ContourSet s = Cone(161, 50f, out var h, out var nd);
            try
            {
                Assert.AreEqual(1, s.Lines.Length, "loops");
                ContourLine l = s.Lines[0];
                Assert.IsTrue(l.Closed, "closed");
                Assert.AreEqual(s.Points.Length, l.Count, "all points in the loop");
                Assert.AreEqual(50f, l.Level);
                for (int i = 0; i < s.Points.Length; i++)
                    Assert.IsFalse(math.any(math.isnan(s.Points[i])), $"NaN at {i}");
                // Consecutive vertices are neighbours (no jumps), including the closing edge.
                for (int i = 0; i < l.Count; i++)
                    Assert.Less(math.distance(s.Points[i], s.Points[(i + 1) % l.Count]), 1.5f, $"gap at {i}");
            }
            finally { h.Dispose(); nd.Dispose(); }
        }

        [Test]
        public void Contours_Saddle_ResolvedByCentreAverage()
        {
            // 2×2 saddle: tl, br high; tr, bl low. Centre average 5 ≥ 4.5 → high corners joined → two segments cutting tr and bl.
            var h = new NativeArray<float>(new float[] { 10, 0, 0, 10 }, Allocator.Persistent);
            var nd = new NativeArray<byte>(4, Allocator.Persistent);
            try
            {
                using (ContourSet s = ContourExtractor.Extract(h, nd, 2, 2, new[] { 4.5f }, Allocator.Persistent))
                {
                    Assert.AreEqual(2, s.Lines.Length);
                    for (int k = 0; k < 2; k++)
                    {
                        ContourLine l = s.Lines[k];
                        float2 mid = 0.5f * (s.Points[l.Start] + s.Points[l.Start + 1]);
                        // Segments cut corners tr (1,0) or bl (0,1): their midpoints lie near those corners, never near tl/br.
                        Assert.Greater(math.min(math.distance(mid, new float2(0, 0)), math.distance(mid, new float2(1, 1))), 0.6f);
                    }
                }
                using (ContourSet s = ContourExtractor.Extract(h, nd, 2, 2, new[] { 5.5f }, Allocator.Persistent))
                {
                    Assert.AreEqual(2, s.Lines.Length);
                    for (int k = 0; k < 2; k++)
                    {
                        ContourLine l = s.Lines[k];
                        float2 mid = 0.5f * (s.Points[l.Start] + s.Points[l.Start + 1]);
                        Assert.Less(math.min(math.distance(mid, new float2(0, 0)), math.distance(mid, new float2(1, 1))), 0.6f);
                    }
                }
            }
            finally { h.Dispose(); nd.Dispose(); }
        }

        [Test]
        public void Contours_MajorLevels()
        {
            CollectionAssert.AreEqual(new[] { 500f, 750f, 1000f }, ContourExtractor.MajorLevels(377f, 1100f, 50f, 5));
            CollectionAssert.AreEqual(new[] { 1000f }, ContourExtractor.MajorLevels(500f, 1500f, 100f, 10));
        }

        // ---- profiles ------------------------------------------------------------------------------

        static DemRaster Raster(int w, int h, Func<int, int, float> f)
        {
            var a = new NativeArray<float>(w * h, Allocator.Persistent);
            for (int r = 0; r < h; r++)
            for (int c = 0; c < w; c++)
                a[r * w + c] = f(c, r);
            return new DemRaster(w, h, OriginX, OriginY, a, -9999f, Allocator.Persistent);
        }

        static LocalTangentPlane Frame(DemRaster r) => new LocalTangentPlane(r.RasterToGeo(new double2((r.Width - 1) * 0.5, (r.Height - 1) * 0.5)));

        static double Plane(double u, double v) => 1000.0 + 0.5 * u + 0.25 * v;

        [Test]
        public void P1_KnownPlane_ExactMetrics_DistanceMatchesHaversine()
        {
            using DemRaster raster = Raster(400, 400, (c, r) => (float)Plane(c, r));
            using GridSpacing sp = GridSpacing.FromRaster(raster, Allocator.Persistent);
            LocalTangentPlane frame = Frame(raster);
            double2 ua = new double2(50.3, 60.7), ub = new double2(320.9, 280.2);
            GeoPoint a = raster.RasterToGeo(ua), b = raster.RasterToGeo(ub);
            Profile p = ProfileSampler.Sample(raster, frame, sp, a, b);
            double hA = Plane(ua.x, ua.y), hB = Plane(ub.x, ub.y);
            ProfileMetrics m = p.Metrics;
            Assert.AreEqual(hA, m.Min, 1e-3, "min");
            Assert.AreEqual(hB, m.Max, 1e-3, "max");
            Assert.AreEqual(hB - hA, m.Relief, 1e-3, "relief");
            Assert.AreEqual(hB - hA, m.NetDh, 1e-3, "net Δh");
            double hav = Haversine(a, b);
            Assert.AreEqual(hav, m.Distance, hav * 0.005, "D vs Haversine");
            Assert.AreEqual(m.Samples, m.ValidSamples);
        }

        [Test]
        public void P2_ProfileAcross30DegPlane_MeanSlope30()
        {
            const int W = 400, H = 300;
            DemRaster tmp = Raster(W, H, (c, r) => 0f);
            LocalTangentPlane frame = Frame(tmp);
            var map = new RasterLocalMap(tmp, frame);
            tmp.Dispose();
            double tan30 = Math.Tan(30.0 * Math.PI / 180.0);
            using DemRaster raster = Raster(W, H, (c, r) => (float)(2000.0 + tan30 * map.ColumnX(c)));
            using GridSpacing sp = GridSpacing.FromRaster(raster, Allocator.Persistent);
            GeoPoint a = raster.RasterToGeo(new double2(40.0, 150.0)), b = raster.RasterToGeo(new double2(360.0, 150.0));
            Profile p = ProfileSampler.Sample(raster, frame, sp, a, b);
            Assert.AreEqual(30.0, p.Metrics.MeanSlopeDeg, 0.1, "mean slope");
            Assert.AreEqual(30.0, p.Metrics.NetGradeDeg, 0.1, "net grade");
        }

        [Test]
        public void P3_SampleCount_EndpointsIncluded()
        {
            using DemRaster raster = Raster(300, 300, (c, r) => (float)Plane(c, r));
            using GridSpacing sp = GridSpacing.FromRaster(raster, Allocator.Persistent);
            LocalTangentPlane frame = Frame(raster);
            GeoPoint a = raster.RasterToGeo(new double2(10.2, 20.4)), b = raster.RasterToGeo(new double2(250.7, 140.1));
            Profile p = ProfileSampler.Sample(raster, frame, sp, a, b);
            double d = p.Metrics.Distance;
            Assert.AreEqual((int)Math.Ceiling(d / p.Step) + 1, p.Count, "N = ceil(D/step) + 1");
            Assert.AreEqual(0.0, p.Distance[0]);
            Assert.AreEqual(d, p.Distance[p.Count - 1], 1e-9);
            double2 ua = raster.GeoToRaster(a), ub = raster.GeoToRaster(b);
            Assert.AreEqual(raster.SampleBilinear(ua.x, ua.y), p.Elevation[0], "A included");
            Assert.AreEqual(raster.SampleBilinear(ub.x, ub.y), p.Elevation[p.Count - 1], "B included");
            Assert.LessOrEqual(d / (p.Count - 1), p.Step + 1e-9, "spacing ≤ step");
        }

        static double Haversine(GeoPoint a, GeoPoint b)
        {
            const double R = 6371008.8, d2r = Math.PI / 180.0;
            double dLat = (b.Lat - a.Lat) * d2r, dLon = (b.Lon - a.Lon) * d2r;
            double h = Math.Sin(dLat / 2) * Math.Sin(dLat / 2) + Math.Cos(a.Lat * d2r) * Math.Cos(b.Lat * d2r) * Math.Sin(dLon / 2) * Math.Sin(dLon / 2);
            return 2 * R * Math.Asin(Math.Sqrt(h));
        }
    }
}
