"""The games room: the salon of an old submarine, 5.6 x 7.4 m and 2.9 m high, for pool and for table tennis.

Origin: the middle of the floor. x across, y along (both tables stand along y), z up. Everything that never moves is one of
a few large shapes; nodes of their own are Sea (behind the windows, may drift slowly), LampsOn and LampsOff (the milky
panes in the ceiling: bright for table tennis, dark for pool).

    blender -b ... -P gamesroom.py -- [shape|quick|sky|onlysky|elsewhere]
"""
import math, os, subprocess, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit
from hbhall import *
import numpy as np

HALF_X, HALF_Y, HIGH = 2.8, 3.7, 2.9
RAIL, COVE = 0.96, 0.62             # Height of the rail over the lower panels; radius of the round upper corner.
BAY = 2 * HALF_Y / 5                # Five bays along each long wall.
WINDOW_Z, WINDOW_R = 1.60, 0.43
LAMPS = [(sx * 1.35, sy * y) for y in (BAY, 2 * BAY) for sx in (-1, 1) for sy in (-1, 1)]
WARM, DAY = (1.0, 0.86, 0.68), (1.0, 0.95, 0.88)

scene = reset()
folder = os.path.join(hbkit.WORK, "gamesroom")
os.makedirs(folder, exist_ok=True)
root = empty("GamesRoom")

walnut = tiled("walnut", "Wood067", 0.9, size=512, bright=0.115, contrast=0.9, even=0.5, rough=[0.28, 0.5], mirrors=0.10, rim=0.4, sharpest=7, bumps=0.6)
# Overhead the same wood, but dull: what it mirrors was photographed in the middle of the room, and there the lamps are elsewhere.
timber = tiled("timber", "Wood067", 0.9, size=512, bright=0.115, contrast=0.9, even=0.5, rough=[0.28, 0.5], mirrors=0.025, rim=0.08, sharpest=5, bumps=0.6)
LOOKS["timber"].update(set="walnut")
del TILES["timber"]
planks = tiled("planks", "WoodFloor051", 1.5, size=512, bright=0.092, even=0.4, rough=[0.42, 0.56], mirrors=0.06, rim=0.22, sharpest=6, bumps=0.8)
carpet = tiled("carpet", "Carpet012", 0.55, size=256, grey=1.0, bright=0.062, tint=(0.40, 0.95, 1.15), rough=1.0, even=0.9, bumps=1.0)
border = tiled("border", "Carpet012", 0.55, size=256, grey=1.0, bright=0.062, tint=(0.40, 0.95, 1.15), rough=1.0, even=0.9, bumps=1.0)
border.set_base(border.mix(border.base, (2.6, 0.78, 0.26), 1.0, "MULTIPLY"))
LOOKS["border"].update(set="carpet", color=[1.0, 0.30, 0.10, 1.0])
del TILES["border"]
leather = tiled("leather", "Leather026", 0.45, size=512, grey=0.6, bright=0.085, tint=(1.55, 0.62, 0.42), rough=[0.38, 0.62], mirrors=0.06, rim=0.35, bumps=0.9)
paint = tiled("paint", "Plaster003", 1.1, size=256, grey=1.0, bright=0.095, contrast=0.35, tint=(0.40, 1.02, 1.05), rough=[0.5, 0.65], bumps=0.35)
brass = plain("brass", (0.80, 0.55, 0.25), metal=0.85, rough=0.27, rim=0.6)
iron = plain("iron", (0.050, 0.056, 0.062), metal=0.0, rough=0.42, mirrors=0.10, rim=0.4)
milk = plain("milk", (0.62, 0.60, 0.56), rough=0.3, mirrors=0.06)
milk_on = plain("milkon", (0.8, 0.78, 0.74), rough=0.3, glow=(1.0, 0.95, 0.88))
globe = plain("globe", (0.8, 0.7, 0.55), rough=0.3, glow=(1.0, 0.80, 0.52))
leaf = plain("leaf", (0.035, 0.12, 0.035), rough=0.45, mirrors=0.05)
black = plain("black", (0.012, 0.012, 0.013), rough=0.5)


def picture_look(name, metres_free=True, **how):
    """A look whose own picture this script writes: <name>_base or <name>_glow."""
    m = Mat(name, (0.5, 0.5, 0.5), rough=0.5, dirt=0, grain=0)
    m.metres, m.grain, m.own = 1.0, "u", True
    LOOKS[name] = {"kind": 0, "set": name, "mirrors": 0.04, "rim": 0.2, "sharpest": 7.0, "hollows": 0, "shrink": 1, "shrink_data": 1, "shrink_glow": 1, **how}
    return m


def save(name, kind, a):
    a = np.asarray(a, np.float32)
    a = a[..., None].repeat(3, 2) if a.ndim == 2 else a
    np.save(os.path.join(folder, f"{name}_{kind}.npy"), (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))


def show_picture(m, a, glow=False, strength=1.0):
    """The same picture on the material in Blender."""
    h, w = a.shape[:2]
    image = bpy.data.images.new(m.name, w, h, float_buffer=True)
    image.colorspace_settings.name = "Non-Color"
    image.pixels.foreach_set(np.concatenate([a, np.ones((h, w, 1), np.float32)], 2).astype(np.float32).ravel())
    node, at = m.node("ShaderNodeTexImage"), m.node("ShaderNodeUVMap")
    node.image, at.uv_map = image, "tile"
    m.t.links.new(at.outputs[0], node.inputs["Vector"])
    if glow:
        m.t.links.new(node.outputs["Color"], m.bsdf.inputs["Emission Color"])
        m.bsdf.inputs["Emission Strength"].default_value = strength
        m.set_base(m.color((0, 0, 0)))
    else:
        m.set_base(node.outputs["Color"])


# ---------- The sea behind the windows ----------

def smooth_noise(w, h, cells, seed, stretch=1.0):
    rng = np.random.default_rng(seed)
    cx, cy = max(2, int(cells * stretch)), max(2, int(cells * h / w) + 2)
    g = rng.random((cy + 3, cx + 3)).astype(np.float32)
    y, x = np.linspace(0, cy, h, endpoint=False), np.linspace(0, cx, w, endpoint=False)
    iy, ix = y.astype(int), x.astype(int)
    fy, fx = (y - iy)[:, None], (x - ix)[None]
    fy, fx = fy * fy * (3 - 2 * fy), fx * fx * (3 - 2 * fx)
    return (g[iy][:, ix] * (1 - fx) + g[iy][:, ix + 1] * fx) * (1 - fy) + (g[iy + 1][:, ix] * (1 - fx) + g[iy + 1][:, ix + 1] * fx) * fy


