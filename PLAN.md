# TERRAFORGE — PLAN.md

**GEOSPATIAL RESOURCE INTELLIGENCE SYSTEM** · SURVEY. ANALYZE. EXTRACT.

This file is the single source of truth for building TERRAFORGE: an interactive 3D GIS terrain-intelligence application in Unity 6 (URP), built on real GSI elevation data, with real slope, aspect, contour and profile analysis, and an original industrial sci-fi / Neo-Swiss / technical-editorial interface.

The executor works through **§7 Tasks** from top to bottom, following **§10 Execution Rules**. §1, §3 and §8 are fixed decisions. Do not change them to make work easier. If a fixed decision turns out to be wrong in practice, stop and report the problem; do not silently diverge from it.

Status legend: `[ ]` todo · `[x]` done, with evidence · `[!]` blocked, with the reason written inline

---

## 0. Project Facts — filled by T0.1 from inspection, never guessed

| Item | Value |
|---|---|
| Unity version (ProjectVersion.txt) | 6000.6.7f1 (b22767f04f04): Unity 6 |
| Render pipeline + URP asset path | URP (com.unity.render-pipelines.universal 17.6.0). Quality levels: `Mobile` → `Assets/Settings/Mobile_RPAsset.asset`, `PC` (current, index 1) → `Assets/Settings/PC_RPAsset.asset` + `PC_Renderer.asset`. Global settings: `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`. GraphicsSettings `m_CustomRenderPipeline` is none, so quality levels drive the pipeline. |
| Active input handling (Player Settings) | `activeInputHandler: 1` (Input System Package (New) only) |
| UI framework already in use | none at runtime (SampleScene has no Canvas or UIDocument). uGUI 2.6.0 is installed but unused. TutorialInfo/ReadmeEditor uses editor-only USS. |
| Existing scenes / scripts / shaders / prefabs to preserve | Scenes: `Assets/Scenes/SampleScene.unity`. Scripts: `Assets/TutorialInfo/Readme.cs`, `Assets/TutorialInfo/Editor/ReadmeEditor.cs`. Assets: `Assets/Readme.asset`, `Assets/InputSystem_Actions.inputactions`, `Assets/Settings/*` (URP assets, renderers, volume profiles), `Assets/TutorialInfo/StyleSheets/*.uss`, `Assets/TutorialInfo/Icons/URP.png`. Shaders: none. Prefabs: none. |
| Packages present (Test Framework, Input System, Burst, Collections, Mathematics) | Test Framework 1.8.0 (builtin, transitive via com.unity.pipeline / ide.visualstudio / collections). Input System 1.20.1 (direct). Burst 2.0.0 (builtin, transitive via render-pipelines.core). Collections 6.6.0 (builtin, transitive via render-pipelines.core). Mathematics: in 6000.6 it is an engine module (`UnityEngine.MathematicsModule`, already referenced by every assembly), and the `com.unity.mathematics` 1.4.0 package is an empty forwarder. Also present but not on the allow-list: `com.unity.pipeline` 1.0.1 (pre-existing, left untouched). |
| Packages added by Phase 0 | none. Every §1 package is available. Mathematics is built into the engine. |
| Project instructions found (CLAUDE.md, README, docs) | none in the repo (no CLAUDE.md, README or docs/). Only `Assets/Readme.asset` (URP template tutorial). PLAN.md was at `.doc/PLAN.md` and was moved to the root per the run sequence. |
| Host OS / shell | macOS 26.7.3 (25G342), arm64 / zsh (check.sh runs under bash). Python 3.12, numpy 2.2.6, Pillow 11.3.0. |
| Git present + LFS available | git 2.54.0, no commits yet. git-lfs 3.7.1 with the global filter configured. `.gitattributes` tracks `Assets/StreamingAssets/Terraforge/*.raw` via LFS. |
| `UNITY_PATH` resolves | **not exported** in this shell. check.sh falls back to the Hub install matching ProjectVersion.txt: `/Applications/Unity/Hub/Editor/6000.6.7f1/Unity.app/Contents/MacOS/Unity` (6000.6.0f1 is also installed and is not used). |

---

## 1. Fixed Decisions

| Topic | Decision |
|---|---|
| Region | Mt. Fuji and Lake Yamanaka, Japan |
| Requested bbox (WGS84/JGD2011 lat/lon) | lat 35.28 – 35.45 N, lon 138.62 – 138.92 E. The actual bbox is snapped to pixel edges and recorded in metadata. |
| Elevation source | GSI 標高タイル `dem_png`, zoom 14 (DEM10B-derived, about 7.8 m ground spacing at this latitude). URL: `https://cyberjapandata.gsi.go.jp/xyz/dem_png/{z}/{x}/{y}.png` |
| Tile decoding | `x = R·2¹⁶ + G·2⁸ + B`. If `x < 2²³` → `h = 0.01·x` m. If `x == 2²³` → NoData. If `x > 2²³` → `h = 0.01·(x − 2²⁴)` m. |
| Datum note | JGD2011 lat/lon is treated as equal to WGS84 (difference well below DEM resolution). Record this assumption in ATTRIBUTION.md. |
| Raster CRS | Spherical Web Mercator (EPSG:3857) pixel grid, as delivered by the tiles. It is **not** reprojected. Row and column positions map to lat/lon through the exact inverse Mercator (§3.1). |
| Render / local frame | Local tangent plane at the bbox centre, using WGS84 ellipsoid radii. **+X = east, +Z = north, +Y = up**, in metres, float32 on the GPU. Geographic coordinates stay in `double` on the CPU and are never derived from transform positions. |
| Stored dataset | `Assets/StreamingAssets/Terraforge/fuji_dem_z14.raw`: float32, little-endian, row-major, row 0 = north. Plus `fuji_dem_z14.json` metadata (§7 T0.4). Stored in Git LFS when available; otherwise it is git-ignored and regenerated with the fetch script. |
| Analysis engine | Burst-compiled Jobs on the CPU, run **once at load**. Results are cached in NativeArrays and uploaded **once** as R16F / RG16F textures for display. Being CPU-side keeps the analysis testable in EditMode without a GPU. |
| GPU usage | Rendering, display-only derivations (contour lines, grid, highlights), and the effects in Phase 3. Compute shaders appear only in Phase 3 (simulated point cloud). |
| Terrain rendering | Custom chunked mesh with distance-based LOD. **Not** Unity's Terrain component (it caps resolution and limits the custom shading this project needs). |
| Shaders | Hand-written URP HLSL. No Shader Graph. No VFX Graph. |
| UI | UI Toolkit (UXML + USS). PanelSettings: Scale With Screen Size, reference 1920×1080, match 0.5. |
| Input | New Input System, using an `.inputactions` asset. |
| Packages allowed | com.unity.test-framework, com.unity.inputsystem, com.unity.burst, com.unity.collections, com.unity.mathematics. Each is added only if missing. Nothing else without stopping to ask. |
| Excluded | Cesium for Unity, 3D Tiles, GeoTIFF libraries, VFX Graph, Shader Graph, Unity Terrain, any third-party asset. |
| Target platform | Desktop Standalone (Windows / macOS). WebGL is out of scope, because compute shaders are unsupported there. |
| Fonts (SIL OFL) | Barlow Condensed (major headings) · Inter (UI text) · JetBrains Mono (coordinates and numbers). Font files and their OFL.txt go in `Assets/Terraforge/Fonts/`. If downloading isn't possible, use Unity's default font and record that as `[!]` on T1.12. |

---

## 2. Architecture

```
Assets/Terraforge/
  Runtime/                         asmdef: Terraforge.Runtime
    App/          TerraforgeApp (bootstrap, load orchestration), AppState (single state store, change events)
    Data/         DemRaster (NativeArray<float>, dims, NoData mask), DemLoader (async file read), DatasetMetadata
    Geo/          GeoPoint (double lat/lon), WebMercator (pixel <-> lat/lon), Ellipsoid (WGS84 M/N),
                  LocalTangentPlane (geo <-> local metres, double precision)
    Analysis/     GridSpacing (per-row dx/dy), DerivativesJob (Horn slope/aspect), ContourExtractor (Marching Squares),
                  ProfileSampler + ProfileMetrics, SectorGrid + SectorStats, Suitability (Phase 3)
    Terrain/      TerrainChunkBuilder, TerrainChunk (LOD strides 1/2/4/8), TerrainRenderer
    Rendering/    RenderMode enum, TerrainMaterialController (keywords + uniforms), LegendTextures
    Interaction/  CameraRig (orbit/pan/zoom/persp-ortho), HeightfieldPicker (ray-march + bisection)
    Selection/    SelectionState (point, sector, profile A/B), Markers
    UI/           Presenters per panel (TopBar, Layers, SectorAnalysis, Profile, Overlays), ControlRegistry
  Shaders/        TerraforgeTerrain.shader, TerraforgeLines.shader, (Phase 3) ResourceField.compute
  UI/             Terraforge.uxml, Terraforge.uss, PanelSettings.asset
  Input/          Terraforge.inputactions
  Fonts/
  Scenes/         Terraforge.unity (generated by SceneBuilder)
  Editor/         asmdef: Terraforge.Editor. SceneBuilder, CaptureTool, BenchmarkBuild
  Tests/EditMode/ asmdef: Terraforge.Tests.EditMode
    Reference/    PROTECTED georeference tests (G1–G4), written in Phase 0
Assets/StreamingAssets/Terraforge/   PROTECTED dataset + metadata
Tools/            fetch_gsi_dem.py, check.sh (+ check.ps1 on Windows), capture.sh, bench.sh
Docs/screenshots/
```

Data flow: DemLoader → DemRaster → GridSpacing → DerivativesJob → SectorStats. All of these are cached and computed once. Their output is uploaded once to TerrainMaterialController, and AppState plus the UI presenters query it.

Rules:
- No allocations per frame in Update / LateUpdate. Reuse buffers. UI labels update only when their value changes.
- No analysis inside Update. Changing a parameter (contour interval, suitability thresholds) schedules a job; its result is applied when the job completes.
- Changing vertical exaggeration touches only a material uniform and the picker's scale. **Analysis data never reads exaggerated heights.**
- Mesh generation happens once per chunk per LOD level and is cached. No mesh is rebuilt because of camera movement.

---

## 3. Analysis Specification

### 3.1 Grid, coordinates, spacing
- Raster size W×H. Pixel (c, r) has its centre at global Web Mercator pixel coordinates `(X0 + c + 0.5, Y0 + r + 0.5)` at zoom 14.
- Inverse Mercator, where n = 256·2¹⁴: `λ = (px / n)·360 − 180`; `φ = atan(sinh(π·(1 − 2·py / n)))`.
- WGS84: a = 6378137, e² = 0.00669437999014. Meridian radius `M(φ) = a(1−e²)/(1−e² sin²φ)^1.5`. Prime-vertical radius `N(φ) = a/√(1−e² sin²φ)`.
- Per-row ground spacing:
  - `dx_r = N(φ_r)·cos φ_r·Δλ`, where `Δλ = 2π/n` radians
  - `dy_r = M(φ_r)·(φ_{r−1} − φ_{r+1})/2`
  - At the first and last rows, use one-sided differences.
- Local frame, with origin (φ0, λ0) at the bbox centre:
  - `east = N(φ0)·cos φ0·(λ − λ0)`
  - `north = M(φ0)·(φ − φ0)`
  - This is the inverse, computed in double. The error is below 0.1% across this extent, and that figure is documented.

### 3.2 Slope and aspect — Horn (1981) 3×3
Name the 3×3 window, with north at the top:
```
a b c
d e f
g h i
```
- `∂h/∂x (east)  = ((c + 2f + i) − (a + 2d + g)) / (8·dx_r)`
- `∂h/∂y (north) = ((a + 2b + c) − (g + 2h + i)) / (8·dy_r)`
- `slope θ = atan(√((∂h/∂x)² + (∂h/∂y)²))`, in degrees
- `aspect = atan2(−∂h/∂x, −∂h/∂y)`, in degrees normalised to [0, 360). This is the downslope direction, measured clockwise from north. The arguments are y = east component, x = north component.
- Flat: if θ < 1.0°, aspect = −1 and the UI shows "FLAT".
- Edges: replicate the border values. NoData cells propagate NoData.

### 3.3 Contours
- **Display:** the shader draws iso-lines from interpolated height per pixel, anti-aliased with `fwidth`. Interval choices are 10 / 20 / 50 / 100 m, with a major line every 5th interval. Major and minor lines differ in width and opacity.
- **Vector:** ContourExtractor runs Marching Squares on the DEM, with saddle cells resolved by the centre average, and outputs polylines. They are used for (a) the selected-elevation contour highlight and (b) elevation labels along major contours. They are re-extracted only when the interval or selection changes, on a background job.

