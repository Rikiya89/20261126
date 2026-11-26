using System;
using Terraforge.Data;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Terraforge.Analysis
{
    public struct SectorStat
    {
        public float MinElevation, MaxElevation, MeanElevation;
        public float MeanSlope;
        /// <summary>Fraction (0–1) of valid cells with slope above <see cref="SectorStats.SteepSlopeDeg"/>.</summary>
        public float SteepShare;
        public int Cells, NoDataCount;
    }

    /// <summary>
    /// §3.5 cached per-sector statistics, computed once at load by a single-pass Burst job.
    /// A cell belongs to the sector containing its centre. NoData cells only count toward <see cref="SectorStat.NoDataCount"/>.
    /// </summary>
    public sealed class SectorStats : IDisposable
    {
        public const float SteepSlopeDeg = 30f;

        public NativeArray<SectorStat> Stats;
        public readonly SectorGrid Grid;
        JobHandle _handle;
        NativeArray<int> _colSector, _rowSector;

        SectorStats(SectorGrid grid) { Grid = grid; }

        public static SectorStats Schedule(DemRaster raster, NativeArray<float> slope, RasterLocalMap map, SectorGrid grid,
                                           Allocator allocator, JobHandle dependsOn = default)
        {
            var s = new SectorStats(grid)
            {
                Stats = new NativeArray<SectorStat>(grid.Count, allocator),
                _colSector = new NativeArray<int>(raster.Width, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
                _rowSector = new NativeArray<int>(raster.Height, Allocator.Persistent, NativeArrayOptions.UninitializedMemory),
            };
            for (int c = 0; c < raster.Width; c++)
            {
                int col = grid.Col(map.ColumnX(c));
                s._colSector[c] = col >= 0 && col < grid.Cols ? col : -1;
            }
            for (int r = 0; r < raster.Height; r++)
            {
                int row = grid.Row(map.RowZ(r));
                s._rowSector[r] = row >= 0 && row < grid.Rows ? row : -1;
            }
            s._handle = new SectorStatsJob
            {
                Heights = raster.Heights, NoData = raster.NoDataMask, Slope = slope,
                ColSector = s._colSector, RowSector = s._rowSector,
                Width = raster.Width, Height = raster.Height, Cols = grid.Cols,
                Stats = s.Stats,
            }.Schedule(dependsOn);
            return s;
        }

        public static SectorStats Compute(DemRaster raster, NativeArray<float> slope, RasterLocalMap map, SectorGrid grid, Allocator allocator)
        {
            SectorStats s = Schedule(raster, slope, map, grid, allocator);
            s.Complete();
            return s;
        }

        public bool IsCompleted => _handle.IsCompleted;

        public void Complete()
        {
            _handle.Complete();
            if (_colSector.IsCreated) _colSector.Dispose();
            if (_rowSector.IsCreated) _rowSector.Dispose();
        }

        public void Dispose()
        {
            Complete();
            if (Stats.IsCreated) Stats.Dispose();
        }

        [BurstCompile]
        struct SectorStatsJob : IJob
        {
            [ReadOnly] public NativeArray<float> Heights;
            [ReadOnly] public NativeArray<byte> NoData;
            [ReadOnly] public NativeArray<float> Slope;
            [ReadOnly] public NativeArray<int> ColSector, RowSector;
            public int Width, Height, Cols;
            public NativeArray<SectorStat> Stats;

            public void Execute()
            {
                int n = Stats.Length;
                var sumH = new NativeArray<double>(n, Allocator.Temp);
                var sumS = new NativeArray<double>(n, Allocator.Temp);
                var slopeN = new NativeArray<int>(n, Allocator.Temp);
                var steep = new NativeArray<int>(n, Allocator.Temp);
                var cells = new NativeArray<int>(n, Allocator.Temp);
                var nd = new NativeArray<int>(n, Allocator.Temp);
                var mn = new NativeArray<float>(n, Allocator.Temp);
                var mx = new NativeArray<float>(n, Allocator.Temp);
                for (int k = 0; k < n; k++) { mn[k] = float.PositiveInfinity; mx[k] = float.NegativeInfinity; }

                for (int r = 0; r < Height; r++)
                {
                    int row = RowSector[r];
                    if (row < 0) continue;
                    for (int c = 0; c < Width; c++)
                    {
                        int col = ColSector[c];
                        if (col < 0) continue;
                        int k = row * Cols + col;
                        int i = r * Width + c;
                        if (NoData[i] != 0) { nd[k]++; continue; }
                        float h = Heights[i];
                        cells[k]++;
                        sumH[k] += h;
                        if (h < mn[k]) mn[k] = h;
                        if (h > mx[k]) mx[k] = h;
                        float s = Slope[i];
                        if (!float.IsNaN(s))
                        {
                            slopeN[k]++;
                            sumS[k] += s;
                            if (s > SteepSlopeDeg) steep[k]++;
                        }
                    }
                }

                for (int k = 0; k < n; k++)
                {
                    bool any = cells[k] > 0;
                    Stats[k] = new SectorStat
                    {
                        MinElevation = any ? mn[k] : float.NaN,
                        MaxElevation = any ? mx[k] : float.NaN,
                        MeanElevation = any ? (float)(sumH[k] / cells[k]) : float.NaN,
                        MeanSlope = slopeN[k] > 0 ? (float)(sumS[k] / slopeN[k]) : float.NaN,
                        SteepShare = slopeN[k] > 0 ? (float)steep[k] / slopeN[k] : float.NaN,
                        Cells = cells[k],
                        NoDataCount = nd[k],
                    };
                }
            }
        }
    }
}
