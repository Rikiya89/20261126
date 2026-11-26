#!/usr/bin/env python3
"""Fetch GSI dem_png z14 tiles for the TERRAFORGE bbox, decode, mosaic, crop, and write
Assets/StreamingAssets/Terraforge/fuji_dem_z14.raw (+ .json metadata).

PLAN.md §1 / §3.1 / T0.4. Protected once T0.4 is done.
"""
import argparse
import datetime as dt
import hashlib
import io
import json
import math
import os
import ssl
import sys
import time
import urllib.error
import urllib.request

import numpy as np
from PIL import Image

ZOOM = 14
TILE = 256
N_PIX = TILE * (1 << ZOOM)
URL_TEMPLATE = "https://cyberjapandata.gsi.go.jp/xyz/dem_png/{z}/{x}/{y}.png"
BBOX_REQUESTED = {"lat_min": 35.28, "lat_max": 35.45, "lon_min": 138.62, "lon_max": 138.92}
NODATA_VALUE = -9999.0
USER_AGENT = "terraforge-fetch/1.0 (python-urllib)"
DELAY_S = 0.25


def _ssl_context():
    try:
        import certifi
        return ssl.create_default_context(cafile=certifi.where())
    except ImportError:
        return ssl.create_default_context()


SSL_CTX = _ssl_context()

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
CACHE_DIR = os.path.join(ROOT, "Tools", ".cache", "dem_png", str(ZOOM))
OUT_DIR = os.path.join(ROOT, "Assets", "StreamingAssets", "Terraforge")
RAW_NAME = "fuji_dem_z14.raw"
JSON_NAME = "fuji_dem_z14.json"

WGS84_A = 6378137.0
WGS84_E2 = 0.00669437999014


def lon_to_px(lon):
    return (lon + 180.0) / 360.0 * N_PIX


def lat_to_py(lat):
    phi = math.radians(lat)
    return (1.0 - math.log(math.tan(phi) + 1.0 / math.cos(phi)) / math.pi) / 2.0 * N_PIX


def px_to_lon(px):
    return px / N_PIX * 360.0 - 180.0


def py_to_lat(py):
    return math.degrees(math.atan(math.sinh(math.pi * (1.0 - 2.0 * py / N_PIX))))


def fetch_tile(tx, ty):
    """Return raw PNG bytes, or None if the tile does not exist (404 → NoData)."""
    os.makedirs(os.path.join(CACHE_DIR, str(tx)), exist_ok=True)
    path = os.path.join(CACHE_DIR, str(tx), f"{ty}.png")
    missing = path + ".404"
    if os.path.exists(path):
        with open(path, "rb") as f:
            return f.read()
    if os.path.exists(missing):
        return None
    url = URL_TEMPLATE.format(z=ZOOM, x=tx, y=ty)
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    time.sleep(DELAY_S)
    try:
        with urllib.request.urlopen(req, timeout=30, context=SSL_CTX) as r:
            data = r.read()
    except urllib.error.HTTPError as e:
        if e.code == 404:
            open(missing, "w").close()
            return None
        raise
    with open(path, "wb") as f:
        f.write(data)
    return data


def decode_tile(png_bytes):
    """§1 decoding: x = R·2^16 + G·2^8 + B; x<2^23 → 0.01x; x==2^23 → NoData; x>2^23 → 0.01(x−2^24)."""
    if png_bytes is None:
        return np.full((TILE, TILE), np.nan, dtype=np.float64)
    rgb = np.asarray(Image.open(io.BytesIO(png_bytes)).convert("RGB"), dtype=np.int64)
    x = (rgb[..., 0] << 16) + (rgb[..., 1] << 8) + rgb[..., 2]
    h = np.where(x < (1 << 23), 0.01 * x, 0.01 * (x - (1 << 24))).astype(np.float64)
    h[x == (1 << 23)] = np.nan
    return h


def ellipsoid_radii(phi):
    s2 = math.sin(phi) ** 2
    w = 1.0 - WGS84_E2 * s2
    m = WGS84_A * (1.0 - WGS84_E2) / w ** 1.5
    n = WGS84_A / math.sqrt(w)
    return m, n


