using System;
using NUnit.Framework;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Geo;
using Terraforge.Rendering;
using Terraforge.Terrain;
using Unity.Collections;
using UnityEngine;

namespace Terraforge.Tests
{
    public class TerrainChunkTests
    {
        DemRaster _raster;
        DatasetMetadata _meta;
        LocalTangentPlane _frame;

        [OneTimeSetUp]
        public void Load()
        {
            _raster = DemLoader.Load(DemLoader.DefaultDirectory, Allocator.Persistent, out _meta);
            _frame = new LocalTangentPlane(_meta.bbox_actual.Center);
        }

        [OneTimeTearDown]
        public void Dispose() => _raster?.Dispose();

        [Test]
        public void T1_3_ChunkCountAndBounds_MatchRasterExtent()
        {
            using var b = new TerrainChunkBuilder(_raster, _frame, Allocator.Persistent);
            int qx = _raster.Width - 1, qz = _raster.Height - 1;
            Assert.AreEqual((qx + 255) / 256, b.ChunksX, "chunks X");
            Assert.AreEqual((qz + 255) / 256, b.ChunksZ, "chunks Z");
            Assert.AreEqual(b.ChunksX * b.ChunksZ, b.ChunkCount, "chunk count");

            long quads = 0;
            var union = new Bounds();
            bool first = true;
            for (int j = 0; j < b.ChunksZ; j++)
            for (int i = 0; i < b.ChunksX; i++)
            {
                ChunkRect ch = b.GetChunk(i, j);
                Assert.That(ch.QuadsX, Is.InRange(1, 256), $"chunk {i},{j} quads X");
                Assert.That(ch.QuadsZ, Is.InRange(1, 256), $"chunk {i},{j} quads Z");
                if (i > 0) Assert.AreEqual(b.GetChunk(i - 1, j).C1, ch.C0, "shared column edge");
                if (j > 0) Assert.AreEqual(b.GetChunk(i, j - 1).R1, ch.R0, "shared row edge");
                quads += (long)ch.QuadsX * ch.QuadsZ;
                Bounds cb = b.ComputeBounds(ch, 1f);
                if (first) { union = cb; first = false; } else union.Encapsulate(cb);
            }
            Assert.AreEqual((long)qx * qz, quads, "every quad covered exactly once");

            // Raster extent: pixel-centre corners in the local frame, computed independently of the builder.
            RasterExtent(out double west, out double east, out double south, out double north);
            Assert.AreEqual(west, union.min.x, 0.01, "west");
            Assert.AreEqual(east, union.max.x, 0.01, "east");
            Assert.AreEqual(south, union.min.z, 0.01, "south");
            Assert.AreEqual(north, union.max.z, 0.01, "north");
            Assert.AreEqual(_raster.Width * _meta.mean_dx_m, east - west, 0.01 * (east - west), "E-W extent ≈ W·dx");
            Assert.AreEqual(_raster.Height * _meta.mean_dy_m, north - south, 0.01 * (north - south), "N-S extent ≈ H·dy");
        }

        void RasterExtent(out double west, out double east, out double south, out double north)
        {
            var nw = _frame.ToLocal(_raster.CellCenterGeo(0, 0));
            var se = _frame.ToLocal(_raster.CellCenterGeo(_raster.Width - 1, _raster.Height - 1));
            west = nw.x; north = nw.z; east = se.x; south = se.z;
        }

        [Test]
        public void ChunkMesh_AllLods_CountsIndicesAndUpwardWinding()
        {
            using var b = new TerrainChunkBuilder(_raster, _frame, Allocator.Persistent);
            ChunkRect last = b.GetChunk(b.ChunksX - 1, b.ChunksZ - 1); // partial chunk
            foreach (ChunkRect ch in new[] { b.GetChunk(0, 0), last })
            for (int lod = 0; lod < TerrainChunkBuilder.LodCount; lod++)
            {
                Mesh m = b.BuildMesh(ch, lod, 1f, keepReadable: true);
                try
                {
                    int s = TerrainChunkBuilder.LodStrides[lod];
                    int nx = TerrainChunkBuilder.SampleCount(ch.QuadsX, s), nz = TerrainChunkBuilder.SampleCount(ch.QuadsZ, s);
                    Assert.AreEqual(nx * nz + 2 * (nx + nz), m.vertexCount, $"verts lod {lod}");
                    int[] tri = m.triangles;
                    Assert.AreEqual(((nx - 1) * (nz - 1) + 2 * ((nx - 1) + (nz - 1))) * 6, tri.Length, $"indices lod {lod}");
                    Vector3[] v = m.vertices;
                    foreach (int t in tri) Assert.That(t, Is.InRange(0, v.Length - 1));

                    // First surface triangle faces +Y; last surface vertex sits on the chunk's SE corner.
                    Vector3 n = Vector3.Cross(v[tri[1]] - v[tri[0]], v[tri[2]] - v[tri[0]]);
                    Assert.Greater(n.y, 0f, "surface winding faces up");
                    Vector3 se = v[nx * nz - 1];
                    Assert.AreEqual(b.ColumnX[ch.C1], se.x, 1e-3f);
                    Assert.AreEqual(b.RowZ[ch.R1], se.z, 1e-3f);
                    Assert.AreEqual(_raster.Get(ch.C1, ch.R1), se.y, 1e-3f, "raw (unexaggerated) height");
                }
                finally { UnityEngine.Object.DestroyImmediate(m); }
            }
        }

