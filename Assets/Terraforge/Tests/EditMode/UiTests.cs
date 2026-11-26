using System.IO;
using System.Linq;
using NUnit.Framework;
using Terraforge.App;
using Terraforge.Editor;
using Terraforge.UI;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace Terraforge.Tests
{
    /// <summary>T1.11 (U1), T1.12 fonts/theme, T1.13 attribution panel.</summary>
    public class UiTests
    {
        const string UssPath = "Assets/Terraforge/UI/Terraforge.uss";
        static readonly string[] FontFiles =
        {
            "Assets/Terraforge/Fonts/BarlowCondensed/BarlowCondensed-SemiBold.ttf",
            "Assets/Terraforge/Fonts/Inter/Inter-Variable.ttf",
            "Assets/Terraforge/Fonts/JetBrainsMono/JetBrainsMono-Variable.ttf",
        };

        static VisualElement Clone(out ControlRegistry reg)
        {
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(SceneBuilder.UxmlPath);
            Assert.IsNotNull(uxml, SceneBuilder.UxmlPath);
            VisualElement root = uxml.Instantiate();
            reg = UiControls.Bind(root, new AppState());
            return root;
        }

        [Test]
        public void U1_EveryControlHasHandler_AndRequiredNamesExist()
        {
            VisualElement root = Clone(out ControlRegistry reg);
            int controls = root.Query(className: ControlRegistry.ControlClass).ToList().Count;
            Assert.Greater(controls, 20, "tf-control elements");
            var missing = reg.Unregistered();
            Assert.IsEmpty(missing, "unbound controls: " + string.Join(", ", missing.Select(e => e.name)));
            Assert.AreEqual(controls, reg.Count, "every registration is a tf-control in the tree");
            foreach (string n in UiNames.Required)
                Assert.IsNotNull(root.Q(n), $"required element '{n}'");
        }

        [Test]
        public void U1_Enforce_HidesUnboundControl()
        {
            VisualElement root = Clone(out ControlRegistry reg);
            var rogue = new Button { name = "tf-rogue" };
            rogue.AddToClassList(ControlRegistry.ControlClass);
            root.Add(rogue);
            Assert.AreEqual(1, reg.Enforce());
            Assert.AreEqual(DisplayStyle.None, rogue.style.display.value);
        }

        [Test]
        public void U1_SyncReflectsState()
        {
            VisualElement root = Clone(out _);
            var s = new AppState();
            s.SetMode(Terraforge.Rendering.RenderMode.Slope);
            s.SetContours(20f, 10);
            UiControls.Sync(root, s);
            Assert.IsTrue(root.Q("tf-mode-slope").ClassListContains(UiControls.Active));
            Assert.IsFalse(root.Q("tf-mode-solid").ClassListContains(UiControls.Active));
            Assert.IsTrue(root.Q<Toggle>("tf-layer-slope-visible").value);
            Assert.IsTrue(root.Q("tf-contour-20").ClassListContains(UiControls.Active));
            Assert.IsTrue(root.Q("tf-major-10").ClassListContains(UiControls.Active));
            Assert.AreEqual("SLOPE", root.Q<Label>("tf-mode-readout").text);
        }

        [Test]
        public void T1_12_FontsAndOflPresent_AndUssUsesThem()
        {
            string uss = File.ReadAllText(UssPath);
            foreach (string f in FontFiles)
            {
                Assert.IsTrue(File.Exists(f), f);
                Assert.IsTrue(File.Exists(Path.Combine(Path.GetDirectoryName(f), "OFL.txt")), $"OFL.txt beside {f}");
                StringAssert.Contains("Open Font License", File.ReadAllText(Path.Combine(Path.GetDirectoryName(f), "OFL.txt")));
                Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<Font>(f), $"{f} imports as Font");
                StringAssert.Contains(f, uss, "USS references the font");
            }
            Assert.IsNotNull(AssetDatabase.LoadAssetAtPath<StyleSheet>(UssPath), "USS imports");
            foreach (string hex in new[] { "#111214", "#282B2D", "#E8E8DF", "#E2F52B", "#F46A35" })
                StringAssert.Contains(hex, uss, "§5 palette token");
        }

        [Test]
        public void T1_13_AttributionPanel_ContainsGsiAttribution_AndMirrorsAttributionMd()
        {
            VisualElement root = Clone(out _);
            string text = root.Q<Label>("tf-attribution-text").text;
            StringAssert.Contains("出典：国土地理院 標高タイル", text);
            string md = File.ReadAllText("ATTRIBUTION.md");
            foreach (string key in new[] { AttributionText.GsiAttribution, AttributionText.GsiProcessing, AttributionText.OsmAttribution, AttributionText.GsjAttribution, "Barlow", "Inter", "JetBrains Mono", "2026-11-26" })
            {
                StringAssert.Contains(key, md, $"ATTRIBUTION.md has '{key}'");
                StringAssert.Contains(key, text, $"panel has '{key}'");
            }
            Assert.IsTrue(root.Q("tf-attribution").ClassListContains(UiControls.Hidden), "panel starts closed");
        }
    }
}
