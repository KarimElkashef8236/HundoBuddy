"""Draws the framed prints of the games room: a submarine that never was, white on blue, and an old chart.

    python art/models/gamesroom_prints.py <where to write prints_base.npy>

Called by gamesroom.py. A script of its own because Blender's Python can't draw letters.
"""
import math, os, sys

import numpy as np
from PIL import Image, ImageDraw, ImageFont

CC0 = os.environ.get("HB_CC0") or os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "cc0")


def smooth_noise(w, h, cells, seed, stretch=1.0):
    rng = np.random.default_rng(seed)
    cx, cy = max(2, int(cells * stretch)), max(2, int(cells * h / w) + 2)
    g = rng.random((cy + 3, cx + 3)).astype(np.float32)
    y, x = np.linspace(0, cy, h, endpoint=False), np.linspace(0, cx, w, endpoint=False)
    iy, ix = y.astype(int), x.astype(int)
    fy, fx = (y - iy)[:, None], (x - ix)[None]
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    return (g[iy][:, ix] * (1 - fx) + g[iy][:, ix + 1] * fx) * (1 - fy) + (g[iy + 1][:, ix] * (1 - fx) + g[iy + 1][:, ix + 1] * fx) * fy


def prints(w=1024, h=512):
    k = 2
    img = Image.new("RGB", (w * k, h * k), (16, 47, 82))
    d = ImageDraw.Draw(img)
    line, thin = (205, 222, 235), (70, 110, 150)
    for x in range(0, 640 * k, 20 * k):
        d.line([(x, 0), (x, h * k)], fill=(24, 60, 98), width=1)
    for y in range(0, h * k, 20 * k):
        d.line([(0, y), (640 * k, y)], fill=(24, 60, 98), width=1)
    font = lambda size: ImageFont.truetype(os.path.join(CC0, "fonts", "barlowcondensed", "BarlowCondensed-SemiBold.ttf"), size * k)
    p = lambda *q: [tuple(v * k for v in a) for a in q]
    # The side view.
    hull = [(60, 200), (75, 168), (110, 146), (170, 134), (420, 134), (500, 146), (560, 172), (590, 200), (560, 228), (500, 254), (420, 266), (170, 266), (110, 254), (75, 232)]
    d.line(p(*hull, hull[0]), fill=line, width=3 * k, joint="curve")
    d.line(p((235, 134), (250, 96), (345, 96), (365, 134)), fill=line, width=3 * k, joint="curve")
    d.line(p((285, 96), (285, 62), (300, 62), (300, 96)), fill=line, width=2 * k)
    for x in (150, 210, 270, 330, 390, 450, 510):
        d.line(p((x, 140 if x < 480 else 150), (x, 262 if x < 480 else 250)), fill=thin, width=2 * k)
    d.line(p((96, 212), (556, 212)), fill=thin, width=2 * k)
    for x in (180, 240, 300, 360, 420):
        d.ellipse([(x - 13) * k, (172 - 13) * k, (x + 13) * k, (172 + 13) * k], outline=line, width=2 * k)
    d.ellipse([522 * k, 178 * k, 566 * k, 222 * k], outline=line, width=2 * k)
    for r in (34, 26):  # The screw.
        d.ellipse([(46 - 5) * k, (200 - r) * k, (46 + 5) * k, (200 + r) * k], outline=line, width=2 * k)
    d.line(p((60, 300), (590, 300)), fill=line, width=k)
    for x in (60, 590):
        d.line(p((x, 292), (x, 308)), fill=line, width=k)
    d.text((325 * k, 314 * k), "54.0", font=font(17), fill=line, anchor="mm")
    # Cross-sections.
    for cx, r, deck in ((130, 58, 8), (300, 66, 0), (470, 52, 12)):
        cy = 410
        d.ellipse([(cx - r) * k, (cy - r) * k, (cx + r) * k, (cy + r) * k], outline=line, width=3 * k)
        d.ellipse([(cx - r + 7) * k, (cy - r + 7) * k, (cx + r - 7) * k, (cy + r - 7) * k], outline=thin, width=k)
        d.line(p((cx - r + 9, cy + deck), (cx + r - 9, cy + deck)), fill=line, width=2 * k)
        d.line(p((cx, cy - r - 8), (cx, cy + r + 8)), fill=thin, width=k)
        d.line(p((cx - r - 8, cy), (cx + r + 8, cy)), fill=thin, width=k)
    d.text((22 * k, 22 * k), "LONG RANGE SUBMERSIBLE", font=font(26), fill=line, anchor="lm")
    d.text((22 * k, 46 * k), "SHEET 3  -  SECTIONS", font=font(16), fill=line, anchor="lm")
    d.rectangle([6 * k, 6 * k, 634 * k, (h - 6) * k], outline=line, width=2 * k)
    # The chart: depth lines on old paper.
    chart = Image.new("RGB", (384, h), (0, 0, 0))
    n = smooth_noise(384, h, 5, 3) + 0.5 * smooth_noise(384, h, 11, 4) + 0.22 * smooth_noise(384, h, 25, 6)
    paper = np.ones((h, 384, 3), np.float32) * np.array([0.80, 0.70, 0.50]) * (0.9 + 0.14 * smooth_noise(384, h, 40, 8))[..., None]
    deep = (n - n.min()) / (n.max() - n.min())
    paper *= 1 - np.clip((deep[..., None] - 0.35) * 1.2, 0, 1) * np.array([0.52, 0.30, 0.10])
    for level in np.arange(0.12, 1.0, 0.075):
        gy, gx = np.gradient(deep)
        near = np.abs(deep - level) / np.maximum(np.hypot(gx, gy), 1e-4)
        paper *= 1 - np.clip(1.25 - near, 0, 1)[..., None] * 0.55
    chart = Image.fromarray((np.clip(paper, 0, 1) * 255).astype(np.uint8)).resize((384 * k, h * k), Image.LANCZOS)
    dc = ImageDraw.Draw(chart)
    ink = (52, 36, 24)
    cx, cy = 300 * k, 410 * k  # A compass rose.
    for i in range(16):
        r = (58 if i % 4 == 0 else 40 if i % 2 == 0 else 26) * k
        a = math.pi * i / 8
        left, right = a - 0.20, a + 0.20
        tip = (cx + r * math.sin(a), cy - r * math.cos(a))
        dc.polygon([(cx, cy), (cx + 11 * k * math.sin(left), cy - 11 * k * math.cos(left)), tip], fill=ink)
        dc.line([(cx, cy), tip, (cx + 11 * k * math.sin(right), cy - 11 * k * math.cos(right)), (cx, cy)], fill=ink, width=k)
    dc.rectangle([9 * k, 9 * k, 375 * k, (h - 9) * k], outline=ink, width=2 * k)
    dc.rectangle([14 * k, 14 * k, 370 * k, (h - 14) * k], outline=ink, width=k)
    dc.text((192 * k, 40 * k), "THE CRATER", font=font(30), fill=ink, anchor="mm")
    img.paste(chart, (640 * k, 0))
    a = np.asarray(img.resize((w, h), Image.LANCZOS)).astype(np.float32) / 255
    a = np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4)
    return a[::-1].astype(np.float32)


np.save(sys.argv[1], (np.clip(prints(), 0, 1) * 65535 + 0.5).astype(np.uint16))
