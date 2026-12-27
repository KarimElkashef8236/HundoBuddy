"""The table for table tennis: a tournament table of 2.74 x 1.525 m on a white undercarriage, its net, the light on it and its
shadow on the floor. It also takes the light of the tennis mood (light-tennis) from the same plain stand-in for the room.

The origin is the middle of the top, the floor lies at -0.76. Blender: x across, y along the table, z up; in the game x across,
z along, y up, as in src/Tennis (TableRoot). Top, net and overhang have the numbers of src/Tennis/BallTable.cs.

Nodes, all beside each other: Table (everything that never moves, with the net's posts), Net (netting and band: the game bends
it), Shade_tt (the shadow, 13 mm over the floor as under the pool tables: the carpet of the games room is 8.5 mm thick).
Net: 41 columns of points from x = -0.915 to 0.915, 6 rows in the netting and 9 around the band. It hangs straight at y = 0,
so a point's place tells how far it may be pushed aside; the order of the points means nothing.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit
from hbhall import *
import hbhall

HX, HY, THICK, FLOOR, UNDER = 0.7625, 1.37, 0.025, -0.76, -0.060  # Ball.HalfWidth, HalfLength; TennisShapes.FloorY; Ball.Under
NET_HALF, NET_HIGH, BAND = 0.915, 0.1525, 0.012                   # Ball.NetHalfWidth, NetHeight
LINE, MIDDLE = 0.020, 0.003
SHAPE = "shape" in ARGS
FOLDER = os.path.join(hbkit.WORK, "tennistable")
os.makedirs(FOLDER, exist_ok=True)
TINT = (1.0, 0.95, 0.88)
BLUE, WHITE = (0.004, 0.085, 0.230), (0.78, 0.79, 0.77)
scene = reset()


# ---------- Pictures of the top and the netting, made here ----------

def noise(size, low, high, seed):
    """Even noise that repeats, with grains between so many and so many to a side. Its spread is 1."""
    f = np.fft.fftfreq(size) * size
    r = np.sqrt(f[None] ** 2 + f[:, None] ** 2)
    keep = np.exp(-(np.log(np.maximum(r, 0.1) / math.sqrt(low * high)) / (0.5 * math.log(high / low))) ** 2)
    a = np.fft.ifft2(np.fft.fft2(np.random.default_rng(seed).normal(size=(size, size))) * keep).real
    return (a / a.std()).astype(np.float32)


def put(name, kind, a):
    a = a[..., None].repeat(3, 2) if a.ndim == 2 else a
    np.save(os.path.join(FOLDER, f"{name}_{kind}.npy"), (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))


def relief(height):
    """height in pixels -> bumps, +y up as Blender and Unity have it."""
    dx = (np.roll(height, -1, 1) - np.roll(height, 1, 1)) / 2
    dy = (np.roll(height, -1, 0) - np.roll(height, 1, 0)) / 2
    n = np.stack([-dx, -dy, np.ones_like(dx)], 2)
    return n / np.sqrt((n * n).sum(2, keepdims=True)) * 0.5 + 0.5


TILE, PIXELS = 0.064, 256  # One picture of the field is 64 mm wide: 4 pixels to a millimetre. That of the lines is twice as wide.
EDGE_AT, LINE_AT = 0.024, 0.106  # Where the table's rim and the middle line lie in the picture of the lines, in metres.


def paint_top():
    grains, soft = noise(PIXELS, 35, 95, 1), noise(PIXELS, 9, 30, 2)
    fine = 1 + 0.030 * grains + 0.010 * soft
    rough = 0.50 + 0.025 * grains + 0.010 * soft
    field = np.array(BLUE, np.float32)[None, None] * fine[..., None]
    put("ttfield", "base", field)
    put("ttfield", "rough", rough)
    put("ttfield", "metal", np.zeros((PIXELS, PIXELS), np.float32))
    put("ttfield", "normal", relief(0.10 * grains))
    # The lines: white from the picture's left side to 20 mm inside the rim, and the thin one for the middle.
    grains, rough, field = (np.concatenate([a, a], 1) for a in (grains, rough, field))
    x = (np.arange(2 * PIXELS) + 0.5) / PIXELS * TILE
    cover = lambda inside: np.clip(inside / (TILE / PIXELS) + 0.5, 0, 1)
    white = np.maximum(cover(EDGE_AT + LINE - x), cover(MIDDLE / 2 - np.abs(x - LINE_AT)))
    white[-2:] = 1.0  # The picture repeats, so its right side meets white.
    white = np.repeat(white[None], PIXELS, 0).astype(np.float32)
    colour = np.array(WHITE, np.float32)[None, None] * (1 + 0.006 * grains)[..., None]
    put("ttline", "base", field * (1 - white[..., None]) + colour * white[..., None])
    put("ttline", "rough", rough * (1 - white) + 0.46 * white)
    put("ttline", "metal", np.zeros(white.shape, np.float32))
    put("ttline", "normal", relief(0.10 * grains * (1 - 0.5 * white) + 0.35 * white))


CELL, CELLS_WIDE, SHEET = 0.0125, 8, 512  # Meshes of 12.5 mm, eight in a picture, which holds the net's whole height.


def paint_netting():
    """How much the strings cover: thin, stretched tight, thicker where they cross."""
    wide = CELL * CELLS_WIDE
    x = (np.arange(SHEET) + 0.5) / SHEET * wide
    z = (np.arange(SHEET) + 0.5) / SHEET * NET_HIGH
    x, z = np.meshgrid(x, z)
    waver = lambda seed: noise(SHEET, 3, 14, seed) * 0.00005
    # The rows hang down from the band.
    from_band = NET_HIGH - BAND - z
    across = np.abs((x + waver(3) + CELL / 2) % CELL - CELL / 2)
    down = np.abs((from_band + waver(4) + CELL / 2) % CELL - CELL / 2)
    knot = np.exp(-(across ** 2 + down ** 2) / 0.0011 ** 2)
    half = 0.00049 * (1 + 0.75 * knot + 0.03 * noise(SHEET, 20, 90, 5))
    soft = max(wide, NET_HIGH) / SHEET
    share = np.maximum(np.clip((half - across) / soft + 0.5, 0, 1), np.clip((half - down) / soft + 0.5, 0, 1))
    share = np.maximum(share, np.clip((0.0034 - z) / soft + 0.5, 0, 1))  # The cord along the table.
    share = np.clip(share * 0.96, 0, 1)
    a = np.where(share <= 0.04045, share / 12.92, ((share + 0.055) / 1.055) ** 2.4)  # See shade_picture.
    put("netting", "base", a.astype(np.float32))


paint_top()
paint_netting()


def own(name, mirrors, rim, sharpest, **more):
    """A material whose pictures were painted above. metres: how wide one of them is."""
    LOOKS[name] = {"kind": 0, "set": name, "mirrors": mirrors, "rim": rim, "sharpest": sharpest, "hollows": 0, **more}
    m = Mat(name, dirt=0, grain=0)
    px = {}
    for kind in ("base", "rough", "normal"):
        a = np.load(os.path.join(FOLDER, f"{name}_{kind}.npy")).astype(np.float32) / 65535
        image = bpy.data.images.new(f"{name}_{kind}", a.shape[1], a.shape[0], float_buffer=True, is_data=kind != "base")
        image.pixels.foreach_set(np.concatenate([a, np.ones(a.shape[:2] + (1,), np.float32)], 2).reshape(-1))
        image.pack()
        node, uv = m.node("ShaderNodeTexImage"), m.node("ShaderNodeUVMap")
        node.image, uv.uv_map = image, "tile"
        m.t.links.new(uv.outputs[0], node.inputs["Vector"])
        px[kind] = node.outputs["Color"]
    m.set_base(px["base"])
    m.t.links.new(px["rough"], m.bsdf.inputs["Roughness"])
    bump = m.node("ShaderNodeNormalMap")
    bump.uv_map = "tile"
    m.t.links.new(px["normal"], bump.inputs["Color"])
    m.t.links.new(bump.outputs[0], m.bsdf.inputs["Normal"])
    return m


field = own("ttfield", 0.030, 0.2, 6.5, shrink_data=2, quality=84, quality_normal=72)
line = own("ttline", 0.030, 0.2, 6.5, shrink_data=2, quality=88, quality_normal=72)
slab = plain("slab", (0.005, 0.040, 0.105), rough=0.45)
frame = plain("frame", (0.022, 0.026, 0.030), rough=0.42, mirrors=0.05)
shell = plain("shell", (0.60, 0.585, 0.545), rough=0.34, mirrors=0.06, rim=0.3)
orange = plain("orange", (0.74, 0.155, 0.015), rough=0.35, mirrors=0.06)
rubber = plain("rubber", (0.016, 0.017, 0.018), rough=0.7)
steel = plain("steel", (0.36, 0.37, 0.38), rough=0.30, mirrors=0.20, rim=0.5)  # Zinc, not bare metal: that would mirror the lamps under the table, too.
cloth = plain("band", (0.76, 0.76, 0.74), rough=0.85, mirrors=0.02)
netting = Mat("netting", (0.012, 0.014, 0.017), rough=0.7, dirt=0, grain=0)
LOOKS["netting"] = {"kind": 4, "set": "netting", "quality": 54}


def see_through(m, name):
    """In Blender the netting has holes, too: for its shadow and the pictures."""
    a = np.load(os.path.join(FOLDER, name + "_base.npy")).astype(np.float32) / 65535
    a = np.where(a <= 0.0031308, a * 12.92, 1.055 * np.maximum(a, 1e-9) ** (1 / 2.4) - 0.055).astype(np.float32)
    image = bpy.data.images.new(name, a.shape[1], a.shape[0], float_buffer=True, is_data=True)
    image.pixels.foreach_set(np.concatenate([a, np.ones(a.shape[:2] + (1,), np.float32)], 2).reshape(-1))
    image.pack()
    node, uv, mix, clear = m.node("ShaderNodeTexImage"), m.node("ShaderNodeUVMap"), m.node("ShaderNodeMixShader"), m.node("ShaderNodeBsdfTransparent")
    node.image, uv.uv_map = image, "tile"
    m.t.links.new(uv.outputs[0], node.inputs["Vector"])
    m.t.links.new(node.outputs["Color"], mix.inputs[0])
    m.t.links.new(clear.outputs[0], mix.inputs[1])
    m.t.links.new(m.bsdf.outputs[0], mix.inputs[2])
    m.t.links.new(mix.outputs[0], m.out.inputs["Surface"])


see_through(netting, "netting")


# ---------- The top: two halves that meet under the net ----------
# STRIP: how wide the strip along the rim is that has its own coordinates. The middle line ends there, half a millimetre before the white of the rim.
STRIP, THIN, ROUND, JOINT, CORNER, STEPS = LINE + 0.0005, 0.015, 0.0016, 0.0008, 0.003, 3


def half_top(s):
    """One half. The rim's lines are strips with their own coordinates: across them always the distance from the rim."""
    verts, faces, mats, uvs, lights, index = [], [], [], [], [], {}

    def point(p):
        key = tuple(round(v, 6) for v in p)
        if key not in index:
            index[key] = len(verts)
            verts.append(p)
        return index[key]

    def face(points, mat, uv, light, out):
        """light: the place of each corner in the picture of light, see BRIGHT. out: where the face looks."""
        ids, a = [], []
        for p, c, l in zip(points, uv, light):
            if (i := point(p)) not in ids:
                ids.append(i)
                a.append((c, l))
        p, q, r = (Vector(verts[i]) for i in ids[:3])
        if (q - p).cross(r - p).dot(Vector(out)) < 0:
            ids, a = ids[::-1], a[::-1]
        faces.append(ids)
        mats.append(mat)
        uvs.append([c for c, _ in a])
        lights.append([l for _, l in a])

    r, w, j, low = ROUND, STRIP, JOINT, -THICK

    def rim(d):
        """The outline of this half so far inside its rim, from the net along +x, around both corners and back: (x, y, length so far)."""
        out, c = [(HX - d, j)], CORNER
        for side in (1, -1):
            for k in range(STEPS + 1):
                a = math.pi / 2 * (k if side > 0 else STEPS - k) / STEPS
                out.append((side * (HX - c + (c - d) * math.cos(a)), HY - c + (c - d) * math.sin(a)) if d < c else (side * (HX - d), HY - d))
            if side > 0:
                out += [(THIN, HY - d), (-THIN, HY - d)]
        return out + [(-(HX - d), j)]

    at = [0.0]  # How far along the rim each of its points is. The same for all levels.
    for a, b in zip(rim(0.0), rim(0.0)[1:]):
        at.append(at[-1] + math.dist(a, b))
    # Levels of the rim: (distance from the outline, height, how far down in the picture of light: the round edge gets more room than it has).
    levels = [(w, 0.0, None), (r, 0.0, 0.0), (r * 0.30, -r * 0.30, 0.012), (0.0, -r, 0.024), (0.0, low + 0.001, 0.056), (0.001, low, 0.064)]
    n = len(at)
    for (d0, z0, l0), (d1, z1, l1) in zip(levels, levels[1:]):
        one, two = rim(d0), rim(d1)
        flat, dark = l0 is None, z1 < -r - 1e-6
        for k in range(n - 1):
            p = [(*one[k], z0), (*two[k], z1), (*two[k + 1], z1), (*one[k + 1], z0)]
            m = (Vector(p[1]) + Vector(p[2])) / 2
            along = [at[k], at[k], at[k + 1], at[k + 1]]
            uv = [((EDGE_AT + d) / (2 * TILE), a / TILE) for d, a in zip((d0, d1, d1, d0), along)]
            light = [("flat", q[0], q[1]) for q in p] if flat else [("rim", a, l) for a, l in zip(along, (l0, l1, l1, l0))]
            out = (0, 0, 1) if flat else outward(m, z1 == low)
            face([(x, s * y, z) for x, y, z in p], 2 if dark else 1, uv, light, (out[0], s * out[1], out[2]))
    mid = lambda x, y: ((LINE_AT + x) / (2 * TILE), y / TILE)
    p = [(-THIN, j), (THIN, j), (THIN, HY - w), (-THIN, HY - w)]
    face([(x, s * y, 0) for x, y in p], 1, [mid(*q) for q in p], [("flat", *q) for q in p], (0, 0, 1))
    for side in (-1, 1):
        p = [(side * THIN, j), (side * (HX - w), j), (side * (HX - w), HY - w), (side * THIN, HY - w)]
        face([(x, s * y, 0) for x, y in p], 0, [(x / TILE, s * y / TILE) for x, y in p], [("flat", *q) for q in p], (0, 0, 1))
    o = from_mesh(f"top{s}", verts, faces, None, smooth=None)
    for m in (field, line, slab):
        o.data.materials.append(m.material)
    layer, bright = o.data.uv_layers.new(name="tile"), o.data.uv_layers.new(name="light")
    assert len(o.data.polygons) == len(faces)
    for p, m, uv, light in zip(o.data.polygons, mats, uvs, lights):
        p.material_index = m
        for k, c, l in zip(p.loop_indices, uv, light):
            layer.uv[k].vector, bright.uv[k].vector = c, bright_place(s, *l)
    o.data.uv_layers.active = layer
    shade(o, 50)
    # The flat parts stay flat, whatever the round rim does.
    weighted(o)
    o["fixed"] = 1
    return o


