using System;
using System.Collections.Generic;
using Terraforge.Analysis;
using Terraforge.App;
using Terraforge.Interaction;
using Terraforge.Rendering;
using UnityEngine;
using UnityEngine.UIElements;

namespace Terraforge.UI
{
    /// <summary>
    /// Runtime presenters (§6): top bar, data layers, sector analysis, profile, viewport overlays.
    /// Labels change only when their value changes; overlay positions update per frame without allocation.
    /// </summary>
    public sealed class TerraforgeUi : IDisposable
    {
        const float ScaleBarMaxPx = 140f;

        readonly TerraforgeApp _app;
        readonly AppState _state;
        readonly VisualElement _root, _viewport, _labelsLayer, _compassDial, _scaleBar;
        readonly Label _status, _fps, _scaleLabel, _readout, _marker, _markerA, _markerB, _loading, _clampValue;
        readonly Label _legendMin, _legendMid, _legendMax;
        readonly ProfileChart _chart;
        readonly List<Label> _contourLabels = new List<Label>(TerraforgeApp.MaxContourLabels);
        readonly float[] _contourLabelLevel = new float[TerraforgeApp.MaxContourLabels];
        public ControlRegistry Registry { get; }

        float _lastYaw = float.NaN, _lastScaleMetres = float.NaN, _fpsTimer, _fpsFrames;
        string _lastReadout, _markerText;

        public TerraforgeUi(TerraforgeApp app, VisualElement root)
        {
            _app = app;
            _state = app.State;
            _root = root.Q("tf-root") ?? root;
            Registry = UiControls.Bind(_root, _state);
            Registry.Enforce();

            _viewport = _root.Q("tf-viewport");
            _labelsLayer = _root.Q("tf-labels");
            _compassDial = _root.Q("tf-compass-dial");
            _scaleBar = _root.Q("tf-scalebar-bar");
            _status = _root.Q<Label>("tf-status");
            _fps = _root.Q<Label>("tf-fps");
            _scaleLabel = _root.Q<Label>("tf-scalebar-label");
            _readout = _root.Q<Label>("tf-readout-text");
            _marker = _root.Q<Label>("tf-marker-label");
            _markerA = _root.Q<Label>("tf-marker-a");
            _markerB = _root.Q<Label>("tf-marker-b");
            _loading = _root.Q<Label>("tf-loading");
            _clampValue = _root.Q<Label>("tf-elev-clamp-value");
            _legendMin = _root.Q<Label>("tf-legend-elev-min");
            _legendMid = _root.Q<Label>("tf-legend-elev-mid");
            _legendMax = _root.Q<Label>("tf-legend-elev-max");
            _chart = new ProfileChart(_root.Q("tf-profile-chart"), _state);

            BuildLegends();
            _root.Q("tf-aspect-arrow").generateVisualContent += DrawAspectArrow;
            _root.Query(className: "tf-hatch").ForEach(e => e.generateVisualContent += DrawHatch);
            for (int i = 0; i < TerraforgeApp.MaxContourLabels; i++)
            {
                var l = new Label { pickingMode = PickingMode.Ignore };
                l.AddToClassList("tf-num");
                l.AddToClassList("tf-contour-label");
                l.style.display = DisplayStyle.None;
                _labelsLayer.Add(l);
                _contourLabels.Add(l);
                _contourLabelLevel[i] = float.NaN;
            }

            if (app.CameraRig != null) app.CameraRig.PointerOverUi = IsPointerOverUi;
            _state.Changed += OnChanged;
            OnChanged((AppStateChange)~0);
        }

        public void Dispose()
        {
            _state.Changed -= OnChanged;
            if (_app.CameraRig != null) _app.CameraRig.PointerOverUi = null;
        }

        /// <summary>True when a screen point (bottom-left origin, pixels) is over a pickable UI element.</summary>
        public bool IsPointerOverUi(Vector2 screen)
        {
            IPanel panel = _root.panel;
            if (panel == null) return false;
            Vector2 pp = RuntimePanelUtils.ScreenToPanel(panel, new Vector2(screen.x, Screen.height - screen.y));
            return panel.Pick(pp) != null;
        }

