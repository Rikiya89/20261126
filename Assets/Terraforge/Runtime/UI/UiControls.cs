using System;
using Terraforge.App;
using Terraforge.Rendering;
using UnityEngine;
using UnityEngine.UIElements;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.UI
{
    /// <summary>Element names the presenters rely on (U1 checks they exist).</summary>
    public static class UiNames
    {
        public static readonly string[] Required =
        {
            "tf-root", "tf-topbar", "tf-wordmark", "tf-subtitle", "tf-region", "tf-crs", "tf-status", "tf-mode-readout", "tf-fps",
            "tf-left", "tf-right", "tf-bottom", "tf-viewport",
            "tf-exaggeration", "tf-exaggeration-value", "tf-elev-clamp", "tf-elev-clamp-value",
            "tf-legend-elevation", "tf-legend-slope", "tf-legend-aspect", "tf-legend-elev-min", "tf-legend-elev-mid", "tf-legend-elev-max",
            "tf-right-empty", "tf-right-content", "tf-sector-id", "tf-lat", "tf-lon", "tf-elev", "tf-slope", "tf-aspect", "tf-aspect-arrow", "tf-geology",
            "tf-stat-min", "tf-stat-max", "tf-stat-mean", "tf-stat-meanslope", "tf-stat-steep", "tf-stat-cells",
            "tf-profile-chart", "tf-profile-empty", "tf-pm-distance", "tf-pm-min", "tf-pm-max", "tf-pm-relief", "tf-pm-net", "tf-pm-meanslope", "tf-pm-grade",
            "tf-labels", "tf-marker-label", "tf-marker-a", "tf-marker-b", "tf-compass", "tf-compass-dial", "tf-scalebar", "tf-scalebar-bar", "tf-scalebar-label",
            "tf-readout", "tf-readout-text", "tf-loading", "tf-attribution", "tf-attribution-text",
            "tf-layer-suitability", "tf-suit-slope", "tf-suit-slope-value", "tf-suit-band", "tf-suit-band-value", "tf-suitability", "tf-stat-suitable",
            "tf-scenario-badge", "tf-scenario-badge-params",
            "tf-layer-infrastructure", "tf-infra-tag", "tf-infra-summary",
            "tf-layer-resource", "tf-resource-seed", "tf-resource-info", "tf-resource", "tf-stat-resource", "tf-simulated-badge", "tf-simulated-badge-params", "tf-badges",
            "tf-btn-presentation", "tf-presentation-hint",
            "tf-layer-geology", "tf-geology-tag", "tf-legend-geology", "tf-geology-source", "tf-geology-value-tag",
        };

        public static readonly string[] ModeButtons =
            { "tf-mode-solid", "tf-mode-wireframe", "tf-mode-contours", "tf-mode-elevation", "tf-mode-slope", "tf-mode-aspect" };
    }

    /// <summary>Binds every tf-control to an AppState mutation or a UI-local action (collapse, modal). Pure UI + state; testable.</summary>
    public static class UiControls
    {
        public const string Collapsed = "tf-panel--collapsed";
        public const string Hidden = "tf-hidden";
        public const string Active = "tf-button--active";

        public static ControlRegistry Bind(VisualElement root, AppState state)
        {
            var reg = new ControlRegistry(root);

            // Top bar.
            reg.Button("tf-btn-fps", () => state.SetShowFps(!state.ShowFps));
            reg.Button("tf-btn-presentation", () => state.SetPresentation(true));
            VisualElement modal = root.Q("tf-attribution");
            root.Q<Label>("tf-attribution-text").text = AttributionText.Body;
            reg.Button("tf-btn-attribution", () => modal.RemoveFromClassList(Hidden));
            reg.Button("tf-btn-attribution-close", () => modal.AddToClassList(Hidden));

            // Collapsible panels.
            BindCollapse(reg, root, "tf-left-toggle", "tf-left", "‹", "›");
            BindCollapse(reg, root, "tf-right-toggle", "tf-right", "›", "‹");
            BindCollapse(reg, root, "tf-bottom-toggle", "tf-bottom", "ˇ", "ˆ");

            // Render mode.
            for (int i = 0; i < UiNames.ModeButtons.Length; i++)
            {
                var mode = (TfRenderMode)i;
                reg.Button(UiNames.ModeButtons[i], () => state.SetMode(mode));
            }
            reg.Slider("tf-exaggeration", v => state.SetExaggeration(Mathf.Round(v * 10f) / 10f));

            // Data layers: the visibility toggle shows the layer (switches the mode), off returns to Solid.
            BindDataLayer(reg, state, "elevation", TfRenderMode.Elevation);
            BindDataLayer(reg, state, "slope", TfRenderMode.Slope);
            BindDataLayer(reg, state, "aspect", TfRenderMode.Aspect);
            reg.MinMax("tf-elev-clamp", v => state.SetElevationClamp(Mathf.Round(v.x), Mathf.Round(v.y)));

            reg.Toggle("tf-layer-contours-visible", state.SetContoursVisible);
            reg.Slider("tf-layer-contours-opacity", state.SetContourOpacity);
            foreach (float interval in TerrainMaterialController.ContourIntervals)
            {
                float iv = interval;
                reg.Button($"tf-contour-{(int)iv}", () => state.SetContours(iv, state.MajorEvery));
            }
            foreach (int every in AppState.MajorEveryChoices)
            {
                int ev = every;
                reg.Button($"tf-major-{ev}", () => state.SetContours(state.ContourInterval, ev));
            }

            reg.Toggle("tf-layer-grid-visible", state.SetGridVisible);
            reg.Slider("tf-layer-grid-opacity", state.SetGridOpacity);

            // Simulated resource field (T3.6).
            reg.Toggle("tf-layer-resource-visible", state.SetResourceVisible);
            reg.Slider("tf-layer-resource-opacity", state.SetResourceOpacity);

            // Geology (T3.5).
            reg.Toggle("tf-layer-geology-visible", state.SetGeologyVisible);
            reg.Slider("tf-layer-geology-opacity", state.SetGeologyOpacity);

            // Infrastructure (T3.4).
            reg.Toggle("tf-layer-infrastructure-visible", state.SetInfrastructureVisible);
            reg.Slider("tf-layer-infrastructure-opacity", state.SetInfrastructureOpacity);

            // Suitability scenario (§3.7).
            reg.Toggle("tf-layer-suitability-visible", state.SetSuitabilityVisible);
            reg.Slider("tf-layer-suitability-opacity", state.SetSuitabilityOpacity);
            reg.Slider("tf-suit-slope", v => state.SetSuitabilitySlopeMax(Mathf.Round(v)));
            reg.MinMax("tf-suit-band", v => state.SetSuitabilityBand(Mathf.Round(v.x / 10f) * 10f, Mathf.Round(v.y / 10f) * 10f));

            // Right / bottom.
            reg.Button("tf-btn-clear-selection", state.ClearSelection);
            reg.Button("tf-btn-clear-profile", state.ClearProfile);
            return reg;
        }

        static void BindCollapse(ControlRegistry reg, VisualElement root, string button, string panel, string openGlyph, string closedGlyph)
        {
            VisualElement p = root.Q(panel);
            Button b = null;
            b = reg.Button(button, () =>
            {
                p.ToggleInClassList(Collapsed);
                b.text = p.ClassListContains(Collapsed) ? closedGlyph : openGlyph;
            });
        }

        static void BindDataLayer(ControlRegistry reg, AppState state, string key, TfRenderMode mode)
        {
            reg.Toggle($"tf-layer-{key}-visible", on =>
            {
                if (on) state.SetMode(mode);
                else if (state.Mode == mode) state.SetMode(TfRenderMode.Solid);
            });
            reg.Slider($"tf-layer-{key}-opacity", v => state.SetDataOpacity(mode, v));
        }

        /// <summary>Reflects state into the controls without raising change events.</summary>
        public static void Sync(VisualElement root, AppState state)
        {
            for (int i = 0; i < UiNames.ModeButtons.Length; i++)
                root.Q(UiNames.ModeButtons[i]).EnableInClassList(Active, (int)state.Mode == i);
            root.Q<Toggle>("tf-layer-elevation-visible").SetValueWithoutNotify(state.Mode == TfRenderMode.Elevation);
            root.Q<Toggle>("tf-layer-slope-visible").SetValueWithoutNotify(state.Mode == TfRenderMode.Slope);
            root.Q<Toggle>("tf-layer-aspect-visible").SetValueWithoutNotify(state.Mode == TfRenderMode.Aspect);
            root.Q<Toggle>("tf-layer-contours-visible").SetValueWithoutNotify(state.ContoursVisible);
            root.Q<Toggle>("tf-layer-grid-visible").SetValueWithoutNotify(state.GridVisible);
            root.Q<Toggle>("tf-layer-suitability-visible").SetValueWithoutNotify(state.SuitabilityVisible);
            root.Q<Toggle>("tf-layer-infrastructure-visible").SetValueWithoutNotify(state.InfrastructureVisible);
            root.Q<Toggle>("tf-layer-geology-visible").SetValueWithoutNotify(state.GeologyVisible);
            root.Q<Toggle>("tf-layer-resource-visible").SetValueWithoutNotify(state.ResourceVisible);
            root.Q("tf-simulated-badge").EnableInClassList(Hidden, !state.ResourceVisible);
            root.Q<Slider>("tf-suit-slope").SetValueWithoutNotify(state.Suitability.SlopeMaxDeg);
            root.Q<Label>("tf-suit-slope-value").text = Format.Degrees(state.Suitability.SlopeMaxDeg);
            var band = root.Q<MinMaxSlider>("tf-suit-band");
            if (state.Metadata != null) { band.lowLimit = (float)Math.Floor(state.Metadata.elevation_min); band.highLimit = (float)Math.Ceiling(state.Metadata.elevation_max); }
            band.SetValueWithoutNotify(new Vector2(state.Suitability.ElevMinM, state.Suitability.ElevMaxM));
            root.Q<Label>("tf-suit-band-value").text = Format.Band(state.Suitability.ElevMinM, state.Suitability.ElevMaxM);
            root.Q("tf-scenario-badge").EnableInClassList(Hidden, !state.SuitabilityVisible);
            root.Q<Label>("tf-scenario-badge-params").text =
                $"SLOPE ≤ {Format.Degrees(state.Suitability.SlopeMaxDeg)} · ELEVATION {Format.Band(state.Suitability.ElevMinM, state.Suitability.ElevMaxM)} · NOT WATER";
            root.Q<Slider>("tf-exaggeration").SetValueWithoutNotify(state.Exaggeration);
            root.Q<Label>("tf-exaggeration-value").text = Format.Exaggeration(state.Exaggeration);
            foreach (float iv in TerrainMaterialController.ContourIntervals)
                root.Q($"tf-contour-{(int)iv}").EnableInClassList(Active, iv == state.ContourInterval);
            foreach (int ev in AppState.MajorEveryChoices)
                root.Q($"tf-major-{ev}").EnableInClassList(Active, ev == state.MajorEvery);
            root.Q<Button>("tf-btn-fps").EnableInClassList(Active, state.ShowFps);
            root.Q<Label>("tf-mode-readout").text = RenderModes.Labels[(int)state.Mode];
        }
    }
}
