using System;
using NUnit.Framework;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Rendering;
using Unity.Collections;
using UnityEngine;

namespace Terraforge.Tests
{
    public class DerivativesTests
    {
        const int N = 9;
        const int Mid = N / 2;
        static readonly double Tan30 = Math.Tan(Math.PI / 6);

        /// <summary>Plane h = t·(ue·east + un·north) on an N×N grid. Row 0 = north, so north = −r·dy.</summary>
        static TerrainAnalysis Plane(double t, double ue, double un, double dx = 10, double dy = 10)
        {
            var heights = new NativeArray<float>(N * N, Allocator.TempJob);
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
                heights[r * N + c] = (float)(1000.0 + t * (ue * c * dx + un * (-r * dy)));
            using var spacing = GridSpacing.Uniform(N, dx, dy, Allocator.TempJob);
            var a = TerrainAnalysis.Compute(heights, mask, N, N, spacing, Allocator.TempJob);
            heights.Dispose();
            mask.Dispose();
            return a;
        }

        static double AngDiff(double a, double b) => Math.Abs(((a - b) % 360 + 540) % 360 - 180);

        static void AssertSlopeAspect(TerrainAnalysis a, double slope, double aspect, double slopeTol, double aspectTol)
        {
            int i = Mid * N + Mid;
            Assert.AreEqual(slope, a.Slope[i], slopeTol, "slope");
            Assert.LessOrEqual(AngDiff(a.Aspect[i], aspect), aspectTol, $"aspect {a.Aspect[i]} vs {aspect}");
        }

        [Test]
        public void S1_PlaneRisingEast30_Slope30_Aspect270()
        {
            using var a = Plane(Tan30, 1, 0);
            AssertSlopeAspect(a, 30.0, 270.0, 0.05, 0.1);
        }

        [Test]
        public void S2_PlaneRisingNorth_Aspect180()
        {
            using var a = Plane(Math.Tan(Math.PI / 9), 0, 1);
            AssertSlopeAspect(a, 20.0, 180.0, 0.05, 0.1);
        }

        [Test]
        public void S3_PlaneRisingSouth_Aspect0()
        {
            using var a = Plane(Math.Tan(Math.PI / 9), 0, -1);
            AssertSlopeAspect(a, 20.0, 0.0, 0.05, 0.1);
        }

        [Test]
        public void S4_PlaneRisingWest_Aspect90()
        {
            using var a = Plane(Math.Tan(Math.PI / 9), -1, 0);
            AssertSlopeAspect(a, 20.0, 90.0, 0.05, 0.1);
        }

        [Test]
        public void S5_Flat_Slope0_AspectMinus1()
        {
            using var a = Plane(0, 0, 0);
            for (int i = 0; i < N * N; i++)
            {
                Assert.AreEqual(0f, a.Slope[i], $"slope[{i}]");
                Assert.AreEqual(DerivativesJob.FlatAspect, a.Aspect[i], $"aspect[{i}]");
            }
        }

        [TestCase(1.0, 0.0)]
        [TestCase(0.0, 1.0)]
        [TestCase(0.70710678118654757, 0.70710678118654757)]
        public void S6_AnisotropicSpacing_Slope30(double ue, double un)
        {
            using var a = Plane(Tan30, ue, un, dx: 7.80, dy: 7.77);
            Assert.AreEqual(30.0, a.Slope[Mid * N + Mid], 0.05, "slope");
        }

        [Test]
        public void NoData_PropagatesToWindowOnly()
        {
            var heights = new NativeArray<float>(N * N, Allocator.TempJob);
            var mask = new NativeArray<byte>(N * N, Allocator.TempJob);
            mask[Mid * N + Mid] = 1;
            using var spacing = GridSpacing.Uniform(N, 10, 10, Allocator.TempJob);
            using var a = TerrainAnalysis.Compute(heights, mask, N, N, spacing, Allocator.TempJob);
            heights.Dispose();
            mask.Dispose();
            for (int r = 0; r < N; r++)
            for (int c = 0; c < N; c++)
            {
                bool inWindow = Math.Abs(r - Mid) <= 1 && Math.Abs(c - Mid) <= 1;
                Assert.AreEqual(inWindow, float.IsNaN(a.Slope[r * N + c]), $"slope NaN at ({c},{r})");
                Assert.AreEqual(inWindow, float.IsNaN(a.Aspect[r * N + c]), $"aspect NaN at ({c},{r})");
            }
        }

        [Test]
        public void Textures_UploadedOnce_HalfFormats()
        {
            using var a = Plane(Tan30, 1, 0);
            a.UploadTextures();
            Assert.AreEqual(TextureFormat.RHalf, a.SlopeTexture.format);
            Assert.AreEqual(TextureFormat.RGHalf, a.GradientTexture.format);
            Assert.AreEqual(N, a.SlopeTexture.width);
            Assert.AreEqual(N, a.GradientTexture.height);
            Assert.IsFalse(a.SlopeTexture.isReadable, "CPU copy should be released after upload");
            Assert.Throws<InvalidOperationException>(a.UploadTextures);
        }

        [Test]
        public void S7_Exaggeration1xVs3x_AnalysisByteIdentical()
        {
            using DemRaster raster = DemLoader.Load(DemLoader.DefaultDirectory, Allocator.Persistent, out _);
            using var spacing = GridSpacing.FromRaster(raster, Allocator.Persistent);
            float prev = Shader.GetGlobalFloat(ShaderIds.Exaggeration);
            try
            {
                Shader.SetGlobalFloat(ShaderIds.Exaggeration, 1f);
                using var a1 = TerrainAnalysis.Compute(raster.Heights, raster.NoDataMask, raster.Width, raster.Height, spacing, Allocator.Persistent);
                Shader.SetGlobalFloat(ShaderIds.Exaggeration, 3f);
                using var a3 = TerrainAnalysis.Compute(raster.Heights, raster.NoDataMask, raster.Width, raster.Height, spacing, Allocator.Persistent);

                AssertBytesEqual(a1.Slope.Reinterpret<int>(4), a3.Slope.Reinterpret<int>(4), "slope");
                AssertBytesEqual(a1.Aspect.Reinterpret<int>(4), a3.Aspect.Reinterpret<int>(4), "aspect");
                AssertBytesEqual(a1.Gradient.Reinterpret<int>(8), a3.Gradient.Reinterpret<int>(8), "gradient");
            }
            finally
            {
                Shader.SetGlobalFloat(ShaderIds.Exaggeration, prev);
            }
        }

        static void AssertBytesEqual(NativeArray<int> x, NativeArray<int> y, string what)
        {
            Assert.AreEqual(x.Length, y.Length, $"{what} length");
            for (int i = 0; i < x.Length; i++)
                if (x[i] != y[i]) Assert.Fail($"{what} differs at {i}");
        }
    }
}