def outward(m, below):
    """Where the rim looks at a point of it, for a half that lies towards +y."""
    if below:
        return (0, 0, -1)
    x, y = max(0.0, abs(m.x) - (HX - CORNER)), max(0.0, m.y - (HY - CORNER))
    return (math.copysign(x, m.x), y, 0.0)


# The top and the net's band are white and brightly lit, what is under the table is dark. In a JPEG dark and bright places that share a square of 8 x 8
# pixels leave smudges on the white. So the bright parts lie together on a sheet of their own (in metres, about 4 mm to a pixel), with GAP between them.
GAP, SIDE = 0.070, 0.064 + 0.070
RIM = 2 * (HX + HY) - 2 * JOINT  # A little more than the length of a rim.
SHEET_WIDE, SHEET_HIGH = 2 * HY + 2.5 * GAP, 2 * HX + 0.8 * GAP + 3 * SIDE + 0.8 * GAP


def bright_place(s, what, a, b):
    """Where a point of the bright parts lies on their sheet."""
    edge = 0.8 * GAP
    if what == "flat":  # x and y on the top.
        return edge + (b if s < 0 else HY + GAP - JOINT + b), edge + HX + a
    up = edge + 2 * HX + GAP + (b if what == "rim" else 0)
    if what == "rim":  # Along the rim, down from the top. It is squeezed a little lengthwise: light changes slowly there.
        return edge + a / RIM * (SHEET_WIDE - 2 * edge), up + (0 if s < 0 else SIDE)
    return edge + a, up + 2 * SIDE + b


