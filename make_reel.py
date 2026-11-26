"""TERRAFORGE vertical Reel (1080x1920, 30 fps) built from Docs/screenshots stills.

Run:  python make_reel.py
Out:  terraforge_reel.mp4 + cover.png next to this script.
"""
import os
import subprocess

from PIL import Image, ImageDraw, ImageFont

ROOT = r"C:\Users\rikiy\Documents\unity\20261126"
SHOTS = os.path.join(ROOT, "Docs", "screenshots")
FONTS = os.path.join(ROOT, "Assets", "Terraforge", "Fonts")
OUT = os.path.dirname(os.path.abspath(__file__))

W, H, FPS = 1080, 1920, 30
FADE = 5  # crossfade frames between beats

CARBON = (17, 18, 20)
GRAPHITE = (40, 43, 45)
OFF = (232, 232, 223)
YEL = (226, 245, 43)
ORG = (244, 106, 53)
DIM = (150, 152, 146)

LEFT, MAXW = 60, 870  # right edge stays clear of the Reels button column

BARLOW = os.path.join(FONTS, "BarlowCondensed", "BarlowCondensed-SemiBold.ttf")
INTER = os.path.join(FONTS, "Inter", "Inter-Variable.ttf")
MONO = os.path.join(FONTS, "JetBrainsMono", "JetBrainsMono-Variable.ttf")
JP = r"C:\Windows\Fonts\YuGothM.ttc"

_font_cache = {}


def font(path, size, wght=None):
    key = (path, size, wght)
    if key in _font_cache:
        return _font_cache[key]
    f = ImageFont.truetype(path, size)
    if wght is not None:
        try:
            axes = f.get_variation_axes()
            vals = []
            for a in axes:
                name = a.get("name", b"")
                name = name.decode() if isinstance(name, bytes) else name
                vals.append(wght if name.lower().startswith("weight") else a.get("default", a["minimum"]))
            f.set_variation_by_axes(vals)
        except Exception:
            pass
    _font_cache[key] = f
    return f


def text_w(txt, f, tracking=0):
    if not tracking:
        return f.getlength(txt)
    return sum(f.getlength(c) for c in txt) + tracking * (len(txt) - 1)


def draw_text(d, x, y, txt, f, fill, tracking=0):
    if not tracking:
        d.text((x, y), txt, font=f, fill=fill, anchor="lt")
        return
    for c in txt:
        d.text((x, y), c, font=f, fill=fill, anchor="lt")
        x += f.getlength(c) + tracking


def fit(txt, path, start, wght=None, maxw=MAXW, tracking=0):
    size = start
    while size > 10 and text_w(txt, font(path, size, wght), tracking) > maxw:
        size -= 2
    return font(path, size, wght)


def tag(d, x, y, label, color, hatch=False):
    """Provenance tag, styled like the app: 1px outline, mono caps."""
    f = font(MONO, 26, 600)
    tw = text_w(label, f)
    pad = 10
    hx = 22 if hatch else 0
    x1, y1 = x + tw + pad * 2 + hx, y + 40
    if hatch:
        # Hatch stripe drawn on its own tile so it never spills onto neighbours.
        tile = Image.new("RGB", (hx, y1 - y), CARBON)
        td = ImageDraw.Draw(tile)
        for k in range(-(y1 - y), hx + (y1 - y), 8):
            td.line((k, y1 - y, k + (y1 - y), 0), fill=color, width=2)
        d._image.paste(tile, (round(x), round(y)))
    d.rectangle((x, y, x1, y1), outline=color, width=2)
    draw_text(d, x + hx + pad, y + 7, label, f, color)
    return x1


# ---------- sources (2560x1440, addressed in 1920 coordinates) ----------
S = 2560 / 1920


def load(name):
    return Image.open(os.path.join(SHOTS, f"{name}_2560x1440.png")).convert("RGB")


IMG = {n: load(n) for n in
       ["presentation", "solid", "wireframe", "contours", "elevation", "slope", "aspect", "geology", "resource"]}

# Hide the "PRESENTATION · ANY KEY..." hint at the bottom of the hero still.
ImageDraw.Draw(IMG["presentation"]).rectangle((1050, 1380, 1530, 1440), fill=CARBON)


def crop(img, box1920, size, zoom=1.0):
    """Float-precise crop (box in 1920 coords) with optional centred zoom."""
    x0, y0, x1, y1 = (v * S for v in box1920)
    cx, cy = (x0 + x1) / 2, (y0 + y1) / 2
    hw, hh = (x1 - x0) / 2 / zoom, (y1 - y0) / 2 / zoom
    return img.resize(size, Image.LANCZOS, box=(cx - hw, cy - hh, cx + hw, cy + hh))


