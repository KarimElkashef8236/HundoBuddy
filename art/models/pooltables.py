"""The six pool tables of the games room and the two lamps that hang over them, in one file.

Every number of the playing surface comes from pooltables.json, a copy of what the pool physics uses, so that a ball
never touches something that isn't there: noses, facings, the slate's edges, leathers, rails, sights, spots and lines.

Built in the table's own axes (x along, y across, z up, origin in the middle of the cloth), then turned by 90 degrees for
the room: the table's x is the room's +y, its y the room's -x. Nodes: a root for each table with the key as its name; under
it Bed (cloth on the slate), HalfA and HalfB (one shape, turned round), legs and nets (one shape each), Tray (the shelf for
the potted balls, only at the foot), Marks_<key>_<game> and Shade_<key> (its shadow on the floor). Lamp3 and LampLong are
roots of their own, with the cloth's middle as their origin; under each of them <lamp>_Rose has its origin in the ceiling's
plane, so that it can be put where the ceiling is for a table of another height.

Wood, leather and metal: Wood026, Leather026, Metal009 and Metal048B from ambientcg.com (CC0). The cloths are made here.

    blender -b ... -P pooltables.py -- [shape|quick|keep] [only=pool_8ft+snooker_12ft] [see=stand+foot]

keep: takes the light of the tables and lamps from the last run. Only for work on what has a picture of its own: the shelves.
keep=pool_9ft+carom_10ft does so for these tables only, and works out that of the others.
"""
import json, math, os, sys
PLACE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, os.path.join(PLACE, "..", "kit"))
from hbkit import *
import hbkit
from hbhall import *
import hbhall
import numpy as np

T = json.load(open(os.path.join(PLACE, "pooltables.json"), encoding="utf8"))
RACKS, T = T["racks"], T["tables"]
ONLY = next((a[5:].split("+") for a in ARGS if a.startswith("only=")), list(T))
KEEP = list(T) if "keep" in ARGS else next((a[5:].split("+") for a in ARGS if a.startswith("keep=")), [])
WARM = (1.0, 0.86, 0.68)
CURVE = 0.72                        # The same as for the room: an eye that is used to a dim room sees more of the dark parts.
CEILING = 2.805                     # Of the games room, over the middle of the table: measured in gamesroom.hba.
LAMP = 1.05                         # Lowest edge over the cloth.
TURN = Matrix.Rotation(math.pi / 2, 4, "Z")
NAME = "pooltables"

scene = reset()
folder = os.path.join(hbkit.WORK, NAME)
os.makedirs(folder, exist_ok=True)


# ---------- Stuff ----------

def screen(v):
    return 12.92 * v if v <= 0.0031308 else 1.055 * v ** (1 / 2.4) - 0.055


def stuff(name, of, seen, share=(1, 1, 1), metres=1.0, grain="u", stretch=1.0, rough=0.5, mirrors=0.04, rim=0.2,
    sharpest=7.0, hollows=0.6, **more):
    """A look that uses the pictures of a set with a colour of its own (share, linear). seen: what it comes to, for the
    light in Blender.

    Metal is none in Blender: that scatters nothing and would get a black picture of light, but in the game it scatters a
    fifth of its colour."""
    m = Mat(name, tuple(seen), rough=rough, dirt=0, grain=0)
    m.metres, m.grain, m.stretch, m.seen = metres, grain, stretch, tuple(seen)
    LOOKS[name] = {"kind": 0, "set": of, "color": [screen(c) for c in share] + [1.0], "mirrors": mirrors, "rim": rim,
        "sharpest": sharpest,
        "hollows": hollows, **more}
    return m


def picture(name, kind, a):
    """A picture of a set that is made here."""
    a = np.asarray(a, np.float32)
    a = a[..., None].repeat(3, 2) if a.ndim == 2 else a
    np.save(os.path.join(folder, f"{name}_{kind}.npy"), (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))


def soft(size, wide, seed, tall=None):
    """Noise without a seam: 0 on average, 1 wide. wide, tall: how large its patches are, in pixels."""
    a = np.fft.fft2(np.random.default_rng(seed).normal(size=(size, size)))
    f = np.fft.fftfreq(size)
    a = np.fft.ifft2(a * np.exp(-2 * (np.pi * f[None] * wide) ** 2 - 2 * (np.pi * f[:, None] * (tall or wide)) ** 2)).real
    return ((a - a.mean()) / a.std()).astype(np.float32)


def worsted(size=256, threads=84):
    """Pool cloth: a fine twill, each thread over two and under two. Painted light has no direction, so its relief is drawn."""
    big = size * 4
    y, x = (np.mgrid[0:big, 0:big].astype(np.float32) + 0.5) * threads / big
    ix, iy = np.floor(x).astype(int), np.floor(y).astype(int)
    fx, fy = x - ix - 0.5, y - iy - 0.5
    over = ((ix + iy) % 4) < 2      # Which of the two lies on top here.
    rng = np.random.default_rng(3)
    along = np.where(over, fy, fx)
    across = np.where(over, fx, fy)
    round_ = np.sqrt(np.clip(1 - (across * 1.75) ** 2, 0.0, 1)) * (0.80 + 0.20 * np.cos(along * np.pi * 0.9))
    tone = np.where(over, rng.normal(size=threads)[ix % threads], rng.normal(size=threads)[iy % threads]) * 0.018
    lit = 0.50 + 0.50 * round_ - 0.10 * np.where(over, across, across * 0.5) + tone
    a = lit.reshape(size, 4, size, 4).mean((1, 3))
    a += 0.030 * soft(size, 0.8, 1, 2.2) + 0.030 * soft(size, 2.2, 2, 0.8) + 0.018 * soft(size, 1.2, 5)
    a = np.clip(a / a.mean(), 0.4, 1.5)
    return 0.62 * a


def napped(size=256):
    """Snooker cloth: brushed wool, hardly any weave, fine fibres that lie along the table."""
    a = 0.55 * soft(size, 0.7, 21, 0.7) + 0.75 * soft(size, 3.2, 22, 0.8) + 0.45 * soft(size, 7.0, 23,
        1.4) + 0.30 * soft(size, 1.6, 24)
    y, x = np.mgrid[0:size, 0:size] * 2 * np.pi / size
    weave = np.sin(48 * x) * np.sin(48 * y)
    return 0.55 * np.clip(1 + 0.050 * a + 0.022 * weave, 0.6, 1.4)


# Lacquer is even: blotches in how sharply it mirrors look like dust. Only fine streaks along the grain are left of them.
TILES["wood"] = {"from": "Wood026", "size": 512, "crop": 0.62, "mix": 0.10, "bright": 0.30, "even": 0.7, "contrast": 1.05,
    "rough": [0.27, 0.33], "rough_fine": 10, "pores": [2600, 0.42], "bumps": 0}
TILES["hide"] = {"from": "Leather026", "size": 256, "crop": 0.5, "mix": 0.1, "grey": 1.0, "bright": 0.30, "even": 1.0,
    "contrast": 0.35,
    "rough": [0.40, 0.56], "bumps": 0.9}
# The room is dark, and in the game metal scatters only a fifth of its colour. Polished plates would be black in it, so a
# part of them counts as not metal: that part stands for all the fine scratches which catch the lamp from every side.
TILES["brass"] = {"from": "Metal048B", "size": 256, "crop": 0.7, "mix": 0.1, "even": 1.0, "contrast": 0.35, "bright": 0.62,
    "tint": (0.98, 0.86, 0.72), "rough": [0.20, 0.30], "metal": 0.72, "bumps": 0}
TILES["satin"] = {"from": "Metal009", "size": 256, "crop": 0.6, "mix": 0.1, "grey": 1.0, "even": 1.0, "bright": 0.62,
    "contrast": 0.55,
    "rough": [0.28, 0.38], "metal": 0.62, "bumps": 0}
picture("worsted", "base", worsted())
picture("worsted", "rough", np.full((8, 8), 1.0))
picture("worsted", "metal", np.zeros((8, 8)))
picture("baize", "base", napped())
picture("baize", "rough", np.full((8, 8), 1.0))
picture("baize", "metal", np.zeros((8, 8)))

CLOTH = dict(metres=0.052, mirrors=0.0, rim=0.2, shrink_data=1, hollows=0, quality=86)


def cloth(name, color):
    return stuff(name, "worsted", color, [c / 0.62 for c in color], rough=1.0, **CLOTH)


blue, teal = cloth("clothblue", (0.013, 0.180, 0.420)), cloth("clothteal", (0.008, 0.165, 0.180))
royal, deep = cloth("clothroyal", (0.018, 0.062, 0.330)), cloth("clothdeep", (0.010, 0.105, 0.315))
baize = stuff("baize", "baize", (0.012, 0.185, 0.045), [c / 0.55 for c in (0.012, 0.185, 0.045)], metres=0.070, rough=1.0,
    mirrors=0.0,
    shrink_data=1, hollows=0, quality=86)
WOOD = dict(metres=0.26, stretch=0.8, rough=0.3, mirrors=0.14, rim=0.42, sharpest=7.5, shrink_data=2, quality=86)
mahogany = stuff("mahogany", "wood", (0.104, 0.033, 0.013), (0.27, 0.185, 0.135), **WOOD)
walnut = stuff("walnut", "wood", (0.070, 0.038, 0.020), (0.185, 0.185, 0.185), **WOOD)
espresso = stuff("espresso", "wood", (0.062, 0.030, 0.017), (0.17, 0.158, 0.155), **WOOD)
lacquer = plain("lacquer", (0.012, 0.012, 0.013), rough=0.10, mirrors=0.25, rim=0.55, sharpest=6.5)
graphite = plain("graphite", (0.090, 0.104, 0.126), rough=0.32, mirrors=0.12, rim=0.45, sharpest=7)
black = plain("rubber", (0.014, 0.014, 0.015), rough=0.55, mirrors=0.05, rim=0.35)
hide = stuff("hide", "hide", (0.020, 0.019, 0.018), (0.085, 0.080, 0.075), metres=0.06, rough=0.5, mirrors=0.06, rim=0.35,
    sharpest=6.5,
    shrink_data=1, quality=82)
tan = stuff("tan", "hide", (0.085, 0.036, 0.016), (0.30, 0.135, 0.062), metres=0.06, rough=0.5, mirrors=0.06, rim=0.35,
    sharpest=6.5,
    shrink_data=1, quality=82)
brass = stuff("brass", "brass", (0.72, 0.50, 0.22), metres=0.30, rough=0.25, rim=0.2, sharpest=7.5, shrink_data=2, quality=82)
satin = stuff("satin", "satin", (0.50, 0.50, 0.51), metres=0.22, rough=0.3, rim=0.2, sharpest=7, shrink_data=2, quality=82)
dark = plain("dark", (0.012, 0.010, 0.009), rough=0.9, mirrors=0.0)
pearl = plain("pearl", (0.62, 0.60, 0.53), rough=0.16, mirrors=0.16, rim=0.4, sharpest=8)
string = plain("string", (0.42, 0.37, 0.26), rough=0.8, mirrors=0.02)
stitch = stuff("stitch", "stitch", (0.085, 0.036, 0.016), rough=0.5, mirrors=0.04, rim=0.3, sharpest=6, shrink_data=1,
    quality=90)


def sewn(tall=32, long=128, one=0.0060):
    """A seam in leather, 3 mm high and 12 mm long: a groove with two stitches of waxed thread in it."""
    y, x = np.mgrid[0:tall, 0:long] + 0.5
    v, u = (y / tall - 0.5) * 0.003, (x / long * 0.012) % one - one / 2
    away = np.hypot(np.maximum(np.abs(u) - 0.0016, 0), v - 0.06 * u)
    thread = np.clip((0.00052 - away) / 0.00012, 0, 1)[..., None]
    round_ = np.sqrt(np.clip(1 - (away / 0.00055) ** 2, 0, 1))[..., None]
    groove = 1 - 0.55 * np.exp(-(v / 0.00055) ** 2) - 0.35 * np.exp(-((np.abs(u) - 0.0024) ** 2 + v ** 2) / 0.0004 ** 2)
    skin = np.array((0.085, 0.036, 0.016)) * (groove * (1 + 0.05 * soft(long, 1.5, 31)[:tall]))[..., None]
    picture("stitch", "base", skin * (1 - thread) + np.array((0.30, 0.215, 0.115)) * (0.45 + 0.55 * round_) * thread)
    picture("stitch", "rough", np.full((8, 8), 0.55))
    picture("stitch", "metal", np.zeros((8, 8)))


sewn()
white = plain("enamel", (0.72, 0.70, 0.64), rough=0.35, mirrors=0.05)
spot = plain("spot", (0.016, 0.014, 0.012), rough=0.8, mirrors=0.0)
green = plain("greenenamel", (0.006, 0.040, 0.022), rough=0.14, mirrors=0.20, rim=0.5, sharpest=8)
# Large and flat: a sharp mirror would show rags.
sheet = plain("greensheet", (0.013, 0.085, 0.046), rough=0.42, mirrors=0.08, rim=0.35, sharpest=5)


def shining(name, fade):
    """Milk glass that shines by itself. fade: how brightly, from below (0) to the top (1)."""
    m = stuff(name, name, (0.8, 0.78, 0.7), rough=0.4, mirrors=0.04, hollows=0, shrink_data=1, shrink_glow=1, quality=90)
    ramp = np.array([fade((k + 0.5) / 32) for k in range(32)], np.float32)[:, None, None].repeat(8, 1)
    picture(name, "base", np.array((0.8, 0.78, 0.7), np.float32) * np.ones((32, 8, 1), np.float32))
    picture(name, "rough", np.full((32, 8), 0.4))
    picture(name, "metal", np.zeros((32, 8)))
    picture(name, "glow", ramp * np.array((1.0, 0.86, 0.62), np.float32))
    m.bsdf.inputs["Emission Color"].default_value = (1.0, 0.86, 0.62, 1)
    m.bsdf.inputs["Emission Strength"].default_value = 0.0
    return m


bulb = shining("bulb", lambda v: 1.0 - 0.80 * max(0.0, min(1.0, (v - 0.45) / 0.5)) ** 1.2)
milk = shining("milk", lambda v: 1.0)


# ---------- Lines on the cloth ----------

LINE = 0.0025                       # How wide they are. The strip that carries one is a quarter of the cloth's picture wide.


def drawn(name, on, weave, x, shift=0.0):
    """A line painted on the cloth `on`: a strip of that same cloth with the line in it. As a bare strip of its own width it
    would be finer than a pixel from most places, and break into dashes that crawl. In a picture it fades instead, because
    pictures have smaller sizes.

    weave: the cloth's picture. x: where the line across the table lies, so that the threads run on from the cloth into the
    strip."""
    size, metres = weave.shape[0], on.metres
    wide = size // 4
    first = math.floor(((x / metres + shift) % 1.0) * size - wide / 2)
    middle = ((x / metres + shift) % 1.0) * size - first  # Of the line in the strip, in pixels.
    part = np.take(weave, np.arange(first, first + wide), axis=1, mode="wrap")
    away = np.abs(np.arange(wide) + 0.5 - middle) * metres / size
    share = np.clip((LINE / 2 + 0.0004 - away) / 0.0008, 0, 1)
    share = (share * share * (3 - 2 * share))[None, :, None]
    threads = (part / weave.mean())[..., None]
    a = np.array(on.seen, np.float32) * threads * (1 - share) + np.array((0.55, 0.55, 0.49),
        np.float32) * (1 + 0.55 * (threads - 1)) * share
    m = stuff(name, name, (0.3, 0.3, 0.3), rough=1.0, mirrors=0.0, hollows=0, shrink_data=1, quality=92)
    picture(name, "base", a)
    picture(name, "rough", np.full((8, 8), 1.0))
    picture(name, "metal", np.zeros((8, 8)))
    m.strip, m.metres, m.middle = wide / size * metres, metres, middle / wide
    return m


def own(o, place):
    """Coordinates of the repeating picture that map_tiles can't know. place(polygon, vertex): in pictures, along it and up,
    or None. See taken()."""
    layer = o.data.uv_layers.get("own") or o.data.uv_layers.new(name="own", do_init=False)
    for p in o.data.polygons:
        for k in p.loop_indices:
            at = place(p, o.data.loops[k].vertex_index)
            if at:
                layer.uv[k].vector = (at[0] + 1000, at[1])
    return o


def taken(objs):
    """Puts what own() wrote into the coordinates of the repeating pictures, over what map_tiles laid."""
    for o in objs:
        if "own" in o.data.uv_layers:
            mine, tile = (np.empty(len(o.data.loops) * 2, np.float32) for _ in range(2))
            o.data.uv_layers["own"].uv.foreach_get("vector", mine)
            o.data.uv_layers["tile"].uv.foreach_get("vector", tile)
            mine = mine.reshape(-1, 2)
            tile = np.where(mine[:, :1] > 500, mine - np.array((1000, 0), np.float32), tile.reshape(-1, 2))
            o.data.uv_layers["tile"].uv.foreach_set("vector", tile.reshape(-1))
            o.data.uv_layers.remove(o.data.uv_layers["own"])
            o.data.uv_layers.active = o.data.uv_layers["tile"]


def across(key):
    return T[key]["lines"]["baulk_line"]["x"] if "baulk_line" in T[key].get("lines", {}) else T[key]["spots"]["head"][0]


WEAVE, NAP = worsted(), napped()
# So that one picture of the line serves both.
SHIFTS = {"snooker_9ft": (across("snooker_12ft") - across("snooker_9ft")) / baize.metres % 1.0}
LINES = {on.name: drawn("line" + on.name, on, weave, across(key)) for on, weave,
    key in ((blue, WEAVE, "pool_9ft"), (teal, WEAVE, "pool_8ft"),
    (royal, WEAVE, "english_7ft"), (baize, NAP, "snooker_12ft"))}


# ---------- Outlines, seen from above ----------

def arc(c, r, a0, a1, step=7.5):
    n = max(1, int(math.ceil(abs(a1 - a0) / step - 1e-6)))
    return [(c[0] + r * math.cos(math.radians(a0 + (a1 - a0) * i / n)),
        c[1] + r * math.sin(math.radians(a0 + (a1 - a0) * i / n))) for i in range(n + 1)]


def tag(points, kind):
    return [(*p[:2], kind) for p in points]


def flip(outline):
    """The mirror image over the table's long middle line, still counter-clockwise."""
    n = len(outline)
    return [(outline[n - 1 - j][0], -outline[n - 1 - j][1], outline[(n - 2 - j) % n][2]) for j in range(n)]


def filleted(outline, radii, segments=3):
    """Rounds single corners of an outline. radii: {number of the point: radius}."""
    out, n = [], len(outline)
    for i, (x, y, kind) in enumerate(outline):
        r = radii.get(i, 0) if isinstance(radii, dict) else radii
        if r <= 0:
            out.append((x, y, kind))
            continue
        a, b = outline[i - 1][:2], outline[(i + 1) % n][:2]
        bent = round_profile([a, (x, y), b], r, segments, closed=False)[1:-1]
        out += tag(bent, kind)
    return out


def inward(points, insets, closed=True):
    """Moves each edge of an outline to its left by its own distance. insets[i]: of the edge from point i to the next."""
    n, out = len(points), []

    def edge(k):
        u = (Vector(points[(k + 1) % n][:2]) - Vector(points[k % n][:2])).normalized()
        return Vector((-u.y, u.x)), insets[k % n]

    for i in range(n):
        b = Vector(points[i][:2])
        if not closed and i in (0, n - 1):
            m, d = edge(0 if i == 0 else n - 2)
            out.append(b + m * d)
            continue
        (m0, d0), (m1, d1) = edge(i - 1), edge(i)
        det = m0.x * m1.y - m0.y * m1.x
        if abs(det) < 0.02:
            out.append(b + (m0 + m1).normalized() * ((d0 + d1) / 2))
        else:
            out.append(b + Vector(((d0 * m1.y - d1 * m0.y) / det, (m0.x * d1 - m1.x * d0) / det)))
    return unfolded(points, out, closed)


def unfolded(points, moved, closed):
    """A round corner that is moved further in than its radius turns inside out. It becomes a sharp one instead: its points
    meet in one place."""
    n, now, gone = len(points), list(moved), set()
    edges = range(n if closed else n - 1)
    way = [Vector(points[(k + 1) % n][:2]) - Vector(points[k][:2]) for k in range(n)]
    for _ in range(n):
        back = {k for k in edges if k not in gone and (now[(k + 1) % n] - now[k]).dot(way[k]) < -1e-12}
        if not back or len(gone | back) > len(edges) - 3:
            break
        gone |= back
        for first in [k for k in gone if (k - 1) % n not in gone]:
            last = first
            while (last + 1) % n in gone:
                last += 1
            if not closed and (first == 0 or last >= n - 2):
                continue
            # The edges before and after.
            a, u, b, v = moved[(first - 1) % n], way[first - 1], moved[(last + 2) % n], way[(last + 1) % n]
            det = u.x * v.y - u.y * v.x
            flat_ = abs(det) < 1e-3 * u.length * v.length
            at = (moved[first] + moved[(last + 1) % n]) / 2 if flat_ else a + u * (((b.x - a.x) * v.y - (b.y - a.y) * v.x) / det)
            for k in range(first, last + 2):
                now[k % n] = at.copy()
    return now


def solid(name, outline, rings, mat, top=True, bottom=False, keep=None, smooth=40):
    """A body with this outline [(x, y, kind)], counter-clockwise; kind: of the edge that begins there.

    rings: [(z, {kind: how far in})] from below to the top. keep: {kind: z}: walls below that are out of sight and left away."""
    kinds, n, verts, faces = [p[2] for p in outline], len(outline), [], []
    for z, how in rings:
        verts += [(p.x, p.y, z) for p in inward(outline, [how.get(k, 0.0) for k in kinds])]
    for r in range(len(rings) - 1):
        middle = (rings[r][0] + rings[r + 1][0]) / 2
        faces += [(r * n + i, r * n + (i + 1) % n, (r + 1) * n + (i + 1) % n,
            (r + 1) * n + i) for i in range(n) if (keep or {}).get(kinds[i], -9) <= middle]
    if top:
        faces.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    if bottom:
        faces.append(tuple(reversed(range(n))))
    return clean(from_mesh(name, verts, faces, mat, smooth=None), smooth)


