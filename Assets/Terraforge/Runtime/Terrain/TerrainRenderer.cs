using System;
using Terraforge.Data;
using Terraforge.Geo;
using Terraforge.Rendering;
using Unity.Collections;
using UnityEngine;

namespace Terraforge.Terrain
{
    /// <summary>One chunk: a GameObject whose mesh is swapped when its LOD changes. Meshes are built lazily and cached.</summary>
    public sealed class TerrainChunk
    {
        public readonly ChunkRect Rect;
        public readonly Bounds Bounds;
        public int CurrentLod { get; private set; } = -1;
        readonly Mesh[] _meshes = new Mesh[TerrainChunkBuilder.LodCount];
        readonly MeshFilter _filter;

        public TerrainChunk(ChunkRect rect, Bounds bounds, Transform parent, Material material)
        {
            Rect = rect;
            Bounds = bounds;
            var go = new GameObject($"Chunk_{rect.I:D2}_{rect.J:D2}") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            _filter = go.AddComponent<MeshFilter>();
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        public bool HasMesh(int lod) => _meshes[lod] != null;

        public void SetLod(int lod, TerrainChunkBuilder builder)
        {
            if (lod == CurrentLod) return;
            _meshes[lod] ??= builder.BuildMesh(Rect, lod, TerrainRenderer.MaxExaggeration);
            _filter.sharedMesh = _meshes[lod];
            CurrentLod = lod;
        }

        public void Destroy()
        {
            for (int i = 0; i < _meshes.Length; i++) DestroyObj(_meshes[i]);
            if (_filter != null) DestroyObj(_filter.gameObject);
        }

        static void DestroyObj(UnityEngine.Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(o);
            else UnityEngine.Object.DestroyImmediate(o);
        }
    }

    /// <summary>
    /// Owns the chunk grid and picks each chunk's LOD from camera distance every frame (PLAN.md T1.3).
    /// Vertical exaggeration only sets a material uniform; geometry and analysis never change with it.
    /// </summary>
    public sealed class TerrainRenderer : MonoBehaviour
    {
        public const float MinExaggeration = 1f;
        public const float MaxExaggeration = 5f;
        public const float DefaultExaggeration = 1.5f;

        [SerializeField] float[] _lodThresholds = (float[])LodSelector.DefaultThresholds.Clone();
        [SerializeField, Range(0f, 0.5f)] float _lodHysteresis = LodSelector.DefaultHysteresis;

        TerrainChunkBuilder _builder;
        TerrainChunk[] _chunks = Array.Empty<TerrainChunk>();
        Material _material;
        float _exaggeration = DefaultExaggeration;

        public TerrainChunkBuilder Builder => _builder;
        public TerrainChunk[] Chunks => _chunks;
        public float Exaggeration => _exaggeration;

        public void Init(DemRaster raster, LocalTangentPlane frame, Material material)
        {
            Release();
            _material = material;
            _builder = new TerrainChunkBuilder(raster, frame, Allocator.Persistent);
            _chunks = new TerrainChunk[_builder.ChunkCount];
            for (int j = 0; j < _builder.ChunksZ; j++)
            for (int i = 0; i < _builder.ChunksX; i++)
            {
                ChunkRect rect = _builder.GetChunk(i, j);
                _chunks[j * _builder.ChunksX + i] = new TerrainChunk(rect, _builder.ComputeBounds(rect, MaxExaggeration), transform, material);
            }
            SetExaggeration(_exaggeration);
        }

        public void SetExaggeration(float value)
        {
            _exaggeration = Mathf.Clamp(value, MinExaggeration, MaxExaggeration);
            if (_material != null) _material.SetFloat(ShaderIds.Exaggeration, _exaggeration);
        }

        /// <summary>Camera distance used for LOD. Orthographic cameras use the perspective-equivalent distance.</summary>
        public static float LodDistance(Camera cam, Bounds b)
        {
            if (cam.orthographic)
                return Interaction.CameraMath.DistanceForOrthoSize(cam.orthographicSize, cam.fieldOfView);
            return Mathf.Sqrt(b.SqrDistance(cam.transform.position));
        }

        public void UpdateLods(Camera cam)
        {
            if (_builder == null || cam == null) return;
            for (int k = 0; k < _chunks.Length; k++)
            {
                TerrainChunk ch = _chunks[k];
                int lod = LodSelector.SelectLod(LodDistance(cam, ch.Bounds), ch.CurrentLod, _lodThresholds, _lodHysteresis);
                ch.SetLod(lod, _builder);
            }
        }

        void LateUpdate() => UpdateLods(Camera.main);

        /// <summary>Destroys chunk objects and meshes and frees native memory. Safe to call twice.</summary>
        public void Release()
        {
            for (int k = 0; k < _chunks.Length; k++) _chunks[k]?.Destroy();
            _chunks = Array.Empty<TerrainChunk>();
            _builder?.Dispose();
            _builder = null;
        }

        void OnDestroy() => Release();
    }
}
