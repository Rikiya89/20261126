using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Terraforge.UI
{
    /// <summary>
    /// §6 rule "every visible control works": every element with class <see cref="ControlClass"/> must be bound here.
    /// <see cref="Enforce"/> hides any control that was not bound, so an unimplemented control is never rendered.
    /// </summary>
    public sealed class ControlRegistry
    {
        public const string ControlClass = "tf-control";

        readonly VisualElement _root;
        readonly HashSet<VisualElement> _bound = new HashSet<VisualElement>();

        public ControlRegistry(VisualElement root) { _root = root ?? throw new ArgumentNullException(nameof(root)); }

        public int Count => _bound.Count;

        T Find<T>(string name) where T : VisualElement =>
            _root.Q<T>(name) ?? throw new InvalidOperationException($"UXML element '{name}' ({typeof(T).Name}) not found");

        public Button Button(string name, Action onClick)
        {
            var b = Find<Button>(name);
            b.clicked += onClick ?? throw new ArgumentNullException(nameof(onClick));
            _bound.Add(b);
            return b;
        }

        public Toggle Toggle(string name, Action<bool> onChange)
        {
            var t = Find<Toggle>(name);
            t.RegisterValueChangedCallback(e => onChange(e.newValue));
            _bound.Add(t);
            return t;
        }

        public Slider Slider(string name, Action<float> onChange)
        {
            var s = Find<Slider>(name);
            s.RegisterValueChangedCallback(e => onChange(e.newValue));
            _bound.Add(s);
            return s;
        }

        public MinMaxSlider MinMax(string name, Action<Vector2> onChange)
        {
            var s = Find<MinMaxSlider>(name);
            s.RegisterValueChangedCallback(e => onChange(e.newValue));
            _bound.Add(s);
            return s;
        }

        public bool IsRegistered(VisualElement e) => _bound.Contains(e);

        /// <summary>Controls (class tf-control) under the root that have no registered handler.</summary>
        public List<VisualElement> Unregistered()
        {
            var r = new List<VisualElement>();
            _root.Query(className: ControlClass).ForEach(e => { if (!_bound.Contains(e)) r.Add(e); });
            return r;
        }

        /// <summary>Hides unbound controls; returns how many were hidden.</summary>
        public int Enforce()
        {
            List<VisualElement> missing = Unregistered();
            foreach (VisualElement e in missing)
            {
                e.style.display = DisplayStyle.None;
                Debug.LogWarning($"TERRAFORGE: control '{e.name}' has no handler and is hidden (ControlRegistry)");
            }
            return missing.Count;
        }
    }
}