def sea_picture(w=1536, h=512):
    """Row 0 is the bottom."""
    v, u = np.mgrid[0:h, 0:w].astype(np.float32)
    v, u = v / h, u / w
    up = np.clip(v, 0, 1)
    deep, light = np.array([0.004, 0.022, 0.050]), np.array([0.040, 0.30, 0.42])
    a = deep + (light - deep) * (up ** 1.8)[..., None]
    rays = np.zeros((h, w), np.float32)  # Light that falls in slanting shafts from above.
    for k, (cells, power) in enumerate(((26, 5), (60, 4))):
        lane = smooth_noise(w * 2, 4, cells, 40 + k)[1]
        at = ((u * 1.0 + (1 - v) * 0.13 * (1 + 0.6 * k)) * w).astype(int) % (w * 2 - 1)
        rays += lane[at] ** power * (0.9 - 0.4 * k)
    a += (rays * np.clip(up * 1.25 - 0.18, 0, 1) ** 1.3)[..., None] * np.array([0.05, 0.26, 0.30])
    far = [(0.40, 11, 0.12, 0.62), (0.28, 19, 0.14, 0.35), (0.15, 30, 0.13, 0.12)]  # Rows of rocks, the nearer the darker.
    for row, (base, cells, high, haze) in enumerate(far):
        line = base + high * (smooth_noise(w, 4, cells, 7 + row)[1] - 0.5) * 2 + 0.03 * (smooth_noise(w, 4, cells * 6, 17 + row)[1] - 0.5)
        rng = np.random.default_rng(70 + row)
        for _ in range(9 + 9 * row):  # Weed and corals on them.
            x0, tall, wide = rng.random(), (0.05 + 0.16 * rng.random()) * (0.6 + 0.3 * row), 0.0011 + 0.0016 * rng.random()
            bend, top = 0.012 * (rng.random() - 0.5), 0
            stem = np.abs(((u - x0 - bend * np.sin(v * 22 + x0 * 40)) + 0.5) % 1 - 0.5) < wide * (1.2 - np.clip((v - base) / tall, 0, 1))
            here = stem & (v < base + tall) & (v > base - 0.25)
            a[here] = a[here] * haze + (deep * 0.7) * (1 - haze)
        cover = np.clip((line[None] - v) * h / 1.6, 0, 1)[..., None]
        rock = deep * (0.55 + 0.6 * haze) + haze * np.array([0.010, 0.075, 0.105]) * (0.65 + 0.7 * smooth_noise(w, h, cells * 5, 27 + row))[..., None]
        a = a * (1 - cover) + rock * cover
    rng = np.random.default_rng(5)
    for shoal in range(5):  # Fish: small dark almonds in loose shoals.
        cx, cy, way = rng.random(), 0.48 + 0.34 * rng.random(), rng.choice([-1, 1])
        for _ in range(int(8 + 14 * rng.random())):
            x, y, size = cx + 0.045 * rng.normal(), cy + 0.045 * rng.normal(), (0.0045 + 0.004 * rng.random())
            dx, dy = (((u - x) + 0.5) % 1 - 0.5) * way * w / h, v - y
            body = np.clip(1.25 - ((dx / (size * 2.4)) ** 2 + (dy / (size * 0.8)) ** 2), 0, 1)
            tail = np.clip(1.2 - np.abs(dx + size * 3.0) / (size * 0.9), 0, 1) * (np.abs(dy) < size * 0.8 * np.clip(-(dx + size * 2.0) / (size * 1.6), 0, 1))
            m = np.clip(np.maximum(body * 3, tail * 3), 0, 1)[..., None] * 0.62
            a = a * (1 - m) + np.array([0.004, 0.035, 0.055]) * m
    snow = np.random.default_rng(9).random((h, w)) > 0.9994
    a[snow] += np.array([0.03, 0.10, 0.12])
    return np.clip(a, 0, 1).astype(np.float32)


sea, printed = picture_look("sea"), picture_look("prints", mirrors=0.06, rim=0.3)
sea_a = sea_picture()
subprocess.run(["python", os.path.join(os.path.dirname(os.path.abspath(__file__)), "gamesroom_prints.py"), os.path.join(folder, "prints_base.npy")], check=True)
prints_a = np.load(os.path.join(folder, "prints_base.npy")).astype(np.float32) / 65535
save("sea", "glow", sea_a)
for m, shade_of in ((sea, 0.0), (printed, None)):
    if shade_of is not None:
        save(m.name, "base", np.full((4, 4), shade_of))
    save(m.name, "rough", np.full((4, 4), 0.35))
    save(m.name, "metal", np.zeros((4, 4)))
show_picture(sea, sea_a, glow=True, strength=1.0)
show_picture(printed, prints_a)

# ---------- Building ----------

shell, fittings, studs, globes, pieces = [], [], [], [], []  # Walls and ceiling; brass and iron; its small parts; lamps; furniture.


def at_wall(name, x, y, turn):
    """A place at a wall: its x runs along the wall, its -y looks into the room."""
    return empty(name, (x, y, 0), root, (0, 0, turn))


def rect(w, h, x=0.0, z=0.0):
    return [(x - w / 2, z - h / 2), (x + w / 2, z - h / 2), (x + w / 2, z + h / 2), (x - w / 2, z + h / 2)]


def circle(r, x, z, n=48):
    return [(x + r * math.cos(2 * math.pi * k / n), z + r * math.sin(2 * math.pi * k / n)) for k in range(n)]


def panel(wall, x, z, w, h, fields=1, across=False):
    """Framed wood: a frame with openings, and a raised field in each of them."""
    stile, out = 0.085, []
    inner = (w - stile * (fields + 1)) / fields
    holes = [rect(inner, h - 2 * stile, x - w / 2 + stile + inner / 2 + k * (inner + stile), z) for k in range(fields)]
    frame = plate("frame", rect(w, h, x, z), 0.024, walnut, bevel=0.007, segments=2, holes=holes, turn=(90, 0, 0), parent=wall)
    frame["grain"], frame["shift"] = "x", (x * 0.37, z * 0.71)
    out.append(frame)
    for k in range(fields):
        cx = x - w / 2 + stile + inner / 2 + k * (inner + stile)
        fw, fh = inner - 0.012, h - 2 * stile - 0.012
        slope, lift = 0.045, 0.016
        verts = [(cx - fw / 2, 0, z - fh / 2), (cx + fw / 2, 0, z - fh / 2), (cx + fw / 2, 0, z + fh / 2), (cx - fw / 2, 0, z + fh / 2)]
        verts += [(cx + sx * (fw / 2 - slope), -lift, z + sz * (fh / 2 - slope)) for sx, sz in ((-1, -1), (1, -1), (1, 1), (-1, 1))]
        field = from_mesh("field", verts, [(4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7)], walnut, smooth=20, parent=wall)
        field["grain"], field["shift"] = ("x" if across else "z"), (x * 0.53 + k * 0.31, 0.13 * k + z)
        out.append(field)
    shell.extend(out)