### 3.4 Terrain profile (cross-section)
- Inputs: geographic points A and B.
- Sampling: straight line in the local frame, uniform step = min(dx, dy) at the midpoint latitude, N = ceil(D/step) + 1 samples including both endpoints. Bilinear interpolation in raster space.
- D = horizontal Euclidean distance in the local frame. The test cross-checks it against Haversine (R = 6371008.8).
- Metrics, every one labelled in the UI:
  - Horizontal distance
  - Min elevation
  - Max elevation
  - **Relief** = max − min
  - **Net Δh** = h_B − h_A (signed)
  - **Mean slope** = mean over segments of `atan(|Δh_i| / Δs_i)`, in degrees
  - **Net grade** = `atan(|h_B − h_A| / D)`, in degrees

### 3.5 Sectors
- 1 km × 1 km cells in the local frame, aligned north and anchored at the north-west corner of the bbox.
- ID `SEC-RRCC`: RR = row counted from the north, CC = column counted from the west, both zero-padded.
- Cached stats per sector: min, max and mean elevation; mean slope; share of cells with slope above 30°; NoData count.

### 3.6 Picking
- Ray against the heightfield in the local frame, with the current exaggeration applied.
- March at a step of 0.5 × cell size; when the ray crosses the surface, refine with 8 bisection steps.
- Return GeoPoint (double), raster elevation (bilinear), slope, aspect and sector ID. Values come from the cached analysis arrays, never from mesh vertices.

### 3.7 Suitability — Phase 3, HYPOTHETICAL SCENARIO
- A cell is suitable when slope ≤ S_max (default 15°), elevation is within [E_min, E_max] (default 800–2000 m), and it is not flagged as water (slope < 0.5° over a 5×5 window with relief < 0.5 m).
- Parameters are adjustable in the UI. Output is a mask texture plus a suitable-area % per sector.
- The label always reads "HYPOTHETICAL SCENARIO — NOT AN ENGINEERING ASSESSMENT".

### 3.8 Simulated resource field — Phase 3, SIMULATED
- 3D fBm scalar field with a fixed, displayed seed, sampled on a voxel lattice under the terrain down to 500 m below the surface.
- Rendered as an instanced point cloud via compute + `DrawProceduralIndirect`.
- No geological meaning is claimed. The layer header, legend and every sector readout carry the SIMULATED tag and show the seed.

---

## 4. Data Honesty Rules

Every numeric readout in the UI carries a provenance tag:

| Tag | Meaning | Examples |
|---|---|---|
| `DEM` | Value from the source dataset, interpolated at most | Elevation |
| `DERIVED` | Computed from DEM data by a documented formula | Slope, aspect, contours, profile metrics, sector stats |
| `SCENARIO` | Result of user-set hypothetical criteria | Suitability |
| `SIMULATED` | Synthetic data with no real-world measurement | Resource field |
| `NO DATA` | Shown instead of any invented value when data is missing | Geology layer if no dataset is imported |

Additional rules:
- Never show a value whose source isn't available.
- Record the source, licence, coverage, resolution and access date of every dataset in ATTRIBUTION.md and in the in-app attribution panel.

---

## 5. Visual System

**Palette**

| Name | Hex |
|---|---|
| Carbon Black | #111214 (background) |
| Graphite | #282B2D (panels) |
| Off White | #E8E8DF (text, lines) |
| Industrial Yellow | #E2F52B |
| Warning Orange | #F46A35 |

- Yellow is used **only** for active controls, selections, key measurements and operational indicators.
- Orange is used only for warnings and SIMULATED / SCENARIO badges.

**Data colour scales.** These must be perceptually uniform and colour-blind-safe. They are separate from the UI palette, and each one has a legend with ticks and units.

| Data | Scale |
|---|---|
| Elevation | sequential (cividis or batlow) |
| Slope | sequential, classed at 0 / 5 / 15 / 30 / 45 / 60+ ° |
| Aspect | cyclic, 8 classes (N…NW), desaturated where slope < 5° |

**Solid mode.** Off-white / graphite hillshade from a fixed NW light at 315° azimuth, 45° altitude. Thin contour lines. This is a survey-model look, not satellite imagery.

**Typography**
- Barlow Condensed, uppercase, for major headings
- Inter for labels; uppercase tracking +0.08em on technical labels
- JetBrains Mono for all coordinates and numbers, with tabular digits and fixed decimals:
  - lat/lon to 5 decimals with N/E
  - elevation to 1 decimal, in m
  - slope and aspect to 1 decimal, in °

**Detail vocabulary.** Every detail element must encode something. Use: 1px dividers, rectangular panels (corner radius 0–2px), a technical grid, sector IDs, coordinate ticks, measurement annotations, warning hatch stripes **only** on SIMULATED / SCENARIO elements, directional arrows on the compass and aspect, legends and a scale bar.

**Avoid.** Glow and bloom on UI, glassmorphism, rounded cards, decorative HUD elements with no data behind them, animated noise. No assets, logos or layouts copied from Arknights: Endfield or any other game.

---

## 6. UI Specification

### Layout
At the 1920×1080 reference, scaled by PanelSettings. It must also work at 2560×1440.

| Region | Size and behaviour |
|---|---|
| Top bar | 56 px |
| Left panel | 300 px, collapsible |
| Right panel | 340 px, collapsible |
| Bottom panel | 240 px, collapsible |
| Viewport | The remainder, always the dominant area |

### Top bar
- Wordmark: TERRAFORGE
- Subtitle: GEOSPATIAL RESOURCE INTELLIGENCE SYSTEM
- Region: MT. FUJI / YAMANAKA
- CRS: "EPSG:3857 GRID · LOCAL ENU (WGS84)"
- Dataset status, e.g. "GSI DEM10B · z14 · 7.8 m · LOADED"
- Current render mode
- FPS readout (a debug toggle)

### Left panel — Data Layers
Each layer row has: visibility toggle, opacity slider, layer-specific parameters, and its provenance tag.

| Layer | Parameters |
|---|---|
| Elevation | Gradient choice, min/max clamp |
| Contours | Interval, major every N |
| Slope | Class breaks shown |
| Aspect | — |
| Geology (Phase 3) | Shows NO DATA if not imported |
| Resource (Phase 3) | SIMULATED, seed |
| Infrastructure (Phase 3) | — |
| Sector grid | — |

The panel also holds the render mode selector (Solid, Wireframe, Contours, Elevation, Slope, Aspect) and the vertical exaggeration slider (1.0–5.0×, default 1.5×).

### Right panel — Sector Analysis
Values update when the selection changes. Each value carries its provenance tag (§4).
- Sector ID
- Latitude, longitude
- Elevation
- Slope
- Aspect, with a compass arrow
- Geology
- Suitability
- Resource
- Sector stats block

### Bottom panel — Terrain Profile
- Chart drawn with Painter2D from the real profile samples
- Distance axis in km and elevation axis in m, with ticks
- Metrics row (§3.4)
- Hovering the chart moves a marker on the 3D profile line, and hovering the terrain near the line moves the chart cursor
- Clear button

### Viewport overlays
- Compass (rotates with the camera)
- Scale bar (recomputed from camera distance and FOV, or ortho size)
- Coordinate readout under the cursor
- Selected-point marker with a leader line
- Profile A/B markers
- Sector outline
- Elevation labels on major contours

### Input map

| Input | Action |
|---|---|
| LMB drag | Orbit |
| RMB or MMB drag | Pan |
| Wheel | Zoom toward the cursor |
| LMB click | Select a point |
| Shift + LMB | Set profile A, then B |
| O | Toggle perspective / orthographic (smooth, 0.35 s) |
| R | Reset the camera |
| F | Focus the selection |
| T | Top view, north up |
| P | Presentation mode (hide panels) |
| F11 | Fullscreen |

### Motion
- Panels slide and clip open in 180 ms with ease-out cubic.
- Camera transitions use critically damped smoothing.
- Values change instantly, never tweened, because numbers must never show fake intermediate states.

### Rule
**Every visible control works.** A control that isn't implemented is not rendered at all. ControlRegistry enforces this, and test U1 checks it.

---

## 7. Tasks

### Phase 0 — Foundation and Harness (attended run)
- [x] **T0.1** Inspect the project and fill in §0. Read the project instructions. Check: §0 contains no `TBD`.
  - Evidence: §0 is filled from ProjectVersion.txt, manifest.json, packages-lock.json, Quality/Graphics/ProjectSettings and the Assets tree. `grep -c TBD` on §0 = 0. No §0 fact conflicts with §1 (Unity 6, URP, new Input System).
- [x] **T0.2** Create the §2 folders and the three asmdefs. Add only the missing §1 packages and record them in §0. Check: `check.sh` → `PASS compile`.
  - Evidence: `bash Tools/check.sh` → `PASS compile` (full output under T0.5). Folders: §2 tree plus `Docs/screenshots/`. Asmdefs: `Terraforge.Runtime` (refs Burst, Collections, InputSystem), `Terraforge.Editor`, `Terraforge.Tests.EditMode`. Packages added: none (see §0).
- [x] **T0.3** Write `Tools/check.sh` (plus `check.ps1` if the host is Windows). It must:
  - run a batchmode compile (`-batchmode -nographics -quit -logFile Logs/check/compile.log`) and fail on any `error CS`
  - run EditMode tests (`-runTests -testPlatform EditMode -testResults Logs/check/editmode.xml`)
  - print one `PASS <TestName>` or `FAIL <TestName>` line per test, plus a summary `PASS editmode n=<count>`
  - verify the dataset's sha256 against `fuji_dem_z14.json` and print `PASS data`
  - exit non-zero on any failure
  
  Check: running it prints `PASS compile`, `PASS editmode`, `PASS data`.
  - Evidence: prints `PASS compile`, a per-test `PASS <name>` line for each test, `PASS editmode n=8` and `PASS data`, and exits 0 (output under T0.5). Negative check: with a temporary `Assert.Fail` test, it printed `FAIL Harness_MustReportFail`, `FAIL editmode n=9 failed=1` and exited 1. The temporary test was then removed. It refuses to run while the Editor has the project open. No check.ps1, because the host is macOS.
- [x] **T0.4** Write `Tools/fetch_gsi_dem.py` (Python 3 + numpy + Pillow). It must:
  - compute the tile range for the bbox at z14 and download it with a polite delay, caching to `Tools/.cache/`
  - decode tiles per §1, mosaic them, and crop to pixel-snapped bbox edges
  - write the raw file and metadata JSON with these fields:
    - `source`, `url_template`, `zoom`, `width`, `height`, `pixel_origin_x`, `pixel_origin_y`
    - `bbox_requested`, `bbox_actual`
    - `elevation_min`, `elevation_max`, `nodata_count`
    - `sha256`
    - `license`, `attribution`, `accessed_utc`
  - create `ATTRIBUTION.md`: verify GSI's current terms of use, and include the attribution string 「出典：国土地理院 標高タイル」 plus the datum assumption
  
  Check: the script runs and the metadata contains every field.
  - Evidence: `python3 Tools/fetch_gsi_dem.py` → 165 tiles (x 14500..14514, y 6464..6474), 0 missing. width 3496, height 2430, pixel origin (3712880, 1614054). bbox_actual lat 35.279959–35.450043, lon 138.619995–138.920059. mean dx 7.8004 m, dy 7.7656 m. elevation 377.16–3774.04 m, nodata_count 0. sha256 `b212c861297668865e2c97e8a3be7561b029e2139bbf1724292cfa3c1ed76f76`. All required metadata fields are present. ATTRIBUTION.md was written, with the GSI terms verified online on 2026-11-26.
- [x] **T0.5** Implement DemRaster, DemLoader, WebMercator, Ellipsoid and LocalTangentPlane. Write the **protected** reference tests G1–G4 in `Tests/EditMode/Reference/`. Check: `check.sh` passes, including G1–G4.
  - Evidence:
    ```
    INFO UNITY_PATH unset or invalid; using Hub install for 6000.6.7f1: /Applications/Unity/Hub/Editor/6000.6.7f1/Unity.app/Contents/MacOS/Unity
    PASS compile
    PASS Ellipsoid_RadiiAtEquatorAndPole
    PASS WebMercator_ForwardInverse_RoundTrip(35.28d,138.62d)
    PASS WebMercator_ForwardInverse_RoundTrip(35.45d,138.92d)
    PASS WebMercator_ForwardInverse_RoundTrip(35.3606d,138.7275d)
    PASS G1_ArgmaxElevation_Within300mOfFujiSummit
    PASS G2_MaxElevation_Between3740And3780
    PASS G3_LakeYamanaka_MedianElevationAndFlatness
    PASS G4_LocalFrame_OrientationScaleAndRoundTrip
    PASS editmode n=8
    PASS data
    exit 0
    ```
  - Files: `Runtime/Geo/{GeoPoint,Ellipsoid,WebMercator,LocalTangentPlane}.cs`, `Runtime/Data/{DatasetMetadata,DemRaster,DemLoader}.cs`, `Tests/EditMode/Reference/GeoreferenceTests.cs` (G1–G4), `Tests/EditMode/GeoMathTests.cs`. Python pre-check on the dataset: argmax is 7.96 m from the summit; the G3 5×5 window is 980.5 m and flat.

