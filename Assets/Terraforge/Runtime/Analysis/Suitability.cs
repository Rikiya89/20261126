using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace Terraforge.Analysis
{
    /// <summary>User-set criteria of the §3.7 HYPOTHETICAL SCENARIO.</summary>
    public struct SuitabilityParams
    {
        public float SlopeMaxDeg, ElevMinM, ElevMaxM;

        public static SuitabilityParams Default => new SuitabilityParams { SlopeMaxDeg = 15f, ElevMinM = 800f, ElevMaxM = 2000f };

        public bool Equals(SuitabilityParams o) => SlopeMaxDeg == o.SlopeMaxDeg && ElevMinM == o.ElevMinM && ElevMaxM == o.ElevMaxM;
    }

    /// <summary>Per-cell class codes in <see cref="Suitability.Mask"/> (also the R8 texture value).</summary>
    public static class SuitabilityClass
    {
        public const byte Unsuitable = 0, Suitable = 1, Water = 2, NoData = 3;
    }

    /// <summary>
    /// §3.7 suitability (SCENARIO). A cell is suitable when slope ≤ S_max, elevation ∈ [E_min, E_max] and it is not water.
    /// Water = every cell of the 5×5 window has slope &lt; 0.5° AND the window's relief (max − min height) &lt; 0.5 m.
    /// Windows clamp at the raster edge (border replicate, as §3.2); a window touching NoData is never water.
    /// The water mask is computed once; the class mask and per-sector suitable share are re-run when parameters change.
    /// </summary>
    public sealed class Suitability : IDisposable
    {
        public const float WaterSlopeDeg = 0.5f;
        public const float WaterReliefM = 0.5f;
        public const int WaterWindow = 5;
        public const int JobBatch = 1024;

        public readonly int Width, Height;
        public NativeArray<byte> Water;
        public NativeArray<byte> Mask;
        /// <summary>Suitable cells / non-NoData cells per sector, 0–1; NaN when a sector has no valid cell.</summary>
        public NativeArray<float> SectorShare;
        public SuitabilityParams Params { get; private set; }
        public Texture2D MaskTexture { get; private set; }

        readonly NativeArray<float> _heights, _slope;
        readonly NativeArray<byte> _noData;
        NativeArray<int> _colSector, _rowSector;
        readonly int _sectorCols;
        JobHandle _handle;
        bool _running;

        Suitability(int w, int h, NativeArray<float> heights, NativeArray<byte> noData, NativeArray<float> slope, int sectorCols, int sectorCount)
        {
            Width = w;
            Height = h;
            _heights = heights;
            _noData = noData;
            _slope = slope;
            _sectorCols = sectorCols;
            Water = new NativeArray<byte>(w * h, Allocator.Persistent);
            Mask = new NativeArray<byte>(w * h, Allocator.Persistent);
            SectorShare = new NativeArray<float>(math.max(sectorCount, 0), Allocator.Persistent);
        }

        /// <summary>
        /// Creates the analysis and schedules the one-time water mask. <paramref name="colSector"/>/<paramref name="rowSector"/>
        /// give each raster column/row its sector column/row (−1 outside); pass null for no sector stats (tests).
        /// The input arrays must outlive this object.
        /// </summary>
        public static Suitability Create(NativeArray<float> heights, NativeArray<byte> noData, NativeArray<float> slope, int width, int height,
                                         int[] colSector = null, int[] rowSector = null, int sectorCols = 0, int sectorCount = 0)
        {
            if (heights.Length != width * height || noData.Length != width * height || slope.Length != width * height)
                throw new ArgumentException("array lengths must equal width × height");
            var s = new Suitability(width, height, heights, noData, slope, sectorCols, colSector != null ? sectorCount : 0);
            s._colSector = new NativeArray<int>(width, Allocator.Persistent);
            s._rowSector = new NativeArray<int>(height, Allocator.Persistent);
            for (int c = 0; c < width; c++) s._colSector[c] = colSector != null ? colSector[c] : -1;
            for (int r = 0; r < height; r++) s._rowSector[r] = rowSector != null ? rowSector[r] : -1;
            s._handle = new WaterJob
            {
                Width = width, Height = height, Heights = heights, NoData = noData, Slope = slope, Water = s.Water,
            }.Schedule(width * height, JobBatch);
            s._running = true;
            return s;
        }

        /// <summary>Sector column/row per raster column/row, matching <see cref="SectorStats"/> membership (cell centre).</summary>
        public static Suitability Create(Data.DemRaster raster, NativeArray<float> slope, RasterLocalMap map, SectorGrid grid)
        {
            var cols = new int[raster.Width];
            var rows = new int[raster.Height];
            for (int c = 0; c < raster.Width; c++) { int k = grid.Col(map.ColumnX(c)); cols[c] = k >= 0 && k < grid.Cols ? k : -1; }
            for (int r = 0; r < raster.Height; r++) { int k = grid.Row(map.RowZ(r)); rows[r] = k >= 0 && k < grid.Rows ? k : -1; }
            return Create(raster.Heights, raster.NoDataMask, slope, raster.Width, raster.Height, cols, rows, grid.Cols, grid.Count);
        }

        public bool IsRunning => _running;
        public bool IsCompleted => !_running || _handle.IsCompleted;

        /// <summary>Schedules the class mask + sector shares for <paramref name="p"/>, chained after any job still in flight.</summary>
        public void Schedule(SuitabilityParams p)
        {
            Params = p;
            JobHandle mask = new MaskJob
            {
                Heights = _heights, NoData = _noData, Slope = _slope, Water = Water, Mask = Mask,
                SlopeMax = p.SlopeMaxDeg, ElevMin = p.ElevMinM, ElevMax = p.ElevMaxM,
            }.Schedule(Width * Height, JobBatch, _handle);
            _handle = SectorShare.Length > 0
                ? new ShareJob { Mask = Mask, ColSector = _colSector, RowSector = _rowSector, Width = Width, Height = Height, Cols = _sectorCols, Share = SectorShare }.Schedule(mask)
                : mask;
            _running = true;
        }

        public void Complete()
        {
            _handle.Complete();
            _running = false;
        }

        /// <summary>Synchronous run for tests and tools.</summary>
        public void Run(SuitabilityParams p)
        {
            Complete();
            Schedule(p);
            Complete();
        }

        public byte ClassAt(int col, int row) =>
            col < 0 || row < 0 || col >= Width || row >= Height ? SuitabilityClass.NoData : Mask[row * Width + col];

        /// <summary>Creates (once) or refreshes the R8 point-sampled class texture. Main thread only.</summary>
        public Texture2D UploadTexture()
        {
            Complete();
            if (MaskTexture == null)
                MaskTexture = new Texture2D(Width, Height, TextureFormat.R8, mipChain: false, linear: true)
                {
                    name = "TF_Suitability", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave,
                };
            MaskTexture.SetPixelData(Mask, 0);
            MaskTexture.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            return MaskTexture;
        }

        public void Dispose()
        {
            Complete();
            if (Water.IsCreated) Water.Dispose();
            if (Mask.IsCreated) Mask.Dispose();
            if (SectorShare.IsCreated) SectorShare.Dispose();
            if (_colSector.IsCreated) _colSector.Dispose();
            if (_rowSector.IsCreated) _rowSector.Dispose();
            if (MaskTexture != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(MaskTexture);
                else UnityEngine.Object.DestroyImmediate(MaskTexture);
                MaskTexture = null;
            }
        }

        [BurstCompile]
        struct WaterJob : IJobParallelFor
        {
            public int Width, Height;
            [ReadOnly] public NativeArray<float> Heights, Slope;
            [ReadOnly] public NativeArray<byte> NoData;
            [WriteOnly] public NativeArray<byte> Water;

            public void Execute(int i)
            {
                int r = i / Width, c = i - r * Width;
                const int half = WaterWindow / 2;
                float hMin = float.PositiveInfinity, hMax = float.NegativeInfinity;
                for (int dr = -half; dr <= half; dr++)
                {
                    int rr = math.clamp(r + dr, 0, Height - 1);
                    for (int dc = -half; dc <= half; dc++)
                    {
                        int j = rr * Width + math.clamp(c + dc, 0, Width - 1);
                        float s = Slope[j];
                        // NaN slope (NoData) fails this test, so a window touching NoData is never water.
                        if (NoData[j] != 0 || !(s < WaterSlopeDeg)) { Water[i] = 0; return; }
                        float h = Heights[j];
                        hMin = math.min(hMin, h);
                        hMax = math.max(hMax, h);
                    }
                }
                Water[i] = (byte)(hMax - hMin < WaterReliefM ? 1 : 0);
            }
        }

        [BurstCompile]
        struct MaskJob : IJobParallelFor
        {
            [ReadOnly] public NativeArray<float> Heights, Slope;
            [ReadOnly] public NativeArray<byte> NoData, Water;
            [WriteOnly] public NativeArray<byte> Mask;
            public float SlopeMax, ElevMin, ElevMax;

            public void Execute(int i)
            {
                float s = Slope[i], h = Heights[i];
                byte cls;
                if (NoData[i] != 0 || float.IsNaN(s) || float.IsNaN(h)) cls = SuitabilityClass.NoData;
                else if (Water[i] != 0) cls = SuitabilityClass.Water;
                else if (s <= SlopeMax && h >= ElevMin && h <= ElevMax) cls = SuitabilityClass.Suitable;
                else cls = SuitabilityClass.Unsuitable;
                Mask[i] = cls;
            }
        }

        [BurstCompile]
        struct ShareJob : IJob
        {
            [ReadOnly] public NativeArray<byte> Mask;
            [ReadOnly] public NativeArray<int> ColSector, RowSector;
            public int Width, Height, Cols;
            public NativeArray<float> Share;

            public void Execute()
            {
                int n = Share.Length;
                var valid = new NativeArray<int>(n, Allocator.Temp);
                var good = new NativeArray<int>(n, Allocator.Temp);
                for (int r = 0; r < Height; r++)
                {
                    int row = RowSector[r];
                    if (row < 0) continue;
                    for (int c = 0; c < Width; c++)
                    {
                        int col = ColSector[c];
                        if (col < 0) continue;
                        int k = row * Cols + col;
                        byte m = Mask[r * Width + c];
                        if (m == SuitabilityClass.NoData) continue;
                        valid[k]++;
                        if (m == SuitabilityClass.Suitable) good[k]++;
                    }
                }
                for (int k = 0; k < n; k++) Share[k] = valid[k] > 0 ? (float)good[k] / valid[k] : float.NaN;
            }
        }
    }
}
