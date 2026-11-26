using System;
using System.Collections.Generic;
using Terraforge.Analysis;
using Terraforge.App;
using UnityEngine;
using UnityEngine.UIElements;

namespace Terraforge.UI
{
    /// <summary>
    /// §6 bottom panel chart: elevation vs distance from the real profile samples, drawn with Painter2D.
    /// Axes in km and m with ticks; hover writes <see cref="AppState.ProfileCursor"/> and the cursor is drawn from it.
    /// </summary>
    public sealed class ProfileChart
    {
        const float PadL = 56f, PadR = 14f, PadT = 10f, PadB = 20f;
        static readonly Color Line = new Color(0.909f, 0.909f, 0.874f, 0.14f);
        static readonly Color Axis = new Color(0.909f, 0.909f, 0.874f, 0.45f);
        static readonly Color Fill = new Color(0.886f, 0.961f, 0.169f, 0.08f);

        readonly VisualElement _el;
        readonly AppState _state;
        readonly Label _empty;
        readonly List<Label> _ticks = new List<Label>();
        Profile _profile;
        double _yMin, _yMax, _yStep, _xStep;

        public ProfileChart(VisualElement element, AppState state)
        {
            _el = element;
            _state = state;
            _empty = element.Q<Label>("tf-profile-empty");
            _el.generateVisualContent += Draw;
            _el.RegisterCallback<GeometryChangedEvent>(_ => Relayout());
            _el.RegisterCallback<PointerMoveEvent>(OnMove);
            _el.RegisterCallback<PointerLeaveEvent>(_ => { if (_profile != null) _state.SetProfileCursor(float.NaN); });
        }

        public void SetProfile(Profile p)
        {
            _profile = p;
            _empty.EnableInClassList(UiControls.Hidden, p != null);
            if (p != null)
            {
                ProfileMetrics m = p.Metrics;
                double lo = double.IsNaN(m.Min) ? 0 : m.Min, hi = double.IsNaN(m.Max) ? 1 : m.Max;
                _yStep = NiceStep(Math.Max(hi - lo, 10.0) / 4.0);
                _yMin = Math.Floor(lo / _yStep) * _yStep;
                _yMax = Math.Ceiling(hi / _yStep) * _yStep;
                if (_yMax <= _yMin) _yMax = _yMin + _yStep;
                _xStep = NiceStep(Math.Max(m.Distance, 1.0) / 6.0);
            }
            Relayout();
        }

        public void Repaint() => _el.MarkDirtyRepaint();

        Rect Plot()
        {
            Rect r = _el.contentRect;
            return new Rect(PadL, PadT, Mathf.Max(1f, r.width - PadL - PadR), Mathf.Max(1f, r.height - PadT - PadB));
        }

        float X(double d) { Rect p = Plot(); return p.x + (float)(d / Math.Max(_profile.Metrics.Distance, 1e-9)) * p.width; }
        float Y(double h) { Rect p = Plot(); return p.yMax - (float)((h - _yMin) / (_yMax - _yMin)) * p.height; }

        void Relayout()
        {
            int used = 0;
            if (_profile != null && _el.contentRect.width > 1f)
            {
                Rect p = Plot();
                // The unit rides on the top tick ("3500 m") so it never overlaps a value.
                for (double h = _yMin; h <= _yMax + 1e-6; h += _yStep)
                    Place(ref used, h + _yStep > _yMax + 1e-6 ? Format.Number(h, "F0") + " m" : Format.Number(h, "F0"),
                          new Vector2(0f, Y(h) - 7f), 52f, TextAnchor.MiddleRight);
                double d = _profile.Metrics.Distance;
                for (double x = 0; x <= d + 1e-6; x += _xStep)
                    Place(ref used, Format.Number(x / 1000.0, _xStep >= 1000 ? "F0" : "F1"), new Vector2(X(x) - 20f, p.yMax + 3f), 40f, TextAnchor.UpperCenter);
                Place(ref used, "km", new Vector2(p.xMax - 24f, p.yMax + 3f), 24f, TextAnchor.UpperRight);
            }
            for (int i = used; i < _ticks.Count; i++) _ticks[i].style.display = DisplayStyle.None;
            _el.MarkDirtyRepaint();
        }

        void Place(ref int used, string text, Vector2 pos, float width, TextAnchor align)
        {
            if (used == _ticks.Count)
            {
                var l = new Label { pickingMode = PickingMode.Ignore };
                l.AddToClassList("tf-num");
                l.style.position = Position.Absolute;
                l.style.fontSize = 9;
                l.style.color = Axis;
                l.style.paddingLeft = l.style.paddingRight = 0;
                _el.Add(l);
                _ticks.Add(l);
            }
            Label t = _ticks[used++];
            t.style.display = DisplayStyle.Flex;
            t.text = text;
            t.style.left = pos.x;
            t.style.top = pos.y;
            t.style.width = width;
            t.style.unityTextAlign = align;
        }

