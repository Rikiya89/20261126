using System;
using System.Runtime.InteropServices;
using Terraforge.Data;
using Terraforge.Geo;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Terraforge.Terrain
{
    [StructLayout(LayoutKind.Sequential)]
    public struct TerrainVertex
    {
        /// <summary>Local frame metres (+X east, +Y up, +Z north). Y is the raw DEM height; exaggeration is a shader uniform.</summary>
        public float3 Position;
        /// <summary>Raster UV: u = (c + 0.5)/W, v = (r + 0.5)/H (texture row r = raster row r, v grows southward).</summary>
        public float2 Uv;
    }

    /// <summary>Raster cell range [C0..C1] × [R0..R1] of vertex indices (inclusive), i.e. (C1−C0)×(R1−R0) quads.</summary>
    public readonly struct ChunkRect
    {
        public readonly int I, J, C0, C1, R0, R1;
        public ChunkRect(int i, int j, int c0, int c1, int r0, int r1) { I = i; J = j; C0 = c0; C1 = c1; R0 = r0; R1 = r1; }
        public int QuadsX => C1 - C0;
        public int QuadsZ => R1 - R0;
    }

    /// <summary>
    /// Splits the raster into 256-quad chunks and builds one mesh per chunk per LOD stride (PLAN.md T1.3).
    /// Vertices sit on pixel centres in the local frame. Chunk edges carry a skirt to hide T-junction cracks
    /// between neighbours at different LODs.
    /// </summary>
    public sealed class TerrainChunkBuilder : IDisposable
    {
        public const int QuadsPerChunk = 256;
        public static readonly int[] LodStrides = { 1, 2, 4, 8 };
        public const int LodCount = 4;
        /// <summary>Skirt depth below the edge vertex, in unexaggerated metres.</summary>
        public const float SkirtDepthM = 60f;

        public readonly int Width, Height, ChunksX, ChunksZ;
        public readonly LocalTangentPlane Frame;
        /// <summary>Local X (east) of each raster column, local Z (north) of each raster row.</summary>
        public NativeArray<float> ColumnX, RowZ;
        public NativeArray<float> Heights;
        readonly float _fallbackHeight;

        public int ChunkCount => ChunksX * ChunksZ;

        public TerrainChunkBuilder(DemRaster raster, LocalTangentPlane frame, Allocator allocator)
        {
            if (raster.Width < 2 || raster.Height < 2) throw new ArgumentException("raster must be at least 2×2");
            Width = raster.Width;
            Height = raster.Height;
            Frame = frame;
            ChunksX = (Width - 1 + QuadsPerChunk - 1) / QuadsPerChunk;
            ChunksZ = (Height - 1 + QuadsPerChunk - 1) / QuadsPerChunk;

            ColumnX = new NativeArray<float>(Width, allocator, NativeArrayOptions.UninitializedMemory);
            RowZ = new NativeArray<float>(Height, allocator, NativeArrayOptions.UninitializedMemory);
            // East depends only on the column, north only on the row (§3.1 local frame is separable).
            for (int c = 0; c < Width; c++) ColumnX[c] = (float)frame.ToLocal(raster.CellCenterGeo(c, 0)).x;
            for (int r = 0; r < Height; r++) RowZ[r] = (float)frame.ToLocal(raster.CellCenterGeo(0, r)).z;

            Heights = raster.Heights;
            float min = float.PositiveInfinity;
            for (int i = 0; i < raster.Heights.Length; i++)
                if (raster.NoDataMask[i] == 0 && raster.Heights[i] < min) min = raster.Heights[i];
            _fallbackHeight = float.IsInfinity(min) ? 0f : min;
            if (raster.NoDataCount > 0)
            {
                Heights = new NativeArray<float>(raster.Heights, allocator);
                for (int i = 0; i < Heights.Length; i++)
                    if (raster.NoDataMask[i] != 0) Heights[i] = _fallbackHeight;
                _ownsHeights = true;
            }
        }

        readonly bool _ownsHeights;

        public ChunkRect GetChunk(int i, int j)
        {
            int c0 = i * QuadsPerChunk, r0 = j * QuadsPerChunk;
            return new ChunkRect(i, j, c0, math.min(c0 + QuadsPerChunk, Width - 1), r0, math.min(r0 + QuadsPerChunk, Height - 1));
        }

        /// <summary>Number of sampled vertex lines along an axis: start, start+s, …, always including the end.</summary>
        public static int SampleCount(int quads, int stride) => (quads + stride - 1) / stride + 1;

        /// <summary>Axis-aligned bounds of the chunk's vertices; Y spans the raw heights times <paramref name="maxExaggeration"/>.</summary>
        public Bounds ComputeBounds(ChunkRect ch, float maxExaggeration)
        {
            float hMin = float.PositiveInfinity, hMax = float.NegativeInfinity;
            for (int r = ch.R0; r <= ch.R1; r++)
            for (int c = ch.C0; c <= ch.C1; c++)
            {
                float h = Heights[r * Width + c];
                if (h < hMin) hMin = h;
                if (h > hMax) hMax = h;
            }
            float yMin = math.min(0f, (hMin - SkirtDepthM) * maxExaggeration);
            float yMax = hMax * maxExaggeration;
            var min = new Vector3(ColumnX[ch.C0], yMin, RowZ[ch.R1]);
            var max = new Vector3(ColumnX[ch.C1], yMax, RowZ[ch.R0]);
            var b = new Bounds();
            b.SetMinMax(min, max);
            return b;
        }

        public Mesh BuildMesh(ChunkRect ch, int lod, float maxExaggeration, bool keepReadable = false)
        {
            int stride = LodStrides[lod];
            int nx = SampleCount(ch.QuadsX, stride), nz = SampleCount(ch.QuadsZ, stride);
            int surfaceVerts = nx * nz;
            int skirtVerts = 2 * (nx + nz);
            int surfaceIdx = (nx - 1) * (nz - 1) * 6;
            int skirtIdx = 2 * ((nx - 1) + (nz - 1)) * 6;

            using var verts = new NativeArray<TerrainVertex>(surfaceVerts + skirtVerts, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            using var idx = new NativeArray<uint>(surfaceIdx + skirtIdx, Allocator.TempJob, NativeArrayOptions.UninitializedMemory);
            new ChunkMeshJob
            {
                Width = Width, Height = Height, Stride = stride,
                C0 = ch.C0, C1 = ch.C1, R0 = ch.R0, R1 = ch.R1, Nx = nx, Nz = nz,
                SkirtDepth = SkirtDepthM,
                Heights = Heights, ColumnX = ColumnX, RowZ = RowZ,
                Vertices = verts, Indices = idx,
            }.Run();

            var mesh = new Mesh { name = $"TF_Chunk_{ch.I:D2}_{ch.J:D2}_L{lod}", hideFlags = HideFlags.DontSave };
            mesh.SetVertexBufferParams(verts.Length,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            mesh.SetVertexBufferData(verts, 0, 0, verts.Length, 0, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.SetIndexBufferParams(idx.Length, IndexFormat.UInt32);
            mesh.SetIndexBufferData(idx, 0, 0, idx.Length, MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices);
            mesh.subMeshCount = 1;
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, idx.Length, MeshTopology.Triangles), MeshUpdateFlags.DontRecalculateBounds);
            mesh.bounds = ComputeBounds(ch, maxExaggeration);
            mesh.UploadMeshData(markNoLongerReadable: !keepReadable);
            return mesh;
        }

        public void Dispose()
        {
            if (ColumnX.IsCreated) ColumnX.Dispose();
            if (RowZ.IsCreated) RowZ.Dispose();
            if (_ownsHeights && Heights.IsCreated) Heights.Dispose();
        }
    }

    [BurstCompile(CompileSynchronously = true)]
    struct ChunkMeshJob : IJob
    {
        public int Width, Height, Stride, C0, C1, R0, R1, Nx, Nz;
        public float SkirtDepth;
        [ReadOnly] public NativeArray<float> Heights, ColumnX, RowZ;
        public NativeArray<TerrainVertex> Vertices;
        public NativeArray<uint> Indices;

        int Col(int ix) => math.min(C0 + ix * Stride, C1);
        int Row(int iz) => math.min(R0 + iz * Stride, R1);

        TerrainVertex Make(int c, int r, float drop) => new TerrainVertex
        {
            Position = new float3(ColumnX[c], Heights[r * Width + c] - drop, RowZ[r]),
            Uv = new float2((c + 0.5f) / Width, (r + 0.5f) / Height),
        };

        public void Execute()
        {
            for (int iz = 0; iz < Nz; iz++)
            for (int ix = 0; ix < Nx; ix++)
                Vertices[iz * Nx + ix] = Make(Col(ix), Row(iz), 0f);

            // Row 0 is north (+Z), column 0 is west (−X). Quad (ix,iz): NW=a, NE=b, SW=c, SE=d.
            // Clockwise winding seen from +Y (Unity front face): a→b→c, b→d→c.
            int k = 0;
            for (int iz = 0; iz < Nz - 1; iz++)
            for (int ix = 0; ix < Nx - 1; ix++)
            {
                uint a = (uint)(iz * Nx + ix), b = a + 1, c = a + (uint)Nx, d = c + 1;
                Indices[k++] = a; Indices[k++] = b; Indices[k++] = c;
                Indices[k++] = b; Indices[k++] = d; Indices[k++] = c;
            }

            // Skirts: north edge, south edge, west edge, east edge. Each edge vertex gets a dropped twin.
            int s = Nx * Nz;
            int north = s, south = s + Nx, west = s + 2 * Nx, east = s + 2 * Nx + Nz;
            for (int ix = 0; ix < Nx; ix++)
            {
                Vertices[north + ix] = Make(Col(ix), R0, SkirtDepth);
                Vertices[south + ix] = Make(Col(ix), R1, SkirtDepth);
            }
            for (int iz = 0; iz < Nz; iz++)
            {
                Vertices[west + iz] = Make(C0, Row(iz), SkirtDepth);
                Vertices[east + iz] = Make(C1, Row(iz), SkirtDepth);
            }
            // Outward-facing walls (clockwise seen from outside).
            for (int ix = 0; ix < Nx - 1; ix++)
            {
                k = Wall(k, (uint)(ix + 1), (uint)ix, (uint)(north + ix + 1), (uint)(north + ix));                      // faces +Z
                uint top0 = (uint)((Nz - 1) * Nx + ix);
                k = Wall(k, top0, top0 + 1, (uint)(south + ix), (uint)(south + ix + 1));                                  // faces −Z
            }
            for (int iz = 0; iz < Nz - 1; iz++)
            {
                k = Wall(k, (uint)(iz * Nx), (uint)((iz + 1) * Nx), (uint)(west + iz), (uint)(west + iz + 1));            // faces −X
                k = Wall(k, (uint)((iz + 1) * Nx + Nx - 1), (uint)(iz * Nx + Nx - 1), (uint)(east + iz + 1), (uint)(east + iz)); // faces +X
            }
        }

        /// <summary>Quad from top edge (t0→t1, left→right seen from outside) down to its skirt twins (b0, b1).</summary>
        int Wall(int k, uint t0, uint t1, uint b0, uint b1)
        {
            Indices[k++] = t0; Indices[k++] = t1; Indices[k++] = b0;
            Indices[k++] = t1; Indices[k++] = b1; Indices[k++] = b0;
            return k;
        }
    }
}