def moulding(wall, length, z, section, mat=None, name="moulding"):
    """A profile along the wall. section: (out into the room, up)."""
    s = sweep(name, [(-length / 2, 0, z), (length / 2, 0, z)], [(a, b) for a, b in section], mat or walnut, up=(0, 0, 1), smooth=35, parent=wall)
    s["grain"], s["shift"] = "x", (z, 0.2)
    strip(s, 2, len(section))
    shell.append(s)
    return s


BASE = [(0, 0), (0.030, 0), (0.030, 0.085), (0.024, 0.10), (0.016, 0.108), (0.014, 0.125), (0, 0.13)]
RAILS = [(0, 0), (0.018, 0.004), (0.026, 0.014), (0.030, 0.026), (0.048, 0.030), (0.052, 0.036), (0.050, 0.044), (0, 0.050)]


def lower_wall(wall, length, bays):
    back = from_mesh("back", [(-length / 2, 0.001, 0), (length / 2, 0.001, 0), (length / 2, 0.001, RAIL), (-length / 2, 0.001, RAIL)], [(0, 1, 2, 3)], walnut, parent=wall)
    back["grain"] = "x"
    shell.append(back)
    moulding(wall, length, 0, BASE)
    moulding(wall, length, RAIL - 0.05, RAILS)
    wide = length / bays
    for k in range(bays):
        panel(wall, -length / 2 + wide * (k + 0.5), (0.13 + RAIL - 0.05) / 2, wide - 0.17, RAIL - 0.18 - 0.006, fields=2)


def rib(wall, x, wide=0.15, deep=0.075, over=True):
    """A frame of the hull: up the wall, round the corner and, as a beam, half across the ceiling."""
    top = HIGH - 0.004
    path = [(x, 0, 0.0), (x, 0, 1.2), (x, 0, HIGH - COVE)]
    path += [(x, -COVE + COVE * math.cos(a), HIGH - COVE + COVE * math.sin(a)) for a in np.linspace(0, math.pi / 2, 11)[1:]]
    if over:
        path.append((x, -HALF_X, HIGH))
    w, d = wide / 2, deep
    section = [(-w, -0.002), (w, -0.002), (w, d - 0.012), (w - 0.012, d), (w - 0.032, d), (w - 0.038, d - 0.008), (-w + 0.038, d - 0.008), (-w + 0.032, d), (-w + 0.012, d), (-w, d - 0.012)]
    r = sweep("rib", path, section, walnut, up=(0, -1, 0), smooth=30, parent=wall)
    r["shift"] = (0.11 * x, 0.37 * x)
    strip(r, len(path), len(section))
    r["grain"] = "zy"  # The second one is for the part overhead.
    r.data.materials.append(timber.material)
    for face in r.data.polygons:
        if min(r.data.vertices[k].co.z for k in face.vertices) > HIGH - 0.16:
            face.material_index = 1
    shell.append(r)
    for z in np.arange(1.12, HIGH - COVE + 0.02, 0.145):  # Rivets up to the round corner.
        studs.append(lathe("rivet", [(0.011, 0), (0.010, 0.004), (0.006, 0.0075), (0, 0.0085)], brass, sides=8, turn=(90, 0, 0), at=(x, -(d - 0.0085), z), parent=wall))


def upper_wall(wall, x, wide, window):
    """The painted field between two ribs, with a window or without."""
    low, high = RAIL - 0.004, HIGH - COVE + 0.004
    z = (low + high) / 2
    holes = [circle(WINDOW_R + 0.10, x, WINDOW_Z)] if window else []
    field = plate("wall", rect(wide, high - low, x, z), 0.006, paint, holes=holes, turn=(90, 0, 0), at=(0, 0.006, 0), parent=wall)
    field["shift"] = (x * 0.7, 0.0)
    shell.append(field)
    if window:
        window_at(wall, x)


def window_at(wall, x):
    """A thick round window: a brass ring with bolts, and a tunnel through the double hull. The sea lies behind it."""
    r = WINDOW_R
    ring = lathe("ring", [(r + 0.135, 0.0), (r + 0.135, 0.022), (r + 0.127, 0.032), (r + 0.060, 0.036), (r + 0.050, 0.046), (r + 0.022, 0.052), (r + 0.004, 0.047), (r, 0.036), (r, -0.03)],
                 brass, sides=44, turn=(90, 0, 0), at=(x, 0, WINDOW_Z), parent=wall, smooth=35)
    keep_side(ring, wall, x)
    fittings.append(ring)
    tunnel = lathe("tunnel", [(r + 0.001, -0.02), (r - 0.004, -0.13), (r - 0.03, -0.14), (r - 0.034, -0.30)], iron, sides=44, turn=(90, 0, 0), at=(x, 0, WINDOW_Z), parent=wall, smooth=35)
    keep_side(tunnel, wall, x)
    fittings.append(tunnel)
    for k in range(12):
        a = 2 * math.pi * (k + 0.5) / 12
        studs.append(lathe("bolt", [(0.0165, 0), (0.0165, 0.011), (0.0135, 0.0145), (0, 0.0145)], brass, sides=6, smooth=20, turn=(90, 0, 0),
                              at=(x + (r + 0.095) * math.cos(a), -0.033, WINDOW_Z + (r + 0.095) * math.sin(a)), parent=wall))


def keep_side(obj, wall, x):
    """An open shape doesn't know its outside: turn its faces to the one who looks at it from the room."""
    me = obj.data
    bm = bmesh.new()
    bm.from_mesh(me)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    seen = 0.0
    eye = Vector((0, 0, 2.0))  # In its own axes the room is up.
    for f in bm.faces:
        c = f.calc_center_median()
        seen += f.normal.dot((eye - c).normalized()) * f.calc_area()
    if seen < 0:
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()


def sconce(wall, x, z=1.86):
    """A brass lamp at the wall with a milky globe."""
    fittings.append(lathe("plate", [(0.055, 0), (0.055, 0.008), (0.045, 0.016), (0.018, 0.020), (0, 0.022)], brass, sides=24, turn=(90, 0, 0), at=(x, -0.075, z - 0.10), parent=wall))
    arm = smooth_path([(x, -0.085, z - 0.10), (x, -0.135, z - 0.125), (x, -0.175, z - 0.105), (x, -0.180, z - 0.060)], per=5)
    fittings.append(sweep("arm", arm, 0.0075, brass, parent=wall, smooth=60))
    fittings.append(lathe("cup", [(0, -0.062), (0.020, -0.060), (0.034, -0.046), (0.036, -0.036), (0.030, -0.034)], brass, sides=20, at=(x, -0.180, z), parent=wall))
    g = sphere("globe", 0.062, globe, sides=20, rings=12, at=(x, -0.180, z + 0.005), parent=wall)
    globes.append(g)
    GLOBES.append((wall, (x, -0.180, z + 0.005)))


