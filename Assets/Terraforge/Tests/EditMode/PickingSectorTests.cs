using System;
using NUnit.Framework;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Geo;
using Terraforge.Interaction;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;

namespace Terraforge.Tests
{
    /// <summary>T1.7 (K1) picking and T1.8 (K2) sector stats on the real dataset.</summary>
    public class PickingSectorTests
    {
        DemRaster _raster;
        DatasetMetadata _meta;
        LocalTangentPlane _frame;
        GridSpacing _spacing;
        TerrainAnalysis _analysis;
        RasterLocalMap _map;
        SectorGrid _grid;
        int _sc, _sr;

        [OneTimeSetUp]
        public void Load()
        {
            _raster = DemLoader.Load(DemLoader.DefaultDirectory, Allocator.Persistent, out _meta);
            _frame = new LocalTangentPlane(_meta.bbox_actual.Center);
            _spacing = GridSpacing.FromRaster(_raster, Allocator.Persistent);
            _analysis = TerrainAnalysis.Compute(_raster.Heights, _raster.NoDataMask, _raster.Width, _raster.Height, _spacing, Allocator.Persistent);
            _map = new RasterLocalMap(_raster, _frame);
            _grid = new SectorGrid(SectorLayout.NorthWestLocal(_meta.bbox_actual, _frame), _map);
            float best = float.NegativeInfinity;
            for (int r = 0; r < _raster.Height; r++)
            for (int c = 0; c < _raster.Width; c++)
                if (!_raster.IsNoData(c, r) && _raster.Get(c, r) > best) { best = _raster.Get(c, r); _sc = c; _sr = r; }
        }

        [OneTimeTearDown]
        public void Release()
        {
            _analysis?.Dispose();
            _spacing?.Dispose();
            _raster?.Dispose();
        }

        HeightfieldPicker Picker(float exaggeration) =>
            new HeightfieldPicker(_raster, _map, _analysis.Slope, _analysis.Aspect, _grid,
                                  (float)_meta.elevation_min, (float)_meta.elevation_max) { Exaggeration = exaggeration };

        // ---- raster ↔ local -----------------------------------------------------------------------

        [Test]
        public void RasterLocalMap_MatchesFrameAndRoundTrips()
        {
            var rnd = new System.Random(7);
            for (int k = 0; k < 200; k++)
            {
                int c = rnd.Next(_raster.Width), r = rnd.Next(_raster.Height);
                double3 l = _frame.ToLocal(_raster.CellCenterGeo(c, r));
                double2 m = _map.RasterToLocal(c, r);
                Assert.AreEqual(l.x, m.x, 1e-6, "x");
                Assert.AreEqual(l.z, m.y, 1e-6, "z");

                double u = rnd.NextDouble() * (_raster.Width - 1), v = rnd.NextDouble() * (_raster.Height - 1);
                double2 p = _map.RasterToLocal(u, v);
                double2 back = _map.LocalToRaster(p.x, p.y);
                Assert.AreEqual(u, back.x, 1e-7, "u");
                Assert.AreEqual(v, back.y, 1e-7, "v");
            }
        }

        // ---- K1 ------------------------------------------------------------------------------------

        [TestCase(1f)]
        [TestCase(1.5f)]
        [TestCase(3f)]
        public void K1_RayStraightDownOntoSummit_ElevationWithin1m(float exaggeration)
        {
            HeightfieldPicker picker = Picker(exaggeration);
            double2 local = _map.RasterToLocal(_sc, _sr);
            var ray = new Ray(new Vector3((float)local.x, 30000f, (float)local.y), Vector3.down);
            Assert.IsTrue(picker.Pick(ray, out PickResult hit), "no hit");

            float expected = _raster.SampleBilinear(_sc, _sr);
            Assert.AreEqual(expected, hit.Elevation, 1f, "picked elevation");
            Assert.AreEqual(expected, hit.World.y / exaggeration, 1f, "hit height / exaggeration");
            Assert.AreEqual(_analysis.Slope[_sr * _raster.Width + _sc], hit.Slope, 0f, "slope from cached array");
            Assert.LessOrEqual(Haversine(hit.Geo, _raster.CellCenterGeo(_sc, _sr)), 2.0, "geo position");
        }

        [Test]
        public void K1_ObliqueRay_HitsTargetOnLakeYamanaka()
        {
            HeightfieldPicker picker = Picker(1.5f);
            double3 l = _frame.ToLocal(new GeoPoint(35.415, 138.865));
            PickResult target = picker.Probe(l.x, l.z);
            Vector3 dir = Quaternion.Euler(60f, 200f, 0f) * Vector3.forward;
            var ray = new Ray(target.World - dir * 20000f, dir);
            Assert.IsTrue(picker.Pick(ray, out PickResult hit), "no hit");
            Assert.Less(Vector3.Distance(target.World, hit.World), 5f);
        }