        void Draw(MeshGenerationContext mgc)
        {
            if (_profile == null || _profile.Count < 2) return;
            Painter2D g = mgc.painter2D;
            Rect p = Plot();

            g.lineWidth = 1f;
            g.strokeColor = Line;
            g.BeginPath();
            for (double h = _yMin; h <= _yMax + 1e-6; h += _yStep) { g.MoveTo(new Vector2(p.x, Y(h))); g.LineTo(new Vector2(p.xMax, Y(h))); }
            for (double x = 0; x <= _profile.Metrics.Distance + 1e-6; x += _xStep) { g.MoveTo(new Vector2(X(x), p.y)); g.LineTo(new Vector2(X(x), p.yMax)); }
            g.Stroke();

            g.strokeColor = Axis;
            g.BeginPath();
            g.MoveTo(new Vector2(p.x, p.y));
            g.LineTo(new Vector2(p.x, p.yMax));
            g.LineTo(new Vector2(p.xMax, p.yMax));
            g.Stroke();

            // Decimate to ≤ 2 samples per pixel column for drawing only (metrics use every sample).
            int n = _profile.Count;
            int stride = Mathf.Max(1, Mathf.FloorToInt(n / Mathf.Max(1f, p.width * 2f)));

            g.fillColor = Fill;
            g.BeginPath();
            bool started = false;
            float lastX = p.x;
            for (int i = 0; i < n; i += stride)
            {
                float h = _profile.Elevation[i];
                if (float.IsNaN(h)) continue;
                var v = new Vector2(X(_profile.Distance[i]), Y(h));
                if (!started) { g.MoveTo(new Vector2(v.x, p.yMax)); started = true; }
                g.LineTo(v);
                lastX = v.x;
            }
            if (started) { g.LineTo(new Vector2(lastX, p.yMax)); g.ClosePath(); g.Fill(); }

            g.lineWidth = 1.5f;
            g.strokeColor = TerraforgeApp.Accent;
            g.BeginPath();
            started = false;
            for (int i = 0; i < n; i += stride)
            {
                float h = _profile.Elevation[i];
                if (float.IsNaN(h)) { started = false; continue; }
                var v = new Vector2(X(_profile.Distance[i]), Y(h));
                if (!started) { g.MoveTo(v); started = true; } else g.LineTo(v);
            }
            g.Stroke();

            float f = _state.ProfileCursor;
            if (!float.IsNaN(f))
            {
                int i = Mathf.Clamp(Mathf.RoundToInt(f * (n - 1)), 0, n - 1);
                float cx = X(_profile.Distance[i]);
                g.lineWidth = 1f;
                g.strokeColor = TerraforgeApp.OffWhite;
                g.BeginPath();
                g.MoveTo(new Vector2(cx, p.y));
                g.LineTo(new Vector2(cx, p.yMax));
                g.Stroke();
                if (!float.IsNaN(_profile.Elevation[i]))
                {
                    g.fillColor = TerraforgeApp.Accent;
                    g.BeginPath();
                    g.Arc(new Vector2(cx, Y(_profile.Elevation[i])), 3f, 0f, 360f);
                    g.Fill();
                }
            }
        }

        void OnMove(PointerMoveEvent e)
        {
            if (_profile == null) return;
            Rect p = Plot();
            float f = (e.localPosition.x - p.x) / p.width;
            _state.SetProfileCursor(f >= 0f && f <= 1f ? f : float.NaN);
        }

        /// <summary>Hover readout text for the cursor sample, or null.</summary>
        /// <remarks>Rebuilt only when the cursor sample or profile changes (no per-frame allocation).</remarks>
        public string CursorText()
        {
            if (_profile == null || float.IsNaN(_state.ProfileCursor)) return null;
            int i = Mathf.Clamp(Mathf.RoundToInt(_state.ProfileCursor * (_profile.Count - 1)), 0, _profile.Count - 1);
            if (i != _cursorIndex || _profile != _cursorProfile)
            {
                _cursorText = $"{Format.Distance(_profile.Distance[i])}  {Format.Elevation(_profile.Elevation[i])}";
                _cursorIndex = i;
                _cursorProfile = _profile;
            }
            return _cursorText;
        }

        int _cursorIndex = -1;
        Profile _cursorProfile;
        string _cursorText;

        static double NiceStep(double raw)
        {
            double p = Math.Pow(10, Math.Floor(Math.Log10(raw)));
            double m = raw / p;
            return (m <= 1.5 ? 1 : m <= 3 ? 2 : m <= 7 ? 5 : 10) * p;
        }
    }
}