def framed(wall, x, z, w, h, part, tilt=0.0):
    """A drawing behind glass. part: (left, low, right, high) of the prints."""
    out = [(0, 0), (0.030, 0), (0.030, 0.012), (0.022, 0.022), (0.012, 0.022), (0.008, 0.012), (0, 0.010)]
    for ax, az, bx, bz in ((-1, -1, 1, -1), (1, -1, 1, 1), (1, 1, -1, 1), (-1, 1, -1, -1)):
        a, b = Vector((x + ax * w / 2, 0, z + az * h / 2)), Vector((x + bx * w / 2, 0, z + bz * h / 2))
        way = (b - a).normalized()
        n = Vector((-way.z, 0, way.x))  # Into the picture.
        verts, faces = [], []
        for p, s in ((a, 1), (b, -1)):
            for across, up in out:
                verts.append(p + n * (across - 0.008) + way * (s * (across - 0.008)) + Vector((0, -up, 0)))
        m = len(out)
        faces = [(k, (k + 1) % m, m + (k + 1) % m, m + k) for k in range(m)]
        bar = from_mesh("frame", verts, faces, walnut, smooth=30, parent=wall)
        look_out(bar)
        bar["grain"] = "x" if abs(way.x) > 0.5 else "z"
        pieces.append(bar)
    sheet = from_mesh("print", [(x - w / 2, -0.006, z - h / 2), (x + w / 2, -0.006, z - h / 2), (x + w / 2, -0.006, z + h / 2), (x - w / 2, -0.006, z + h / 2)], [(0, 1, 2, 3)], printed, parent=wall)
    layer = sheet.data.uv_layers.new(name="tile")
    l, b, r, t = part
    for k, uv in enumerate(((l, b), (r, b), (r, t), (l, t))):
        layer.uv[k].vector = uv
    sheet["own"] = 1
    pieces.append(sheet)


def bench(wall, x, wide=1.24):
    """A small leather sofa with deep buttons."""
    deep, seat = 0.52, 0.43
    def cushion(name, w, d, h, at, turn, nx, ny, button):
        """A buttoned pad: w along x, d along y, puffed up in z."""
        sx, sy = nx * 6, ny * 6
        verts, faces = [], []
        for j in range(sy + 1):
            for i in range(sx + 1):
                u, v = i / sx, j / sy
                gx, gy = u * nx, v * ny
                puff = 1.0
                near = 9.0
                for oy in range(0, ny + 1):
                    for ox in range(0, nx + 1):
                        bx, by = ox + (0.5 if oy % 2 else 0.0), oy
                        near = min(near, math.hypot((gx - bx), (gy - by)))
                puff = 1 - math.exp(-(near / 0.22) ** 1.2) if button else 1.0
                rim = min(u, 1 - u) * w, min(v, 1 - v) * d
                fall = min(1.0, min(rim) / 0.05)
                round_off = math.sqrt(max(0.0, 1 - (1 - fall) ** 2))
                verts.append(((u - 0.5) * w, (v - 0.5) * d, h * round_off * (0.72 + 0.28 * puff)))
        for j in range(sy):
            for i in range(sx):
                k = j * (sx + 1) + i
                faces.append((k, k + 1, k + sx + 2, k + sx + 1))
        return from_mesh(name, verts, faces, leather, at=at, turn=turn, parent=wall, smooth=80)
    front = -0.09
    pieces.append(box("base", (wide - 0.06, deep - 0.08, 0.10), walnut, bevel=0.012, at=(x, front - deep / 2, 0.19), parent=wall))
    pieces.append(cushion("seat", wide - 0.02, deep, 0.17, (x, front - deep / 2 - 0.02, seat - 0.16), (0, 0, 0), 5, 2, True))
    pieces.append(box("under", (wide - 0.02, deep, 0.07), leather, bevel=0.03, segments=3, at=(x, front - deep / 2 - 0.02, seat - 0.165), parent=wall))
    pieces.append(cushion("back", wide - 0.02, 0.44, 0.13, (x, front - 0.015, seat + 0.20), (90, 0, 0), 5, 2, True))
    pieces.append(box("backing", (wide - 0.02, 0.05, 0.46), leather, bevel=0.02, segments=3, at=(x, front - 0.005, seat + 0.20), parent=wall))
    for side in (-1, 1):
        roll = sweep("roll", [(x + side * (wide / 2 + 0.045), front - 0.02, seat + 0.17), (x + side * (wide / 2 + 0.045), front - deep - 0.03, seat + 0.15)], [(0.075 * math.cos(2 * math.pi * k / 16), 0.075 * math.sin(2 * math.pi * k / 16)) for k in range(16)], leather, parent=wall, smooth=50)
        pieces.append(roll)
        pieces.append(box("side", (0.10, deep - 0.01, 0.36), leather, bevel=0.025, segments=3, at=(x + side * (wide / 2 + 0.03), front - deep / 2 - 0.02, seat - 0.055), parent=wall))
        pieces.append(lathe("stud", [(0.055, 0), (0.050, 0.006), (0.02, 0.012), (0, 0.013)], brass, sides=20, turn=(90, 0, 0), at=(x + side * (wide / 2 + 0.045), front - deep - 0.028, seat + 0.15), parent=wall))
        for y in (front - 0.07, front - deep + 0.06):
            pieces.append(lathe("foot", [(0.026, 0), (0.030, 0.012), (0.022, 0.03), (0.034, 0.10), (0.036, 0.145), (0, 0.145)], walnut, sides=16, at=(x + side * (wide / 2 - 0.09), y, 0), parent=wall))


