using System;
using System.Collections.Generic;
using System.IO;
using Terraforge.Geo;
using UnityEngine;

namespace Terraforge.Data
{
    public enum InfrastructureKind { Primary, Secondary, Tertiary, Rail }

    public sealed class InfrastructureLine
    {
        public long OsmId;
        public InfrastructureKind Kind;
        public string Name;
        public GeoPoint[] Points;
    }

    /// <summary>
    /// T3.4: OSM roads / rail as GeoJSON LineStrings (Tools/fetch_osm.py). © OpenStreetMap contributors, ODbL 1.0.
    /// Stored next to (not inside) the protected DEM folder: StreamingAssets/TerraforgeExtra/.
    /// </summary>
    public sealed class InfrastructureData
    {
        public const string FileName = "osm_infrastructure.geojson";
        public static string DefaultPath => Path.Combine(Application.streamingAssetsPath, "TerraforgeExtra", FileName);

        public readonly List<InfrastructureLine> Lines = new List<InfrastructureLine>();
        public string Attribution { get; private set; }
        public string AccessedUtc { get; private set; }

        public int VertexCount { get { int n = 0; foreach (var l in Lines) n += l.Points.Length; return n; } }

        public static InfrastructureData Parse(string json)
        {
            if (!(MiniJson.Parse(json) is Dictionary<string, object> root) || (root.TryGetValue("type", out object t) ? t as string : null) != "FeatureCollection")
                throw new FormatException("GeoJSON root must be a FeatureCollection");
            var d = new InfrastructureData
            {
                Attribution = root.TryGetValue("attribution", out object a) ? a as string : null,
                AccessedUtc = root.TryGetValue("accessed_utc", out object acc) ? acc as string : null,
            };
            if (!(root.TryGetValue("features", out object fo) && fo is List<object> features)) throw new FormatException("missing features");
            foreach (object fObj in features)
            {
                if (!(fObj is Dictionary<string, object> f)) throw new FormatException("feature must be an object");
                var geom = f["geometry"] as Dictionary<string, object> ?? throw new FormatException("feature without geometry");
                if (geom["type"] as string != "LineString") continue;
                var props = f.TryGetValue("properties", out object po) ? po as Dictionary<string, object> : null;
                string kind = props != null && props.TryGetValue("kind", out object k) ? k as string : null;
                var coords = (List<object>)geom["coordinates"];
                var pts = new GeoPoint[coords.Count];
                for (int i = 0; i < coords.Count; i++)
                {
                    var c = (List<object>)coords[i];
                    pts[i] = new GeoPoint((double)c[1], (double)c[0]); // GeoJSON order is [lon, lat]
                }
                d.Lines.Add(new InfrastructureLine
                {
                    OsmId = props != null && props.TryGetValue("osm_id", out object id) && id is double dv ? (long)dv : 0,
                    Kind = kind switch
                    {
                        "primary" => InfrastructureKind.Primary,
                        "secondary" => InfrastructureKind.Secondary,
                        "tertiary" => InfrastructureKind.Tertiary,
                        "rail" => InfrastructureKind.Rail,
                        _ => throw new FormatException($"unknown kind '{kind}'"),
                    },
                    Name = props != null && props.TryGetValue("name", out object nm) ? nm as string : null,
                    Points = pts,
                });
            }
            return d;
        }

        public static InfrastructureData Load(string path = null) => Parse(File.ReadAllText(path ?? DefaultPath));
    }
}
