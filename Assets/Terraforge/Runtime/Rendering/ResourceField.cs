using System;
using System.Threading.Tasks;
using Terraforge.Analysis;
using Terraforge.Data;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Terraforge.Rendering
{
    /// <summary>
    /// T3.6 / §3.8 SIMULATED resource field: fBm value noise with a fixed, displayed seed, sampled on a surface-following
    /// lattice down to 500 m below the DEM surface. No geological meaning is claimed anywhere.
    /// CPU reference (this class) and GPU (ResourceFieldNoise.hlsl) implement the same arithmetic.
    /// </summary>
    public static class ResourceFieldMath
    {
        public const uint DefaultSeed = 1337u;
        public const int Octaves = 4;
        public const float BaseWavelengthM = 1500f;
        public const float ColumnSpacingM = 200f;
        public const int Layers = 10;
        public const float LayerStepM = 50f;          // layer centres at 25 … 475 m below the surface
        public const float DepthM = Layers * LayerStepM;
        public const float Threshold = 0.62f;

        public static uint Hash(uint x)
        {
            unchecked
            {
                x = x * 747796405u + 2891336453u;
                uint w = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
                return (w >> 22) ^ w;
            }
        }

        static float Lattice(uint seed, int x, int y, int z)
        {
            unchecked
            {
                uint h = Hash(seed ^ Hash((uint)x + Hash((uint)y + Hash((uint)z))));
                return (h & 0x00FFFFFFu) / 16777215f;
            }
        }

        static float Mix(float a, float b, float t) => a + (b - a) * t;

        public static float ValueNoise(uint seed, float3 p)
        {
            float3 i = math.floor(p);
            float3 f = p - i;
            float3 u = f * f * f * (f * (f * 6f - 15f) + 10f);
            int cx = (int)i.x, cy = (int)i.y, cz = (int)i.z;
            float x00 = Mix(Lattice(seed, cx, cy, cz), Lattice(seed, cx + 1, cy, cz), u.x);
            float x10 = Mix(Lattice(seed, cx, cy + 1, cz), Lattice(seed, cx + 1, cy + 1, cz), u.x);
            float x01 = Mix(Lattice(seed, cx, cy, cz + 1), Lattice(seed, cx + 1, cy, cz + 1), u.x);
            float x11 = Mix(Lattice(seed, cx, cy + 1, cz + 1), Lattice(seed, cx + 1, cy + 1, cz + 1), u.x);
            return Mix(Mix(x00, x10, u.y), Mix(x01, x11, u.y), u.z);
        }

        /// <summary>Field value in [0, 1] at a local-frame position in metres.</summary>
        public static float Sample(uint seed, float3 localM)
        {
            float3 p = localM / BaseWavelengthM;
            float sum = 0f, amp = 0.5f, norm = 0f, freq = 1f;
            for (uint o = 0; o < Octaves; o++)
            {
                unchecked { sum += amp * ValueNoise(seed + o * 1013904223u, p * freq); }
                norm += amp;
                amp *= 0.5f;
                freq *= 2f;
            }
            return sum / norm;
        }

        /// <summary>Mean field over the lattice layers below a surface point (the per-point SIMULATED readout).</summary>
        public static float ColumnMean(uint seed, float x, float surface, float z)
        {
            if (float.IsNaN(surface)) return float.NaN;
            float s = 0f;
            for (int k = 0; k < Layers; k++) s += Sample(seed, new float3(x, surface - (k + 0.5f) * LayerStepM, z));
            return s / Layers;
        }
    }

    /// <summary>GPU side: builds the lattice once per seed with a compute shader, then issues one indirect draw per frame.</summary>
    public sealed class ResourceFieldRenderer : IDisposable
    {
        static readonly int SeedId = Shader.PropertyToID("_TF_Seed");
        static readonly int ColumnCountId = Shader.PropertyToID("_TF_ColumnCount");
        static readonly int LayersId = Shader.PropertyToID("_TF_Layers");
        static readonly int LayerStepId = Shader.PropertyToID("_TF_LayerStep");
        static readonly int ThresholdId = Shader.PropertyToID("_TF_Threshold");
        static readonly int ColumnsId = Shader.PropertyToID("_TF_Columns");
        static readonly int PointsId = Shader.PropertyToID("_TF_Points");
        static readonly int ParamsId = Shader.PropertyToID("_TF_ResourceParams");
        public const float PointSizePx = 2.5f;

        readonly ComputeShader _cs;
        readonly Material _mat;
        readonly int _kernel;
        readonly GraphicsBuffer _columns, _points, _args;
        readonly Bounds _bounds;
        public readonly int ColumnCount;
        public int VoxelCount => ColumnCount * ResourceFieldMath.Layers;
        public uint Seed { get; private set; }
        /// <summary>Per-sector mean field (SIMULATED), NaN outside data; null until computed.</summary>
        public float[] SectorMean { get; private set; }
        public bool SectorMeansReady => SectorMean != null;

        public ResourceFieldRenderer(ComputeShader cs, Material template, DemRaster raster, RasterLocalMap map, float maxElevation)
        {
            if (!SystemInfo.supportsComputeShaders) throw new NotSupportedException("compute shaders are not supported on this device");
            _cs = cs ? cs : throw new ArgumentNullException(nameof(cs));
            _mat = new Material(template ? template : throw new ArgumentNullException(nameof(template))) { name = "TF_ResourcePoints (runtime)", hideFlags = HideFlags.DontSave };
            _kernel = _cs.FindKernel("CSGenerate");

            float s = ResourceFieldMath.ColumnSpacingM;
            int nx = (int)Math.Floor((map.MaxX - map.MinX) / s);
            int nz = (int)Math.Floor((map.MaxZ - map.MinZ) / s);
            var cols = new Vector3[nx * nz];
            int n = 0;
            for (int iz = 0; iz < nz; iz++)
            for (int ix = 0; ix < nx; ix++)
            {
                double x = map.MinX + (ix + 0.5) * s, z = map.MaxZ - (iz + 0.5) * s;
                double2 uv = map.LocalToRaster(x, z);
                cols[n++] = new Vector3((float)x, raster.SampleBilinear(uv.x, uv.y), (float)z);
            }
            ColumnCount = n;
            _columns = new GraphicsBuffer(GraphicsBuffer.Target.Structured, n, 12);
            _columns.SetData(cols);
            _points = new GraphicsBuffer(GraphicsBuffer.Target.Append, n * ResourceFieldMath.Layers, 16);
            _args = new GraphicsBuffer(GraphicsBuffer.Target.IndirectArguments, 1, GraphicsBuffer.IndirectDrawArgs.size);
            _bounds = new Bounds(new Vector3((float)(map.MinX + map.MaxX) * 0.5f, maxElevation * 2.5f, (float)(map.MinZ + map.MaxZ) * 0.5f),
                                 new Vector3((float)(map.MaxX - map.MinX) + 1000f, maxElevation * 5f + 2000f, (float)(map.MaxZ - map.MinZ) + 1000f));
            _mat.SetBuffer(PointsId, _points);
            _columnData = cols;
        }

        readonly Vector3[] _columnData;

        /// <summary>Regenerates the point cloud for <paramref name="seed"/> (GPU) and the sector means (background thread).</summary>
        public void Generate(uint seed, SectorGrid sectors)
        {
            Seed = seed;
            _points.SetCounterValue(0);
            _cs.SetInt(SeedId, unchecked((int)seed));
            _cs.SetInt(ColumnCountId, ColumnCount);
            _cs.SetInt(LayersId, ResourceFieldMath.Layers);
            _cs.SetFloat(LayerStepId, ResourceFieldMath.LayerStepM);
            _cs.SetFloat(ThresholdId, ResourceFieldMath.Threshold);
            _cs.SetBuffer(_kernel, ColumnsId, _columns);
            _cs.SetBuffer(_kernel, PointsId, _points);
            _cs.Dispatch(_kernel, (VoxelCount + 63) / 64, 1, 1);
            _args.SetData(new[] { new GraphicsBuffer.IndirectDrawArgs { vertexCountPerInstance = 6, instanceCount = 0, startVertex = 0, startInstance = 0 } });
            GraphicsBuffer.CopyCount(_points, _args, 4); // instanceCount ← number of appended points

            SectorMean = null;
            Vector3[] cols = _columnData;
            Task.Run(() =>
            {
                var sum = new double[sectors.Count];
                var cnt = new int[sectors.Count];
                foreach (Vector3 c in cols)
                {
                    int k = sectors.IndexOf(c.x, c.z);
                    if (k < 0 || float.IsNaN(c.y)) continue;
                    sum[k] += ResourceFieldMath.ColumnMean(seed, c.x, c.y, c.z);
                    cnt[k]++;
                }
                var mean = new float[sectors.Count];
                for (int k = 0; k < mean.Length; k++) mean[k] = cnt[k] > 0 ? (float)(sum[k] / cnt[k]) : float.NaN;
                return mean;
            }).ContinueWith(t => { if (t.Status == TaskStatus.RanToCompletion && Seed == seed) SectorMean = t.Result; });
        }

        /// <summary>The single procedural-indirect draw; call once per frame while the layer is visible.</summary>
        public void Draw(float exaggeration, float opacity)
        {
            _mat.SetFloat(ShaderIds.Exaggeration, exaggeration);
            _mat.SetVector(ParamsId, new Vector4(Mathf.Clamp01(opacity), PointSizePx, ResourceFieldMath.Threshold, 0f));
            var rp = new RenderParams(_mat) { worldBounds = _bounds, shadowCastingMode = ShadowCastingMode.Off, receiveShadows = false };
            Graphics.RenderPrimitivesIndirect(rp, MeshTopology.Triangles, _args, 1);
        }

        /// <summary>Reads back the appended point count (synchronous GPU readback; tests and capture only).</summary>
        public int ReadPointCount()
        {
            var a = new GraphicsBuffer.IndirectDrawArgs[1];
            _args.GetData(a);
            return (int)a[0].instanceCount;
        }

        public void Dispose()
        {
            _columns?.Dispose();
            _points?.Dispose();
            _args?.Dispose();
            if (_mat != null)
            {
                if (Application.isPlaying) UnityEngine.Object.Destroy(_mat);
                else UnityEngine.Object.DestroyImmediate(_mat);
            }
        }
    }
}