def cue_rack(wall, x, z=1.55):
    """Six cues at the wall between two boards."""
    rail_z = (z - 0.62, z + 0.52)
    for k, rz in enumerate(rail_z):
        outline = round_profile([(x - 0.34, -0.055), (x + 0.34, -0.055), (x + 0.34, 0.055), (x - 0.34, 0.055)], 0.03, 5)
        pieces.append(plate("board", outline, 0.022, walnut, bevel=0.005, turn=(90, 0, 0), at=(0, 0, rz), parent=wall))
        shelf = box("shelf", (0.62, 0.075, 0.022), walnut, bevel=0.005, at=(x, -0.055, rz - (0.0 if k else 0.012)), parent=wall)
        pieces.append(shelf)
    for k in range(6):
        cx = x - 0.255 + k * 0.102
        butt = rail_z[0] + 0.0
        prof = [(0, 0), (0.0148, 0.002), (0.0148, 0.012)]
        pieces.append(lathe("bumper", [(0, 0), (0.0140, 0.001), (0.0148, 0.014)], black, sides=12, at=(cx, -0.060, butt), parent=wall))
        pieces.append(lathe("butt", [(0.0148, 0.014), (0.0128, 0.42)], leather if k % 2 else walnut, sides=12, at=(cx, -0.060, butt), parent=wall, smooth=60))
        pieces.append(lathe("band", [(0.0130, 0.42), (0.0130, 0.428)], brass, sides=12, at=(cx, -0.060, butt), parent=wall))
        pieces.append(lathe("shaft", [(0.0127, 0.428), (0.0066, 1.42), (0.0066, 1.434), (0, 1.440)], maple, sides=12, at=(cx, -0.060, butt), parent=wall, smooth=60))


maple = tiled("maple", "white_maple_veneer", 0.5, size=256, bright=0.50, rough=[0.25, 0.4], mirrors=0.08, rim=0.4, bumps=0.2)
GLOBES = []


def marker(wall, x, z=1.60):
    """The brass and wood marker that billiard rooms count with: two rows of sliders."""
    pieces.append(plate("board", round_profile(rect(0.92, 0.40, x, z), 0.02, 4), 0.026, walnut, bevel=0.008, turn=(90, 0, 0), parent=wall))
    pieces.append(plate("face", rect(0.82, 0.30, x, z), 0.004, black, turn=(90, 0, 0), at=(0, -0.0255, 0), parent=wall))
    for row, value in ((0.085, 0.31), (-0.055, 0.68)):
        pieces.append(box("rail", (0.80, 0.010, 0.012), brass, bevel=0.003, at=(x, -0.036, z + row - 0.030), parent=wall))
        for k in range(21):
            tall = 0.016 if k % 5 == 0 else 0.009
            pieces.append(box("mark", (0.0035, 0.0012, tall), brass, at=(x - 0.38 + k * 0.038, -0.0300, z + row + 0.010), parent=wall))
        pieces.append(from_mesh("slider", [(x - 0.38 + 0.76 * value + dx, dy, z + row + dz) for dx, dy, dz in ((-0.011, -0.030, -0.028), (0.011, -0.030, -0.028), (0, -0.030, 0.0), (-0.011, -0.046, -0.028), (0.011, -0.046, -0.028), (0, -0.046, 0.0))],
                                [(0, 1, 2), (5, 4, 3), (0, 3, 4, 1), (1, 4, 5, 2), (2, 5, 3, 0)], brass, smooth=20, parent=wall))
        fix_normals(pieces[-1])


def hatch(wall):
    """The way out: a heavy round-cornered door with a wheel, shut."""
    z = 1.06
    def shape(w, h, r):
        return round_profile(rect(w, h, 0, z), r, 9)
    fittings.append(plate("coaming", shape(1.16, 2.06, 0.44), 0.070, iron, bevel=0.014, segments=3, holes=[shape(0.92, 1.82, 0.34)], turn=(90, 0, 0), parent=wall))
    fittings.append(plate("door", shape(0.90, 1.80, 0.33), 0.050, paint, bevel=0.016, segments=3, turn=(90, 0, 0), at=(0, 0.02, 0), parent=wall))
    fittings.append(plate("dish", round_profile(rect(0.62, 1.46, 0, z), 0.24, 9), 0.014, paint, bevel=0.012, segments=3, turn=(90, 0, 0), at=(0, -0.029, 0), parent=wall))
    fittings.append(lathe("hub", [(0.085, 0), (0.085, 0.012), (0.060, 0.026), (0.034, 0.030), (0.030, 0.085), (0.036, 0.090), (0.036, 0.110), (0.022, 0.118), (0, 0.119)], brass, sides=28, turn=(90, 0, 0), at=(0, -0.042, z), parent=wall))
    fittings.append(sweep("wheel", [(0.185 * math.cos(a), -0.142, z + 0.185 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 40, endpoint=False)], 0.0135, brass, closed=True, up=(0, 1, 0), parent=wall, smooth=60))
    for k in range(5):
        a = 2 * math.pi * k / 5 + math.pi / 2
        fittings.append(sweep("spoke", [(0.028 * math.cos(a), -0.142, z + 0.028 * math.sin(a)), (0.180 * math.cos(a), -0.142, z + 0.180 * math.sin(a))], 0.0085, brass, parent=wall, smooth=60))
    for sz in (-0.52, 0.0, 0.52):  # Dogs that press the door shut, and hinges.
        fittings.append(box("dog", (0.150, 0.026, 0.050), brass, bevel=0.009, at=(0.490, -0.083, z + sz * 1.05), parent=wall))
        fittings.append(cylinder("pin", 0.021, 0.030, brass, bevel=0.004, sides=16, axis="y", at=(0.545, -0.085, z + sz * 1.05), parent=wall))
    for sz in (-0.48, 0.48):
        fittings.append(cylinder("hinge", 0.026, 0.20, iron, bevel=0.005, sides=16, at=(-0.50, -0.090, z + sz), parent=wall))
        fittings.append(box("leaf", (0.24, 0.016, 0.12), iron, bevel=0.004, at=(-0.39, -0.050, z + sz), parent=wall))
    for k in range(26):  # Rivets around the frame.
        ring = round_profile(rect(1.04, 1.94, 0, z), 0.39, 9)
        lengths = np.cumsum([0] + [math.dist(ring[i], ring[(i + 1) % len(ring)]) for i in range(len(ring))])
        s = lengths[-1] * k / 26
        i = min(len(ring) - 1, int(np.searchsorted(lengths, s, side="right")) - 1)
        t = (s - lengths[i]) / max(1e-6, lengths[i + 1] - lengths[i])
        a, b = ring[i], ring[(i + 1) % len(ring)]
        studs.append(lathe("rivet", [(0.014, 0), (0.012, 0.006), (0.006, 0.010), (0, 0.011)], iron, sides=8, turn=(90, 0, 0), at=(a[0] + (b[0] - a[0]) * t, -0.069, a[1] + (b[1] - a[1]) * t), parent=wall))


