#!/usr/bin/env python3
"""TERRAFORGE T3.5: import the GSJ Seamless Digital Geological Map of Japan V2 (1:200,000) as a class raster.

Pipeline (deterministic, no colour guessing):
  1. Download the z13 raster tiles (layer=g, type=original) covering the DEM bbox, plus the full legend (legend.json).
     Tiles are paletted PNGs with flat legend colours (no anti-aliasing).
  2. The DEM is a z14 Web Mercator grid with even origin and size, so each z13 pixel covers exactly 2×2 DEM cells:
     crop the z13 mosaic to [X0/2, (X0+W)/2) × [Y0/2, (Y0+H)/2).
  3. Map every opaque pixel's exact RGB to its legend symbol → class index. Transparent pixels → 255 (no polygon).
     ANY colour that is not an exact legend colour aborts the import (never approximated).
  4. Spot-check random pixels against the per-point legend API.
Output: Assets/StreamingAssets/TerraforgeExtra/gsj_geology_z13.{raw,json} (uint8, row-major, row 0 = north).

Licence: 政府標準利用規約（第2.0版）準拠 (compatible with CC BY 4.0). Attribution + edit notice required.
Usage: python3 Tools/fetch_gsj_geology.py [--refresh] [--verify N]
"""
import datetime
import hashlib
import io
import json
import os
import random
import sys
import time
import urllib.request

import numpy as np
from PIL import Image

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
META = os.path.join(ROOT, "Assets", "StreamingAssets", "Terraforge", "fuji_dem_z14.json")
OUT_DIR = os.path.join(ROOT, "Assets", "StreamingAssets", "TerraforgeExtra")
CACHE = os.path.join(ROOT, "Tools", ".cache", "gsj")
API = "https://gbank.gsj.jp/seamless/v2/api/1.3.1"
TILE_URL = API + "/tiles/{z}/{y}/{x}.png?layer=g&type=original"  # note: y before x
LEGEND_URL = API + "/legend.json"
ZOOM = 13
NO_POLYGON = 255
USER_AGENT = "terraforge-fetch/1.0 (offline GIS demo; python-urllib)"
ATTRIBUTION_JA = "産総研地質調査総合センター, 20万分の1日本シームレス地質図V2, オリジナル版, https://gbank.gsj.jp/seamless/"
ATTRIBUTION_EN = "Geological Survey of Japan, AIST, Seamless digital geological map of Japan V2 1:200,000, Original edition. https://gbank.gsj.jp/seamless/"
EDIT_NOTICE = ("Edited by TERRAFORGE: z13 raster tiles cropped to the DEM bbox and recoded to class indices by exact legend "
               "colour (Tools/fetch_gsj_geology.py). Not produced or endorsed by GSJ/AIST.")
LICENSE = "Japanese Government Standard Terms of Use v2.0 (政府標準利用規約 第2.0版準拠; compatible with CC BY 4.0)"


def ssl_context():
    import ssl
    try:
        import certifi
        return ssl.create_default_context(cafile=certifi.where())
    except ImportError:
        return ssl.create_default_context()


def get(url, cache_name, refresh):
    os.makedirs(CACHE, exist_ok=True)
    path = os.path.join(CACHE, cache_name)
    if os.path.exists(path) and not refresh:
        with open(path, "rb") as f:
            return f.read()
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(req, timeout=60, context=ssl_context()) as r:
                body = r.read()
            break
        except Exception as e:
            if attempt == 2:
                raise
            print(f"GET {url} failed ({e}); retrying")
            time.sleep(5 * (attempt + 1))
    with open(path, "wb") as f:
        f.write(body)
    time.sleep(0.2)  # polite delay between uncached requests
    return body