VIEW = (422, 300, 1300, 838)      # viewport: Fuji + profile A/B markers, no panels/scale bar
VIEW_SIZE = (1080, 662)
IMG_Y = 560
PANEL = (1584, 96, 1908, 322)     # right panel: SEC id -> resource row
END_VIEW = (250, 290, 1750, 960)  # presentation still, clean terrain


def ease(t):
    return 1 - (1 - t) ** 3


def header(d, kicker, title, title_col=OFF):
    draw_text(d, LEFT, 300, kicker, font(MONO, 30, 500), DIM)
    draw_text(d, LEFT, 350, title, fit(title, BARLOW, 132), title_col)


# ---------- beats ----------
def beat_hero(t, dur):
    img = IMG["presentation"]
    u = t / dur
    u = u * u * (3 - 2 * u)                   # smoothstep: no jump on the first frames
    x0 = 480 + 520 * u                        # 2560 coords, Fuji -> Yamanaka
    frame = img.resize((W, H), Image.LANCZOS, box=(x0, 0, x0 + 810, 1440))
    d = ImageDraw.Draw(frame)
    draw_text(d, LEFT, 262, "MT. FUJI,", font(BARLOW, 150), OFF)
    draw_text(d, LEFT, 418, "MEASURED — NOT MODELLED.", fit("MEASURED — NOT MODELLED.", BARLOW, 96), YEL)
    return frame


MODES = [
    ("solid", "SOLID", "DERIVED", "HILLSHADE · LIGHT 315° / 45°"),
    ("wireframe", "WIREFRAME", "DEM", "RASTER CELL GRID · LOD 1/2/4/8"),
    ("contours", "CONTOURS", "DERIVED", "50 m INTERVAL · MAJOR EVERY 5"),
    ("elevation", "ELEVATION", "DEM", "CIVIDIS · 377 – 3774 m"),
    ("slope", "SLOPE", "DERIVED", "HORN 3×3 · 0/5/15/30/45/60°"),
    ("aspect", "ASPECT", "DERIVED", "8 CLASSES · DOWNSLOPE DIRECTION"),
]
MODE_DUR = 0.85


def beat_modes(t, dur):
    i = min(int(t / MODE_DUR), len(MODES) - 1)
    key, name, prov, spec = MODES[i]
    frame = Image.new("RGB", (W, H), CARBON)
    frame.paste(crop(IMG[key], VIEW, VIEW_SIZE, 1.0 + 0.08 * t / dur), (0, IMG_Y))
    d = ImageDraw.Draw(frame)
    header(d, f"01 · RENDER MODE {i + 1:02d}/{len(MODES):02d}", name, YEL)
    x = tag(d, LEFT, 1282, prov, OFF) + 18
    draw_text(d, x, 1289, spec, fit(spec, MONO, 28, 500, maxw=MAXW - (x - LEFT)), OFF)
    draw_text(d, LEFT, 1350, "GSI DEM10B · z14 · 7.8 m · 3,496 × 2,430 CELLS",
              fit("GSI DEM10B · z14 · 7.8 m · 3,496 × 2,430 CELLS", MONO, 28, 400), DIM)
    return frame


def beat_sector(t, dur):
    frame = Image.new("RGB", (W, H), CARBON)
    pw = 960
    ph = round(pw * (PANEL[3] - PANEL[1]) / (PANEL[2] - PANEL[0]))
    frame.paste(crop(IMG["slope"], PANEL, (pw, ph)), (LEFT, IMG_Y + 10))
    d = ImageDraw.Draw(frame)
    d.rectangle((LEFT - 1, IMG_Y + 9, LEFT + pw, IMG_Y + 10 + ph), outline=GRAPHITE, width=2)
    header(d, "02 · CLICK ANY POINT", "SECTOR READOUT")
    y = IMG_Y + 10 + ph + 40
    draw_text(d, LEFT, y, "EVERY VALUE CARRIES ITS SOURCE", font(MONO, 30, 600), OFF)
    x = LEFT
    for label, col, hatch in [("DEM", OFF, False), ("DERIVED", OFF, False),
                              ("SCENARIO", ORG, True), ("SIMULATED", ORG, True)]:
        x = tag(d, x, y + 56, label, col, hatch) + 14
    return frame


def beat_profile(t, dur):
    frame = Image.new("RGB", (W, H), CARBON)
    frame.paste(crop(IMG["solid"], VIEW, VIEW_SIZE, 1.0 + 0.05 * t / dur), (0, IMG_Y))
    d = ImageDraw.Draw(frame)
    header(d, "03 · SHIFT+CLICK  A → B", "TERRAIN PROFILE")
    fl, fv = font(MONO, 30, 500), font(MONO, 46, 600)
    rows = [("DISTANCE", "20.32 km", OFF), ("RELIEF", "2289.2 m", YEL), ("MEAN SLOPE", "12.4°", OFF)]
    for k, (label, val, col) in enumerate(rows):
        y = 1272 + k * 66
        draw_text(d, LEFT, y + 10, label, fl, DIM)
        d.text((LEFT + MAXW, y), val, font=fv, fill=col, anchor="rt")
        d.line((LEFT, y + 60, LEFT + MAXW, y + 60), fill=GRAPHITE, width=1)
    return frame