### Phase 1 — MVP (LOOP)
- [x] **T1.1** Async DemLoader (file read off the main thread) and DatasetMetadata binding. Check: a test asserts the loaded dimensions equal the metadata.
  - Evidence: `bash Tools/check.sh` → `PASS compile`, `PASS T1_1_LoadAsync_DimensionsMatchMetadata`, `PASS T1_1_LoadAsync_PreCancelled_IsCanceled`, G1–G4 still PASS, `PASS editmode n=10`, `PASS data`, exit 0. No leak warnings in `Logs/check/editmode.log`. Persistent NativeArray allocation on a thread-pool thread works on 6000.6.7f1.
  - Files: `Runtime/Data/DemDataset.cs` (new; constructor validates width/height/length/origin/NoData count against metadata, throws `InvalidDataException`), `Runtime/Data/DemLoader.cs` (+`LoadAsync(string, CancellationToken)` via `Task.Run`; `Load` unchanged), `Tests/EditMode/DemLoaderAsyncTests.cs`.
- [x] **T1.2** GridSpacing and DerivativesJob (Burst) → cached slope/aspect arrays, plus R16F/RG16F textures uploaded once. Check: S1–S7.
  - Evidence: `bash Tools/check.sh` → `PASS compile`, `PASS S1_PlaneRisingEast30_Slope30_Aspect270`, `PASS S2_PlaneRisingNorth_Aspect180`, `PASS S3_PlaneRisingSouth_Aspect0`, `PASS S4_PlaneRisingWest_Aspect90`, `PASS S5_Flat_Slope0_AspectMinus1`, `PASS S6_AnisotropicSpacing_Slope30` ×3 (E, N, NE), `PASS S7_Exaggeration1xVs3x_AnalysisByteIdentical` (real dataset), `PASS NoData_PropagatesToWindowOnly`, `PASS Textures_UploadedOnce_HalfFormats`, G1–G4 still PASS, `PASS editmode n=21`, `PASS data`, exit 0. Mutation check: with the dzdy divisor changed to `Dx[r]`, check.sh printed `FAIL S6_AnisotropicSpacing_Slope30(0.0d,1.0d)` and exited non-zero. The file was then restored.
  - Files: `Runtime/Analysis/{GridSpacing,DerivativesJob,TerrainAnalysis}.cs`, `Runtime/Rendering/ShaderIds.cs`, `Tests/EditMode/DerivativesTests.cs`.
  - Texture choice: `SlopeTexture` is RHalf (slope °) and `GradientTexture` is RGHalf (∂h/∂x, ∂h/∂y). The shader derives hillshade normals and per-pixel aspect from the interpolated gradient, which avoids the 359°→0° seam that a filtered aspect texture would have. Aspect stays a CPU array for readouts. NaN = NoData. Texture row r = raster row r, so v grows southward.
- [x] **T1.3** TerrainChunkBuilder: 256-quad chunks, LOD strides 1/2/4/8 chosen by camera distance with hysteresis, local-frame vertices, exaggeration via a uniform only. Check: a test asserts chunk count and bounds match the raster extent; S7 still passes.
  - Evidence: `bash Tools/check.sh` → `PASS compile`, `PASS T1_3_ChunkCountAndBounds_MatchRasterExtent` (14×10 = 140 chunks, every quad covered once, union bounds = pixel-centre corners in the local frame ±0.01 m), `PASS ChunkMesh_AllLods_CountsIndicesAndUpwardWinding`, `PASS S7_TerrainExaggeration1xVs3x_AnalysisAndMeshUnchanged`, `PASS S7_Exaggeration1xVs3x_AnalysisByteIdentical`, 17 × `PASS` LodSelector contract tests (initial band, dead band, multi-level jumps, no flicker), `PASS editmode n=41`, `PASS data`, exit 0. No leak warnings.
  - Files: `Runtime/Terrain/{TerrainChunkBuilder,TerrainRenderer,LodSelector}.cs`, `Tests/EditMode/TerrainChunkTests.cs`.
  - Choices the plan leaves open: LOD thresholds of 3 / 7 / 15 km with a ±15% hysteresis band. Ortho cameras use the perspective-equivalent distance. A 60 m edge skirt on each chunk hides T-junction cracks between LODs. Meshes are built lazily per chunk and LOD, then cached and made GPU-only. Vertex format is float3 position (raw height) + float2 raster UV, with 32-bit indices (257² > 65535). Bounds are pre-scaled to the 5× maximum exaggeration, so changing exaggeration only touches `_TF_Exaggeration`.
- [x] **T1.4** `TerraforgeTerrain.shader` (URP HLSL) with modes Solid, Wireframe (cell lines via `fwidth`, no geometry shader), Contours, Elevation, Slope and Aspect; legend gradient textures; sector grid overlay; selection outline. Check: compiles; screenshots come in T1.14.
  - Evidence: `bash Tools/check.sh` → `PASS compile`, `PASS T1_4_TerrainShader_AllModeVariantsAndPassesCompile` (6 mode variants × 3 passes compiled synchronously via `ShaderUtil.CompilePass`, no error-level `ShaderMessage`, `ShaderHasError` false, `isSupported` true), `PASS SetMode_EnablesExactlyOneModeKeyword`, `PASS Contours_OnlyPlanIntervalsAccepted`, `PASS LegendTextures_SharedSrgbLuts`, `PASS SectorOrigin_IsBBoxCorner_HalfPixelOutsideMeshEdge`, `PASS editmode n=46`, `PASS data`, exit 0. No leak warnings.
  - Negative check: an undeclared identifier injected into the **Aspect** branch only (not the default variant) gave `FAIL T1_4_…` with `TerraforgeTerrain.shader:179 undeclared identifier 'tf_undefined_symbol'` and exit 1. The file was restored and re-run clean (results above).
  - Visual result: **UNVERIFIED** until T1.14 capture. No claims about appearance.
  - Files: `Shaders/TerraforgeTerrain.shader` (passes ForwardLit / DepthOnly / DepthNormals; the renderer is Forward+ with the depth texture required, so every pass applies the same exaggerated vertex transform; one `UnityPerMaterial` CBUFFER; only the 6 mode keywords, no URP shadow/light multi_compiles), `Runtime/Rendering/{RenderMode,LegendData,LegendTextures,TerrainMaterialController}.cs`, `Runtime/Analysis/SectorLayout.cs`, `Tests/EditMode/TerrainShaderTests.cs`.
  - Data scales: generated by matplotlib 3.11.2 in a scratch venv into `LegendData.cs` (not hand-typed):
    - Elevation: cividis, 256 entries.
    - Slope: 6 classes, "PuBu" sampled at 0.15 + 0.85·i/5.
    - Aspect: 8 classes, cyclic "twilight" at i/8. Desaturated to 25% below 5°, graphite "FLAT" below 1°.
    - The LUTs are shared sRGB textures, so the T1.11 legends will reuse the same instances.
  - Other choices:
    - Hillshade uses light dir (−0.5, 0.7071, 0.5) (az 315°, alt 45°) on the exaggerated gradient normal.
    - Contours: minor 0.75 px and major 1.5 px; minor lines fade once they get closer than ~4 px.
    - Wireframe lines are on the raster cell grid, coarsened in powers of 2 to stay ≥ ~4 px apart.
    - The sector grid origin is the bbox NW corner (`SectorLayout.NorthWestLocal`), not the mesh edge.
    - Selection outline is Industrial Yellow; hover outline and grid are Off White.
    - NoData is tested by bit pattern.
