#!/usr/bin/env python3
"""TERRAFORGE reel panel renderer (PLAN.md §11.5).

  python3 Tools/reel_panel.py --out Logs/reel/panel [--frames 300]
  python3 Tools/reel_panel.py --cover IN.png OUT.png
"""
import argparse
import os
import re
import sys

from PIL import Image, ImageDraw, ImageFont

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
FONT_DIR = os.path.join(ROOT, "Assets", "Terraforge", "Fonts")
BARLOW = os.path.join(FONT_DIR, "BarlowCondensed", "BarlowCondensed-SemiBold.ttf")
MONO = os.path.join(FONT_DIR, "JetBrainsMono", "JetBrainsMono-Variable.ttf")

W, H = 1080, 1920
SEG, FPS_FRAMES = 75, 300
TYPE_FRAMES = 24

CARBON, GRAPHITE, GRAPHITE2 = "#111214", "#282B2D", "#1C1E20"
OFFWHITE, YELLOW = "#E8E8DF", "#E2F52B"
SUB, DONE, FILE_REF, FOOT = "#94958F", "#5E5F5B", "#B9BAB2", "#6E716F"
COMMENT, PLAIN = "#6E716F", "#A9ABA4"

CODE_X, CODE_Y0, LINE_H = 84, 1128, 36
MAX_COLS, MAX_LINES = 56, 12

SEGMENTS = [
    dict(
        label="01 / ELEVATION", sub="GSI TILE DECODE → METRES", ref="Tools/fetch_gsi_dem.py:101–103", lang="PY", key={3, 4},
        code=[
            "# dem_png pixel → elevation (m), §1 decoding",
            "x = (rgb[..., 0] << 16) + (rgb[..., 1] << 8) \\",
            "    + rgb[..., 2]",
            "h = np.where(x < (1 << 23), 0.01 * x,",
            "             0.01 * (x - (1 << 24)))",
            "h[x == (1 << 23)] = np.nan          # NoData",
            "",
            "# 3496 × 2430 px · 377.16 – 3774.04 m",
        ],
    ),
    dict(
        label="02 / SLOPE", sub="HORN 3×3 GRADIENT", ref="Analysis/DerivativesJob.cs:55–57", lang="C#", key={8, 9},
        code=[
            "// Horn (1981) 3×3 window, metres per cell",
            "//   a  b  cc",
            "//   d  ·  f",
            "//   g  h  i",
            "double dzdx = ((cc + 2 * f + i) - (a + 2 * d + g))",
            "              / (8 * Dx[r]);",
            "double dzdy = ((a + 2 * b + cc) - (g + 2 * h + i))",
            "              / (8 * Dy[r]);",
            "double slope = math.degrees(math.atan(math.sqrt(",
            "    dzdx * dzdx + dzdy * dzdy)));",
        ],
    ),
    dict(
        label="03 / ASPECT", sub="DOWNSLOPE AZIMUTH", ref="Analysis/DerivativesJob.cs:59–65", lang="C#", key={4},
        code=[
            "// downslope azimuth, ° clockwise from north",
            "double aspect = FlatAspect;        // −1 → flat",
            "if (slope >= FlatThresholdDeg)     // 1.0°",
            "{",
            "    aspect = math.degrees(math.atan2(-dzdx, -dzdy));",
            "    if (aspect < 0) aspect += 360.0;",
            "    if (aspect >= 360.0) aspect -= 360.0;",
            "}",
        ],
    ),
    dict(
        label="04 / CONTOURS", sub="SHADER HEIGHT INTERVALS", ref="Shaders/TerraforgeTerrain.shader:143–148", lang="HLSL", key={2, 3, 7, 8},
        code=[
            "// h is raw height; lines mark integer levels",
            "float interval = max(_TF_Contour.x, 1e-3);",
            "float vMinor = h / interval;",
            "float fwMinor = fwidth(vMinor);",
            "float minor = TF_LineFw(vMinor, fwMinor, 0.75)",
            "    * _TF_Contour.z * minorScale",
            "    * saturate(2.0 - fwMinor * 4.0);",
            "float major = TF_Line(",
            "    h / (interval * max(_TF_Contour.y, 1.0)), 1.5)",
            "    * _TF_Contour.w;",
            "return max(minor, major);",
        ],
    ),
]

