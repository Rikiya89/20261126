using System;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Collections;

namespace Terraforge.Analysis
{
    /// <summary>Per-row ground spacing in metres (PLAN.md §3.1). Index = raster row, row 0 = north.</summary>
    public sealed class GridSpacing : IDisposable
    {
        public NativeArray<double> Dx;
        public NativeArray<double> Dy;
        public int Rows => Dx.Length;

        GridSpacing(int rows, Allocator allocator)
        {
            if (rows < 2) throw new ArgumentException("need at least 2 rows", nameof(rows));
            Dx = new NativeArray<double>(rows, allocator, NativeArrayOptions.UninitializedMemory);
            Dy = new NativeArray<double>(rows, allocator, NativeArrayOptions.UninitializedMemory);
        }

        /// <summary>dx_r = N(φ_r)·cos φ_r·Δλ; dy_r = M(φ_r)·(φ_{r−1} − φ_{r+1})/2, one-sided at the first/last row.</summary>
        public static GridSpacing FromRaster(DemRaster raster, Allocator allocator)
        {
            int h = raster.Height;
            var phi = new double[h];
            for (int r = 0; r < h; r++)
                phi[r] = WebMercator.PixelToLat(raster.PixelOriginY + r + 0.5) * (Math.PI / 180.0);

            var g = new GridSpacing(h, allocator);
            for (int r = 0; r < h; r++)
            {
                double dphi = r == 0 ? phi[0] - phi[1]
                            : r == h - 1 ? phi[h - 2] - phi[h - 1]
                            : (phi[r - 1] - phi[r + 1]) * 0.5;
                g.Dx[r] = Ellipsoid.PrimeVerticalRadius(phi[r]) * Math.Cos(phi[r]) * WebMercator.DeltaLambda;
                g.Dy[r] = Ellipsoid.MeridianRadius(phi[r]) * dphi;
            }
            return g;
        }

        /// <summary>Constant spacing for synthetic grids (tests).</summary>
        public static GridSpacing Uniform(int rows, double dx, double dy, Allocator allocator)
        {
            var g = new GridSpacing(rows, allocator);
            for (int r = 0; r < rows; r++) { g.Dx[r] = dx; g.Dy[r] = dy; }
            return g;
        }

        public void Dispose()
        {
            if (Dx.IsCreated) Dx.Dispose();
            if (Dy.IsCreated) Dy.Dispose();
        }
    }
}