def far(points):
    """How far along a line each of its points lies."""
    return [0.0] + list(np.cumsum([math.dist(a, b) for a, b in zip(points, points[1:])]))


def roomy(points, least):
    """far(), but no step is shorter than least: a face narrower than a pixel of light would take the light of its neighbour."""
    return [0.0] + list(np.cumsum([max(least, math.dist(a, b)) for a, b in zip(points, points[1:])]))


def as_strip(o, place):
    """The light on a bent band lies as one straight strip (see unwrap_light). place(polygon, vertex): along it and across
    it in metres, or None."""
    layer = o.data.uv_layers.new(name="strip", do_init=False)
    for p in o.data.polygons:
        for k in p.loop_indices:
            at = place(p, o.data.loops[k].vertex_index)
            if at:
                layer.uv[k].vector = (1 + at[0], 1 + at[1])
    return o


def beside(path, d, closed=False, ends=None):
    """The path, moved to its left by d. ends: see band()."""
    row = inward(path, [d] * len(path), closed)
    for (axis, value), end, near in zip(ends or (), (0, -1), (1, -2)):
        row[end] = row[near] + (row[end] - row[near]) * ((value - row[near][axis]) / (row[end][axis] - row[near][axis]))
    return row


def band(name, path, profile, mat, closed=False, lids=False, smooth=40, ends=None):
    """A profile [(how far in, z)], from below to the top on the outer side, along a path that has the inner side on its left.

    ends: two lines ((axis, value), (axis, value)) on which it is cut off, instead of square to the path."""
    n, m, verts, faces = len(path), len(profile), [], []
    for d, z in profile:
        verts += [(p.x, p.y, z) for p in beside(path, d, closed, ends)]
    for k in range(m - 1):
        faces += [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n,
            (k + 1) * n + i) for i in range(n if closed else n - 1)]
    walls = len(faces)
    if lids:
        faces += [tuple(k * n for k in range(m)), tuple(k * n + n - 1 for k in reversed(range(m)))]
    o = from_mesh(name, verts, faces, mat, smooth=None)
    for lid, (end, near) in zip(list(o.data.polygons)[walls:], ((0, 1), (-1, -2))):
        if lid.normal.xy.dot(Vector(path[end][:2]) - Vector(path[near][:2])) < 0:
            lid.flip()
    along, down = far([p[:2] for p in path] + [path[0][:2]]), far(profile)
    last = lambda p, v: closed and v % n == 0 and any(o.data.loops[k].vertex_index % n == n - 1 for k in p.loop_indices)
    as_strip(o, lambda p, v: (along[n] if last(p, v) else along[v % n], down[v // n]) if p.index < walls else None)
    return clean(o, smooth)


def loft(name, rows, mat, bottom=True, smooth=40, open_side=False, bent=False):
    """Skin over outlines that all have as many points, [(z, points)] from below to the top. open_side: without the wall
    between last and first point.

    bent: its wood runs round the corners, as veneer does, instead of being cut from the block."""
    n = len(rows[0][1])
    verts = [(*p[:2], z) for z, points in rows for p in points]
    faces = [(k * n + i, k * n + (i + 1) % n, (k + 1) * n + (i + 1) % n,
        (k + 1) * n + i) for k in range(len(rows) - 1) for i in range(n - (1 if open_side else 0))]
    if bottom:
        faces.append(tuple(reversed(range(n))))
    o = from_mesh(name, verts, faces, mat, smooth=None)
    if bent:
        round_, up = far([p[:2] for p in rows[-1][1]]), far([(z, points[0][1]) for z, points in rows])
        own(o, lambda p, v: (round_[v % n] / mat.metres * mat.stretch,
            up[v // n] / mat.metres) if len(p.vertices) == 4 else None)
    return clean(o, smooth)


def half_box(x, y, r, step=11.25):
    """The half x > 0 of a rectangle with round corners."""
    return [(0.0, -y)] + arc((x - r, -y + r), r, -90, 0, step) + arc((x - r, y - r), r, 0, 90, step) + [(0.0, y)]


def clean(o, smooth=40):
    """Without corners that lie on each other and faces without any size."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=2e-6)
    bmesh.ops.dissolve_degenerate(bm, edges=bm.edges, dist=2e-6)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    bm.to_mesh(o.data)
    bm.free()
    return shade(o, smooth)


def two_sided(name, quads, mat):
    """Thin straps and strings: each four corners as a face on both sides."""
    verts, faces = [], []
    for q in quads:
        k = len(verts)
        verts += list(q) + list(q)
        faces += [(k, k + 1, k + 2, k + 3), (k + 7, k + 6, k + 5, k + 4)]
    return from_mesh(name, verts, faces, mat, smooth=50)


# ---------- One table ----------

TUCKED = 0.030                      # So far from each facing the cloth hangs less and less into the pocket.


def later(o, heights):
    """The heights that the corners of a shape get after its light was laid out: see settle(). So a small change of its shape
    leaves the light of all others where it was."""
    o.data.attributes.new("height", "FLOAT", "POINT").data.foreach_set("value", heights)
    return o


def settle(o):
    if "height" in o.data.attributes:
        now = np.empty(len(o.data.vertices), np.float32)
        o.data.attributes["height"].data.foreach_get("value", now)
        for v, z in zip(o.data.vertices, now):
            v.co.z = z
        o.data.attributes.remove(o.data.attributes["height"])
        o.data.update()


class Table:
    def __init__(self, key, mats, style):
        self.key, self.t, self.mats, self.style = key, T[key], mats, style
        t = self.t
        self.hx, self.hy = t["length"] / 2, t["width"] / 2
        self.b, self.w = t["cushion"]["depth_nose_to_back"], t["rail"]["width_from_nose"]
        self.top, self.r, self.floor = t["rail"]["top_z"], t["rail"]["outer_corner_radius"], t["floor_z"]
        self.fine = 0.00155 * t["length"]  # A little more than one pixel of light: see roomy().
        self.pocket = {p["id"]: p for p in t["pockets"]}
        self.groups = {}
        self.marks = {}

    def put(self, group, o, grain=None, lit=1.0):
        if o.matrix_basis != Matrix.Identity(4):
            bake_place(o)
        o["lit"] = lit
        if grain:
            o["grain"] = grain
        self.groups.setdefault(group, []).append(o)
        return o

    def both(self, group, make, outline, **more):
        """The same on both long sides."""
        return [self.put(group, make(o), **more) for o in (outline, flip(outline))]

    # The bed: cloth on slate, flat between the noses, on under the cushions, round and down at the pockets.
    def lip(self, p):
        """Where the cloth begins to fall, on under both cushions; with the way into the hole at each point."""
        far = self.b + 0.002
        out = lambda q: max(abs(q[0]) - self.hx, abs(q[1]) - self.hy)
        path = []

        def add(at, way):
            if not path or (Vector(at) - path[-1][0]).length > 1e-6:
                path.append((Vector(at), Vector(way).normalized()))

        def on_arc(q, a):
            at = Vector((q["c"][0] + q["r"] * math.cos(math.radians(a)), q["c"][1] + q["r"] * math.sin(math.radians(a))))
            return at, Vector(q["c"]) - at

        def beyond(q, a, way):  # On along the circle to the end of the cushion.
            extra, step = [], 7.5 * way
            for _ in range(20):
                if out(on_arc(q, a + step)[0]) >= far:
                    low, high = 0.0, step
                    for _ in range(40):
                        half = (low + high) / 2
                        low, high = (low, half) if out(on_arc(q, a + half)[0]) >= far else (half, high)
                    return extra + [on_arc(q, a + high)]
                a += step
                extra.append(on_arc(q, a))
            raise SystemExit("the slate's cut never meets the cushion's back")

        fall = p["fall_line"]
        first, last = fall[0], fall[-1]
        hole = Vector(p["fall"]["c"])

        def on_line(a, b):  # From a over b to the end of the cushion.
            a, b = Vector(a), Vector(b)
            d = (b - a).normalized()
            side = Vector((-d.y, d.x))
            side = side if side.dot(hole - b) > 0 else -side
            s = next(k * 1e-5 for k in range(20000) if out(b + d * k * 1e-5) >= far)
            return b + d * s, side

        if first["t"] == "arc":
            for q in reversed(beyond(first, first["a0"], -1 if first["a1"] > first["a0"] else 1)):
                add(*q)
        else:
            add(*on_line(first["b"], first["a"]))
        for q in fall:
            if q["t"] == "arc":
                n = max(1, int(math.ceil(abs(q["a1"] - q["a0"]) / 7.5)))
                for i in range(n + 1):
                    add(*on_arc(q, q["a0"] + (q["a1"] - q["a0"]) * i / n))
            else:
                a, b = Vector(q["a"]), Vector(q["b"])
                d = (b - a).normalized()
                side = Vector((-d.y, d.x))
                side = side if side.dot(hole - b) > 0 else -side
                add(a, side)
                add(b, side)
        if last["t"] == "arc":
            for q in beyond(last, last["a1"], 1 if last["a1"] > last["a0"] else -1):
                add(*q)
        else:
            add(*on_line(last["a"], last["b"]))
        turn = [math.atan2(q[0].y, q[0].x) for q in (path[0], path[-1])]
        if (turn[1] - turn[0] + math.pi) % (2 * math.pi) - math.pi < 0:
            path.reverse()
        return path

    def bed(self):
        edge, mat = self.b + 0.002, self.mats["cloth"]
        if not self.pocket:
            a, b = self.hx + edge, self.hy + edge
            self.put("Bed", from_mesh("bed", [(-a, -b, 0), (a, -b, 0), (a, b, 0), (-a, b, 0)], [(0, 1, 2, 3)], mat),
                grain="x", lit=2.0)
            return
        verts, faces, ring, spot, tucked = [], [], [], [], []
        for p in sorted(self.t["pockets"], key=lambda p: math.atan2(p["reference"][1], p["reference"][0])):
            path, drop = self.lip(p), p["drop_radius"]
            steps = 4
            rows = [(drop * math.sin(math.pi / 2 * k / steps),
                -drop * (1 - math.cos(math.pi / 2 * k / steps))) for k in range(steps + 1)]
            rows.append((drop, -max(self.t["slate_thickness"], drop + 0.012)))
            base, n = len(verts), len(path)
            along, down = far([at for at, _ in path]), far(rows)
            hangs = [1.0 - 0.72 * (1.0 - min(1.0, min(u, along[-1] - u) / TUCKED)) ** 2 for u in along]
            for (off, z), v in zip(rows, down):
                verts += [(*(at + way * off), z) for at, way in path]
                spot += [(u, v) for u in along]
                tucked += [z * h for h in hangs]
            for k in range(len(rows) - 1):
                faces += [(base + k * n + j, base + (k + 1) * n + j, base + (k + 1) * n + j + 1,
                    base + k * n + j + 1) for j in range(n - 1)]
            ring += range(base, base + n)
            # Dark from the slate's lower edge to the frame's lower face, or one looks in between the two.
            if "under" in self.style:
                pick = [*range(0, n, 2)] + ([n - 1] if n % 2 == 0 else [])
                some, m = [path[j] for j in pick], len(pick)
                low = [(*(at + way * (drop + 0.0004)), z) for z in (rows[-1][1] + 0.0010, self.style["under"]) for at,
                    way in some]
                o = from_mesh("ring", low, [(j, m + j, m + j + 1, j + 1) for j in range(m - 1)], self.mats["dark"])
                self.put("Bed", later(o, [rows[-1][1] * hangs[j] + 0.0010 for j in pick] + [self.style["under"]] * m), lit=0.2)
        faces.append(tuple(ring))
        o = as_strip(from_mesh("bed", verts, faces, mat, smooth=60), lambda p, v: spot[v] if len(p.vertices) == 4 else None)
        o["shift"] = (SHIFTS.get(self.key, 0.0), 0.0)
        # It is drawn over the slate's edge and tucked in at the facings: there less of it hangs down.
        self.put("Bed", later(o, tucked) if "under" in self.style else o, grain="x", lit=2.0)

    # Cushions
    def sides(self):
        """The cushion's section in two lists of (depth, height): from the back over the top to the nose, and on to the
        bottom."""
        prof = [tuple(q) for q in self.t["cushion"]["profile_d_z"]]
        k = min(range(len(prof)), key=lambda i: (prof[i][0], -prof[i][1]))
        upper, lower = prof[:k + 1], prof[k:]
        b, z = upper[0]
        slope = (upper[1][1] - z) / (upper[1][0] - b)
        # Down into the feather groove.
        roll = [(b, z - 0.0016), (b - 0.0003, z - 0.0007), (b - 0.0011, z - 0.0002), (b - 0.0024, z - 0.0024 * slope)]
        return roll + upper[1:], lower + [(b, 0.0)]

    def unroll(self, o, at, along):
        """The light on a cushion lies as one strip from the wood over the nose to the bottom: a part of its own would be
        finer than a pixel for the nose."""
        prof = [np.array(q) for q in self.sides()[0] + self.sides()[1][1:]]
        steps = roomy(prof, self.fine)
        along, at = Vector(along), Vector(at)
        out = Vector((along.y, -along.x))
        layer = o.data.uv_layers.new(name="strip", do_init=False)

        def place(v):
            q, best = np.array([(v.xy - at).dot(out), v.z]), (9.0, 0.0)
            for a, b, s, e in zip(prof, prof[1:], steps, steps[1:]):
                f = min(1.0, max(0.0, float((q - a) @ (b - a) / max(1e-12, (b - a) @ (b - a)))))
                best = min(best, (float(np.linalg.norm(a + (b - a) * f - q)), s + f * (e - s)))
            return 3 + (v.xy - at).dot(along), 1 + best[1]

        for loop in o.data.loops:
            layer.uv[loop.index].vector = place(o.data.vertices[loop.vertex_index].co)
        return o

    def pointed(self, c):
        """A cushion of the American kind: straight, its ends cut at a slant. The cloth is drawn tight round the cut, so all
        its edges are round.

        Each edge is an arc between the cushion's skin and the cut, tangent to both. At the height where balls touch it, it
        is exactly the one of the physics. Over that it is 3 mm wide, below 1.5, and where the cut would run out into a
        needle at the wood, it is cut off round."""
        upper, lower = self.sides()
        h, lean = self.t["cushion"]["contact_height"], math.tan(math.radians(self.t["pockets"][0]["facing_draft_deg"]))
        nose, o, along = Vector(c["nose"][0]), Vector(c["outward"]), Vector(c["along"])
        (d0, z0), (d1, z1) = upper[3:5]
        prof = upper[:4] + [(0.013, z0 + (z1 - z0) * (d0 - 0.013) / (d0 - d1))] + upper[4:] + lower[1:]
        # How far the arc reaches along the cut and up in it: (shares of the point's own reach, metres, metres), for each
        # point of the section.
        reach = [(0, None, -0.0032), (0, None, -0.0032), (0, None, -0.0030), (0, None, -0.0032), (0, 0, -0.0026),
            (0.15, 0, -0.0017),
            (0.55, 0, -0.0011), (0.9, 0, -0.0005), (1, 0, 0), (0.9, 0, 0.0003), (0.6, 0, 0.0008), (0, 0.0009, 0.0009),
                (0, 0.0015, 0), (0, -0.0032, 0)]
        assert len(prof) == len(reach), "the cushion's section has another number of points"
        rows, runs = [], []
        for (d, z), (share, more, up) in zip(prof, reach):
            row, run = [], []
            for piece, tip, is_first in ((c["pieces"][0], c["pieces"][1], True), (c["pieces"][-1], c["pieces"][-2], False)):
                a, b = Vector(piece["a"]), Vector(piece["b"])
                f = (b - a).normalized()
                slant = Vector((-f.y, f.x)) * lean
                at = a + slant * (z - h)
                # Where the cushion's line and the cut's line meet at this height.
                x = at + f * ((nose + o * d - at).dot(o) / f.dot(o))
                # From there back along the cut, and along the cushion.
                v, u = (-f if is_first else f), (along if is_first else -along)
                turn = math.pi - u.angle(v)
                own_ = tip["r"] * math.tan(turn / 2)
                x = Vector((*x, z))
                if more is None:  # The needle: these points end up on a round corner 3 mm before it.
                    more_ = (self.b - d) * (1 / abs(f.dot(o)) - 0.6) - 0.0032
                else:
                    more_ = more
                there = Vector((*(v * (share * own_ + more_) + slant * up), up))
                long = own_ if share == 1 else there.length
                start, end = x + Vector((*u, 0)) * long, x + there
                w = math.cos((x - start).angle(end - x) / 2)
                steps = 6 if turn > 1.0 else 4
                bent = []
                for i in range(steps + 1):
                    t = i / steps
                    p, q, r = (1 - t) ** 2, 2 * w * t * (1 - t), t * t
                    bent.append((start * p + x * q + end * r) / (p + q + r))
                far_ = roomy(bent, self.fine * 1.6 / steps)
                s = (start.xy - nose).dot(along)
                place = [s - k if is_first else s + k for k in far_]
                row += bent[::-1] if is_first else bent
                run += place[::-1] if is_first else place
            rows.append(row)
            runs.append(run)
        n, verts, faces = len(rows[0]), [q for row in rows for q in row], []
        for k in range(len(rows) - 2):  # Without the lower face, which lies on the cloth.
            faces += [(k * n + j, k * n + j + 1, (k + 1) * n + j + 1, (k + 1) * n + j) for j in range(n - 1)]
        first = len(faces)
        faces += [tuple(k * n for k in range(len(rows))), tuple(k * n + n - 1 for k in reversed(range(len(rows))))]
        obj = from_mesh(c["id"], verts, faces, self.mats["cloth"], smooth=None)
        down = roomy(prof, self.fine)  # See unroll(). The two cuts lie by themselves.
        as_strip(obj, lambda p, v: (0.2 + runs[v // n][v % n], down[v // n]) if p.index < first else None)
        return clean(obj, 60)

    def rounded(self, c):
        """A cushion of snooker: the section goes round the jaws, always square to them, and ends at the wood."""
        upper, lower = self.sides()
        o, nose, path = Vector(c["outward"]), Vector(c["nose"][0]), []
        for q in c["pieces"]:
            if q["t"] == "line":
                a, b = Vector(q["a"]), Vector(q["b"])
                d = (b - a).normalized()
                new = [(a, Vector((d.y, -d.x))), (b, Vector((d.y, -d.x)))]
            else:
                new = [(Vector(p), (Vector(q["c"]) - Vector(p)).normalized()) for p in arc(q["c"], q["r"], q["a0"],
                    q["a1"], 7.0)]
            path += new if not path else new[1:]
        depth = lambda p: (p - nose).dot(o)
        kept = []
        for i, (p, n) in enumerate(path):  # What lies behind the wood's edge belongs to the pocket's leather.
            if depth(p) <= self.b + 1e-6:
                kept.append((p, n))
                continue
            for j in (i - 1, i + 1):
                if 0 <= j < len(path) and depth(path[j][0]) < self.b:
                    s = (self.b - depth(path[j][0])) / (depth(p) - depth(path[j][0]))
                    kept.append((path[j][0].lerp(p, s), path[j][1].lerp(n, s).normalized()))

        def height(line, d):
            for (d0, z0), (d1, z1) in zip(line, line[1:]):
                if min(d0, d1) <= d <= max(d0, d1) and abs(d1 - d0) > 1e-9:
                    return z0 + (z1 - z0) * (d - d0) / (d1 - d0)
            return line[-1][1] if abs(d - line[-1][0]) < abs(d - line[0][0]) else line[0][1]

        over, under = [(self.b, self.t["cushion"]["profile_d_z"][0][1])] + upper[4:], lower
        rows = []
        for p, n in kept:
            most = (self.b - depth(p)) / n.dot(o) if n.dot(o) > 1e-3 else 9.0
            most = max(0.0, most)
            row = [(d, z) if d <= most else (most, height(over, most) - (0.0 if most > self.b - 0.003 else 0.0)) for d,
                z in upper]
            row += [(d, z) if d <= most else (most, height(under, most) if most < 0.02 else 0.0) for d, z in lower[1:]]
            rows.append([(*(p + n * d), z) for d, z in row][:-1])  # From the groove at the wood, or one looks in under the cloth there.
        n, verts = len(rows[0]), [q for row in rows for q in row]
        faces = [(j * n + k, (j + 1) * n + k, (j + 1) * n + k + 1,
            j * n + k + 1) for j in range(len(rows) - 1) for k in range(n - 1)]
        o = from_mesh(c["id"], verts, faces, self.mats["cloth"], smooth=None)
        along, down = far([p for p, _ in kept]), roomy((upper + lower[1:])[:-1], self.fine)
        as_strip(o, lambda p, v: (along[v // n], down[v % n]))  # See unroll().
        return clean(o, 60)

    def cushions(self):
        if not self.pocket:  # Carom: four cushions, mitred.
            upper, lower = self.sides()
            prof = upper + lower[1:]
            for k, (sx, sy) in enumerate(((1, 0), (0, 1), (-1, 0), (0, -1))):
                verts, faces = [], []
                for d, z in prof:
                    a, b = self.hx + d, self.hy + d
                    verts += [(sx * a, -sx * b, z), (sx * a, sx * b, z)] if sx else [(sy * a, sy * b, z), (-sy * a, sy * b, z)]
                faces = [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(len(prof) - 1)]
                o = from_mesh(f"cushion{k}", verts, faces, self.mats["cloth"], smooth=60)
                self.put("Top", self.unroll(o, (sx * self.hx, sy * self.hy), (-sy, sx)), grain="xy"[k % 2 == 0], lit=2.2)
            return
        for c in self.t["cushions"]:
            if sum(p[0] for p in c["nose"]) > 1e-6:
                o = self.pointed(c) if self.t["pockets"][0]["style"] == "pointed" else self.rounded(c)
                self.put("Half", o, grain="x" if abs(c["along"][0]) > 0.5 else "y", lit=2.2)

    # Rails of wood between the pockets' plates, the plates, and the leathers in them.
    def leather_path(self, p, step=12.0):
        """Round the inside of a pocket behind the cushions, seen from above against the clock, from one cushion to the
        other."""
        path = []
        for q in p["hole_outline"]:
            if q["part"] == "liner":
                new = [q["a"], q["b"]] if q["t"] == "line" else arc(q["c"], q["r"], q["a0"], q["a1"], step)
                path += [Vector(v) for v in new]
        kept = [path[0]]
        for v in path[1:]:
            if (v - kept[-1]).length > 1e-5:
                kept.append(v)
        if p["kind"] == "side" and p["style"] == "rounded":  # The rest of the jaw, behind the wood's edge.
            sy = 1 if p["reference"][1] > 0 else -1
            jaw = next(q for q in p["hole_outline"] if q["part"] == "jaw")
            r, cx, cy = jaw["r"], abs(jaw["c"][0]), abs(jaw["c"][1])
            low = self.hy + self.b
            a = math.degrees(math.asin((low - cy) / r)) if low < cy else 0.0
            side = [(cx - r * math.cos(math.radians(x)), cy + r * math.sin(math.radians(x))) for x in np.linspace(a, 0, 3)]
            right = [Vector((x, sy * y)) for x, y in side]
            left = [Vector((-x, sy * y)) for x, y in side]
            one, other = (right, left[::-1]) if sy > 0 else (left, right[::-1])
            kept = one[:-1] + [v for v in kept] + other[1:]
            kept = [v for i, v in enumerate(kept) if i == 0 or (v - kept[i - 1]).length > 1e-5]
        return kept

    def plate_and_leather(self, p, joint_long, joint_end=None):
        """joint_long, joint_end: how the plate meets the wood, from the cushion's back to the outer edge."""
        s = self.style
        inner = self.leather_path(p)
        w = s["leather_middle"] if p["kind"] == "side" else s["leather"]
        wide = inward([(*v, "") for v in inner], [-w] * len(inner), closed=False)
        bx, by = self.hx + self.b, self.hy + self.b

        def meet(a, b, axis, value):  # On from b through a to the wood's edge.
            k = (value - b[axis]) / (a[axis] - b[axis])
            return b + (a - b) * k

        xo, yo, r = self.hx + self.w, self.hy + self.w, self.r
        if p["kind"] == "corner":
            wide[0], wide[-1] = meet(wide[0], wide[1], 0, bx), meet(wide[-1], wide[-2], 1, by)
            outline = tag(joint_end, "joint")[:-1] + [(*joint_end[-1], "out")] + tag(arc((xo - r, yo - r), r, 0, 90, 9), "out")
            outline += [(*q, "joint") for q in reversed(joint_long)][:-1] + [(*joint_long[0], "in")]
            hole = [(*q, "hole") for q in reversed(wide)]
            outline += hole[:-1] + [(*wide[0], "in")]
        else:
            wide[0], wide[-1] = meet(wide[0], wide[1], 1, by), meet(wide[-1], wide[-2], 1, by)
            left = [(-x, y) for x, y in joint_long]
            outline = tag(joint_long, "joint")[:-1] + [(*joint_long[-1], "out")] + [(*q,
                "joint") for q in reversed(left)][:-1] + [(*left[0], "in")]
            hole = [(*q, "hole") for q in reversed(wide)]
            outline += hole[:-1] + [(*wide[0], "in")]
        rings, lip = self.rings(s["plate"], 0.0005, proud=0.0007), None
        name = p["id"]
        if p["kind"] == "side" and "under" in s:  # Below, its edge is bent inwards; there the pocket is cut out of it.
            y1, y0, (x0, b0), (x1, b1) = yo - s["plate"][1][1], yo - s["plate"][0][1], joint_long[0], joint_long[-1]
            at = lambda y: x0 + (x1 - x0) * (y - b0) / (b1 - b0)
            (cx, cy), r_ = p["liner"]["c"], p["liner"]["r"] + w + 0.0005
            a = math.degrees(math.asin((y0 - abs(cy)) / r_))
            shape = [(-at(y0), y0)] + arc((0, abs(cy)), r_, 180 - a, a, 15) + [(at(y0), y0), (at(y1), y1), (-at(y1), y1)]
            lip = cut_out("lip_" + name, shape, s["plate"][0][0] + 0.0005, self.mats["plate"])
            rings = rings[1:]
        plate_ = solid("plate_" + name, outline, rings, self.mats["plate"],
            keep={"in": self.top - 0.012, "joint": self.top - 0.003, "hole": 9})
        path = list(reversed(inner if s.get("rim_step", 6.0) < 8 else self.leather_path(p, 15.0)))
        # Flush with the cushions' backs.
        cut = ((1, by - 0.0004), (0, bx - 0.0004)) if p["kind"] == "corner" else ((1, by - 0.0004), (1, by - 0.0004))
        z, low, mat = self.top, s["leather_low"], self.mats["leather"]
        # The rim is bent more finely than the wall below it.
        fine = list(reversed(self.leather_path(p, s.get("rim_step", 6.0))))
        rim = [(0, z - 0.0086 if self.mats.get("stitch") else z - 0.0072), (0.0005, z - 0.0026), (0.0022, z),
            (0.0042, z + 0.0008), (w + 0.0004, z + 0.0006)]
        parts = [band("leather_" + name, fine, rim, mat, smooth=50, ends=cut)]
        seam = self.mats.get("stitch")
        for lower, higher, of in (((low, z - 0.0115, mat), (z - 0.0115, z - 0.0085, seam)) if seam else ((low, z - 0.0060,
            mat),)):
            wall = band("leather_" + name, path, [(0, lower), (0, higher)], of, smooth=50, ends=cut)
            if of is seam:
                there = far(path)
                near = lambda v: there[min(range(len(path)),
                    key=lambda k: (Vector(path[k]) - wall.data.vertices[v].co.xy).length)]
                own(wall, lambda p, v: (near(v) / 0.012, 0.01 if wall.data.vertices[v].co.z < z - 0.010 else 0.99))
            parts.append(wall)
        outer = [(0, z - 0.0060)] + rim[1:] + [(w + 0.0004, low), (0, low)]
        for end in (0, -1):  # Its two ends, as thick as it is.
            points = [(*beside(path, d, False, cut)[end], h) for d, h in outer]
            lid = from_mesh("leather_" + name, points, [tuple(range(len(points)))], mat)
            to = Vector(path[end]) - Vector(path[1 if end == 0 else -2])
            if lid.data.polygons[0].normal.xy.dot(to) < 0:
                lid.data.flip_normals()
            parts.append(lid)
        parts += [lip] if lip else []
        # Behind it, from cushion to cushion: a dark trough. Without it one sees the carpet through the slits beside the
        # leather.
        rough = list(reversed(self.leather_path(p, 24.0)))
        room = (max(abs(q[1]) for q in path) if p["kind"] == "side" else 0.0)
        out = min(0.011, self.hy + self.w - room - w - 0.006) if room else 0.011
        floor = max(low, s.get("under", -0.045) + 0.001) if low < -0.045 else low
        lining = band("lining_" + name, rough, [(-0.0005 if low == floor else w - 0.001, floor), (w + out, floor),
            (w + out, z - 0.003)], self.mats["dark"], ends=cut)
        return plate_, parts, lining, outline

    def rings(self, profile, up=0.0, proud=0.0):
        """profile: the outer edge, [(z, how far in)] from below to the top. The other edges only get a small bevel."""
        z1, edge = self.top, self.style.get("edge", 0.0015)
        out = []
        for z, d in profile:
            out.append((z + up, {"out": d - proud,
                "joint": max(0.0, 0.0010 - (z1 - z)) - (proud * 0.7 if z < z1 - 0.0008 else 0),
                "in": edge - math.sqrt(max(0.0, edge ** 2 - max(0.0, edge - (z1 - z)) ** 2)),
                                 "mitre": 0.0, "hole": 0.0, "face": d, "cut": 0.0}))
        return out

    def rails(self, corner, middle):
        """corner: how the corner's plate meets the wood: [(out along the rail, out across)] from the cushion's back to the
        outer edge. middle: [(x, out)]."""
        s, hx, hy = self.style, self.hx, self.hy
        joint = [(hx + p, hy + q) for p, q in corner]
        end = [(hx + q, hy + p) for p, q in corner]
        side = [(x, hy + q) for x, q in middle]
        # Behind the cushion nobody sees it.
        rings, keep = self.rings(s["rail"]), {"in": self.top - 0.0032, "joint": self.top - 0.003}
        # Long rail, from the middle pocket to the corner.
        outline = [(*side[0], "in")] + tag(joint, "joint")[:-1] + [(*joint[-1], "out")] + [(*q,
            "joint") for q in reversed(side)][:-1]
        self.both("Half", lambda o: solid("rail", o, rings, self.mats["wood"], keep=keep), outline, grain="x", lit=2.2)
        # Short rail.
        low = [(x, -y) for x, y in end]
        outline = [(*end[0], "in")] + tag(low, "joint")[:-1] + [(*low[-1], "out")] + [(*q, "joint") for q in reversed(end)][:-1]
        self.put("Half", solid("rail", outline, rings, self.mats["wood"], keep=keep), grain="y", lit=2.2)
        for name, j, e in (("corner_foot_left", joint, end), ("middle_left", side, None)):
            plate_, leather, lining, outline = self.plate_and_leather(self.pocket[name], j, e)
            for o, lit in [(plate_, 2.2)] + [(o, 1.6) for o in leather] + [(lining, 0.2)]:
                self.put("Half", o, grain="x", lit=lit)
                if e:  # The other corner is its mirror image. The other middle pocket comes with the other half.
                    self.put("Half", mirrored(o), grain="x", lit=lit)

    def screws(self, places, radius, mat, up=0.0005):
        """Slotted heads in round holes: a dark ring around a flat dome. places: (x, y, how far the slot is turned)."""
        for x, y, a in places:
            z = self.top + up
            hole = flat("hole", arc((x, y), radius * 1.07, 0, 360, 30)[:-1], self.mats["dark"], z + 0.0002)
            head = lathe("screw", [(radius, z + 0.0006), (0, z + 0.0011)], mat, sides=12, at=(x, y, 0), smooth=60)
            slot = box("slot", (radius * 1.8, radius * 0.28, 0.0002), self.mats["dark"], at=(x, y, z + 0.0010), turn=(0, 0, a))
            for o, lit in ((hole, 0.6), (head, 1.5), (slot, 1.0)):
                self.put("Half", top_only(bake_place(o)) if o is slot else bake_place(o), lit=lit)

    def sights(self):
        s = self.t["sights"]
        for x, y in s["positions"]:
            if self.pocket and x < 1e-6:
                continue
            z, along = self.top, abs(y) > self.hy
            if s["shape"]["kind"] == "diamond":
                a, b = s["shape"]["long"] / 2, s["shape"]["short"] / 2
                a, b = (a, b) if along else (b, a)
                outline = tag([(x - a, y), (x, y - b), (x + a, y), (x, y + b)], "e")
            else:
                outline = tag(arc((x, y), s["shape"]["diameter"] / 2, 0, 360, 30)[:-1], "e")
            o = solid("sight", outline, [(z - 0.0002, {}), (z + 0.0004, {"e": 0.0005})], self.mats["sight"], smooth=30)
            self.put("Half" if self.pocket else "Top", o, lit=2.0)

    # Lines and spots, 0.2 mm over the cloth.
    def paint(self, game, shapes):
        self.marks[game] = shapes

    def across_line(self, x):
        """A line across the table, on under both cushions."""
        m, y = self.mats["line"], self.hy + 0.010
        left = x - m.middle * m.strip
        o = flat("line", [(left, -y), (left + m.strip, -y), (left + m.strip, y), (left, y)], m)
        return own(o, lambda p, v: ((o.data.vertices[v].co.x - left) / m.strip, o.data.vertices[v].co.y / m.metres))

    def dot(self, at, mat=None, r=None):
        return flat("dot", arc(at, r or self.t["spot_diameter"] / 2, 0, 360, 18)[:-1], mat or self.mats["spot"], 0.0003)

    def bent_line(self, name, points, closed=False, thin=()):
        """A line along a path, in a strip of cloth. thin: at these points the strip is only as wide as the line, where it
        meets another one."""
        m, n = self.mats["line"], len(points)
        rows = [inward([(*p, "") for p in points], [d] * n, closed) for d in (m.middle * m.strip, (m.middle - 1) * m.strip)]
        for i in thin:
            middle = rows[0][i].lerp(rows[1][i], m.middle)
            for row in rows:
                row[i] = middle + (row[i] - middle).normalized() * (LINE / 2 + 0.0003)
        at = [k / m.metres for k in far(list(points) + ([points[0]] if closed else []))]
        verts = [(p.x, p.y, 0.00025) for row in rows for p in row]
        o = from_mesh(name, verts, [(i, n + i, n + (i + 1) % n, (i + 1) % n) for i in range(n if closed else n - 1)], m)
        side = lambda v: m.middle + (-1 if v < n else 1) * ((LINE / 2 + 0.0003) / m.strip) if v % n in thin else float(v >= n)
        own(o, lambda p, v: (side(v), at[n] if closed and p.index == n - 1 and v % n == 0 else at[v % n]))
        if sum(p.normal.z for p in o.data.polygons) < 0:
            o.data.flip_normals()
        return o


def flat(name, points, mat, z=0.0002):
    return from_mesh(name, [(p[0], p[1], z) for p in points], [tuple(range(len(points)))], mat)


def mirrored(o):
    """The same on the other long side."""
    made = o.copy()
    made.data = o.data.copy()
    link(made)
    made.data.transform(Matrix.Scale(-1, 4, (0, 1, 0)))
    made.data.flip_normals()
    return shade(made, 40)


def bake_place(o):
    """Puts where it stands and how it is turned into its corners."""
    bpy.context.view_layer.update()
    m = o.matrix_basis.copy()
    o.data.transform(m)
    o.matrix_basis = Matrix.Identity(4)
    if m.determinant() < 0:
        o.data.flip_normals()
    return o


def top_only(o):
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < 0.5], context="FACES")
    bm.to_mesh(o.data)
    bm.free()
    return o


# ---------- What the tables stand on, and what catches the balls ----------

def body(table, inset, rings, mat, notch, corner_open, middle_open=True, floor_mat=None, floor_lit=0.3, half_floor=True):
    """The frame under the rails, one half of it (x > 0): a box with round niches around the nets, open to the outside.

    inset: how far behind the rail's outer edge it stands. notch: radius of the niches. corner_open: how far before the
    pocket's middle the opening begins."""
    bx, by = table.hx + table.w - inset, table.hy + table.w - inset
    c, m = Vector(table.pocket["corner_foot_left"]["liner"]["c"]), table.pocket["middle_left"]["liner"]["c"][1]
    low = math.degrees(math.asin(max(-1, min(1, (by - m) / notch))))  # The middle niche, from its deepest point to the face.
    middle = [(x, -y) for x, y in reversed(arc((0, m), notch, low, -90, 12))]
    middle = [(0.0, middle[0][1])] + middle[1:]
    if corner_open is None:  # The frame's corner lies in the pocket's middle: a quarter of a circle is cut out of it.
        a0 = 180 + math.degrees(math.asin((c.y - by) / notch))
        a1 = 270 - math.degrees(math.asin((c.x - bx) / notch))
        corner = arc(c, notch, a0, a1, 12)
    else:
        e = math.sqrt(notch ** 2 - corner_open ** 2)
        a = math.degrees(math.atan2(e, -corner_open))
        corner = [(c.x - corner_open, by)] + arc(c, notch, a, 450 - a, 9) + [(bx, c.y - corner_open)]
    corner = [(x, -y) for x, y in corner]  # Now on the side of y < 0, from the long side to the end.
    n = len(corner)
    outline = tag(middle, "niche")[:-1] + [(*middle[-1], "face")]
    if corner_open is None:
        outline += tag(corner, "niche")[:-1] + [(*corner[-1], "face")]
    else:
        outline += tag(corner, "niche")[:-1] + [(*corner[-1], "face")]
    other = [(x, -y) for x, y, _ in reversed(outline)]
    count = len(outline)
    kinds = [outline[(count - 2 - j)][2] for j in range(count - 1)] + ["cut"]
    outline += [(*q, k) for q, k in zip(other, kinds)]
    sharp = {i: 0.004 for i in range(1, len(outline) - 1) if corner_open is not None and bend(outline, i) > 40}
    outline = filleted(outline, sharp, 2)
    o = solid("body", outline, rings, mat, top=False, keep={"cut": 9})
    table.put("Half", o, lit=0.9)
    z = rings[0][0]
    under = cut_out("under", inward(outline, [rings[0][1].get(k, 0) for *_, k in outline]), z, floor_mat or table.mats["dark"])
    table.put("Half", under, lit=floor_lit)
    return outline


def bend(outline, i):
    n = len(outline)
    a, b, c = (Vector(outline[k % n][:2]) for k in (i - 1, i, i + 1))
    return math.degrees((b - a).angle(c - b))


def cut_out(name, outline, z, mat):
    """A flat piece that looks down, with any outline: cut into triangles here, since Blender's own way folds some of the
    long bent ones."""
    points = [Vector(p[:2]) for p in outline]
    # Round corners that were moved in may have become sharp ones.
    points = [p for i, p in enumerate(points) if (p - points[i - 1]).length > 1e-5]
    bm = bmesh.new()
    vs = [bm.verts.new((*p, z)) for p in points]
    bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=[bm.edges.new((a, b)) for a,
        b in zip(vs, vs[1:] + vs[:1])])
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z > 0:
            f.normal_flip()
    me = bpy.data.meshes.new(name)
    bm.to_mesh(me)
    bm.free()
    o = link(bpy.data.objects.new(name, me))
    me.materials.append(mat.material)
    return o


def underside(table, z, outer_in, body_outline, holes, middle, mat):
    """The lower face of the overhanging rails, from their outer edge to the frame, with holes for the nets. middle: radius
    of the middle pocket's hole, half of which lies here."""
    xo, yo, r = table.hx + table.w, table.hy + table.w, table.r
    outer = [(0.0, -yo)] + arc((xo - r, -yo + r), r, -90, 0, 9) + arc((xo - r, yo - r), r, 0, 90, 9) + [(0.0, yo)]
    outer = [tuple(p) for p in inward(outer, [outer_in] * len(outer), closed=False)]
    inner = [(x, y) for x, y, _ in body_outline]
    m, end = table.pocket["middle_left"]["liner"]["c"][1], outer[-1][1]
    round_ = arc((0, m), middle, 90 if m + middle < end - 0.002 else math.degrees(math.asin((end - m) / middle)), -90, 15)
    outer = (outer[:-1] if round_[0][0] > 1e-6 else outer) + round_
    outer = [(x, -y) for x, y in reversed(round_)] + (outer[1:] if round_[0][0] > 1e-6 else outer)
    bm = bmesh.new()

    def loop(points, closed=True):
        vs = [bm.verts.new((x, y, z)) for x, y in points]
        return [bm.edges.new((vs[i], vs[(i + 1) % len(vs)])) for i in range(len(vs) - (0 if closed else 1))]

    edges = loop(outer + inner[::-1])
    for c, rh in holes:
        edges += loop(arc(c, rh, 0, 360, 20)[:-1])
    bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges)
    bm.normal_update()
    for f in bm.faces:
        if f.normal.z > 0:
            f.normal_flip()
    me = bpy.data.meshes.new("underside")
    bm.to_mesh(me)
    bm.free()
    o = link(bpy.data.objects.new("underside", me))
    me.materials.append(mat.material)
    return table.put("Half", o, lit=0.5)


def basket(name, r, z0, z1, mat, around=10, wide=0.0078, low=0.55, twist=1.25, steps=7):
    """A pocket of woven straps under its collar, hanging from z0 to z1 round the origin."""
    def at(t, a, more=0.0):  # t: 0 at the collar, 1 at the middle of the bottom.
        if t < 0.62:
            s = t / 0.62
            rad, z = r * (1 + 0.10 * math.sin(s * math.pi) - 0.02 * s), z0 + (z1 + r * 0.62 - z0) * s
        else:
            s = (t - 0.62) / 0.38 * math.pi / 2
            rad, z = r * 0.98 * math.cos(s * 0.80), z1 + r * 0.62 * (1 - math.sin(s * 0.80) / math.sin(math.pi / 2 * 0.80))
        rad += more
        return Vector((rad * math.cos(a), rad * math.sin(a), z))
    quads = []
    for way in (1, -1):
        for k in range(around):
            rows = []
            for i in range(steps + 1):
                t = i / steps
                a = 2 * math.pi * (k + (0.5 if way < 0 else 0)) / around + way * twist * t
                p, ahead = at(t, a, 0.0006 * way), at(min(1.0, t + 0.02), a + way * twist * 0.02, 0.0006 * way)
                d = (ahead - p).normalized() if t < 1 else (p - at(t - 0.02, a - way * twist * 0.02, 0.0006 * way)).normalized()
                n = Vector((p.x, p.y, 0)).normalized()
                n = (n - d * n.dot(d)).normalized()
                side = d.cross(n) * (wide / 2) * (1 - 0.45 * t)
                rows.append((p - side, p + side))
            quads += [(a[0], a[1], b[1], b[0]) for a, b in zip(rows, rows[1:])]
    straps = two_sided(name, quads, mat)
    z = z1 + 0.0010
    disc = lathe("disc", [(0, z - 0.0040), (r * 0.40, z - 0.0030), (r * 0.42, z), (r * 0.40, z + 0.0022),
        (0, z + 0.0016)], mat, sides=16, smooth=40)
    collar = lathe("collar", [(r + 0.0030, z0 + 0.012), (r + 0.0050, z0 + 0.010), (r + 0.0056, z0 - 0.006),
        (r + 0.0040, z0 - 0.012),
        (r - 0.0006, z0 - 0.012), (r - 0.0010, z0 + 0.012)], mat, sides=20, smooth=50, closed=True)
    return [straps, disc, collar]


def net(name, r, z0, z1, mat, around=9, steps=5, thick=0.0012, low=0.78, twist=1.7):
    """A snooker net of string: open below, where the ball runs out onto the brass rails."""
    def at(t, a):
        rad = r * (1.0 + 0.16 * math.sin(t * math.pi * 0.9) - (1 - low) * t)
        return Vector((rad * math.cos(a), rad * math.sin(a), z0 + (z1 - z0) * t))
    verts, faces = [], []
    for way in (1, -1):
        for k in range(around):
            path = [at(i / steps, 2 * math.pi * k / around + way * twist * i / steps) for i in range(steps + 1)]
            base = len(verts)
            for i, p in enumerate(path):
                d = (path[min(i + 1, steps)] - path[max(i - 1, 0)]).normalized()
                n = Vector((p.x, p.y, 0)).normalized()
                s = d.cross(n)
                verts += [p + (n * math.cos(a) + s * math.sin(a)) * thick for a in (0, 2.094, 4.189)]
            faces += [(base + 3 * i + j, base + 3 * i + 3 + j, base + 3 * i + 3 + (j + 1) % 3,
                base + 3 * i + (j + 1) % 3) for i in range(steps) for j in range(3)]
    o = from_mesh(name, verts, faces, mat, smooth=None)
    fix_normals(o)
    return [shade(o, 180)]


def rod(name, path, radius, mat, sides=8, per=4):
    pts = smooth_path(path, per) if per else [Vector(p) for p in path]
    return sweep(name, pts, [(radius * math.cos(2 * math.pi * k / sides),
        radius * math.sin(2 * math.pi * k / sides)) for k in range(sides)], mat, smooth=80)


def stand(table, x, y, shape_group="Leg"):
    """Legs stand at the four corners of a rectangle; x may be a list. Their outer sides stay the outer sides."""
    spots = []
    for one in (x if isinstance(x, (list, tuple)) else [x]):
        spots += [(one, y, 0), (one, -y, -90), (-one, -y, 180), (-one, y, 90)]
    table.legs = spots


def american(key, mats, legs):
    """Drop pockets under metal corners, a deep frame with niches, legs on a low cross beam."""
    rail = [(-0.046, 0.034), (-0.046, 0.006), (-0.0445, 0.0025), (-0.0405, 0.0), (0.0290, 0.0), (0.0333, 0.0007),
        (0.0373, 0.0027),
        (0.0406, 0.0062), (0.0422, 0.0100), (0.0430, 0.0140)]
    metal = [(-0.0455, 0.034), (-0.0445, 0.006), (-0.0445, 0.003), (-0.0425, 0.0)] + rail[4:]
    t = Table(key, mats, {"rail": rail, "plate": metal, "leather": 0.0072, "leather_middle": 0.0060,
        "leather_low": -0.0465, "under": -0.0480, "edge": 0.003})
    t.bed()
    t.cushions()
    t.rails([(-0.041, t.b), (-0.070, t.w)], [(0.0745, t.b), (0.1035, t.w)])
    t.sights()
    c, m = t.pocket["corner_foot_left"]["liner"], t.pocket["middle_left"]["liner"]
    inset, notch = 0.022, 0.086
    # Last, out to the rails' lower face.
    face = [(-0.222, 0.0240), (-0.2185, 0.0205), (-0.088, 0.0035), (-0.085, 0.0), (-0.062, 0.0), (-0.058, 0.004),
        (-0.046, 0.004), (-0.0459, 0.0)]
    rings = [(z, {"face": d, "niche": 0.0015 if z < -0.22 else 0}) for z, d in face]
    outline = body(t, inset, rings, mats["body"], notch, 0.062)
    underside(t, -0.0459, 0.030, outline, [(c["c"], 0.0700), ((c["c"][0], -c["c"][1]), 0.0700)], 0.0655, mats["dark"])
    if mats["body"] is graphite:  # A strip of metal let into the black frame, broken by the niches.
        slope, mid = (0.0205 - 0.0035) / (0.2185 - 0.088), -0.104
        section = [(-0.0006, -0.0066), (0.0010, -0.0061), (0.0013, -0.0050), (0.0013, 0.0050), (0.0010, 0.0061),
            (-0.0006, 0.0066)]
        for a, b in zip(outline, outline[1:]):
            way = Vector(b[:2]) - Vector(a[:2])
            if a[2] == "face" and way.length > 0.3:
                ends = [Vector(a[:2]) + way.normalized() * 0.012, Vector(b[:2]) - way.normalized() * 0.012]
                t.put("Half", band("inlay", ends, [(0.0035 + (-0.088 - mid - h) * slope - out, mid + h) for out,
                    h in section], mats["plate"],
                    lids=True, smooth=50), grain="x" if abs(way.x) > abs(way.y) else "y", lit=1.2)
    # Below: the beam that carries the legs.
    x1, y1 = t.hx - 0.075, t.hy - 0.055
    core = tag([(0, -y1), (x1, -y1), (x1, y1), (0, y1)], "face")
    core[3] = (0, y1, "cut")
    core = filleted(core, {1: 0.03, 2: 0.03}, 3)
    t.put("Half", solid("core", core, [(-0.300, {"face": 0.012}), (-0.296, {"face": 0.008}), (-0.222, {"face": 0.0})],
        mats["body"],
        top=False, bottom=True, keep={"cut": 9}), grain="x", lit=0.5)
    lx, ly, foot = t.hx - 0.27, t.hy - 0.155, t.floor
    wide = 0.088
    square = tag(round_profile([(-wide, -wide), (wide, -wide), (wide, wide), (-wide, wide)], 0.016, 3), "e")
    t.put("Leg", solid("leg", square, [(foot + 0.034, {"e": 0.031}), (foot + 0.036, {"e": 0.029}), (-0.345, {"e": 0.004}),
        (-0.334,
        {"e": 0.0}), (-0.299, {"e": 0.0})], mats["body"], top=False), grain="z", lit=0.8)
    t.put("Leg", solid("shoe", square, [(foot, {"e": 0.030}), (foot + 0.003, {"e": 0.027}), (foot + 0.030, {"e": 0.027}),
        (foot + 0.034,
        {"e": 0.031})], mats["plate"], top=False), lit=0.8)
    t.put("Leg", solid("collar", square, [(-0.3445, {"e": -0.0012}), (-0.3435, {"e": -0.0024}), (-0.3355, {"e": -0.0024}),
        (-0.3345,
        {"e": -0.0012})], mats["plate"], top=False), lit=0.8)
    stand(t, lx, ly)
    z = foot + 0.150
    t.put("Half", box("cross", (0.066, 2 * (ly - 0.055), 0.080), mats["body"], bevel=0.006, at=(lx, 0, z)), grain="y", lit=0.6)
    t.put("Half", box("long", (lx - 0.030, 0.050, 0.064), mats["body"], bevel=0.005, at=((lx - 0.030) / 2, 0, z)),
        grain="x", lit=0.6)
    for o in basket("net", c["r"] + 0.0035, -0.050, -0.245, mats["leather"]):
        t.put("Net", o, lit=0.8)
    t.nets = [(p["liner"]["c"], 1.0 if p["kind"] == "corner" else (m["r"] + 0.0035) / (c["r"] + 0.0035),
        0) for p in t.t["pockets"]]
    s = t.t["spots"]
    x = s["head"][0]
    t.paint("common", [t.dot(s["foot"])])
    t.paint("headstring", [t.across_line(x), t.dot(s["head"])])
    side = RACKS["pool"]["outer_side"] / 2  # Straight pool plays on into a rack whose outline is drawn.
    middle = s["foot"][0] + 4 * 0.0572 * math.sqrt(3) / 2 * 2 / 3
    r_out = 2 * side / math.sqrt(3)
    corners = [(middle - r_out, 0.0), (middle + r_out / 2, side), (middle + r_out / 2, -side)]
    round_ = RACKS["pool"]["inner_corner_radius"] + RACKS["pool"]["wall"]
    bent = [Vector(p) for p in round_profile(corners, round_, 16)]
    o = t.bent_line("rack", bent, closed=True)
    t.paint("14.1", [t.dot(s["head"]), t.dot(s["centre"]), o])
    return t


HOLE = (-0.215, 0.300, 0.092)       # In both ends of the English box: its middle's height, how wide and how high it is.


def english(key, mats):
    """A table for the pub: a closed box that keeps the balls, on splayed legs, with metal corners round narrow pockets."""
    rail = [(-0.030, 0.012), (-0.030, 0.0035), (-0.0285, 0.001), (-0.0265, 0.0), (0.0345, 0.0), (0.0385, 0.0008),
        (0.0420, 0.0030),
        (0.0441, 0.0062), (0.0450, 0.0095)]
    metal = [(-0.0305, 0.012), (-0.0305, 0.0035), (-0.0285, 0.001), (-0.0265, 0.0)] + rail[4:]
    t = Table(key, mats, {"rail": rail, "plate": metal, "leather": 0.0125, "leather_middle": 0.0110, "leather_low": -0.150})
    t.bed()
    t.cushions()
    t.rails([(-0.078, t.b), (-0.078, t.w)], [(0.084, t.b), (0.084, t.w)])
    xo, yo = t.hx + t.w, t.hy + t.w
    # A strip of metal along the outer edge of the rails, let in between the plates.
    for path in ([(0.084, -yo), (t.hx - 0.078, -yo)], [(xo, 0.078 - t.hy), (xo, t.hy - 0.078)],
        [(t.hx - 0.078, yo), (0.084, yo)]):
        t.put("Half", band("strip", path, [(0.0004, -0.0050), (-0.0010, -0.0040), (-0.0014, 0.0020), (-0.0010, 0.0080),
            (0.0004, 0.0090)],
            mats["plate"]), lit=1.4)
    # The box.
    low, slant = -0.375, 0.080
    x1, y1 = xo - 0.012, yo - 0.012
    rows = [(low, slant + 0.004, 0.026), (low + 0.004, slant, 0.030), (-0.034, 0.004, 0.064), (-0.030, 0.004, 0.064),
        (-0.0298, -0.002, 0.070)]
    box_ = loft("box", [(z, half_box(x1 - d, y1 - d, r)) for z, d, r in rows], mats["body"], open_side=True, bent=True)
    # Dark inside, and nobody looks through to the floor. The box leans inwards and is round at its corners: so are these.
    inside = half_box(x1 - 0.044, y1 - 0.044, 0.045, 22.5)
    t.put("Half", band("lining", inside, [(0, -0.030), (0, -0.156)], mats["dark"]), lit=0.15)
    t.put("Half", from_mesh("tray", [(*p, -0.156) for p in inside], [tuple(range(len(inside)))], mats["dark"]), lit=0.3)
    # The hole where the balls come back, in the end of the box.
    lean = math.atan2(slant - 0.004, -0.034 - low - 0.004)
    (hz, hw, hh), deep_ = HOLE, 0.115
    hx_ = x1 - 0.004 - (-0.034 - hz) * math.tan(lean)
    tool = box("tool", (2 * deep_, hw, hh), mats["body"], at=(hx_, 0, hz), turn=(0, math.degrees(lean), 0))
    before = len(box_.data.polygons)
    boolean(box_, tool)
    n = Vector((math.cos(lean), 0, -math.sin(lean)))
    box_.data.materials.append(mats["dark"].material)
    for p in box_.data.polygons:
        if abs(p.center.y) < hw / 2 + 1e-4 and (p.center - Vector((hx_, 0,
            hz))).dot(n) < -0.004 and p.center.x > x1 - 0.30 and p.center.z > low + 0.02:
            p.material_index = len(box_.data.materials) - 1
    t.put("Half", box_, lit=0.9)
    frame = plate("frame", round_profile([(-hw / 2 - 0.016, -hh / 2 - 0.016), (hw / 2 + 0.016, -hh / 2 - 0.016),
        (hw / 2 + 0.016,
        hh / 2 + 0.016), (-hw / 2 - 0.016, hh / 2 + 0.016)], 0.014, 3), 0.007, mats["leather"], bevel=0.002, segments=1,
                  holes=[round_profile([(-hw / 2 + 0.003, -hh / 2 + 0.003), (-hw / 2 + 0.003, hh / 2 - 0.003),
                      (hw / 2 - 0.003, hh / 2 - 0.003), (hw / 2 - 0.003, -hh / 2 + 0.003)], 0.008, 3)])
    m = Matrix((Vector((0, 1, 0)), Vector((math.sin(lean), 0, math.cos(lean))), n)).transposed().to_4x4()
    t.hole = Matrix.Translation(Vector((hx_, 0, hz)) - n * 0.001) @ m
    frame.data.transform(t.hole)
    t.put("Half", shade(frame, 40), lit=1.0)
    # Strip at the foot of the box.
    low_path = half_box(x1 - slant + 0.001, y1 - slant + 0.001, 0.031)
    t.put("Half", band("strip", low_path, [(0.004, low - 0.002), (-0.001, low), (-0.0016, low + 0.004),
        (-0.0016, low + 0.012), (0.0015,
        low + 0.014)], mats["plate"]), lit=0.7)
    # Splayed legs.
    wide = 0.066
    square = tag(round_profile([(-wide, -wide), (wide, -wide), (wide, wide), (-wide, wide)], 0.012, 3), "e")
    foot = t.floor
    leg = solid("leg", square, [(foot + 0.036, {"e": 0.022}), (foot + 0.040, {"e": 0.019}), (low + 0.004, {"e": 0.0})],
        mats["body"],
        top=False, bottom=True)
    shoe = lathe("shoe", [(0, foot), (0.030, foot), (0.033, foot + 0.003), (0.033, foot + 0.010), (0.016, foot + 0.014),
        (0.013, foot + 0.036)], mats["plate"], sides=20)
    for o in (leg, shoe):
        for v in o.data.vertices:
            k = 0.16 * max(0.0, low - max(v.co.z, foot + 0.036))
            v.co.x, v.co.y = v.co.x + k, v.co.y + k
        t.put("Leg", o, grain="z", lit=0.7)
    stand(t, x1 - slant - 0.090, y1 - slant - 0.090)
    # What one pays into: a plate with a slide, on one long side only.
    side_lean = lean
    pz = -0.140
    py = -(y1 - 0.004 - (-0.034 - pz) * math.tan(side_lean))
    n = Vector((0, -math.cos(side_lean), -math.sin(side_lean)))
    m = Matrix((Vector((1, 0, 0)), Vector((0, -math.sin(side_lean), math.cos(side_lean))), n)).transposed().to_4x4()
    place = Matrix.Translation(Vector((0.42, py, pz)) - n * 0.0005) @ m
    parts = [plate("coin", round_profile([(-0.060, -0.055), (0.060, -0.055), (0.060, 0.055), (-0.060, 0.055)], 0.010, 3), 0.005,
        mats["plate"], bevel=0.0012, segments=1),
             box("slide", (0.074, 0.030, 0.034), mats["plate"], bevel=0.003, at=(0, 0.004, 0.018)),
                 box("tongue", (0.066, 0.0065, 0.030), mats["plate"], bevel=0.0015, at=(0, 0.004, 0.044)),
             box("grip", (0.070, 0.016, 0.010), mats["leather"], bevel=0.003, at=(0, 0.004, 0.062))]
    parts += [lathe("bolt", [(0.0052, 0.004), (0.0050, 0.0066), (0.0030, 0.0078), (0, 0.0080)], mats["plate"], sides=10,
        at=(sx * 0.049, sy * 0.044, 0)) for sx in (-1, 1) for sy in (-1, 1)]
    for o in parts:
        bake_place(o)
        o.data.transform(place)
        t.put("Coin", o, lit=1.0)
    s = t.t["spots"]
    x = t.t["lines"]["baulk_line"]["x"]
    t.paint("common", [t.across_line(x), t.dot(s["black"])])
    t.nets = []
    return t


def snooker(key, mats, leg_x):
    """Mahogany: moulded rails with brass plates, a deep frame with raised panels, turned legs; nets and brass runners."""
    z1 = 0.0476
    rail = [(0.0235, 0.0040), (0.0255, 0.0010), (0.0305, 0.0), (0.0355, 0.0010), (0.0402, 0.0038), (0.0444, 0.0092),
        (0.0468, 0.0155), (z1, 0.0220)]
    t = Table(key, mats, {"rail": rail, "plate": rail, "leather": 0.0080, "leather_middle": 0.0080,
        "leather_low": -0.0406, "rim_step": 10.0})
    t.bed()
    t.cushions()
    c, m = Vector(t.pocket["corner_foot_left"]["liner"]["c"]) - Vector((t.hx,
        t.hy)), t.pocket["middle_left"]["liner"]["c"][1] - t.hy
    big, square_ = 0.105, t.w - 0.027  # The plates end in an arc that meets the outer edge squarely.
    a = math.degrees(math.asin((square_ - t.b) / big))
    corner = arc((0.024, square_), big, 180 + a, 180, 8) + [(0.024 - big, t.w)]
    middle = arc((-0.012, square_), big, -a, 0, 8) + [(-0.012 + big, t.w)]
    t.rails(corner, middle)
    k = 0.707
    cx, cy = t.hx + c.x, t.hy + c.y
    three = [(cx + 0.066 * k, cy + 0.066 * k, 20), (cx - 0.080, cy + 0.052, 65), (cx + 0.052, cy - 0.080, -30)]
    two = [(0.070, t.hy + m + 0.040, 35), (-0.070, t.hy + m + 0.040, 80)]
    t.screws(three + [(x, -y, -a) for x, y, a in three] + two, 0.0052, mats["plate"])
    # The moulding below, once round the table.
    xo, yo, r = t.hx + t.w, t.hy + t.w, t.r
    path = [(0.0, -yo)] + arc((xo - r, -yo + r), r, -90, 0, 11.25) + arc((xo - r, yo - r), r, 0, 90, 11.25) + [(0.0, yo)]
    prof = [(0.0300, -0.0400), (0.0125, -0.0400), (0.0092, -0.0375), (0.0095, -0.0335), (0.0125, -0.0316),
        (0.0148, -0.0255), (0.0138, -0.0155),
        (0.0060, -0.0040), (0.0010, 0.0004), (0.0, 0.0035), (0.0, 0.0215), (0.0060, 0.0238)]
    t.put("Half", band("moulding", path, prof, mats["wood"], smooth=30), lit=1.6)
    # Frame, its corners cut round for the nets.
    inset, notch, low = t.w - 0.026, 0.076, -0.292
    # Last, out to the rails' lower face.
    face = [(low, 0.010), (low + 0.004, 0.006), (low + 0.006, 0.0), (low + 0.030, 0.0), (low + 0.038, 0.007),
        (-0.040, 0.007), (-0.0399, 0.0)]
    rings = [(z, {"face": d, "niche": min(d, 0.0015)}) for z, d in face]
    outline = body(t, inset, rings, mats["body"], notch, None)
    p1, p2 = t.pocket["corner_foot_left"]["liner"]["c"], t.pocket["middle_left"]["liner"]["c"]
    underside(t, -0.0399, 0.029, outline, [(p1, 0.0480), ((p1[0], -p1[1]), 0.0480)], 0.0480, mats["dark"])
    # Beside the corners' leathers, where one would look on down past the end of their linings.
    for x, y in ((-0.066, -0.002), (-0.002, -0.066)):
        wide_, deep_ = (0.022, 0.034) if x < y else (0.034, 0.022)
        shut = flat("shut", [(p1[0] + x + i * wide_, p1[1] + y + j * deep_) for i, j in ((0, 0), (1, 0), (1, 1), (0, 1))],
            mats["dark"], -0.0403)
        t.put("Half", shut, lit=0.1)
        t.put("Half", mirrored(shut), lit=0.1)
    bx, by = t.hx + 0.026, t.hy + 0.026
    legs = leg_x
    ly = by - 0.105
    # Raised panels between the legs.
    def panel(x0, x1, end=False):
        h0, h1 = low + 0.052, -0.058
        a, b = (x1 - x0) / 2, (h1 - h0) / 2
        o = solid("panel", tag([(-a, -b), (a, -b), (a, b), (-a, b)], "e"),
            [(0.0045, {"e": 0.0010}), (0.0058, {"e": 0.0045}), (0.0040, {"e": 0.0085}), (0.0012, {"e": 0.0105}),
                (0.0012, {"e": 0.0135}), (0.0062, {"e": 0.030})], mats["body"], smooth=25)
        o["grain"] = "x"
        map_wood([o])
        n = Vector((1, 0, 0)) if end else Vector((0, 1, 0))
        along = Vector((0, 1, 0)) if end else Vector((-1, 0, 0))
        at = Vector((bx - 0.007, (x0 + x1) / 2, (h0 + h1) / 2)) if end else Vector(((x0 + x1) / 2, by - 0.007, (h0 + h1) / 2))
        o.data.transform(Matrix.Translation(at) @ Matrix((along, Vector((0, 0, 1)), n)).transposed().to_4x4())
        o["mapped"] = 1
        t.put("Half", o, lit=0.9)
        if not end:
            q = mirrored(o)
            shade(q, 25)
            q["mapped"] = 1
            t.put("Half", q, lit=0.9)
    edges = [0.098] + [v for x in sorted(x for x in legs if x > 0.12) for v in (x - 0.092, x + 0.092)] + [bx - notch - 0.022]
    if min(legs) < 0.12:
        edges = [0.12] + edges[1:]
    for x0, x1 in zip(edges[::2], edges[1::2]):
        if x1 - x0 > 0.10:
            panel(x0, x1)
    ends = by - notch - 0.022
    panel(-ends, -0.012, True)
    panel(0.012, ends, True)
    # Legs: a square block, then turned, with reeds on the bulb.
    turned(t, mats, low, open_above=min(legs) < 0.05)
    t.legs = []
    for x in legs:
        t.legs += [(x, ly, 0), (x, -ly, -90), (-x, -ly, 180), (-x, ly, 90)] if x > 0.05 else [(0.0, ly, 0), (0.0, -ly, 180)]
    # Nets and runners.
    for o in net("net", 0.0455, -0.036, -0.158, mats["net"], around=8, steps=4):
        t.put("Net", o, lit=0.8)
    t.put("Net", lathe("netring", [(0.0480, -0.040), (0.0496, -0.043), (0.0480, -0.047), (0.0452, -0.045)], mats["plate"],
        sides=10,
        closed=True, smooth=60), lit=1.0)
    t.put("Net", lathe("netfoot", [(0.0345, -0.1535), (0.0380, -0.1570), (0.0360, -0.1665), (0.0325, -0.1620)],
        mats["leather"], sides=12,
        closed=True, smooth=60), lit=1.0)
    runner(t, mats)
    t.nets = [(p["liner"]["c"], 1.0, 0) for p in t.t["pockets"]]
    s = t.t["spots"]
    d = t.t["lines"]["D"]
    x = d["c"][0]
    bend_ = arc(d["c"], d["r"], 90 + 0.1, 270 - 0.1, 4)
    # So near to the straight line its strip is only as wide as the line, or it would cover that one.
    wide = math.degrees(0.0075 / d["r"])
    bend_ = [bend_[0], arc(d["c"], d["r"], 90 + wide, 90 + wide)[0]] + bend_[2:-2] + [arc(d["c"], d["r"], 270 - wide,
        270 - wide)[0], bend_[-1]]
    t.paint("common", [t.across_line(x), t.bent_line("bow", bend_, thin=(0, 1, len(bend_) - 2,
        len(bend_) - 1))] + [t.dot(s[k]) for k in ("yellow",
        "green", "brown", "blue", "pink", "black")])
    return t


def half_round(d0, d1, base, out, points):
    """A bead of a turned leg: half a circle from d0 to d1 (down the leg), from the radius base out to out."""
    ways = [math.pi * k / (points - 1) for k in range(points)]
    return [((d0 + d1) / 2 - (d1 - d0) / 2 * math.cos(a), base + (out - base) * math.sin(a)) for a in ways]


def hollow(d0, r0, d1, r1, points):
    """And the hollow between two of them: a quarter of a circle that runs out steeply at its wide end."""
    ways = [math.pi / 2 * k / (points - 1) for k in range(points)]
    return [(d0 + (d1 - d0) * (1 - math.cos(a)), r0 - (r0 - r1) * math.sin(a)) for a in ways]


def turned(t, mats, low, open_above=False):
    """open_above: one of these legs stands under a middle pocket, where one looks down on its block."""
    foot = t.floor
    block = 0.086
    square = tag(round_profile([(-block, -block), (block, -block), (block, block), (-block, block)], 0.006, 1), "e")
    t.put("Leg", solid("block", square, [(low - 0.052, {"e": 0.010}), (low - 0.049, {"e": 0.003}),
        (low - 0.044, {"e": 0.0}), (low + 0.002,
        {"e": 0.0})], mats["body"], top=open_above, bottom=True), grain="z", lit=0.9)
    z0 = low - 0.050
    high = z0 - foot
    scale = (high - 0.040) / 0.415
    few, many = (16, 24) if open_above else (14, 24)
    above = half_round(0.0, 0.025, 0.069, 0.080, 5) + hollow(0.026, 0.067, 0.047, 0.055, 4)[:-1] + half_round(0.047,
        0.071, 0.055, 0.071, 6)
    above += [(0.0720, 0.0600), (0.080, 0.0600)]
    bulb_ = [(0.080, 0.0600), (0.098, 0.0745), (0.128, 0.0860), (0.172, 0.0860), (0.226, 0.0690), (0.268, 0.0510),
        (0.284, 0.0460)]
    below = [(0.284, 0.0460)] + half_round(0.2885, 0.3185, 0.046, 0.0595, 6) + [(0.319, 0.0450), (0.4100, 0.0610)]
    for prof, sides, flutes in ((above, few, 0), (bulb_, many, 12), (below, few, 0)):
        verts = []
        for d, r in prof:
            deep = 0.095 * max(0.0, min(1.0, (d - 0.082) / 0.030)) * max(0.0, min(1.0, (0.282 - d) / 0.040)) if flutes else 0.0
            for k in range(sides):
                a = 2 * math.pi * k / sides
                rr = r * (1 - deep * (k % 2))
                verts.append((rr * math.cos(a), rr * math.sin(a), z0 - d * scale))
        faces = [(i * sides + (k + 1) % sides, i * sides + k, (i + 1) * sides + k,
            (i + 1) * sides + (k + 1) % sides) for i in range(len(prof) - 1) for k in range(sides)]
        t.put("Leg", from_mesh("turned", verts, faces, mats["body"], smooth=60 if flutes else 80), grain="z", lit=1.0)
    t.put("Leg", lathe("shoe", [(0.054, foot), (0.059, foot + 0.006), (0.060, foot + 0.015), (0.066, foot + 0.030),
        (0.060, foot + 0.041)], mats["plate"],
        sides=few, smooth=50), lit=0.8)


RUN = (0.300, 0.058)  # A runner's length and how far it falls.


def runner(t, mats):
    """Two brass rods under each net on which the balls roll out to the side and wait. They are hooked over the net's ring
    and hang from the frame."""
    c, m = t.pocket["corner_foot_left"]["liner"]["c"], t.pocket["middle_left"]["liner"]["c"]
    y = m[1]  # Far enough from the frame for a ball between.
    z, r, plate_z = -0.196, 0.0034, -0.190
    for name, x0, way, y0, hangs in (("corner", c[0], -1, c[1], (0.40, 0.93)), ("middle", 0.0, 1, m[1], (0.54, 0.93))):
        long, fall = RUN
        b, slope = x0 + way * (long + 0.020), fall / (long + 0.06)
        down = lambda x: z - max(0.0, (x - x0) * way + 0.022) * slope
        for sy in ((1, -1) if name == "corner" else (1,)):
            parts = []
            for off in (-0.0185, 0.0185):
                # Over the ring from inside, down behind it, forward under it, and out to the side in a straight line.
                p = [(x0 - way * a, sy * (y0 + off), h) for a, h in ((0.0238, -0.1590), (0.0258, -0.1512),
                    (0.0360, -0.1512), (0.0385, -0.1600),
                    (0.0385, -0.1790), (0.0345, -0.1915))]
                aside = ((-0.022, 0), (0.014, 0.12), (0.045, 0.5), (0.076, 0.88), (0.108, 1)) if y != y0 else ((-0.022, 0),)
                p += [(x0 + way * a, sy * (y0 + (y - y0) * k + off), down(x0 + way * a)) for a, k in aside]
                end = down(b)
                p += [(b - way * 0.004, sy * (y + off), down(b - way * 0.004)),
                    (b + way * 0.010, sy * (y + off * 0.94), end + 0.0070),
                    (b + way * 0.013, sy * (y + off * 0.62), end + 0.040)]
                p.append(tuple(Vector(p[-1]) + (Vector(p[-1]) - Vector(p[-2])).normalized() * r * 0.7))
                o = sweep("rod", p, [(r * math.cos(2 * math.pi * k / 6),
                    r * math.sin(2 * math.pi * k / 6)) for k in range(6)], mats["plate"],
                    up=(0, 1, 0), scale=[0.75] + [1.0] * (len(p) - 2) + [0.55], smooth=80)
                parts.append(strip(o, len(p), 6))
            for share in hangs:  # What they hang on: a strap under both, screwed to the frame.
                x = x0 + way * long * share
                zz = down(x)
                # There the frame is flat, or one of its panels stands out.
                on = t.hy + (0.0190 if name == "corner" else 0.0252)
                hang_ = [(x, sy * (y + 0.0200), zz - 0.0005), (x, sy * (y + 0.0135), zz - r - 0.0030),
                    (x, sy * (y - 0.0135), zz - r - 0.0030),
                    (x, sy * (y - 0.0215), zz + 0.0020), (x, sy * (on + 0.0032), plate_z - 0.011),
                        (x, sy * (on + 0.0030), plate_z + 0.004)]
                parts.append(sweep("hanger", hang_, [(0.004, 0.0012), (-0.004, 0.0012), (-0.004, -0.0012),
                    (0.004, -0.0012)], mats["plate"],
                    up=(1, 0, 0), smooth=40))
                back = solid("hangplate", tag([(-0.012, -0.007), (0.012, -0.007), (0.012, 0.007), (-0.012, 0.007)], "e"),
                    [(0.0, {}), (0.0020, {"e": 0.0004})], mats["plate"], smooth=30)
                heads = [lathe("head", [(0.0028, 0.0019), (0, 0.0036)], mats["plate"], sides=6, smooth=80,
                    at=(q, 0, 0)) for q in (-0.0082, 0.0082)]
                for o in [back] + heads:
                    bake_place(o)
                    o.data.transform(Matrix.Translation((x, sy * on, plate_z)) @ Matrix(((-sy, 0, 0), (0, 0, sy),
                        (0, 1, 0))).to_4x4())
                    o.data.update()
                    parts.append(o)
            stop = cylinder("stop", 0.0120, 0.005, mats["leather"], sides=9, axis="x",
                at=(b + way * 0.0128, sy * y, down(b) + 0.034))
            parts.append(bake_place(stop))
            for o in parts:
                t.put("Half", o, lit=0.8)
    t.runner = (y, z, RUN)


def carom(key, mats):
    """Three-cushion: no pockets, wide walnut boards with mitred corners, a black body and two broad feet."""
    z1 = 0.045
    rail = [(-0.034, 0.012), (-0.034, 0.003), (-0.0325, 0.0008), (-0.030, 0.0), (0.0385, 0.0), (0.0412, 0.0005),
        (0.0434, 0.0019),
        (0.0445, 0.0036), (z1, 0.0060)]
    t = Table(key, mats, {"rail": rail})
    t.bed()
    t.cushions()
    xi, yi, xo, yo, r = t.hx + t.b, t.hy + t.b, t.hx + t.w, t.hy + t.w, t.r
    rings, keep = t.rings(rail), {"in": z1 - 0.0022, "mitre": 9}
    a, b = arc((xo - r, yo - r), r, 45, 90, 15), arc((xo - r, yo - r), r, 0, 45, 15)
    long = [(-xi, yi, "in"), (xi, yi, "mitre")] + tag(a, "out")
    left = [(-x, y) for x, y in reversed(a)]
    long += tag(left[:-1], "out") + [(*left[-1], "mitre")]
    for o in (long, flip(long)):
        t.put("Top", solid("rail", o, rings, mats["wood"], keep=keep), grain="x", lit=2.2)
    short = [(xi, yi, "in"), (xi, -yi, "mitre")] + tag([(x, -y) for x, y in reversed(b)], "out") + tag(b[:-1],
        "out") + [(*b[-1], "mitre")]
    for s in (1, -1):
        o = [(s * x, s * y, k) for x, y, k in short]
        t.put("Top", solid("rail", o, rings, mats["wood"], keep=keep), grain="y", lit=2.2)
    # The joints: a dark hairline over the boards and down their edge. As a real gap it would be finer than a pixel of light.
    way = [(xi + 0.0014, yi + 0.0014, z1 + 0.0001)]
    for z, d in reversed(rail[2:]):
        out = (r - d + 0.0001) * math.sqrt(0.5)
        way.append((xo - r + out, yo - r + out, z + 0.0001))
    for sx, sy in ((1, 1), (-1, 1), (-1, -1), (1, -1)):
        verts = [(sx * (x + k), sy * (y - k), z) for x, y, z in way for k in (-0.00018, 0.00018)]
        seam = from_mesh("seam", verts, [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(len(way) - 1)],
            mats["dark"], smooth=60)
        if seam.data.polygons[0].normal.z < 0:
            seam.data.flip_normals()
        t.put("Top", seam, lit=0.5)
    t.sights()
    path = [(0.0, -yo)] + arc((xo - r, -yo + r), r, -90, 0, 15) + arc((xo - r, yo - r), r, 0, 90, 15) + [(0.0, yo)]
    t.put("Half", band("shadow", path, [(0.030, -0.0505), (0.016, -0.0505), (0.016, -0.0335), (0.010, -0.0335)],
        mats["plate"]), lit=1.2)
    x1, y1 = xo - 0.006, yo - 0.006
    face = [(-0.315, 0.085, 0.010), (-0.311, 0.081, 0.014), (-0.082, 0.006, 0.030), (-0.074, 0.001, 0.033),
        (-0.056, 0.0, 0.034),
        (-0.0515, 0.002, 0.032), (-0.050, 0.006, 0.028), (-0.050, 0.020, 0.014)]
    t.put("Half", loft("body", [(z, half_box(x1 - d, y1 - d, r, 15)) for z, d, r in face], mats["body"], open_side=True),
        lit=0.9)
    x2 = t.hx - 0.38
    fx, fy = 0.245, t.hy - 0.150
    square = tag(round_profile([(-fx, -fy), (fx, -fy), (fx, fy), (-fx, fy)], 0.045, 5), "e")
    foot = solid("foot", square, [(t.floor + 0.045, {"e": 0.050}), (t.floor + 0.049, {"e": 0.047}), (-0.330, {"e": 0.0}),
        (-0.314,
        {"e": 0.0})], mats["body"], top=False, bottom=True)
    plinth = solid("plinth", square, [(t.floor, {"e": 0.062}), (t.floor + 0.045, {"e": 0.062})], mats["plate"], top=False)
    trim = solid("trim", square, [(-0.3365, {"e": 0.001}), (-0.3355, {"e": -0.0018}), (-0.3215, {"e": -0.0018}),
        (-0.3205, {"e": 0.001})],
        mats["plate"], top=False)
    for o, lit in ((foot, 0.7), (plinth, 0.7), (trim, 0.8)):
        o.location = (x2, 0, 0)
        t.put("Half", bake_place(o), grain="z", lit=lit)
    s = t.t["spots"]
    t.paint("common", [t.dot(s[k]) for k in ("foot", "centre", "head", "start_left", "start_right")])
    t.legs, t.nets = [], []
    return t


# ---------- Lamps ----------

def lamp3():
    """A brass tube with three shades: dark green outside, white inside."""
    g = {}

    def put(group, o, lit=1.0, grain=None):
        o["lit"] = lit
        if grain:
            o["grain"] = grain
        g.setdefault(group, []).append(o)

    z = LAMP
    outer = [(0.1890, 0.0040), (0.1905, 0.0), (0.1935, 0.0), (0.1950, 0.0040), (0.1938, 0.0075), (0.1885, 0.0300),
        (0.1770, 0.0620),
        (0.1580, 0.0940), (0.1310, 0.1220), (0.0980, 0.1430), (0.0660, 0.1550), (0.0430, 0.1590)]
    inner = [(0.0, 0.1500), (0.0600, 0.1490), (0.0960, 0.1390), (0.1290, 0.1180), (0.1555, 0.0905), (0.1745, 0.0600),
        (0.1860, 0.0290),
        (0.1890, 0.0040)]
    put("Shade", lathe("shade", [(r, z + h) for r, h in outer], green, sides=48, smooth=50), 1.0)
    put("Shade", lathe("inside", [(r, z + h) for r, h in inner], white, sides=48, smooth=60), 0.8)
    turn_out(g["Shade"][1])
    cap = [(0.0445, 0.1575), (0.0470, 0.1600), (0.0470, 0.1660), (0.0430, 0.1700), (0.0400, 0.1860), (0.0330, 0.1940),
        (0.0200, 0.1985),
        (0.0130, 0.2060), (0.0110, 0.2150), (0.0110, 0.2900), (0.0150, 0.2930), (0.0165, 0.2990)]
    put("Shade", look_out(lathe("cap", [(r, z + h) for r, h in cap], brass, sides=28, smooth=45)), 1.0)
    round_ = [(0.0440 * math.cos(math.radians(a)), z + 0.0930 + 0.0440 * math.sin(math.radians(a))) for a in (-70, -50,
        -30, -10, 10, 30, 44)]
    glass = lathe("bulb", [(0.0, z + 0.0490)] + round_ + [(0.0262, z + 0.1300), (0.0215, z + 0.1365),
        (0.0195, z + 0.1420), (0.0190, z + 0.1490)], bulb,
        sides=24, smooth=80)
    own(glass, lambda p, v: (0.5, min(0.98, max(0.02, (glass.data.vertices[v].co.z - z - 0.0490) / 0.100))))
    put("Shade", glass, 0.5)
    tube, high = z + 0.312, CEILING + T["pool_9ft"]["floor_z"]
    long = PITCH + 0.120
    put("Bar", bake_place(cylinder("tube", 0.0125, 2 * long, brass, sides=20, axis="x", at=(0, 0, tube), bevel=0.001,
        segments=1)), 1.0, "x")
    for s in (-1, 1):
        ball = lathe("ball", [(0.0125, 0.0), (0.0170, 0.002), (0.0180, 0.007), (0.0140, 0.011), (0.0120, 0.016),
            (0.0170, 0.022),
            (0.0215, 0.032), (0.0200, 0.043), (0.0120, 0.052), (0.0, 0.056)], brass, sides=20, smooth=50)
        ball.data.transform(Matrix.Translation((s * long, 0, tube)) @ Matrix.Rotation(s * math.pi / 2, 4, "Y"))
        put("Bar", ball, 1.0)
        x = s * HANG3
        put("Bar", lathe("rod", [(0.0165, tube + 0.004), (0.0175, tube + 0.012), (0.0150, tube + 0.020),
            (0.0085, tube + 0.028), (0.0055,
            tube + 0.040), (0.0055, high + SPARE)], brass, sides=16, smooth=45, at=(x, 0, 0)), 0.9)
        put("Rose", rose(x), 1.0)
        put("Bar", bake_place(lathe("sleeve", [(0.0128, -0.021), (0.0160, -0.020), (0.0165, -0.017), (0.0165, 0.017),
            (0.0160, 0.020),
            (0.0128, 0.021)], brass, sides=20, axis="x", smooth=45, at=(x, 0, tube))), 1.0)
    for x in (-PITCH, 0, PITCH):
        put("Bar", bake_place(lathe("sleeve", [(0.0128, -0.017), (0.0155, -0.016), (0.0170, -0.010), (0.0170, 0.010),
            (0.0155, 0.016),
            (0.0128, 0.017)], brass, sides=20, axis="x", smooth=45, at=(x, 0, tube))), 1.0)
    for o in g["Bar"]:
        bake_place(o)
    return g


SPARE = 0.045                       # So far the rods go on into the ceiling, since the tables are not all of one height.


def rose(x):
    """What hides the hole in the ceiling: it slides on the rod. Height 0 is the ceiling; its rim goes 1 mm into the wood."""
    return bake_place(lathe("rose", [(0.0056, -0.0560), (0.0100, -0.0540), (0.0120, -0.0480), (0.0150, -0.0440),
        (0.0360, -0.0400), (0.0480, -0.0300),
        (0.0520, -0.0120), (0.0520, 0.0010)], brass, sides=28, smooth=45, at=(x, 0, 0)))


def turn_out(o):
    o.data.flip_normals()
    return o


def lamp_long():
    """The canopy of a snooker table: green sheet with brass edges, white inside, with milky panes in a row."""
    g = {}

    def put(o, lit=1.0, grain=None, group="Canopy"):
        o["lit"] = lit
        if grain:
            o["grain"] = grain
        g.setdefault(group, []).append(bake_place(o))
        return o

    z, a, b = LAMP, LONG[0], LONG[1]
    rect = lambda x, y, r=0.02: tag(round_profile([(-x, -y), (x, -y), (x, y), (-x, y)], r, 3), "e")
    outline = rect(a, b)
    bowed = [(z + 0.034, {"e": 0.0}), (z + 0.046, {"e": 0.002})]
    for k in range(7):  # The four sheets are bowed out by 8 mm, as rolled sheets are: a flat one mirrors like a window pane.
        f = k / 6
        b_ = 0.008 * 4 * f * (1 - f)
        bowed.append((z + 0.056 + 0.102 * f + 0.864 * b_, {"e": 0.010 + 0.175 * f - 0.504 * b_}))
    put(solid("sheet", outline, bowed + [(z + 0.1655, {"e": 0.203}), (z + 0.168, {"e": 0.215})], sheet, smooth=40), 1.0)
    put(band("edge", [(x, y) for x, y, _ in outline], [(0.0125, z + 0.0035), (0.0120, z + 0.0010), (0.0100, z),
        (0.0010, z), (-0.0014,
        z + 0.0014), (-0.0024, z + 0.0050), (-0.0010, z + 0.0090), (0.0, z + 0.0110), (0.0, z + 0.0290), (-0.0016, z + 0.0310),
        (-0.0022, z + 0.0350), (-0.0010, z + 0.0385), (0.0020, z + 0.0395)], brass, closed=True, smooth=35),
        0.4)  # The longest strip: it sets the scale for all.
    # Inside, seen from below: white walls up to the panes, and thin bars between these.
    pane = z + 0.052
    put(turn_out(band("walls", [(x, y) for x, y, _ in outline], [(0.0125, z + 0.0035), (0.0260, pane),
        (0.0400, pane + 0.0005)], white,
        closed=True, smooth=30)), 0.4)
    x1, y1 = a - 0.026, b - 0.026
    put(from_mesh("panes", [(-x1, -y1, pane), (x1, -y1, pane), (x1, y1, pane), (-x1, y1, pane)], [(3, 2, 1, 0)], milk), 0.4)
    for k in range(1, 6):
        put(box("bar", (0.012, 2 * y1, 0.016), white, at=(-x1 + 2 * x1 * k / 6, 0, pane - 0.007), bevel=0.002, segments=1), 0.6)
    put(box("bar", (2 * x1, 0.012, 0.016), white, at=(0, 0, pane - 0.0075), bevel=0.002, segments=1), 0.6)
    high = CEILING + T["snooker_12ft"]["floor_z"]
    for sx in (-1, 1):
        x = sx * 0.86
        put(bake_place(cylinder("tube", 0.0095, 0.300, brass, sides=16, axis="y", at=(x, 0, z + 0.205), bevel=0.001,
            segments=1)), 1.0, "y")
        for sy in (-1, 1):
            put(lathe("foot", [(0.0170, z + 0.166), (0.0170, z + 0.171), (0.0100, z + 0.176), (0.0070, z + 0.182),
                (0.0070, z + 0.205),
                (0.0115, z + 0.207), (0.0125, z + 0.213), (0.0070, z + 0.219)], brass, sides=16, smooth=45,
                    at=(x, sy * 0.120, 0)), 1.0)
        put(lathe("rod", [(0.0165, z + 0.200), (0.0175, z + 0.210), (0.0150, z + 0.218), (0.0085, z + 0.226),
            (0.0055, z + 0.238),
            (0.0055, high + SPARE)], brass, sides=16, smooth=45, at=(x, 0, 0)), 0.9)
        put(rose(x), 1.0, group="Rose")
    return g


PITCH, HANG3 = 0.80, 0.42           # Where the shades of Lamp3 hang, and its rods.
LONG = (1.36, 0.37)                 # Half the length and width of the snooker lamp.


# ---------- Putting it together ----------

def map_wood(objs):
    """map_tiles, and wood drawn out along its grain."""
    map_tiles(objs)
    for o in objs:
        layer = o.data.uv_layers["tile"]
        uv = np.empty(len(o.data.loops) * 2, np.float32)
        layer.uv.foreach_get("vector", uv)
        uv = uv.reshape(-1, 2)
        which = np.empty(len(o.data.polygons), np.int32)
        o.data.polygons.foreach_get("material_index", which)
        count = np.empty(len(o.data.polygons), np.int32)
        o.data.polygons.foreach_get("loop_total", count)
        stretch = np.array([getattr(hbkit.ALL.get(m.name), "stretch", 1.0) for m in o.data.materials],
            np.float32)[np.repeat(which, count)]
        uv[:, 0] *= stretch
        layer.uv.foreach_set("vector", uv.reshape(-1))


def shifted(objs):
    """Every piece of wood is cut from another place of the board."""
    for k, o in enumerate(objs):
        if "shift" not in o and any(m.name in ("mahogany", "walnut", "espresso", "brass", "satin") for m in o.data.materials):
            o["shift"] = (0.377 * k % 1.0, 0.618 * k % 1.0)


def merged(name, objs, parent):
    activate(*objs)
    bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    o.name = o.data.name = name
    o.parent = parent
    m = o.modifiers.new("w", "WEIGHTED_NORMAL")
    m.keep_sharp, m.weight = True, 60
    return apply(o)


def light_from(o, source):
    """Marks on the cloth take their light from the cloth's own place in the picture."""
    from mathutils.bvhtree import BVHTree
    from mathutils.interpolate import poly_3d_calc
    me, uv = source.data, source.data.uv_layers["light"].uv
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(p.vertices) for p in me.polygons])
    layer = o.data.uv_layers.get("light") or o.data.uv_layers.new(name="light")
    for loop in o.data.loops:
        at, _, k, _ = tree.find_nearest(o.data.vertices[loop.vertex_index].co)
        p = me.polygons[k]
        share = poly_3d_calc([me.vertices[i].co for i in p.vertices], at)
        layer.uv[loop.index].vector = sum((uv[l].vector * s for l, s in zip(p.loop_indices, share)), Vector((0, 0)))