        void BuildLegends()
        {
            _root.Q("tf-legend-elevation").style.backgroundImage = new StyleBackground(LegendTextures.Elevation);
            VisualElement slope = _root.Q("tf-legend-slope");
            for (int i = 0; i < LegendData.SlopeClasses6.Length; i++)
            {
                float b = LegendTextures.SlopeBreaksDeg[i];
                slope.Add(Swatch(LegendData.SlopeClasses6[i], i == LegendData.SlopeClasses6.Length - 1 ? $"{b:0}°+" : $"{b:0}°"));
            }
            VisualElement aspect = _root.Q("tf-legend-aspect");
            for (int i = 0; i < LegendData.AspectClasses8.Length; i++)
                aspect.Add(Swatch(LegendData.AspectClasses8[i], LegendTextures.AspectLabels[i]));
        }

        static VisualElement Swatch(int rgb, string text)
        {
            var c = new VisualElement();
            c.AddToClassList("tf-legend__class");
            var s = new VisualElement();
            s.AddToClassList("tf-legend__swatch");
            s.style.backgroundColor = (Color)LegendTextures.ToColor(rgb);
            var l = new Label(text);
            l.AddToClassList("tf-num");
            c.Add(s);
            c.Add(l);
            return c;
        }

        // ---- state → UI ------------------------------------------------------------------------------

        void OnChanged(AppStateChange c)
        {
            // Hover / cursor changes fire per pointer move and never affect control state.
            if ((c & ~(AppStateChange.Hover | AppStateChange.ProfileCursor)) != 0) UiControls.Sync(_root, _state);
            if ((c & AppStateChange.Status) != 0) UpdateStatus();
            if ((c & (AppStateChange.Layers | AppStateChange.Status)) != 0) UpdateElevationClamp();
            if ((c & AppStateChange.Selection) != 0) UpdateSelection();
            if ((c & (AppStateChange.Selection | AppStateChange.Results)) != 0) { UpdateScenarioReadout(); UpdateResourceReadout(); }
            if ((c & AppStateChange.Profile) != 0) UpdateProfile();
            if ((c & AppStateChange.ProfileCursor) != 0) _chart.Repaint();
            if ((c & AppStateChange.Presentation) != 0) _root.EnableInClassList("tf-root--presentation", _state.Presentation);
            if ((c & AppStateChange.Debug) != 0 && !_state.ShowFps) _fps.text = string.Empty;
            if ((c & AppStateChange.Hover) != 0) UpdateReadout();
        }

        void UpdateStatus()
        {
            switch (_state.Status)
            {
                case LoadStatus.Loaded:
                    UpdateInfrastructureSummary();
                    UpdateGeologyLegend();
                    UpdateResourceInfo();
                    var m = _state.Metadata;
                    _status.text = $"GSI DEM10B · z{m.zoom} · {Format.Number((m.mean_dx_m + m.mean_dy_m) * 0.5, "F1")} m · LOADED";
                    _loading.AddToClassList(UiControls.Hidden);
                    break;
                case LoadStatus.Failed:
                    _status.text = "FAILED";
                    _loading.text = $"LOAD FAILED · {_state.StatusDetail}";
                    _loading.RemoveFromClassList(UiControls.Hidden);
                    break;
                default:
                    _status.text = _state.Status == LoadStatus.Loading ? "LOADING" : Format.Dash;
                    break;
            }
        }

        void UpdateElevationClamp()
        {
            var m = _state.Metadata;
            if (m == null) return;
            var s = _root.Q<MinMaxSlider>("tf-elev-clamp");
            s.lowLimit = (float)Math.Floor(m.elevation_min);
            s.highLimit = (float)Math.Ceiling(m.elevation_max);
            s.SetValueWithoutNotify(new Vector2(_state.ElevationClampMin, _state.ElevationClampMax));
            _clampValue.text = $"{Format.Number(_state.ElevationClampMin, "F0")} – {Format.Number(_state.ElevationClampMax, "F0")} m";
            _legendMin.text = Format.Number(_state.ElevationClampMin, "F0");
            _legendMid.text = Format.Number(0.5f * (_state.ElevationClampMin + _state.ElevationClampMax), "F0");
            _legendMax.text = $"{Format.Number(_state.ElevationClampMax, "F0")} m";
        }

