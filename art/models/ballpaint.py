"""Paints all balls into one picture: <work>/balls/balls_base.npy. Run it before balls.py and pack.py:

    python art/models/ballpaint.py

The game makes the spheres itself. How a point of a ball finds its place in the picture (the ball's own axes as in Unity:
the number looks along +z, its top points along +y; the point is on a ball of radius 1):

    if z < 0:  y = -y, z = -z          (the back is the front, turned by half a turn around x: the second number is upside down)
    u = U - R * x / sqrt(1 + z)
    v = V + R * y / sqrt(1 + z)        (v counts upwards, as Unity does)

U, V and R of each ball are in CELLS, as shares of the picture. Every part of a ball gets the same area of picture, and the
number the finest place. The seam is the circle z = 0, so a sphere needs its corners twice there.

ball() below makes the whole sphere, with its triangles in Unity's order: cross(b - a, c - a) points out of the ball. For
the corner p of a ring with w corners they are (p, p + w + 1, p + w) and (p, p + 1, p + w + 1), in both halves. The other
way round the game would draw only the inside of the far half: digits mirrored, no lamps. src/Pool/PoolBallShape.cs does
the same sums, and tests/Pool/PoolLookTests.cs looks at every triangle.
"""
import math, os, sys

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.environ.get("HB_WORK") or os.path.join(HERE, "..", "work")
CC0 = os.environ.get("HB_CC0") or os.path.join(HERE, "..", "cc0")
SIZE, ROOM, LARGE, SMALL = 2048, 237.0, 226.0, 32.0  # Pixels: the picture, half a cell with its rim, a ball in it, a ball of one colour.

WHITE, IVORY, INK, DOT = "#F4F0E4", "#F2ECDB", "#121215", "#B3151F"
COLOURS = {1: "#EFB310", 2: "#17388F", 3: "#C41A25", 4: "#46257A", 5: "#E8641A", 6: "#0D6237", 7: "#6B1A26", 8: "#111114"}
PLAIN = {"white": WHITE, "english-red": "#BB1826", "english-yellow": "#F0B818", "english-black": "#121214",
         "red": "#A00E19", "yellow": "#EDC01A", "green": "#07573A", "brown": "#693415", "blue": "#1857A6", "pink": "#E88A9F", "black": "#0E0E11", "carom-red": "#B4121C"}
# As shares of the ball's radius: half the stripe, the white disc, a digit's height. Disc and digits are a little larger than
# in tables.json (0.30 and 0.34), so that a headset shows the number from two metres.
STRIPE, DISC, DIGIT = 0.56, 0.345, 0.385
CUBE = 1 / math.sqrt(3)
DOTS = {"cue": (0.115, [(1, 0, 0), (0, 1, 0), (0, 0, 1), (-1, 0, 0), (0, -1, 0), (0, 0, -1)]),  # Six dots of 6.6 mm.
        "carom-white": (0.098, [(x * CUBE, y * CUBE, z * CUBE) for x in (-1, 1) for y in (-1, 1) for z in (-1, 1)])}  # Eight of 6 mm.
DOTS["carom-yellow"] = DOTS["carom-white"]


def cells():
    """Name -> (U, V, R). 18 large ones in rows of 4, 3, 4, 3, 4, which is the closest that 18 circles can lie in a square."""
    names = [str(n) for n in range(1, 16)] + ["cue", "carom-white", "carom-yellow"]
    step, rise, out = (SIZE - 2 * ROOM) / 3, (SIZE - 2 * ROOM) / 4, {}
    for row, count in enumerate((4, 3, 4, 3, 4)):
        for k in range(count):
            out[names[len(out)]] = (ROOM + (k + (0.5 if count == 3 else 0)) * step, SIZE - ROOM - row * rise, LARGE)
    # The rows of three leave room at both ends.
    for i, name in enumerate(PLAIN):
        side, row, third = i // 3 % 2, i // 6, i % 3
        out[name] = (100.0 if side == 0 else SIZE - 100.0, SIZE - ROOM - (1 + 2 * row) * rise + (1 - third) * 104, SMALL)
    return {n: (x / SIZE, y / SIZE, r / SIZE) for n, (x, y, r) in out.items()}


CELLS = cells()


def spot(name, x, y, z):
    """Where a point of a ball of radius 1 lies in the picture (the ball's own axes as in Unity). z decides which half it belongs to."""
    U, V, R = CELLS[name]
    if z < 0:
        y, z = -y, -z
    s = math.sqrt(1 + z)
    return U - R * x / s, V + R * y / s


def ball(name, rings=14, sectors=48):
    """The sphere that the game has to make: corners on a ball of radius 1, where each lies in the picture, and the triangles, all in Unity's axes and order."""
    places, uvs, faces, w = [], [], [], sectors + 1
    for half in (0, 1):
        start = len(places)
        for i in range(rings + 1):
            down = math.pi / 2 * i / rings
            for k in range(w):
                around = 2 * math.pi * k / sectors
                x, y, z = -math.sin(down) * math.cos(around), math.sin(down) * math.sin(around), math.cos(down)
                uvs.append(spot(name, x, y, max(0.0, z)))  # The back takes the places of the front.
                places.append((x, -y, -z) if half else (x, y, z))
        for i in range(rings):
            for k in range(sectors):
                p = start + i * w + k
                faces += [(p, p + w + 1, p + w), (p, p + 1, p + w + 1)]
    return places, uvs, faces


