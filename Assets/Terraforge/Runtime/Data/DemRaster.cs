using System;
using Terraforge.Geo;
using Unity.Collections;
using Unity.Mathematics;

namespace Terraforge.Data
{
    /// <summary>
    /// Elevation raster on the native Web Mercator pixel grid. Row 0 = north.
    /// Pixel (c, r) has its centre at global pixel (X0 + c + 0.5, Y0 + r + 0.5) (PLAN.md §3.1).
    /// </summary>
    public sealed class DemRaster : IDisposable
    {
        public readonly int Width;
        public readonly int Height;
        public readonly long PixelOriginX;
        public readonly long PixelOriginY;
        public NativeArray<float> Heights;
        /// <summary>1 where the cell is NoData, else 0.</summary>
        public NativeArray<byte> NoDataMask;
        public readonly int NoDataCount;

        public DemRaster(int width, int height, long pixelOriginX, long pixelOriginY,
                         NativeArray<float> heights, float noDataValue, Allocator allocator)
        {
            if (heights.Length != width * height)
                throw new ArgumentException($"heights length {heights.Length} != {width}x{height}");
            Width = width;
            Height = height;
            PixelOriginX = pixelOriginX;
            PixelOriginY = pixelOriginY;
            Heights = heights;
            NoDataMask = new NativeArray<byte>(heights.Length, allocator, NativeArrayOptions.UninitializedMemory);
            int count = 0;
            for (int i = 0; i < heights.Length; i++)
            {
                float h = heights[i];
                bool nd = h == noDataValue || float.IsNaN(h);
                NoDataMask[i] = nd ? (byte)1 : (byte)0;
                if (nd) count++;
            }
            NoDataCount = count;
        }

        public int Index(int c, int r) => r * Width + c;
        public float Get(int c, int r) => Heights[r * Width + c];
        public bool IsNoData(int c, int r) => NoDataMask[r * Width + c] != 0;

        /// <summary>Geographic position of a pixel centre.</summary>
        public GeoPoint CellCenterGeo(int c, int r) =>
            WebMercator.PixelToGeo(PixelOriginX + c + 0.5, PixelOriginY + r + 0.5);

        /// <summary>Continuous raster coordinates (u = column, v = row), where integer values are pixel centres.</summary>
        public double2 GeoToRaster(GeoPoint p) => new double2(
            WebMercator.LonToPixel(p.Lon) - PixelOriginX - 0.5,
            WebMercator.LatToPixel(p.Lat) - PixelOriginY - 0.5);

        public GeoPoint RasterToGeo(double2 uv) =>
            WebMercator.PixelToGeo(PixelOriginX + uv.x + 0.5, PixelOriginY + uv.y + 0.5);

        /// <summary>Bilinear sample at raster coords (clamped to the raster). Returns NaN if any contributing cell is NoData.</summary>
        public float SampleBilinear(double u, double v)
        {
            u = math.clamp(u, 0.0, Width - 1);
            v = math.clamp(v, 0.0, Height - 1);
            int c0 = math.min((int)math.floor(u), Width - 2);
            int r0 = math.min((int)math.floor(v), Height - 2);
            double fu = u - c0, fv = v - r0;
            int i00 = Index(c0, r0);
            if ((NoDataMask[i00] | NoDataMask[i00 + 1] | NoDataMask[i00 + Width] | NoDataMask[i00 + Width + 1]) != 0)
                return float.NaN;
            double top = Heights[i00] * (1 - fu) + Heights[i00 + 1] * fu;
            double bot = Heights[i00 + Width] * (1 - fu) + Heights[i00 + Width + 1] * fu;
            return (float)(top * (1 - fv) + bot * fv);
        }

        public void Dispose()
        {
            if (Heights.IsCreated) Heights.Dispose();
            if (NoDataMask.IsCreated) NoDataMask.Dispose();
        }
    }
}