def assemble(t, size, unwrap):
    """Many parts to a few shapes in the room's axes. Returns what gets light, and everything that belongs to the table."""
    key = t.key
    root = empty(key)
    parts = [o for g in t.groups.values() for o in g]
    shifted(parts)
    map_wood([o for o in parts if not o.get("mapped")])
    taken(parts)
    for o in parts + [o for shapes in t.marks.values() for o in shapes]:
        o.data.transform(TURN)
        o.data.update()
        if o.get("mapped"):
            o.data.uv_layers.active = o.data.uv_layers["tile"]
    if unwrap:
        unwrap_light(parts, size, margin=2, turns="CARDINAL")
    for o in parts:
        settle(o)
    lit, every = [], []
    count = {}
    for g, objs in t.groups.items():
        for o in objs:
            word = g + " " + o.name.split(".")[0].split("_")[0]
            count[word] = count.get(word, 0) + triangles([o])
            folds = wrong_way(o)
            if folds:
                print(f"HB fold in {key} {word}: {len(folds)}, such as {folds[:3]} (x, y, z, mm2)")
    print(f"HB parts of {key}: " + ", ".join(f"{k} {v}" for k, v in sorted(count.items(), key=lambda q: -q[1])[:16]))
    made = {g: merged(f"{key}_{g}", objs, root) for g, objs in t.groups.items()}
    for o in made.values():
        o["light"] = SHORT[key] + "-*"
    lit += list(made.values())

    def again(o, name, at, turn, size_=1.0):
        q = link(bpy.data.objects.new(name, o.data), root)
        q["light"] = o["light"]
        q.location, q.rotation_euler, q.scale = TURN @ Vector((*at, 0)), (0, 0, math.radians(turn)), (size_, size_, 1)
        return q

    every += lit
    if "Half" in made:
        made["Half"].name = f"{key}_HalfA"
        every.append(again(made["Half"], f"{key}_HalfB", (0, 0), 180))
    for word, spots in (("Leg", [((x, y), a, 1.0) for x, y, a in t.legs]), ("Net", [(c, a, s) for c, s, a in t.nets])):
        if word in made:
            (at, a, s), first = spots[0], made[word]
            first.location, first.rotation_euler, first.scale = TURN @ Vector((*at, 0)), (0, 0, math.radians(a)), (s, s, 1)
            first.name = f"{key}_{word}1"
            every += [again(first, f"{key}_{word}{k + 2}", at, a, s) for k, (at, a, s) in enumerate(spots[1:])]
    for game, shapes in t.marks.items():
        map_tiles(shapes)
        taken(shapes)
        if unwrap:
            for o in shapes:
                simple_faces(o)
                light_from(o, made["Bed"])
        o = merged(f"Marks_{key}_{game}", shapes, root)
        o["light"] = SHORT[key] + "-*"
        every.append(o)
    t.root, t.made, t.every, t.lit = root, made, every, lit
    return t


