using Unity.Mathematics;
using UnityEngine;

namespace Terraforge.Analysis
{
    /// <summary>
    /// §3.5 sector grid: 1 km cells in the local frame, north-aligned, anchored at the bbox NW corner.
    /// Row counts from the north, column from the west. ID = SEC-RRCC.
    /// </summary>
    public sealed class SectorGrid
    {
        public readonly double OriginX, OriginZ, CellSize;
        public readonly int Cols, Rows;
        readonly string[] _ids;

        public SectorGrid(double2 northWestLocal, RasterLocalMap map, double cellSize = SectorLayout.CellSizeM)
        {
            OriginX = northWestLocal.x;
            OriginZ = northWestLocal.y;
            CellSize = cellSize;
            Cols = math.max(1, (int)math.ceil((map.MaxX - OriginX) / cellSize));
            Rows = math.max(1, (int)math.ceil((OriginZ - map.MinZ) / cellSize));
            _ids = new string[Cols * Rows];
            for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
                _ids[r * Cols + c] = FormatId(r, c);
        }

        public int Count => Cols * Rows;

        public static string FormatId(int row, int col) => $"SEC-{row:D2}{col:D2}";

        public string Id(int index) => index >= 0 && index < _ids.Length ? _ids[index] : null;

        public int Col(double x) => (int)math.floor((x - OriginX) / CellSize);
        public int Row(double z) => (int)math.floor((OriginZ - z) / CellSize);

        /// <summary>Sector index for a local point, or −1 outside the grid.</summary>
        public int IndexOf(double x, double z)
        {
            int c = Col(x), r = Row(z);
            return c >= 0 && c < Cols && r >= 0 && r < Rows ? r * Cols + c : -1;
        }

        /// <summary>(minX, minZ, maxX, maxZ) in local metres, as the terrain shader expects.</summary>
        public Vector4 Rect(int index)
        {
            if (index < 0 || index >= Count) return Vector4.zero;
            int r = index / Cols, c = index % Cols;
            double minX = OriginX + c * CellSize, maxZ = OriginZ - r * CellSize;
            return new Vector4((float)minX, (float)(maxZ - CellSize), (float)(minX + CellSize), (float)maxZ);
        }
    }
}
