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
- [ ] **T1.1** Async DemLoader (file read off the main thread) and DatasetMetadata binding. Check: a test asserts the loaded dimensions equal the metadata.
- [ ] **T1.2** GridSpacing and DerivativesJob (Burst) → cached slope/aspect arrays, plus R16F/RG16F textures uploaded once. Check: S1–S7.
- [ ] **T1.3** TerrainChunkBuilder: 256-quad chunks, LOD strides 1/2/4/8 chosen by camera distance with hysteresis, local-frame vertices, exaggeration via a uniform only. Check: a test asserts chunk count and bounds match the raster extent; S7 still passes.
- [ ] **T1.4** `TerraforgeTerrain.shader` (URP HLSL) with modes Solid, Wireframe (cell lines via `fwidth`, no geometry shader), Contours, Elevation, Slope and Aspect; legend gradient textures; sector grid overlay; selection outline. Check: compiles; screenshots come in T1.14.
- [ ] **T1.5** SceneBuilder: menu `TERRAFORGE/Build Scene`, also runnable with `-executeMethod`. It generates `Scenes/Terraforge.unity` with the bootstrap, camera rig, light, UIDocument and PanelSettings. Check: batchmode `-executeMethod` exits 0; a test opens the scene and asserts the required components exist with no missing references.
- [ ] **T1.6** CameraRig + `.inputactions` (§6 input map), smooth perspective/orthographic switch (ortho size matched to perspective view height at the focus distance), reset, focus, top view. Check: unit tests on the pure maths (pitch clamp, matched ortho size).
- [ ] **T1.7** HeightfieldPicker per §3.6. Check: K1.
- [ ] **T1.8** SectorGrid + SectorStats (cached), sector hover and select. Check: K2.
- [ ] **T1.9** Contours per §3.3, covering both display and vector. Check: C1, C2.
- [ ] **T1.10** ProfileSampler + ProfileMetrics, A/B markers, profile line draped on the terrain. Check: P1–P3.
- [ ] **T1.11** UI Toolkit shell per §6: all panels, presenters bound to AppState, legends, scale bar, compass, coordinate readout, provenance tags, ControlRegistry. Check: U1.
- [ ] **T1.12** Fonts and the USS theme per §5. Check: font files and their OFL.txt are present (or `[!]` with the fallback recorded); U1 still passes.
- [ ] **T1.13** In-app attribution panel (opened from the top bar) mirroring ATTRIBUTION.md. Check: a test asserts the panel's text contains the GSI attribution string.
- [ ] **T1.14** CaptureTool + `Tools/capture.sh`: batchmode **without** `-nographics` renders each render mode at 1920×1080 and 2560×1440 to `Docs/screenshots/<mode>_<w>x<h>.png`. Check: the files exist. If no GPU or display is available, mark `[!] UNVERIFIED — capture requires GPU`.

### Phase 2 — Visual Review and Performance (attended run, human in the loop)
- [ ] **T2.1** Run capture, read every screenshot, review against the §5/§6 checklist, and fix concrete defects. At most 3 rounds.
- [ ] **T2.2** `Tools/bench.sh`: build a development Standalone player, run it with `-terraforgeBenchmark -screen-width 1920 -screen-height 1080` (a 20 s scripted orbit across every render mode), and write `Logs/bench.json` with avg / p95 / p99 frame ms, GC allocations per frame, and peak memory. If it can't be run, record UNMEASURED. Never estimate.

### Phase 3 — Extended (LOOP)
- [ ] **T3.1** Suitability scenario per §3.7, with layer, sector % and badge. Check: a test on a synthetic grid gives the expected mask.
- [ ] **T3.2** Scan effect: a radial sweep from the selected point, played once on selection to show the sampling radius used for sector stats. No looping ambient animation. Check: compiles; capture.
- [ ] **T3.3** Contour highlight: the selected-elevation iso-line from T1.9 pulses once, then stays solid. Check: capture.
- [ ] **T3.4** Infrastructure: `Tools/fetch_osm.py` (Overpass, highway=primary|secondary|tertiary, railway=rail) → GeoJSON in StreamingAssets → lines draped on the terrain. Attribution "© OpenStreetMap contributors, ODbL". Check: a test parses the GeoJSON and asserts all vertices are inside the bbox.
- [ ] **T3.5** Geology: evaluate the GSJ Seamless Digital Geological Map of Japan (1:200,000) for licence and offline access. If it's usable, import it as a class raster with its legend. If not, the layer shows NO DATA and `[!]` records why. Never fabricate.
- [ ] **T3.6** Simulated resource point cloud per §3.8 (compute + `DrawProceduralIndirect`, a single draw), with SIMULATED tags everywhere. Check: a test asserts the same seed gives the same field; U1.
- [ ] **T3.7** Presentation mode: panels hidden, slow cinematic orbit on a precomputed path, any input exits. Check: U1.

### Phase 4 — Delivery
- [ ] **T4.1** README.md covering: setup (Unity version, `UNITY_PATH`, Python dependencies, the fetch script, Git LFS), how to run, controls, architecture summary, analysis formulas (link to §3), and the data honesty rules.
- [ ] **T4.2** ATTRIBUTION.md complete: every dataset with source, licence, coverage, resolution and access date; every font with its licence.
- [ ] **T4.3** `REPORT.md` covering: implemented features, the verification table (every §8 ID with PASS / FAIL / UNVERIFIED), benchmark results or UNMEASURED, and known limitations.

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

## Deviations

- **PLAN.md location.** It was at `.doc/PLAN.md` and was moved to the repo root, as the run sequence requires.
- **UNITY_PATH.** It is not exported. check.sh uses `UNITY_PATH` when set; otherwise it falls back to the Hub install whose version matches ProjectVersion.txt.
- **Mathematics package.** Not added. In 6000.6 it is the engine module `UnityEngine.MathematicsModule`, and `com.unity.mathematics` 1.4.0 is an empty forwarder.
- **Dataset NoData.** NoData is stored as the sentinel `-9999.0`, recorded as `nodata_value` in the metadata. The metadata also has these extra diagnostic fields beyond the T0.4 list: `missing_tiles`, `mean_dx_m`, `mean_dy_m`, `format`, `crs`, `nodata_value`.
- **fetch_gsi_dem.py TLS.** The script uses the `certifi` CA bundle when it is available. python.org's macOS Python ships without system CAs. Verification is never disabled.
- **G3 slope.** Computed inside the protected test with a reference Horn implementation (§3.1/§3.2), because DerivativesJob arrives in T1.2. This also makes G3 independent of the Phase 1 analysis code.
- **check.sh test step.** It runs without `-nographics`, so Phase 1 texture-upload tests have a graphics device. The compile step uses `-nographics` as specified.
- **Protected API surface (note for Phase 1).** G1–G4 depend on these signatures: `DemLoader.Load(string, Allocator, out DatasetMetadata)`, `DemLoader.DefaultDirectory`, `DemRaster.{Heights, NoDataMask, Width, Height, PixelOriginY, Get, IsNoData, CellCenterGeo, GeoToRaster}`, `DatasetMetadata.bbox_actual.Center`, `LocalTangentPlane.{ToLocal, ToGeo}`, `WebMercator.{PixelToLat, DeltaLambda}` and `Ellipsoid.{MeridianRadius, PrimeVerticalRadius}`. Keep them source-compatible. Add the T1.1 async loader as a new overload instead of changing `Load`.
