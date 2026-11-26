# TERRAFORGE — REPORT

Final state after Phases 0–4 (2026-11-26). All numbers come from artefacts in this repo: `Docs/verification/{check_final.txt,bench.json,bench_layers.json}` (copies of the git-ignored `Logs/` outputs) and `Docs/screenshots/`. Where an artefact is missing, the result is marked UNVERIFIED or UNMEASURED.

## 1. Implemented features

| Area | Feature |
|---|---|
| Data | GSI 標高タイル z14 DEM (3496 × 2430, sha256-verified), async load. GSJ Seamless V2 geology (12 classes, exact legend colours). OSM primary/secondary/tertiary roads (456 ways; 0 rail ways inside the bbox). |
| Analysis (CPU, Burst, once at load) | Per-row Web Mercator spacing; Horn slope/aspect; 1 km sector stats; marching-squares contours (selected level + major-contour labels); terrain profiles with seven metrics; ray-march picking with bisection; suitability scenario (water mask + per-sector share) |
| Rendering (URP HLSL) | Chunked terrain with 4 LOD strides. Six modes: Solid, Wireframe, Contours, Elevation (cividis), Slope (6 classes), Aspect (8 cyclic classes). Overlays: sector grid, hover/selection outlines, suitability hatch, geology. Draped line layers: contours, profile, markers, roads. |
| Phase 3 | Suitability SCENARIO; one-shot scan sweep; one-shot contour pulse; OSM infrastructure; GSJ geology; SIMULATED resource point cloud (compute + one `RenderPrimitivesIndirect`, 127,840 voxels → 19,474 points); presentation mode (precomputed cinematic orbit; any key, mouse button or wheel exits) |
| UI (UI Toolkit) | Top bar; data-layer, sector-analysis and profile panels (56/300/340/240 px at 1920×1080, measured); compass; scale bar; cursor readout; markers; contour labels; legends; SCENARIO/SIMULATED badges; attribution modal. A provenance tag on every readout. ControlRegistry hides any unbound control. |
| Tooling | `check.sh` (compile + 129 EditMode tests + data hash), `capture.sh` (27 PNGs), `bench.sh` (development player, two runs), three fetch scripts with caches |

## 2. Verification table (PLAN.md §8)

Source: a fresh `bash Tools/check.sh` run → `PASS compile`, `PASS editmode n=129`, `PASS data`, exit 0 (`Docs/verification/check_final.txt`).

| ID | Test(s) | Expected | Result |
|---|---|---|---|
| G1 | `G1_ArgmaxElevation_Within300mOfFujiSummit` | Argmax within 300 m of 35.3606 N, 138.7275 E | **PASS** |
| G2 | `G2_MaxElevation_Between3740And3780` | 3740–3780 m (dataset max 3774.04 m) | **PASS** |
| G3 | `G3_LakeYamanaka_MedianElevationAndFlatness` | Median in [975, 990] m, mean slope < 2° | **PASS** |
| G4 | `G4_LocalFrame_OrientationScaleAndRoundTrip` | +Z ≈ 1109.5 m and +X ≈ 909.0 m per 0.01°; round trip < 1e-9° | **PASS** |
| S1 | `S1_PlaneRisingEast30_Slope30_Aspect270` | 30.00 ± 0.05°, aspect 270 ± 0.1° | **PASS** |
| S2 | `S2_PlaneRisingNorth_Aspect180` | Aspect 180 ± 0.1° | **PASS** |
| S3 | `S3_PlaneRisingSouth_Aspect0` | Aspect 0 ± 0.1° | **PASS** |
| S4 | `S4_PlaneRisingWest_Aspect90` | Aspect 90 ± 0.1° | **PASS** |
| S5 | `S5_Flat_Slope0_AspectMinus1` | Slope 0, aspect −1 | **PASS** |
| S6 | `S6_AnisotropicSpacing_Slope30` × 3 (E, N, NE) | 30.00 ± 0.05° with dx 7.80 / dy 7.77 | **PASS** (3/3) |
| S7 | `S7_Exaggeration1xVs3x_AnalysisByteIdentical`, `S7_TerrainExaggeration1xVs3x_AnalysisAndMeshUnchanged` | Byte-identical analysis | **PASS** (2/2) |
| C1 | `C1_Cone_EveryVertexAtRadius50` | Radius 50 ± 0.5 cell | **PASS** |
| C2 | `C2_Cone_ExactlyOneClosedLoop_NoNaN` | One closed loop, no NaN | **PASS** |
| P1 | `P1_KnownPlane_ExactMetrics_DistanceMatchesHaversine` | Metrics exact to 1e-3; D within 0.5% of Haversine | **PASS** |
| P2 | `P2_ProfileAcross30DegPlane_MeanSlope30` | 30.0 ± 0.1° | **PASS** |
| P3 | `P3_SampleCount_EndpointsIncluded` | N = ceil(D/step) + 1 | **PASS** |
| K1 | `K1_RayStraightDownOntoSummit…` × 3 (1×, 1.5×, 3×), oblique-ray, miss-ray | Within 1 m of bilinear raster value | **PASS** (5/5) |
| K2 | `K2_SummitSector_StableAcrossRuns_AndEqualsBruteForce` | Stable ID; stats equal brute force | **PASS** |
| U1 | `U1_EveryControlHasHandler_AndRequiredNamesExist`, `U1_Enforce_HidesUnboundControl`, `U1_SyncReflectsState` | Every `tf-control` bound; required names exist | **PASS** (3/3) |

