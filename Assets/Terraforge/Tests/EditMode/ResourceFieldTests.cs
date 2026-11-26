using System;
using NUnit.Framework;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Editor;
using Terraforge.Geo;
using Terraforge.Rendering;
using Unity.Collections;
using Unity.Mathematics;
using UnityEditor;
using UnityEngine;

namespace Terraforge.Tests
{
    /// <summary>T3.6: SIMULATED resource field is a pure function of the seed, on CPU and GPU alike.</summary>
    public class ResourceFieldTests
    {
        static float3[] RandomPoints(int n)
        {
            var rng = new System.Random(42);
            var p = new float3[n];
            for (int i = 0; i < n; i++)
                p[i] = new float3((float)(rng.NextDouble() * 28000 - 14000), (float)(rng.NextDouble() * 4000), (float)(rng.NextDouble() * 20000 - 10000));
            return p;
        }

        [Test]
        public void T3_6_SameSeed_SameField_DifferentSeed_Differs()
        {
            float3[] pts = RandomPoints(500);
            int differ = 0;
            foreach (float3 p in pts)
            {
                float a = ResourceFieldMath.Sample(1337u, p);
                Assert.AreEqual(a, ResourceFieldMath.Sample(1337u, p), "same seed → identical value");
                Assert.That(a >= 0f && a <= 1f, $"value {a} in [0,1]");
                if (Math.Abs(a - ResourceFieldMath.Sample(1338u, p)) > 1e-3f) differ++;
            }
            Assert.Greater(differ, 450, "a different seed gives a different field");
        }

        static ComputeShader Compute() =>
            AssetDatabase.LoadAssetAtPath<ComputeShader>(SceneBuilder.ResourceComputePath) ?? throw new InvalidOperationException("compute shader missing");

        [Test]
        public void T3_6_Gpu_MatchesCpuReference_AndIsDeterministic()
        {
            Assert.IsTrue(SystemInfo.supportsComputeShaders, "test step runs with a graphics device");
            ComputeShader cs = Compute();
            int k = cs.FindKernel("CSSample");
            float3[] pts = RandomPoints(1024);
            using var input = new GraphicsBuffer(GraphicsBuffer.Target.Structured, pts.Length, 12);
            using var output = new GraphicsBuffer(GraphicsBuffer.Target.Structured, pts.Length, 4);
            input.SetData(pts);
            float[] Run(uint seed)
            {
                cs.SetInt("_TF_Seed", unchecked((int)seed));
                cs.SetInt("_TF_SampleCount", pts.Length);
                cs.SetBuffer(k, "_TF_SampleIn", input);
                cs.SetBuffer(k, "_TF_SampleOut", output);
                cs.Dispatch(k, (pts.Length + 63) / 64, 1, 1);
                var r = new float[pts.Length];
                output.GetData(r);
                return r;
            }
            float[] g1 = Run(1337u), g2 = Run(1337u);
            double maxErr = 0;
            for (int i = 0; i < pts.Length; i++)
            {
                Assert.AreEqual(g1[i], g2[i], "GPU: same seed → identical value");
                maxErr = Math.Max(maxErr, Math.Abs(g1[i] - ResourceFieldMath.Sample(1337u, pts[i])));
            }
            Assert.Less(maxErr, 1e-4, $"GPU vs CPU max error {maxErr}");
        }

        [Test]
        public void T3_6_Generate_OnRealDem_PointCountMatchesCpu_AndRepeats()
        {
            using DemRaster r = DemLoader.Load(DemLoader.DefaultDirectory, Allocator.Persistent, out DatasetMetadata meta);
            var frame = new LocalTangentPlane(meta.bbox_actual.Center);
            var map = new RasterLocalMap(r, frame);
            var sectors = new SectorGrid(SectorLayout.NorthWestLocal(meta.bbox_actual, frame), map);
            var mat = AssetDatabase.LoadAssetAtPath<Material>(SceneBuilder.ResourceMaterialPath);
            using var f = new ResourceFieldRenderer(Compute(), mat, r, map, (float)meta.elevation_max);
            f.Generate(1337u, sectors);
            int gpu1 = f.ReadPointCount();
            f.Generate(1337u, sectors);
            int gpu2 = f.ReadPointCount();
            Assert.AreEqual(gpu1, gpu2, "same seed → same point count");

            int cpu = 0;
            float s = ResourceFieldMath.ColumnSpacingM;
            int nx = (int)Math.Floor((map.MaxX - map.MinX) / s), nz = (int)Math.Floor((map.MaxZ - map.MinZ) / s);
            for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                double x = map.MinX + (ix + 0.5) * s, z = map.MaxZ - (iz + 0.5) * s;
                double2 uv = map.LocalToRaster(x, z);
                float h = r.SampleBilinear(uv.x, uv.y);
                if (float.IsNaN(h)) continue;
                for (int k = 0; k < ResourceFieldMath.Layers; k++)
                    if (ResourceFieldMath.Sample(1337u, new float3((float)x, h - (k + 0.5f) * ResourceFieldMath.LayerStepM, (float)z)) > ResourceFieldMath.Threshold) cpu++;
            }
            Assert.Greater(cpu, 0);
            Assert.LessOrEqual(Math.Abs(gpu1 - cpu), Math.Max(2, cpu / 1000), $"GPU {gpu1} vs CPU {cpu} points (threshold ties only)");
            Assert.AreEqual(nx * nz * ResourceFieldMath.Layers, f.VoxelCount);
            Debug.Log($"T3.6 voxels {f.VoxelCount}, points gpu {gpu1} cpu {cpu}");
        }
    }
}