def mean_spacing(y0, height):
    """Mean per-row dx/dy per §3.1 (diagnostic only)."""
    dlam = 2.0 * math.pi / N_PIX
    phis = [math.radians(py_to_lat(y0 + r + 0.5)) for r in range(height)]
    dxs, dys = [], []
    for r, phi in enumerate(phis):
        m, n = ellipsoid_radii(phi)
        dxs.append(n * math.cos(phi) * dlam)
        if r == 0:
            dphi = phis[0] - phis[1]
        elif r == height - 1:
            dphi = phis[-2] - phis[-1]
        else:
            dphi = (phis[r - 1] - phis[r + 1]) / 2.0
        dys.append(m * dphi)
    return sum(dxs) / len(dxs), sum(dys) / len(dys)


def main():
    ap = argparse.ArgumentParser(description=__doc__)
    ap.add_argument("--out-dir", default=OUT_DIR)
    args = ap.parse_args()

    b = BBOX_REQUESTED
    x0 = math.floor(lon_to_px(b["lon_min"]))
    x1 = math.ceil(lon_to_px(b["lon_max"]))
    y0 = math.floor(lat_to_py(b["lat_max"]))
    y1 = math.ceil(lat_to_py(b["lat_min"]))
    width, height = x1 - x0, y1 - y0

    tx0, tx1 = x0 // TILE, (x1 - 1) // TILE
    ty0, ty1 = y0 // TILE, (y1 - 1) // TILE
    ntx, nty = tx1 - tx0 + 1, ty1 - ty0 + 1
    print(f"tiles x {tx0}..{tx1}, y {ty0}..{ty1} ({ntx * nty} tiles)", file=sys.stderr)

    mosaic = np.empty((nty * TILE, ntx * TILE), dtype=np.float64)
    missing_tiles = 0
    for j, ty in enumerate(range(ty0, ty1 + 1)):
        for i, tx in enumerate(range(tx0, tx1 + 1)):
            data = fetch_tile(tx, ty)
            missing_tiles += data is None
            mosaic[j * TILE:(j + 1) * TILE, i * TILE:(i + 1) * TILE] = decode_tile(data)

    ox, oy = x0 - tx0 * TILE, y0 - ty0 * TILE
    crop = mosaic[oy:oy + height, ox:ox + width]
    nodata = np.isnan(crop)
    out = np.where(nodata, NODATA_VALUE, crop).astype("<f4")
    valid = out[~nodata]

    os.makedirs(args.out_dir, exist_ok=True)
    raw_path = os.path.join(args.out_dir, RAW_NAME)
    raw_bytes = out.tobytes(order="C")
    with open(raw_path, "wb") as f:
        f.write(raw_bytes)
    sha = hashlib.sha256(raw_bytes).hexdigest()

    mdx, mdy = mean_spacing(y0, height)
    meta = {
        "source": "GSI 標高タイル dem_png (基盤地図情報数値標高モデル DEM10B), zoom 14",
        "url_template": URL_TEMPLATE,
        "zoom": ZOOM,
        "width": width,
        "height": height,
        "pixel_origin_x": x0,
        "pixel_origin_y": y0,
        "bbox_requested": b,
        "bbox_actual": {
            "lat_min": py_to_lat(y1),
            "lat_max": py_to_lat(y0),
            "lon_min": px_to_lon(x0),
            "lon_max": px_to_lon(x1),
        },
        "elevation_min": float(valid.min()) if valid.size else None,
        "elevation_max": float(valid.max()) if valid.size else None,
        "nodata_count": int(nodata.sum()),
        "nodata_value": NODATA_VALUE,
        "missing_tiles": int(missing_tiles),
        "mean_dx_m": mdx,
        "mean_dy_m": mdy,
        "format": "float32 little-endian, row-major, row 0 = north",
        "crs": "EPSG:3857 pixel grid (not reprojected); JGD2011 treated as WGS84",
        "sha256": sha,
        "license": "国土地理院コンテンツ利用規約 (GSI Content Terms of Use; Public Data License v1.0 / PDL1.0)",
        "attribution": "出典：国土地理院 標高タイル（地理院タイル（標高タイル（基盤地図情報数値標高モデル））を加工して作成）",
        "accessed_utc": dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
    }
    with open(os.path.join(args.out_dir, JSON_NAME), "w", encoding="utf-8") as f:
        json.dump(meta, f, ensure_ascii=False, indent=2)
        f.write("\n")
    print(json.dumps({k: meta[k] for k in (
        "width", "height", "bbox_actual", "mean_dx_m", "mean_dy_m",
        "elevation_min", "elevation_max", "nodata_count", "missing_tiles", "sha256")}, indent=2))


if __name__ == "__main__":
    main()