SHORT = {"pool_9ft": "t9", "pool_8ft": "t8", "english_7ft": "t7", "snooker_12ft": "s12", "snooker_9ft": "s9",
    "carom_10ft": "c10"}


def check(t):
    """How far the shape is from the physics: a cut through the cushions at the height where balls touch them, against the
    outline in the json."""
    h, back, segs = t.t["cushion"]["contact_height"], TURN.inverted(), []
    bpy.context.view_layer.update()
    for o in t.every:
        if o.name.startswith("Marks") or not any(m and m.name == t.mats["cloth"].name for m in o.data.materials):
            continue
        m = back @ o.matrix_world
        co = [m @ v.co for v in o.data.vertices]
        for p in o.data.polygons:
            if o.data.materials[p.material_index].name != t.mats["cloth"].name:
                continue
            v = [co[i] for i in p.vertices]
            cut = []
            for a, b in zip(v, v[1:] + v[:1]):
                if (a.z - h) * (b.z - h) < 0 or (abs(a.z - h) < 1e-7) != (abs(b.z - h) < 1e-7):
                    cut.append(a.lerp(b, max(0.0, min(1.0, (h - a.z) / (b.z - a.z)))))
                elif abs(a.z - h) < 1e-7 and abs(b.z - h) < 1e-7:
                    segs.append((a.x, a.y, b.x, b.y))
            if len(cut) >= 2:  # A round-cornered end can be crossed more than twice: every second piece lies on it.
                way = max((q - cut[0] for q in cut[1:]), key=lambda q: q.length)
                cut.sort(key=lambda q: q.dot(way))
                cut = [q for i, q in enumerate(cut) if i == 0 or (q - cut[i - 1]).length > 1e-7]
                for a, b in zip(cut, cut[1:]):
                    segs.append((a.x, a.y, b.x, b.y))
    s = np.array(segs)
    worst, where = 0.0, None
    for c in t.t["cushions"]:
        o, nose = Vector(c["outward"]), Vector(c["nose"][0])
        for q in c["pieces"]:
            pts = arc(q["c"], q["r"], q["a0"], q["a1"], 2.0) if q["t"] == "arc" else [tuple(Vector(q["a"]).lerp(Vector(q["b"]),
                k / 24)) for k in range(25)]
            for x, y in pts:
                if (Vector((x, y)) - nose).dot(o) > t.b - (0.004 if q["part"] == "facing" else 0.001):
                    continue  # No ball gets there: the last 3 mm of the American cut are rounded off before the wood.
                d = s[:, 2:] - s[:, :2]
                f = np.clip(((x - s[:, 0]) * d[:, 0] + (y - s[:, 1]) * d[:, 1]) / np.maximum((d * d).sum(1), 1e-12), 0, 1)
                gap = np.hypot(s[:, 0] + d[:, 0] * f - x, s[:, 1] + d[:, 1] * f - y).min()
                if gap > worst:
                    worst, where = gap, (round(x, 4), round(y, 4), q["part"])
    text = f"HB check {t.key}: noses, facings and jaws at {h * 1000:.2f} mm: largest gap {worst * 1000:.3f} mm at {where}"
    if t.pocket:  # The slate's edge, and the leathers.
        bed = [back @ v.co for v in t.made["Bed"].data.vertices]
        top = np.array([v[:2] for v in bed if abs(v.z) < 1e-6])
        off = [0.0]
        for p in t.t["pockets"]:
            for q in p["fall_line"]:
                pts = arc(q["c"], q["r"], q["a0"], q["a1"], 3.0) if q["t"] == "arc" else [q["a"], q["b"]]
                path = np.array([[*v[0]] for v in t.lip(p)])
                for x, y in pts:
                    a, d = path[:-1], path[1:] - path[:-1]
                    f = np.clip(((np.array([x, y]) - a) * d).sum(1) / (d * d).sum(1), 0, 1)
                    off.append(np.hypot(*(a + d * f[:, None] - np.array([x, y])).T).min())
        text += f"; line of the fall {max(off) * 1000:.3f} mm, {len(top)} corners on it"
    print(text)