        [Test]
        public void S7_TerrainExaggeration1xVs3x_AnalysisAndMeshUnchanged()
        {
            using var spacing = GridSpacing.FromRaster(_raster, Allocator.Persistent);
            var shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Hidden/InternalErrorShader");
            var mat = new Material(shader);
            var go = new GameObject("TF_TestTerrain");
            try
            {
                var tr = go.AddComponent<TerrainRenderer>();
                tr.Init(_raster, _frame, mat);
                ChunkRect ch = tr.Builder.GetChunk(5, 5);

                tr.SetExaggeration(1f);
                using var a1 = TerrainAnalysis.Compute(_raster.Heights, _raster.NoDataMask, _raster.Width, _raster.Height, spacing, Allocator.Persistent);
                Mesh m1 = tr.Builder.BuildMesh(ch, 0, TerrainRenderer.MaxExaggeration, keepReadable: true);

                tr.SetExaggeration(3f);
                Assert.AreEqual(3f, mat.GetFloat(ShaderIds.Exaggeration), "uniform set");
                using var a3 = TerrainAnalysis.Compute(_raster.Heights, _raster.NoDataMask, _raster.Width, _raster.Height, spacing, Allocator.Persistent);
                Mesh m3 = tr.Builder.BuildMesh(ch, 0, TerrainRenderer.MaxExaggeration, keepReadable: true);

                CollectionAssert.AreEqual(a1.Slope.Reinterpret<int>(4).ToArray(), a3.Slope.Reinterpret<int>(4).ToArray(), "slope");
                CollectionAssert.AreEqual(a1.Aspect.Reinterpret<int>(4).ToArray(), a3.Aspect.Reinterpret<int>(4).ToArray(), "aspect");
                CollectionAssert.AreEqual(m1.vertices, m3.vertices, "mesh vertices");
                Assert.AreEqual(m1.bounds, m3.bounds, "mesh bounds");
                UnityEngine.Object.DestroyImmediate(m1);
                UnityEngine.Object.DestroyImmediate(m3);
            }
            finally
            {
                go.GetComponent<TerrainRenderer>()?.Release();
                UnityEngine.Object.DestroyImmediate(go);
                UnityEngine.Object.DestroyImmediate(mat);
            }
        }
    }

    public class LodSelectorTests
    {
        static readonly float[] T = { 3000f, 7000f, 15000f };
        const float H = 0.15f;

        [TestCase(0f, 0)] [TestCase(1000f, 0)] [TestCase(3000f, 1)] [TestCase(6999f, 1)]
        [TestCase(7000f, 2)] [TestCase(20000f, 3)] [TestCase(1e9f, 3)]
        public void Initial_PicksPlainBand(float d, int expected) => Assert.AreEqual(expected, LodSelector.SelectLod(d, -1, T, H));

        [TestCase(3200f, 0, 0)] [TestCase(3500f, 0, 1)]   // coarsen only past 3000·1.15 = 3450
        [TestCase(2800f, 1, 1)] [TestCase(2500f, 1, 0)]   // refine only below 3000·0.85 = 2550
        [TestCase(7500f, 2, 2)] [TestCase(5900f, 2, 1)]   // 7000·0.85 = 5950
        public void Hysteresis_DeadBand(float d, int current, int expected) =>
            Assert.AreEqual(expected, LodSelector.SelectLod(d, current, T, H));

        [TestCase(50000f, 0, 3)] [TestCase(100f, 3, 0)] [TestCase(9000f, 0, 2)]
        public void LargeJumps_SkipLevels(float d, int current, int expected) =>
            Assert.AreEqual(expected, LodSelector.SelectLod(d, current, T, H));

        [Test]
        public void Oscillation_AroundThreshold_DoesNotFlicker()
        {
            foreach (int start in new[] { 0, 1 })
            {
                int lod = start;
                for (int k = 0; k < 20; k++)
                    lod = LodSelector.SelectLod(k % 2 == 0 ? 2990f : 3010f, lod, T, H);
                Assert.AreEqual(start, lod, $"started at {start}");
            }
        }
    }
}
