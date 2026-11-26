using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Terraforge.Data
{
    public sealed class GeologyClass
    {
        public int Index;
        public string Symbol, LithologyEn, LithologyJa, AgeEn, GroupEn;
        public Color32 Color;
        public int Cells;
    }

    /// <summary>
    /// T3.5: GSJ Seamless Digital Geological Map of Japan V2 (1:200,000) as a z13 class raster aligned with the z14 DEM
    /// (each geology pixel = 2×2 DEM cells, same Web Mercator grid). Built by Tools/fetch_gsj_geology.py from exact legend
    /// colours only. Licence: Japanese Government Standard Terms of Use v2.0 (CC BY 4.0 compatible); attribution + edit notice.
    /// </summary>
    public sealed class GeologyData
    {
        public const string BaseName = "gsj_geology_z13";
        public static string DefaultDirectory => Path.Combine(Application.streamingAssetsPath, "TerraforgeExtra");

        public int Width, Height, NoPolygonIndex, DemCellsPerPixel;
        public long PixelOriginX, PixelOriginY;
        public byte[] Classes;
        public readonly List<GeologyClass> Legend = new List<GeologyClass>();
        public string AttributionJa, AttributionEn, EditNotice, License, AccessedUtc, Sha256;

        /// <summary>Class at a DEM raster position (column, row; integer = cell centre), or null for no polygon / outside.</summary>
        public GeologyClass AtDem(double col, double row)
        {
            int c = (int)Math.Floor((Math.Round(col) + 0.5) / DemCellsPerPixel);
            int r = (int)Math.Floor((Math.Round(row) + 0.5) / DemCellsPerPixel);
            if (c < 0 || r < 0 || c >= Width || r >= Height) return null;
            int k = Classes[r * Width + c];
            return k == NoPolygonIndex || k >= Legend.Count ? null : Legend[k];
        }

        public static GeologyData Load(string directory = null)
        {
            directory ??= DefaultDirectory;
            string json = File.ReadAllText(Path.Combine(directory, BaseName + ".json"));
            byte[] raw = File.ReadAllBytes(Path.Combine(directory, BaseName + ".raw"));
            var m = (Dictionary<string, object>)MiniJson.Parse(json);
            var d = new GeologyData
            {
                Width = (int)(double)m["width"],
                Height = (int)(double)m["height"],
                PixelOriginX = (long)(double)m["pixel_origin_x"],
                PixelOriginY = (long)(double)m["pixel_origin_y"],
                DemCellsPerPixel = (int)(double)m["dem_cells_per_pixel"],
                NoPolygonIndex = (int)(double)m["no_polygon_index"],
                AttributionJa = m["attribution_ja"] as string,
                AttributionEn = m["attribution_en"] as string,
                EditNotice = m["edit_notice"] as string,
                License = m["license"] as string,
                AccessedUtc = m["accessed_utc"] as string,
                Sha256 = m["sha256"] as string,
                Classes = raw,
            };
            if (raw.Length != d.Width * d.Height) throw new InvalidDataException($"geology raw has {raw.Length} bytes, expected {d.Width * d.Height}");
            foreach (object o in (List<object>)m["classes"])
            {
                var c = (Dictionary<string, object>)o;
                string hex = (string)c["rgb"];
                d.Legend.Add(new GeologyClass
                {
                    Index = (int)(double)c["index"],
                    Symbol = (string)c["symbol"],
                    LithologyEn = c["lithology_en"] as string,
                    LithologyJa = c["lithology_ja"] as string,
                    AgeEn = c["age_en"] as string,
                    GroupEn = c["group_en"] as string,
                    Color = new Color32(Convert.ToByte(hex.Substring(0, 2), 16), Convert.ToByte(hex.Substring(2, 2), 16), Convert.ToByte(hex.Substring(4, 2), 16), 255),
                    Cells = (int)(double)c["cells"],
                });
            }
            return d;
        }

        /// <summary>RGBA32 (sRGB) point-sampled texture of legend colours; alpha 0 = no polygon. Covers exactly the DEM extent.</summary>
        public Texture2D CreateTexture()
        {
            var px = new Color32[Width * Height];
            var clear = new Color32(0, 0, 0, 0);
            for (int i = 0; i < px.Length; i++)
            {
                int k = Classes[i];
                px[i] = k == NoPolygonIndex || k >= Legend.Count ? clear : Legend[k].Color;
            }
            // Texture row 0 = raster row 0 (north), matching the terrain UVs (v grows southward), as the slope texture does.
            var t = new Texture2D(Width, Height, TextureFormat.RGBA32, mipChain: false, linear: false)
            {
                name = "TF_Geology", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.DontSave,
            };
            t.SetPixels32(px);
            t.Apply(false, true);
            return t;
        }
    }
}
