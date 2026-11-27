# TERRAFORGE Reel — Instagram package

Video: `terraforge_reel.mp4` (1080×1920, 30 fps, 10 s loop) · Cover: `terraforge_reel_cover.png`
Series: STUDY+

## Hook (on-screen, first 0–0.5 s)
1. `REAL TERRAIN / MATH` ← recommended (matches the cover)
2. `FUJI, AS MATH`
3. `EVERY CELL, 8 NEIGHBOURS`

## Cover label
```
STUDY+
Unity 6 URP | C# Burst | HLSL
```

## Caption
```
Not a satellite photo. Not a game asset.
Mt. Fuji as pure math: a Horn 3×3 gradient on real GSI elevation, run once as Burst jobs.
Slope, aspect, contours: 3496 × 2430 cells at 7.8 m, zero shortcuts.
Follow for daily drops. Type TPMS↓
```

## Pinned comment
```
TERRAFORGE: terrain intelligence on real data
Stack: Unity 6 URP · hand-written HLSL · Burst jobs · UI Toolkit
Data: GSI dem_png z14 (3496×2430 px, 7.8 m, 377–3774 m)

Decode:  x = R·2^16 + G·2^8 + B
         h = 0.01x (x<2^23) · NoData (x=2^23) · 0.01(x−2^24)
Slope:   dz/dx = ((c+2f+i) − (a+2d+g)) / (8·Dx)
         slope = atan(√(dzdx² + dzdy²))
Aspect:  atan2(−dzdx, −dzdy), flat below 1.0°
Contours: marching squares + linear interpolation

Source: GSI tiles (Geospatial Information Authority of Japan)
Data attribution: see repo ATTRIBUTION.md
```

## Hashtags
```
#UnityShader #CreativeCoding #GIS #Terrain #RikiCodeArt
```

## Notes
- CTA keyword `TPMS` is the unified keyword across all series; swap it if this series should use its own.
- Numbers come from the project: 1.0° flat threshold and 8·Dx divisor (`Analysis/DerivativesJob.cs`), 3496×2430 px and ~7.8 m spacing (`fuji_dem_z14.json`), 377.16–3774.04 m elevation range.
- Optional: pair with a 6-slide explainer carousel within 24 h (`code-explainer-carousel`).