        void UpdateSelection()
        {
            bool has = _state.HasSelection;
            _markerText = has ? $"{_app.Sectors?.Id(_state.Selected.SectorIndex) ?? "—"} · {Format.Elevation(_state.Selected.Elevation)}" : null;
            _root.Q("tf-right-empty").EnableInClassList(UiControls.Hidden, has);
            _root.Q("tf-right-content").EnableInClassList(UiControls.Hidden, !has);
            if (!has) return;
            PickResult s = _state.Selected;
            Set("tf-sector-id", _app.Sectors?.Id(s.SectorIndex) ?? "OUTSIDE GRID");
            Set("tf-lat", Format.Lat(s.Geo.Lat));
            Set("tf-lon", Format.Lon(s.Geo.Lon));
            Set("tf-elev", Format.Elevation(s.Elevation));
            Set("tf-slope", Format.Degrees(s.Slope));
            Set("tf-aspect", Format.Aspect(s.Aspect));
            Data.GeologyClass geo = _app.Geology?.AtDem(s.Raster.x, s.Raster.y);
            Set("tf-geology", _app.Geology == null || geo == null ? Format.NoData : geo.LithologyEn.ToUpperInvariant());
            SetTag(_root.Q<Label>("tf-geology-value-tag"), _app.Geology != null && geo != null);
            VisualElement arrow = _root.Q("tf-aspect-arrow");
            bool showArrow = !float.IsNaN(s.Aspect) && s.Aspect >= 0f;
            arrow.style.display = showArrow ? DisplayStyle.Flex : DisplayStyle.None;
            // The arrow points up (north) at 0°; aspect is the downslope azimuth, clockwise from north.
            if (showArrow) arrow.style.rotate = new Rotate(new Angle(s.Aspect, AngleUnit.Degree));

            SectorStats stats = _app.SectorStats;
            if (stats != null && s.SectorIndex >= 0)
            {
                SectorStat st = stats.Stats[s.SectorIndex];
                Set("tf-stat-min", Format.Elevation(st.MinElevation));
                Set("tf-stat-max", Format.Elevation(st.MaxElevation));
                Set("tf-stat-mean", Format.Elevation(st.MeanElevation));
                Set("tf-stat-meanslope", Format.Degrees(st.MeanSlope));
                Set("tf-stat-steep", Format.Percent(st.SteepShare));
                Set("tf-stat-cells", $"{Format.Integer(st.Cells)} / {Format.Integer(st.NoDataCount)}");
            }
            else
            {
                foreach (string n in new[] { "tf-stat-min", "tf-stat-max", "tf-stat-mean", "tf-stat-meanslope", "tf-stat-steep", "tf-stat-cells" })
                    Set(n, Format.NoData);
            }
        }

        void UpdateResourceInfo()
        {
            var r = _app.Resource;
            string seed = $"SEED {AppState.ResourceSeed}";
            Set("tf-resource-seed", seed);
            if (r == null)
            {
                Set("tf-resource-info", $"UNAVAILABLE · {_app.ResourceError ?? "NOT WIRED"}");
                _root.Q<Toggle>("tf-layer-resource-visible").SetEnabled(false);
                Set("tf-simulated-badge-params", seed);
                return;
            }
            string info = $"fBm {ResourceFieldMath.Octaves} OCT · λ {ResourceFieldMath.BaseWavelengthM:0} m · " +
                          $"{Format.Integer(r.VoxelCount)} VOXELS ({ResourceFieldMath.ColumnSpacingM:0} m × {ResourceFieldMath.LayerStepM:0} m, 0–{ResourceFieldMath.DepthM:0} m BELOW SURFACE) · SHOWN > {ResourceFieldMath.Threshold:0.00}";
            Set("tf-resource-info", info);
            Set("tf-simulated-badge-params", $"{seed} · {info}");
        }

        /// <summary>Column mean at the selected point and sector mean; both SIMULATED and both show the seed (§3.8).</summary>
        void UpdateResourceReadout()
        {
            if (!_state.HasSelection) return;
            var r = _app.Resource;
            if (r == null) { Set("tf-resource", Format.NoData); Set("tf-stat-resource", Format.NoData); return; }
            PickResult s = _state.Selected;
            float col = ResourceFieldMath.ColumnMean(r.Seed, s.World.x, s.Elevation, s.World.z);
            Set("tf-resource", float.IsNaN(col) ? Format.NoData : $"{Format.Number(col, "F2")} · SEED {r.Seed}");
            float sec = r.SectorMeansReady && s.SectorIndex >= 0 && s.SectorIndex < r.SectorMean.Length ? r.SectorMean[s.SectorIndex] : float.NaN;
            Set("tf-stat-resource", !r.SectorMeansReady ? "COMPUTING" : float.IsNaN(sec) ? Format.NoData : $"{Format.Number(sec, "F2")} · SEED {r.Seed}");
        }

