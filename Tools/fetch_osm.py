#!/usr/bin/env python3
"""TERRAFORGE T3.4: fetch OSM infrastructure (highway=primary|secondary|tertiary, railway=rail) for the DEM bbox.

Overpass API → ways with geometry → clipped to the dataset's bbox_actual (ways are split where they leave it, so every
vertex lies inside) → GeoJSON at Assets/StreamingAssets/TerraforgeExtra/osm_infrastructure.geojson.
The raw Overpass response is cached in Tools/.cache/osm/. Data © OpenStreetMap contributors, ODbL 1.0.

Usage: python3 Tools/fetch_osm.py [--refresh]
"""
import datetime
import hashlib
import json
import os
import sys
import time
import urllib.parse
import urllib.request

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
META = os.path.join(ROOT, "Assets", "StreamingAssets", "Terraforge", "fuji_dem_z14.json")
OUT_DIR = os.path.join(ROOT, "Assets", "StreamingAssets", "TerraforgeExtra")
OUT = os.path.join(OUT_DIR, "osm_infrastructure.geojson")
CACHE = os.path.join(ROOT, "Tools", ".cache", "osm")
ENDPOINT = "https://overpass-api.de/api/interpreter"
USER_AGENT = "terraforge-fetch/1.0 (offline GIS demo; python-urllib)"
HIGHWAYS = ("primary", "secondary", "tertiary")


def ssl_context():
    import ssl
    try:
        import certifi  # python.org macOS builds ship without system CAs
        return ssl.create_default_context(cafile=certifi.where())
    except ImportError:
        return ssl.create_default_context()


def overpass(query, refresh):
    os.makedirs(CACHE, exist_ok=True)
    key = hashlib.sha256(query.encode("utf-8")).hexdigest()[:16]
    path = os.path.join(CACHE, f"overpass_{key}.json")
    if os.path.exists(path) and not refresh:
        print(f"cache hit {os.path.relpath(path, ROOT)}")
        with open(path, encoding="utf-8") as f:
            return json.load(f), os.path.getmtime(path)
    data = urllib.parse.urlencode({"data": query}).encode("utf-8")
    req = urllib.request.Request(ENDPOINT, data=data, headers={"User-Agent": USER_AGENT})
    for attempt in range(3):
        try:
            with urllib.request.urlopen(req, timeout=180, context=ssl_context()) as r:
                body = r.read()
            break
        except Exception as e:  # rate limit / gateway timeout: back off politely
            if attempt == 2:
                raise
            print(f"overpass error ({e}); retrying in {10 * (attempt + 1)} s")
            time.sleep(10 * (attempt + 1))
    res = json.loads(body)
    with open(path, "wb") as f:
        f.write(body)
    return res, time.time()


def clip_segment(p, q, s, w, n, e):
    """Liang–Barsky in (lon, lat). Returns the clipped segment or None."""
    x0, y0 = p
    x1, y1 = q
    dx, dy = x1 - x0, y1 - y0
    t0, t1 = 0.0, 1.0
    for pk, qk in ((-dx, x0 - w), (dx, e - x0), (-dy, y0 - s), (dy, n - y0)):
        if pk == 0:
            if qk < 0:
                return None
            continue
        t = qk / pk
        if pk < 0:
            if t > t1:
                return None
            t0 = max(t0, t)
        else:
            if t < t0:
                return None
            t1 = min(t1, t)
    a = (x0 + t0 * dx, y0 + t0 * dy)
    b = (x0 + t1 * dx, y0 + t1 * dy)
    clamp = lambda v: (min(max(v[0], w), e), min(max(v[1], s), n))  # remove float overshoot
    return clamp(a), clamp(b)


def clip_polyline(coords, s, w, n, e):
    """Splits a polyline into the pieces inside the bbox."""
    parts, cur = [], []
    for p, q in zip(coords, coords[1:]):
        c = clip_segment(p, q, s, w, n, e)
        if c is None:
            if len(cur) >= 2:
                parts.append(cur)
            cur = []
            continue
        a, b = c
        if not cur:
            cur = [a, b]
        elif cur[-1] == a:
            cur.append(b)
        else:
            if len(cur) >= 2:
                parts.append(cur)
            cur = [a, b]
        if b != q:  # left the box
            parts.append(cur)
            cur = []
    if len(cur) >= 2:
        parts.append(cur)
    return parts


def main():
    refresh = "--refresh" in sys.argv
    with open(META, encoding="utf-8") as f:
        meta = json.load(f)
    bb = meta["bbox_actual"]
    s, w, n, e = bb["lat_min"], bb["lon_min"], bb["lat_max"], bb["lon_max"]
    box = f"{s:.6f},{w:.6f},{n:.6f},{e:.6f}"
    query = (
        "[out:json][timeout:120];("
        f'way["highway"~"^({"|".join(HIGHWAYS)})$"]({box});'
        f'way["railway"="rail"]({box});'
        ");out geom tags;"
    )
    res, fetched = overpass(query, refresh)

    features, vertices = [], 0
    for el in res.get("elements", []):
        if el.get("type") != "way" or "geometry" not in el:
            continue
        tags = el.get("tags", {})
        kind = "rail" if tags.get("railway") == "rail" else tags.get("highway")
        if kind not in HIGHWAYS + ("rail",):
            continue
        coords = [(g["lon"], g["lat"]) for g in el["geometry"]]
        for part in clip_polyline(coords, s, w, n, e):
            props = {"osm_id": el["id"], "kind": kind}
            if "name" in tags:
                props["name"] = tags["name"]
            if "ref" in tags:
                props["ref"] = tags["ref"]
            features.append({
                "type": "Feature",
                "properties": props,
                "geometry": {"type": "LineString", "coordinates": [[round(x, 7), round(y, 7)] for x, y in part]},
            })
            vertices += len(part)

    # Rounding to 1e-7° can push a clamped vertex a hair outside; re-clamp exactly.
    for f_ in features:
        f_["geometry"]["coordinates"] = [[min(max(x, w), e), min(max(y, s), n)] for x, y in f_["geometry"]["coordinates"]]

    accessed = datetime.datetime.fromtimestamp(fetched, datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")
    fc = {
        "type": "FeatureCollection",
        "name": "terraforge_osm_infrastructure",
        "attribution": "© OpenStreetMap contributors, ODbL 1.0 (https://www.openstreetmap.org/copyright)",
        "license": "ODbL-1.0",
        "source": f"OpenStreetMap via Overpass API ({ENDPOINT})",
        "query": query,
        "accessed_utc": accessed,
        "bbox": {"lat_min": s, "lat_max": n, "lon_min": w, "lon_max": e},
        "note": "Ways clipped to bbox_actual and split where they leave it; vertices otherwise unmodified.",
        "features": features,
    }
    os.makedirs(OUT_DIR, exist_ok=True)
    with open(OUT, "w", encoding="utf-8") as f:
        json.dump(fc, f, ensure_ascii=False, separators=(",", ":"))
    kinds = {}
    for f_ in features:
        kinds[f_["properties"]["kind"]] = kinds.get(f_["properties"]["kind"], 0) + 1
    print(f"wrote {os.path.relpath(OUT, ROOT)}: {len(features)} features, {vertices} vertices, kinds {kinds}, accessed {accessed}")


if __name__ == "__main__":
    main()
