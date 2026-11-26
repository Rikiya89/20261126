using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Terraforge.Rendering
{
    /// <summary>
    /// A set of 1 px line segments (MeshTopology.Lines) in the terrain's local frame with raw (unexaggerated) heights.
    /// Rebuilt only when its content changes (selection, profile, interval), never per frame.
    /// </summary>
    public sealed class LineLayer
    {
        public const string ShaderName = "Terraforge/Lines";
        static readonly int ColorId = Shader.PropertyToID("_Color");

        readonly GameObject _go;
        readonly Mesh _mesh;
        readonly Material _material;
        readonly List<Vector3> _verts = new List<Vector3>(1024);
        readonly List<Color> _colors = new List<Color>(1024);
        readonly List<int> _indices = new List<int>(2048);
        float _maxExaggeration = 5f;

        public GameObject GameObject => _go;
        public Material Material => _material;
        public int SegmentCount => _indices.Count / 2;

        public LineLayer(string name, Transform parent, Material template, Color tint)
        {
            _go = new GameObject(name) { hideFlags = HideFlags.DontSave };
            _go.transform.SetParent(parent, false);
            _mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            _mesh.MarkDynamic();
            _go.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var mr = _go.AddComponent<MeshRenderer>();
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            _material = new Material(template) { name = name + " (runtime)", hideFlags = HideFlags.DontSave };
            _material.SetColor(ColorId, tint);
            mr.sharedMaterial = _material;
        }

        public void SetExaggeration(float e) => _material.SetFloat(ShaderIds.Exaggeration, e);

        static readonly int PulseId = Shader.PropertyToID("_TF_Pulse");

        /// <summary>One-shot highlight, 0 = plain colour, 1 = white.</summary>
        /// <summary>Tint RGB (alpha unchanged).</summary>
        public void SetTintRgb(Color rgb)
        {
            Color c = _material.GetColor(ColorId);
            _material.SetColor(ColorId, new Color(rgb.r, rgb.g, rgb.b, c.a));
        }

        public void SetVisible(bool v) { if (_go.activeSelf != v) _go.SetActive(v); }

        /// <summary>Overall opacity (tint alpha), 0–1.</summary>
        public void SetOpacity(float a)
        {
            Color c = _material.GetColor(ColorId);
            c.a = Mathf.Clamp01(a);
            _material.SetColor(ColorId, c);
        }

        public void SetPulse(float amount) => _material.SetFloat(PulseId, Mathf.Clamp01(amount));

        public void Clear()
        {
            _verts.Clear();
            _colors.Clear();
            _indices.Clear();
        }

        public void AddSegment(Vector3 a, Vector3 b, Color ca, Color cb)
        {
            int i = _verts.Count;
            _verts.Add(a); _colors.Add(ca);
            _verts.Add(b); _colors.Add(cb);
            _indices.Add(i); _indices.Add(i + 1);
        }

        /// <summary>Begins a polyline; follow with <see cref="AddPolylinePoint"/> calls.</summary>
        public int BeginPolyline() => _verts.Count;

        public void AddPolylinePoint(int start, Vector3 p, Color c)
        {
            int i = _verts.Count;
            _verts.Add(p);
            _colors.Add(c);
            if (i > start) { _indices.Add(i - 1); _indices.Add(i); }
        }

        public void ClosePolyline(int start)
        {
            int last = _verts.Count - 1;
            if (last - start >= 2) { _indices.Add(last); _indices.Add(start); }
        }

        public void Apply()
        {
            _mesh.Clear();
            if (_verts.Count == 0) return;
            _mesh.SetVertices(_verts);
            _mesh.SetColors(_colors);
            _mesh.SetIndices(_indices, MeshTopology.Lines, 0, false);
            Vector3 min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue), max = -min;
            for (int i = 0; i < _verts.Count; i++)
            {
                Vector3 v = _verts[i];
                min = Vector3.Min(min, v);
                max = Vector3.Max(max, new Vector3(v.x, v.y * _maxExaggeration, v.z));
            }
            min.y = Mathf.Min(min.y, 0f);
            var b = new Bounds();
            b.SetMinMax(min - Vector3.one * 200f, max + Vector3.one * 200f);
            _mesh.bounds = b;
        }

        public void Destroy()
        {
            if (_go != null) Object.Destroy(_go);
            if (_mesh != null) Object.Destroy(_mesh);
            if (_material != null) Object.Destroy(_material);
        }
    }
}
