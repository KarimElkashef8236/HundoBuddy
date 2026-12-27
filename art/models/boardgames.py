"""The games on a table: noughts and crosses with a tray on either side, and the frame of four in a row.

The origin is the middle of the table top; whoever put the game there sits at -y. The measures are those of BoardLayout.cs, and
where a piece waits in its tray stands in BoardPoses.cs as well. Squares: the board that lies, 12 mm high, as a finger expects
it. Rack: the frame, with Slide at the bottom, which goes to +y to let the discs out. Cell: one hole of the frame, front and
back, which the game repeats 42 times. Cross, Ring, Disc1 and Disc2: the pieces, each around its own middle. Crosses and rings
lie, discs stand as they do in the frame.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

SQUARE, PITCH, FOOT, ROWS, COLUMNS = 0.100, 0.056, 0.024, 6, 7
HOLE, FACE, WALL = 0.0232, 0.0100, 0.0030   # Radius of a hole, from the middle to the outside, and how thick each side is.
TRAY = 0.235                                # Noughts and crosses: from the middle to the middle of a tray.
TROUGH, LYING = 0.290, 0.0287               # Four in a row: the same, and how high the middle of a disc lies in it.

reset()
SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")


def shining(name, color, glow, **more):
    m = Mat(name, color, glow=glow, **more)
    light = m.node("ShaderNodeRGB")
    light.outputs[0].default_value = (*glow, 1)
    m.glow_socket = light.outputs[0]
    return m


BLACK = (0, 0, 0)
white = shining("white", (0.60, 0.60, 0.57), (0.010, 0.010, 0.0095), rough=0.40, wear=0.12, wear_size=0.0012, wear_color=(0.33, 0.34, 0.35), wear_metal=0.5, dirt=0.5, dirt_size=0.012, grain=0.02)
cell = shining("cell", (0.60, 0.60, 0.57), (0.010, 0.010, 0.0095), rough=0.40, dirt=0.35, dirt_size=0.006, grain=0)
dark = shining("dark", (0.030, 0.034, 0.039), BLACK, rough=0.50, dirt=0.3, grain=0.03)
tile = shining("tile", (0.050, 0.060, 0.070), BLACK, rough=0.44, dirt=0.3, dirt_size=0.008, grain=0.05, grain_size=30.0)
inside = shining("inside", (0.018, 0.021, 0.024), BLACK, rough=0.7, dirt=0, grain=0)
rubber = shining("rubber", (0.022, 0.023, 0.025), BLACK, rough=0.75, dirt=0.3)
orange = shining("orange", (0.80, 0.235, 0.022), (0.150, 0.042, 0.004), rough=0.34, dirt=0.45, dirt_size=0.010, grain=0.02)
blue = shining("blue", (0.030, 0.290, 0.560), (0.007, 0.060, 0.125), rough=0.34, dirt=0.45, dirt_size=0.010, grain=0.02)
line = shining("line", (0.10, 0.45, 0.60), (0.045, 0.300, 0.430), rough=0.35, dirt=0, grain=0)
plain = shining("plain", (0.62, 0.62, 0.59), (0.050, 0.050, 0.047), rough=0.38, dirt=0.3, dirt_size=0.004, grain=0)
ink = shining("ink", (0.030, 0.033, 0.036), BLACK, rough=0.6, dirt=0, grain=0)


def rect(x0, x1, y0, y1, r, segments=4):
    return round_profile([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], r, segments)


def flat(name, outline, thickness, mat, bevel=0.0, segments=1, holes=(), at=(0, 0, 0)):
    """The kit's plate, drawn a hundred times as large: it fills hollows and holes of a few millimetres."""
    grown = lambda points: [(x * 100, y * 100) for x, y in points]
    o = plate(name, grown(outline), thickness * 100, mat, bevel=bevel * 100, segments=segments, holes=[grown(h) for h in holes])
    o.data.transform(Matrix.Scale(0.01, 4))
    o.data.transform(Matrix.Translation(at))
    return o