- [x] **T1.5** SceneBuilder: menu `TERRAFORGE/Build Scene`, also runnable with `-executeMethod`. It generates `Scenes/Terraforge.unity` with the bootstrap, camera rig, light, UIDocument and PanelSettings. Check: batchmode `-executeMethod` exits 0; a test opens the scene and asserts the required components exist with no missing references.
  - Evidence: `Unity -batchmode -nographics -executeMethod Terraforge.Editor.SceneBuilder.BuildFromCommandLine` → `exit=0`, log `TERRAFORGE: scene written to Assets/Terraforge/Scenes/Terraforge.unity`. `bash Tools/check.sh` → `PASS compile`, `PASS T1_5_Scene_HasRequiredComponentsAndWiring`, `PASS T1_5_Scene_NoMissingScriptsOrReferences`, `PASS editmode n=48`, `PASS data`, exit 0. No leak warnings.
  - Negative check: the UI reference was set to null in the scene YAML and TerrainRenderer's script GUID was replaced with a fake one. Both T1_5 tests failed (`expected exactly one TerrainRenderer`, `missing script on Terrain`, `missing reference TerraforgeApp/TerraforgeApp._terrain`, `unresolved guid deadbeef…`), and the run exited 1. The scene was then regenerated with the builder and re-checked clean (results above).
  - Files: `Editor/SceneBuilder.cs`, `Runtime/App/{TerraforgeApp,AppState}.cs`, `Runtime/Interaction/CameraRig.cs` (stub; behaviour comes in T1.6), `UI/{Terraforge.uxml (placeholder root; T1.11 fills it), TerraforgeTheme.tss, PanelSettings.asset}`, `Shaders/TF_Terrain.mat`, `Scenes/Terraforge.unity` (generated), `Tests/EditMode/SceneBuilderTests.cs`. The test asmdef now also references `Terraforge.Editor`. `ProjectSettings/EditorBuildSettings.asset`: Terraforge.unity is the first enabled build scene, and SampleScene is kept but disabled.
  - Choices:
    - Scene: Sun, CameraRig (Camera tagged MainCamera, Carbon Black #111214 solid clear, FOV 45, clip 10–200000 m, start (0, 18000, −26000) looking at (0, 1500, 0)), Terrain, UI (UIDocument), TerraforgeApp.
    - TerraforgeApp references a material **asset**, so the shader is included in builds. At runtime it clones the material, so the asset is never mutated.
    - Load path: `LoadAsync` → `GridSpacing.FromRaster` → the derivatives job is polled with `Awaitable.NextFrameAsync` (nothing blocks the main thread) → `UploadTextures` → material setup (elevation range from the metadata min/max, sector grid NW origin, hidden) → `TerrainRenderer.Init`.
    - PanelSettings: ScaleWithScreenSize, 1920×1080, match 0.5. The theme imports `unity-theme://default` (T1.12 adds the USS).
    - Sun: forward (0.5, −0.7071, −0.5), i.e. az 315° / alt 45°, the same direction as the shader hillshade. Shadows off.
    - Visual and runtime (Play mode) result: **UNVERIFIED**. Only the edit-time structure is tested.
- [x] **T1.6** CameraRig + `.inputactions` (§6 input map), smooth perspective/orthographic switch (ortho size matched to perspective view height at the focus distance), reset, focus, top view. Check: unit tests on the pure maths (pitch clamp, matched ortho size).
  - Evidence: `bash Tools/check.sh` → `PASS compile`, 47 T1.6 tests PASS: `T1_6_PitchClamp` ×8, `T1_6_MatchedOrthoSize_IsHalfHeightAtFocusDistance` ×3, `T1_6_MatchedOrtho_FocusPlaneProjectsIdentically_ForEveryBlend`, `T1_6_LodDistance_OfMatchedOrthoCamera_EqualsFocusDistance`, the §6 bindings ×13, orientation/pose ×7, and `ZoomAbout_*` ×14. Then `PASS editmode n=111`, `PASS data`, exit 0.
  - Negative check: computing the matched size as `tan(fov)` instead of `tan(fov/2)` made 5 T1.6 tests fail and the run exit 1. The code was then restored.
  - Files: `Runtime/Interaction/{CameraMath,CameraRig}.cs`, `Input/Terraforge.inputactions` (map `Viewport`; every §6 row has an explicit GUID), `Editor/SceneBuilder.cs` (assigns the actions asset and home focus), `Runtime/Terrain/TerrainRenderer.cs` (`LodDistance` now calls `CameraMath.DistanceForOrthoSize`), and `Tests/EditMode/CameraMathTests.cs`. The Editor and test asmdefs now reference `Unity.InputSystem`.
  - Choices:
    - **Projection switch.** O blends the perspective and orthographic matrices element by element over 0.35 s (ease-in-out cubic). Pressing O again mid-blend reverses from the current blend value.
    - **Orthographic standoff.** A fully orthographic camera sits at least 50 km back. Its size is `d·tan(fov/2)`, so the image is unchanged, but terrain behind the focus is no longer near-clipped.
    - **Smoothing.** Input only moves the target pose, and the camera follows with SmoothDamp (critically damped).
    - **Pitch range.** 5°–90°.
    - **Wheel.** One notch zooms by 0.85×, toward the point under the cursor; the input settings use `UniformAcrossAllPlatforms` (±1 per notch).
    - **P and F11.** Both are handled in `TerraforgeApp`.
  - Play-mode feel: **UNVERIFIED**.
- [x] **T1.7** HeightfieldPicker per §3.6. Check: K1.
  - Evidence: check.sh → `PASS K1_RayStraightDownOntoSummit_ElevationWithin1m` at 1×, 1.5× and 3×, plus `PASS K1_ObliqueRay_HitsTargetOnLakeYamanaka` (within 5 m), `PASS K1_RayMissingTerrain_ReturnsFalse` and `PASS RasterLocalMap_MatchesFrameAndRoundTrips`.
  - Files:
    - `Runtime/Interaction/HeightfieldPicker.cs`: slab clip, a march at 0.5 × cell size, then 8 bisection steps. Elevation is bilinear; slope and aspect come from the nearest cell of the cached arrays.
    - `Runtime/Analysis/RasterLocalMap.cs`: separable raster↔local tables in double.
    - `Runtime/App/AppState.cs`: selection, hover and profile state.
    - `Runtime/App/TerraforgeApp.cs`: click to select, hover pick, and the rig's zoom-to-cursor uses this picker.
    - `Tests/EditMode/PickingSectorTests.cs`.
- [x] **T1.8** SectorGrid + SectorStats (cached), sector hover and select. Check: K2.
  - Evidence: check.sh → `PASS K2_SummitSector_StableAcrossRuns_AndEqualsBruteForce` (summit sector SEC-0909; the brute force re-derives sector membership per cell through `frame.ToLocal`) and `PASS SectorGrid_IdFormatAndNorthWestOrigin`.
  - Files: `Runtime/Analysis/{SectorGrid,SectorStats}.cs`. SectorStats is a single-pass Burst IJob, scheduled at load and awaited without blocking the main thread.
  - Hover and select drive the shader's hover outline and selection outline rects.
- [x] **T1.9** Contours per §3.3, covering both display and vector. Check: C1, C2.
  - Evidence: check.sh → `PASS C1_Cone_EveryVertexAtRadius50`, `PASS C2_Cone_ExactlyOneClosedLoop_NoNaN`, `PASS Contours_Saddle_ResolvedByCentreAverage` and `PASS Contours_MajorLevels`.
  - Files: `Runtime/Analysis/ContourExtractor.cs` (Burst IJob: marching squares, saddles resolved by the centre average, segments stitched by edge ID), `Shaders/TerraforgeLines.shader`, `Runtime/Rendering/LineLayer.cs`, `Tests/EditMode/ContourProfileTests.cs`.
  - Display contours stay in the terrain shader. The vector contours drive:
    - the selected-elevation contour (yellow line layer), re-extracted on selection by a background job;
    - the anchors for major-contour labels, re-extracted when the interval changes.
  - The terrain shader gained `_TF_Layer` (data-layer opacity, contour overlay opacity, grid opacity) for the T1.11 layer rows.
- [x] **T1.10** ProfileSampler + ProfileMetrics, A/B markers, profile line draped on the terrain. Check: P1–P3.
  - Evidence: check.sh → `PASS P1_KnownPlane_ExactMetrics_DistanceMatchesHaversine`, `PASS P2_ProfileAcross30DegPlane_MeanSlope30` and `PASS P3_SampleCount_EndpointsIncluded`.
  - Files: `Runtime/Analysis/ProfileSampler.cs` (`ProfileSampler`, `Profile`, `ProfileMetrics`).
  - App behaviour: Shift+click sets A, then B (a third click starts a new A). The profile is drawn as a draped yellow line with vertical A/B markers. Hovering the terrain within 16 px of the line sets `AppState.ProfileCursor`, which draws the cursor marker.
- [x] **T1.11** UI Toolkit shell per §6: all panels, presenters bound to AppState, legends, scale bar, compass, coordinate readout, provenance tags, ControlRegistry. Check: U1.
  - Evidence: check.sh → `PASS U1_EveryControlHasHandler_AndRequiredNamesExist`, `PASS U1_Enforce_HidesUnboundControl`, `PASS U1_SyncReflectsState`, `PASS editmode n=116`, `PASS data`, exit 0.
  - Files:
    - `UI/Terraforge.uxml`: top bar, left / right / bottom panels, viewport overlays and the attribution modal.
    - `Runtime/UI/ControlRegistry.cs`: `Enforce()` hides any `tf-control` that has no handler.
    - `Runtime/UI/UiControls.cs`: every control mutates AppState or a UI-local state.
    - `Runtime/UI/TerraforgeUi.cs`: presenters, overlays, compass, scale bar, readout, contour labels, markers.
    - `Runtime/UI/ProfileChart.cs`: Painter2D chart with km/m ticks and a two-way cursor.
    - `Runtime/UI/Format.cs`.
  - Layer model:
    - The render-mode selector picks the base shading.
    - The Elevation, Slope and Aspect rows: turning a row on switches to that mode, and each row's opacity blends its colours over the hillshade (`_TF_Layer.x`).
    - Contours and the sector grid are overlays, each with its own opacity.
  - Omitted, because no control may exist without a working implementation (§6 rule): the Elevation "gradient choice" control (only cividis is in LegendData; there is no second validated scale), and the Phase 3 rows (Geology, Resource, Infrastructure, suitability). Geology is shown in the right panel as `NO DATA` (§4).
- [x] **T1.12** Fonts and the USS theme per §5. Check: font files and their OFL.txt are present (or `[!]` with the fallback recorded); U1 still passes.
  - Evidence: check.sh → `PASS T1_12_FontsAndOflPresent_AndUssUsesThem`. The fonts and each `OFL.txt` come from google/fonts `ofl/` (Barlow Condensed SemiBold, Inter variable, JetBrains Mono variable). U1 still passes. ATTRIBUTION.md has a Fonts table.
  - Files: `UI/Terraforge.uss` (§5 palette as variables, 0–2 px radii, 1 px dividers, 180 ms ease-out-cubic panel transitions, provenance tag styles) and `Fonts/**`.
- [x] **T1.13** In-app attribution panel (opened from the top bar) mirroring ATTRIBUTION.md. Check: a test asserts the panel's text contains the GSI attribution string.
  - Evidence: check.sh → `PASS T1_13_AttributionPanel_ContainsGsiAttribution_AndMirrorsAttributionMd`. The panel text contains 「出典：国土地理院 標高タイル」, and its key strings also appear in ATTRIBUTION.md.
  - Files: `Runtime/UI/AttributionText.cs`. The panel opens from "DATA SOURCES" in the top bar.
  - Japanese glyphs: verified in `Docs/screenshots/attribution_1920x1080.png`. 「出典：国土地理院 標高タイル」 renders through the OS font fallback on macOS. Fallback on Windows is **UNVERIFIED**; if it fails there, add Noto Sans JP (OFL).
- [x] **T1.14** CaptureTool + `Tools/capture.sh`: batchmode **without** `-nographics` renders each render mode at 1920×1080 and 2560×1440 to `Docs/screenshots/<mode>_<w>x<h>.png`. Check: the files exist. If no GPU or display is available, mark `[!] UNVERIFIED — capture requires GPU`.
  - Evidence: `bash Tools/capture.sh` prints `PASS Docs/screenshots/<mode>_<w>x<h>.png` ×12 and `PASS capture`. Each image is a composite of the scene RT and the UI Toolkit panel RT.
  - Files: `Editor/CaptureTool.cs`, `Runtime/App/CaptureDriver.cs`, `Tools/capture.sh`.
  - How the capture works: batchmode **with** graphics enters Play mode, then the driver adds the showcase state (summit selected; profile from 35.352 N, 138.655 E to 35.415 N, 138.865 E) and renders every mode at both sizes.
  - Review round 1 (read every screenshot) fixed:
    - the scale-bar label never updating (a NaN comparison);
    - contour labels overflowing into the left panel (the viewport now clips);
    - the default light horizontal scroller (now hidden, with a thin dark vertical scroller);
    - missing contour labels in the first capture (the driver now waits for the contour job);
    - the compass "N" overlapping the needle.
  - check.sh after the fixes: `PASS compile`, `PASS editmode n=116`, `PASS data`, exit 0.
  - Not yet reviewed (Phase 2):
    - FPS and frame timing remain **UNMEASURED** until T2.2.
    - Hover/cursor visuals and how mouse and keyboard interaction feels are **UNVERIFIED**. The pick probe (`pick probe viewport=null … ok=True`) only shows that the UI does not block viewport input.
  - Noted for T2.1/T2.2, not fixed yet:
    - The marker label string is rebuilt with `$"…"` every frame while something is selected.
    - `UiControls.Sync` runs on every hover change.
    - The aspect indicator is a symmetric bar, so north and south can't be told apart.

### Phase 2 — Visual Review and Performance (attended run, human in the loop)
- [x] **T2.1** Run capture, read every screenshot, review against the §5/§6 checklist, and fix concrete defects. At most 3 rounds.
  - Evidence: 2 rounds. Every screenshot read, with pixel measurements of panel borders on `solid_*.png`. After round 2: `bash Tools/check.sh` → `PASS compile`, `PASS editmode n=116`, `PASS data`, exit 0; `bash Tools/capture.sh` → 12 × `PASS …png`, `PASS capture`.
  - §5/§6 checklist (after fixes):
    - [x] top bar 56 px, left 300, right 340, bottom 240 at 1920×1080 (measured 56/300/340/240); ×1.333 at 2560×1440 (75/400/453/320)
    - [x] viewport is the dominant area
    - [x] wordmark, subtitle, region, CRS, dataset status, mode, FPS toggle
    - [x] compass, scale bar, coordinate readout, selection marker + leader, A/B markers, sector outline, major-contour labels
    - [x] provenance tag on every readout
    - [x] yellow only on active controls / selection / key values; orange unused (no SCENARIO/SIMULATED yet)
    - [x] radii 0–2 px, 1 px dividers, no glow
    - [x] legends with ticks + units; profile chart axes in km / m
  - Round 1 defects fixed:
    - Top bar and bottom panel were flex-shrunk to 53 / 225 px (main row's content height). Fix: `flex-shrink: 0` on both; `.tf-main` gets `flex-basis: 0; min-height: 0`.
    - Left-panel scroller covered the right-edge slider thumbs. Fix: 10 px right padding on scroll content.
    - Chart y-axis forced to start at 0, and the "m" unit label overlapped the top tick. Fix: finer nice-step; the unit rides on the top tick.
    - Scale bar read "2.00 km". Fix: `Format.ScaleBar` → "2 km". `Format.Distance` is unchanged; the profile metric still shows 20.32 km.
    - Aspect indicator was a symmetric bar. Fix: Painter2D arrow (shaft + head), rotated by aspect.
    - A/B marker labels vanished on pale slope classes. Fix: 1 px carbon border.
    - Capture hover state was overwritten: the batchmode pointer sits at (0,0), which cleared hover and the profile cursor. Fix: `TerraforgeApp.PointerHoverEnabled`, turned off by the driver. The readout, chart cursor and 3D cursor marker are now visible in captures.
    - Hover was re-picked only when the pointer moved, so the readout went stale while the camera moved. Fix: re-pick when the pointer, view matrix or projection matrix changes.
    - Per-frame allocations:
      - the marker label string is now built once per selection;
      - `ProfileChart.CursorText` is cached per sample index;
      - `UiControls.Sync` no longer runs on Hover / ProfileCursor changes.
  - Round 2 defects fixed:
    - Scale-bar label was illegible over light terrain. Fix: carbon backing panel.
    - Compass "N" touched the needle. Fix: needle moved down 2 px.
  - Known, not fixed:
    - The yellow profile line has low contrast over the palest slope classes. Lines are 1 px, so a casing is not possible.
    - A contour label can sit under an A/B marker; there is no label collision avoidance.
    - Hover and keyboard/mouse feel in a live session: **UNVERIFIED**.
- [x] **T2.2** `Tools/bench.sh`: build a development Standalone player, run it with `-terraforgeBenchmark -screen-width 1920 -screen-height 1080` (a 20 s scripted orbit across every render mode), and write `Logs/bench.json` with avg / p95 / p99 frame ms, GC allocations per frame, and peak memory. If it can't be run, record UNMEASURED. Never estimate.
  - Evidence: `bash Tools/bench.sh` → `PASS bench build`, `PASS bench`. `Logs/bench.json` (final run):
    ```
    build development · OSXPlayer · Apple M2 (Mac14,2) · Metal · 1920x1080 windowed · vsync_count 0 · target_frame_rate -1
    scenario: 20 s orbit (yaw 360°, pitch 25–55°, distance 12–35 km), all 6 modes, selection + profile set, 2 s warm-up excluded
    frames 9058 · fps_avg 452.9 · frame_ms avg 2.208 / p50 2.154 / p95 2.695 / p99 3.587 / max 18.969
    gc_alloc_bytes_per_frame_avg 19.6 · frames_with_gc_alloc 452 / 9058
    peak_total_used_memory_mb 584.1 (reserved and system-used peaks also in the json)
    ```
  - First run, before the fix: 8225 frames; 2.432 / 3.012 / 5.445 ms (avg / p95 / p99); **6132 / 8225 frames allocated**, about 6 allocations per frame.
    - Cause: while the camera orbits, every frame re-picked the terrain and rebuilt the hover readout string (the T2.1 stale-hover fix).
    - Fix: camera-only re-picks are throttled to 10 Hz. Pointer-driven picks stay immediate.
  - The remaining 452 allocating frames (≈ 22.6 per second) are not attributed by profiler; the 10 Hz readout accounts for up to about 200 of them. Per-frame allocation is therefore **not zero**. Recorded as a known limitation.
  - Files:
    - `Runtime/App/BenchmarkDriver.cs`: auto-spawned by `-terraforgeBenchmark`; preallocated buffers; ProfilerRecorder "GC Allocated In Frame" / "Total Used Memory"; nearest-rank percentiles.
    - `Editor/BenchmarkBuild.cs`: development build to `Builds/Bench/` (git-ignored); PlayerSettings untouched.
    - `Tools/bench.sh`: runs the binary inside the .app directly, so it gets the exit code.
    - `Runtime/Interaction/CameraRig.cs`: `InputEnabled`, `SetTargetPose`.
  - Caveat: these are development-build numbers on one machine, not a release build.

### Phase 3 — Extended (LOOP)
- [x] **T3.1** Suitability scenario per §3.7, with layer, sector % and badge. Check: a test on a synthetic grid gives the expected mask.
  - Evidence: check.sh → `PASS compile`, `PASS T3_1_SyntheticGrid_ExpectedMask`, `PASS T3_1_SectorShare_EqualsBruteForce_AndParamsRerun`, U1 ×3 PASS, `PASS editmode n=118`, `PASS data`.
    - The synthetic 20×12 grid covers:
      - slope exactly at S_max and +0.001°;
      - elevation 799.9 / 800 / 2000 / 2000.1 m;
      - a flat patch on the SE border (interior and clamped-corner cells → water; edge cells → not water);
      - a NoData cell, plus window cells touching it;
      - a flat patch with 0.6 m relief (not water).
    - The whole mask and the per-sector shares are compared against an independent brute-force reference, under two parameter sets.
  - Mutation check: `s <= SlopeMax` → `s < SlopeMax` made both T3_1 tests FAIL. The file was then restored.
  - Python pre-check on the real raster: the Lake Yamanaka centre (35.415 N, 138.865 E) is water. 1.29% of all cells are water, 68% of a 120×300 lake window, and 55% of cells are suitable at the defaults.
  - Water-rule reading of §3.7: every cell in the 5×5 window has slope < 0.5°, AND the window relief is < 0.5 m. Edges clamp; a window that touches NoData is never water.
  - Files:
    - `Runtime/Analysis/Suitability.cs`: water mask built once (Burst); mask + sector-share jobs chained per parameter change; R8 point texture.
    - `Runtime/App/{AppState,TerraforgeApp}.cs`: Scenario/Results changes; jobs polled in Update, never blocking.
    - `Shaders/TerraforgeTerrain.shader`: `_TF_Scenario` uniform; orange 8 px screen-space hatch on suitable cells only. Uniform-driven, so no keyword is stripped in player builds.
    - `TerrainMaterialController.SetSuitability`.
    - UXML/USS: SUITABILITY layer row (toggle, opacity, max slope 1–45°, elevation band, legend, the fixed "HYPOTHETICAL SCENARIO — NOT AN ENGINEERING ASSESSMENT" note); viewport SCENARIO badge with hatch and current parameters; right-panel SUITABILITY row (cell class + sector %) with a SCENARIO tag.
    - `UiControls` / `UiNames` and `Format.Band`.
    - `Tests/EditMode/SuitabilityTests.cs`.
  - Visual result: captured under T3.2/T3.3 (`suitability_*.png`).
- [x] **T3.2** Scan effect: a radial sweep from the selected point, played once on selection to show the sampling radius used for sector stats. No looping ambient animation. Check: compiles; capture.
  - Evidence: check.sh → `PASS compile`, `PASS T1_4_TerrainShader_AllModeVariantsAndPassesCompile` (with the new uniforms), `PASS T3_2_Scan_ExpandsOnce_ThenHidden`, `PASS T3_2_CoverRadius_ReachesFarthestSectorCorner`, `PASS editmode n=121`, `PASS data`. capture.sh → `PASS Docs/screenshots/scan_{1920x1080,2560x1440}.png`, `PASS capture`.
    - Pixel diff of `scan_1920x1080` against `solid_1920x1080`: 803 px changed, bbox (654,378)–(884,487), around the summit selection.
  - Design:
    - The ring expands from the selected point to `CoverRadius`, the distance to the farthest corner of the selected sector. That is the area the §3.5 sector stats sample.
    - Cells of the selected sector inside the ring get a 12% yellow tint.
    - Timing: ease-out cubic over 1.2 s, fading out over the last 25%. It plays once per selection and nothing loops.
    - `_TF_Scan` is a uniform, not a keyword. The phase is a plain value (`TerraforgeApp.ScanPhase`) that drivers can freeze.
  - Files: `Runtime/Rendering/OneShotEffects.cs`, `Shaders/TerraforgeTerrain.shader`, `TerrainMaterialController.SetScan`, `Runtime/App/TerraforgeApp.cs`, `Runtime/App/CaptureDriver.cs` (extra shots), `Tools/capture.sh`, `Tests/EditMode/OneShotEffectsTests.cs`.
- [x] **T3.3** Contour highlight: the selected-elevation iso-line from T1.9 pulses once, then stays solid. Check: capture.
  - Evidence: capture.sh → `PASS Docs/screenshots/contourpulse_{1920x1080,2560x1440}.png`, `PASS capture`. `PASS T3_3_Pulse_Once_ThenSolid`.
    - The shot selects a flank point at 35.3606 N, 138.7000 E (2164.8 m, SEC-0907) and freezes the pulse at phase 0.5, so the 2164.8 m iso-line is drawn whitened.
    - Pixel diff against `solid_1920x1080`: 8677 px changed.
    - The first attempt used the summit selection. Its 3771 m line is a tiny loop, so only 4 px changed, which is why the shot uses the flank point.
  - Timing: a single sine bump toward white over 0.9 s (`_TF_Pulse` in TerraforgeLines.shader), then solid yellow. It starts when the selected contour job completes.
  - Also fixed in this round: the right-panel SUITABILITY row clipped its SCENARIO tag. The sector share moved to its own "SUITABLE AREA" row in the sector statistics block, with a SCENARIO tag.
- [x] **T3.4** Infrastructure: `Tools/fetch_osm.py` (Overpass, highway=primary|secondary|tertiary, railway=rail) → GeoJSON in StreamingAssets → lines draped on the terrain. Attribution "© OpenStreetMap contributors, ODbL". Check: a test parses the GeoJSON and asserts all vertices are inside the bbox.
  - Evidence: `python3 Tools/fetch_osm.py` → `456 features, 8049 vertices, kinds {secondary: 99, primary: 13, tertiary: 344}`, accessed 2026-11-26T07:27:20Z. One Overpass 502 was retried. A Python re-check found 0 of 8049 vertices outside bbox_actual.
    - check.sh → `PASS T3_4_GeoJson_Parses_AllVerticesInsideBBox`, `PASS MiniJson_ParsesSubsetAndRejectsGarbage`, `PASS T1_13_…` (now also mirrors the OSM attribution).
    - Mutation check: one vertex injected at 138.95 E gave `FAIL … vertex 35.4,138.95 outside bbox`. The file was restored byte-identical.
    - capture → `PASS infrastructure_{1920x1080,2560x1440}.png`; 7003 px darker than `solid_1920x1080`.
  - **Rail: 0 ways.** Overpass returns no `railway=rail` way inside this bbox; the Fujikyu and JR Gotemba lines lie just outside it. Recorded in the UI summary ("RAIL 0 WAYS IN BBOX") and in ATTRIBUTION.md. The bbox was not widened.
  - Files:
    - `Tools/fetch_osm.py`: generic User-Agent; Liang–Barsky clipping with way splitting; cache in `Tools/.cache/osm/`.
    - `Assets/StreamingAssets/TerraforgeExtra/osm_infrastructure.geojson`.
    - `Runtime/Data/{MiniJson,InfrastructureData}.cs`.
    - `TerraforgeApp.BuildInfrastructure`: segments densified to min(dx, dy) and draped on raw heights.
    - `LineLayer.{SetVisible,SetOpacity,SetTintRgb}`.
    - Left-panel INFRASTRUCTURE row with an OSM tag; ATTRIBUTION.md and AttributionText.cs.
  - Round-1 visual fix: off-white roads vanished on the Solid hillshade. Roads are now carbon on the light modes and off-white on Wireframe/Contours.
  - Known limitation: at 1 px the roads are similar in weight to contour lines.
- [x] **T3.5** Geology: evaluate the GSJ Seamless Digital Geological Map of Japan (1:200,000) for licence and offline access. If it's usable, import it as a class raster with its legend. If not, the layer shows NO DATA and `[!]` records why. Never fabricate.
  - Evaluation (verified online 2026-11-26): **usable**.
    - Licence: 政府標準利用規約（第2.0版）準拠, compatible with CC BY 4.0. Attribution and an edit notice are required.
    - Tiles: paletted PNG, no anti-aliasing. All 3,118,189 opaque pixels are exact legend colours, and no legend colour maps to two symbols.
  - Evidence: `python3 Tools/fetch_gsj_geology.py` → `tiles 48, grid 1748×1215 at z13 origin (1856096,827468), classes 12, no-polygon px 27539, spot checks 12/12 OK`.
    - The 12 spot checks compare raster pixels with the per-pixel legend API.
    - The import aborts on any non-legend colour or partial alpha.
    - check.sh → `PASS T3_5_Geology_AlignedWithDem_KnownClasses` (z13 origin = z14 origin / 2; summit = `H_vbs_al` per the point API; Lake Yamanaka centre = no polygon; legend counts cover the raster), `PASS T1_13_…` (GSJ attribution mirrored).
    - capture → `PASS geology_{1920x1080,2560x1440}.png`. The right panel reads "BASALT LAVA & PYROCLASTIC ROCKS" with a GSJ tag at the summit.
  - Alignment: the DEM z14 origin and size are even, so each z13 geology pixel covers exactly 2×2 DEM cells. Same Web Mercator grid, so no resampling is needed.
  - Lake Yamanaka has no polygon and shows NO DATA (§4).
  - Files: `Tools/fetch_gsj_geology.py`, `Assets/StreamingAssets/TerraforgeExtra/gsj_geology_z13.{raw,json}`, `Runtime/Data/GeologyData.cs`, terrain shader `_TF_Geology` / `_TF_GeologyTex` (point-sampled legend colours, hillshade-modulated), `TerrainMaterialController.SetGeology`, GEOLOGY layer row with legend sorted by area, right-panel geology readout, `Tests/EditMode/GeologyTests.cs`, ATTRIBUTION.md / AttributionText.cs.
- [x] **T3.6** Simulated resource point cloud per §3.8 (compute + `DrawProceduralIndirect`, a single draw), with SIMULATED tags everywhere. Check: a test asserts the same seed gives the same field; U1.
  - Evidence: check.sh →
    - `PASS T3_6_SameSeed_SameField_DifferentSeed_Differs`
    - `PASS T3_6_Gpu_MatchesCpuReference_AndIsDeterministic` (1024 points, GPU vs CPU max error < 1e-4)
    - `PASS T3_6_Generate_OnRealDem_PointCountMatchesCpu_AndRepeats` (log: `voxels 127840, points gpu 19474 cpu 19474`)
    - `PASS T1_5_…` (compute shader and point material wired as assets)
    - U1 ×3 PASS, `PASS editmode n=127`
  - Mutation check: one HLSL hash constant changed (277803737 → 277803739) gave `FAIL … GPU vs CPU max error 0.552` and `FAIL … GPU 22000 vs CPU 19474`. The file was restored.
  - capture → `PASS resource_{1920x1080,2560x1440}.png`. Shows the orange point clusters, the SIMULATED badge with seed and lattice parameters, and right-panel RESOURCE `0.52 · SEED 1337` plus RESOURCE INDEX (sector), both tagged SIMULATED.
  - Design:
    - Field: 4-octave fBm of value noise (quintic fade) on a PCG integer-hash lattice, λ 1500 m, fixed seed 1337.
    - Implemented twice with identical arithmetic: `Runtime/Rendering/ResourceField.cs` (CPU reference) and `Shaders/ResourceFieldNoise.hlsl`.
    - Lattice: 200 m columns × 10 layers at 50 m steps (0–500 m below the DEM surface) = 127,840 voxels. Points with value > 0.62 are appended (19,474).
    - The compute shader `ResourceField.compute` runs once per seed. `CopyCount` feeds the instance count, and the draw is one `Graphics.RenderPrimitivesIndirect` call per frame.
    - 6 vertices per point form a camera-facing quad from `SV_VertexID`, because point topology is 1 px on D3D11.
    - ZTest Always, so the sub-surface cloud shows through the terrain.
    - Sector means (SIMULATED) are computed on a background task.
- [x] **T3.7** Presentation mode: panels hidden, slow cinematic orbit on a precomputed path, any input exits. Check: U1.
  - Evidence: check.sh → `PASS U1_EveryControlHasHandler_AndRequiredNamesExist` (new `tf-btn-presentation` bound), `PASS U1_Enforce_HidesUnboundControl`, `PASS U1_SyncReflectsState`, `PASS T3_7_Path_PeriodicContinuousAndClamped`, `PASS T3_7_PresentationState_TogglesAndRaisesOnce`, `PASS editmode n=129`, `PASS data`. capture → `PASS presentation_{1920x1080,2560x1440}.png` (panels, badges, readout and marker labels hidden; exit hint shown).
  - Path:
    - `PresentationPath` is precomputed on entry: 720 samples, one 360° revolution per 120 s, starting from the current yaw.
    - Pitch 32 ± 7°, distance 26 ± 5 km, around the home focus.
    - It feeds the rig's critically damped target pose.
  - Exit rule:
    - Any key press, mouse button or wheel exits. Raw mouse motion does **not**, so jitter can't exit immediately.
    - The P press that entered is ignored on its entry frame; P pressed again exits like any key.
    - The top-bar "PRESENT (P)" button enters.
  - Live feel (smoothness, exit responsiveness): **UNVERIFIED**. Only the captured state and the pure path are tested.

### Phase 4 — Delivery
- [x] **T4.1** README.md covering: setup (Unity version, `UNITY_PATH`, Python dependencies, the fetch script, Git LFS), how to run, controls, architecture summary, analysis formulas (link to §3), and the data honesty rules.
  - Evidence: `README.md` sections:
    - Setup: Unity 6000.6.7f1, `UNITY_PATH` fallback, Python numpy/Pillow (+certifi), all three fetch scripts, Git LFS.
    - Run: Build Scene → Play; check/capture/bench tools.
    - Controls: the §6 input map plus the PRESENT button.
    - Architecture summary and data flow.
    - Analysis formulas, linking PLAN.md §3.1–§3.8.
    - Data honesty: the §4 tags plus GSJ/OSM.
- [x] **T4.2** ATTRIBUTION.md complete: every dataset with source, licence, coverage, resolution and access date; every font with its licence.
  - Evidence: ATTRIBUTION.md has a field table for each dataset with Attribution, Source, Licence, Coverage, Resolution and Access date:
    - GSI 標高タイル: PDL1.0 terms; accessed 2026-11-26.
    - GSJ Seamless V2: Japanese Government Standard Terms v2.0, CC BY 4.0-compatible; includes the required edit notice; accessed 2026-11-26.
    - OpenStreetMap: ODbL 1.0, share-alike note; accessed 2026-11-26T07:27:20Z.
  - A "Synthetic data" note covers the SIMULATED resource field and the SCENARIO suitability.
  - Fonts table: Barlow Condensed, Inter and JetBrains Mono, all SIL OFL 1.1, each shipped with its OFL.txt.
  - T1.13 checks that the in-app panel mirrors the GSI, OSM and GSJ attribution strings and the fonts.
- [x] **T4.3** `REPORT.md` covering: implemented features, the verification table (every §8 ID with PASS / FAIL / UNVERIFIED), benchmark results or UNMEASURED, and known limitations.
  - Evidence: `REPORT.md` contains:
    - the feature table;
    - the §8 table, built from a fresh final run (`Logs/check/final.txt`: `PASS compile`, `PASS editmode n=129`, `PASS data`, exit 0) — all 19 IDs PASS;
    - the benchmark from a fresh run on the final build: `bash Tools/bench.sh` → `PASS bench`. Defaults: 8424 frames, 2.374 / 3.969 / 5.561 ms (avg / p95 / p99). All Phase 3 layers on: 7961 frames, 2.512 / 4.690 / 5.648 ms;
    - the capture summary;
    - known limitations and UNVERIFIED items.

### Phase 5 — Instagram Reel (attended run)
> Planned by: opus-5-5 at effort medium on 2026-11-27. Implement with Sonnet 5 at default effort. Spec: **§11**. §10 rules apply.

- [x] **T5.1** `Runtime/App/ReelTimeline.cs` (pure static, §11.3) + `Tests/EditMode/ReelTests.cs` with **R1–R3** (§11.7). Learning-mode contribution: write the class with `Pose(...)` as `throw new NotImplementedException()` plus a TODO, ask the user to write the body (5–8 lines). If the user delegates, transcribe §11.3 verbatim. Check: `bash Tools/check.sh` → PASS R1–R3, all prior tests still PASS.
  - Evidence: check.sh → `PASS R1_Segments_LocalFrames_AndModeOrder`, `PASS R2_LoopSeam_StepEqualsRegularStep_InMagnitude`, `PASS R3_Ranges_OverAllFrames`, `PASS editmode n=132` (129 + 3), `PASS data`, exit 0. `Pose` was transcribed from §11.3 by the executor after the user delegated it (raw yaw, no 360° wrap).
- [x] **T5.2** Unity frame recorder (§11.4): make `CaptureDriver.Composite`, `Read`, `ContourJobsIdle`, `Summit`, `ProfileA`, `ProfileB` `internal`; add `Runtime/App/ReelDriver.cs`; add `CaptureTool.ReelFromCommandLine()` + the `TF_CAPTURE_KIND` switch. Run it once by hand (the batchmode command in §11.6, step 2). Check: exactly 300 files `Logs/reel/game/game_0000.png … game_0299.png`, each 1920×1080; frames 0/75/150/225 show ELEVATION / SLOPE / ASPECT / CONTOURS, with the matching left-panel button highlighted. `check.sh` still PASS. The 900 s reel timeout is an estimate. If it fires, raise it based on the `frame f/300` log rate, and record the new value under Deviations.
  - Evidence: reel.sh → 300 files `Logs/reel/game/game_0000…0299.png`, each 1920×1080. The top-bar MODE readout on frames 0 / 75 / 150 / 225 reads ELEVATION / SLOPE / ASPECT / CONTOURS. Consecutive frames never identical (0 of 299), no near-black frames, mean abs step 0.6–4.8 within a segment vs 15–27 at the three mode cuts. `CaptureDriver` helpers made `internal` and `CaptureTool` gained `ReelFromCommandLine` (+ 900 s watchdog).
- [x] **T5.3** `Tools/reel_panel.py` (§11.5) → 300 files `Logs/reel/panel/panel_0000.png …`, each 1080×1920 RGB. Check: open panel_0060 (segment 0, typed, key lines highlighted) and panel_0010 (half-typed with cursor), then compare them against the §11.2 layout.
  - Evidence: `python3 Tools/reel_panel.py --out …` → `PASS panel n=300`. Frame 60 (segment 0) shows typed code with lines 3–4 highlighted, and frame 10 shows a half-typed block with the cursor. A first render had x-height tokens (`cc`, `a`, `g`, `r`) riding high because the `lt` anchor uses each string's own glyph box. Fixed by drawing every string from a fixed baseline (`T()` helper), then re-checked at full resolution.
- [x] **T5.4** `Tools/reel.sh` (§11.6): Unity → Pillow → ffmpeg → ffprobe. Check: prints `PASS reel`; `Docs/reel/terraforge_reel.mp4` has 1080×1920, 30/1 fps, 300 frames, h264 yuv420p. `Docs/reel/terraforge_reel_cover.png` exists.
  - Evidence: `bash Tools/reel.sh` → `PASS codec_name=h264`, `PASS width=1080`, `PASS height=1920`, `PASS r_frame_rate=30/1`, `PASS nb_read_frames=300`, `PASS pix_fmt=yuv420p`, `PASS cover`, `PASS reel`, exit 0. Duration 10.000 s, 4.8 MB. `Docs/reel/terraforge_reel_cover.png` exists.
- [x] **T5.5** Visual review (human in the loop): `ffmpeg` contact sheet of frames 0, 37, 74, 75, 150, 225, 299 → `Docs/reel/check_sheet.png` (§11.6 step 6). Show it to the user and apply their fixes. Add a "Reel" section to README.md (how to run `Tools/reel.sh`, what's in the video, where the output lands).
  - Evidence: `Docs/reel/check_sheet.png` (frames 0, 37, 74, 75, 150, 225, 299) reviewed: segment cuts land on the same frame in both halves, modes in order. Loop seam 299→0 is a mode cut (mean abs diff 10.7, vs 14.9–27.4 at the other cuts). One fix from review: the cover's panel blank used exact `#111214`, but h264 decodes the background as (15,17,18), leaving a faint box, so `--cover` now samples the background from the frame (edge steps 0 on all four sides). README gained a "Reel" section.
- [x] **T5.6** Final verification: fresh `bash Tools/check.sh` (PASS, n = previous 129 + R1–R3) and fresh `bash Tools/reel.sh` (PASS reel). Append the evidence under each task and one line to progress.md.
  - Evidence: fresh `check.sh` → `PASS compile`, `PASS R1…`, `PASS R2…`, `PASS R3…`, `PASS editmode n=132` (129 + 3), `PASS data`, 0 FAIL lines, exit 0. Fresh `reel.sh` → `PASS reel`, exit 0.

---

## 8. Verification Matrix — expected values are fixed

| ID | Test | Expected |
|---|---|---|
| G1 | Argmax elevation cell location | Within 300 m (Haversine) of the Fuji summit at 35.3606 N, 138.7275 E |
| G2 | Max elevation | 3740 – 3780 m. The 10 m DEM smooths the true 3776 m. If this fails, debug decoding and cropping **before** questioning the range. |
| G3 | Lake Yamanaka at about 35.415 N, 138.865 E (approximate centre — confirm on maps.gsi.go.jp if the test fails, before touching code) | Median of the 5×5 window in [975, 990] m and mean slope < 2° |
| G4 | Local frame orientation | +0.01° lat → +Z ≈ 1109.5 m ±2; +0.01° lon → +X ≈ 909.0 m ±2; geo → local → geo round trip < 1e-9° |
| S1 | Plane rising east at 30° | Slope 30.00 ±0.05°, aspect 270 ±0.1° |
| S2 | Plane rising north | Aspect 180 ±0.1° |
| S3 | Plane rising south | Aspect 0 ±0.1° |
| S4 | Plane rising west | Aspect 90 ±0.1° |
| S5 | Flat grid | Slope 0, aspect −1 |
| S6 | 30° plane with dx = 7.80, dy = 7.77 | Slope 30.00 ±0.05° (proves per-axis spacing is used) |
| S7 | Exaggeration 1× vs 3× | Analysis arrays are byte-identical |
| C1 | Cone h = r (45°), contour at 50 | Every vertex at radius 50 ±0.5 cell |
| C2 | Same cone | Exactly 1 closed loop, no NaN |
| P1 | Profile on a known plane | min, max, relief and net Δh exact to 1e-3; D within 0.5% of Haversine |
| P2 | Profile across a 30° plane | Mean slope 30.0 ±0.1° |
| P3 | Sample count | N = ceil(D/step) + 1, endpoints included |
| K1 | Ray straight down onto the summit's local position | Elevation within 1 m of the bilinear raster value |
| K2 | Summit sector | ID stable across runs; stats equal a brute-force recomputation |
| U1 | Every element with class `tf-control` | Has a handler registered in ControlRegistry; required UXML names exist |

**Protected (never edit to make a check pass):**
- G1–G4 test files
- this table
- §1 and §3
- `Assets/StreamingAssets/Terraforge/`
- `Tools/fetch_gsi_dem.py` once T0.4 is done

---

## 9. Out of Scope
Global globe or streaming terrain, 3D Tiles, WebGL builds, real mineral prediction, engineering-grade suitability, Japanese UI localisation (the code must keep strings centralised so it can be added later), multi-region switching.

---

## 10. Execution Rules (for the executor)
1. Do one task per turn, in order. Read the relevant §3 / §5 / §6 parts before starting.
2. After each task, run `bash Tools/check.sh`. Mark `[x]` only when the task's check passes, and paste the evidence (the PASS lines, or the file list) below the task.
3. If a task still fails after 3 attempts, mark it `[!]` with the cause, append the details to `progress.md`, and move on. Don't loop on it.
4. Append one line per turn to `progress.md`: task, result, files touched.
5. Never edit protected paths (§8). Never weaken a test to make it pass.
6. Never claim GPU, visual or performance results without the artefact. Use UNVERIFIED / UNMEASURED instead.
7. Close the Unity Editor before running batchmode. If the project is locked, report it and stop; don't kill processes.
8. Don't end a turn with a summary or an offer to continue while unchecked tasks remain in the current phase.

---

## 11. Reel Specification (Phase 5)

### 11.1 Goal and fixed decisions
A loopable 10 s vertical Instagram Reel. The **top** shows the real app running at 16:9 (UI panels plus terrain), switching through four render modes while the camera sways and the profile cursor sweeps. The **bottom** shows the core algorithm behind the current mode as code, typed in sync with the mode switch.

| Item | Decision |
|---|---|
| Output | `Docs/reel/terraforge_reel.mp4`: 1080×1920, 30 fps, 300 frames (10.0 s), H.264 `libx264 -preset slow -crf 18`, `yuv420p`, `+faststart`, no audio. The `*.mp4` LFS rule in .gitattributes already covers it. |
| Cover | `Docs/reel/terraforge_reel_cover.png`: frame 120 of the final video with the hook band from §11.5 (`--cover`) drawn over the code panel. The hook text is **"REAL TERRAIN / MATH"** (3 words, lower third, readable at 200 px wide), following the output-pipeline Hook Cover Rules. |
| Series label | `STUDY+`, on every frame and on the cover (§11.2). |
| Intermediates | `Logs/reel/game/game_%04d.png` (1920×1080, Unity) and `Logs/reel/panel/panel_%04d.png` (1080×1920, Pillow). `Logs/` is git-ignored. |
| Top clip source | Normal app mode (panels visible, **not** presentation mode). Rendered at 1920×1080 and downscaled in ffmpeg to 1080×608 (Lanczos). Small UI text at 0.5625× is accepted; the reel reads as "the app", and the bottom panel carries the explanation. |
| Bottom panel source | Python + Pillow, using the project fonts. It is not rendered in Unity. |
| Segments | 4 × 75 frames (2.5 s): `[ELEVATION, SLOPE, ASPECT, CONTOURS]`. A hard cut in both halves on the same frame. The loop seam (299 → 0) is the same kind of cut, so the loop is invisible. |
| Palette | §5 only: Carbon `#111214`, Graphite `#282B2D`, Graphite-2 `#1C1E20`, Off White `#E8E8DF`, Yellow `#E2F52B`. Orange is **not** used (no SIMULATED content in the reel). |
| Fonts | `Assets/Terraforge/Fonts/BarlowCondensed/BarlowCondensed-SemiBold.ttf` (headings) and `Assets/Terraforge/Fonts/JetBrainsMono/JetBrainsMono-Variable.ttf` (everything else; call `set_variation_by_name("Regular")`, and if that raises, `set_variation_by_axes([400])`). |
| Constants shared by C# and Python | `FPS = 30`, `FRAMES = 300`, `SEG = 75`. They are duplicated by hand; `reel.sh` asserts both frame counts are 300. |

### 11.2 Canvas layout (1080×1920, y down, px)
IG overlay zones are kept clear: the top ~110 px holds the IG nav, the bottom ~320 px holds the caption, and x > 960 below y 1100 holds the buttons.

| Element | Geometry | Style |
|---|---|---|
| Background | full canvas | `#111214` |
| Title "TERRAFORGE" | left x 60, top y 118 | Barlow 72 px, `#E8E8DF` |
| Subtitle "MT. FUJI · REAL GSI DEM · UNITY 6 URP · BURST" | x 60, top y 206 | Mono 22 px, `#E8E8DF` at 60 % (blend onto bg → `#94958F`) |
| Series pill "STUDY+" | Text Mono 20 px `#E2F52B`, with padding 14 px horizontal and 7 px vertical. Box right edge at x 1020, vertically centred on y 154. | 1 px `#E2F52B` border, square corners (§5), no fill |
| Clip window | x 0–1080, y 280–888 (1080×608) | left `#111214` in the panel PNG; ffmpeg overlays the clip at (0, 280) |
| Divider lines | y 279 and y 888, full width, 1 px | `#282B2D` |
| Mode label, e.g. "02 / SLOPE" | x 60, top y 916 | Barlow 60 px, `#E2F52B` |
| Mode subline, e.g. "HORN 3×3 GRADIENT" | x 60, top y 990 | Mono 22 px, `#94958F` |
| Progress bar | y 1028–1032; 4 cells, each 231 px wide, 12 px gaps, starting at x 60 (60 + 4·231 + 3·12 = 1020) | done = `#5E5F5B`, active = `#282B2D` background with `#E2F52B` fill of width `round(231·(k+1)/75)`, future = `#282B2D` |
| Code panel | x 60–1020, y 1060–1584 | fill `#1C1E20`, 1 px border `#282B2D` |
| Panel header strip | x 61–1019, y 1061–1104 | fill `#282B2D`; file ref at x 84, top y 1072, Mono 20 px `#B9BAB2`; language tag ("C#" or "PY") right-aligned to x 996, same font, `#E8E8DF` |
| Code lines | first line top y 1128, line height 36, left x 84 | Mono 25 px (advance 15 px → 56 chars max = 840 px, ends at x 924) |
| Footer "SOURCE: GSI TILES · GEOSPATIAL INFORMATION AUTHORITY OF JAPAN" | x 60, top y 1606 | Mono 18 px, `#6E716F` |

Segment table:

| s | mode | label | subline | file ref | lang | key lines |
|---|---|---|---|---|---|---|
| 0 | Elevation | `01 / ELEVATION` | `GSI TILE DECODE → METRES` | `Tools/fetch_gsi_dem.py:101–103` | PY | {3, 4} |
| 1 | Slope | `02 / SLOPE` | `HORN 3×3 GRADIENT` | `Analysis/DerivativesJob.cs:55–57` | C# | {8, 9} |
| 2 | Aspect | `03 / ASPECT` | `DOWNSLOPE AZIMUTH` | `Analysis/DerivativesJob.cs:59–65` | C# | {4} |
| 3 | Contours | `04 / CONTOURS` | `SHADER HEIGHT INTERVALS` | `Shaders/TerraforgeTerrain.shader:143–148` | HLSL | {2, 3, 7, 8} |

Source excerpts reflowed to ≤ 56 chars, with explanatory comments and line indices:

Segment 0
```
0 # dem_png pixel → elevation (m), §1 decoding
1 x = (rgb[..., 0] << 16) + (rgb[..., 1] << 8) \
2     + rgb[..., 2]
3 h = np.where(x < (1 << 23), 0.01 * x,
4              0.01 * (x - (1 << 24)))
5 h[x == (1 << 23)] = np.nan          # NoData
6
7 # 3496 × 2430 px · 377.16 – 3774.04 m
```
Segment 1
```
0 // Horn (1981) 3×3 window, metres per cell
1 //   a  b  cc
2 //   d  ·  f
3 //   g  h  i
4 double dzdx = ((cc + 2 * f + i) - (a + 2 * d + g))
5               / (8 * Dx[r]);
6 double dzdy = ((a + 2 * b + cc) - (g + 2 * h + i))
7               / (8 * Dy[r]);
8 double slope = math.degrees(math.atan(math.sqrt(
9     dzdx * dzdx + dzdy * dzdy)));
```
Segment 2
```
0 // downslope azimuth, ° clockwise from north
1 double aspect = FlatAspect;        // −1 → flat
2 if (slope >= FlatThresholdDeg)     // 1.0°
3 {
4     aspect = math.degrees(math.atan2(-dzdx, -dzdy));
5     if (aspect < 0) aspect += 360.0;
6     if (aspect >= 360.0) aspect -= 360.0;
7 }
```
Segment 3
```
0 // h is raw height; lines mark integer levels
1 float interval = max(_TF_Contour.x, 1e-3);
2 float vMinor = h / interval;
3 float fwMinor = fwidth(vMinor);
4 float minor = TF_LineFw(vMinor, fwMinor, 0.75)
5     * _TF_Contour.z * minorScale
6     * saturate(2.0 - fwMinor * 4.0);
7 float major = TF_Line(
8     h / (interval * max(_TF_Contour.y, 1.0)), 1.5)
9     * _TF_Contour.w;
10 return max(minor, major);
```
The script asserts `max(len(line)) ≤ 56` and `lines ≤ 12` for every snippet.

### 11.3 Timeline math — `ReelTimeline` (namespace `Terraforge.App`)
Frame `f ∈ [0, 300)`; any input frame is first wrapped as `fw = ((f % 300) + 300) % 300`.

- `U(f) = fw / 300` → u ∈ [0, 1). Frame 300 ≡ frame 0.
- `Segment(f) = fw / 75` (integer division) → 0..3. `LocalFrame(f) = fw % 75` → 0..74.
- `Modes = { Elevation, Slope, Aspect, Contours }` (`Terraforge.Rendering.RenderMode`).

Camera pose around the home pose (y₀, p₀, d₀ = the rig's `Yaw`, `Pitch`, `Distance` after `ResetView(); SnapToTarget();`). Focus = `CameraRig.HomeFocus`.

```
yaw(u)   = y₀ + 12 · sin(2πu)                 [deg]
pitch(u) = clamp(p₀ + 3 · sin(4πu), 5, 90)    [deg]
dist(u)  = clamp(d₀ · (1 + 0.06 · cos(2πu)), 200, 120000)   [m]
cursor(u)= 0.5 − 0.4 · cos(2πu)               ∈ [0.1, 0.9]
```
Derivation of the loop seam: each term is a sinusoid in u with an integer frequency (1 or 2 cycles per 10 s). Its value **and** first derivative at u = 1 therefore equal those at u = 0. The step from frame 299 to 0 is the same size as any other step, so motion has no seam. The amplitudes are small on purpose, because the summit has to stay inside the viewport between the panels: ±12° yaw sway, ±3° pitch, ±6 % distance. The cursor sweeps the profile from 10 % to 90 % and back, starting at the western end.

Constants: `YawSwing = 12f`, `PitchSwing = 3f`, `DistSwing = 0.06f`, `CursorMid = 0.5f`, `CursorSwing = 0.4f`.
Signature: `public static void Pose(float u, float yaw0, float pitch0, float dist0, out float yaw, out float pitch, out float dist)`, `public static float Cursor(float u)`. Clamp with `CameraMath.ClampPitch/ClampDistance`.

### 11.4 Unity recorder — `ReelDriver` (Runtime/App, MonoBehaviour)
`CaptureTool` changes:
- Add `const string KeyKind = "TF_CAPTURE_KIND"`.
- `ReelFromCommandLine()` does the same as `CaptureFromCommandLine`, with these differences: `outDir = Path.GetFullPath("Logs/reel/game")`; delete every `*.png` already in it; `SessionState.SetString(KeyKind, "reel")`.
- `OnPlayMode` adds `ReelDriver` (instead of `CaptureDriver`) when the kind is `"reel"`.
- The timeout is 900 s for the reel and stays 400 s for capture.
- `Finish` also erases `KeyKind`.
- `ReelDriver` reports through the existing `CaptureDriver.Finished` / `CaptureDriver.ExitCode` statics, so the watchdog code doesn't change.

`ReelDriver.Start()` coroutine, in order:
1. `CaptureDriver.Finished = false; CaptureDriver.ExitCode = 1`. Wait for `app.IsReady` (≤ 150 s, same loop and heartbeat log as CaptureDriver). On failure, `Done(1)`.
2. Showcase state, identical to CaptureDriver:
   - `PointerHoverEnabled = false`; `CameraRig.InputEnabled = false`.
   - Select the Summit; add ProfileA and ProfileB as profile points.
   - `EffectsFrozen = true`; `ScanPhase = PulsePhase = 1f`.
   - Give the selected and major contour jobs up to 30 s to finish. Fail the Reel if either is still pending. On success, wait 30 additional frames.
3. Run `rig.ResetView(); rig.SnapToTarget();` and read y₀, p₀, d₀. Then `pA = Frame.ToLocal(ProfileA)`, `pB = Frame.ToLocal(ProfileB)` (double3).
4. Set up the RTs exactly as CaptureDriver does for 1920×1080:
   - cam RT `R8G8B8A8_SRGB`, depth 24, MSAA 4; UI RT the same, without MSAA.
   - Panel `targetTexture`, `clearColor = true`, clear = transparent.
   - Restore everything in `finally`.
5. Pre-warm: for each mode in `Modes`, `SetMode`, then 8 frames.
6. For f = 0..299:
   - If `Segment(f)` changed: `st.SetMode(Modes[s])`, then **settle**: yield until both ≥ 8 frames **and** ≥ 0.25 s realtime have passed (USS transitions are 180 ms).
   - `u = U(f)`; `Pose(u, y₀, p₀, d₀, out …)`; `rig.SetTargetPose(rig.HomeFocus, yaw, pitch, dist); rig.SnapToTarget();`
   - `c = Cursor(u)`; `st.SetProfileCursor(c)`; `p = lerp(pA, pB, c)`; `st.SetHover(true, app.Picker.Probe(p.x, p.z))`.
   - `yield return null` twice (the UI panel repaints); `rig.SnapToTarget()` again; `cam.Render()`.
   - Write `Path.Combine(OutDir, $"game_{f:D4}.png")` from `CaptureDriver.Composite(camRt, uiRt).EncodeToPNG()`. `Destroy` the returned Texture2D (avoids 300 leaked 8 MB textures). `written++`.
   - Log every 30 frames: `TERRAFORGE reel: frame f/300`.
7. Report success after writing all 300 frames. Report failure through the same completion state if the recorder stops early or throws. Frame errors include the frame number and output path.

The pose is snapped every frame, so the rig's damping and the frame timing never affect the image. The output is deterministic apart from GPU MSAA resolve.

### 11.5 Panel renderer — `Tools/reel_panel.py`
CLI: `python3 Tools/reel_panel.py --out Logs/reel/panel [--frames 300]`. Pillow only (already installed). For every f, with s = f // 75 and k = f % 75:

1. Draw all the static layout from §11.2, plus the segment's label, subline, file ref and language tag.
2. Progress bar: cells < s are done, cell s is active, cells > s are future.
3. Typewriter. Join the snippet lines with `\n`, giving N chars. `n = N if k ≥ 24 else round(N · k / 24)`. Draw the first n chars and leave the rest blank, wrapping on `\n` only.
4. Key-line highlight. `a = clamp((k − 27) / 6, 0, 1)`.
   - When a > 0: behind each key line, draw a rect from x 72 to 1008, y from line top − 6 to line top + 30, filled `#E2F52B` at alpha `0.14 · a`, alpha-composited.
   - Key-line text uses `#E2F52B` once a ≥ 0.5.
5. Cursor. A filled block 13×28 px `#E8E8DF` at the position after the last drawn char (line top + 2).
   - Visible every frame while k < 24.
   - After that, visible only when `(k // 8) % 2 == 0`.
6. Syntax colours, per line, applied in priority order:
   - Comment (from `//` in C#, or `#` in PY, to end of line): `#6E716F`.
   - Keywords `double float float2 bool int if new continue return np math`, as whole words: `#E8E8DF`.
   - Numbers matching `\b\d+(\.\d+)?\b`: `#E8E8DF`.
   - Everything else: `#A9ABA4`.
   - Key lines (a ≥ 0.5): non-comment tokens use `#E2F52B`.
   - Draw token by token; x advances by `font.getlength(text)`.
7. Save RGB PNG `panel_{f:04d}.png`.

The script also prints `PASS panel n=300` at the end, and exits 1 if a snippet breaks the length rule or a font file is missing.

Cover mode: `python3 Tools/reel_panel.py --cover IN.png OUT.png`.
1. Open IN, a 1080×1920 frame extracted from the mp4.
2. Fill the rect x 60–1020, y 1060–1584 with `#111214`.
3. Draw the hook in Barlow 150 px `#E2F52B`: "REAL TERRAIN" with its top at y 1150, then "MATH" with its top at y 1310, both at x 60.
4. Draw a 4 px `#E2F52B` bar at x 60–260, y 1490–1494.
5. Save OUT as RGB, then print `PASS cover`.

The header, the series pill and the clip stay as they are in the frame.

### 11.6 Pipeline — `Tools/reel.sh`
`set -uo pipefail`. Resolve `UNITY` and check that the Editor isn't open, **copied** from capture.sh. Then:
1. `rm -rf Logs/reel && mkdir -p Logs/reel/game Logs/reel/panel Docs/reel`.
2. `"$UNITY" -batchmode -projectPath "$ROOT" -executeMethod Terraforge.Editor.CaptureTool.ReelFromCommandLine -logFile Logs/reel.log`. If it fails: `FAIL reel (Unity exit N, see Logs/reel.log)`, then exit 1.
3. Assert `ls Logs/reel/game/game_*.png | wc -l` == 300. Run `python3 Tools/reel_panel.py --out Logs/reel/panel`, then assert 300 panels.
4. Encode:
   ```
   ffmpeg -y -loglevel error -framerate 30 -i Logs/reel/panel/panel_%04d.png -framerate 30 -i Logs/reel/game/game_%04d.png \
     -filter_complex "[1:v]scale=1080:608:flags=lanczos[g];[0:v][g]overlay=0:280,format=yuv420p[v]" -map "[v]" \
     -c:v libx264 -preset slow -crf 18 -r 30 -movflags +faststart Docs/reel/terraforge_reel.mp4
   ```
5. Verify with `ffprobe -v error -select_streams v:0 -count_frames -show_entries stream=codec_name,width,height,r_frame_rate,nb_read_frames,pix_fmt -of default=nw=1`. Grep for each of `codec_name=h264`, `width=1080`, `height=1920`, `r_frame_rate=30/1`, `nb_read_frames=300`, `pix_fmt=yuv420p`; print PASS or FAIL for each.
6. Cover and sheet:
   - Cover: `ffmpeg -y -loglevel error -i Docs/reel/terraforge_reel.mp4 -vf "select=eq(n\,120)" -frames:v 1 Logs/reel/cover_raw.png`, then `python3 Tools/reel_panel.py --cover Logs/reel/cover_raw.png Docs/reel/terraforge_reel_cover.png`.
   - Sheet: `-vf "select='eq(n,0)+eq(n,37)+eq(n,74)+eq(n,75)+eq(n,150)+eq(n,225)+eq(n,299)',scale=360:640,tile=7x1" -frames:v 1 -fps_mode vfr Docs/reel/check_sheet.png`.
7. If all checks passed, print `PASS reel`; otherwise exit 1.

### 11.7 Tests (EditMode, `ReelTests.cs`)
- **R1** `Segment`/`LocalFrame`/`U`:
  - Segment: 0 → 0, 74 → 0, 75 → 1, 149 → 1, 150 → 2, 225 → 3, 299 → 3, 300 → 0, −1 → 3.
  - LocalFrame: 74 → 74, 75 → 0.
  - `U(300) == 0`.
  - `Modes` order is exactly Elevation, Slope, Aspect, Contours.
- **R2** Loop continuity, with y₀ = 40, p₀ = 35, d₀ = 30000. Compare **magnitudes**: the seam step |P(U(0)) − P(U(299))| must equal the regular step |P(U(1)) − P(U(0))| within 2 % relative **or** 0.01 absolute, for yaw, pitch and dist.
  - Magnitudes, not signed values: dist peaks at u = 0 (cos), so its two steps are equal in size and opposite in sign (≈ ±0.395 m).
  - 0.01 absolute covers float precision at about 31 800 m (1 ulp ≈ 0.002).
- **R3** Ranges over all 300 frames, same home pose, each bound with 1e-3 slack:
  - |yaw − y₀| ≤ 12 + 1e-3; pitch ∈ [32 − 1e-3, 38 + 1e-3]; dist ∈ [28200 − 1e-3, 31800 + 1e-3].
  - Cursor ∈ [0.1, 0.9], with `Cursor(0) == 0.1` within 1e-6 and `Cursor(0.5) == 0.9` within 1e-6.

### 11.8 Out of scope (Phase 5)
Audio and music, captions burned into the video (IG handles captions), Unity Recorder package (not on the §1 allow-list), rendering the code panel in Unity, presentation-mode footage, changes to the app's look or behaviour, a 1080×1350 carousel version.

---

## Deviations

- **PLAN.md location.** It was at `.doc/PLAN.md` and was moved to the repo root, as the run sequence requires.
- **UNITY_PATH.** It is not exported. check.sh uses `UNITY_PATH` when set; otherwise it falls back to the Hub install whose version matches ProjectVersion.txt.
- **Mathematics package.** Not added. In 6000.6 it is the engine module `UnityEngine.MathematicsModule`, and `com.unity.mathematics` 1.4.0 is an empty forwarder.
- **Dataset NoData.** NoData is stored as the sentinel `-9999.0`, recorded as `nodata_value` in the metadata. The metadata also has these extra diagnostic fields beyond the T0.4 list: `missing_tiles`, `mean_dx_m`, `mean_dy_m`, `format`, `crs`, `nodata_value`.
- **fetch_gsi_dem.py TLS.** The script uses the `certifi` CA bundle when it is available. python.org's macOS Python ships without system CAs. Verification is never disabled.
- **G3 slope.** Computed inside the protected test with a reference Horn implementation (§3.1/§3.2), because DerivativesJob arrives in T1.2. This also makes G3 independent of the Phase 1 analysis code.
- **check.sh test step.** It runs without `-nographics`, so Phase 1 texture-upload tests have a graphics device. The compile step uses `-nographics` as specified.
- **Protected API surface (note for Phase 1).** G1–G4 depend on these signatures: `DemLoader.Load(string, Allocator, out DatasetMetadata)`, `DemLoader.DefaultDirectory`, `DemRaster.{Heights, NoDataMask, Width, Height, PixelOriginY, Get, IsNoData, CellCenterGeo, GeoToRaster}`, `DatasetMetadata.bbox_actual.Center`, `LocalTangentPlane.{ToLocal, ToGeo}`, `WebMercator.{PixelToLat, DeltaLambda}` and `Ellipsoid.{MeridianRadius, PrimeVerticalRadius}`. Keep them source-compatible. Add the T1.1 async loader as a new overload instead of changing `Load`.
- **Check runs batched (T1.7–T1.13).** The user asked for every remaining task in one session, so one check.sh run covered T1.7–T1.10 and another covered T1.11–T1.13, instead of one run per turn. Each task's own tests appear in the run's output.
- **Capture driver location.** `CaptureDriver` is in the Runtime assembly, because Unity refuses to attach editor-assembly MonoBehaviours in Play mode. `WaitForEndOfFrame` never resumes in batchmode, so the driver steps frames and calls `Camera.Render()` itself.
- **New data folder (T3.4/T3.5).** `Assets/StreamingAssets/Terraforge/` is protected, so the OSM GeoJSON and the GSJ geology raster live in the sibling folder `Assets/StreamingAssets/TerraforgeExtra/`.
- **Source tags beyond §4.** Infrastructure and geology are source data, but not DEM. They carry `OSM` and `GSJ` tags, styled like `DEM` (source data, interpolated at most). Each switches to `NO DATA` when its file is missing.
- **T0.4 evidence typo.** The T0.4 evidence lists the pixel origin as (3712880, 1614054). The dataset metadata says **(3712192, 1654936)**, which matches the recorded tile range x 14500… (14500·256 = 3712000). The metadata and code were always correct; only the note was wrong. Found while aligning the T3.5 geology grid.
- **Check runs batched (Phase 3).** T3.2+T3.3 shared one check/capture cycle; the other Phase 3 tasks each had their own.
- **Benchmark `runInBackground`.** The first final bench run hung for 32 minutes. The cause: the player was launched from a background shell, and ProjectSettings had `runInBackground: 0`, so Unity paused the unfocused player. `BenchmarkDriver` now sets `Application.runInBackground = true` and records it in bench.json. ProjectSettings are unchanged. `bench.sh` also runs a second pass with `-benchAllLayers`.
- **Elevation gradient choice.** It is omitted, because only cividis exists in LegendData and §6 forbids non-working controls. Adding batlow needs its published colour table.