def underside(s):
    """What lies below a half: hardly ever seen, so its light may be coarse."""
    x, y0, y1 = HX - 0.0016, s * JOINT, s * (HY - 0.0016)
    o = from_mesh(f"below{s}", [(-x, y0, -THICK), (x, y0, -THICK), (x, y1, -THICK), (-x, y1, -THICK)], [(3, 2, 1, 0) if s > 0 else (0, 1, 2, 3)], slab, smooth=None)
    o["lit"] = 0.45
    return o


# ---------- The frame below ----------

def tube(name, path, wide, tall, mat, up=(0, 0, 1), corner=0.35, points=3, **more):
    """A bent tube with a rounded rectangle for a section. wide across, tall along up."""
    r = corner * min(wide, tall)
    section = round_profile([(-wide / 2, -tall / 2), (wide / 2, -tall / 2), (wide / 2, tall / 2), (-wide / 2, tall / 2)], r, points - 1)
    o = sweep(name, path, section, mat, up=up, smooth=45, **more)
    return strip(o, len(path), len(section))


def bent(points, radius, segments=5, closed=False):
    """A path in two coordinates, its corners rounded."""
    return round_profile(points, radius, segments, closed=closed)


ARCH, STAYS, LEGS = 0.27, 0.745, 0.96  # Along the table: the wheels' arch, the bar that the stays hold, the legs.


