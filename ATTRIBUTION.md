# ATTRIBUTION

## Datasets

### GSI 標高タイル (DEM PNG), zoom 14

| Field | Value |
|---|---|
| Attribution | 出典：国土地理院 標高タイル |
| Processing statement | 地理院タイル（標高タイル（基盤地図情報数値標高モデル））を加工して作成 (decoded, mosaicked and cropped by `Tools/fetch_gsi_dem.py`; analysis layers are derived from it) |
| Source | Geospatial Information Authority of Japan (国土地理院), 標高タイル `dem_png`, built from 基盤地図情報数値標高モデル DEM10B |
| URL | `https://cyberjapandata.gsi.go.jp/xyz/dem_png/{z}/{x}/{y}.png` · tile list: https://maps.gsi.go.jp/development/ichiran.html · spec: https://maps.gsi.go.jp/development/demtile.html |
| Licence | 国土地理院コンテンツ利用規約 (GSI Content Terms of Use, revised 2025-11-20). The page says: "本サイトのコンテンツには特段の記載が無い限り公共データ利用規約（第1.0 版）（PDL1.0）が適用されています。" The tile list puts 標高タイル in section ■2, "基本測量成果以外で出典の記載のみで利用可能なもの" (usable without an application, as long as the source is credited). Verified at https://www.gsi.go.jp/kikakuchousei/kikakuchousei40182.html and https://maps.gsi.go.jp/development/ichiran.html on 2026-11-26. |
| Coverage | Mt. Fuji and Lake Yamanaka. Requested bbox: lat 35.28–35.45 N, lon 138.62–138.92 E. Actual bbox, snapped to pixel edges: lat 35.279959–35.450043 N, lon 138.619995–138.920059 E. Raster: 3496 × 2430 px. |
| Resolution | Zoom 14 Web Mercator pixels: about 7.80 m east–west and 7.77 m north–south at this latitude (mean per-row spacing, PLAN.md §3.1). Elevation is quantised to 0.01 m. |
| Access date | 2026-11-26 (UTC timestamp in `Assets/StreamingAssets/Terraforge/fuji_dem_z14.json`, `accessed_utc`) |

The tiles credit the PNG elevation encoding to: 西岡芳晴・長津樹理「PNG標高タイル －Web利用に適した標高ファイルフォーマットの考察と実装－」情報地質 第26巻第4号, 2015.

**Datum assumption.** JGD2011 latitude and longitude are treated as equal to WGS84. The difference between them is well below the DEM's resolution. The raster stays on its native EPSG:3857 pixel grid and is not reprojected (PLAN.md §1).

TERRAFORGE is not created or endorsed by GSI. Slope, aspect, contours, profiles and sector statistics are TERRAFORGE's own derivations.

### GSJ Seamless Digital Geological Map of Japan V2 (T3.5)

| Field | Value |
|---|---|
| Attribution | 産総研地質調査総合センター, 20万分の1日本シームレス地質図V2, オリジナル版, https://gbank.gsj.jp/seamless/ · Geological Survey of Japan, AIST, Seamless digital geological map of Japan V2 1:200,000, Original edition. https://gbank.gsj.jp/seamless/ |
| Edit notice (required by the licence) | Edited by TERRAFORGE: z13 raster tiles cropped to the DEM bbox and recoded to class indices by exact legend colour (`Tools/fetch_gsj_geology.py`). Not produced or endorsed by GSJ/AIST. |
| Source | GSJ Seamless V2 Web API 1.3.1: tiles `https://gbank.gsj.jp/seamless/v2/api/1.3.1/tiles/{z}/{y}/{x}.png?layer=g&type=original` and legend `…/legend.json` |
| Licence | 政府標準利用規約（第2.0版）準拠 (Japanese Government Standard Terms of Use v2.0), compatible with CC BY 4.0. Commercial use, modification and redistribution are allowed with attribution and an edit notice. Verified on 2026-11-26 at https://gbank.gsj.jp/seamless/agreement.html and https://www.gsj.jp/license/license.html. |
| Coverage | The DEM bbox_actual. 48 z13 tiles, giving a 1748 × 1215 px class raster with 12 legend classes. Lake Yamanaka (27,539 px) has no geology polygon and is shown as NO DATA. |
| Resolution | 1:200,000 map scale. z13 raster pixels are about 15.6 m, so each pixel covers 2 × 2 DEM cells on the same Web Mercator grid. Every pixel is an exact legend colour; 12 of 12 random pixels matched the per-pixel legend API. |
| Access date | 2026-11-26T07:33:11Z |

### OpenStreetMap infrastructure (T3.4)

| Field | Value |
|---|---|
| Attribution | © OpenStreetMap contributors, ODbL 1.0 — https://www.openstreetmap.org/copyright |
| Source | OpenStreetMap, queried through the Overpass API (`https://overpass-api.de/api/interpreter`) by `Tools/fetch_osm.py`; ways tagged `highway=primary|secondary|tertiary` and `railway=rail` |
| Licence | Open Database License (ODbL) 1.0. Free to use with attribution. If a modified version of the *database* is distributed, it must also be offered under ODbL (share-alike). |
| Coverage | The DEM bbox_actual (lat 35.279959–35.450043 N, lon 138.619995–138.920059 E). Ways are clipped to it and split where they leave it. The query returned 0 `railway=rail` ways inside this bbox. |
| Resolution | OSM vertex positions, unmodified apart from clipping. They are draped on the DEM for display. |
| Access date | 2026-11-26T07:27:20Z (also `accessed_utc` in `Assets/StreamingAssets/TerraforgeExtra/osm_infrastructure.geojson`) |

### Synthetic data (no external source)

The **resource field** (T3.6) is SIMULATED. It is a deterministic fBm noise field (seed 1337), generated in-app, with no real-world measurement and no geological meaning. The **suitability** layer (T3.1) is a HYPOTHETICAL SCENARIO computed from the GSI DEM with user-set thresholds. It is not an engineering assessment.

## Fonts

All three are licensed under the SIL Open Font License 1.1. Each folder in `Assets/Terraforge/Fonts/` holds the font file and its `OFL.txt`. The files were downloaded from the google/fonts repository (`ofl/…`) on 2026-11-26.

| Font | Use | File | Copyright |
|---|---|---|---|
| Barlow Condensed SemiBold | Major headings, wordmark, sector ID | `BarlowCondensed/BarlowCondensed-SemiBold.ttf` | © 2017 The Barlow Project Authors |
| Inter (variable) | UI labels | `Inter/Inter-Variable.ttf` | © 2020 The Inter Project Authors |
| JetBrains Mono (variable) | Coordinates and numbers | `JetBrainsMono/JetBrainsMono-Variable.ttf` | © 2020 The JetBrains Mono Project Authors |