def check_box(t):
    """The English table keeps its dark inside to itself: at the corners, looked at level or from above, nothing of it comes out
    through the wood."""
    from mathutils.bvhtree import BVHTree
    verts, faces, of, back = [], [], [], TURN.inverted()
    for me in (t.made["Half"].data, t.made["Bed"].data):
        n = len(verts)
        verts += [back @ v.co for v in me.vertices]
        faces += [tuple(n + k for k in p.vertices) for p in me.polygons]
        of += [me.materials[p.material_index].name for p in me.polygons]
    tree, seen, bad = BVHTree.FromPolygons(verts, faces), 0, []
    for side in (-1, 1):
        for up in (0, 15, 30, 50):
            for around in range(4, 88, 2):
                a, e = math.radians(around), math.radians(up)
                way = Vector((math.cos(a) * math.cos(e), side * math.sin(a) * math.cos(e), math.sin(e)))
                for z in np.arange(-0.34, -0.04, 0.004):
                    for aside in (-0.05, -0.025, 0.0, 0.025, 0.05):
                        at = Vector((t.hx - 0.05 - aside * math.sin(a), side * (t.hy - 0.05 + aside * math.cos(a)), z))
                        hit, _, k, _ = tree.ray_cast(at + way * 0.6, -way)
                        seen += hit is not None
                        if hit is not None and of[k] == t.mats["dark"].name:
                            # Into a pocket one may see it. But there is no outer side of the box behind it then.
                            _, normal, k, _ = tree.ray_cast(hit - way * 0.0001, -way, 0.10)
                            if normal is not None and of[k] == t.mats["body"].name and normal.dot(way) > 0:
                                bad.append(tuple(round(c, 3) for c in hit))
    print(f"HB check {t.key}: in {len(bad)} of {seen} looks at the corners of the box its dark inside comes through {bad[:3]}")