        static void SetTag(Label tag, bool hasData)
        {
            tag.text = hasData ? "GSJ" : Format.NoData;
            tag.EnableInClassList("tf-tag--dem", hasData);
            tag.EnableInClassList("tf-tag--nodata", !hasData);
        }

        void UpdateGeologyLegend()
        {
            VisualElement list = _root.Q("tf-legend-geology");
            list.Clear();
            Data.GeologyData g = _app.Geology;
            SetTag(_root.Q<Label>("tf-geology-tag"), g != null);
            if (g == null)
            {
                Set("tf-geology-source", $"{Format.NoData} · {_app.GeologyError ?? "NOT IMPORTED"} · RUN Tools/fetch_gsj_geology.py");
                _root.Q<Toggle>("tf-layer-geology-visible").SetEnabled(false);
                return;
            }
            var order = new List<Data.GeologyClass>(g.Legend);
            order.Sort((a, b) => b.Cells.CompareTo(a.Cells));
            foreach (Data.GeologyClass c in order)
            {
                var row = new VisualElement();
                row.AddToClassList("tf-legend__row");
                var sw = new VisualElement();
                sw.AddToClassList("tf-legend__swatch");
                sw.style.backgroundColor = (Color)c.Color;
                var l = new Label($"{c.LithologyEn.ToUpperInvariant()} · {c.Symbol}");
                l.AddToClassList("tf-label");
                row.Add(sw);
                row.Add(l);
                list.Add(row);
            }
            Set("tf-geology-source", "GSJ SEAMLESS GEOLOGICAL MAP V2 1:200,000 · CC BY 4.0-COMPATIBLE · EDITED (CROPPED, RECODED)");
        }

        void UpdateInfrastructureSummary()
        {
            var tag = _root.Q<Label>("tf-infra-tag");
            var toggle = _root.Q<Toggle>("tf-layer-infrastructure-visible");
            if (_app.Infrastructure == null)
            {
                Set("tf-infra-summary", $"{Format.NoData} · {_app.InfrastructureError ?? "GEOJSON NOT FOUND"} · RUN Tools/fetch_osm.py");
                tag.text = Format.NoData;
                tag.RemoveFromClassList("tf-tag--dem");
                tag.AddToClassList("tf-tag--nodata");
                toggle.SetEnabled(false);
                return;
            }
            Set("tf-infra-summary",
                $"PRIMARY {_app.InfrastructureCount(Data.InfrastructureKind.Primary)} · SECONDARY {_app.InfrastructureCount(Data.InfrastructureKind.Secondary)} · " +
                $"TERTIARY {_app.InfrastructureCount(Data.InfrastructureKind.Tertiary)} · RAIL {_app.InfrastructureCount(Data.InfrastructureKind.Rail)} WAYS IN BBOX");
        }

        /// <summary>Selected cell class + suitable share of its sector, for the current scenario parameters.</summary>
        void UpdateScenarioReadout()
        {
            if (!_state.HasSelection) return;
            if (!_app.SuitabilityReady) { Set("tf-suitability", "COMPUTING"); Set("tf-stat-suitable", "COMPUTING"); return; }
            PickResult s = _state.Selected;
            byte cls = _app.SuitabilityClassAt(s.Raster);
            string cell = cls switch
            {
                SuitabilityClass.Suitable => "SUITABLE",
                SuitabilityClass.Water => "WATER",
                SuitabilityClass.Unsuitable => "NOT SUITABLE",
                _ => Format.NoData,
            };
            float share = s.SectorIndex >= 0 && s.SectorIndex < _app.Suitability.SectorShare.Length ? _app.Suitability.SectorShare[s.SectorIndex] : float.NaN;
            Set("tf-suitability", cell);
            Set("tf-stat-suitable", Format.Percent(share));
        }

