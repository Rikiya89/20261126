# TERRAFORGE

English | [日本語（学習向けガイド）](README.ja.md)

**GEOSPATIAL RESOURCE INTELLIGENCE SYSTEM** · SURVEY. ANALYZE. EXTRACT.

An interactive 3D terrain-intelligence application in Unity 6 (URP), built on real GSI elevation data for Mt. Fuji and Lake Yamanaka.

- **Real analysis:** slope, aspect, contours, terrain profiles and 1 km sector statistics.
- **Phase 3 layers:**
  - GSJ geology
  - OpenStreetMap infrastructure
  - a hypothetical suitability scenario
  - a clearly labelled simulated resource field

The full specification and task log are in [PLAN.md](PLAN.md). Verification results are in [REPORT.md](REPORT.md). Data sources and licences are in [ATTRIBUTION.md](ATTRIBUTION.md).

![Solid mode](Docs/screenshots/solid_1920x1080.png)

---

## Setup

| Requirement | Details |
|---|---|
| Unity | **6000.6.7f1** (Unity 6, URP 17.6), with *Mac* or *Windows Build Support* for the benchmark player. Packages used: Input System, Burst, Collections, Test Framework (Mathematics is an engine module in 6000.6). |
| `UNITY_PATH` | Optional. The tools use `$UNITY_PATH` when it points at a Unity executable. Otherwise they use the Hub install matching `ProjectSettings/ProjectVersion.txt` (`/Applications/Unity/Hub/Editor/<ver>/Unity.app/Contents/MacOS/Unity` on macOS). |
| Python | 3.10+ with `numpy` and `Pillow` (`pip install numpy pillow`). `certifi` is recommended on python.org macOS builds, which ship without system CA certificates. |
| Git LFS | `Assets/StreamingAssets/Terraforge/*.raw` is tracked with LFS (`git lfs install` before cloning). Without LFS, regenerate the DEM with the fetch script. |

### Data

All datasets are free to use with attribution (see [ATTRIBUTION.md](ATTRIBUTION.md)). Each script caches downloads in `Tools/.cache/` (git-ignored) and is safe to re-run.

```bash
python3 Tools/fetch_gsi_dem.py        # GSI 標高タイル z14 → Assets/StreamingAssets/Terraforge/fuji_dem_z14.{raw,json} (protected; sha256-checked)
python3 Tools/fetch_osm.py            # OSM roads/rail via Overpass → Assets/StreamingAssets/TerraforgeExtra/osm_infrastructure.geojson
python3 Tools/fetch_gsj_geology.py    # GSJ Seamless V2 z13 → Assets/StreamingAssets/TerraforgeExtra/gsj_geology_z13.{raw,json}
```

If the OSM or geology files are missing, the app still runs. Those layers then show `NO DATA` and name the script to run.

## Run

1. Open the project in Unity 6000.6.7f1.
2. Run **TERRAFORGE → Build Scene** once. This generates `Assets/Terraforge/Scenes/Terraforge.unity` with every reference wired.
3. Open that scene and press Play. The DEM loads asynchronously, and the analysis runs once as Burst jobs.

Batch tools (close the Editor first, since Unity locks the project):