        [Test]
        public void K1_RayMissingTerrain_ReturnsFalse()
        {
            var ray = new Ray(new Vector3(0f, 20000f, 0f), Vector3.up);
            Assert.IsFalse(Picker(1.5f).Pick(ray, out _));
        }

        // ---- sector grid / K2 ----------------------------------------------------------------------

        [Test]
        public void SectorGrid_IdFormatAndNorthWestOrigin()
        {
            Assert.AreEqual("SEC-0317", SectorGrid.FormatId(3, 17));
            Assert.AreEqual(0, _grid.IndexOf(_grid.OriginX + 1.0, _grid.OriginZ - 1.0));
            Assert.AreEqual(-1, _grid.IndexOf(_grid.OriginX - 1.0, _grid.OriginZ - 1.0));
            Vector4 rc = _grid.Rect(_grid.Cols + 2);
            Assert.AreEqual(_grid.OriginX + 2000.0, rc.x, 1e-2);
            Assert.AreEqual(_grid.OriginZ - 2000.0, rc.y, 1e-2);
            Assert.AreEqual(1000f, rc.z - rc.x, 1e-2f);
        }

        [Test]
        public void K2_SummitSector_StableAcrossRuns_AndEqualsBruteForce()
        {
            double2 summit = _map.RasterToLocal(_sc, _sr);
            int idx1, idx2;
            SectorStat s1, s2;
            using (var a = SectorStats.Compute(_raster, _analysis.Slope, _map, _grid, Allocator.Persistent))
            {
                idx1 = a.Grid.IndexOf(summit.x, summit.y);
                s1 = a.Stats[idx1];
            }
            var map2 = new RasterLocalMap(_raster, _frame);
            var grid2 = new SectorGrid(SectorLayout.NorthWestLocal(_meta.bbox_actual, _frame), map2);
            using (var b = SectorStats.Compute(_raster, _analysis.Slope, map2, grid2, Allocator.Persistent))
            {
                idx2 = b.Grid.IndexOf(summit.x, summit.y);
                s2 = b.Stats[idx2];
            }
            Assert.AreEqual(_grid.Id(idx1), grid2.Id(idx2), "sector ID stable");
            Assert.AreEqual(s1, s2, "stats stable");
            TestContext.WriteLine($"summit sector {_grid.Id(idx1)}");

            // Brute force: independent membership test from per-cell frame.ToLocal over a window around the summit.
            double2 nw = SectorLayout.NorthWestLocal(_meta.bbox_actual, _frame);
            int row = (int)Math.Floor((nw.y - summit.y) / 1000.0), col = (int)Math.Floor((summit.x - nw.x) / 1000.0);
            Assert.AreEqual(row * _grid.Cols + col, idx1, "index");
            const int win = 300;
            int n = 0, steep = 0, nd = 0;
            double sumH = 0, sumS = 0;
            float mn = float.PositiveInfinity, mx = float.NegativeInfinity;
            for (int r = Math.Max(0, _sr - win); r < Math.Min(_raster.Height, _sr + win); r++)
            for (int c = Math.Max(0, _sc - win); c < Math.Min(_raster.Width, _sc + win); c++)
            {
                double3 l = _frame.ToLocal(_raster.CellCenterGeo(c, r));
                if ((int)Math.Floor((nw.y - l.z) / 1000.0) != row || (int)Math.Floor((l.x - nw.x) / 1000.0) != col) continue;
                Assert.IsTrue(Math.Abs(r - _sr) < win - 1 && Math.Abs(c - _sc) < win - 1, "window too small");
                if (_raster.IsNoData(c, r)) { nd++; continue; }
                float h = _raster.Get(c, r), s = _analysis.Slope[r * _raster.Width + c];
                n++; sumH += h; sumS += s;
                mn = Math.Min(mn, h); mx = Math.Max(mx, h);
                if (s > SectorStats.SteepSlopeDeg) steep++;
            }
            Assert.AreEqual(n, s1.Cells, "cells");
            Assert.AreEqual(nd, s1.NoDataCount, "nodata");
            Assert.AreEqual(mn, s1.MinElevation, "min");
            Assert.AreEqual(mx, s1.MaxElevation, "max");
            Assert.AreEqual(sumH / n, s1.MeanElevation, 1e-3, "mean elevation");
            Assert.AreEqual(sumS / n, s1.MeanSlope, 1e-3, "mean slope");
            Assert.AreEqual((double)steep / n, s1.SteepShare, 1e-6, "steep share");
            Assert.GreaterOrEqual(s1.MaxElevation, 3740f, "summit sector contains the summit");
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