KEYWORDS = {"double", "float", "float2", "bool", "int", "if", "new", "continue", "return", "np", "math"}
TOKEN_RE = re.compile(r"\d+(?:\.\d+)?|\w+|\W+")


def fail(msg):
    print("FAIL " + msg)
    sys.exit(1)


def blend(bg, fg, a):
    b = [int(bg[i:i + 2], 16) for i in (1, 3, 5)]
    f = [int(fg[i:i + 2], 16) for i in (1, 3, 5)]
    return tuple(round(b[i] * (1 - a) + f[i] * a) for i in range(3))


def load_font(path, size, mono=False):
    if not os.path.isfile(path):
        fail(f"font missing: {path}")
    f = ImageFont.truetype(path, size)
    if mono:
        try:
            f.set_variation_by_name("Regular")
        except Exception:
            try:
                f.set_variation_by_axes([400])
            except Exception:
                pass
    return f


class Fonts:
    def __init__(self):
        self.b72 = load_font(BARLOW, 72)
        self.b60 = load_font(BARLOW, 60)
        self.b150 = load_font(BARLOW, 150)
        self.m25 = load_font(MONO, 25, True)
        self.m22 = load_font(MONO, 22, True)
        self.m20 = load_font(MONO, 20, True)
        self.m18 = load_font(MONO, 18, True)


def T(d, xy, text, font, fill, ha="l"):
    """Text with a fixed baseline: xy is the line-box top (ascender), never the per-string glyph bbox."""
    x, top = xy
    d.text((x, top + font.getmetrics()[0]), text, font=font, fill=fill, anchor=ha + "s")


def check_snippets():
    for s in SEGMENTS:
        if len(s["code"]) > MAX_LINES:
            fail(f"{s['label']}: {len(s['code'])} lines > {MAX_LINES}")
        for i, ln in enumerate(s["code"]):
            if len(ln) > MAX_COLS:
                fail(f"{s['label']} line {i}: {len(ln)} chars > {MAX_COLS}")


def colour_runs(line, lang, key_on):
    """[(text, colour)] covering the whole line; comments keep the comment colour even on key lines."""
    marker = "#" if lang == "PY" else "//"
    ci = line.find(marker)
    code, comment = (line, "") if ci < 0 else (line[:ci], line[ci:])
    runs = []
    for tok in TOKEN_RE.findall(code):
        if key_on:
            col = YELLOW
        elif tok in KEYWORDS or re.fullmatch(r"\d+(?:\.\d+)?", tok):
            col = OFFWHITE
        else:
            col = PLAIN
        runs.append((tok, col))
    if comment:
        runs.append((comment, COMMENT))
    return runs


