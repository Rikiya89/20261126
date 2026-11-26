using System;
using System.Linq;
using Terraforge.App;
using Terraforge.Interaction;
using Terraforge.Rendering;
using Terraforge.Terrain;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace Terraforge.Editor
{
    /// <summary>
    /// Generates Scenes/Terraforge.unity (PLAN.md T1.5). Menu: TERRAFORGE/Build Scene.
    /// Batch: -batchmode -nographics -executeMethod Terraforge.Editor.SceneBuilder.BuildFromCommandLine
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenePath = "Assets/Terraforge/Scenes/Terraforge.unity";
        public const string ShaderPath = "Assets/Terraforge/Shaders/TerraforgeTerrain.shader";
        public const string MaterialPath = "Assets/Terraforge/Shaders/TF_Terrain.mat";
        public const string LineShaderPath = "Assets/Terraforge/Shaders/TerraforgeLines.shader";
        public const string LineMaterialPath = "Assets/Terraforge/Shaders/TF_Lines.mat";
        public const string ResourceShaderPath = "Assets/Terraforge/Shaders/TerraforgeResource.shader";
        public const string ResourceMaterialPath = "Assets/Terraforge/Shaders/TF_ResourcePoints.mat";
        public const string ResourceComputePath = "Assets/Terraforge/Shaders/ResourceField.compute";
        public const string PanelSettingsPath = "Assets/Terraforge/UI/PanelSettings.asset";
        public const string ThemePath = "Assets/Terraforge/UI/TerraforgeTheme.tss";
        public const string UxmlPath = "Assets/Terraforge/UI/Terraforge.uxml";
        public const string InputActionsPath = "Assets/Terraforge/Input/Terraforge.inputactions";

        public static readonly Color CarbonBlack = new Color32(0x11, 0x12, 0x14, 0xFF);
        public static readonly Vector2Int ReferenceResolution = new Vector2Int(1920, 1080);
        /// <summary>Points from the NW sky down to the terrain: azimuth 315°, altitude 45° (§5), matching the shader hillshade.</summary>
        public static readonly Vector3 SunForward = new Vector3(0.5f, -0.70710678f, -0.5f);
        public static readonly Vector3 InitialCameraPosition = new Vector3(0f, 18000f, -26000f);
        public static readonly Vector3 InitialCameraTarget = new Vector3(0f, 1500f, 0f);

        [MenuItem("TERRAFORGE/Build Scene")]
        public static void BuildMenu()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            Build();
            Debug.Log($"TERRAFORGE: scene written to {ScenePath}");
        }

        public static void BuildFromCommandLine()
        {
            try
            {
                Build();
                Debug.Log($"TERRAFORGE: scene written to {ScenePath}");
                EditorApplication.Exit(0);
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                EditorApplication.Exit(1);
            }
        }

        public static void Build()
        {
            Material material = EnsureMaterial();
            Material lineMaterial = EnsureMaterial(LineShaderPath, LineMaterialPath, LineLayer.ShaderName, "TF_Lines");
            Material resourceMaterial = EnsureMaterial(ResourceShaderPath, ResourceMaterialPath, "Terraforge/ResourcePoints", "TF_ResourcePoints");
            var resourceCompute = AssetDatabase.LoadAssetAtPath<ComputeShader>(ResourceComputePath)
                ?? throw new InvalidOperationException($"compute shader not found at {ResourceComputePath}");
            PanelSettings panelSettings = EnsurePanelSettings();
            var uxml = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath)
                       ?? throw new InvalidOperationException($"missing {UxmlPath}");

            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Color.gray;

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Color.white;
            sun.intensity = 1f;
            sun.shadows = LightShadows.None;
            sunGo.transform.rotation = Quaternion.LookRotation(SunForward);

            var camGo = new GameObject("CameraRig") { tag = "MainCamera" };
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = CarbonBlack;
            cam.fieldOfView = 45f;
            cam.nearClipPlane = 10f;
            cam.farClipPlane = 200000f;
            camGo.transform.position = InitialCameraPosition;
            camGo.transform.rotation = Quaternion.LookRotation(InitialCameraTarget - InitialCameraPosition, Vector3.up);
            var rig = camGo.AddComponent<CameraRig>();
            var rigSo = new SerializedObject(rig);
            Set(rigSo, "_actions", AssetDatabase.LoadAssetAtPath<InputActionAsset>(InputActionsPath));
            (rigSo.FindProperty("_homeFocus") ?? throw new InvalidOperationException("CameraRig._homeFocus not found"))
                .vector3Value = InitialCameraTarget;
            rigSo.ApplyModifiedPropertiesWithoutUndo();

            var terrainGo = new GameObject("Terrain");
            var terrain = terrainGo.AddComponent<TerrainRenderer>();

            var uiGo = new GameObject("UI");
            var doc = uiGo.AddComponent<UIDocument>();
            doc.panelSettings = panelSettings;
            doc.visualTreeAsset = uxml;

            var appGo = new GameObject("TerraforgeApp");
            var app = appGo.AddComponent<TerraforgeApp>();
            var so = new SerializedObject(app);
            Set(so, "_terrainMaterial", material);
            Set(so, "_lineMaterial", lineMaterial);
            Set(so, "_resourceMaterial", resourceMaterial);
            Set(so, "_resourceCompute", resourceCompute);
            Set(so, "_terrain", terrain);
            Set(so, "_cameraRig", rig);
            Set(so, "_ui", doc);
            Set(so, "_sun", sun);
            so.ApplyModifiedPropertiesWithoutUndo();

            if (!EditorSceneManager.SaveScene(scene, ScenePath))
                throw new InvalidOperationException($"failed to save {ScenePath}");

            var others = EditorBuildSettings.scenes.Where(s => s.path != ScenePath)
                .Select(s => new EditorBuildSettingsScene(s.path, false));
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) }.Concat(others).ToArray();
            AssetDatabase.SaveAssets();
        }

        static void Set(SerializedObject so, string field, UnityEngine.Object value)
        {
            SerializedProperty p = so.FindProperty(field)
                                   ?? throw new InvalidOperationException($"{so.targetObject.GetType().Name}.{field} not found");
            p.objectReferenceValue = value ? value : throw new InvalidOperationException($"{field} value is null");
        }

        static Material EnsureMaterial() => EnsureMaterial(ShaderPath, MaterialPath, TerrainMaterialController.ShaderName, "TF_Terrain");

        static Material EnsureMaterial(string shaderPath, string materialPath, string shaderName, string materialName)
        {
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath)
                         ?? throw new InvalidOperationException($"missing {shaderPath}");
            if (shader.name != shaderName)
                throw new InvalidOperationException($"shader name '{shader.name}' != '{shaderName}'");

            var mat = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (mat == null)
            {
                mat = new Material(shader) { name = materialName };
                AssetDatabase.CreateAsset(mat, materialPath);
            }
            else if (mat.shader != shader)
            {
                mat.shader = shader;
                EditorUtility.SetDirty(mat);
            }
            return mat;
        }

        static PanelSettings EnsurePanelSettings()
        {
            var theme = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(ThemePath)
                        ?? throw new InvalidOperationException($"missing {ThemePath}");
            var ps = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
            if (ps == null)
            {
                ps = ScriptableObject.CreateInstance<PanelSettings>();
                AssetDatabase.CreateAsset(ps, PanelSettingsPath);
            }
            ps.themeStyleSheet = theme;
            ps.scaleMode = PanelScaleMode.ScaleWithScreenSize;
            ps.referenceResolution = ReferenceResolution;
            ps.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
            ps.match = 0.5f;
            ps.clearColor = false;
            EditorUtility.SetDirty(ps);
            return ps;
        }
    }
}