def apron(s):
    """The steel frame right under the rim: what a ball hits below the edge of the top."""
    inset, wide, tall = 0.0100, 0.020, UNDER + THICK
    x, y0, y1 = HX - inset - wide / 2, 0.016, HY - inset - wide / 2
    near, far = bent([(0, y0), (x, y0), (x, 0.5)], 0.010, 1, closed=False)[:-1], bent([(x, 0.5), (x, y1), (0, y1)], 0.035, 3, closed=False)[1:-1]
    half = near + far
    path = half + [(-p, q) for p, q in reversed(half)]  # Starts and ends below the net.
    z = (UNDER - THICK) / 2
    o = [tube(f"apron{s}", [(p, s * q, z) for p, q in path], wide, abs(tall), frame, corner=0.14, points=2, caps=False)]
    for y in (ARCH, STAYS, LEGS):  # Bars right under the top, which everything below hangs on.
        o.append(tube(f"cross{s}{y}", [(-x + 0.008, s * y, -0.0415), (x - 0.008, s * y, -0.0415)], 0.030, 0.033, frame, caps=False, points=2))
    for side in (-1, 1):  # Where the two stays of each side end.
        o.append(box(f"lug{s}{side}", (0.092, 0.040, 0.034), frame, bevel=0.004, segments=1, at=(side * 0.510, s * STAYS, -0.0670)))
    # Rubber around both corners, inside the outline of the top.
    for side in (-1, 1):
        a, b, out = HX - inset, HY - inset, []
        ring = bent([(a - 0.095, b), (a, b), (a, b - 0.095)], 0.045, 5)
        guard = sweep(f"guard{s}{side}", [(side * p, s * q, z - 0.0006) for p, q in ring], round_profile([(-0.003, -0.0200), (0.0055, -0.0200), (0.0055, 0.0180), (-0.003, 0.0180)] if side * s < 0 else
                      [(-0.0055, -0.0200), (0.003, -0.0200), (0.003, 0.0180), (-0.0055, 0.0180)], 0.0025, 1), rubber, smooth=45)
        o.append(strip(guard, len(ring), 8))
    return o


def saddle(name, x, y):
    """Holds a tube under a cross bar: it reaches up around the bar and sits on the tube."""
    return box(name, (0.070, 0.052, 0.030), frame, bevel=0.004, segments=1, at=(x, y, -0.0640))


