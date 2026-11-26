using System;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Mathematics;

namespace Terraforge.Analysis
{
    /// <summary>
    /// Raster (u = column, v = row, integers at pixel centres) ↔ local (east X, north Z) metres, in double.
    /// The §3.1 local frame is separable: east depends only on the column, north only on the row, so two 1-D tables suffice.
    /// Columns are exactly linear (east ∝ λ); rows are monotonic but not linear (Mercator), so rows use a bracketed search.
    /// </summary>
    public sealed class RasterLocalMap
    {
        public readonly int Width, Height;
        readonly double[] _colX;
        readonly double[] _rowZ;
        readonly double _dColX, _dRowZ;

        public RasterLocalMap(DemRaster raster, LocalTangentPlane frame)
        {
            if (raster.Width < 2 || raster.Height < 2) throw new ArgumentException("raster must be at least 2×2");
            Width = raster.Width;
            Height = raster.Height;
            _colX = new double[Width];
            _rowZ = new double[Height];
            for (int c = 0; c < Width; c++) _colX[c] = frame.ToLocal(raster.CellCenterGeo(c, 0)).x;
            for (int r = 0; r < Height; r++) _rowZ[r] = frame.ToLocal(raster.CellCenterGeo(0, r)).z;
            _dColX = (_colX[Width - 1] - _colX[0]) / (Width - 1);
            _dRowZ = (_rowZ[Height - 1] - _rowZ[0]) / (Height - 1); // negative: row 0 is north
        }

        public double MinX => _colX[0];
        public double MaxX => _colX[Width - 1];
        public double MinZ => _rowZ[Height - 1];
        public double MaxZ => _rowZ[0];
        public double ColumnX(int c) => _colX[c];
        public double RowZ(int r) => _rowZ[r];
        /// <summary>Mean east-west / north-south pixel spacing in metres.</summary>
        public double MeanDx => _dColX;
        public double MeanDy => -_dRowZ;

        public bool Contains(double x, double z) => x >= MinX && x <= MaxX && z >= MinZ && z <= MaxZ;

        public double2 RasterToLocal(double u, double v) => new double2(Interp(_colX, u), Interp(_rowZ, v));

        /// <summary>Inverse of <see cref="RasterToLocal"/>; extrapolates linearly outside the raster.</summary>
        public double2 LocalToRaster(double x, double z) => new double2(Invert(_colX, _dColX, x), Invert(_rowZ, _dRowZ, z));

        static double Interp(double[] t, double s)
        {
            int n = t.Length;
            int i = (int)math.clamp(math.floor(s), 0, n - 2);
            return t[i] + (t[i + 1] - t[i]) * (s - i);
        }

        static double Invert(double[] t, double meanStep, double value)
        {
            int n = t.Length;
            int i = (int)math.clamp(math.floor((value - t[0]) / meanStep), 0, n - 2);
            // t is monotonic (increasing if meanStep > 0); walk to the bracketing interval.
            if (meanStep > 0)
            {
                while (i > 0 && value < t[i]) i--;
                while (i < n - 2 && value > t[i + 1]) i++;
            }
            else
            {
                while (i > 0 && value > t[i]) i--;
                while (i < n - 2 && value < t[i + 1]) i++;
            }
            return i + (value - t[i]) / (t[i + 1] - t[i]);
        }
    }
}
