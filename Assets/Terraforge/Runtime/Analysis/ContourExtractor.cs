using System;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;

namespace Terraforge.Analysis
{
    public struct ContourLine
    {
        public int Start, Count;
        public float Level;
        /// <summary>Closed loops do not repeat the first point at the end.</summary>
        public bool Closed;
    }

    /// <summary>Output of <see cref="ContourExtractor"/>: polylines in raster coordinates (u = column, v = row).</summary>
    public sealed class ContourSet : IDisposable
    {
        public NativeList<float2> Points;
        public NativeList<ContourLine> Lines;
        internal NativeArray<float> Levels;
        JobHandle _handle;
        bool _completed;

        internal ContourSet(Allocator allocator, NativeArray<float> levels)
        {
            Points = new NativeList<float2>(1024, allocator);
            Lines = new NativeList<ContourLine>(64, allocator);
            Levels = levels;
        }

        internal void SetHandle(JobHandle h) => _handle = h;
        public bool IsCompleted => _completed || _handle.IsCompleted;

        public void Complete()
        {
            if (_completed) return;
            _handle.Complete();
            _completed = true;
            if (Levels.IsCreated) Levels.Dispose();
        }

        public void Dispose()
        {
            Complete();
            if (Points.IsCreated) Points.Dispose();
            if (Lines.IsCreated) Lines.Dispose();
        }
    }

    /// <summary>
    /// §3.3 vector contours: Marching Squares on the DEM; saddle cells resolved by the centre average;
    /// segments stitched into polylines through shared edge IDs. Cells touching NoData are skipped.
    /// </summary>
    public static class ContourExtractor
    {
        public static ContourSet Schedule(NativeArray<float> heights, NativeArray<byte> noData, int width, int height,
                                          float[] levels, Allocator allocator, JobHandle dependsOn = default)
        {
            var set = new ContourSet(allocator, new NativeArray<float>(levels, Allocator.Persistent));
            set.SetHandle(new MarchingSquaresJob
            {
                Heights = heights, NoData = noData, Width = width, Height = height,
                Levels = set.Levels, Points = set.Points, Lines = set.Lines,
            }.Schedule(dependsOn));
            return set;
        }

        public static ContourSet Extract(NativeArray<float> heights, NativeArray<byte> noData, int width, int height,
                                         float[] levels, Allocator allocator)
        {
            ContourSet s = Schedule(heights, noData, width, height, levels, allocator);
            s.Complete();
            return s;
        }

        /// <summary>Major contour levels (multiples of interval × majorEvery) strictly inside (min, max).</summary>
        public static float[] MajorLevels(float min, float max, float interval, int majorEvery)
        {
            double step = (double)interval * math.max(1, majorEvery);
            int k0 = (int)math.floor(min / step) + 1, k1 = (int)math.ceil(max / step) - 1;
            if (k1 < k0) return Array.Empty<float>();
            var r = new float[k1 - k0 + 1];
            for (int k = k0; k <= k1; k++) r[k - k0] = (float)(k * step);
            return r;
        }

        [BurstCompile]
        struct MarchingSquaresJob : IJob
        {
            [ReadOnly] public NativeArray<float> Heights;
            [ReadOnly] public NativeArray<byte> NoData;
            [ReadOnly] public NativeArray<float> Levels;
            public int Width, Height;
            public NativeList<float2> Points;
            public NativeList<ContourLine> Lines;

            public void Execute()
            {
                var segEdges = new NativeList<int2>(4096, Allocator.Temp);
                var segPts = new NativeList<float4>(4096, Allocator.Temp);
                for (int li = 0; li < Levels.Length; li++)
                {
                    segEdges.Clear();
                    segPts.Clear();
                    float L = Levels[li];
                    Scan(L, ref segEdges, ref segPts);
                    Stitch(L, segEdges, segPts);
                }
            }

            int HEdge(int c, int r) => 2 * (r * Width + c);
            int VEdge(int c, int r) => 2 * (r * Width + c) + 1;