def lying(o):
    """Without what only the table sees."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.z < -0.5], context="FACES")
    bm.to_mesh(o.data)
    bm.free()
    return o


def across(name, outline, wide, mat, x, bevel=0.0, segments=1):
    """A plate that was drawn as (away, up) and stands across x."""
    o = flat(name, outline, wide, mat, bevel, segments)
    o.data.transform(Matrix(((0, 0, 1, x - wide / 2), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))))
    return o


def word(words, size, at, turn=(0, 0, 0), mat=ink):
    t = text("word", words, size, mat, font=SIGN)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(14), verts=bm.verts, edges=bm.edges)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(t.data)
    bm.free()
    t.location, t.rotation_euler = at, [math.radians(a) for a in turn]
    return t


# ---------- Noughts and crosses ----------

HALF, RIM, HIGH = 0.166, 0.0135, 0.0120
parts = [
    flat("rim", rect(-HALF, HALF, -HALF, HALF, 0.024, 6), HIGH - 0.0010, white, bevel=0.0026, segments=2, at=(0, 0, 0.0010), holes=[rect(-HALF + RIM, HALF - RIM, -HALF + RIM, HALF - RIM, 0.013, 4)]),
    flat("under", rect(-HALF + 0.006, HALF - 0.006, -HALF + 0.006, HALF - 0.006, 0.020, 4), 0.0085, inside, at=(0, 0, 0.0002)),
]
for i in range(9):
    x, y = (i % 3 - 1) * SQUARE, (i // 3 - 1) * SQUARE
    parts.append(flat(f"tile{i}", rect(x - 0.0462, x + 0.0462, y - 0.0462, y + 0.0462, 0.015, 3), 0.0032, tile, bevel=0.0011, segments=1, at=(0, 0, 0.0080)))
for k in (-0.5, 0.5):
    parts.append(flat("up", rect(k * SQUARE - 0.0016, k * SQUARE + 0.0016, -0.147, 0.147, 0.0015, 2), 0.0018, line, at=(0, 0, 0.0080)))
    parts.append(flat("over", rect(-0.147, 0.147, k * SQUARE - 0.0016, k * SQUARE + 0.0016, 0.0015, 2), 0.00175, line, at=(0, 0, 0.0080)))
for s, mat in ((-1, orange), (1, blue)):
    x = s * TRAY
    parts += [
        flat("tray", rect(x - 0.053, x + 0.053, -0.150, 0.150, 0.022, 5), 0.0125, white, bevel=0.0024, segments=2, at=(0, 0, 0.0010), holes=[rect(x - 0.0475, x + 0.0475, -0.1445, 0.1445, 0.0175, 4)]),
        flat("floor", rect(x - 0.050, x + 0.050, -0.147, 0.147, 0.019, 3), 0.0025, dark, at=(0, 0, 0.0004)),
        # Whose tray it is, on the rim that looks at each of you.
        flat("mark", rect(x - 0.020, x + 0.020, -0.1492, -0.1458, 0.0016, 2), 0.0008, mat, at=(0, 0, 0.0131)),
        flat("mark", rect(x - 0.020, x + 0.020, 0.1458, 0.1492, 0.0016, 2), 0.0008, mat, at=(0, 0, 0.0131)),
    ]
    for y in (-0.092, 0.092):   # It folds up like a box.
        parts.append(cylinder("hinge", 0.0048, 0.040, dark, bevel=0.0010, sides=14, segments=1, axis="y", at=(s * 0.1742, y, 0.0056)))
        parts.append(cylinder("knuckle", 0.0053, 0.012, white, bevel=0.0010, sides=14, segments=1, axis="y", at=(s * 0.1742, y, 0.0056)))
for s, turn in ((-1, 0), (1, 180)):
    parts.append(word("NOUGHTS + CROSSES", 0.0092, (0, s * (HALF - RIM / 2 - 0.0003), HIGH + 0.0001), (0, 0, turn)))
squares = join("Squares", [lying(o) for o in parts])


# ---------- Its pieces ----------

def cross_outline(reach, half, tip, hollow):
    points, radii = [], []
    for k in range(4):
        a = math.radians(45 + 90 * k)
        u, v = Vector((math.cos(a), math.sin(a))), Vector((-math.sin(a), math.cos(a)))
        points += [u * reach - v * half, u * reach + v * half, (u + v) * half]
        radii += [tip, tip, hollow]
    return round_profile([tuple(p) for p in points], radii, 2)


THICK = 0.0100
cross = join("Cross", [flat("body", cross_outline(0.0465, 0.0100, 0.0052, 0.0030), THICK, orange, bevel=0.0026, segments=2, at=(0, 0, -THICK / 2)),
                       lying(flat("inlay", cross_outline(0.0400, 0.0032, 0.0028, 0.0012), 0.0004, plain, at=(0, 0, THICK / 2 - 0.0002)))])
r0, r1, t, b = 0.0235, 0.0415, THICK / 2, 0.0026
section = round_profile([(r1, -t), (r1, t), (r0, t), (r0, -t)], b, 2)
ring = join("Ring", [lathe("body", section, blue, sides=32, closed=True), lathe("inlay", [(0.0295, t + 0.0002), (0.0355, t + 0.0002)], plain, sides=32)])
for p in ring.data.polygons:
    if abs(p.center.z - t - 0.0002) < 1e-5 and p.normal.z < 0:
        p.flip()


def disc(name, mat, inner):
    """It stands as in the frame: its flat sides look at the two of you."""
    r, h = 0.0265, 0.0040
    side = [(inner, -h + 0.0014), (inner + 0.0014, -h), (r - 0.0022, -h), (r, -h + 0.0020)]
    if inner > 0.012:   # Two colours that some eyes can't tell apart: one has a wide dish, the other a small one in a ring.
        side = [(0, -h + 0.0014)] + side
    else:
        side = [(0, -h), (inner - 0.0040, -h)] + side
    return join(name, [lathe("body", side + [(x, -y) for x, y in reversed(side)], mat, sides=22, axis="y", smooth=35)])


disc1, disc2 = disc("Disc1", orange, 0.0165), disc("Disc2", blue, 0.0090)


# ---------- Four in a row ----------

WIDE, TOP = COLUMNS * PITCH / 2, FOOT + ROWS * PITCH


def hole_side(face, depth, out, mat, sides=24):
    """One side of a cell: the face with its hole, the soft edge of the hole, and the wall through it. out: -1 looks at you."""
    h, soft = PITCH / 2, 0.0016
    verts, faces, mats = [], [], []

    def ring(r, y):
        start = len(verts)
        verts.extend((r * math.cos(2 * math.pi * (k + 0.5) / sides), y, r * math.sin(2 * math.pi * (k + 0.5) / sides)) for k in range(sides))
        return [start + k for k in range(sides)]

    def around(y):
        """The square around it, with a corner in each eighth so that no triangle gets thin."""
        start = len(verts)
        for k in range(sides):
            a = 2 * math.pi * (k + 0.5) / sides
            c, s = math.cos(a), math.sin(a)
            f = h / max(abs(c), abs(s))
            verts.append((c * f, y, s * f))
        return [start + k for k in range(sides)]

    outer, a, b, c = around(face), ring(HOLE + soft, face), ring(HOLE, face - out * soft), ring(HOLE, depth)
    for one, two in ((outer, a), (a, b), (b, c)):
        faces += [(one[k], one[(k + 1) % sides], two[(k + 1) % sides], two[k]) for k in range(sides)]
    corner = []
    for sx, sz in ((1, 1), (-1, 1), (-1, -1), (1, -1)):   # What the square's own corners still lack.
        k = [i for i in range(sides) if (verts[outer[i]][0] * sx > h - 1e-6 and verts[outer[i]][2] * sz > 0) or (verts[outer[i]][2] * sz > h - 1e-6 and verts[outer[i]][0] * sx > 0)]
        near = sorted(k, key=lambda i: (verts[outer[i]][0] - sx * h) ** 2 + (verts[outer[i]][2] - sz * h) ** 2)[:2]
        verts.append((sx * h, face, sz * h))
        corner.append((outer[near[0]], outer[near[1]], len(verts) - 1))
    faces += corner
    o = from_mesh("side", verts, faces, mat, smooth=60)
    for p in o.data.polygons:
        flat_one = abs(p.normal.y) > 0.99
        want = Vector((0, out, 0)) if flat_one else Vector((-p.center.x, 0.0001 * out, -p.center.z))
        if p.normal.dot(want) < 0:
            p.flip()
    shade(o, 60)
    return o


def behind(depth, out):
    """The inner face of a side, which one sees through the holes of the other. Coarse: it lies in the dark."""
    h, n = PITCH / 2, 16   # One of them points into each corner of the square.
    r = HOLE / math.cos(math.pi / n) + 0.0002   # It must not look out from behind the round edge.
    verts = [(r * math.cos(2 * math.pi * k / n), depth, r * math.sin(2 * math.pi * k / n)) for k in range(n)]
    for k in range(n):
        c, s = math.cos(2 * math.pi * k / n), math.sin(2 * math.pi * k / n)
        f = h / max(abs(c), abs(s))
        verts.append((c * f, depth, s * f))
    faces = [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)]
    o = from_mesh("behind", verts, faces, inside, smooth=None)
    for p in o.data.polygons:
        if p.normal.y * out < 0:
            p.flip()
    return o


gap = FACE - WALL
sides = [hole_side(-FACE, -gap, -1, cell), hole_side(FACE, gap, 1, cell), behind(-gap, 1), behind(gap, -1)]
for s in (-1, 1):   # Between two columns.
    x = s * (PITCH / 2 - 0.0008)
    w = from_mesh("between", [(x, -gap, -PITCH / 2), (x, gap, -PITCH / 2), (x, gap, PITCH / 2), (x, -gap, PITCH / 2)], [(0, 1, 2, 3)], inside, smooth=None)
    if w.data.polygons[0].normal.x * s > 0:
        w.data.polygons[0].flip()
    sides.append(w)
one_cell = join("Cell", sides)

POST, DEEP, UP = 0.022, 0.0150, TOP + 0.0165
parts = []
for s, mat in ((-1, orange), (1, blue)):
    x = s * (WIDE + POST / 2)
    parts += [
        across("post", rect(-DEEP, DEEP, 0.004, UP, [0.004, 0.004, 0.0115, 0.0115], 4), POST, white, x, bevel=0.0036, segments=2),
        across("seam", rect(-DEEP - 0.0003, DEEP + 0.0003, 0.0445, 0.0462, 0.0004, 1), POST + 0.0006, inside, x),
        # Whose side it is.
        flat("mark", rect(-0.0036, 0.0036, -0.034, 0.034, 0.0035, 3), 0.0010, mat, at=(0, 0, 0)),
        across("foot", round_profile([(-0.080, 0.0022), (0.080, 0.0022), (0.076, 0.0120), (0.024, 0.0235), (-0.024, 0.0235), (-0.076, 0.0120)], [0.003, 0.003, 0.006, 0.012, 0.012, 0.006], 3), 0.030, white, x, bevel=0.0030, segments=2),
    ]
    parts[-2].data.transform(Matrix.Translation((x, 0, 0)) @ Matrix.Rotation(math.radians(90), 4, "X"))
    twin = copy(parts[-2], "mark2")
    parts[-2].data.transform(Matrix.Translation((0, -DEEP - 0.0004 + 0.0010, 0.300)))
    twin.data.transform(Matrix.Rotation(math.radians(180), 4, "Z"))
    twin.data.transform(Matrix.Translation((2 * x, DEEP + 0.0004 - 0.0010, 0.300)))
    parts.append(twin)
    for y in (-0.064, 0.064):
        parts.append(cylinder("pad", 0.0095, 0.0030, rubber, sides=12, at=(x, y, 0.0015)))
    # The trough for the discs, and the arm that holds it.
    LOW = 0.0310
    t = s * TROUGH
    curve = [(0.0292 * math.sin(a), LOW - 0.0292 * math.cos(a)) for a in [math.radians(-76 + 152 * k / 10) for k in range(11)]]
    shell = [(0.0335, 0.0250), (0.0335, 0.0060), (0.0290, 0.0015), (-0.0290, 0.0015), (-0.0335, 0.0060), (-0.0335, 0.0250)]
    n = len(curve)
    long = 0.0985
    ring_of = [(t + a, c) for a, c in curve + shell]
    m = len(ring_of)
    verts = [(a, -long, c) for a, c in ring_of] + [(a, long, c) for a, c in ring_of]
    trough = from_mesh("trough", verts, [(k, (k + 1) % m, m + (k + 1) % m, m + k) for k in range(m)], white, smooth=50)
    fix_normals(trough)
    lining = [f for f in trough.data.polygons if max(f.vertices) < 2 * m and all(v % m < n for v in f.vertices)]
    trough.data.materials.append(dark.material)
    for f in lining:
        f.material_index = 1
    parts.append(trough)
    end = round_profile([(-0.0350, 0.0010), (0.0350, 0.0010), (0.0350, 0.0300), (0.0170, 0.0420), (-0.0170, 0.0420), (-0.0350, 0.0300)], [0.005, 0.005, 0.009, 0.010, 0.010, 0.009], 3)
    for e in (-1, 1):
        cap = flat("cap", end, 0.0070, white, bevel=0.0022, segments=2)
        cap.data.transform(Matrix.Translation((t, e * (long + 0.0035) + 0.0035, 0)) @ Matrix.Rotation(math.radians(90), 4, "X"))
        dot = flat("dot", rect(-0.0130, 0.0130, 0.0175, 0.0225, 0.0024, 3), 0.0010, mat)
        dot.data.transform(Matrix.Translation((t, e * (long + 0.0070) + (0.0004 if e < 0 else 0.0006), 0)) @ Matrix.Rotation(math.radians(90), 4, "X"))
        parts += [cap, dot]
    parts.append(flat("arm", rect(min(s * 0.2180, s * 0.2600), max(s * 0.2180, s * 0.2600), -0.0110, 0.0110, 0.0002, 1), 0.0090, dark, bevel=0.0016, at=(0, 0, 0.0032)))

# The mouth: two lips that lead a disc into its column, and a tooth between two columns.
lip = [(0.0070, TOP - 0.0002), (0.0101, TOP - 0.0002), (0.0128, TOP + 0.0085), (0.0118, TOP + 0.0108), (0.0098, TOP + 0.0100)]
for s in (-1, 1):
    ring_of = [(s * y, z) for y, z in lip]
    m = len(ring_of)
    o = from_mesh("lip", [(-WIDE - 0.001, y, z) for y, z in ring_of] + [(WIDE + 0.001, y, z) for y, z in ring_of], [(k, (k + 1) % m, m + (k + 1) % m, m + k) for k in range(m)], white, smooth=45)
    fix_normals(o)
    parts.append(o)
for i in range(1, COLUMNS):
    parts.append(across("tooth", round_profile([(-0.0068, TOP - 0.0010), (0.0068, TOP - 0.0010), (0.0092, TOP + 0.0066), (0.0050, TOP + 0.0088), (-0.0050, TOP + 0.0088), (-0.0092, TOP + 0.0066)], 0.0012, 1), 0.0030, dark, -WIDE + i * PITCH, bevel=0.0008))
parts.append(word("FOUR IN A ROW", 0.0098, (-WIDE - POST / 2, -DEEP - 0.0001, 0.180), (90, -90, 0)))
parts.append(word("FOUR IN A ROW", 0.0098, (WIDE + POST / 2, DEEP + 0.0001, 0.180), (90, -90, 180)))
rack = join("Rack", parts)

slide = join("Slide", [
    flat("bar", rect(-WIDE + 0.0008, WIDE - 0.0008, -0.0088, 0.0088, 0.0030, 2), 0.0080, orange, bevel=0.0014, segments=1, at=(0, 0, 0.0155)),
    flat("grip", rect(-0.030, 0.030, -0.0118, 0.0118, 0.0040, 3), 0.0058, dark, bevel=0.0014, segments=1, at=(0, 0, 0.0166)),
])
slide.parent = rack

print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
print("HB corners", {o.name: len(o.data.vertices) for o in bpy.data.objects if o.type == "MESH"})


# ---------- As it looks in the game ----------

def shown(what):
    """Puts copies of the pieces where the game would have them. what: which board."""
    made = []

    def put(o, at, turn=(0, 0, 0)):
        c = o.copy()
        link(c)
        c.parent = None
        c.location, c.rotation_euler = at, [math.radians(a) for a in turn]
        c.hide_render = False
        c["skip"] = 1
        made.append(c)

    if what == "squares":
        put(squares, (0, 0, 0))
        for i, o in ((0, cross), (4, cross), (5, ring), (6, ring), (8, cross)):
            put(o, ((i % 3 - 1) * SQUARE, (1 - i // 3) * SQUARE, 0.0112 + THICK / 2))
        for s, o, count in ((-1, cross, 2), (1, ring, 3)):
            for k in range(count):
                put(o, (s * TRAY, s * (0.0940 - 0.0440 * k) * 1.0, 0.0029 + 0.0050 + (0.0092 if k else 0)), (s * (12.0 if k else 0.0), 0, 0))
    else:
        put(rack, (0, 0, 0))
        put(slide, (0, 0, 0))
        spot = lambda c, r: ((c - 3) * PITCH, 0, FOOT + (r + 0.5) * PITCH)
        for c in range(COLUMNS):
            for r in range(ROWS):
                put(one_cell, spot(c, r))
        for i, (c, r) in enumerate(((3, 0), (3, 1), (2, 0), (4, 0), (4, 1), (2, 1), (5, 0), (1, 0), (3, 2), (6, 0), (4, 2))):
            put(disc1 if i % 2 == 0 else disc2, spot(c, r))
        for s, o, count in ((-1, disc1, 15), (1, disc2, 16)):
            for k in range(count):
                put(o, (s * TROUGH, (k - count // 2) * 0.0091, LYING))   # They are taken from both ends in turn.
    for o in (squares, rack, slide, one_cell, cross, ring, disc1, disc2):
        o.hide_render = True
    return made


def pictures(folder, baked, name):
    views = {"squares": ("squares", (0.0, -0.62, 0.62), (0, 0, 0)), "squares-near": ("squares", (-0.42, -0.26, 0.20), (-0.17, 0.0, 0.01)),
             "four": ("four", (0.0, -0.95, 0.46), (0, 0, 0.17)), "four-side": ("four", (-0.62, -0.62, 0.42), (-0.05, 0, 0.16)), "four-near": ("four", (0.10, -0.33, 0.44), (0.02, 0, 0.30))}
    for word, (what, at, target) in views.items():
        made = shown(what)
        if baked:   # preview() gives the finished material only to parts of the model.
            for c in made:
                c["skip"] = 0
        preview(folder, {word: (at, target)}, baked=baked, name=name, samples=48, lens=35, floor=-0.0002, light=0.8)
        for c in made:
            bpy.data.objects.remove(c, do_unlink=True)
        for o in [o for o in bpy.context.scene.objects if o.type in ("LIGHT", "CAMERA") or o.get("skip")]:
            bpy.data.objects.remove(o, do_unlink=True)


def fill(folder):
    """What no face uses takes the colours around it. It packs far smaller, and nothing black creeps in at the edges."""
    there = np.load(os.path.join(folder, "main_base.npy")).max(2, keepdims=True) > 0
    for kind in ("base", "metal", "rough", "ao", "glow"):
        path = os.path.join(folder, f"main_{kind}.npy")
        a, share, steps = np.load(path).astype(np.float32) * there, there.astype(np.float32), []
        while a.shape[0] > 1:
            steps.append((a, share > 0))
            n = a.shape[0] // 2
            a, share = a.reshape(n, 2, n, 2, -1).sum((1, 3)), share.reshape(n, 2, n, 2, 1).sum((1, 3))
            a, share = a / np.maximum(share, 1), (share > 0).astype(np.float32)
        for finer, used in reversed(steps):
            a = np.where(used, finer, a.repeat(2, 0).repeat(2, 1))
        np.save(path, a.astype(np.uint16))


folder = os.path.join(hbkit.WORK, "boardgames")
os.makedirs(folder, exist_ok=True)
if "shape" in sys.argv:
    pictures(folder, False, "shape")
else:
    pieces = [cross, ring, disc1, disc2]
    for o, much in ((one_cell, 1.7), (cross, 1.35), (ring, 1.35), (disc1, 1.6), (disc2, 1.6), (slide, 0.8)):
        o["texels"] = much
    finish("boardgames", size=1024, samples=96, ao_distance=0.04, glow=True, objs=[squares, rack, slide, one_cell] + pieces, apart=[rack, one_cell] + pieces)
    fill(folder)
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump({"main": {"kind": 0, "set": "main", "quality": 86, "flat": True, "shrink_glow": 4, "quality_data": 76}}, f)
    pictures(folder, True, "view")