def end_legs(s):
    """One bent tube from foot to foot, with feet that can be turned to level the table."""
    y, foot, top = s * LEGS, FLOOR + 0.050, -0.090
    path = [(p, y, q) for p, q in bent([(-0.600, foot), (-0.520, top), (0.520, top), (0.600, foot)], [0, 0.17, 0.17, 0], 5)]
    o = [tube(f"legs{s}", path, 0.030, 0.062, shell, up=(0, 1, 0), corner=0.45, points=3)]
    for side in (-1, 1):
        o.append(lathe(f"foot{s}{side}", [(0.0310, 0), (0.0315, 0.008), (0.0285, 0.0115), (0.016, 0.0150), (0, 0.0150)], rubber, sides=12, at=(side * 0.6045, y, FLOOR)))
        o.append(lathe(f"stem{s}{side}", [(0.0070, 0.012), (0.0070, 0.057)], steel, sides=8, at=(side * 0.6035, y, FLOOR)))
        o.append(cylinder(f"nut{s}{side}", 0.0150, 0.010, orange, sides=6, at=(side * 0.6020, y, FLOOR + 0.0440)))
        o.append(saddle(f"hold{s}{side}", side * 0.40, y))
        # A stay from the leg to the frame.
        o.append(tube(f"stay{s}{side}", [(side * 0.556, y - s * 0.020, -0.400), (side * 0.535, s * STAYS, -0.074)], 0.014, 0.014, steel, corner=0.5, points=3))
        o.append(cylinder(f"pin{s}{side}", 0.0095, 0.024, frame, sides=8, axis="y", at=(side * 0.556, y - s * 0.026, -0.400)))
    return o


def castor(name, at, turn):
    """A wheel of 100 mm in its fork, with a brake. Its own origin is on the floor under the pivot."""
    wheel = 0.050
    g = empty(name, at=at, turn=(0, 0, turn))
    off = 0.022
    tyre = [(0.034, -0.0145), (0.0460, -0.0145), (0.0500, -0.0080), (0.0500, 0.0080), (0.0460, 0.0145), (0.034, 0.0145)]
    hub = [(0, 0.0150), (0.0100, 0.0150), (0.0115, 0.0110), (0.0300, 0.0095), (0.0345, 0.0135)]
    o = [lathe(name + "t", tyre, rubber, sides=28, axis="x", at=(0, off, wheel), parent=g)]
    o += [look_out(lathe(name + f"h{side}", hub, shell, sides=14, axis="x", at=(0, off, wheel), turn=(0, 0, 90 - 90 * side), parent=g), (1, 0, 0)) for side in (-1, 1)]
    for side in (-1, 1):
        cheek = plate(name + f"f{side}", round_profile([(off - 0.014, wheel - 0.014), (off + 0.014, wheel - 0.014), (off + 0.014, wheel + 0.010), (0.020, 0.112), (-0.022, 0.112), (-0.022, 0.095)], [0.012, 0.012, 0.008, 0, 0, 0.006], 2), 0.003, frame, parent=g)
        cheek.rotation_euler = (math.radians(90), 0, math.radians(90))
        cheek.location = (side * 0.0205 - 0.0015, 0, 0)
    for c in [c for c in bpy.context.scene.objects if c.name.startswith(name + "f")]:
        o.append(c)
    o.append(box(name + "b", (0.044, 0.044, 0.005), frame, bevel=0.0015, segments=1, at=(0, -0.001, 0.1125), parent=g))
    o.append(lathe(name + "s", [(0.0135, 0.114), (0.0135, 0.131)], steel, sides=12, parent=g))
    o.append(box(name + "k", (0.030, 0.034, 0.005), orange, bevel=0.0018, segments=1, at=(0, -0.034, 0.098), turn=(-24, 0, 0), parent=g))
    bpy.context.view_layer.update()
    for c in o:
        m = c.matrix_world.copy()
        c.parent = None
        c.matrix_world = m
    bpy.data.objects.remove(g)
    return o


def carriage():
    """The middle: two wide arches on four wheels, joined by rails, and stays that hold the halves."""
    o, top, low = [], -0.090, FLOOR + 0.130
    for s in (-1, 1):
        y = s * ARCH
        path = [(p, y, q) for p, q in bent([(-0.545, low), (-0.500, top), (0.500, top), (0.545, low)], [0, 0.17, 0.17, 0], 5)]
        o.append(tube(f"arch{s}", path, 0.034, 0.070, shell, up=(0, 1, 0), corner=0.45, points=3))
        for side in (-1, 1):
            o += castor(f"castor{s}{side}", (side * 0.546, y, FLOOR), {(-1, -1): 160, (-1, 1): 200, (1, -1): 35, (1, 1): -20}[(s, side)])
            o.append(saddle(f"seat{s}{side}", side * 0.38, y))
            # The stay to the outer half, and the joint it turns in.
            o.append(tube(f"arm{s}{side}", [(side * 0.505, y + s * 0.012, -0.500), (side * 0.485, s * STAYS, -0.076)], 0.016, 0.016, steel, corner=0.5, points=3))
            o.append(cylinder(f"joint{s}{side}", 0.0125, 0.034, orange, sides=12, axis="x", at=(side * 0.505, y + s * 0.018, -0.500)))
    for side in (-1, 1):
        o.append(tube(f"rail{side}", [(side * 0.541, -0.245, low + 0.050), (side * 0.541, 0.245, low + 0.050)], 0.022, 0.044, shell, corner=0.45, points=3, caps=False))
        # The lever that lets the halves fold, on the inner side of the frame.
        o.append(box(f"lock{side}", (0.012, 0.085, 0.018), orange, bevel=0.004, segments=1, at=(side * 0.7270, side * 0.10, -0.0600)))
    return o


# ---------- The net ----------

