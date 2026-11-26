using System;
using System.Linq;
using NUnit.Framework;
using Terraforge.Analysis;
using Terraforge.Data;
using Terraforge.Geo;
using Terraforge.Rendering;
using Unity.Collections;
using UnityEditor;
using UnityEngine;
using TfRenderMode = Terraforge.Rendering.RenderMode;

namespace Terraforge.Tests
{
    public class TerrainShaderTests
    {
        [Test]
        public void T1_4_TerrainShader_AllModeVariantsAndPassesCompile()
        {
            Shader s = Shader.Find(TerrainMaterialController.ShaderName);
            Assert.IsNotNull(s, "shader not found");
            var mat = new Material(s);
            try
            {
                Assert.AreEqual(3, mat.passCount, "pass count");
                Assert.GreaterOrEqual(mat.FindPass("ForwardLit"), 0);
                Assert.GreaterOrEqual(mat.FindPass("DepthOnly"), 0);
                Assert.GreaterOrEqual(mat.FindPass("DepthNormals"), 0);

                var ctrl = new TerrainMaterialController(mat);
                foreach (TfRenderMode mode in Enum.GetValues(typeof(TfRenderMode)))
                {
                    ctrl.SetMode(mode);
                    for (int p = 0; p < mat.passCount; p++)
                        ShaderUtil.CompilePass(mat, p, forceSync: true);
                }

                ShaderMessage[] errors = ShaderUtil.GetShaderMessages(s)
                    .Where(m => m.severity == UnityEditor.Rendering.ShaderCompilerMessageSeverity.Error).ToArray();
                Assert.IsEmpty(errors, string.Join("\n", errors.Select(e => $"{e.file}:{e.line} {e.message}")));
                Assert.IsFalse(ShaderUtil.ShaderHasError(s), "ShaderHasError");
                Assert.IsTrue(s.isSupported, "isSupported");
            }
            finally { UnityEngine.Object.DestroyImmediate(mat); }
        }

        [Test]
        public void SetMode_EnablesExactlyOneModeKeyword()
        {
            var mat = TerrainMaterialController.CreateMaterial();
            try
            {
                var ctrl = new TerrainMaterialController(mat);
                foreach (TfRenderMode mode in Enum.GetValues(typeof(TfRenderMode)))
                {
                    ctrl.SetMode(mode);
                    string[] on = RenderModes.Keywords.Where(k => mat.IsKeywordEnabled(k)).ToArray();
                    CollectionAssert.AreEqual(new[] { RenderModes.Keywords[(int)mode] }, on, $"mode {mode}");
                    Assert.AreEqual(mode, ctrl.Mode);
                }
            }
            finally { UnityEngine.Object.DestroyImmediate(mat); }
        }

        [Test]
        public void Contours_OnlyPlanIntervalsAccepted()
        {
            var mat = TerrainMaterialController.CreateMaterial();
            try
            {
                var ctrl = new TerrainMaterialController(mat);
                foreach (float iv in new[] { 10f, 20f, 50f, 100f }) Assert.DoesNotThrow(() => ctrl.SetContours(iv, 5));
                Assert.Throws<ArgumentException>(() => ctrl.SetContours(30f, 5));
                Assert.Throws<ArgumentException>(() => ctrl.SetContours(50f, 0));
            }
            finally { UnityEngine.Object.DestroyImmediate(mat); }
        }

        [Test]
        public void LegendTextures_SharedSrgbLuts()
        {
            Assert.AreSame(LegendTextures.Elevation, LegendTextures.Elevation, "shared instance");
            Assert.AreEqual(256, LegendTextures.Elevation.width);
            Assert.AreEqual(6, LegendTextures.Slope.width);
            Assert.AreEqual(LegendTextures.SlopeBreaksDeg.Length, LegendTextures.Slope.width);
            Assert.AreEqual(8, LegendTextures.Aspect.width);
            Assert.AreEqual(LegendTextures.AspectLabels.Length, LegendTextures.Aspect.width);
            Assert.IsTrue(LegendTextures.Elevation.isDataSRGB, "elevation LUT sRGB");
            Color32 px = LegendTextures.Slope.GetPixel(3, 0);
            Assert.AreEqual(LegendTextures.ToColor(LegendData.SlopeClasses6[3]), px, "LUT pixel = generated table");
        }

        [Test]
        public void SectorOrigin_IsBBoxCorner_HalfPixelOutsideMeshEdge()
        {
            DatasetMetadata meta = DemLoader.LoadMetadata(DemLoader.DefaultDirectory);
            var frame = new LocalTangentPlane(meta.bbox_actual.Center);
            var nw = SectorLayout.NorthWestLocal(meta.bbox_actual, frame);
            var nwCentre = frame.ToLocal(Terraforge.Geo.WebMercator.PixelToGeo(meta.pixel_origin_x + 0.5, meta.pixel_origin_y + 0.5));
            Assert.AreEqual(meta.mean_dx_m * 0.5, nwCentre.x - nw.x, 0.2, "origin is half a cell west of the first column centre");
            Assert.AreEqual(meta.mean_dy_m * 0.5, nw.y - nwCentre.z, 0.2, "origin is half a cell north of the first row centre");
        }
    }
}