def wrong_way(o):
    """Triangles that look the other way than their shading: a fold in the shape. In the game one looks through them."""
    me, found = o.data, []
    me.calc_loop_triangles()
    for t in me.loop_triangles:
        if t.area > 5e-9 and sum((me.corner_normals[k].vector for k in t.loops), Vector()).dot(t.normal) <= 0:
            found.append((*(round(c, 3) for c in t.center), round(t.area * 1e6, 2)))
    return found


def triangles(objs):
    return sum(len(p.vertices) - 2 for o in objs for p in o.data.polygons)


def build(key):
    line = {"pool_9ft": blue, "pool_8ft": teal, "english_7ft": royal, "carom_10ft": blue}.get(key, baize)  # Carom has none.
    pool = {"leather": hide, "dark": dark, "sight": pearl, "line": LINES[line.name], "spot": spot}
    if key == "pool_9ft":
        return american(key, {**pool, "cloth": blue, "wood": lacquer, "body": graphite, "plate": satin}, "square")
    if key == "pool_8ft":
        return american(key, {**pool, "cloth": teal, "wood": espresso, "body": espresso, "plate": satin}, "square")
    if key == "english_7ft":
        return english(key, {**pool, "leather": black, "cloth": royal, "wood": walnut, "body": walnut, "plate": satin})
    if key == "carom_10ft":
        return carom(key, {**pool, "cloth": deep, "wood": walnut, "body": graphite, "plate": satin})
    mats = {**pool, "leather": tan, "stitch": stitch, "cloth": baize, "wood": mahogany, "body": mahogany, "plate": brass,
        "net": string}
    return snooker(key, mats, [T[key]["length"] / 2 - 0.205,
        0.545] if key == "snooker_12ft" else [T[key]["length"] / 2 - 0.205, 0.0])


# ---------- The shelf at the foot, where the potted balls lie ----------

TRAY = 128                          # Pixels of a shelf's picture of light.
BALL = {"pool": 0.028575, "english": 0.0254, "snooker": 0.02625}  # Their radius.
# Where the balls lie, as PoolLookSums.TryTray has it (a test there compares the packed shelf with it). low: the lowest point
# of a ball under the cloth. out: its inner side, beyond the rail's outer edge; below 0 it lies under the rail.
LIES = {"pool": (0.114, -0.012), "english": (0.104, -0.012), "snooker": (0.120, -0.020)}
GAP = 0.001                         # Between two balls.
SLOPE = 0.05                        # The floor falls towards the front, so that they stay there.
BACK = 1.6                          # What the balls themselves throw back into it. It is painted without them.
# No lamp reaches the shelf of these three. An eye gets used to such a shadow when it looks there, a picture doesn't: so the
# places around the balls get more. PoolLookSums.TrayShade has the balls' own share.
DEEP = {"pool_9ft": 4.8, "pool_8ft": 4.8, "snooker_12ft": 4.8}
SQUEEZED = 0.30                     # Light changes slowly along the shelf: there its picture is coarser.


def in_tray(t):
    """The radius of the balls that lie there, how far out and how high their middle row stands, and half its length."""
    (low, out), r = LIES[t.t["ball"]], BALL[t.t["ball"]]
    return r, out + r, -low, ((2 * r + GAP) * (20.5 if t.t["ball"] == "snooker" else 15) + 2 * r) / 2


def level(name, x, half, section, mat, lids=False, smooth=40):
    """A moulding across the table's end. section: [(out from x, z)], from below over the front to the top and on inwards."""
    o = band(name, [(x, -half), (x, half)], [(-u, z) for u, z in section], mat, lids=lids, smooth=smooth)
    uv = np.empty(len(o.data.loops) * 2, np.float32)
    o.data.uv_layers["strip"].uv.foreach_get("vector", uv)
    uv = uv.reshape(-1, 2)
    uv[:, 0] = np.where(uv[:, 0] > 0.5, 1 + (uv[:, 0] - 1) * SQUEEZED, uv[:, 0])
    o.data.uv_layers["strip"].uv.foreach_set("vector", uv.ravel())
    return o


def upright(name, x, y, outline, rings, mat, hidden=(), smooth=50):
    """A flat piece that stands along the table: outline [(out from x, z)], seen from the left, counter-clockwise; rings: see
    solid(), from the side at y on towards -y. hidden: numbers of the edges that nobody sees."""
    points = [(u, z, "hid" if k in hidden else "e") for k, (u, z) in enumerate(outline)]
    o = solid(name, points, [(d, {"e": far_, "hid": 0.0}) for d, far_ in rings], mat, bottom=True, keep={"hid": 9}, smooth=smooth)
    # Its edge all around is one strip of light: cut into pieces, the round corner in front would show each of them.
    along, across = far(outline), roomy(rings, 0.0030)
    rows = [inward(points, [far_ if p[2] == "e" else 0.0 for p in points]) for _, far_ in rings]

    def place(p, v):
        co = o.data.vertices[v].co
        r = min(range(len(rings)), key=lambda k: abs(rings[k][0] - co.z))
        if all(abs(o.data.vertices[k].co.z - co.z) < 1e-5 for k in p.vertices):
            return None
        return along[min(range(len(points)), key=lambda k: (rows[r][k] - co.xy).length)], across[r]

    as_strip(o, place)
    o.data.transform(Matrix.Translation((x, y, 0)) @ Matrix.Rotation(math.pi / 2, 4, "X"))
    return o


def ease(a, b, steps):
    """From a to b, level at both ends."""
    return [(a[0] + (b[0] - a[0]) * k / steps, a[1] + (b[1] - a[1]) * (1 - math.cos(math.pi * k / steps)) / 2)
        for k in range(steps + 1)]


def bracket(x, y, back, front, high, low, lean, face, mat, wide=0.011):
    """A cast bracket under the shelf, on a plate with two screws. back, front: how far out; face: where the frame's skin is at
    the height `high`; lean: how far that goes in for each metre down."""
    skin = lambda z: face - (high - z) * lean
    toe, tip = (skin(low) + 0.0060, low), (front, high - 0.0045)
    arm = [(back, high + 0.004), (back, low + 0.002), (skin(low) + 0.001, low - 0.0015), (toe[0] - 0.001, low - 0.0015)]
    arm += [(tip[0] - (tip[0] - toe[0]) * math.cos(a), low + (tip[1] - low) * math.sin(a))
        for a in [math.pi / 2 * k / 4 for k in range(5)]]
    arm += [(front + 0.0015, high - 0.0025), (front + 0.0015, high + 0.004)]
    made = [upright("arm", x, y + wide / 2, arm, [(0, 0.0016), (0.0018, 0.0), (wide - 0.0018, 0.0), (wide, 0.0016)], mat,
        hidden=(0, len(arm) - 1), smooth=60)]
    tall, tilt = 0.034, math.atan(lean)
    way = Matrix((Vector((0, 1, 0)), Vector((math.sin(tilt), 0, math.cos(tilt))),
        Vector((math.cos(tilt), 0, -math.sin(tilt))))).transposed().to_4x4()
    middle = low + tall / 2 - 0.006
    at = Matrix.Translation((x + skin(middle), y, middle)) @ way
    edge = tag(round_profile([(-0.0145, -tall / 2), (0.0145, -tall / 2), (0.0145, tall / 2), (-0.0145, tall / 2)], 0.005, 1), "e")
    foot = solid("foot", edge, [(-0.0005, {"e": 0.0}), (0.0016, {"e": 0.0}), (0.0026, {"e": 0.0012})], mat, smooth=50)
    foot.data.transform(at)
    made.append(foot)
    for s in (-1, 1):
        head = lathe("screw", [(0.0030, 0.0022), (0.0, 0.0042)], mat, sides=7, smooth=180)
        head.data.transform(at @ Matrix.Translation((s * 0.0099, 0, 0)))
        made.append(head)
    return made


def slim(x, c, z, r, half, back, slot, mats):
    """The shelf of a pool table: a rail of its wood with a channel for the balls and a strip of metal let in, between two cast
    ends. c: the balls' middle and z: their lowest point; back: where its rear ends in the frame; slot: the dark slot behind
    them, from the rail down."""
    floor_ = lambda u: z + SLOPE * (c - u)
    e = c + math.sqrt((r + 0.0035) ** 2 - (r - 0.0118) ** 2) + 0.0002  # The middle of the round lip that the balls lie against.
    nose = [(e - 0.0073 + 0.011 * math.cos(math.radians(a)), z - 0.0015 + 0.011 * math.sin(math.radians(a)))
        for a in (-90, -67, -45, -22, 0)]
    lip = [(e + 0.0035 * math.cos(math.radians(a)), z + 0.0118 + 0.0035 * math.sin(math.radians(a)))
        for a in (0, 36, 72, 108, 144, 180)]
    made = [level("wood", x, half + 0.002, [(back, z - 0.0085)] + nose + [(e + 0.0025, z - 0.0010), (e + 0.0025, z + 0.0068),
        (e + 0.0035, z + 0.0076)] + lip + [(e - 0.0035, z + 0.0088)], mats["wood"], smooth=30)]
    made[0]["grain"] = "y"
    strip_ = level("strip", x, half + 0.002, [(e + 0.0022, z - 0.0008), (e + 0.0038, z - 0.0003), (e + 0.0043, z + 0.0007),
        (e + 0.0043, z + 0.0051), (e + 0.0038, z + 0.0061), (e + 0.0022, z + 0.0066)], mats["plate"], smooth=50)
    strip_["lit"] = 1.2
    bend = (e - 0.0135, floor_(e - 0.0135) + 0.0100)
    channel = [(bend[0] + 0.0100 * math.cos(math.radians(a)), bend[1] + 0.0100 * math.sin(math.radians(a)))
        for a in (0, -22, -45, -68, -90)]
    made += [strip_, level("channel", x, half + 0.002, channel + [(c, z), (slot[1][0], floor_(slot[1][0]))], mats["cloth"],
        smooth=60)]
    made[-1]["lit"] = 1.3
    made.append(level("slot", x, half + 0.002, [(slot[1][0], floor_(slot[1][0]) - 0.0005), slot[0]], mats["dark"]))
    made[-1]["lit"] = 0.5
    # The ends: low in front, and up under the rail behind the last ball.
    top = slot[0][1] - 0.0022
    curve = ease((e - 0.0008, z + 0.0195), (slot[0][0] + 0.0200, top), 8)
    outline = [(back, z - 0.0100)] + [(e - 0.0073 + 0.0135 * math.cos(math.radians(a)),
        z - 0.0015 + 0.0135 * math.sin(math.radians(a))) for a in (-90, -70, -52, -35, -18, 0)] + [(e + 0.0061,
        z + 0.0118), (e + 0.0054, z + 0.0152), (e + 0.0038, z + 0.0178), (e + 0.0016, z + 0.0192)] + curve + [(back, top)]
    end = upright("end", x, -half - 0.0010, outline, [(0, 0.0), (0.0058, 0.0), (0.0080, 0.0020)], mats["plate"],
        hidden=(len(outline) - 1,))
    return made + [end, mirrored(end)]


