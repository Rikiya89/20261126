using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Terraforge.App;
using Terraforge.Editor;
using Terraforge.Interaction;
using Terraforge.Rendering;
using Terraforge.Terrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Terraforge.Tests
{
    /// <summary>T1.5: the generated scene is opened (not rebuilt) and inspected.</summary>
    public class SceneBuilderTests
    {
        Scene _scene;

        [OneTimeSetUp]
        public void Open()
        {
            Assert.IsTrue(File.Exists(SceneBuilder.ScenePath), $"{SceneBuilder.ScenePath} missing; run TERRAFORGE/Build Scene");
            _scene = EditorSceneManager.OpenScene(SceneBuilder.ScenePath, OpenSceneMode.Additive);
        }

        [OneTimeTearDown]
        public void Close()
        {
            if (_scene.IsValid() && _scene.isLoaded) EditorSceneManager.CloseScene(_scene, true);
        }

        T Single<T>() where T : Component
        {
            T[] found = _scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
            Assert.AreEqual(1, found.Length, $"expected exactly one {typeof(T).Name}");
            return found[0];
        }

        [Test]
        public void T1_5_Scene_HasRequiredComponentsAndWiring()
        {
            var app = Single<TerraforgeApp>();
            var terrain = Single<TerrainRenderer>();
            var rig = Single<CameraRig>();
            var doc = Single<UIDocument>();
            var sun = Single<Light>();

            Assert.AreSame(terrain, app.Terrain, "app → terrain");
            Assert.AreSame(rig, app.CameraRig, "app → camera rig");
            Assert.AreSame(doc, app.Ui, "app → UIDocument");
            Assert.AreSame(sun, app.Sun, "app → sun");

            Material mat = app.TerrainMaterialAsset;
            Assert.IsNotNull(mat, "terrain material");
            Assert.IsTrue(AssetDatabase.Contains(mat), "material is a project asset (keeps the shader in builds)");
            Assert.IsNotNull(app.ResourceCompute, "resource compute shader wired (T3.6)");
            Assert.IsTrue(AssetDatabase.Contains(app.ResourceCompute), "compute shader is a referenced asset (included in builds)");
            Assert.IsNotNull(app.ResourceMaterialAsset, "resource point material wired (T3.6)");
            Assert.AreEqual("Terraforge/ResourcePoints", app.ResourceMaterialAsset.shader.name);
            Assert.AreEqual(TerrainMaterialController.ShaderName, mat.shader.name);

            Camera cam = rig.GetComponent<Camera>();
            Assert.IsNotNull(cam, "rig camera");
            Assert.IsTrue(rig.CompareTag("MainCamera"), "Camera.main is used for LOD");
            Assert.AreEqual(CameraClearFlags.SolidColor, cam.clearFlags);
            Assert.AreEqual((Color32)SceneBuilder.CarbonBlack, (Color32)cam.backgroundColor, "Carbon Black background");

            Assert.AreEqual(LightType.Directional, sun.type);
            Assert.That(Vector3.Angle(SceneBuilder.SunForward, sun.transform.forward), Is.LessThan(0.01f), "NW 315°/45° sun");

            Assert.IsNotNull(doc.visualTreeAsset, "UXML");
            PanelSettings ps = doc.panelSettings;
            Assert.IsNotNull(ps, "PanelSettings");
            Assert.IsNotNull(ps.themeStyleSheet, "theme");
            Assert.AreEqual(PanelScaleMode.ScaleWithScreenSize, ps.scaleMode);
            Assert.AreEqual(SceneBuilder.ReferenceResolution, ps.referenceResolution);

            Assert.AreEqual(SceneBuilder.ScenePath, EditorBuildSettings.scenes.FirstOrDefault(s => s.enabled)?.path,
                "Terraforge scene is the first enabled build scene");
        }

        [Test]
        public void T1_5_Scene_NoMissingScriptsOrReferences()
        {
            var problems = new List<string>();
            foreach (GameObject root in _scene.GetRootGameObjects())
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.GetComponents<Component>().Any(c => c == null)) problems.Add($"missing script on {t.name}");
                foreach (Component c in t.GetComponents<Component>().Where(c => c != null))
                {
                    var it = new SerializedObject(c).GetIterator();
                    while (it.Next(true))
                        if (it.propertyType == SerializedPropertyType.ObjectReference && it.objectReferenceValue == null
                            && !it.objectReferenceEntityIdValue.Equals(default(EntityId)))
                            problems.Add($"missing reference {t.name}/{c.GetType().Name}.{it.propertyPath}");
                }
            }

            // Belt and braces: every asset GUID in the scene file must resolve (catches missing scripts and assets alike).
            string yaml = File.ReadAllText(SceneBuilder.ScenePath);
            foreach (Match m in Regex.Matches(yaml, @"guid: ([0-9a-f]{32})"))
            {
                string guid = m.Groups[1].Value;
                if (guid.StartsWith("0000000000000000")) continue; // built-in resources
                if (string.IsNullOrEmpty(AssetDatabase.GUIDToAssetPath(guid))) problems.Add($"unresolved guid {guid}");
            }
            Assert.IsEmpty(problems, string.Join("\n", problems));
        }
    }
}