        /// <summary>Orange 45° hatch (§5: only on SCENARIO / SIMULATED elements).</summary>
        public static void DrawHatch(MeshGenerationContext mgc)
        {
            Painter2D g = mgc.painter2D;
            Rect r = mgc.visualElement.contentRect;
            if (r.width <= 0f || r.height <= 0f) return;
            var orange = new Color32(0xF4, 0x6A, 0x35, 0xFF);
            g.strokeColor = orange;
            g.lineWidth = 2f;
            g.BeginPath();
            const float period = 6f;
            for (float x = -r.height; x < r.width; x += period)
            {
                // Clip each 45° stroke to the rect.
                float x0 = x, y0 = r.height, x1 = x + r.height, y1 = 0f;
                if (x0 < 0f) { y0 += x0; x0 = 0f; }
                if (x1 > r.width) { y1 += x1 - r.width; x1 = r.width; }
                g.MoveTo(new Vector2(x0, y0));
                g.LineTo(new Vector2(x1, y1));
            }
            g.Stroke();
        }

        void UpdateProfile()
        {
            Profile p = _app.CurrentProfile;
            _chart.SetProfile(p);
            ProfileMetrics m = p != null ? p.Metrics : default;
            bool has = p != null;
            Set("tf-pm-distance", has ? Format.Distance(m.Distance) : Format.Dash);
            Set("tf-pm-min", has ? Format.Elevation(m.Min) : Format.Dash);
            Set("tf-pm-max", has ? Format.Elevation(m.Max) : Format.Dash);
            Set("tf-pm-relief", has ? Format.Elevation(m.Relief) : Format.Dash);
            Set("tf-pm-net", has ? Format.SignedMetres(m.NetDh) : Format.Dash);
            Set("tf-pm-meanslope", has ? Format.Degrees(m.MeanSlopeDeg) : Format.Dash);
            Set("tf-pm-grade", has ? Format.Degrees(m.NetGradeDeg) : Format.Dash);
        }

        void UpdateReadout()
        {
            string text = _state.HasHover
                ? $"{Format.Lat(_state.Hover.Geo.Lat)}  {Format.Lon(_state.Hover.Geo.Lon)}  {Format.Elevation(_state.Hover.Elevation)}"
                : Format.Dash;
            if (text != _lastReadout) { _readout.text = text; _lastReadout = text; }
        }

        void Set(string name, string text)
        {
            var l = _root.Q<Label>(name);
            if (l.text != text) l.text = text;
        }

        // ---- per frame -------------------------------------------------------------------------------