| Command | What it does |
|---|---|
| `bash Tools/check.sh` | Batchmode compile, all EditMode tests (one `PASS`/`FAIL` line each), and a DEM sha256 check. Exits non-zero on any failure. |
| `bash Tools/capture.sh` | Play-mode captures of every render mode and every Phase 3 layer at 1920×1080 and 2560×1440 → `Docs/screenshots/` |
| `bash Tools/bench.sh` | Builds a development Standalone player and runs a 20 s scripted orbit at 1920×1080 (vSync off), first with defaults and then with every Phase 3 layer on. Writes `Logs/bench.json` and `Logs/bench_layers.json`. |
| `bash Tools/reel.sh` | Instagram Reel (see [Reel](#reel)) → `Docs/reel/terraforge_reel.mp4`, a cover PNG and a contact sheet. Needs `ffmpeg` and Pillow. |

## Controls

| Input | Action |
|---|---|
| LMB drag | Orbit |
| RMB or MMB drag | Pan |
| Wheel | Zoom toward the cursor |
| LMB click | Select a point (sector analysis, scan sweep, selected-elevation contour) |
| Shift + LMB | Set profile A, then B (a third click starts a new A) |
| O | Toggle perspective / orthographic (smooth, 0.35 s) |
| R | Reset the camera |
| F | Focus the selection |
| T | Top view, north up |
| P | Presentation mode: panels hidden, slow cinematic orbit. Any key, mouse button or wheel exits. |
| F11 | Fullscreen |

The UI follows one rule: every visible control works. `ControlRegistry` hides any control without a handler, and test U1 enforces this.

## Reel

`bash Tools/reel.sh` builds a loopable 10 s vertical Reel (1080×1920, 30 fps, 300 frames, H.264 `yuv420p`, no audio):

- **Top (16:9):** the running app with its UI. `ReelDriver` renders 300 frames in batchmode, snapping the camera to a scripted pose each frame (`ReelTimeline`: ±12° yaw, ±3° pitch, ±6 % distance, plus a sweeping profile cursor), so the output is deterministic.
- **Bottom:** the core algorithm behind the current render mode, typed out with its key lines highlighted. Drawn with Pillow by `Tools/reel_panel.py`. The snippets are excerpts of this repository's own code (the GSI tile decode, the Horn 3×3 kernel, the aspect `atan2`, and the terrain shader's height intervals for contours).
- **Four 2.5 s segments:** Elevation → Slope → Aspect → Contours. The loop point is a mode cut like any other.
- **Cover:** frame 120 with the hook "REAL TERRAIN / MATH" (`--cover` mode of `reel_panel.py`).

Intermediates go to `Logs/reel/` (git-ignored). Outputs: `Docs/reel/terraforge_reel.mp4`, `terraforge_reel_cover.png`, `check_sheet.png`. Spec: PLAN.md §11.

## Architecture

```
Assets/Terraforge/
  Runtime/   App (bootstrap, AppState store, capture/benchmark drivers) · Data (DEM, GeoJSON, geology loaders, MiniJson)
             Geo (Web Mercator, WGS84 radii, local tangent plane — double precision) · Analysis (Burst jobs: spacing,
             Horn derivatives, sector stats, marching-squares contours, profiles, suitability) · Terrain (chunked mesh, LOD)
             Rendering (material controller, line layers, legends, one-shot effects, resource field) · Interaction
             (camera rig, heightfield picker, presentation path) · UI (presenters, ControlRegistry, profile chart, formats)
  Shaders/   TerraforgeTerrain (6 modes + overlays) · TerraforgeLines · TerraforgeResource + ResourceField.compute
  UI/        Terraforge.uxml / .uss / PanelSettings (Scale With Screen Size, 1920×1080, match 0.5)
  Editor/    SceneBuilder · CaptureTool · BenchmarkBuild
  Tests/EditMode/   all verification tests (Reference/ = protected georeference tests G1–G4)
Tools/       fetch_gsi_dem.py · fetch_osm.py · fetch_gsj_geology.py · check.sh · capture.sh · bench.sh · reel.sh · reel_panel.py
```

Data flows one way. DemLoader feeds GridSpacing, which feeds DerivativesJob, which feeds SectorStats and Suitability. These run once at load, and parameter changes reschedule jobs. The results are cached in NativeArrays and uploaded once as R16F/RG16F/R8 textures. AppState is the single state store, and the UI presenters only react to its change events.

Rules the code follows:
- Vertical exaggeration is a material uniform. Analysis never reads exaggerated heights; test S7 checks the arrays are byte-identical.
- No analysis runs in `Update`, and no mesh is rebuilt because the camera moved.
- Geographic coordinates stay in `double` on the CPU.

The render frame is a local tangent plane at the bbox centre: **+X east, +Z north, +Y up, in metres**.

## Analysis formulas

Every formula, constant and convention is fixed in **[PLAN.md §3](PLAN.md#3-analysis-specification)**:
- §3.1: grid, inverse Web Mercator, WGS84 M(φ)/N(φ), per-row dx/dy, local frame
- §3.2: Horn (1981) slope/aspect. Aspect is the downslope azimuth, clockwise from north; FLAT below 1°.
- §3.3: contours (shader display and marching-squares vectors)
- §3.4: profile sampling and metrics (relief, net Δh, mean slope, net grade)
- §3.5: 1 km sectors `SEC-RRCC`
- §3.6: ray-march picking
- §3.7: suitability scenario. Water = slope < 0.5° and relief < 0.5 m over a 5×5 window.
- §3.8: simulated resource field. fBm, seed 1337, 200 m × 50 m lattice to 500 m depth.

## Data honesty

Every numeric readout carries a provenance tag ([PLAN.md §4](PLAN.md#4-data-honesty-rules)):

| Tag | Meaning |
|---|---|
| `DEM` | Value from the GSI dataset, interpolated at most (elevation) |
| `GSJ` / `OSM` | Value or geometry from the GSJ geology map / OpenStreetMap, unmodified apart from cropping and recoding |
| `DERIVED` | Computed from the DEM by a documented formula (slope, aspect, contours, profile metrics, sector stats) |
| `SCENARIO` | Result of user-set hypothetical criteria. Always labelled "HYPOTHETICAL SCENARIO — NOT AN ENGINEERING ASSESSMENT". |
| `SIMULATED` | Synthetic data with no real-world measurement (resource field). The seed is always shown. |
| `NO DATA` | Shown instead of any invented value (e.g. geology over Lake Yamanaka, or a missing data file) |

Orange and hatch stripes are reserved for SCENARIO and SIMULATED elements. No value is shown whose source isn't available.
