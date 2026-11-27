using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Geo;
using Terraforge.Interaction;
using Terraforge.Rendering;
using Terraforge.Terrain;
using Terraforge.UI;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace Terraforge.App
{
    /// <summary>Anchor for an elevation label on a major contour (local metres, raw height = level).</summary>
    public struct ContourLabel
    {
        public Vector3 Local;
        public float Level;
    }

    /// <summary>
    /// Bootstrap (PLAN.md §2 App): async DEM load → spacing → derivatives job → texture upload → chunked terrain,
    /// then sector stats, picking, selection, contours and profile wiring. Scene references are wired by SceneBuilder.
    /// </summary>
    [DefaultExecutionOrder(-100)]
    public sealed class TerraforgeApp : MonoBehaviour
    {
        public const float LeaderLineHeightM = 600f;
        public const int MaxContourLabels = 48;
        public const int MinLabelLinePoints = 150;
        public static readonly Color Accent = new Color32(0xE2, 0xF5, 0x2B, 0xFF);
        public static readonly Color OffWhite = new Color32(0xE8, 0xE8, 0xDF, 0xFF);
        public static readonly Color Carbon = new Color32(0x11, 0x12, 0x14, 0xFF);

        [SerializeField] Material _terrainMaterial;
        [SerializeField] Material _lineMaterial;
        [SerializeField] TerrainRenderer _terrain;
        [SerializeField] CameraRig _cameraRig;
        [SerializeField] UIDocument _ui;
        [SerializeField] Light _sun;
        [SerializeField] ComputeShader _resourceCompute;
        [SerializeField] Material _resourceMaterial;

        public Material TerrainMaterialAsset => _terrainMaterial;
        public Material LineMaterialAsset => _lineMaterial;
        public TerrainRenderer Terrain => _terrain;
        public CameraRig CameraRig => _cameraRig;
        public UIDocument Ui => _ui;
        public Light Sun => _sun;
        public ComputeShader ResourceCompute => _resourceCompute;
        public Material ResourceMaterialAsset => _resourceMaterial;
        /// <summary>SIMULATED resource field (T3.6); null if compute is unsupported or not wired.</summary>
        public ResourceFieldRenderer Resource { get; private set; }
        public string ResourceError { get; private set; }
        bool _resourceMeansNotified;

        public AppState State { get; } = new AppState();
        public DemDataset Dataset { get; private set; }
        public LocalTangentPlane Frame { get; private set; }
        public GridSpacing Spacing => _spacing;
        public TerrainAnalysis Analysis { get; private set; }
        public TerrainMaterialController TerrainMaterial { get; private set; }
        public RasterLocalMap Map { get; private set; }
        public SectorGrid Sectors { get; private set; }
        public SectorStats SectorStats { get; private set; }
        public HeightfieldPicker Picker { get; private set; }
        public Suitability Suitability { get; private set; }
        /// <summary>OSM infrastructure (T3.4); null when the GeoJSON is missing or invalid (layer shows NO DATA).</summary>
        public InfrastructureData Infrastructure { get; private set; }
        public string InfrastructureError { get; private set; }
        /// <summary>GSJ geology class raster (T3.5); null when not imported (UI shows NO DATA, §4).</summary>
        public GeologyData Geology { get; private set; }
        public string GeologyError { get; private set; }
        Texture2D _geologyTex;
        public Profile CurrentProfile { get; private set; }
        public IReadOnlyList<ContourLabel> ContourLabels => _labels;
        /// <summary>Raised after <see cref="State"/> reaches Loaded and all subsystems exist.</summary>
        public event Action Ready;

        CancellationTokenSource _cts;
        GridSpacing _spacing;
        Material _materialInstance;
        LineLayer _selContourLines, _profileLines, _markerLines, _infraLines;
        ContourSet _selJob, _majorJob;
        float _selJobLevel = float.NaN;
        readonly List<ContourLabel> _labels = new List<ContourLabel>(MaxContourLabels);
        readonly List<(int start, int count)> _labelCandidates = new List<(int, int)>(256);
        InputAction _presentationKey, _fullscreenKey;
        Vector2 _lastPointer = new Vector2(float.NaN, float.NaN);
        bool _ready, _suitPending, _suitApplied;
        TerraforgeUi _uiPresenter;

        public TerraforgeUi UiPresenter => _uiPresenter;

        /// <summary>One-shot effect phases (0 → 1, then idle at 1). Drivers may set them and freeze advancement.</summary>
        public float ScanPhase { get; set; } = 1f;
        public float PulsePhase { get; set; } = 1f;
        public bool EffectsFrozen { get; set; }
        Vector2 _scanCentre;
        float _scanRadius, _appliedScan = -1f, _appliedPulse = -1f;

        /// <summary>When false, hover and the profile cursor are not driven by the pointer (capture / benchmark / presentation drivers own them).</summary>
        public bool PointerHoverEnabled { get; set; } = true;

        Matrix4x4 _lastHoverView, _lastHoverProj;
        float _lastCameraHoverTime = float.NegativeInfinity;
        const float CameraHoverInterval = 0.1f;

        async void Start()
        {
            _cts = new CancellationTokenSource();
            State.Changed += OnStateChanged;
            if (_ui != null && _ui.rootVisualElement != null) _uiPresenter = new TerraforgeUi(this, _ui.rootVisualElement);
            try
            {
                await LoadAsync(_cts.Token);
            }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Debug.LogException(e, this);
                State.SetStatus(LoadStatus.Failed, e.Message);
            }
        }

        /// <summary>Resolves once the app is fully loaded (used by the capture tool).</summary>
        public bool IsReady => _ready;

        async Task LoadAsync(CancellationToken ct)
        {
            if (_terrainMaterial == null || _terrain == null || _lineMaterial == null)
                throw new InvalidOperationException("TerraforgeApp references are not wired; run TERRAFORGE/Build Scene");

            State.SetStatus(LoadStatus.Loading, "LOADING");
            DemDataset ds = await DemLoader.LoadAsync(DemLoader.DefaultDirectory, ct);
            if (ct.IsCancellationRequested) { ds.Dispose(); ct.ThrowIfCancellationRequested(); }
            Dataset = ds;
            DemRaster r = ds.Raster;
            DatasetMetadata meta = ds.Metadata;

            Frame = new LocalTangentPlane(meta.bbox_actual.Center);
            _spacing = GridSpacing.FromRaster(r, Allocator.Persistent);
            Analysis = TerrainAnalysis.Schedule(r.Heights, r.NoDataMask, r.Width, r.Height, _spacing, Allocator.Persistent);
            while (!Analysis.IsCompleted) await Awaitable.NextFrameAsync(ct);
            Analysis.Complete();
            Analysis.UploadTextures();

            Map = new RasterLocalMap(r, Frame);
            Sectors = new SectorGrid(SectorLayout.NorthWestLocal(meta.bbox_actual, Frame), Map);
            SectorStats = SectorStats.Schedule(r, Analysis.Slope, Map, Sectors, Allocator.Persistent);
            while (!SectorStats.IsCompleted) await Awaitable.NextFrameAsync(ct);
            SectorStats.Complete();

            Suitability = Suitability.Create(r, Analysis.Slope, Map, Sectors);
            Suitability.Schedule(State.Suitability);

            _materialInstance = new Material(_terrainMaterial) { name = "TF_Terrain (runtime)", hideFlags = HideFlags.DontSave };
            TerrainMaterial = new TerrainMaterialController(_materialInstance);
            TerrainMaterial.SetAnalysis(Analysis);
            TerrainMaterial.SetElevationRange((float)meta.elevation_min, (float)meta.elevation_max);
            TerrainMaterial.SetSectorGrid(new double2(Sectors.OriginX, Sectors.OriginZ), visible: false);
            TerrainMaterial.SetMode(State.Mode);

            _terrain.Init(r, Frame, _materialInstance);

            Picker = new HeightfieldPicker(r, Map, Analysis.Slope, Analysis.Aspect, Sectors,
                                           (float)meta.elevation_min, (float)meta.elevation_max);
            Transform t = _terrain.transform;
            _selContourLines = new LineLayer("TF_SelectedContour", t, _lineMaterial, Accent);
            _profileLines = new LineLayer("TF_Profile", t, _lineMaterial, Color.white);
            _markerLines = new LineLayer("TF_Markers", t, _lineMaterial, Color.white);

            _infraLines = new LineLayer("TF_Infrastructure", t, _lineMaterial, Color.white);
            try
            {
                InfrastructureData infrastructure = await Task.Run(() => InfrastructureData.Load(), ct);
                ct.ThrowIfCancellationRequested();
                Infrastructure = infrastructure;
                BuildInfrastructure();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                ct.ThrowIfCancellationRequested();
                Infrastructure = null;
                InfrastructureError = e.Message;
                Debug.LogWarning($"TERRAFORGE: infrastructure layer unavailable ({e.Message}); showing NO DATA");
            }

            try
            {
                GeologyData geology = await Task.Run(() => GeologyData.Load(), ct);
                ct.ThrowIfCancellationRequested();
                Geology = geology;
                _geologyTex = Geology.CreateTexture();
            }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)
            {
                ct.ThrowIfCancellationRequested();
                Geology = null;
                GeologyError = e.Message;
                Debug.LogWarning($"TERRAFORGE: geology layer unavailable ({e.Message}); showing NO DATA");
            }

            try
            {
                Resource = new ResourceFieldRenderer(_resourceCompute, _resourceMaterial, r, Map, (float)meta.elevation_max);
                Resource.Generate(AppState.ResourceSeed, Sectors);
            }
            catch (Exception e)
            {
                Resource?.Dispose();
                Resource = null;
                ResourceError = e.Message;
                Debug.LogWarning($"TERRAFORGE: resource field unavailable ({e.Message})");
            }

            if (_cameraRig != null)
            {
                _cameraRig.Picker = Picker.Raycast;
                _cameraRig.Clicked += OnClicked;
                _presentationKey = _cameraRig.FindAction("Presentation");
                _fullscreenKey = _cameraRig.FindAction("Fullscreen");
            }

            State.SetStatus(LoadStatus.Loaded, "LOADED", meta);
            ApplyAll();
            ScheduleMajorContours();
            _ready = true;
            Ready?.Invoke();
        }

        void ApplyAll()
        {
            OnStateChanged(AppStateChange.Mode | AppStateChange.Exaggeration | AppStateChange.Layers | AppStateChange.Contours);
        }

        void OnStateChanged(AppStateChange c)
        {
            if (TerrainMaterial == null) return;
            if ((c & AppStateChange.Mode) != 0) TerrainMaterial.SetMode(State.Mode);
            if ((c & AppStateChange.Exaggeration) != 0)
            {
                float e = State.Exaggeration;
                _terrain.SetExaggeration(e);
                Picker.Exaggeration = e;
                _selContourLines.SetExaggeration(e);
                _profileLines.SetExaggeration(e);
                _markerLines.SetExaggeration(e);
                _infraLines.SetExaggeration(e);
                if (State.HasSelection && _cameraRig != null)
                    _cameraRig.FocusTarget = Picker.Probe(State.Selected.World.x, State.Selected.World.z).World;
            }
            if ((c & AppStateChange.Scenario) != 0) _suitPending = true;
            if ((c & (AppStateChange.Layers | AppStateChange.Mode)) != 0)
            {
                TerrainMaterial.SetGeology(_geologyTex, State.GeologyOpacity, State.GeologyVisible);
                _infraLines.SetVisible(State.InfrastructureVisible && Infrastructure != null);
                _infraLines.SetOpacity(State.InfrastructureOpacity);
                // Light surfaces (hillshade / data colours) get carbon lines; the dark Wireframe / Contours modes get off-white.
                bool dark = State.Mode == Rendering.RenderMode.Wireframe || State.Mode == Rendering.RenderMode.Contours;
                _infraLines.SetTintRgb(dark ? OffWhite : Carbon);
                TerrainMaterial.SetSuitability(_suitApplied ? Suitability.MaskTexture : null, State.SuitabilityOpacity, State.SuitabilityVisible);
                TerrainMaterial.SetLayers(State.ActiveLayerOpacity, State.ContoursVisible ? State.ContourOpacity : 0f, State.GridOpacity);
                TerrainMaterial.SetSectorGridVisible(State.GridVisible);
                TerrainMaterial.SetElevationRange(State.ElevationClampMin, State.ElevationClampMax);
            }
            if ((c & AppStateChange.Contours) != 0)
            {
                TerrainMaterial.SetContours(State.ContourInterval, State.MajorEvery);
                if (_ready) ScheduleMajorContours();
            }
            if ((c & AppStateChange.Selection) != 0) OnSelectionChanged();
            if ((c & AppStateChange.Presentation) != 0) OnPresentationChanged();
            if ((c & (AppStateChange.Profile | AppStateChange.ProfileCursor)) != 0) RebuildProfileLines((c & AppStateChange.Profile) != 0);
        }

        // ---- input-driven ----------------------------------------------------------------------------

        void OnClicked(Vector2 screen, bool shift)
        {
            if (Picker == null || _cameraRig == null) return;
            if (!Picker.Pick(_cameraRig.Camera.ScreenPointToRay(screen), out PickResult hit)) return;
            if (shift) State.AddProfilePoint(hit.Geo);
            else State.Select(hit);
        }

        void Update()
        {
            _uiPresenter?.Tick(Time.unscaledDeltaTime);
            if (!_ready) return;
            PollContourJobs();
            PollSuitability();
            AdvanceEffects(Time.unscaledDeltaTime);
            if (Resource != null)
            {
                if (State.ResourceVisible) Resource.Draw(State.Exaggeration, State.ResourceOpacity);
                if (!_resourceMeansNotified && Resource.SectorMeansReady) { _resourceMeansNotified = true; State.NotifyResults(); }
            }

            // Presentation (T3.7): P enters; any key, mouse button or wheel exits (raw mouse motion does not, to ignore jitter).
            // The press that entered is ignored on the entry frame, and P itself exits like any other key.
            if (State.Presentation)
            {
                if (Time.frameCount > _presentationEnteredFrame && AnyInputPressed()) State.SetPresentation(false);
                else DrivePresentation(Time.unscaledDeltaTime);
            }
            else if (_presentationKey != null && _presentationKey.WasPressedThisFrame()) State.SetPresentation(true);
            if (_fullscreenKey != null && _fullscreenKey.WasPressedThisFrame()) Screen.fullScreen = !Screen.fullScreen;

            UpdateHover();
        }

        void UpdateHover()
        {
            if (_cameraRig == null || !PointerHoverEnabled) return;
            Vector2 p = _cameraRig.PointerPosition;
            if (float.IsNaN(p.x)) return;
            // Re-pick when the pointer OR the camera moved, so the readout never goes stale under a still cursor.
            Camera cam = _cameraRig.Camera;
            Matrix4x4 view = cam.worldToCameraMatrix, proj = cam.projectionMatrix;
            bool pointerMoved = p != _lastPointer;
            if (!pointerMoved && view == _lastHoverView && proj == _lastHoverProj) return;
            // Camera-only motion re-picks at ≤ 10 Hz (the readout string is rebuilt per pick); pointer motion is immediate.
            float now = Time.unscaledTime;
            if (!pointerMoved && now - _lastCameraHoverTime < CameraHoverInterval) return;
            _lastCameraHoverTime = now;
            _lastPointer = p;
            _lastHoverView = view;
            _lastHoverProj = proj;
            bool overUi = _cameraRig.PointerOverUi != null && _cameraRig.PointerOverUi(p);
            if (overUi || _cameraRig.IsDragging) return;

            bool hit = Picker.Pick(_cameraRig.Camera.ScreenPointToRay(p), out PickResult r);
            State.SetHover(hit, r);
            TerrainMaterial.SetHoverSector(hit ? Sectors.Rect(r.SectorIndex) : Vector4.zero);

            if (CurrentProfile != null)
            {
                float f = float.NaN;
                if (hit)
                {
                    double2 a = CurrentProfile.LocalA, b = CurrentProfile.LocalB, q = new double2(r.World.x, r.World.z);
                    double2 ab = b - a;
                    double len2 = math.lengthsq(ab);
                    if (len2 > 0)
                    {
                        double t = math.dot(q - a, ab) / len2;
                        double dist = math.distance(q, a + ab * math.saturate(t));
                        if (t >= 0 && t <= 1 && dist <= _cameraRig.WorldPerPixel * 16f) f = (float)t;
                    }
                }
                State.SetProfileCursor(f);
            }
        }

        // ---- presentation mode (T3.7) ------------------------------------------------------------------

        PresentationPath _presentationPath;
        float _presentationTime;
        int _presentationEnteredFrame = int.MaxValue;
        /// <summary>When true the cinematic path does not advance (capture).</summary>
        public bool PresentationFrozen { get; set; }

        void OnPresentationChanged()
        {
            if (_cameraRig == null) return;
            if (State.Presentation)
            {
                _presentationEnteredFrame = Time.frameCount;
                _presentationTime = 0f;
                _presentationPath = new PresentationPath(_cameraRig.HomeFocus, _cameraRig.Yaw);
                _cameraRig.InputEnabled = false;
                DrivePresentation(0f);
            }
            else
            {
                _presentationPath = null;
                _cameraRig.InputEnabled = true;
            }
        }

        void DrivePresentation(float dt)
        {
            if (_presentationPath == null || _cameraRig == null) return;
            if (!PresentationFrozen) _presentationTime += dt;
            _presentationPath.Sample(_presentationTime, out float yaw, out float pitch, out float dist);
            _cameraRig.SetTargetPose(_presentationPath.Focus, yaw, pitch, dist);
        }

        static bool AnyInputPressed()
        {
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.anyKey.wasPressedThisFrame) return true;
            Mouse m = Mouse.current;
            if (m == null) return false;
            return m.leftButton.wasPressedThisFrame || m.rightButton.wasPressedThisFrame || m.middleButton.wasPressedThisFrame
                   || m.scroll.ReadValue().sqrMagnitude > 0f;
        }

        // ---- infrastructure (T3.4) ---------------------------------------------------------------------

        /// <summary>Drapes every way on the raw DEM: segments densified to ≈ one cell so lines follow the surface.</summary>
        void BuildInfrastructure()
        {
            double step = Math.Min(Map.MeanDx, Map.MeanDy);
            _infraLines.Clear();
            foreach (InfrastructureLine l in Infrastructure.Lines)
            {
                // White × per-kind alpha; the layer tint supplies the colour per render mode (see OnStateChanged).
                Color c = l.Kind switch
                {
                    InfrastructureKind.Primary or InfrastructureKind.Rail => Color.white,
                    InfrastructureKind.Secondary => new Color(1f, 1f, 1f, 0.75f),
                    _ => new Color(1f, 1f, 1f, 0.5f),
                };
                int start = _infraLines.BeginPolyline();
                for (int i = 0; i + 1 < l.Points.Length; i++)
                {
                    double3 a = Frame.ToLocal(l.Points[i]), b = Frame.ToLocal(l.Points[i + 1]);
                    double len = math.distance(a.xz, b.xz);
                    int n = Math.Max(1, (int)Math.Ceiling(len / step));
                    for (int k = (i == 0 ? 0 : 1); k <= n; k++)
                    {
                        double3 p = math.lerp(a, b, (double)k / n);
                        float h = Picker.Probe(p.x, p.z).Elevation;
                        if (float.IsNaN(h)) { start = _infraLines.BeginPolyline(); continue; }
                        _infraLines.AddPolylinePoint(start, new Vector3((float)p.x, h, (float)p.z), c);
                    }
                }
            }
            _infraLines.Apply();
        }

        public int InfrastructureCount(InfrastructureKind k)
        {
            if (Infrastructure == null) return 0;
            int n = 0;
            foreach (InfrastructureLine l in Infrastructure.Lines) if (l.Kind == k) n++;
            return n;
        }

        // ---- one-shot effects (T3.2 scan, T3.3 contour pulse) ------------------------------------------

        void AdvanceEffects(float dt)
        {
            if (!EffectsFrozen)
            {
                if (ScanPhase < 1f) ScanPhase = Mathf.Min(1f, ScanPhase + dt / OneShotEffects.ScanSeconds);
                if (PulsePhase < 1f) PulsePhase = Mathf.Min(1f, PulsePhase + dt / OneShotEffects.PulseSeconds);
            }
            if (ScanPhase != _appliedScan)
            {
                TerrainMaterial.SetScan(_scanCentre, _scanRadius * OneShotEffects.ScanRadius01(ScanPhase), OneShotEffects.ScanAlpha(ScanPhase));
                _appliedScan = ScanPhase;
            }
            if (PulsePhase != _appliedPulse)
            {
                _selContourLines.SetPulse(OneShotEffects.Pulse(PulsePhase));
                _appliedPulse = PulsePhase;
            }
        }

        // ---- suitability scenario (§3.7) -------------------------------------------------------------

        /// <summary>Applies a finished job (texture + sector shares) and schedules the latest parameters; never blocks.</summary>
        void PollSuitability()
        {
            if (Suitability.IsRunning && Suitability.IsCompleted)
            {
                Suitability.Complete();
                Suitability.UploadTexture();
                _suitApplied = true;
                TerrainMaterial.SetSuitability(Suitability.MaskTexture, State.SuitabilityOpacity, State.SuitabilityVisible);
                State.NotifyResults();
            }
            if (_suitPending && !Suitability.IsRunning)
            {
                _suitPending = false;
                if (!State.Suitability.Equals(Suitability.Params) || !_suitApplied) Suitability.Schedule(State.Suitability);
            }
        }

        /// <summary>Suitability class at the selected/picked raster position, or NoData when not yet computed.</summary>
        public byte SuitabilityClassAt(double2 raster)
        {
            if (Suitability == null || !_suitApplied) return SuitabilityClass.NoData;
            return Suitability.ClassAt((int)math.round(raster.x), (int)math.round(raster.y));
        }

        /// <summary>True while the selected-elevation contour is being re-extracted.</summary>
        public bool SelectedContourPending => _selJob != null;

        internal bool ContourJobsPending => SelectedContourPending || _majorJob != null;

        public bool SuitabilityReady => _suitApplied && Suitability != null && !Suitability.IsRunning;

        // ---- selection -------------------------------------------------------------------------------

        void OnSelectionChanged()
        {
            _markerLines.Clear();
            if (State.HasSelection)
            {
                PickResult s = State.Selected;
                TerrainMaterial.SetSelectedSector(Sectors.Rect(s.SectorIndex));
                if (_cameraRig != null) _cameraRig.FocusTarget = s.World;
                if (s.SectorIndex >= 0)
                {
                    _scanCentre = new Vector2(s.World.x, s.World.z);
                    _scanRadius = OneShotEffects.CoverRadius(_scanCentre, Sectors.Rect(s.SectorIndex));
                    if (!EffectsFrozen) ScanPhase = 0f;
                }
                else if (!EffectsFrozen) ScanPhase = 1f;
                if (!float.IsNaN(s.Elevation))
                {
                    var basePt = new Vector3(s.World.x, s.Elevation, s.World.z);
                    _markerLines.AddSegment(basePt, basePt + Vector3.up * LeaderLineHeightM, Accent, new Color(Accent.r, Accent.g, Accent.b, 0.15f));
                    ScheduleSelectedContour(s.Elevation);
                }
            }
            else
            {
                TerrainMaterial.ClearSelectedSector();
                if (_cameraRig != null) _cameraRig.FocusTarget = null;
                if (!EffectsFrozen) ScanPhase = PulsePhase = 1f;
                _selContourLines.Clear();
                _selContourLines.Apply();
            }
            _markerLines.Apply();
        }

        // ---- contours (§3.3 vector) ------------------------------------------------------------------

        void ScheduleSelectedContour(float level)
        {
            if (_selJob != null) { _selJob.Dispose(); _selJob = null; }
            DemRaster r = Dataset.Raster;
            _selJobLevel = level;
            _selJob = ContourExtractor.Schedule(r.Heights, r.NoDataMask, r.Width, r.Height, new[] { level }, Allocator.Persistent);
        }

        void ScheduleMajorContours()
        {
            if (_majorJob != null) { _majorJob.Dispose(); _majorJob = null; }
            DemRaster r = Dataset.Raster;
            DatasetMetadata m = Dataset.Metadata;
            float[] levels = ContourExtractor.MajorLevels((float)m.elevation_min, (float)m.elevation_max, State.ContourInterval, State.MajorEvery);
            _majorJob = ContourExtractor.Schedule(r.Heights, r.NoDataMask, r.Width, r.Height, levels, Allocator.Persistent);
        }

        void PollContourJobs()
        {
            if (_selJob != null && _selJob.IsCompleted)
            {
                _selJob.Complete();
                BuildContourLines(_selContourLines, _selJob, Accent);
                if (!EffectsFrozen) PulsePhase = 0f;
                _selJob.Dispose();
                _selJob = null;
            }
            if (_majorJob != null && _majorJob.IsCompleted)
            {
                _majorJob.Complete();
                BuildLabels(_majorJob);
                _majorJob.Dispose();
                _majorJob = null;
            }
        }

        void BuildContourLines(LineLayer layer, ContourSet set, Color color)
        {
            layer.Clear();
            for (int k = 0; k < set.Lines.Length; k++)
            {
                ContourLine l = set.Lines[k];
                int start = layer.BeginPolyline();
                for (int i = 0; i < l.Count; i++)
                {
                    float2 uv = set.Points[l.Start + i];
                    double2 p = Map.RasterToLocal(uv.x, uv.y);
                    layer.AddPolylinePoint(start, new Vector3((float)p.x, l.Level, (float)p.y), color);
                }
                if (l.Closed) layer.ClosePolyline(start);
            }
            layer.Apply();
        }

        /// <summary>One label per long major contour line, at its middle vertex; longest lines first.</summary>
        void BuildLabels(ContourSet set)
        {
            _labels.Clear();
            _labelCandidates.Clear();
            for (int k = 0; k < set.Lines.Length; k++)
                if (set.Lines[k].Count >= MinLabelLinePoints) _labelCandidates.Add((k, set.Lines[k].Count));
            _labelCandidates.Sort((x, y) => y.count.CompareTo(x.count));
            for (int i = 0; i < _labelCandidates.Count && _labels.Count < MaxContourLabels; i++)
            {
                ContourLine l = set.Lines[_labelCandidates[i].start];
                float2 uv = set.Points[l.Start + l.Count / 2];
                double2 p = Map.RasterToLocal(uv.x, uv.y);
                _labels.Add(new ContourLabel { Local = new Vector3((float)p.x, l.Level, (float)p.y), Level = l.Level });
            }
        }

        // ---- profile (§3.4) --------------------------------------------------------------------------

        void RebuildProfileLines(bool resample)
        {
            if (resample)
                CurrentProfile = State.HasProfileA && State.HasProfileB
                    ? ProfileSampler.Sample(Dataset.Raster, Frame, _spacing, State.ProfileA, State.ProfileB)
                    : null;

            _profileLines.Clear();
            if (State.HasProfileA) AddMarker(State.ProfileA, OffWhite);
            if (State.HasProfileB) AddMarker(State.ProfileB, OffWhite);
            Profile p = CurrentProfile;
            if (p != null)
            {
                int start = _profileLines.BeginPolyline();
                for (int i = 0; i < p.Count; i++)
                {
                    float h = p.Elevation[i];
                    if (float.IsNaN(h)) continue;
                    _profileLines.AddPolylinePoint(start, new Vector3((float)p.Local[i].x, h, (float)p.Local[i].y), Accent);
                }
                float f = State.ProfileCursor;
                if (!float.IsNaN(f) && p.Count > 0)
                {
                    int i = Mathf.Clamp(Mathf.RoundToInt(f * (p.Count - 1)), 0, p.Count - 1);
                    if (!float.IsNaN(p.Elevation[i]))
                    {
                        var b = new Vector3((float)p.Local[i].x, p.Elevation[i], (float)p.Local[i].y);
                        _profileLines.AddSegment(b, b + Vector3.up * (LeaderLineHeightM * 0.6f), Accent, Accent);
                    }
                }
            }
            _profileLines.Apply();
        }

        void AddMarker(GeoPoint g, Color c)
        {
            double3 l = Frame.ToLocal(g);
            PickResult r = Picker.Probe(l.x, l.z);
            if (float.IsNaN(r.Elevation)) return;
            var b = new Vector3((float)l.x, r.Elevation, (float)l.z);
            _profileLines.AddSegment(b, b + Vector3.up * (LeaderLineHeightM * 0.8f), c, new Color(c.r, c.g, c.b, 0.2f));
        }

        /// <summary>Local position of profile A/B (raw height) for overlays; false when unset.</summary>
        public bool TryGetProfileMarker(bool b, out Vector3 local)
        {
            local = default;
            if (b ? !State.HasProfileB : !State.HasProfileA) return false;
            double3 l = Frame.ToLocal(b ? State.ProfileB : State.ProfileA);
            PickResult r = Picker.Probe(l.x, l.z);
            local = new Vector3((float)l.x, float.IsNaN(r.Elevation) ? 0f : r.Elevation, (float)l.z);
            return true;
        }

        void OnDestroy()
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _cts = null;
            State.Changed -= OnStateChanged;
            _uiPresenter?.Dispose();
            if (_cameraRig != null) { _cameraRig.Clicked -= OnClicked; _cameraRig.Picker = null; }
            _selJob?.Dispose();
            _majorJob?.Dispose();
            _selContourLines?.Destroy();
            _profileLines?.Destroy();
            _markerLines?.Destroy();
            _infraLines?.Destroy();
            if (_terrain != null) _terrain.Release();
            Resource?.Dispose();
            Resource = null;
            Suitability?.Dispose();
            Suitability = null;
            SectorStats?.Dispose();
            SectorStats = null;
            Analysis?.Dispose();
            Analysis = null;
            _spacing?.Dispose();
            _spacing = null;
            Dataset?.Dispose();
            Dataset = null;
            if (_materialInstance != null) Destroy(_materialInstance);
            if (_geologyTex != null) Destroy(_geologyTex);
        }
    }
}