def ribbed(o, deep):
    """Every second edge around a knob (its axis is x) lies a little deeper, so that fingers find a hold."""
    far = max(math.hypot(v.co.y, v.co.z) for v in o.data.vertices)
    for v in o.data.vertices:
        r = math.hypot(v.co.y, v.co.z)
        k = round(math.atan2(v.co.z, v.co.y) / (2 * math.pi) * 20)
        if r > far * 0.75 and k % 2:
            v.co.y, v.co.z = v.co.y * (1 - deep / r), v.co.z * (1 - deep / r)
    return weighted(shade(o, 75))


def post(s):
    """Clamp, arm, upright. The net's end meets the upright at NET_HALF."""
    x = NET_HALF + 0.0070
    o = [
        lathe("upright", [(0.0072, -0.044), (0.0072, 0.1500), (0.0086, 0.1510), (0.0086, 0.1585), (0.0070, 0.1605), (0, 0.1608)], frame, sides=20, at=(x, 0, 0)),
        lathe("collar", [(0.0072, 0.1432), (0.0080, 0.1436), (0.0080, 0.1478), (0.0072, 0.1482)], orange, sides=20, at=(x, 0, 0)),
        box("arm", (x - HX + 0.004, 0.012, 0.024), frame, bevel=0.0030, segments=1, at=((x + HX) / 2, 0, -0.030)),
        box("block", (0.026, 0.020, 0.032), frame, bevel=0.0035, segments=1, at=(x, 0, -0.030)),
        # The clamp: a tongue on the top, a back, a jaw below with its screw.
        box("tongue", (0.040, 0.046, 0.0026), frame, bevel=0.0010, segments=1, at=(HX - 0.0160, 0, 0.0014)),
        box("back", (0.0050, 0.046, 0.0950), frame, bevel=0.0012, segments=1, at=(HX + 0.0030, 0, -0.0448)),
        box("jaw", (0.046, 0.046, 0.0060), frame, bevel=0.0015, segments=1, at=(HX - 0.0180, 0, -0.0893)),
        lathe("screw", [(0.0045, -0.113), (0.0045, -0.063)], steel, sides=10, at=(HX - 0.0220, 0, 0)),
        lathe("pad", [(0.0105, 0), (0.0105, 0.0035), (0, 0.0035)], rubber, sides=12, at=(HX - 0.0220, 0, -0.0637)),
        cylinder("knob", 0.0145, 0.0140, rubber, bevel=0.003, segments=1, sides=16, at=(HX - 0.0220, 0, -0.1190)),
        lathe("cap", [(0, -0.1283), (0.0080, -0.1283), (0.0080, -0.1255)], orange, sides=12, at=(HX - 0.0220, 0, 0)),
        # What tightens the cord.
        ribbed(cylinder("wheel", 0.0098, 0.0100, rubber, bevel=0.0018, segments=2, sides=20, axis="x", at=(x + 0.0115, 0, 0.1140)), 0.0006),
        lathe("axle", [(0.0040, 0.001), (0.0040, 0.010)], steel, sides=10, axis="x", at=(x, 0, 0.1140)),
    ]
    if s < 0:
        bpy.context.view_layer.update()
        for c in o:
            c.matrix_world = Matrix.Rotation(math.pi, 4, "Z") @ c.matrix_world
    return o


COLUMNS = 40


def net():
    xs = [-NET_HALF + 2 * NET_HALF * k / COLUMNS for k in range(COLUMNS + 1)]
    # The band: folded over the cord, thicker on top.
    t, b = NET_HIGH, NET_HIGH - BAND
    ring = [(-0.0008, b), (-0.0014, b + 0.0032), (-0.0024, t - 0.0036), (-0.0017, t - 0.0009), (0.0, t), (0.0017, t - 0.0009), (0.0024, t - 0.0036), (0.0014, b + 0.0032), (0.0008, b)]
    n = len(ring)
    verts = [(x, y, z) for x in xs for y, z in ring]
    faces = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(COLUMNS) for k in range(n)]
    band = from_mesh("bandmesh", verts, faces, cloth, smooth=None)
    fix_normals(band)
    shade(band, 70)
    strip(band, len(xs), n)
    laid, bright = band.data.uv_layers["strip"], band.data.uv_layers.new(name="light")
    for k in range(len(band.data.loops)):
        along, around = laid.uv[k].vector
        bright.uv[k].vector = bright_place(0, "band", along - 1, 2.0 * (around - 1))
    band.data.uv_layers.remove(band.data.uv_layers["strip"])
    rows = [0.0020, 0.0300, 0.0580, 0.0860, 0.1140, b + 0.0010]
    m = len(rows)
    verts = [(x, 0.0, z) for x in xs for z in rows]
    faces = [(i * m + k, (i + 1) * m + k, (i + 1) * m + k + 1, i * m + k + 1) for i in range(COLUMNS) for k in range(m - 1)]
    sheet = from_mesh("Net", verts, faces, netting, smooth=None)
    layer = sheet.data.uv_layers.new(name="tile")
    for k, l in enumerate(sheet.data.loops):
        v = sheet.data.vertices[l.vertex_index].co
        layer.uv[k].vector = (v.x / (CELL * CELLS_WIDE), v.z / NET_HIGH)
    assert max(v[2] for v in verts) < NET_HIGH, "the netting is higher than its band"
    return sheet, band


# ---------- Building ----------