def build_static(fonts, s):
    img = Image.new("RGB", (W, H), CARBON)
    d = ImageDraw.Draw(img)
    T(d, (60, 118), "TERRAFORGE", fonts.b72, OFFWHITE, "l")
    T(d, (60, 206), "MT. FUJI · REAL GSI DEM · UNITY 6 URP · BURST", fonts.m22, SUB, "l")
    # series pill
    label = "STUDY+"
    tw = fonts.m20.getlength(label)
    bw, bh = round(tw) + 28, 20 + 14 + 6
    x1 = 1020
    x0 = x1 - bw
    cy = 154
    d.rectangle([x0, cy - bh // 2, x1, cy + bh // 2], outline=YELLOW, width=1)
    d.text((x0 + 14, cy), label, font=fonts.m20, fill=YELLOW, anchor="lm")
    # dividers
    d.line([(0, 279), (W, 279)], fill=GRAPHITE, width=1)
    d.line([(0, 888), (W, 888)], fill=GRAPHITE, width=1)
    # mode label
    T(d, (60, 916), s["label"], fonts.b60, YELLOW, "l")
    T(d, (60, 990), s["sub"], fonts.m22, SUB, "l")
    # code panel
    d.rectangle([60, 1060, 1020, 1584], fill=GRAPHITE2, outline=GRAPHITE, width=1)
    d.rectangle([61, 1061, 1019, 1104], fill=GRAPHITE)
    T(d, (84, 1072), s["ref"], fonts.m20, FILE_REF, "l")
    T(d, (996, 1072), s["lang"], fonts.m20, OFFWHITE, "r")
    T(d, (60, 1606), "SOURCE: GSI TILES · GEOSPATIAL INFORMATION AUTHORITY OF JAPAN", fonts.m18, FOOT, "l")
    return img


def render_frame(fonts, statics, f):
    si, k = f // SEG, f % SEG
    s = SEGMENTS[si]
    img = statics[si].copy()
    d = ImageDraw.Draw(img)

    # progress bar
    for c in range(4):
        x = 60 + c * (231 + 12)
        if c < si:
            d.rectangle([x, 1028, x + 230, 1031], fill=DONE)
        elif c == si:
            d.rectangle([x, 1028, x + 230, 1031], fill=GRAPHITE)
            w = round(231 * (k + 1) / SEG)
            d.rectangle([x, 1028, x + w - 1, 1031], fill=YELLOW)
        else:
            d.rectangle([x, 1028, x + 230, 1031], fill=GRAPHITE)

    lines = s["code"]
    full = "\n".join(lines)
    N = len(full)
    n = N if k >= TYPE_FRAMES else round(N * k / TYPE_FRAMES)
    a = min(1.0, max(0.0, (k - 27) / 6))

    # key-line highlight band (behind text)
    if a > 0:
        band = blend(GRAPHITE2, YELLOW, 0.14 * a)
        for i in s["key"]:
            top = CODE_Y0 + LINE_H * i
            d.rectangle([72, top - 6, 1008, top + 30], fill=band)

    # typed text
    remaining = n
    cur_x, cur_y = CODE_X, CODE_Y0
    for i, ln in enumerate(lines):
        top = CODE_Y0 + LINE_H * i
        m = min(len(ln), remaining)
        x = CODE_X
        left = m
        for text, col in colour_runs(ln, s["lang"], a >= 0.5 and i in s["key"]):
            if left <= 0:
                break
            t = text[:left]
            T(d, (x, top), t, fonts.m25, col, "l")
            x += fonts.m25.getlength(t)
            left -= len(t)
        cur_x, cur_y = x, top
        remaining -= len(ln) + 1
        if remaining < 0:
            break

    # cursor block
    if k < TYPE_FRAMES or (k // 8) % 2 == 0:
        d.rectangle([round(cur_x), cur_y + 2, round(cur_x) + 12, cur_y + 29], fill=OFFWHITE)
    return img


def cmd_panel(out, frames):
    check_snippets()
    fonts = Fonts()
    os.makedirs(out, exist_ok=True)
    statics = [build_static(fonts, s) for s in SEGMENTS]
    for f in range(frames):
        render_frame(fonts, statics, f % FPS_FRAMES).save(os.path.join(out, f"panel_{f:04d}.png"))
    got = len([x for x in os.listdir(out) if x.startswith("panel_") and x.endswith(".png")])
    if got != frames:
        fail(f"panel count {got} != {frames}")
    print(f"PASS panel n={got}")


def cmd_cover(src, dst):
    fonts = Fonts()
    img = Image.open(src).convert("RGB")
    if img.size != (W, H):
        fail(f"cover input is {img.size}, expected {(W, H)}")
    d = ImageDraw.Draw(img)
    bg = img.getpixel((30, 1300))  # sample the decoded background: yuv420 round-trips #111214 by a level or two
    d.rectangle([60, 1060, 1020, 1584], fill=bg)
    T(d, (60, 1150), "REAL TERRAIN", fonts.b150, YELLOW, "l")
    T(d, (60, 1310), "MATH", fonts.b150, YELLOW, "l")
    d.rectangle([60, 1490, 259, 1493], fill=YELLOW)
    img.save(dst)
    print("PASS cover")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--out")
    ap.add_argument("--frames", type=int, default=FPS_FRAMES)
    ap.add_argument("--cover", nargs=2, metavar=("IN", "OUT"))
    a = ap.parse_args()
    if a.cover:
        cmd_cover(*a.cover)
    elif a.out:
        cmd_panel(a.out, a.frames)
    else:
        ap.error("need --out or --cover")


if __name__ == "__main__":
    main()