def rose(wall, z=1.62):
    """A compass rose of brass and dark wood, laid into a round shield: the middle of the other end wall."""
    pieces.append(lathe("shield", [(0.54, 0), (0.54, 0.020), (0.525, 0.030), (0.50, 0.030), (0.49, 0.022), (0, 0.022)], walnut, sides=64, turn=(90, 0, 0), at=(0, 0, z), parent=wall, smooth=30))
    fittings.append(sweep("hoop", [(0.462 * math.cos(a), -0.024, z + 0.462 * math.sin(a)) for a in np.linspace(0, 2 * math.pi, 64, endpoint=False)], 0.0055, brass, closed=True, up=(0, 1, 0), parent=wall, smooth=60))
    for k in list(range(1, 16, 2)) + [2, 6, 10, 14] + [0, 4, 8, 12]:
        a, r = 2 * math.pi * k / 16, (0.44 if k % 4 == 0 else 0.33 if k % 2 == 0 else 0.22)
        half, up = (0.062 if k % 4 == 0 else 0.050 if k % 2 == 0 else 0.030), (0.022 if k % 4 == 0 else 0.015 if k % 2 == 0 else 0.010)
        way, side = Vector((math.sin(a), 0, math.cos(a))), Vector((math.cos(a), 0, -math.sin(a)))
        c = Vector((0, -0.021, z))
        inner = half * 1.05
        pts = [c, c + way * inner + side * half, c + way * r, c + way * inner - side * half, c + Vector((0, -up, 0)), ]
        tip = c + way * r
        ridge = c + Vector((0, -up, 0))
        verts = [ridge, c + way * inner + side * half * 0.9, tip, c + way * inner - side * half * 0.9]
        fittings.append(from_mesh("ray", verts, [(0, 1, 2)], brass, smooth=None, parent=wall))
        fittings.append(from_mesh("ray2", verts, [(0, 2, 3)], black if k % 4 == 0 else iron, smooth=None, parent=wall))
    fittings.append(lathe("boss", [(0.040, 0), (0.040, 0.016), (0.030, 0.028), (0, 0.032)], brass, sides=28, turn=(90, 0, 0), at=(0, -0.024, z), parent=wall))


def plant(x, y, seed):
    """Long arching leaves in a brass pot."""
    pieces.append(lathe("pot", [(0, 0), (0.115, 0.0), (0.125, 0.012), (0.150, 0.20), (0.165, 0.27), (0.172, 0.28), (0.168, 0.292), (0.155, 0.285), (0.150, 0.262), (0, 0.262)], brass, sides=32, at=(x, y, 0), parent=root))
    rng = np.random.default_rng(seed)
    for k in range(30):
        a, lean, long = 2.399 * k + 0.4 * rng.random(), 0.22 + 0.95 * (k / 30) + 0.12 * rng.random(), 0.62 + 0.36 * rng.random()
        rows, verts, faces = 7, [], []
        p, tilt = Vector((0.045 * math.cos(a), 0.045 * math.sin(a), 0.25)), lean * 0.45
        for i in range(rows + 1):
            t = i / rows
            wide = 0.034 * math.sin(math.pi * min(1, 0.12 + 0.88 * t) ** 0.8) * (1 - t ** 3) + 0.001
            out, up = Vector((math.cos(a), math.sin(a), 0)), Vector((0, 0, 1))
            side = Vector((-math.sin(a), math.cos(a), 0))
            fold = Vector((0, 0, 1)) * wide * 0.35
            verts += [p - side * wide + fold, p, p + side * wide + fold]
            tilt += lean * 0.30
            p = p + (out * math.sin(tilt) + up * math.cos(tilt)) * (long / rows)
        for i in range(rows):
            for j in (0, 1):
                q = i * 3 + j
                faces.append((q, q + 3, q + 4, q + 1))  # Seen from above. The other side is a second sheet just below it.
        o = from_mesh("leaf", verts, faces, leaf, at=(x, y, 0), parent=root, smooth=80)
        under = from_mesh("leaf", [tuple(Vector(v) - Vector((0, 0, 0.0008))) for v in verts], [tuple(reversed(f)) for f in faces], leaf, at=(x, y, 0), parent=root, smooth=80)
        pieces.extend([o, under])


def side_table(x, y):
    """A small round table with a brass foot, two glasses' worth of room and a book."""
    pieces.append(lathe("top", [(0, 0.555), (0.21, 0.555), (0.232, 0.562), (0.238, 0.574), (0.232, 0.586), (0.222, 0.588), (0, 0.588)], walnut, sides=40, at=(x, y, 0), parent=root, smooth=35))
    pieces.append(look_out(lathe("stem", [(0.15, 0), (0.152, 0.010), (0.10, 0.022), (0.030, 0.040), (0.020, 0.07), (0.018, 0.30), (0.026, 0.33), (0.018, 0.36), (0.020, 0.52), (0.07, 0.556)], brass, sides=28, at=(x, y, 0), parent=root)))
    for k, (w, d, h, turn, m) in enumerate(((0.155, 0.215, 0.026, 14, leather), (0.140, 0.200, 0.020, -9, paint))):
        z = 0.588 + (0.026 if k else 0)
        pieces.append(box("book", (w, d, h), m, bevel=0.003, at=(x - 0.03, y + 0.02, z + h / 2), turn=(0, 0, turn), parent=root))
        pieces.append(box("leaves", (w - 0.004, d - 0.012, h - 0.007), milk, at=(x - 0.028, y + 0.02, z + h / 2), turn=(0, 0, turn), parent=root))


# The floor: planks, and a carpet with a border under the table and the players.
RUG_X, RUG_Y = 2.10, 3.02
ground = []
for x0, y0, x1, y1 in ((-HALF_X, -HALF_Y, HALF_X, 0.02 - RUG_Y), (-HALF_X, RUG_Y - 0.02, HALF_X, HALF_Y), (-HALF_X, 0.02 - RUG_Y, 0.02 - RUG_X, RUG_Y - 0.02), (RUG_X - 0.02, 0.02 - RUG_Y, HALF_X, RUG_Y - 0.02)):
    ground.append(from_mesh("Planks", [(x0, y0, 0), (x1, y0, 0), (x1, y1, 0), (x0, y1, 0)], [(0, 1, 2, 3)], planks, parent=root))
    ground[-1]["grain"] = "y"
rug = plate("Rug", round_profile([(-2.10, -3.02), (2.10, -3.02), (2.10, 3.02), (-2.10, 3.02)], 0.05, 4), 0.010, border, bevel=0.004, holes=[rect(3.90, 5.74)], parent=root)
rug_in = from_mesh("RugIn", [(-1.952, -2.872, 0.0085), (1.952, -2.872, 0.0085), (1.952, 2.872, 0.0085), (-1.952, 2.872, 0.0085)], [(0, 1, 2, 3)], carpet, parent=root)
for o in (rug, rug_in):
    o["grain"] = "y"
ground += [rug, rug_in]