def one(name, parts):
    """Blender's own way of joining, which keeps coordinates and shading. The parts' places go into the mesh."""
    bpy.context.view_layer.update()
    activate(*parts)
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.name = name
    return o


tops = [half_top(s) for s in (-1, 1)]
below = [underside(s) for s in (-1, 1)] + apron(-1) + apron(1) + end_legs(-1) + end_legs(1) + carriage()
posts = post(-1) + post(1)
for o in below[2:]:
    o["lit"] = 0.75
for o in posts:
    o["lit"] = 1.2
sheet, band = net()
rest = below + posts
bpy.context.view_layer.update()
named = lambda *words: [o for o in rest if o.name.startswith(words)]
drop_hidden(named("apron", "cross", "guard"), (0, 0, 1))  # What lies against the top, or inside something else.
drop_hidden(named("hold", "seat", "lug"), (0, 0, 1), 0.6)
for way in (-1, 1):
    drop_hidden([o for o in posts if o.name.startswith("arm")], (way, 0, 0), 0.6)
map_tiles(rest + [band])
if "count" in ARGS:
    parts = {}
    for o in tops + rest + [sheet, band]:
        word = o.name.split(".")[0].rstrip("0123456789-")
        parts[word] = parts.get(word, 0) + sum(len(p.vertices) - 2 for p in o.data.polygons)
    sys.exit(print("HB parts:", sorted(parts.items(), key=lambda v: -v[1]), sum(parts.values())))
table = one("Table", tops + rest) if SHAPE else None
print("HB table:", sum(len(o.data.polygons) for o in tops + rest) if not SHAPE else len(table.data.polygons), "faces")


# ---------- The stand-in for the room, with the lamps of the tennis mood ----------
ROOM = (5.6, 7.4, 2.9)


def stand_in():
    def wall(name, size, at, color, rough=0.5):
        m = Mat(name, color, rough=rough, dirt=0, grain=0)
        o = box(name, size, m, at=(at[0], at[1], at[2] + FLOOR))
        o["skip"] = 1
        return o

    x, y, z = ROOM
    walnut, sea = (0.050, 0.028, 0.018), (0.020, 0.055, 0.060)
    out = [wall("floor", (x, y, 0.02), (0, 0, -0.01), (0.105, 0.066, 0.042), 0.4), wall("carpet", (3.4, 5.2, 0.002), (0, 0, 0.0005), (0.018, 0.048, 0.058), 0.95),
           wall("ceiling", (x, y, 0.02), (0, 0, z + 0.01), (0.16, 0.15, 0.135))]
    for s in (-1, 1):
        out += [wall(f"sidelow{s}", (0.02, y, 1.1), (s * (x / 2 + 0.01), 0, 0.55), walnut), wall(f"sidehigh{s}", (0.02, y, z - 1.1), (s * (x / 2 + 0.01), 0, 1.1 + (z - 1.1) / 2), sea)]
        out += [wall(f"endlow{s}", (x, 0.02, 1.1), (0, s * (y / 2 + 0.01), 0.55), walnut), wall(f"endhigh{s}", (x, 0.02, z - 1.1), (0, s * (y / 2 + 0.01), 1.1 + (z - 1.1) / 2), sea)]
    glow = bpy.data.materials.new("panel")
    glow.use_nodes = True
    t = glow.node_tree
    t.nodes.clear()
    e, end = t.nodes.new("ShaderNodeEmission"), t.nodes.new("ShaderNodeOutputMaterial")
    e.inputs["Color"].default_value, e.inputs["Strength"].default_value = (*TINT, 1), 20.0
    t.links.new(e.outputs[0], end.inputs["Surface"])
    for sx in (-1, 1):
        for k, along in enumerate((-2.96, -1.48, 1.48, 2.96)):  # As in gamesroom.py.
            d = lathe(f"panel{sx}{k}", [(0, -0.012), (0.25, -0.012)], None, sides=48, at=(sx * 1.35, along, z + FLOOR), smooth=None)
            d.data.materials.append(glow)
            d["skip"] = 1
            ring = lathe(f"ring{sx}{k}", [(0.25, -0.004), (0.252, -0.022), (0.268, -0.022), (0.275, 0.0)], bpy.data.materials["sidehigh1"], sides=48, at=(sx * 1.35, along, z + FLOOR))
            ring["skip"] = 1
            out += [d, ring]
    return out


room = stand_in()


def pictures(name, **more):
    eye = {
        "end": ((0.10, -2.35, 0.93), (0.0, 0.10, -0.10)), "play": ((0.25, -1.95, 0.75), (0.0, 0.6, -0.05)), "side": ((2.3, -1.3, 0.75), (0.0, 0.1, -0.30)),
        "net": ((1.25, -0.75, 0.35), (0.78, 0.0, 0.03)), "near": ((0.45, -0.55, 0.28), (0.30, 0.0, 0.05)), "corner": ((1.02, -1.72, 0.26), (0.70, -1.30, -0.02)),
        "under": ((2.0, -2.2, -0.15), (0.0, 0.0, -0.45)), "castor": ((1.15, -0.75, -0.30), (0.52, -0.25, -0.62)), "post": ((1.10, -0.28, 0.10), (0.86, 0.0, 0.02)),
    }
    want = [a[5:] for a in ARGS if a.startswith("view=")]
    preview(FOLDER, {k: v for k, v in eye.items() if not want or k in want[0].split(",")}, size=(1000, 650) if SHAPE else (1400, 900), samples=48, baked=False, light=0.0, name=name, lens=30, **more)


