using System;
using Terraforge.Data;
using Terraforge.Geo;
using Terraforge.Interaction;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.App
{
    public enum LoadStatus { Idle, Loading, Loaded, Failed }

    [Flags]
    public enum AppStateChange
    {
        None = 0,
        Status = 1 << 0,
        Mode = 1 << 1,
        Exaggeration = 1 << 2,
        Selection = 1 << 3,
        Hover = 1 << 4,
        Profile = 1 << 5,
        Layers = 1 << 6,
        Contours = 1 << 7,
        Presentation = 1 << 8,
        Debug = 1 << 9,
        ProfileCursor = 1 << 10,
        /// <summary>Suitability parameters changed (a job must be scheduled).</summary>
        Scenario = 1 << 11,
        /// <summary>A suitability / resource result finished computing and was applied.</summary>
        Results = 1 << 12,
    }

    /// <summary>Single state store (PLAN.md §2). Setters raise <see cref="Changed"/> only when a value actually changes.</summary>
    public sealed class AppState
    {
        public const float DefaultLayerOpacity = 1f;
        public const float DefaultContourOpacity = 1f;
        public const float DefaultGridOpacity = 0.35f;
        public static readonly int[] MajorEveryChoices = { 4, 5, 10 };

        public event Action<AppStateChange> Changed;

        public LoadStatus Status { get; private set; } = LoadStatus.Idle;
        public string StatusDetail { get; private set; } = string.Empty;
        public DatasetMetadata Metadata { get; private set; }
        public TfRenderMode Mode { get; private set; } = TfRenderMode.Solid;
        public float Exaggeration { get; private set; } = Terrain.TerrainRenderer.DefaultExaggeration;

        // Layers (§6 left panel).
        readonly float[] _dataOpacity = { DefaultLayerOpacity, DefaultLayerOpacity, DefaultLayerOpacity };
        public bool ContoursVisible { get; private set; } = true;
        public float ContourOpacity { get; private set; } = DefaultContourOpacity;
        public float ContourInterval { get; private set; } = 50f;
        public int MajorEvery { get; private set; } = 5;
        public bool GridVisible { get; private set; }
        public float GridOpacity { get; private set; } = DefaultGridOpacity;
        public float ElevationClampMin { get; private set; } = float.NaN;
        public float ElevationClampMax { get; private set; } = float.NaN;

        // Selection.
        public bool HasSelection { get; private set; }
        public PickResult Selected { get; private set; }
        public bool HasHover { get; private set; }
        public PickResult Hover { get; private set; }
        public bool HasProfileA { get; private set; }
        public bool HasProfileB { get; private set; }
        public GeoPoint ProfileA { get; private set; }
        public GeoPoint ProfileB { get; private set; }
        /// <summary>Profile cursor as a fraction 0–1 of the profile length, or NaN when hidden.</summary>
        public float ProfileCursor { get; private set; } = float.NaN;

        // Suitability scenario (§3.7, Phase 3).
        public bool SuitabilityVisible { get; private set; }
        public float SuitabilityOpacity { get; private set; } = 0.85f;
        public Analysis.SuitabilityParams Suitability { get; private set; } = Analysis.SuitabilityParams.Default;
        public const float SuitSlopeMin = 1f, SuitSlopeMax = 45f;

        // Simulated resource field (T3.6, §3.8). The seed is fixed and displayed, never user-tuned.
        public const uint ResourceSeed = Rendering.ResourceFieldMath.DefaultSeed;
        public bool ResourceVisible { get; private set; }
        public float ResourceOpacity { get; private set; } = 0.7f;
        public void SetResourceVisible(bool v) { if (v == ResourceVisible) return; ResourceVisible = v; Raise(AppStateChange.Layers); }
        public void SetResourceOpacity(float v) { v = Math.Clamp(v, 0f, 1f); if (v == ResourceOpacity) return; ResourceOpacity = v; Raise(AppStateChange.Layers); }

        // Geology (T3.5, GSJ).
        public bool GeologyVisible { get; private set; }
        public float GeologyOpacity { get; private set; } = 0.8f;
        public void SetGeologyVisible(bool v) { if (v == GeologyVisible) return; GeologyVisible = v; Raise(AppStateChange.Layers); }
        public void SetGeologyOpacity(float v) { v = Math.Clamp(v, 0f, 1f); if (v == GeologyOpacity) return; GeologyOpacity = v; Raise(AppStateChange.Layers); }

        // Infrastructure (T3.4, OSM).
        public bool InfrastructureVisible { get; private set; }
        public float InfrastructureOpacity { get; private set; } = 0.9f;
        public void SetInfrastructureVisible(bool v) { if (v == InfrastructureVisible) return; InfrastructureVisible = v; Raise(AppStateChange.Layers); }
        public void SetInfrastructureOpacity(float v) { v = Math.Clamp(v, 0f, 1f); if (v == InfrastructureOpacity) return; InfrastructureOpacity = v; Raise(AppStateChange.Layers); }

        public bool Presentation { get; private set; }
        public bool ShowFps { get; private set; }

        void Raise(AppStateChange c) => Changed?.Invoke(c);

        public void SetStatus(LoadStatus status, string detail = "", DatasetMetadata metadata = null)
        {
            detail ??= string.Empty;
            if (status == Status && detail == StatusDetail && (metadata == null || metadata == Metadata)) return;
            Status = status;
            StatusDetail = detail;
            if (metadata != null)
            {
                Metadata = metadata;
                if (float.IsNaN(ElevationClampMin)) ElevationClampMin = (float)metadata.elevation_min;
                if (float.IsNaN(ElevationClampMax)) ElevationClampMax = (float)metadata.elevation_max;
            }
            Raise(AppStateChange.Status);
        }

        public void SetMode(TfRenderMode mode)
        {
            if (mode == Mode) return;
            Mode = mode;
            Raise(AppStateChange.Mode);
        }

        public void SetExaggeration(float value)
        {
            value = Math.Clamp(value, Terrain.TerrainRenderer.MinExaggeration, Terrain.TerrainRenderer.MaxExaggeration);
            if (value == Exaggeration) return;
            Exaggeration = value;
            Raise(AppStateChange.Exaggeration);
        }

        static int DataIndex(TfRenderMode m) => m switch
        {
            TfRenderMode.Elevation => 0,
            TfRenderMode.Slope => 1,
            TfRenderMode.Aspect => 2,
            _ => -1,
        };

        /// <summary>Opacity of a data layer (Elevation / Slope / Aspect) over the hillshade.</summary>
        public float DataOpacity(TfRenderMode m) { int i = DataIndex(m); return i < 0 ? 1f : _dataOpacity[i]; }

        /// <summary>Opacity of the data layer shown by the current mode (1 for non-data modes).</summary>
        public float ActiveLayerOpacity => DataOpacity(Mode);

        public void SetDataOpacity(TfRenderMode m, float v)
        {
            int i = DataIndex(m);
            if (i < 0) throw new ArgumentOutOfRangeException(nameof(m), m, "not a data layer");
            v = Math.Clamp(v, 0f, 1f);
            if (v == _dataOpacity[i]) return;
            _dataOpacity[i] = v;
            Raise(AppStateChange.Layers);
        }

        public void SetContoursVisible(bool v) { if (v == ContoursVisible) return; ContoursVisible = v; Raise(AppStateChange.Layers); }
        public void SetContourOpacity(float v) { v = Math.Clamp(v, 0f, 1f); if (v == ContourOpacity) return; ContourOpacity = v; Raise(AppStateChange.Layers); }
        public void SetGridVisible(bool v) { if (v == GridVisible) return; GridVisible = v; Raise(AppStateChange.Layers); }
        public void SetGridOpacity(float v) { v = Math.Clamp(v, 0f, 1f); if (v == GridOpacity) return; GridOpacity = v; Raise(AppStateChange.Layers); }

        public void SetElevationClamp(float min, float max)
        {
            if (Metadata != null)
            {
                min = Math.Clamp(min, (float)Metadata.elevation_min, (float)Metadata.elevation_max);
                max = Math.Clamp(max, (float)Metadata.elevation_min, (float)Metadata.elevation_max);
            }
            if (max - min < 10f) return;
            if (min == ElevationClampMin && max == ElevationClampMax) return;
            ElevationClampMin = min;
            ElevationClampMax = max;
            Raise(AppStateChange.Layers);
        }

        public void SetContours(float interval, int majorEvery)
        {
            if (Array.IndexOf(Rendering.TerrainMaterialController.ContourIntervals, interval) < 0)
                throw new ArgumentOutOfRangeException(nameof(interval), interval, "interval must be one of 10/20/50/100 m");
            if (Array.IndexOf(MajorEveryChoices, majorEvery) < 0)
                throw new ArgumentOutOfRangeException(nameof(majorEvery));
            if (interval == ContourInterval && majorEvery == MajorEvery) return;
            ContourInterval = interval;
            MajorEvery = majorEvery;
            Raise(AppStateChange.Contours);
        }

        public void Select(PickResult p) { HasSelection = true; Selected = p; Raise(AppStateChange.Selection); }

        public void ClearSelection() { if (!HasSelection) return; HasSelection = false; Selected = default; Raise(AppStateChange.Selection); }

        public void SetHover(bool has, PickResult p)
        {
            if (!has && !HasHover) return;
            HasHover = has;
            Hover = has ? p : default;
            Raise(AppStateChange.Hover);
        }

        /// <summary>Shift+click sequence (§6): first sets A (clearing B), second sets B, third starts a new A.</summary>
        public void AddProfilePoint(GeoPoint p)
        {
            if (!HasProfileA || HasProfileB) { ProfileA = p; HasProfileA = true; HasProfileB = false; }
            else { ProfileB = p; HasProfileB = true; }
            ProfileCursor = float.NaN;
            Raise(AppStateChange.Profile);
        }

        public void ClearProfile()
        {
            if (!HasProfileA && !HasProfileB) return;
            HasProfileA = HasProfileB = false;
            ProfileCursor = float.NaN;
            Raise(AppStateChange.Profile);
        }

        public void SetProfileCursor(float f)
        {
            if (!float.IsNaN(f)) f = Math.Clamp(f, 0f, 1f);
            if (f.Equals(ProfileCursor)) return;
            ProfileCursor = f;
            Raise(AppStateChange.ProfileCursor);
        }

        public void SetSuitabilityVisible(bool v) { if (v == SuitabilityVisible) return; SuitabilityVisible = v; Raise(AppStateChange.Layers); }
        public void SetSuitabilityOpacity(float v) { v = Math.Clamp(v, 0f, 1f); if (v == SuitabilityOpacity) return; SuitabilityOpacity = v; Raise(AppStateChange.Layers); }

        public void SetSuitabilitySlopeMax(float deg)
        {
            var p = Suitability;
            p.SlopeMaxDeg = Math.Clamp(deg, SuitSlopeMin, SuitSlopeMax);
            SetSuitability(p);
        }

        public void SetSuitabilityBand(float min, float max)
        {
            if (max - min < 10f) return;
            var p = Suitability;
            p.ElevMinM = min;
            p.ElevMaxM = max;
            SetSuitability(p);
        }

        void SetSuitability(Analysis.SuitabilityParams p)
        {
            if (p.Equals(Suitability)) return;
            Suitability = p;
            Raise(AppStateChange.Scenario);
        }

        /// <summary>Called by the app when an async analysis result (suitability, resource field) has been applied.</summary>
        public void NotifyResults() => Raise(AppStateChange.Results);

        public void SetPresentation(bool v) { if (v == Presentation) return; Presentation = v; Raise(AppStateChange.Presentation); }
        public void SetShowFps(bool v) { if (v == ShowFps) return; ShowFps = v; Raise(AppStateChange.Debug); }
    }
}