def beat_layer(key, kicker, title, prov, col, hatch, line1, line2):
    def render(t, dur):
        frame = Image.new("RGB", (W, H), CARBON)
        frame.paste(crop(IMG[key], VIEW, VIEW_SIZE, 1.0 + 0.05 * t / dur), (0, IMG_Y))
        d = ImageDraw.Draw(frame)
        header(d, kicker, title)
        x = tag(d, LEFT, 1282, prov, col, hatch) + 18
        draw_text(d, x, 1289, line1, fit(line1, MONO, 28, 500, maxw=MAXW - (x - LEFT)), OFF)
        draw_text(d, LEFT, 1350, line2, fit(line2, MONO, 28, 400), DIM)
        return frame
    return render


def beat_end(t, dur):
    frame = Image.new("RGB", (W, H), CARBON)
    ew = W
    eh = round(ew * (END_VIEW[3] - END_VIEW[1]) / (END_VIEW[2] - END_VIEW[0]))
    frame.paste(crop(IMG["presentation"], END_VIEW, (ew, eh), 1.0 + 0.06 * t / dur), (0, 620))
    d = ImageDraw.Draw(frame)
    draw_text(d, LEFT, 285, "TERRAFORGE", fit("TERRAFORGE", BARLOW, 176), OFF)
    sub = "GEOSPATIAL RESOURCE INTELLIGENCE SYSTEM"
    draw_text(d, LEFT, 500, sub, fit(sub, INTER, 30, 500, tracking=3), DIM, tracking=3)
    y = 620 + eh + 44
    draw_text(d, LEFT, y, "UNITY 6 · URP HLSL · BURST · UI TOOLKIT",
              fit("UNITY 6 · URP HLSL · BURST · UI TOOLKIT", MONO, 32, 600), OFF)
    draw_text(d, LEFT, y + 52, "129 EDITMODE TESTS · PASS", font(MONO, 30, 500), YEL)
    credits = [
        "出典：国土地理院 標高タイル",
        "地質：産総研地質調査総合センター 20万分の1日本シームレス地質図V2（加工）",
        "© OpenStreetMap contributors (ODbL)",
    ]
    cy = y + 130
    for c in credits:
        draw_text(d, LEFT, cy, c, fit(c, JP, 24), DIM)
        cy += 36
    return frame


BEATS = [
    (3.5, beat_hero),
    (MODE_DUR * len(MODES), beat_modes),
    (2.6, beat_sector),
    (3.0, beat_profile),
    (1.9, beat_layer("geology", "04 · REAL GEOLOGY", "GSJ SEAMLESS MAP", "GSJ", OFF, False,
                     "1:200,000 · 12 CLASSES", "SUMMIT: BASALT LAVA & PYROCLASTIC ROCKS")),
    (1.9, beat_layer("resource", "05 · SYNTHETIC LAYER", "RESOURCE FIELD", "SIMULATED", ORG, True,
                     "SEED 1337 · fBm 4 OCT", "127,840 VOXELS · NO GEOLOGICAL MEANING")),
    (3.6, beat_end),
]


def main():
    out_mp4 = os.path.join(OUT, "terraforge_reel.mp4")
    cmd = ["ffmpeg", "-y", "-loglevel", "error",
           "-f", "rawvideo", "-pix_fmt", "rgb24", "-s", f"{W}x{H}", "-r", str(FPS), "-i", "-",
           "-vf", "scale=out_color_matrix=bt709:out_range=tv",
           "-c:v", "libx264", "-preset", "slow", "-crf", "18", "-pix_fmt", "yuv420p",
           "-colorspace", "bt709", "-color_primaries", "bt709", "-color_trc", "bt709",
           "-movflags", "+faststart", out_mp4]
    proc = subprocess.Popen(cmd, stdin=subprocess.PIPE)

    n = 0
    prev_last = None
    for bi, (dur, render) in enumerate(BEATS):
        frames = round(dur * FPS)
        for f in range(frames):
            img = render(f / FPS, dur)
            if bi == 0 and f == 0:
                img.save(os.path.join(OUT, "cover.png"))
            if prev_last is not None and f < FADE:
                img = Image.blend(prev_last, img, (f + 1) / (FADE + 1))
            proc.stdin.write(img.tobytes())
            n += 1
        prev_last = render(dur, dur)
    proc.stdin.close()
    proc.wait()
    print(f"frames {n} · {n / FPS:.2f} s · {out_mp4} · ffmpeg exit {proc.returncode}")


if __name__ == "__main__":
    main()