if SHAPE:
    one("Net", [sheet, band])
    scene.view_settings.exposure = 1.3
    pictures("shape")
else:
    level = probe((0, 0.35, 0.004), TINT, samples=1024)
    WHITE_LEVEL = level / 0.9
    print(f"HB paper on the table: {level:.3f}, so white is {WHITE_LEVEL:.3f}")
    lit = tops + rest + [band]
    for o in lit:
        o["light"] = "tt-*"
    # The sheet with the bright parts takes its place among the dark ones, and then its parts follow it.
    sheet_ = from_mesh("Bright", [(0, 0, 9), (SHEET_WIDE, 0, 9), (SHEET_WIDE, SHEET_HIGH, 9), (0, SHEET_HIGH, 9)], [(0, 1, 2, 3)], slab, smooth=None)
    unwrap_light(rest + [sheet_], 1024, margin=4)
    corner = {l.vertex_index: np.array(sheet_.data.uv_layers["light"].uv[k].vector) for k, l in enumerate(sheet_.data.loops)}
    wide, high = (corner[1] - corner[0]) / SHEET_WIDE, (corner[3] - corner[0]) / SHEET_HIGH
    bpy.data.objects.remove(sheet_)
    for o in tops + [band]:
        layer = o.data.uv_layers["light"]
        px = np.empty(len(o.data.loops) * 2, np.float32)
        layer.uv.foreach_get("vector", px)
        px = px.reshape(-1, 2)
        layer.uv.foreach_set("vector", (corner[0] + px[:, :1] * wide + px[:, 1:] * high).astype(np.float32).reshape(-1))
    print(f"HB light: {np.linalg.norm(wide) * 1024:.0f} and {np.linalg.norm(high) * 1024:.0f} pixels for a metre of the top, {GAP * np.linalg.norm(wide) * 1024:.1f} between its parts")
    # Under the lamps it gets a little brighter than white: measured on a wider scale and bent softly back below 1.
    paint_light(lit, FOLDER, "tt-tennis", 1024, white=WHITE_LEVEL * 1.5, tint=TINT, samples=8192, open_distance=0.25, grow=8)
    path = os.path.join(FOLDER, "tt-tennis_light.npy")
    a = np.load(path).astype(np.float32) / 65535
    a[..., 0] *= 1.5
    print(f"HB top: middle {np.median(a[..., 0][a[..., 0] > 0.5]):.3f}, brightest {np.percentile(a[..., 0], 99.9):.3f}")
    a[..., 0] = np.where(a[..., 0] < 0.8, a[..., 0], 1 - 0.2 * np.exp(-np.maximum(a[..., 0] - 0.8, 0) / 0.2))
    # The little light that comes to the legs by way of the floor is grainy, and they are white.
    dark = np.clip((0.20 - a[..., 0]) / 0.10, 0, 1)
    a[..., 0] += (quiet(a[..., 0], 6, share=0.22) - a[..., 0]) * dark
    a[..., 1] *= np.clip(0.25 + 1.5 * a[..., 0], 0, 1)  # Where the lamps don't shine there is little to mirror.
    np.save(path, (a.clip(0, 1) * 65535 + 0.5).astype(np.uint16))
    # The shadow on the floor.
    bpy.ops.mesh.primitive_plane_add(size=1, location=(0, 0, FLOOR + 0.013))
    shadow = bpy.context.object
    shadow.name = "Shade_tt"
    shadow.scale = (3.1, 4.3, 1)
    bpy.ops.object.transform_apply(location=False, scale=True)
    shadow.data.uv_layers[0].name = "bake"
    dim = Mat("shade_tt", (0.5, 0.5, 0.5), dirt=0, grain=0)
    shadow.data.materials.append(dim.material)
    shade_picture(shadow, FOLDER, "shade_tt", 512, tops + rest + [band, sheet], None, samples=1024)
    # Even in the middle some of the floor stays visible: the walls of the real room send more light under the table than these.
    path = os.path.join(FOLDER, "shade_tt_base.npy")
    a = np.load(path).astype(np.float32) / 65535
    a = 0.86 * np.where(a <= 0.0031308, a * 12.92, 1.055 * np.maximum(a, 1e-9) ** (1 / 2.4) - 0.055)
    np.save(path, (np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4).clip(0, 1) * 65535 + 0.5).astype(np.uint16))
    shadow.hide_render = True
    # The light of the mood, 20 cm over the middle. The net would fill half of the view from there.
    sky(FOLDER, "tennis", (0, 0, 0.20), TINT, edge=128, samples=1024, white=WHITE_LEVEL, hide=(sheet, band, shadow))
    shadow.hide_render = True
    table = one("Table", tops + rest)
    thing = one("Net", [sheet, band])
    for o in (table, thing):
        o["light"] = "tt-*"
    for how in LOOKS.values():
        how["quality_light"] = 75  # The largest of its pictures. Its bright parts lie apart, so this leaves no smudges on the white line.
    write_looks(FOLDER)
    names = {m: m for m in LOOKS}
    export("tennistable", FOLDER, names)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(FOLDER, "tennistable.blend"), compress=True)
    if "noview" not in ARGS:
        scene.view_settings.exposure = -math.log2(WHITE_LEVEL)
        pictures("view")