            void Scan(float L, ref NativeList<int2> segEdges, ref NativeList<float4> segPts)
            {
                for (int r = 0; r < Height - 1; r++)
                for (int c = 0; c < Width - 1; c++)
                {
                    int i = r * Width + c;
                    if ((NoData[i] | NoData[i + 1] | NoData[i + Width] | NoData[i + Width + 1]) != 0) continue;
                    float tl = Heights[i], tr = Heights[i + 1], bl = Heights[i + Width], br = Heights[i + Width + 1];
                    bool aTl = tl >= L, aTr = tr >= L, aBl = bl >= L, aBr = br >= L;
                    if (aTl == aTr && aTr == aBl && aBl == aBr) continue;

                    // Crossing points on each edge (T, R, B, L) in raster coordinates.
                    float2 pT = new float2(c + (L - tl) / (tr - tl), r);
                    float2 pR = new float2(c + 1, r + (L - tr) / (br - tr));
                    float2 pB = new float2(c + (L - bl) / (br - bl), r + 1);
                    float2 pL = new float2(c, r + (L - tl) / (bl - tl));
                    int eT = HEdge(c, r), eR = VEdge(c + 1, r), eB = HEdge(c, r + 1), eL = VEdge(c, r);

                    bool xT = aTl != aTr, xR = aTr != aBr, xB = aBl != aBr, xL = aTl != aBl;
                    if (xT && xR && xB && xL)
                    {
                        bool centreAbove = 0.25f * (tl + tr + bl + br) >= L;
                        // tl & br above: centre above joins them, so cut off the below corners tr (T–R) and bl (L–B).
                        bool cutTrBl = aTl ? centreAbove : !centreAbove;
                        if (cutTrBl) { Add(ref segEdges, ref segPts, eT, pT, eR, pR); Add(ref segEdges, ref segPts, eL, pL, eB, pB); }
                        else { Add(ref segEdges, ref segPts, eT, pT, eL, pL); Add(ref segEdges, ref segPts, eR, pR, eB, pB); }
                        continue;
                    }
                    int ea = -1, eb = -1;
                    float2 pa = default, pb = default;
                    if (xT) Take(ref ea, ref pa, ref eb, ref pb, eT, pT);
                    if (xR) Take(ref ea, ref pa, ref eb, ref pb, eR, pR);
                    if (xB) Take(ref ea, ref pa, ref eb, ref pb, eB, pB);
                    if (xL) Take(ref ea, ref pa, ref eb, ref pb, eL, pL);
                    Add(ref segEdges, ref segPts, ea, pa, eb, pb);
                }
            }

            static void Take(ref int ea, ref float2 pa, ref int eb, ref float2 pb, int e, float2 p)
            {
                if (ea < 0) { ea = e; pa = p; } else { eb = e; pb = p; }
            }

            static void Add(ref NativeList<int2> segEdges, ref NativeList<float4> segPts, int e0, float2 p0, int e1, float2 p1)
            {
                segEdges.Add(new int2(e0, e1));
                segPts.Add(new float4(p0, p1));
            }

            void Stitch(float L, NativeList<int2> segEdges, NativeList<float4> segPts)
            {
                int n = segEdges.Length;
                if (n == 0) return;
                var byEdge = new NativeParallelMultiHashMap<int, int>(n * 2, Allocator.Temp);
                for (int s = 0; s < n; s++)
                {
                    byEdge.Add(segEdges[s].x, s * 2);
                    byEdge.Add(segEdges[s].y, s * 2 + 1);
                }
                var visited = new NativeArray<bool>(n, Allocator.Temp);
                var fwd = new NativeList<float2>(256, Allocator.Temp);
                var bwd = new NativeList<float2>(256, Allocator.Temp);

                for (int s = 0; s < n; s++)
                {
                    if (visited[s]) continue;
                    visited[s] = true;
                    fwd.Clear();
                    bwd.Clear();
                    fwd.Add(segPts[s].xy);
                    fwd.Add(segPts[s].zw);
                    int startEdge = segEdges[s].x;
                    int edge = Walk(segEdges[s].y, ref byEdge, ref visited, segEdges, segPts, ref fwd);
                    bool closed = edge == startEdge;
                    if (closed) fwd.RemoveAt(fwd.Length - 1);
                    else Walk(startEdge, ref byEdge, ref visited, segEdges, segPts, ref bwd);

                    var line = new ContourLine { Start = Points.Length, Count = bwd.Length + fwd.Length, Level = L, Closed = closed };
                    for (int k = bwd.Length - 1; k >= 0; k--) Points.Add(bwd[k]);
                    for (int k = 0; k < fwd.Length; k++) Points.Add(fwd[k]);
                    Lines.Add(line);
                }
            }

            /// <summary>Follows unvisited segments from <paramref name="edge"/>, appending their far points; returns the last edge reached.</summary>
            static int Walk(int edge, ref NativeParallelMultiHashMap<int, int> byEdge, ref NativeArray<bool> visited,
                            NativeList<int2> segEdges, NativeList<float4> segPts, ref NativeList<float2> outPts)
            {
                while (true)
                {
                    int next = -1;
                    if (byEdge.TryGetFirstValue(edge, out int v, out var it))
                    {
                        do
                        {
                            if (!visited[v >> 1]) { next = v; break; }
                        } while (byEdge.TryGetNextValue(out v, ref it));
                    }
                    if (next < 0) return edge;
                    int t = next >> 1;
                    visited[t] = true;
                    bool atStart = (next & 1) == 0;
                    outPts.Add(atStart ? segPts[t].zw : segPts[t].xy);
                    edge = atStart ? segEdges[t].y : segEdges[t].x;
                }
            }
        }
    }
}