def tray(t):
    """What catches the potted balls at the foot of the table, from the foot's outer edge. Its light lies in a picture of its
    own, so that the tables' own light need not be worked out again for it."""
    r, c, z, half = in_tray(t)
    # Only the colours differ between the two tables for a kind of ball: see add_tray().
    mats = {**t.mats, "wood": espresso if t.mats["wood"] is lacquer else t.mats["wood"]}
    if t.t["ball"] == "snooker":
        parts = shelf(0.0, c, z, r, half, mats)
    elif t.t["ball"] == "english":
        parts = slim(0.0, c, z, r, half, -0.040, [(-0.0142, -0.0300), (-0.0302, z)], mats)
        for y in (-0.270, 0.270):
            parts += bracket(0.0, y, -0.050, c + 0.012, z - 0.0100, z - 0.0560, 0.2255, -0.0342, mats["plate"])
        parts += hatch(t, mats)
    else:
        parts = slim(0.0, c, z, r, half, -0.036, [(-0.0205, -0.0452), (-0.0205, z)], mats)
        for y in (-0.300, 0.0, 0.300):
            parts += bracket(0.0, y, -0.042, c + 0.012, z - 0.0100, z - 0.0560, 0.1303, -0.0303, mats["plate"])
    return parts


def hatch(t, mats):
    """At this end the balls lie on the shelf, so the hole below it, where they come out at the other end, is closed: a flap of
    the table's wood in a frame of metal, with a lock. It sits in the hole's rubber edge, and a little deeper than that."""
    outline = lambda x, y, r, n=2: round_profile([(-x, -y), (x, -y), (x, y), (-x, y)], r, n)
    ring = lambda name, points, rings, mat, smooth=40: solid(name, tag(points, "e"), [(z, {"e": d}) for z, d in rings], mat,
        smooth=smooth)
    wide, high = HOLE[1] / 2 - 0.002, HOLE[2] / 2 - 0.002
    made = [ring("rim", outline(wide, high, 0.009), [(0.0010, 0.0), (0.0040, 0.0), (0.0048, 0.0010)], mats["plate"]),
        ring("flap", outline(wide - 0.0075, high - 0.0075, 0.004), [(0.0045, 0.0), (0.0058, 0.0), (0.0066, 0.0010)], mats["wood"])]
    lock = lathe("lock", [(0.0100, 0.0064), (0.0100, 0.0080), (0.0090, 0.0088), (0.0068, 0.0088), (0.0062, 0.0082), (0, 0.0082)],
        mats["plate"], sides=14, smooth=35)
    key = from_mesh("key", [(-0.0008, -0.0034, 0.0084), (0.0008, -0.0034, 0.0084), (0.0008, 0.0034, 0.0084),
        (-0.0008, 0.0034, 0.0084)], [(0, 1, 2, 3)], mats["dark"])
    lock["lit"] = 1.5
    made[0]["lit"], made[1]["lit"] = 0.8, 0.5
    made[1]["grain"] = "y"
    for o in made + [lock, key]:
        bake_place(o)
        o.data.transform(Matrix.Translation((-t.hx - t.w, 0, 0)) @ t.hole)
        o["hatch"] = 1
    return made + [lock, key]


def shelf(x, c, z, r, half, mats):
    """The shelf of a snooker table: a board of mahogany from the frame to under the rail's edge, lined with cloth, with a rail
    of brass on turned posts between two brass ends."""
    floor_ = lambda u: z + SLOPE * (c - u)
    thick, high = 0.0038, 0.0165  # The brass rail and its middle over the floor. The balls lie against it.
    rod = c + math.sqrt((r + thick) ** 2 - (r - high) ** 2) + 0.0002
    back, slot, margin = -0.134, -0.1232, z - 0.0012
    cove = [(c + 0.0290 - 0.0075 * math.cos(math.radians(a)), z - 0.0165 + 0.0065 * math.sin(math.radians(a)))
        for a in (0, 30, 60, 90)]
    bead = [(rod + 0.0022 + 0.0040 * math.cos(math.radians(a)), margin - 0.0040 + 0.0040 * math.sin(math.radians(a)))
        for a in (-90, -50, -15, 20, 55, 90)]
    board = level("board", x, half + 0.002, [(back, z - 0.0085), (c + 0.0195, z - 0.0165)] + cove + [(bead[0][0], z - 0.0100)]
        + bead + [(c + 0.0190, margin)], mats["wood"], smooth=35)
    board["grain"] = "y"
    lining = level("lining", x, half + 0.002, [(c + 0.0200, margin - 0.0002), (c + 0.0196, floor_(c + 0.0196)), (c, z),
        (slot, floor_(slot))], mats["cloth"], smooth=60)
    lining["lit"] = 0.9
    dark_ = level("slot", x, half + 0.002, [(slot, floor_(slot) - 0.0005), (slot, -0.0400)], mats["dark"])
    dark_["lit"] = 0.4
    bar = level("bar", x, half + 0.002, [(rod + thick * math.cos(math.radians(a)), z + high + thick * math.sin(math.radians(a)))
        for a in range(-90, 271, 36)], mats["plate"], smooth=60)
    bar["lit"] = 1.2
    made = [board, lining, dark_, bar]
    for k in range(-2, 3):
        post = lathe("post", [(0.0041, 0.0002), (0.0019, 0.0032), (0.0023, high - thick + 0.0022)],
            mats["plate"], sides=6, smooth=70)
        post.data.transform(Matrix.Translation((x + rod, k * half / 3, margin)))
        made.append(post)
    boss = [(rod + 0.0082 * math.cos(math.radians(a)), z + high + 0.0082 * math.sin(math.radians(a)))
        for a in (0, 32, 64, 96, 128)]
    sweep_ = ease((boss[-1][0] - 0.0060, z + high + 0.0030), (-0.070, z + 0.0140), 5)
    toe = [(rod - 0.0030 + 0.0112 * math.cos(math.radians(a)), z - 0.0070 + 0.0115 * math.sin(math.radians(a)))
        for a in (-90, -70, -50, -32, -15, 0)]
    outline = [(back, z - 0.0105), (c + 0.0140, z - 0.0185)] + toe + boss + sweep_ + ease((-0.082, z + 0.0150), (-0.116,
        z + 0.0570), 7) + [(back, z + 0.0570)]
    end = upright("end", x, -half - 0.0010, outline, [(0, 0.0), (0.0042, 0.0), (0.0060, 0.0016)], mats["plate"],
        hidden=(len(outline) - 1,))
    made += [end, mirrored(end)]
    for y, face in ((-0.410, -0.1248), (0.0, -0.1310), (0.410, -0.1248)):
        made += bracket(x, y, -0.140, c + 0.010, z - 0.0120, z - 0.0720, 0.0, face, mats["plate"], wide=0.012)
    return made


SHELVES = {}


def add_tray(t, size):
    """Puts the shelf together as <key>_Tray. The tables for one kind of ball have the same shape in other colours: it is in the
    file once, see once()."""
    kind = t.t["ball"]
    if kind not in SHELVES:
        parts = tray(t)
        shifted(parts)
        map_wood(parts)
        taken(parts)
        count = {}
        for o in parts:
            for p in wrong_way(o)[:3]:
                print(f"HB fold in the shelf for {kind}, {o.name}: {p}")
            word = o.name.split(".")[0]
            count[word] = count.get(word, 0) + triangles([o])
            o.data.transform(TURN)
            o.data.update()
        if size:
            unwrap_light(parts, size, margin=2, turns="CARDINAL")
        made = SHELVES[kind] = merged(f"Shelf_{kind}", parts, None)
        made["skip"], made.hide_render = 1, True
        print(f"HB shelf for {kind}: {triangles([made])} triangles: " + ", ".join(f"{k} {v}" for k, v in count.items()))
    o = link(bpy.data.objects.new(f"{t.key}_Tray", SHELVES[kind].data.copy()), t.root)
    o.data.name, o.location = o.name, TURN @ Vector((t.hx + t.w, 0, 0))
    now = {espresso.name: t.mats["wood"], blue.name: t.mats["cloth"], teal.name: t.mats["cloth"]}
    for i, m in enumerate(o.data.materials):
        if m.name in now:
            o.data.materials[i] = now[m.name].material
    o["light"] = SHORT[t.key] + "tray-*"
    for m in o.data.materials:
        LOOKS[f"{m.name}@{o['light']}"] = {**LOOKS[m.name], "quality_light": 80}
    o.hide_render = True
    bpy.context.view_layer.update()
    return o


def check_tray(t):
    """The balls in it: none may stand in the shelf or in the table."""
    from mathutils.bvhtree import BVHTree
    (r, c, z, half), x, text = in_tray(t), t.hx + t.w, []
    for word, objs in (("shelf", [t.tray]), ("table", [o for o in t.every if not o.name.startswith(("Marks_", "Shade_"))])):
        verts, faces = [], []
        for o in objs:
            n, m = len(verts), TURN.inverted() @ o.matrix_world
            verts += [m @ v.co for v in o.data.vertices]
            faces += [tuple(n + k for k in p.vertices) for p in o.data.polygons]
        tree = BVHTree.FromPolygons(verts, faces)
        near = min(tree.find_nearest(Vector((x + c, y, z + r)))[3] - r for y in np.linspace(-half + r, half - r, 60))
        text.append(f"{word} {near * 1000:.2f}")
    reach = max((TURN.inverted() @ v.co).x for v in t.tray.data.vertices)
    print(f"HB check {t.key}_Tray: mm between a ball and " + ", ".join(text)
        + f"; the balls reach {(c + r) * 1000:.1f} beyond the rail, the shelf {reach * 1000:.1f}; {2 * half:.4f} m of balls")


def once(folder):
    """Shapes that are the same to the last digit stay in the file only once. Their looks may differ."""
    path = os.path.join(folder, "model.json")
    model, blob, first, new = json.load(open(path)), open(os.path.join(folder, "mesh.bin"), "rb").read(), {}, []
    for m in model["meshes"]:
        parts = [blob[p["at"]:p["at"] + 4 * p["count"]] for p in m["parts"]]
        same = (blob[m["at"]:m["parts"][0]["at"]], *parts)
        if same not in first:
            first[same] = len([i for i in new if i[0]])
            new.append((True, first[same]))
        else:
            print(f"HB once: {m['name']} has a shape that is there already")
            new.append((False, first[same]))
    model["meshes"] = [m for m, (is_first, _) in zip(model["meshes"], new) if is_first]
    for node in model["nodes"]:
        if node["mesh"] >= 0:
            node["mesh"] = new[node["mesh"]][1]
    model["triangles"] = sum(p["count"] for m in model["meshes"] for p in m["parts"]) // 3
    json.dump(model, open(path, "w"), indent=1)
    print(f"HB {NAME}: {len(model['meshes'])} shapes and {model['triangles']} triangles stay in the file")


tables = [assemble(build(key), 1024, "shape" not in ARGS) for key in T if key in ONLY]
for t in tables:
    check(t)
    if t.key == "english_7ft":
        check_box(t)
    shown = triangles(t.every)
    files = triangles({o.data.name: o for o in t.every}.values())
    print(f"HB {t.key}: {shown} triangles seen, {files} in the file: " + ", ".join(f"{g} {triangles([o])}" for g,
        o in t.made.items()))
    for o in t.every:
        o.hide_render = True
for t in tables:  # Last, so that they change nothing about the tables.
    t.tray = add_tray(t, 0 if "shape" in ARGS else TRAY) if t.pocket else None
    if t.tray:
        check_tray(t)


# ---------- The room to be, for the light: the same measures and lamps, but plain ----------

def room(floor):
    """Walls, ceiling, carpet and the round lamps on the walls. floor: how far it lies under the cloth."""
    wood, paint_, carpet = (Mat(n, c, rough=0.6, dirt=0, grain=0) for n,
        c in (("r_wood", (0.085, 0.050, 0.030)), ("r_paint", (0.030, 0.080, 0.082)), ("r_carpet", (0.028, 0.060, 0.070))))
    x, y, high, rail = 2.8, 3.7, CEILING + floor, 0.96 + floor
    made = [box("r_floor", (2 * x, 2 * y, 0.02), wood, at=(0, 0, floor - 0.011)),
        box("r_carpet", (3.9, 5.6, 0.01), carpet, at=(0, 0, floor - 0.005)),
            box("r_ceiling", (2 * x, 2 * y, 0.02), wood, at=(0, 0, high + 0.01))]
    for s in (-1, 1):
        made += [box("r_low", (0.02, 2 * y, 0.96), wood, at=(s * x, 0, floor + 0.48)),
            box("r_high", (0.02, 2 * y, high - rail), paint_, at=(s * x, 0, (rail + high) / 2)),
                 box("r_low", (2 * x, 0.02, 0.96), wood, at=(0, s * y, floor + 0.48)),
                     box("r_high", (2 * x, 0.02, high - rail), paint_, at=(0, s * y, (rail + high) / 2))]
        for k in range(4):
            lamp("POINT", (s * (x - 0.17), (k - 1.5) * 1.48, 1.62 + floor), 5.0, 0.062)
    for o in made:
        o["skip"] = 1
    return made


def lamp(kind, at, energy, size, turn=(0, 0, 0), wide=None):
    l = bpy.data.lights.new("lamp", "POINT" if kind == "POINT" else "AREA")
    if kind == "POINT":
        l.shadow_soft_size = size
    else:
        l.shape, l.size, l.spread = kind, size, math.radians(178)
        if wide:
            l.size_y = wide
    l.energy, l.color = energy, WARM
    o = link(bpy.data.objects.new("lamp", l))
    o.location, o.rotation_euler = at, turn
    o.visible_camera = o.visible_glossy = False
    LIGHTS.append(o)
    return o


LIGHTS, ROOM, BOUNCE = [], [], []


def stage(t):
    """Only this table, its room and its lamp."""
    for o in LIGHTS + ROOM:
        bpy.data.objects.remove(o)
    LIGHTS.clear()
    ROOM.clear()
    for other in tables:
        for o in other.every:
            o.hide_render = o.name not in {q.name for q in t.every}
        if other.tray:
            other.tray.hide_render = True
    ROOM.extend(room(t.floor))
    # What the carpet throws back, a little more than its dark wool does: without it the frames have no shape at all.
    BOUNCE[:] = [lamp("RECTANGLE", (0, 0, t.floor + 0.012), 3.2, 3.9, wide=5.6, turn=(math.pi, 0, 0))]
    if t.key.startswith("snooker"):
        for i, y in enumerate(np.linspace(-1.22, 1.22, 5)):
            for sx in (-1, 1):
                w = (1.85, 0.9, 0.62, 0.9, 1.85)[i]
                lamp("RECTANGLE", (sx * 0.30, y, LAMP + 0.045), 9.0 * w, 0.12, wide=0.40,
                    turn=(math.radians(8.0 * (i - 2)), math.radians(-14 * sx), 0))
    else:
        for k in (-1, 0, 1):  # What the outer shades throw is turned out a little, so that the corners get their share.
            lamp("DISK", (0, k * PITCH, LAMP + 0.004), 24.0 * (0.58 if k == 0 else 1.0), 0.34,
                turn=(math.radians(23.0 * k), 0, 0))


def look(name, views, size=(1200, 800), lens=24, samples=64, exposure=0.0):
    cam = link(bpy.data.objects.new("look", bpy.data.cameras.new("look")))
    cam.data.lens, cam.data.clip_start, scene.camera = lens, 0.01, cam
    scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = *size, 100
    scene.render.image_settings.file_format = "PNG"
    scene.cycles.samples, scene.cycles.use_denoising, scene.view_settings.exposure = samples, True, exposure
    for word, (at, to, *more) in views.items():
        cam.data.lens = more[0] if more else lens
        look_at(cam, at, to)
        scene.render.filepath = os.path.join(folder, f"{name}-{word}.png")
        bpy.ops.render.render(write_still=True)
    bpy.data.objects.remove(cam)


def views_of(t):
    """From where players look, in the room's axes: standing, from the end, bent down for aiming, into the pockets, low from
    the side."""
    x, y = t.hy + t.w, t.hx + t.w
    p = lambda a, b, z: tuple(TURN @ Vector((a, b, z)))
    v = {"stand": (p(-t.hx - 0.75, -t.hy - 0.62, 0.90), p(0.15, 0.05, -0.18), 21),
        "end": (p(-t.hx - 1.0, 0.0, 0.62), p(0.4, 0, -0.10), 22),
        "low": (p(t.hx + 1.15, -t.hy - 1.15, 0.25), p(0.2, 0.05, -0.33), 26),
         "aim": (p(-t.hx * 0.45, -0.10, 0.24), p(t.hx * 0.9, t.hy * 0.45, 0.0), 26),
             "corner": (p(t.hx - 0.24, t.hy - 0.20, 0.27), p(t.hx + 0.05, t.hy + 0.05, 0.0), 32),
                 "side": (p(-0.22, t.hy - 0.30, 0.25), p(0.02, t.hy + 0.05, 0.0), 32),
         "gap": (p(-0.16, t.hy - 0.10, 0.16), p(0.045, t.hy + 0.045, 0.0), 60),
             "gap2": (p(t.hx - 0.17, t.hy - 0.02, 0.16), p(t.hx + 0.03, t.hy + 0.02, 0.0), 60),
                 "joint": (p(t.hx - 0.16, t.hy + 0.02, 0.22), p(t.hx - 0.06, t.hy + 0.10, 0.04), 50),
         "rail": (p(t.hx * 0.35, t.hy - 0.10, 0.24), p(t.hx * 0.52, t.hy + 0.09, 0.03), 40),
             "out": (p(t.hx + 0.52, t.hy + 0.46, 0.17), p(t.hx - 0.02, t.hy - 0.02, -0.12), 30),
                 "fall": (p(t.hx + t.w + 0.05, t.hy + 0.20, 0.20), p(t.hx + 0.02, t.hy + 0.02, -0.01), 40),
                 "outside": (p(0.30, t.hy + 0.80, 0.10), p(0.0, t.hy, -0.15), 26)}
    if t.tray:  # The shelf: standing at the foot, a step back, from 25 cm, from its end, and bent down.
        half = in_tray(t)[3]
        v |= {"foot": (p(y + 0.42, 0.18, 0.86), p(y - 0.02, -0.02, -0.08), 24),
            "back": (p(y + 1.25, -0.75, 0.84), p(y - 0.05, 0.05, -0.12), 26),
            "near": (p(y + 0.17, 0.10, 0.06), p(y + 0.005, -0.03, -0.10), 28),
            "tip": (p(y + 0.17, half + 0.14, 0.03), p(y - 0.005, half - 0.05, -0.095), 30),
            "bent": (p(y + 0.75, 0.55, -0.10), p(y, 0.05, -0.12), 28),
            "under": (p(y + 0.24, 0.16, -0.24), p(y - 0.02, 0.0, -0.13), 26)}
    return v


WANTED = next((a[4:].split("+") for a in ARGS if a.startswith("see=")), None)



# ---------- Light ----------

def on_bed(t):
    """How a place on the cloth finds its point in the picture of light: uv = (x, y, 1) @ this, in the table's own axes."""
    me, back = t.made["Bed"].data, TURN.inverted()
    uv = me.uv_layers["light"].uv
    rows, to = [], []
    for p in me.polygons:
        if p.normal.z > 0.99 and p.area > 0.02:
            for k in p.loop_indices:
                v = back @ me.vertices[me.loops[k].vertex_index].co
                rows.append((v.x, v.y, 1.0))
                to.append(tuple(uv[k].vector))
    return np.linalg.lstsq(np.array(rows), np.array(to), rcond=None)[0]


def use(t, a):
    """A cloth that has been played on: a little uneven, brushed lighter where the balls are racked and struck. And how
    evenly it is lit."""
    size, m = a.shape[0], on_bed(t)
    at = lambda x, y: a[tuple(np.clip((np.array([x, y, 1.0]) @ m * size).astype(int)[::-1], 0, size - 1))][0]
    middle, corner = at(0.0, 0.0), min(at(sx * (t.hx - 0.08), sy * (t.hy - 0.08)) for sx in (-1, 1) for sy in (-1, 1))
    line = [at(x, 0.0) for x in np.linspace(-t.hx + 0.05, t.hx - 0.05, 60)]
    print(f"HB cloth {t.key}: middle {middle:.2f}, corner {corner:.2f}: {corner / middle:.0%} as shown, "
        f"{(corner / middle) ** (1 / CURVE):.0%} of the light itself; along the middle {min(line):.2f} to {max(line):.2f}")
    v, u = (np.mgrid[0:size, 0:size] + 0.5) / size
    back = np.linalg.inv(m[:2])
    d = np.stack([u - m[2, 0], v - m[2, 1]], -1) @ back
    inside = (np.abs(d[..., 0]) < t.hx - 0.001) & (np.abs(d[..., 1]) < t.hy - 0.001)
    step = np.linalg.norm(m[0]) * size  # Pixels to the metre.
    wear = 0.013 * soft(size, 0.16 * step, 11) + 0.009 * soft(size, 0.035 * step, 12) + 0.006 * soft(size, 0.008 * step, 13)
    for name, how, wide in (("foot", 0.035, 0.13), ("head", 0.020, 0.16), ("black", 0.030, 0.10), ("pink", 0.030, 0.14),
        ("brown", 0.025, 0.20)):
        if name in t.t.get("spots", {}):
            x, y = t.t["spots"][name]
            wear += how * np.exp(-((d[..., 0] - x) ** 2 + (d[..., 1] - y) ** 2) / wide ** 2)
    a[..., 0] = np.clip(a[..., 0] * np.where(inside, 1 + wear, 1), 0, 1)
    print(f"HB cloth {t.key}: {step:.0f} pixels of light to the metre")
    return a