far, near = at_wall("Far", 0, HALF_Y, 0), at_wall("Near", 0, -HALF_Y, 180)
right, left = at_wall("Right", HALF_X, 0, -90), at_wall("Left", -HALF_X, 0, 90)
for wall in (right, left):
    lower_wall(wall, 2 * HALF_Y, 5)
    for k in range(5):
        x = -HALF_Y + BAY * (k + 0.5)
        upper_wall(wall, x, BAY + 0.002, window=k % 2 == 0)
    for k in range(6):
        x = -HALF_Y + BAY * k
        rib(wall, max(-HALF_Y + 0.075, min(HALF_Y - 0.075, x)))
    for x in (-BAY * 1.5, -BAY * 0.5, BAY * 0.5, BAY * 1.5):
        sconce(wall, x)
    cove = [(-COVE + COVE * math.cos(a), HIGH - COVE + COVE * math.sin(a)) for a in np.linspace(0, math.pi / 2, 13)]
    verts = [(sx * HALF_Y, y, z) for sx in (-1, 1) for y, z in cove]
    o = from_mesh("Cove", verts, [(k, k + 1, 14 + k, 13 + k) for k in range(12)], paint, smooth=60, parent=wall)
    keep = o.data.polygons[6].normal
    if keep.y > 0:
        o.data.flip_normals()
    o["grain"] = "x"
    strip(o, 2, 13)
    shell.append(o)

for wall in (far, near):
    wide = 2 * HALF_X
    if wall is near:
        lower_wall(wall, wide, 3)
    else:
        for side in (-1, 1):  # Beside the door only.
            part = empty("side", (side * (HALF_X + 0.62) / 2, 0, 0), wall)
            lower_wall(part, HALF_X - 0.62, 1)
        shell.append(plate("behind", rect(1.40, RAIL + 0.1, 0, RAIL / 2), 0.004, paint, turn=(90, 0, 0), at=(0, 0.004, 0), parent=wall))
    # The end walls follow the round corners up to the ceiling.
    outline = [(-HALF_X, RAIL - 0.004), (HALF_X, RAIL - 0.004), (HALF_X, HIGH - COVE)]
    outline += [(HALF_X - COVE + COVE * math.cos(a), HIGH - COVE + COVE * math.sin(a)) for a in np.linspace(0, math.pi / 2, 13)[1:]]
    outline += [(-HALF_X + COVE - COVE * math.sin(a), HIGH - COVE + COVE * math.cos(a)) for a in np.linspace(0, math.pi / 2, 13)]
    shell.append(plate("End", outline, 0.006, paint, turn=(90, 0, 0), at=(0, 0.006, 0), parent=wall))
    for x in (-0.98, 0.98):
        path = [(x, 0, 0), (x, 0, HIGH - 0.02)]
        w, d = 0.065, 0.055
        r = sweep("post", path, [(-w, -0.002), (w, -0.002), (w, d - 0.01), (w - 0.01, d), (-w + 0.01, d), (-w, d - 0.01)], walnut, up=(0, -1, 0), smooth=30, parent=wall)
        r["grain"] = "z"
        strip(r, 2, 6)
        shell.append(r)
    top = sweep("beam", [(-HALF_X + 0.25, 0, HIGH - 0.075), (HALF_X - 0.25, 0, HIGH - 0.075)], [(0, -0.075), (0.055, -0.065), (0.065, -0.055), (0.065, 0.075), (0, 0.075)], timber, up=(0, 0, 1), smooth=30, parent=wall)
    top["grain"] = "x"
    strip(top, 2, 5)
    shell.append(top)

# The ceiling: boards between the beams, with a strip of moulding along the round corners, and eight lamps.
boards = from_mesh("Boards", [(-HALF_X + COVE, -HALF_Y, HIGH), (HALF_X - COVE, -HALF_Y, HIGH), (HALF_X - COVE, HALF_Y, HIGH), (-HALF_X + COVE, HALF_Y, HIGH)], [(3, 2, 1, 0)], timber, parent=root)
boards["grain"] = "y"
shell.append(boards)
for side in (-1, 1):
    b = box("Strip", (0.07, 2 * HALF_Y, 0.035), timber, bevel=0.010, at=(side * (HALF_X - COVE), 0, HIGH - 0.012), parent=root)
    shell.append(b)
b = box("Keel", (0.13, 2 * HALF_Y, 0.10), timber, bevel=0.012, at=(0, 0, HIGH - 0.045), parent=root)
shell.append(b)
on, off = empty("LampsOn", parent=root), empty("LampsOff", parent=root)
panes_on, panes_off = [], []
for x, y in LAMPS:
    fittings.append(lathe("lampring", [(0.262, 0.0), (0.262, -0.030), (0.252, -0.040), (0.238, -0.040), (0.230, -0.030), (0.230, -0.012)], brass, sides=48, at=(x, y, HIGH), parent=root, smooth=35))
    pane = [(0, -0.026), (0.10, -0.0245), (0.18, -0.020), (0.231, -0.012)]
    for where, m, parts in ((on, milk_on, panes_on), (off, milk, panes_off)):
        parts.append(lathe("pane", pane, m, sides=48, at=(x, y, HIGH), parent=where, smooth=60))

# What stands and hangs there. Seen from the players' side: rack and drawing left, marker and chart right.
cue_rack(left, -BAY)
framed(left, BAY, 1.62, 0.96, 0.768, (0.0, 0.0, 0.625, 1.0))
marker(right, BAY)
framed(right, -BAY, 1.62, 0.60, 0.80, (0.625, 0.0, 1.0, 1.0))
hatch(far)
rose(near)
for wall, x in ((left, -2 * BAY), (right, 2 * BAY), (left, 2 * BAY), (right, -2 * BAY)):
    bench(wall, x)
plant(-1.62, 3.36, 4)
plant(1.62, 3.36, 9)
side_table(-1.62, -3.30)
side_table(1.62, -3.30)

# The sea: a bent sheet well behind each long wall, so that the windows show depth when the head moves.
seas = []
for sx in (-1, 1):
    n, verts, faces = 16, [], []
    for i in range(n + 1):
        t = i / n * 2 - 1
        verts += [(sx * (HALF_X + 1.25 - 0.35 * t * t), t * (HALF_Y + 0.8), z) for z in (0.1, 3.0)]
    faces = [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(n)]
    o = from_mesh("sea", verts, faces, sea, smooth=80, parent=root)
    if o.data.polygons[8].normal.x * sx > 0:
        o.data.flip_normals()
    layer = o.data.uv_layers.new(name="tile")
    for p in o.data.polygons:
        for k in p.loop_indices:
            v = o.data.vertices[o.data.loops[k].vertex_index].co
            layer.uv[k].vector = ((v.y / (2 * HALF_Y + 1.6) + 0.5) * (1 if sx > 0 else -1) + (0.0 if sx > 0 else 0.37), (v.z - 0.1) / 2.9)
    o["own"] = 1
    seas.append(o)