Additional task tests in the same run, all PASS:
- T1.x: 42 tests (loader, chunks/LOD, shader variants, scene wiring, camera maths, contours, UI, fonts, attribution).
- T3.x: 12 tests (suitability ×2, one-shot effects ×3, OSM ×1, geology ×1, resource field ×3, presentation ×2).

Mutation checks, where a deliberately broken implementation must fail its test:
- T1.2 spacing axis;
- T1.4 shader branch;
- T1.5 scene wiring;
- T1.6 `tan(fov)`;
- T3.1 `≤` → `<`;
- T3.4 out-of-bbox vertex;
- T3.6 HLSL hash constant.

Each failed as expected and was restored.

## 3. Benchmark

`bash Tools/bench.sh` → `PASS bench build`, `PASS bench`.

Setup: development Standalone player · Apple M2 (Mac14,2) · Metal · 1920×1080 windowed · vSync 0 · no frame cap · `runInBackground` on.

Scenario: 20 s scripted orbit (yaw 360°, pitch 25–55°, distance 12–35 km) through all 6 modes, with a selection and a profile set. The 2 s warm-up is excluded.

| Run | Frames | FPS avg | Frame ms avg / p50 / p95 / p99 / max | GC: frames allocating · bytes/frame avg | Peak memory (used / reserved / system) |
|---|---|---|---|---|---|
| Defaults (`Docs/verification/bench.json`) | 8424 | 421.2 | 2.374 / 2.157 / 3.969 / 5.561 / 95.1 | 342 / 8424 (4.1%) · 16.0 B | 645.1 / 1408.6 / 941.7 MB |
| All Phase 3 layers on (`Docs/verification/bench_layers.json`) | 7961 | 398.1 | 2.512 / 2.379 / 4.690 / 5.648 / 27.3 | 221 / 7961 (2.8%) · 8.9 B | 620.5 MB used |

History: the first T2.2 run allocated on 6132 of 8225 frames, because the hover readout was rebuilt every frame during camera motion. Throttling camera-driven re-picks to 10 Hz, within T2.2, brought it to 452 of 9058.

The all-layers player log has no layer-load warnings (`Docs/verification/bench_player_layers_terraforge_lines.txt`), so geology, OSM, suitability and the resource field all loaded in the standalone player.

Caveats:
- These are development-build numbers on one machine. Release builds and Windows are **UNMEASURED**.
- Frame-time max values are single spikes and were not investigated.

## 4. Visual verification

`bash Tools/capture.sh` → `PASS capture`, 27 PNGs in `Docs/screenshots/`:
- 6 render modes × 2 sizes;
- suitability, resource, geology, infrastructure, scan, presentation and contour-pulse × 2 sizes;
- the attribution modal.

Review coverage:
- Every 1920×1080 image was reviewed in detail: T2.1 in two rounds, and each Phase 3 shot in one round.
- The 2560×1440 versions were checked at thumbnail scale for consistency with the 1920 shots, plus pixel-measured panel geometry.
- The attribution modal was re-checked after the GSJ/OSM sections were added. The Japanese GSJ string renders, and the text now scrolls inside the fixed 760×560 panel.

Fixes from each round are listed under the tasks in PLAN.md. Pixel diffs confirm that the scan (803 px), contour pulse (8677 px) and roads (7003 px) actually render.

## 5. Known limitations and unverified items

- **Live interaction feel: UNVERIFIED.** This covers orbit/pan/zoom feel, hover-readout responsiveness, presentation-mode smoothness and exit, and F11. Captures run in batchmode with scripted state, and the benchmark drives the camera by script.
- **Windows: UNVERIFIED.** Covers the build, D3D11 rendering of the quad-based point cloud, and the Japanese glyph fallback in the attribution panel. On macOS the glyphs render through OS fallback; if they fail on Windows, add Noto Sans JP (OFL).
- **Per-frame allocation is not zero.** 4.1% of frames allocate (≈ 16 B/frame average). The 10 Hz camera-driven hover readout accounts for part of that; the rest is not attributed.
- **Rail:** no `railway=rail` way intersects the bbox, so the rail class is empty. This is recorded rather than worked around by widening the area.
- **Contrast:**
  - 1 px roads are similar in weight to contour lines.
  - The yellow profile line has low contrast over the palest slope classes; lines are 1 px, so there is no casing.
  - Contour labels have no collision avoidance with the A/B markers.
- **Geology resolution:** 1:200,000 map, z13 tiles (one pixel = 2×2 DEM cells). Lake Yamanaka has no polygon and shows NO DATA.
- **Elevation gradient choice (§6):** omitted, because only cividis exists in LegendData and §6 forbids non-working controls.
- **Suitability:** a HYPOTHETICAL SCENARIO with fixed §3.7 rules. Water = 5×5 window with all slopes < 0.5° and relief < 0.5 m; edges clamp; windows touching NoData are never water. It is not an engineering assessment.
- **Resource field:** SIMULATED (fBm, seed 1337). No geological meaning.
- **PLAN.md T0.4 evidence typo:** the pixel origin is (3712192, 1654936), not the value first written down. The data and code were always correct (see PLAN.md Deviations).
