namespace Terraforge.UI
{
    /// <summary>In-app attribution (T1.13). Mirrors ATTRIBUTION.md; AttributionTests checks the key strings match.</summary>
    public static class AttributionText
    {
        public const string GsiAttribution = "出典：国土地理院 標高タイル";
        public const string OsmAttribution = "© OpenStreetMap contributors, ODbL 1.0";
        public const string GsjAttribution = "産総研地質調査総合センター, 20万分の1日本シームレス地質図V2, オリジナル版, https://gbank.gsj.jp/seamless/";
        public const string GsiProcessing = "地理院タイル（標高タイル（基盤地図情報数値標高モデル））を加工して作成";

        public const string Body =
            "ELEVATION DATA\n" +
            GsiAttribution + "\n" +
            "Source: Geospatial Information Authority of Japan (GSI), elevation tiles dem_png, zoom 14, built from DEM10B.\n" +
            GsiProcessing + "\n" +
            "URL: https://cyberjapandata.gsi.go.jp/xyz/dem_png/{z}/{x}/{y}.png\n" +
            "Licence: GSI Content Terms of Use (PDL1.0); usable with source attribution.\n" +
            "Coverage: Mt. Fuji and Lake Yamanaka, lat 35.279959–35.450043 N, lon 138.619995–138.920059 E (3496 × 2430 px).\n" +
            "Resolution: about 7.80 m (E–W) × 7.77 m (N–S); elevation quantised to 0.01 m.\n" +
            "Access date: 2026-11-26.\n" +
            "Datum: JGD2011 latitude/longitude treated as WGS84 (difference well below DEM resolution). Native EPSG:3857 pixel grid, not reprojected.\n" +
            "PNG elevation encoding: 西岡芳晴・長津樹理, 情報地質 26(4), 2015.\n" +
            "Slope, aspect, contours, profiles and sector statistics are TERRAFORGE derivations (DERIVED). TERRAFORGE is not created or endorsed by GSI.\n\n" +
            "GEOLOGY (GSJ)\n" +
            GsjAttribution + "\n" +
            "Geological Survey of Japan, AIST, Seamless digital geological map of Japan V2 1:200,000, Original edition.\n" +
            "Licence: Japanese Government Standard Terms of Use v2.0 (政府標準利用規約 第2.0版準拠; compatible with CC BY 4.0).\n" +
            "Edited by TERRAFORGE: z13 raster tiles cropped to the DEM bbox and recoded to class indices by exact legend colour. Not produced or endorsed by GSJ/AIST.\n" +
            "Coverage: the DEM bbox; 12 legend classes; Lake Yamanaka has no polygon (NO DATA). Resolution: 1:200,000 map, z13 tiles (≈15.6 m pixels, 2×2 DEM cells).\n" +
            "Access date: 2026-11-26. Fetched by Tools/fetch_gsj_geology.py.\n\n" +
            "INFRASTRUCTURE (OSM)\n" +
            OsmAttribution + " — https://www.openstreetmap.org/copyright\n" +
            "Source: OpenStreetMap via Overpass API; highway=primary|secondary|tertiary, railway=rail (0 rail ways inside the bbox).\n" +
            "Coverage: the DEM bbox above; ways clipped to it. Resolution: OSM vertex positions (unmodified, draped on the DEM).\n" +
            "Access date: 2026-11-26. Fetched by Tools/fetch_osm.py.\n\n" +
            "FONTS (SIL Open Font License 1.1)\n" +
            "Barlow Condensed — © 2017 The Barlow Project Authors\n" +
            "Inter — © 2020 The Inter Project Authors\n" +
            "JetBrains Mono — © 2020 The JetBrains Mono Project Authors";
    }
}
