using System;
using NUnit.Framework;
using Terraforge.Data;

namespace Terraforge.Tests
{
    /// <summary>T3.5: the imported GSJ class raster aligns with the DEM grid and returns the published legend classes.</summary>
    public class GeologyTests
    {
        static (double col, double row) DemCell(DatasetMetadata m, double lat, double lon)
        {
            double n = 256.0 * (1 << m.zoom);
            double px = (lon + 180.0) / 360.0 * n;
            double s = Math.Sin(lat * Math.PI / 180.0);
            double py = (0.5 - Math.Log((1 + s) / (1 - s)) / (4 * Math.PI)) * n;
            return (px - m.pixel_origin_x - 0.5, py - m.pixel_origin_y - 0.5);
        }

        [Test]
        public void T3_5_Geology_AlignedWithDem_KnownClasses()
        {
            DatasetMetadata meta = DemLoader.LoadMetadata(DemLoader.DefaultDirectory);
            GeologyData g = GeologyData.Load();
            Assert.AreEqual(2, g.DemCellsPerPixel);
            Assert.AreEqual(meta.width / 2, g.Width);
            Assert.AreEqual(meta.height / 2, g.Height);
            Assert.AreEqual(meta.pixel_origin_x / 2, g.PixelOriginX, "z13 origin = z14 origin / 2");
            Assert.AreEqual(meta.pixel_origin_y / 2, g.PixelOriginY);
            StringAssert.Contains("Geological Survey of Japan", g.AttributionEn);
            StringAssert.Contains("Not produced or endorsed by GSJ", g.EditNotice);

            // Point legend API (2026-11-26): summit → H_vbs_al (basalt lava & pyroclastic rocks); Lake Yamanaka → no polygon.
            var summit = DemCell(meta, 35.3606, 138.7275);
            Assert.AreEqual("H_vbs_al", g.AtDem(summit.col, summit.row)?.Symbol);
            var lake = DemCell(meta, 35.415, 138.865);
            Assert.IsNull(g.AtDem(lake.col, lake.row), "lake centre has no geology polygon");

            long sum = 0;
            int noPoly = 0;
            foreach (byte b in g.Classes)
            {
                if (b == g.NoPolygonIndex) { noPoly++; continue; }
                Assert.Less(b, g.Legend.Count, "class index in legend");
            }
            foreach (GeologyClass c in g.Legend) sum += c.Cells;
            Assert.AreEqual(g.Classes.Length, sum + noPoly, "legend cell counts cover the raster");
            Assert.IsNull(g.AtDem(-5, 10));
        }
    }
}