def check_ball():
    """Every triangle that has a size looks out of the ball, and every corner has the colour that belongs to its place."""
    places, uvs, faces = ball("1")
    p, f = np.array(places), np.array(faces)
    a, b, c = p[f[:, 0]], p[f[:, 1]], p[f[:, 2]]
    way = np.cross(b - a, c - a)
    real = np.linalg.norm(way, axis=1) > 1e-9
    assert ((way * a).sum(1)[real] > 0).all(), "a ball is inside out"
    assert all(math.dist(uv, spot("1", *q)) < 1e-9 for q, uv in zip(places, uvs) if abs(q[2]) > 1e-9), "a corner is painted wrongly"
    print(f"a ball: {real.sum()} triangles, all of them seen from outside")


def linear(colour):
    c = np.array([int(colour[i:i + 2], 16) / 255 for i in (1, 3, 5)], np.float32)
    return np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)


FINE = 500  # Pixels of a number for the ball's radius.


def number(n):
    """The digits as they stand on the disc, seen from the front: a picture from -DISC to DISC, 1 = ink. Row 0 is on top."""
    from PIL import Image, ImageDraw
    big, half = 4, int(DISC * FINE * 4)
    words, tall = str(n), DIGIT * FINE * big
    lined, two = n in (6, 9), n > 9
    if lined:
        tall *= 0.90
    font = _font("jost/Jost[wght].ttf", 1000, 680 if two else 620)
    boxes = [font.getbbox(c) for c in words]
    flat = font.getbbox("1")
    high = flat[3] - flat[1]
    # Two digits stand close and a little narrower, as on real balls.
    narrow, gap, across = (0.80 if two else 1.0), 62, 0
    line = Image.new("L", (3000, 1600), 0)
    d = ImageDraw.Draw(line)
    for c, b in zip(words, boxes):
        d.text((200 + across - b[0], 200 - flat[1]), c, fill=255, font=font)
        across += b[2] - b[0] + gap
    across -= gap
    k = tall / high
    pad = 60
    cut = line.crop((200 - pad, 200 - pad, 200 + across + pad, 200 + high + pad))
    cut = cut.resize((round(cut.width * k * narrow), round(cut.height * k)), Image.LANCZOS)
    sheet = Image.new("L", (2 * half, 2 * half), 0)
    up = 0.030 * FINE * big if lined else 0
    sheet.paste(cut, (round(half - cut.width / 2), round(half - cut.height / 2 - up)))
    if lined:
        w, low, thick = across * k * 0.50, half + tall / 2 - up + 0.040 * FINE * big, 0.034 * FINE * big
        ImageDraw.Draw(sheet).rectangle((half - w, low, half + w, low + thick), fill=255)
    return np.asarray(sheet.resize((half // 2, half // 2), Image.LANCZOS)).astype(np.float32) / 255


def paint(name, x, y, z, ink):
    """The colour of points of a ball, linear."""
    out = np.empty(x.shape + (3,), np.float32)
    if name in DOTS:
        out[:] = linear(PLAIN["yellow"] if name == "carom-yellow" else WHITE)
        r, where = DOTS[name]
        for d in where:
            out[(x - d[0]) ** 2 + (y - d[1]) ** 2 + (z - d[2]) ** 2 < r * r] = linear(DOT)
        return out
    n = int(name)
    colour, white = linear(COLOURS[n if n < 9 else n - 8]), linear(IVORY)
    out[:] = colour
    if n > 8:
        out[np.abs(y) > STRIPE] = white
    disc = (x * x + y * y < DISC * DISC) & (z > 0)
    out[disc] = white
    # From the front: right is -x, down is -y.
    size = ink.shape[0]
    i, j = (-x[disc] / DISC + 1) / 2 * size - 0.5, (1 - y[disc] / DISC) / 2 * size - 0.5
    i, j = np.clip(i, 0, size - 1.001), np.clip(j, 0, size - 1.001)
    a, b = i.astype(int), j.astype(int)
    p, q = i - a, j - b
    share = (ink[b, a] * (1 - p) + ink[b, a + 1] * p) * (1 - q) + (ink[b + 1, a] * (1 - p) + ink[b + 1, a + 1] * p) * q
    out[disc] = white * (1 - share[:, None]) + linear(INK) * share[:, None]
    return out


def label():
    """The paper around the chalk: one side of it, 22 mm wide and 20.6 mm high, and the one below. <work>/balls/chalk-*.png"""
    from PIL import Image, ImageDraw, ImageFont
    wide, high, deep, cream, gold = 1100, 1030, (13, 38, 74), (240, 232, 208), (222, 170, 72)
    jost = lambda size, weight: _font("jost/Jost[wght].ttf", size, weight)

    def wave(d, y, colour, thick, tall, long):
        d.line([(x, y + tall * math.sin(2 * math.pi * x / long)) for x in range(-20, wide + 20, 4)], fill=colour, width=thick, joint="curve")

    def star(d, x, y, r, colour):
        d.polygon([(x + (r if k % 2 == 0 else r * 0.40) * math.sin(math.pi * k / 5), y - (r if k % 2 == 0 else r * 0.40) * math.cos(math.pi * k / 5)) for k in range(10)], fill=colour)

    def centred(d, y, words, font, colour):
        b = font.getbbox(words)
        d.text((wide / 2 - (b[0] + b[2]) / 2, y - (b[1] + b[3]) / 2), words, fill=colour, font=font)

    side = Image.new("RGB", (wide, high), deep)
    d = ImageDraw.Draw(side)
    d.rectangle((0, 60, wide, 84), fill=gold)
    d.rectangle((0, high - 84, wide, high - 60), fill=gold)
    centred(d, 235, "BILLIARD", jost(120, 500), cream)
    d.rectangle((0, 340, wide, 640), fill=cream)
    centred(d, 490, "LEVIATHAN", jost(160, 700), deep)
    centred(d, 740, "CHALK", jost(120, 500), cream)
    for x in (170, wide - 170):
        star(d, x, 740, 56, gold)
    for k in range(2):
        wave(d, 855 + 42 * k, (70, 132, 176), 12, 14, 220)
    below = Image.new("RGB", (wide, wide), deep)
    d = ImageDraw.Draw(below)
    d.ellipse((150, 150, wide - 150, wide - 150), outline=gold, width=22)
    star(d, wide / 2, wide / 2, 270, cream)
    side.save(os.path.join(WORK, "balls", "chalk-side.png"))
    below.save(os.path.join(WORK, "balls", "chalk-below.png"))


def _font(name, size, weight):
    from PIL import ImageFont
    font = ImageFont.truetype(os.path.join(CC0, "fonts", *name.split("/")), size)
    font.set_variation_by_axes([weight])
    return font


def main():
    folder, fine = os.path.join(WORK, "balls"), 4
    check_ball()
    os.makedirs(folder, exist_ok=True)
    large = [n for n, c in CELLS.items() if c[2] * SIZE > SMALL + 1]
    px = np.arange(SIZE) + 0.5
    far = np.stack([(px[None, :] - CELLS[n][0] * SIZE) ** 2 + (px[:, None] - CELLS[n][1] * SIZE) ** 2 for n in large])
    nearest = far.argmin(0)
    made = np.zeros((SIZE, SIZE, 3), np.float32)  # Row 0 is the lowest one, as Blender has it.
    for k, name in enumerate(large):
        U, V, R = (v * SIZE for v in CELLS[name])
        ink = number(int(name)) if name.isdigit() else None
        rows, columns = np.where(nearest == k)
        y0, y1, x0, x1 = rows.min(), rows.max() + 1, columns.min(), columns.max() + 1
        at = (np.arange(fine) + 0.5) / fine
        a = ((np.arange(x0, x1)[:, None] + at[None]).reshape(-1) - U) / R
        b = ((np.arange(y0, y1)[:, None] + at[None]).reshape(-1) - V) / R
        a, b = np.meshgrid(a, b)
        # Beyond the ball's edge the picture simply goes on around the ball, so that a blurred look finds the right colours there, too.
        q = np.minimum(a * a + b * b, 1.98)
        s = np.sqrt(2 - q)
        c = paint(name, -a * s, b * s, 1 - q, ink)
        c = c.reshape(y1 - y0, fine, x1 - x0, fine, 3).mean((1, 3))
        mine = nearest[y0:y1, x0:x1] == k
        made[y0:y1, x0:x1][mine] = c[mine]
    for name, colour in PLAIN.items():
        U, V, _ = (v * SIZE for v in CELLS[name])
        made[int(V - 52):int(V + 52), int(max(0, U - 100)):int(min(SIZE, U + 100))] = linear(colour)
    # Half way between two balls, where nobody looks, the colours flow into each other: hard edges there would only cost room.
    soft = made
    for axis in (0, 1):
        soft = sum(np.roll(soft, k, axis) * math.exp(-(k / 4) ** 2 / 2) for k in range(-10, 11)) / sum(math.exp(-(k / 4) ** 2 / 2) for k in range(-10, 11))
    out = np.clip((np.sqrt(far.min(0)) - LARGE - 3) / 6, 0, 1)[..., None]
    for name in PLAIN:
        U, V, _ = (v * SIZE for v in CELLS[name])
        out[int(V - 40):int(V + 40), int(max(0, U - 88)):int(min(SIZE, U + 88))] = 0
    made = made * (1 - out) + soft * out
    np.save(os.path.join(folder, "balls_base.npy"), (np.clip(made, 0, 1) * 65535 + 0.5).astype(np.uint16))
    for kind, v in (("rough", 0.05), ("metal", 0.0)):
        np.save(os.path.join(folder, f"balls_{kind}.npy"), np.full((4, 4, 3), int(v * 65535), np.uint16))
    label()
    print("balls painted: " + ", ".join(CELLS))


if __name__ == "__main__":
    main()
