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

## Fonts

None installed yet. They are added in T1.12.