# ---------- Joining, light ----------

bpy.context.view_layer.update()
every = ground + shell + fittings + studs + globes + pieces + panes_on + panes_off
for wall in (far, near, right, left):
    drop_hidden([o for o in shell + fittings + studs + pieces if o.parent in (wall, *wall.children) and not o.get("own")], wall.matrix_world.to_3x3() @ Vector((0, 1, 0)))
drop_hidden([rug, rug_in], (0, 0, -1))
drop_hidden([o for o in shell if o.parent == root], (0, 0, 1))
map_tiles([o for o in every if not o.get("own")])
made = [melt("Floor", ground, root), melt("Shell", shell, root), melt("Fittings", fittings, root), melt("Studs", studs, root), melt("Pieces", pieces, root)]
globe_all = melt("Globes", globes, root)
globe_all.visible_shadow = globe_all.visible_diffuse = False  # The light sits inside.
pane_on, pane_off = melt("PanesOn", panes_on, on), melt("PanesOff", panes_off, off)
sea_obj = melt("Sea", seas, root)
GLOBES = [wall.matrix_world @ Vector(p) for wall, p in GLOBES]
triangles = sum(len(p.vertices) - 2 for o in made + [globe_all, pane_on, pane_off, sea_obj] for p in o.data.polygons)
print(f"HB room: {triangles} triangles, " + ", ".join(f"{o.name} {sum(len(p.vertices) - 2 for p in o.data.polygons)}" for o in made))


def lamp(kind, at, energy, size, color, spread=180, turn=(0, 0, 0), size_y=None):
    l = bpy.data.lights.new("lamp", "AREA" if kind != "POINT" else "POINT")
    if kind != "POINT":
        l.shape = kind
        l.size = size
        if size_y:
            l.size_y = size_y
        l.spread = math.radians(spread)
    else:
        l.shadow_soft_size = size
    l.energy, l.color = energy, color
    o = link(bpy.data.objects.new("lamp", l))
    o.location, o.rotation_euler = at, [math.radians(a) for a in turn]
    LAMP_OBJECTS.append(o)
    return o


LAMP_OBJECTS = []


def mood(name):
    for o in LAMP_OBJECTS:
        bpy.data.objects.remove(o)
    LAMP_OBJECTS.clear()
    tennis = name == "tennis"
    pane_on.hide_render, pane_off.hide_render = not tennis, tennis
    tint = DAY if tennis else WARM
    if tennis:
        for x, y in LAMPS:
            lamp("DISK", (x, y, HIGH - 0.05), 34, 0.46, DAY)
    else:
        for y in (-0.72, 0, 0.72):  # The lamp that comes with the pool tables, 1.05 m over the cloth.
            lamp("DISK", (0, y, 0.762 + 1.05 + 0.10), 11, 0.34, WARM, spread=125)
    for p in GLOBES:
        lamp("POINT", p, 2.0 if tennis else 5.0, 0.062, WARM if not tennis else DAY)
    for m, strength in ((globe, 1.0), (milk_on, 1.0)):
        m.bsdf.inputs["Emission Strength"].default_value = strength
    return tint


if "shape" in ARGS:
    scene.cycles.max_bounces = 6
    eyes = {"long": ((0.9, -3.2, 1.6), (-0.3, 2.0, 1.2)), "back": ((-0.9, 3.0, 1.6), (0.3, -2.0, 1.2)), "side": ((-1.6, -0.6, 1.6), (2.6, 0.5, 1.35)), "bench": ((0.6, -1.4, 1.4), (2.5, -3.2, 0.7))}
    for word, exposure in (("pool", 0.7), ("tennis", -0.3)):
        mood(word)
        look(folder, eyes, name="shape-" + word, samples=40, exposure=exposure)
elif "elsewhere" in ARGS:
    # What balls and rails mirror under the same lamps, but without this room: in the dark hall, and with the ship around them.
    scene.cycles.max_bounces = 6
    room = made + [globe_all, pane_on, pane_off, sea_obj]
    plain = {word: Mat(word, color, rough=0.8, dirt=0, grain=0).material for word, color in (("dark", (0.006, 0.007, 0.009)), ("ship", (0.20, 0.23, 0.25)))}
    for word, at in (("pool", (0, 0, 0.762)), ("tennis", (0, 0, 0.76))):
        tint = mood(word)
        white = probe(at, tint) / 0.9  # As bright as the painted light, which knows the room.
        for o in room[len(made):]:
            o.hide_render = True
        for o in LAMP_OBJECTS:
            o.hide_render = o.data.type == "POINT"
        was = [[slot.material for slot in o.material_slots] for o in made]
        for where, stuff in plain.items():
            if where == "ship" and word == "pool":  # The ship has lamps of its own, and the pool lamp hardly reaches its walls.
                body = next(n for n in stuff.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
                body.inputs["Emission Color"].default_value = (0.85, 0.97, 1.0, 1.0)
                body.inputs["Emission Strength"].default_value = 0.09 * white
            for o in made:
                for slot in o.material_slots:
                    slot.material = stuff
            sky(folder, f"{word}-{where}", (0, 0, 0.95), tint, edge=64, white=white, samples=256)
            if where == "ship":
                next(n for n in stuff.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Emission Strength"].default_value = 0
        for o, kept in zip(made, was):
            for slot, stuff in zip(o.material_slots, kept):
                slot.material = stuff
        for o in room:
            o.hide_render = False
else:
    size = 1024
    for o, fine in zip(made, (1.25, 1.0, 0.8, 0.45, 1.0)):
        o["light"], o["lit"] = "room-*", fine
    only_sky = "onlysky" in ARGS  # Only what shiny things mirror; everything else stays as it is.
    if not only_sky:
        unwrap_light(made, size, margin=2)
        print("HB unwrapped")
    scene.cycles.max_bounces = 8
    for word, at, curve in (("pool", (0, 0, 0.762), 0.76), ("tennis", (0, 0, 0.76), 1.0)):
        tint = mood(word)
        white = probe(at, tint) / 0.9
        print(f"HB {word}: paper in the middle {white * 0.9:.2f}")
        if not only_sky:
            paint_light(made, folder, "room-" + word, size, white=white, tint=tint, samples=384, curve=curve)
        if only_sky or "sky" in ARGS:
            sky(folder, word, (0, 0, 0.95), tint, white=white, samples=256)
            if word == "pool":
                sky(folder, "pool-room", (0, 0, 0.95), tint, edge=64, white=white, samples=256, lamps=False)  # For the room itself.
    if not only_sky:
        write_looks(folder)
        export("gamesroom", folder, {m: m for m in hbkit.ALL})