def main():
    refresh = "--refresh" in sys.argv
    verify = int(sys.argv[sys.argv.index("--verify") + 1]) if "--verify" in sys.argv else 12
    with open(META, encoding="utf-8") as f:
        meta = json.load(f)
    X0, Y0, W, H = meta["pixel_origin_x"], meta["pixel_origin_y"], meta["width"], meta["height"]
    if meta["zoom"] != ZOOM + 1 or X0 % 2 or Y0 % 2 or W % 2 or H % 2:
        sys.exit("DEM grid is not an even z14 grid; z13 cells would not align exactly with 2×2 DEM cells")
    gx0, gy0, gw, gh = X0 // 2, Y0 // 2, W // 2, H // 2

    legend = json.loads(get(LEGEND_URL, "legend.json", refresh))
    by_rgb = {}
    for e in legend:
        by_rgb.setdefault((e["r"], e["g"], e["b"]), []).append(e)
    ambiguous = {k: v for k, v in by_rgb.items() if len({x["symbol"] for x in v}) > 1}

    tx0, tx1 = gx0 // 256, (gx0 + gw - 1) // 256
    ty0, ty1 = gy0 // 256, (gy0 + gh - 1) // 256
    mosaic = np.zeros(((ty1 - ty0 + 1) * 256, (tx1 - tx0 + 1) * 256, 4), np.uint8)
    n_tiles = 0
    for ty in range(ty0, ty1 + 1):
        for tx in range(tx0, tx1 + 1):
            body = get(TILE_URL.format(z=ZOOM, x=tx, y=ty), f"g_{ZOOM}_{ty}_{tx}.png", refresh)
            im = Image.open(io.BytesIO(body)).convert("RGBA")
            if im.size != (256, 256):
                sys.exit(f"tile {tx},{ty} has size {im.size}")
            mosaic[(ty - ty0) * 256:(ty - ty0 + 1) * 256, (tx - tx0) * 256:(tx - tx0 + 1) * 256] = np.asarray(im)
            n_tiles += 1
    ox, oy = gx0 - tx0 * 256, gy0 - ty0 * 256
    crop = mosaic[oy:oy + gh, ox:ox + gw]

    alpha = crop[..., 3]
    if np.any((alpha != 0) & (alpha != 255)):
        sys.exit("partially transparent pixels found; colours are not flat — refusing to approximate")
    rgb = crop[..., :3].astype(np.int32)
    key = (rgb[..., 0] << 16) | (rgb[..., 1] << 8) | rgb[..., 2]
    opaque = alpha == 255
    colours = sorted(set(np.unique(key[opaque]).tolist()))
    classes, lut = [], {}
    for k in colours:
        c = ((k >> 16) & 255, (k >> 8) & 255, k & 255)
        if c not in by_rgb:
            sys.exit(f"colour #{k:06x} is not an exact legend colour — refusing to approximate")
        if c in ambiguous:
            sys.exit(f"colour #{k:06x} maps to several symbols {[x['symbol'] for x in by_rgb[c]]}")
        lut[k] = len(classes)
        classes.append(by_rgb[c][0])
    if len(classes) >= NO_POLYGON:
        sys.exit("too many classes for uint8")

    out = np.full((gh, gw), NO_POLYGON, np.uint8)
    for k, idx in lut.items():
        out[(key == k) & opaque] = idx
    counts = np.bincount(out.ravel(), minlength=256)

    # Spot-check random opaque pixels against the per-pixel legend API (z, x, y, i, j addressing).
    rng = random.Random(1234)
    checked = 0
    ys, xs = np.nonzero(opaque)
    for _ in range(verify):
        j = rng.randrange(len(xs))
        px, py = gx0 + int(xs[j]), gy0 + int(ys[j])
        url = f"{LEGEND_URL}?z={ZOOM}&x={px // 256}&y={py // 256}&i={px % 256}&j={py % 256}"
        r = json.loads(get(url, f"pt_{ZOOM}_{px}_{py}.json", refresh))
        r = r[0] if isinstance(r, list) else r
        expect = classes[out[ys[j], xs[j]]]["symbol"]
        if r.get("symbol") != expect:
            sys.exit(f"spot check failed at z13 px ({px},{py}): API {r.get('symbol')} vs raster {expect}")
        checked += 1

    os.makedirs(OUT_DIR, exist_ok=True)
    raw_path = os.path.join(OUT_DIR, "gsj_geology_z13.raw")
    out.tofile(raw_path)
    sha = hashlib.sha256(out.tobytes()).hexdigest()
    accessed = datetime.datetime.fromtimestamp(os.path.getmtime(os.path.join(CACHE, "legend.json")),
                                               datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    doc = {
        "source": "GSJ Seamless Digital Geological Map of Japan V2 (1:200,000), original edition",
        "url_template": TILE_URL,
        "legend_url": LEGEND_URL,
        "zoom": ZOOM,
        "width": gw, "height": gh,
        "pixel_origin_x": gx0, "pixel_origin_y": gy0,
        "dem_cells_per_pixel": 2,
        "format": "uint8 class index, row-major, row 0 = north; 255 = no geology polygon",
        "no_polygon_index": NO_POLYGON,
        "no_polygon_cells": int(counts[NO_POLYGON]),
        "tiles": n_tiles,
        "spot_checks_passed": checked,
        "classes": [{
            "index": i, "symbol": c["symbol"], "rgb": c["value"],
            "lithology_en": c.get("lithology_en"), "lithology_ja": c.get("lithology_ja"),
            "age_en": c.get("formationAge_en"), "group_en": c.get("group_en"),
            "cells": int(counts[i]),
        } for i, c in enumerate(classes)],
        "license": LICENSE,
        "attribution_ja": ATTRIBUTION_JA,
        "attribution_en": ATTRIBUTION_EN,
        "edit_notice": EDIT_NOTICE,
        "accessed_utc": accessed,
        "sha256": sha,
    }
    with open(os.path.join(OUT_DIR, "gsj_geology_z13.json"), "w", encoding="utf-8") as f:
        json.dump(doc, f, ensure_ascii=False, indent=1)
    print(f"tiles {n_tiles}, grid {gw}×{gh} at z{ZOOM} origin ({gx0},{gy0}), classes {len(classes)}, "
          f"no-polygon px {int(counts[NO_POLYGON])}, spot checks {checked}/{verify} OK, sha256 {sha[:12]}…")
    for c in doc["classes"]:
        print(f"  {c['index']:2d} {c['symbol']:<18} #{c['rgb']} {c['cells']:>8}  {c['lithology_en']}")


if __name__ == "__main__":
    main()