        public void Tick(float dt)
        {
            CameraRig rig = _app.CameraRig;
            if (rig == null || _root.panel == null) return;
            Camera cam = rig.Camera;

            float yaw = rig.Yaw;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, _lastYaw)) > 0.05f || float.IsNaN(_lastYaw))
            {
                _compassDial.style.rotate = new Rotate(new Angle(-yaw, AngleUnit.Degree));
                _lastYaw = yaw;
            }

            UpdateScaleBar(rig, cam);
            UpdateFps(dt);
            if (!_app.IsReady) return;

            float ex = _state.Exaggeration;
            bool labelsOn = _state.ContoursVisible && _state.ContourOpacity > 0.05f && !_state.Presentation;
            IReadOnlyList<ContourLabel> labels = _app.ContourLabels;
            for (int i = 0; i < _contourLabels.Count; i++)
            {
                Label l = _contourLabels[i];
                if (!labelsOn || i >= labels.Count) { Hide(l); continue; }
                ContourLabel cl = labels[i];
                if (_contourLabelLevel[i] != cl.Level) { l.text = Format.Number(cl.Level, "F0"); _contourLabelLevel[i] = cl.Level; }
                Place(l, cam, new Vector3(cl.Local.x, cl.Local.y * ex, cl.Local.z), new Vector2(-14f, -8f));
            }

            if (_state.HasSelection && !_state.Presentation && !float.IsNaN(_state.Selected.Elevation))
            {
                PickResult s = _state.Selected;
                if (_marker.text != _markerText) _marker.text = _markerText;
                Place(_marker, cam, new Vector3(s.World.x, (s.Elevation + TerraforgeApp.LeaderLineHeightM) * ex, s.World.z), new Vector2(-8f, -22f));
            }
            else Hide(_marker);

            PlaceProfileMarker(_markerA, false, cam, ex);
            PlaceProfileMarker(_markerB, true, cam, ex);

            string cursor = _chart.CursorText();
            if (cursor != null && cursor != _lastReadout) { _readout.text = cursor; _lastReadout = cursor; }
        }

        void PlaceProfileMarker(Label l, bool b, Camera cam, float ex)
        {
            if (_state.Presentation || !_app.TryGetProfileMarker(b, out Vector3 local)) { Hide(l); return; }
            Place(l, cam, new Vector3(local.x, (local.y + TerraforgeApp.LeaderLineHeightM * 0.8f) * ex, local.z), new Vector2(-6f, -18f));
        }

        static void Hide(VisualElement e)
        {
            if (e.resolvedStyle.display != DisplayStyle.None) e.style.display = DisplayStyle.None;
        }

        void Place(VisualElement e, Camera cam, Vector3 world, Vector2 offset)
        {
            Vector3 sp = cam.WorldToScreenPoint(world);
            if (sp.z <= 0f) { Hide(e); return; }
            Vector2 pp = RuntimePanelUtils.ScreenToPanel(_root.panel, new Vector2(sp.x, cam.pixelHeight - sp.y));
            Rect vb = _viewport.worldBound;
            Vector2 local = pp - vb.position + offset;
            if (local.x < -40f || local.y < -20f || local.x > vb.width || local.y > vb.height) { Hide(e); return; }
            e.style.display = DisplayStyle.Flex;
            e.RemoveFromClassList(UiControls.Hidden);
            e.style.left = local.x;
            e.style.top = local.y;
        }

        void UpdateScaleBar(CameraRig rig, Camera cam)
        {
            float rootH = _root.worldBound.height;
            if (rootH <= 1f || cam.pixelHeight <= 0) return;
            float screenPerPanel = cam.pixelHeight / rootH;
            float wpp = CameraMath.WorldPerPixel(rig.Distance, cam.fieldOfView, cam.pixelHeight);
            float maxMetres = ScaleBarMaxPx * screenPerPanel * wpp;
            float metres = NiceFloor(maxMetres);
            if (float.IsNaN(_lastScaleMetres) || Mathf.Abs(metres - _lastScaleMetres) > 1e-3f)
            {
                _scaleLabel.text = Format.ScaleBar(metres);
                _lastScaleMetres = metres;
            }
            _scaleBar.style.width = metres / wpp / screenPerPanel;
        }

        /// <summary>Asymmetric arrow (shaft + head) pointing to 12 o'clock; the element is rotated by the aspect.</summary>
        static void DrawAspectArrow(MeshGenerationContext mgc)
        {
            Painter2D g = mgc.painter2D;
            Rect r = mgc.visualElement.contentRect;
            float cx = r.width * 0.5f, cy = r.height * 0.5f, s = Mathf.Min(r.width, r.height) * 0.5f;
            g.strokeColor = TerraforgeApp.OffWhite;
            g.lineWidth = 1.5f;
            g.BeginPath();
            g.MoveTo(new Vector2(cx, cy + s * 0.75f));
            g.LineTo(new Vector2(cx, cy - s * 0.3f));
            g.Stroke();
            g.fillColor = TerraforgeApp.OffWhite;
            g.BeginPath();
            g.MoveTo(new Vector2(cx, cy - s * 0.9f));
            g.LineTo(new Vector2(cx + s * 0.45f, cy - s * 0.2f));
            g.LineTo(new Vector2(cx - s * 0.45f, cy - s * 0.2f));
            g.ClosePath();
            g.Fill();
        }

        static float NiceFloor(float v)
        {
            if (v <= 0f) return 1f;
            float p = Mathf.Pow(10f, Mathf.Floor(Mathf.Log10(v)));
            float m = v / p;
            return (m >= 5f ? 5f : m >= 2f ? 2f : 1f) * p;
        }

        void UpdateFps(float dt)
        {
            if (!_state.ShowFps) return;
            _fpsTimer += dt;
            _fpsFrames++;
            if (_fpsTimer < 0.5f) return;
            _fps.text = $"{Format.Number(_fpsFrames / _fpsTimer, "F0")} FPS";
            _fpsTimer = _fpsFrames = 0f;
        }
    }
}
