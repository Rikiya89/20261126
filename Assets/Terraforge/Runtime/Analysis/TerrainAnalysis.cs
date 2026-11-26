using System;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Terraforge.Analysis
{
    /// <summary>
    /// Cached slope/aspect/gradient for one raster (PLAN.md §1 Analysis engine, §3.2). Computed once at load.
    /// Takes heights only: there is no exaggeration input, so exaggeration cannot reach analysis data (S7).
    /// Textures: SlopeTexture R16F (°, bilinear) and GradientTexture RG16F (∂h/∂x, ∂h/∂y; bilinear, used for
    /// hillshade normals and per-pixel aspect without the 359°→0° interpolation seam). NaN = NoData.
    /// </summary>
    public sealed class TerrainAnalysis : IDisposable
    {
        public const int JobBatch = 1024;

        public readonly int Width;
        public readonly int Height;
        public NativeArray<float> Slope;
        public NativeArray<float> Aspect;
        public NativeArray<float2> Gradient;

        public Texture2D SlopeTexture { get; private set; }
        public Texture2D GradientTexture { get; private set; }

        JobHandle _handle;
        bool _scheduled;

        TerrainAnalysis(int width, int height, Allocator allocator)
        {
            Width = width;
            Height = height;
            int n = width * height;
            Slope = new NativeArray<float>(n, allocator, NativeArrayOptions.UninitializedMemory);
            Aspect = new NativeArray<float>(n, allocator, NativeArrayOptions.UninitializedMemory);
            Gradient = new NativeArray<float2>(n, allocator, NativeArrayOptions.UninitializedMemory);
        }

        /// <summary>Schedules the derivatives job. Call <see cref="Complete"/> before reading the arrays.</summary>
        public static TerrainAnalysis Schedule(NativeArray<float> heights, NativeArray<byte> noDataMask,
                                               int width, int height, GridSpacing spacing, Allocator allocator,
                                               JobHandle dependsOn = default)
        {
            if (width < 1 || height < 2 || heights.Length != width * height || noDataMask.Length != heights.Length)
                throw new ArgumentException($"bad raster {width}x{height}, heights {heights.Length}, mask {noDataMask.Length}");
            if (spacing.Rows != height)
                throw new ArgumentException($"spacing rows {spacing.Rows} != raster height {height}");

            var a = new TerrainAnalysis(width, height, allocator);
            a._handle = new DerivativesJob
            {
                Width = width,
                Height = height,
                Heights = heights,
                NoDataMask = noDataMask,
                Dx = spacing.Dx,
                Dy = spacing.Dy,
                Slope = a.Slope,
                Aspect = a.Aspect,
                Gradient = a.Gradient,
            }.Schedule(heights.Length, JobBatch, dependsOn);
            a._scheduled = true;
            return a;
        }

        public static TerrainAnalysis Compute(NativeArray<float> heights, NativeArray<byte> noDataMask,
                                              int width, int height, GridSpacing spacing, Allocator allocator)
        {
            var a = Schedule(heights, noDataMask, width, height, spacing, allocator);
            a.Complete();
            return a;
        }

        public bool IsCompleted => !_scheduled || _handle.IsCompleted;

        public void Complete()
        {
            if (!_scheduled) return;
            _handle.Complete();
            _scheduled = false;
        }

        /// <summary>Uploads the textures once; the CPU copies are released afterwards. Main thread only.</summary>
        public void UploadTextures()
        {
            if (SlopeTexture != null) throw new InvalidOperationException("textures already uploaded");
            Complete();

            int n = Width * Height;
            using var slopeHalf = new NativeArray<ushort>(n, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var gradHalf = new NativeArray<ushort>(2 * n, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            new HalfPackJob { Slope = Slope, Gradient = Gradient, SlopeHalf = slopeHalf, GradientHalf = gradHalf }
                .Schedule(n, JobBatch).Complete();

            SlopeTexture = MakeTexture("TF_Slope", TextureFormat.RHalf, slopeHalf);
            GradientTexture = MakeTexture("TF_Gradient", TextureFormat.RGHalf, gradHalf);
        }

        Texture2D MakeTexture(string name, TextureFormat format, NativeArray<ushort> data)
        {
            var tex = new Texture2D(Width, Height, format, mipChain: false, linear: true)
            {
                name = name,
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.DontSave,
            };
            tex.SetPixelData(data, 0);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        public void Dispose()
        {
            Complete();
            if (Slope.IsCreated) Slope.Dispose();
            if (Aspect.IsCreated) Aspect.Dispose();
            if (Gradient.IsCreated) Gradient.Dispose();
            DestroyTexture(SlopeTexture);
            DestroyTexture(GradientTexture);
            SlopeTexture = GradientTexture = null;
        }

        static void DestroyTexture(Texture2D t)
        {
            if (t == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(t);
            else UnityEngine.Object.DestroyImmediate(t);
        }
    }
}
