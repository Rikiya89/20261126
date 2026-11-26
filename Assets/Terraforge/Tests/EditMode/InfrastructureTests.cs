using System;
using System.Collections.Generic;
using NUnit.Framework;
using Terraforge.Data;

namespace Terraforge.Tests
{
    /// <summary>T3.4: the OSM GeoJSON parses and every vertex lies inside the DEM bbox_actual.</summary>
    public class InfrastructureTests
    {
        [Test]
        public void T3_4_GeoJson_Parses_AllVerticesInsideBBox()
        {
            DatasetMetadata meta = DemLoader.LoadMetadata(DemLoader.DefaultDirectory);
            InfrastructureData d = InfrastructureData.Load();
            Assert.Greater(d.Lines.Count, 0, "no features");
            StringAssert.Contains("OpenStreetMap contributors", d.Attribution);
            StringAssert.Contains("ODbL", d.Attribution);
            var b = meta.bbox_actual;
            int n = 0;
            foreach (InfrastructureLine l in d.Lines)
            {
                Assert.GreaterOrEqual(l.Points.Length, 2, $"way {l.OsmId}");
                foreach (var p in l.Points)
                {
                    n++;
                    Assert.That(p.Lat >= b.lat_min && p.Lat <= b.lat_max && p.Lon >= b.lon_min && p.Lon <= b.lon_max,
                                $"way {l.OsmId} vertex {p.Lat},{p.Lon} outside bbox");
                }
            }
            Assert.AreEqual(n, d.VertexCount);
        }

        [Test]
        public void MiniJson_ParsesSubsetAndRejectsGarbage()
        {
            var o = (Dictionary<string, object>)MiniJson.Parse("{\"a\":[1,-2.5e3,true,null,\"x\\u00e9\\n\"],\"b\":{}}");
            var a = (List<object>)o["a"];
            Assert.AreEqual(1.0, a[0]);
            Assert.AreEqual(-2500.0, a[1]);
            Assert.AreEqual(true, a[2]);
            Assert.IsNull(a[3]);
            Assert.AreEqual("xé\n", a[4]);
            Assert.Throws<FormatException>(() => MiniJson.Parse("{\"a\":1,}"));
            Assert.Throws<FormatException>(() => MiniJson.Parse("[1 2]"));
        }
    }
}
