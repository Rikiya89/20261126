using System;
using Terraforge.Analysis;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Rendering;

namespace Terraforge.Rendering
{
    /// <summary>Sets TerraforgeTerrain.shader keywords and uniforms (PLAN.md §2 Rendering). Exaggeration lives on TerrainRenderer.</summary>
    public sealed class TerrainMaterialController
    {
        public const string ShaderName = "Terraforge/Terrain";
        public static readonly float[] ContourIntervals = { 10f, 20f, 50f, 100f };

        static readonly int RasterSizeId = Shader.PropertyToID("_TF_RasterSize");
        static readonly int ElevRangeId = Shader.PropertyToID("_TF_ElevRange");
        static readonly int ContourId = Shader.PropertyToID("_TF_Contour");
        static readonly int SectorGridId = Shader.PropertyToID("_TF_SectorGrid");
        static readonly int SectorSelectedId = Shader.PropertyToID("_TF_SectorSelected");
        static readonly int SectorHoverId = Shader.PropertyToID("_TF_SectorHover");
        static readonly int LayerId = Shader.PropertyToID("_TF_Layer");
        static readonly int ElevationLutId = Shader.PropertyToID("_TF_ElevationLut");
        static readonly int SlopeLutId = Shader.PropertyToID("_TF_SlopeLut");
        static readonly int AspectLutId = Shader.PropertyToID("_TF_AspectLut");
        static readonly int SuitabilityTexId = Shader.PropertyToID("_TF_SuitabilityTex");
        static readonly int ScenarioId = Shader.PropertyToID("_TF_Scenario");
        static readonly int ScanId = Shader.PropertyToID("_TF_Scan");
        static readonly int GeologyTexId = Shader.PropertyToID("_TF_GeologyTex");
        static readonly int GeologyId = Shader.PropertyToID("_TF_Geology");

        /// <summary>GSJ geology overlay: legend-colour texture, opacity; hidden without a texture.</summary>
        public void SetGeology(Texture texture, float opacity, bool visible)
        {
            if (texture != null) Material.SetTexture(GeologyTexId, texture);
            Material.SetVector(GeologyId, new Vector4(Mathf.Clamp01(opacity), visible && texture != null ? 1f : 0f, 0f, 0f));
        }

        /// <summary>Scan sweep: centre (local x, z), ring radius in metres, alpha (0 hides).</summary>
        public void SetScan(Vector2 centre, float radius, float alpha) => Material.SetVector(ScanId, new Vector4(centre.x, centre.y, radius, alpha));

        public readonly Material Material;
        readonly LocalKeyword[] _modeKeywords = new LocalKeyword[RenderModes.Count];
        Vector4 _contour = new Vector4(50f, 5f, 0.35f, 0.85f);
        Vector4 _sectorGrid = new Vector4(0f, 0f, (float)SectorLayout.CellSizeM, 0f);

        public RenderMode Mode { get; private set; }

        public TerrainMaterialController(Material material)
        {
            Material = material ? material : throw new ArgumentNullException(nameof(material));
            for (int i = 0; i < RenderModes.Count; i++)
                _modeKeywords[i] = new LocalKeyword(material.shader, RenderModes.Keywords[i]);
            Material.SetTexture(ElevationLutId, LegendTextures.Elevation);
            Material.SetTexture(SlopeLutId, LegendTextures.Slope);
            Material.SetTexture(AspectLutId, LegendTextures.Aspect);
            SetMode(RenderMode.Solid);
        }

        public static Material CreateMaterial()
        {
            Shader s = Shader.Find(ShaderName);
            if (s == null) throw new InvalidOperationException($"shader '{ShaderName}' not found");
            return new Material(s) { name = "TF_Terrain", hideFlags = HideFlags.DontSave };
        }

        public void SetMode(RenderMode mode)
        {
            for (int i = 0; i < RenderModes.Count; i++)
                Material.SetKeyword(_modeKeywords[i], i == (int)mode);
            Mode = mode;
        }

        public void SetAnalysis(TerrainAnalysis analysis)
        {
            if (analysis.SlopeTexture == null) throw new InvalidOperationException("call TerrainAnalysis.UploadTextures first");
            Material.SetTexture(ShaderIds.SlopeTex, analysis.SlopeTexture);
            Material.SetTexture(ShaderIds.GradientTex, analysis.GradientTexture);
            Material.SetVector(RasterSizeId, new Vector4(analysis.Width, analysis.Height, 0f, 0f));
        }

        /// <summary>Elevation colour-scale clamp, metres (raw DEM heights).</summary>
        public void SetElevationRange(float min, float max)
        {
            if (!(max > min)) throw new ArgumentException($"max {max} must exceed min {min}");
            Material.SetVector(ElevRangeId, new Vector4(min, max, 0f, 0f));
        }

        /// <summary>Interval must be one of 10/20/50/100 m (§3.3); a major line every <paramref name="majorEvery"/> intervals.</summary>
        public void SetContours(float interval, int majorEvery)
        {
            if (Array.IndexOf(ContourIntervals, interval) < 0) throw new ArgumentException($"interval {interval} not in 10/20/50/100");
            if (majorEvery < 1) throw new ArgumentException("majorEvery must be ≥ 1");
            _contour.x = interval;
            _contour.y = majorEvery;
            Material.SetVector(ContourId, _contour);
        }

        public void SetSectorGrid(double2 northWestLocal, bool visible)
        {
            _sectorGrid = new Vector4((float)northWestLocal.x, (float)northWestLocal.y, (float)SectorLayout.CellSizeM, visible ? 1f : 0f);
            Material.SetVector(SectorGridId, _sectorGrid);
        }

        public void SetSectorGridVisible(bool visible)
        {
            _sectorGrid.w = visible ? 1f : 0f;
            Material.SetVector(SectorGridId, _sectorGrid);
        }

        /// <summary>Rect in local metres as (minX, minZ, maxX, maxZ). An empty rect (max ≤ min) hides the outline.</summary>
        public void SetSelectedSector(Vector4 rect) => Material.SetVector(SectorSelectedId, rect);
        public void SetHoverSector(Vector4 rect) => Material.SetVector(SectorHoverId, rect);
        public void ClearSelectedSector() => SetSelectedSector(Vector4.zero);
        public void ClearHoverSector() => SetHoverSector(Vector4.zero);

        /// <summary>x = data-layer opacity over the hillshade, y = contour overlay opacity (0 hides), z = sector grid line opacity.</summary>
        /// <summary>§3.7 SCENARIO overlay: class texture (R8) and opacity; hidden when <paramref name="visible"/> is false.</summary>
        public void SetSuitability(Texture texture, float opacity, bool visible)
        {
            if (texture != null) Material.SetTexture(SuitabilityTexId, texture);
            Material.SetVector(ScenarioId, new Vector4(Mathf.Clamp01(opacity), visible && texture != null ? 1f : 0f, 0f, 0f));
        }

        public void SetLayers(float layerOpacity, float contourOverlay, float gridOpacity) =>
            Material.SetVector(LayerId, new Vector4(layerOpacity, contourOverlay, gridOpacity, 0f));
    }
}