def laid_out(objs, size):
    """What lies on each pixel of a picture of light: its place, which way it looks (as it is shaded), and what it is made
    of (0: nothing)."""
    place, way, of = np.zeros((size, size, 3), np.float32), np.zeros((size, size, 3), np.float32), np.zeros((size, size),
        np.int32)
    names, both = [None], 0
    for o in objs:
        me, m = o.data, o.matrix_world
        me.calc_loop_triangles()
        uv = np.empty(len(me.loops) * 2, np.float32)
        me.uv_layers["light"].uv.foreach_get("vector", uv)
        uv = uv.reshape(-1, 2) * size
        co, turn = np.array([m @ v.co for v in me.vertices]), np.array(m.to_3x3())
        normals = np.array([n.vector for n in me.corner_normals]) @ turn.T
        for wide in (0.8, 0.0):  # First a little beyond its edges, then exactly.
            for t in me.loop_triangles:
                c, k = uv[list(t.loops)], list(t.loops)
                low, high = np.maximum(np.floor(c.min(0) - wide).astype(int),
                    0), np.minimum(np.ceil(c.max(0) + wide).astype(int) + 1, size)
                det = (c[1, 0] - c[0, 0]) * (c[2, 1] - c[0, 1]) - (c[2, 0] - c[0, 0]) * (c[1, 1] - c[0, 1])
                if abs(det) < 1e-9 or (high <= low).any():
                    continue
                y, x = np.mgrid[low[1]:high[1], low[0]:high[0]] + 0.5
                s = ((x - c[0, 0]) * (c[2, 1] - c[0, 1]) - (c[2, 0] - c[0, 0]) * (y - c[0, 1])) / det
                q = ((c[1, 0] - c[0, 0]) * (y - c[0, 1]) - (x - c[0, 0]) * (c[1, 1] - c[0, 1])) / det
                share = np.stack([1 - s - q, s, q], -1)
                if wide:
                    share = np.clip(share, 0, 1)
                    share /= share.sum(-1, keepdims=True)
                    at = share @ c
                    inside = np.hypot(at[..., 0] - x, at[..., 1] - y) <= wide
                else:
                    inside = share.min(-1) >= -1e-4
                if not inside.any():
                    continue
                part = np.s_[low[1]:high[1], low[0]:high[0]]
                name = me.materials[t.material_index].name
                if name not in names:
                    names.append(name)
                place[part][inside] = (share @ co[list(t.vertices)])[inside]
                n = share @ normals[k]
                way[part][inside] = (n / np.maximum(np.linalg.norm(n, axis=-1, keepdims=True), 1e-6))[inside]
                of[part][inside] = names.index(name)
    return place, way, of, names


def eased(v, low, high):
    """0 at low, 1 at high, with a soft start and end."""
    v = np.clip((v - low) / (high - low), 0, 1)
    return v * v * (3 - 2 * v)


def mirrors_far(t, place, way, of, cloth_):
    """How much of what each pixel mirrors is the room, for people around the table: 0 where the table itself is in the way,
    as for a ledge under a rail."""
    from mathutils.bvhtree import BVHTree
    verts, faces = [], []
    for o in t.every:
        if o.name.startswith(("Marks_", "Shade_")):
            continue
        n, m = len(verts), o.matrix_world
        verts += [m @ v.co for v in o.data.vertices]
        faces += [tuple(n + k for k in p.vertices) for p in o.data.polygons]
    tree = BVHTree.FromPolygons(verts, faces)
    eyes = [Vector((math.cos(a) * math.cos(e), math.sin(a) * math.cos(e), math.sin(e)))
        for e in (math.radians(24), math.radians(50)) for a in np.arange(6) * math.pi / 3 + 0.2 + e]
    out = np.full(of.shape, np.nan)
    for y, x in np.argwhere((of > 0) & (of != cloth_)):
        n = Vector(way[y, x])
        p = Vector(place[y, x]) + n * 0.0015
        seen = free = 0
        for v in eyes:
            k = n.dot(v)
            if k > 0.05 and tree.ray_cast(p, v, 3.0)[0] is None:
                seen += 1
                free += tree.ray_cast(p, 2 * k * n - v, 3.0)[0] is None
        out[y, x] = free / seen if seen else 0.4
    return out


def dim_sides(t, a):
    """The surroundings that shiny things mirror are taken over the middle of the table. What looks to the side sees less of
    the lamp and the room than that, and what lies under the rails hardly any: there the second number, how open a place is,
    goes down. And three small things: leathers are worn dark below by the balls, and the cloth's shadow runs on under the
    cushions, so that its edge is a clean one."""
    size = a.shape[0]
    place, way, of, names = laid_out(t.lit, size)
    z, up = place[..., 2], way[..., 2]
    metal = np.isin(of, [names.index(n) for n in ("brass", "satin") if n in names])
    share = 0.50 + 0.50 * eased(up, 0.30, 0.85) - 0.22 * eased(-up, 0.2, 0.9)
    share *= np.where(metal, 1.0, 1.0 - 0.38 * eased(-z, 0.040, 0.060))
    far_ = np.nan_to_num(mirrors_far(t, place, way, of, names.index(t.mats["cloth"].name)), nan=1.0)
    share *= np.where(metal, 0.45 + 0.55 * far_, 0.12 + 0.88 * far_)
    # Ledges on the frame look up past the lamp to the dark ceiling, but the game mirrors the lamp as if it were far away
    # and over all of them.
    ledge = (up > 0.15) & (z < t.top - 0.020) & (z > -0.30)
    share = np.where(ledge, share * np.where(metal, 0.5, 0.06), share)
    thin = ledge & ~metal
    share = np.where(of > 0, share, np.nan)
    # The wood's edge beside the cushion looks into the lamp all along: as a full mirror it is a white hairline that crawls.
    if t.pocket and t.top > 0.03:
        flat_ = place @ np.array(TURN.inverted())[:3, :3].T
        deep = np.maximum(np.abs(flat_[..., 0]) - t.hx, np.abs(flat_[..., 1]) - t.hy) - t.b
        edge = (deep > -0.001) & (deep < 0.0055) & (z > t.top - 0.005) & ~metal
        share = np.where(edge, 0.07 * share, share)
        thin |= edge
    # These are hardly a pixel wide, and between two pixels the game takes the middle: so those beside them go along.
    beside_ = np.any([np.roll(thin, (j, i), (0, 1)) for j in (-1, 0, 1) for i in (-1, 0, 1)], 0) & ~thin & ~metal
    share = np.where(beside_, np.minimum(share, 0.06), share)
    skins = np.isin(of, [names.index(n) for n in ("hide", "tan", "rubber") if n in names])
    low, high = t.style.get("leather_low", 0) - 0.004, t.top
    low = max(low, -0.050)
    worn = skins & (z > low) & (z < high - 0.004)
    a[..., 0] *= np.where(worn, 1 - 0.42 * (1 - eased(z, low, low + 0.6 * (high - low))), 1)
    if t.pocket:  # The cloth under the cushions takes the light from beside them.
        m, back = on_bed(t), np.array(TURN.inverted())[:3, :3]
        at = place @ back.T
        foot = t.t["cushion"]["profile_d_z"][-1][0]
        cloth_ = (of == names.index(t.mats["cloth"].name)) & (np.abs(z) < 1e-4) & (up > 0.99)
        step = 1 / (np.linalg.norm(m[0]) * size)
        source = a[..., 0].copy()
        for c in t.t["cushions"]:
            o, p, q = np.array(c["outward"]), np.array(c["nose"][0]), np.array(c["nose"][-1])
            along = np.array(c["along"])
            d, run = (at[..., :2] - p) @ o, (at[..., :2] - p) @ along
            ends = sorted((0.0, float((q - p) @ along)))
            limit = foot - 0.8 * step
            under = cloth_ & (d > limit) & (d < t.b + 0.01) & (run > ends[0]) & (run < ends[1])
            y, x = np.nonzero(under)
            near = at[y, x, :2] - (d[y, x] - limit)[:, None] * o
            uv = np.column_stack([near, np.ones(len(near))]) @ m * size - 0.5
            k = np.clip(uv.astype(int), 0, size - 2)
            f = np.clip(uv - k, 0, 1)
            a[y, x, 0] = sum(source[k[:, 1] + j, k[:, 0] + i] * (f[:, 1] if j else 1 - f[:, 1]) * (f[:,
                0] if i else 1 - f[:, 0]) for j in (0, 1) for i in (0, 1))
    for _ in range(10):  # On beyond the faces, for the smaller sizes of the picture.
        near = np.stack([np.roll(share, way_, axis) for axis in (0, 1) for way_ in (-1, 1)])
        there = ~np.isnan(near)
        share = np.where(np.isnan(share) & there.any(0), np.where(there, near, 0).sum(0) / np.maximum(there.sum(0), 1), share)
    a[..., 1] *= np.where(np.isnan(share), 0.3, share)
    return a


def without_hidden(t, a):
    """The shelf's ends run on into the frame. What lies in there is black, and in so small a picture that would creep out as
    smears: so it takes the light of the visible places beside it."""
    from mathutils.bvhtree import BVHTree
    place, way, of, _ = laid_out([t.tray], a.shape[0])
    verts, faces = [], []
    for o in t.every:
        if not o.name.startswith(("Marks_", "Shade_")):
            n = len(verts)
            verts += [o.matrix_world @ v.co for v in o.data.vertices]
            faces += [tuple(n + k for k in p.vertices) for p in o.data.polygons]
    tree, out, seen = BVHTree.FromPolygons(verts, faces), TURN.to_3x3() @ Vector((1, 0, 0)), of > 0
    for y, x in np.argwhere(seen):
        # From inside of the frame one sees the back of its skin on the way out.
        _, normal, _, _ = tree.ray_cast(Vector(place[y, x]) + Vector(way[y, x]) * 0.0004, out, 0.25)
        seen[y, x] = normal is None or normal.dot(out) < 0
    print(f"HB light on {t.tray.name}: {(of > 0).sum() - seen.sum()} of {(of > 0).sum()} pixels lie in the frame")
    return grown([np.where(seen[..., None], np.maximum(a, 1e-5), 0)], 8)[0]


def light_tray(t, mood, white_):
    """The light on the shelf, in the shadow of its table: many rays, or its grain would show. It mirrors like the frame that
    it is fixed to: see dim_sides()."""
    o, name = t.tray, f"{SHORT[t.key]}tray-{mood}"
    o.hide_render = False
    a = paint_light([o], folder, name, 2 * TRAY, white=white_, tint=WARM, samples=4096, curve=CURVE, open_distance=0.06, grow=6)
    a = without_hidden(t, a)
    a = a.reshape(a.shape[0] // 2, 2, a.shape[1] // 2, 2, 2).mean((1, 3))  # Smooth edges, for so small a picture.
    place, way, of, names = laid_out([o], a.shape[0])
    # What hangs below it stays as dark as the frame that it is fixed to. And the outer sides of its ends see no ball, so they
    # don't get much more than the table beside them.
    full, aside = DEEP.get(t.key, BACK), place[..., 0]
    outer = eased(way[..., 0] * np.sign(aside), 0.3, 0.8) * (np.abs(aside) > in_tray(t)[3])
    full = full - 0.65 * (full - BACK) * outer
    a[..., 0] *= 1 + (full - 1) * np.where(of > 0, eased(place[..., 2] + LIES[t.t["ball"]][0], -0.032, -0.006), 1)
    up, metal = way[..., 2], np.isin(of, [names.index(n) for n in ("brass", "satin") if n in names])
    t.every.append(o)
    far_ = mirrors_far(t, place, way, of, names.index(t.mats["cloth"].name))
    t.every.remove(o)
    share = 0.50 + 0.50 * eased(up, 0.30, 0.85) - 0.22 * eased(-up, 0.2, 0.9)
    share *= np.where(metal, 0.30 + 0.70 * np.nan_to_num(far_, nan=0.5), 0.62 * (0.12 + 0.88 * np.nan_to_num(far_, nan=0.5)))
    # What looks up beside the rail sees the dark ceiling, not the lamp.
    share = np.where(of > 0, share * np.where(up > 0.35, np.where(metal, 0.6, 0.25), 1), np.nan)
    for _ in range(10):
        near = np.stack([np.roll(share, way_, axis) for axis in (0, 1) for way_ in (-1, 1)])
        there = ~np.isnan(near)
        share = np.where(np.isnan(share) & there.any(0), np.where(there, near, 0).sum(0) / np.maximum(there.sum(0), 1), share)
    a[..., 1] *= np.where(np.isnan(share), 0.3, share)
    save_light(name, a)
    o.hide_render = True


def save_light(name, a):
    np.save(os.path.join(folder, name + "_light.npy"), (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))


def sheet_of(t):
    """The sheet with the table's shadow, a child of the table: 13 mm over the floor, since the carpet's top lies at 8.5 mm."""
    x, y, name = min(t.hy + t.w + 1.0, 2.72), min(t.hx + t.w + 1.45, 3.62), f"shade_{t.key}"
    m = Mat(name, (0.5, 0.5, 0.5), dirt=0, grain=0)
    sheet = from_mesh(f"Shade_{t.key}", [(-x, -y, 0), (x, -y, 0), (x, y, 0), (-x, y, 0)], [(0, 1, 2, 3)], m,
        at=(0, 0, t.floor + 0.013),
        parent=t.root)
    layer = sheet.data.uv_layers.new(name="bake")
    for k, uv in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
        layer.uv[k].vector = uv
    sheet.hide_render = True
    return sheet


def shadow(t):
    sheet, name = sheet_of(t), f"shade_{t.key}"
    sheet.hide_render, BOUNCE[0].hide_render = False, True
    shade_picture(sheet, folder, name, 256, [o for o in t.every if not o.name.startswith("Marks_")], None, samples=512)
    LOOKS[name].update(quality=84, hollows=0)
    # The floor is shown with the curve on it, so its shadow has to know of that.
    path = os.path.join(folder, name + "_base.npy")
    a = np.load(path).astype(np.float32) / 65535
    shown = np.where(a <= 0.0031308, a * 12.92, 1.055 * np.maximum(a, 1e-9) ** (1 / 2.4) - 0.055)
    for axis in (0, 1, 0, 1):  # Without grain.
        shown = (np.roll(shown, 1, axis) + 2 * shown + np.roll(shown, -1, axis)) / 4
    shown = 0.93 * (1 - np.clip(1 - shown, 0, 1) ** CURVE)
    a = np.where(shown <= 0.04045, shown / 12.92, ((shown + 0.055) / 1.055) ** 2.4)
    np.save(path, (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))
    sheet.hide_render, BOUNCE[0].hide_render = True, False
    return sheet


def hang(name, groups, size, places, rose_at):
    """A lamp in the room's axes, with a root of its own. rose_at: how high over the cloth the ceiling is, where <name>_Rose
    has its origin."""
    root = empty(name)
    parts = [o for g in groups.values() for o in g]
    shifted(parts)
    map_tiles(parts)
    taken(parts)
    for o in parts:
        o.data.transform(TURN)
    unwrap_light(parts, size, margin=3, turns="CARDINAL")
    made, every = {g: merged(f"{name}_{g}", objs, root) for g, objs in groups.items()}, []
    for g, o in made.items():
        o["light"] = name.lower() + "-*"
        every.append(o)
        for k, x in enumerate(places.get(g, ())):
            if k:
                o = link(bpy.data.objects.new(f"{name}_{g}{k + 1}", o.data), root)
                o["light"] = name.lower() + "-*"
                every.append(o)
            else:
                o.name = f"{name}_{g}1"
            o.location = TURN @ Vector((x, 0, 0))
    made["Rose"].location.z = rose_at
    print(f"HB {name}: {triangles(every)} triangles seen, {triangles(made.values())} in the file")
    return list(made.values()), every


def glow_inside(places, energy, radius):
    """Light from the bulbs themselves, only for the lamp's own picture."""
    made = []
    for x, y, z in places:
        o = lamp("POINT", (x, y, z), energy, radius)
        LIGHTS.remove(o)
        made.append(o)
    return made


def light_lamp(word, mood, unique, every, white_, size, bulbs, energy, radius):
    for o in every:
        o.hide_render = False
    extra = glow_inside(bulbs, energy, radius)
    how = dict(tint=WARM, samples=512, open_distance=0.12, grow=3)
    a = paint_light(unique, folder, f"{word}-{mood}", size, white=white_, curve=CURVE, **how)
    _, way, of, names = laid_out(unique, a.shape[0])
    # Inside a shade all is brighter than white paper. An eye would still see it fall off from the bulb to the rim, so it
    # does.
    if word == "lamp3":
        falls = paint_light(unique, folder, f"{word}-{mood}", size, white=white_, raw=True, **how)
        inside = of == names.index("enamel")
        dim, bright = np.percentile(falls[inside], (6, 97))
        a[..., 0] = np.where(inside, 0.95 * np.clip(falls / bright, 1e-4, 1.05) ** min(1.0,
            math.log(0.55 / 0.95) / math.log(dim / bright)), a[..., 0])
        print(f"HB inside of the shade: {dim:.2f} at the rim to {bright:.2f} by the bulb, as white paper on the table is 1")
    # From above a lamp sees the dark ceiling. In the picture that it mirrors, taken on the table, the lamp itself hangs there.
    up, metal = eased(way[..., 2], *((-0.1, 0.4) if word == "lamp3" else (-0.35, 0.1))), np.isin(of,
        [names.index(n) for n in ("brass",) if n in names])
    a[..., 1] *= 1 - np.where(metal, 0.45, 0.85 if word == "lamp3" else 0.97) * up
    # The lights that stand for the panes reach through its lower edge: outside there is only what the room gives.
    if "greensheet" in names:
        out = of == names.index("greensheet")
        a[..., 0] = np.where(out, np.minimum(a[..., 0], 1.5 * np.median(a[..., 0][out])), a[..., 0])
        known = of > 0
        for _ in range(4):  # On beyond the faces, as paint_light does it.
            near = [(np.roll(a, way_, axis), np.roll(known, way_, axis)) for axis in (0, 1) for way_ in (-1, 1)]
            count = sum(k.astype(int) for _, k in near)
            mean = sum(v * k[..., None] for v, k in near) / np.maximum(count, 1)[..., None]
            a = np.where((~known & (count > 0))[..., None], mean, a)
            known |= count > 0
    save_light(f"{word}-{mood}", a)
    for o in extra:
        bpy.data.objects.remove(o)


def ball_sky(mood, white_, glow):
    """What balls on the cloth mirror: from its middle, 6 cm over it. Only for them: the tables mirror the room without any
    cloth, from light-pool and light-snooker (gamesroom.py and snookersky.py), or their outer edges would shine blue and
    green. glow: how bright the bulbs are, 1 as white paper."""
    for m in (bulb, milk):
        m.bsdf.inputs["Emission Strength"].default_value = glow * white_
    sky(folder, mood, (0, 0, 0.06), WARM, samples=512, white=white_)
    for m in (bulb, milk):
        m.bsdf.inputs["Emission Strength"].default_value = 0.0


def filled_tray(t):
    """Balls on the shelf, only for pictures."""
    (r, c, z, half), made = in_tray(t), []
    for k in range(int(2 * half / (2 * r + GAP))):
        o = sphere("shown", r, pearl if k % 3 else mahogany,
            at=TURN @ Vector((t.hx + t.w + c, k * (2 * r + GAP) - half + r, z + r)))
        o["skip"] = 1
        made.append(o)
    return made


if "shape" in ARGS:
    scene.cycles.max_bounces = 6
    for t in tables:
        stage(t)
        if t.tray:
            t.tray.hide_render = False
            ROOM.extend(filled_tray(t))
        look("shape-" + SHORT[t.key], {k: v for k, v in views_of(t).items() if not WANTED or k in WANTED}, samples=48,
            exposure=1.2, size=(1050, 700))
else:
    SIZE = {"pool_9ft": 1024, "pool_8ft": 1024, "english_7ft": 1024, "snooker_12ft": 1024, "snooker_9ft": 1024,
        "carom_10ft": 1024}
    scene.cycles.max_bounces, scene.cycles.diffuse_bounces = 6, 5
    lamps = {}
    for word, make, places, under in (("Lamp3", lamp3, {"Shade": (0, -PITCH, PITCH)}, "pool_9ft"),
        ("LampLong", lamp_long, {}, "snooker_12ft")):
        lamps[word] = hang(word, make(), 256, places, CEILING + T[under]["floor_z"])
        for o in lamps[word][1]:
            o.hide_render = True
    for t in tables:
        stage(t)
        mood = "snooker" if t.key.startswith("snooker") else "pool"
        for o in t.every:
            o.hide_render = o.name.startswith("Marks_")  # Paint has no thickness that could leave a shadow.
        white_ = probe((0, 0, 0.004), WARM) / 0.9  # White paper in the middle of the table comes to 0.9.
        name = f"{SHORT[t.key]}-{mood}"
        print(f"HB {t.key}: white {white_:.3f}")
        if t.tray:
            light_tray(t, mood, white_)
        if t.key in KEEP and os.path.exists(os.path.join(folder, name + "_light.npy")):
            sheet_of(t)
            LOOKS[f"shade_{t.key}"] = {"kind": 4, "set": f"shade_{t.key}", "quality": 84, "hollows": 0}
            continue
        save_light(name, dim_sides(t, use(t, paint_light(t.lit, folder, name, SIZE[t.key], white=white_, tint=WARM, samples=768,
            curve=CURVE, open_distance=0.10, grow=3))))
        shadow(t)
        if t.key == "pool_9ft":
            light_lamp("lamp3", mood, *lamps["Lamp3"], white_, 256, [(0, k * PITCH, LAMP + 0.040) for k in (-1, 0, 1)],
                2.0, 0.03)
            ball_sky("pool-tables", white_, 20.0)
        if t.key == "snooker_12ft":
            light_lamp("lamplong", mood, *lamps["LampLong"], white_, 256,
                [(sx * 0.17, y, LAMP + 0.022) for sx in (-1, 1) for y in np.linspace(-1.1, 1.1, 6)], 0.8, 0.02)
        for _, every in lamps.values():
            for o in every:
                o.hide_render = True
    for o in LIGHTS + ROOM:
        bpy.data.objects.remove(o)
    for word, (_, every) in lamps.items():
        if not any(f.startswith(word.lower() + "-") for f in os.listdir(folder)):  # Only some tables were asked for.
            for o in every + [every[0].parent]:
                o["skip"] = 1
    write_looks(folder)
    export(NAME, folder, {m: m for m in hbkit.ALL})
    once(folder)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, NAME + ".blend"), compress=True)
