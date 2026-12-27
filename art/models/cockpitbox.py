"""The box of buttons in the Seamoth and the Prawn Suit: four keys that go in, a guard around "Get out", covers for places
without a key, and the arm that holds it. Four of them exist: left and right in either vehicle.

Everything is in the axes of the box: x right, y up, z away from the reader, the origin in the middle between the keys. The
fingertip presses at z = 0 (FingerPress), and the keys stand 2 mm in front of that. Where the box hangs in the vehicle comes
from CockpitLayout, and the arms below are made for exactly those places; a test compares the two.

Nodes: Box (four places) and Slim (two), Guard, Key and Cover, which the plugin copies to the places, Bar (a key's light), Sign...
(the signs on the keys, flat sheets of light) and the arms MothArm and PrawnArm with an empty ...End where each is bolted on. They are
made for the right-hand side; on the left the plugin mirrors them.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

# CockpitLayout, in the vehicle's axes in the game: right, up, ahead.
MOTH, MOTH_EYES = Vector((0.47, -0.24, 0.43)), Vector((0.0, 0.09, 0.0))
PRAWN, PRAWN_EYES = Vector((0.35, 0.90, 0.88)), Vector((0.0, 1.34, 0.40))
# Where the arms are bolted on, measured on the game's own cabins: a flat piece of the side wall, and the frame around the glass.
MOTH_WALL, MOTH_WALL_WAY = Vector((0.716, -0.483, 0.600)), Vector((-0.9275, 0.3375, -0.160)).normalized()
PRAWN_FRAME, PRAWN_FRAME_WAY = Vector((0.4445, 0.800, 0.9985)), Vector((0.10, 1.0, 0.115)).normalized()

STEP = 0.030   # Half the way from one key to the next.
KEY, PROUD = 0.0476, 0.0020
FACE = -0.0016  # The front of the box, towards the reader.

reset()
FONT = os.path.join(hbkit.CC0, "fonts", "barlowcondensed", "BarlowCondensed-SemiBold.ttf")
shell = Mat("shell", (0.40, 0.42, 0.43), rough=0.40, wear=0.35, wear_color=(0.20, 0.21, 0.22), wear_metal=0.0, wear_rough=0.6, hammer=0.06, hammer_size=700, dirt=0.6, dirt_size=0.008)
dark = Mat("dark", (0.045, 0.048, 0.052), rough=0.50, wear=0.35, wear_color=(0.30, 0.31, 0.32), wear_metal=0.6, dirt=0.4, dirt_size=0.006)
key = Mat("key", (0.030, 0.034, 0.038), rough=0.36, grain=0.07, wear=0.30, wear_color=(0.13, 0.14, 0.15), wear_metal=0.0, wear_rough=0.5, dirt=0.25, dirt_size=0.004)
orange = Mat("orange", (0.72, 0.17, 0.020), rough=0.42, wear=0.45, wear_color=(0.34, 0.34, 0.35), wear_metal=0.9, dirt=0.45, dirt_size=0.005)
steel = Mat("steel", (0.42, 0.43, 0.45), metal=1.0, rough=0.34, grain=0.12, dirt=0.6, dirt_size=0.004)
ink = Mat("ink", (0.030, 0.032, 0.035), rough=0.5, dirt=0.0)
LAMP = Mat("lamp", (0.3, 1.0, 0.9), dirt=0, grain=0)

# Parts are drawn as you look at them: x right, y up, z towards you.
FRONT = Matrix(((1, 0, 0, 0), (0, 0, -1, 0), (0, 1, 0, 0), (0, 0, 0, 1)))


def face(o):
    o.data.transform(FRONT @ o.matrix_world)
    o.matrix_world = Matrix.Identity(4)
    return o


def rect(w, h, r, n=6):
    """A rounded rectangle, the same number of points whatever the size."""
    r = max(min(r, w / 2 - 1e-5, h / 2 - 1e-5), 1e-5)
    out = []
    for cx, cy, a0 in ((w / 2 - r, h / 2 - r, 0), (-w / 2 + r, h / 2 - r, 90), (-w / 2 + r, -h / 2 + r, 180), (w / 2 - r, -h / 2 + r, 270)):
        out += [(cx + r * math.cos(math.radians(a0 + 90 * k / n)), cy + r * math.sin(math.radians(a0 + 90 * k / n))) for k in range(n + 1)]
    return out


def stack(name, w, h, r, rows, mat, at=(0, 0), n=6, first=True, last=True, inside=False, smooth=35):
    """A rounded box out of slices, from the back to the front. rows: (z, how much smaller all around)."""
    verts, faces = [], []
    m = 4 * (n + 1)
    for z, less in rows:
        verts += [(at[0] + x, at[1] + y, z) for x, y in rect(w - 2 * less, h - 2 * less, r - less, n)]
    for i in range(len(rows) - 1):
        faces += [(i * m + k, i * m + (k + 1) % m, (i + 1) * m + (k + 1) % m, (i + 1) * m + k) for k in range(m)]
    if first:
        faces.append(tuple(reversed(range(m))))
    if last:
        faces.append(tuple(range((len(rows) - 1) * m, len(rows) * m)))
    if inside:
        faces = [tuple(reversed(f)) for f in faces]
    return from_mesh(name, verts, faces, mat, smooth=smooth)


def upwards(o):
    """A flat thing whose faces all look at the reader."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bm.to_mesh(o.data)
    bm.free()
    return o


SPOTS = [(-STEP, STEP), (STEP, STEP), (-STEP, -STEP), (STEP, -STEP)]
SLIM = [(0.0, STEP), (0.0, -STEP)]  # The Prawn Suit has two keys on either side, and little room between its levers and the glass.
WIDE, NARROW, HIGH, ROUND, LOW = 0.1420, 0.0820, 0.1500, 0.0150, -0.0040  # The keys sit a little above the middle; there is a strip below for a word.
BALL = Vector((0, LOW, -0.0520))


def case(name, wide, spots):
    """The box without its keys, and the mount on its back: a cup and a ball."""
    front = stack("front", wide, HIGH, ROUND, [(-0.0150, 0.0010), (-0.0146, 0.0), (FACE - 0.0050, 0.0), (FACE - 0.0022, 0.0009), (FACE - 0.0006, 0.0026), (FACE, 0.0050)], shell, at=(0, LOW))
    for x, y in spots:
        boolean(front, stack("hole", KEY + 0.0030, KEY + 0.0030, 0.0102, [(-0.0200, 0.0), (0.0100, 0.0)], dark, at=(x, y)))
    front.data.materials.clear()
    front.data.materials.append(shell.material)
    for q in front.data.polygons:
        q.material_index = 0
    shade(front, 35)
    parts = [front]
    for x, y in spots:
        parts.append(stack("well", KEY + 0.0030, KEY + 0.0030, 0.0102, [(-0.0118, 0.0), (FACE - 0.0001, 0.0)], dark, at=(x, y), inside=True, last=False))
        # A thin raised lip that the finger finds. The guard covers the one below it.
        parts.append(stack("lip", KEY + 0.0062, KEY + 0.0062, 0.0118, [(FACE - 0.0004, 0.0), (FACE + 0.0007, 0.0004), (FACE + 0.0007, 0.0012), (FACE - 0.0004, 0.0016)], dark, at=(x, y), first=False, last=False))
    parts.append(stack("back", wide - 0.0020, HIGH - 0.0020, ROUND - 0.001, [(-0.0360, 0.0190), (-0.0352, 0.0165), (-0.0290, 0.0060), (-0.0262, 0.0032), (-0.0225, 0.0014), (-0.0170, 0.0008), (-0.0148, 0.0008)], dark, at=(0, LOW), last=False))
    side = wide / 2 - 0.0082
    for sx in (-1, 1):
        for sy in (-1, 1):
            at = (sx * side, LOW + sy * 0.0668)
            parts.append(cylinder("bolt", 0.0027, 0.0012, steel, bevel=0.0004, sides=12, segments=1, at=(*at, FACE + 0.0002)))
            parts.append(box("slot", (0.0040, 0.0007, 0.0002), ink, at=(*at, FACE + 0.00086), turn=(0, 0, 35 * sx + 20 * sy)))
    font = FONT if os.path.exists(FONT) else None
    up = FACE + 0.00012
    if wide > 0.1:
        words = [text("maker", "ALTERRA", 0.0085, ink, font=font, align="RIGHT", at=(-0.0185, -0.0662, up)), text("maker2", "VEHICLE SYSTEMS", 0.0062, ink, font=font, align="LEFT", at=(-0.0115, -0.0662, up))]
        parts.append(upwards(from_mesh("line", [(-0.0155, -0.0696, up), (-0.0145, -0.0696, up), (-0.0145, -0.0628, up), (-0.0155, -0.0628, up)], [(0, 1, 2, 3)], orange)))
    else:
        words = [text("maker", "ALTERRA", 0.0085, ink, font=font, at=(0, -0.0662, up))]
    for t in words:
        fix_normals(t)
        parts.append(upwards(t))
    parts.append(lathe("cup", [(0.0260, -0.0355), (0.0235, -0.0395), (0.0170, -0.0420), (0.0150, -0.0460), (0.0128, -0.0480), (0.0110, -0.0480)], shell, sides=24, at=(0, LOW, 0)))
    parts.append(lathe("nut", [(0.0152, -0.0440), (0.0172, -0.0445), (0.0172, -0.0475), (0.0152, -0.0482)], orange, sides=12, smooth=30, at=(0, LOW, 0)))
    parts.append(sphere("ball", 0.0118, steel, sides=16, rings=8, at=(0, LOW, -0.0520)))
    return face(join(name, parts))


# ---------- The boxes ----------
bodies = [case("Box", WIDE, SPOTS), case("Slim", NARROW, SLIM)]

# ---------- One key, its cover for an empty place, and the guard ----------
key_part = stack("Key", KEY, KEY, 0.0088, [(-0.0080, 0.0006), (PROUD - 0.0030, 0.0), (PROUD - 0.0013, 0.0004), (PROUD - 0.0004, 0.0013), (PROUD, 0.0027), (PROUD - 0.0001, 0.0042), (PROUD - 0.0006, 0.0085),
                                           (PROUD - 0.0010, 0.0140), (PROUD - 0.0012, 0.0200)], key, first=False, n=5, smooth=60)
cover = [stack("Cover", KEY + 0.0022, KEY + 0.0022, 0.0098, [(-0.0080, 0.0), (FACE - 0.0010, 0.0), (FACE - 0.0002, 0.0008), (FACE - 0.0002, 0.0040), (FACE - 0.0012, 0.0048), (FACE - 0.0012, 0.0200)], shell, first=False, n=5)]
for y in (-0.0075, 0.0, 0.0075):
    cover.append(stack("rib", 0.0280, 0.0030, 0.0015, [(FACE - 0.0030, 0.0), (FACE - 0.0002, 0.0002), (FACE + 0.0001, 0.0006)], dark, at=(0, y), n=3, first=False))
for x in (-0.0185, 0.0185):
    cover.append(cylinder("coverbolt", 0.0021, 0.0012, steel, bevel=0.0003, sides=12, segments=1, at=(x, 0, FACE - 0.0006)))
G = KEY + 0.0088
guard = stack("Guard", G, G, 0.0130, [(FACE - 0.0002, 0.0), (0.0040, 0.0003), (0.0056, 0.0010), (0.0060, 0.0019), (0.0056, 0.0027), (0.0042, 0.0033), (FACE - 0.0030, 0.0035)], orange, first=False, last=False, n=6, smooth=50)

# ---------- Signs ----------
M = 0.001


def flat(name, shapes, at=(0, 0, 0)):
    """Outlines in millimetres, each without a dent, as one sheet of light."""
    bm = bmesh.new()
    for outline in shapes:
        bm.faces.new([bm.verts.new((at[0] + x * M, at[1] + y * M, at[2])) for x, y in outline])
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    o = upwards(from_bmesh(name, bm, LAMP, smooth=None))
    o["skipbake"] = 1
    return o


def band(r0, r1, a0, a1, steps=14, at=(0, 0), squash=1.0):
    out = []
    for k in range(steps):
        a, b = (math.radians(a0 + (a1 - a0) * (k + j) / steps) for j in (0, 1))
        out.append([(at[0] + r * math.cos(t), at[1] + r * math.sin(t) * squash) for r, t in ((r0, a), (r1, a), (r1, b), (r0, b))])
    return out


def bar(x0, y0, x1, y1, w=1.6):
    d = Vector((x1 - x0, y1 - y0)).normalized() * w / 2
    return [(x0 - d.y, y0 + d.x), (x0 + d.y, y0 - d.x), (x1 + d.y, y1 - d.x), (x1 - d.y, y1 + d.x)]


def frame(w, h, t, at=(0, 0)):
    """The outline of a box."""
    x, y = at
    return [bar(x - w / 2, y + h / 2 - t / 2, x + w / 2, y + h / 2 - t / 2, t), bar(x - w / 2, y - h / 2 + t / 2, x + w / 2, y - h / 2 + t / 2, t),
            bar(x - w / 2 + t / 2, y - h / 2 + t, x - w / 2 + t / 2, y + h / 2 - t, t), bar(x + w / 2 - t / 2, y - h / 2 + t, x + w / 2 - t / 2, y + h / 2 - t, t)]


def arrow(x, y, tip, size, down=False):
    s = -1 if down else 1
    return [(x - size, y), (x + size, y), (x, y + s * tip)]


SIGNS = {
    "Lights": [bar(1.4, -7.4, 1.4, 7.4)] + band(5.9, 7.5, -90, 90, 14, (1.4, 0)) + [bar(-1.4, h, -10.0, h) for h in (6.0, 2.0, -2.0, -6.0)],
    # A doorway and an arrow that leads out of it.
    "GetOut": [bar(-1.5, 8.2, -9.0, 8.2), bar(-8.2, 7.4, -8.2, -7.4), bar(-1.5, -8.2, -9.0, -8.2), bar(-3.8, 0, 5.0, 0, 2.2), [(4.4, 4.8), (4.4, -4.8), (10.2, 0)]],
    "Storage": frame(19.0, 14.5, 1.6, (0, -0.8)) + [bar(-8.4, 2.6, 8.4, 2.6), bar(-2.4, -1.0, 2.4, -1.0, 1.8)],
    "Torpedo": [[(2.5 * math.cos(math.radians(t)), 4.2 + 4.6 * math.sin(math.radians(t))) for t in range(0, 181, 15)] + [(-2.5, -4.6), (2.5, -4.6)],
                [(-3.2, -1.8), (-6.4, -5.6), (-6.4, -8.4), (-3.2, -6.0)], [(3.2, -1.8), (3.2, -6.0), (6.4, -8.4), (6.4, -5.6)], [(-1.9, -5.6), (1.9, -5.6), (1.2, -8.4), (-1.2, -8.4)]],
    "Sonar": band(0, 2.0, 0, 360, 16, (0, -6.4)) + [piece for r in (5.6, 9.6, 13.6) for piece in band(r - 0.8, r + 0.8, 48, 132, 12, (0, -6.4))],
    "Shock": [[(2.2, 9.2), (-5.2, -1.2), (-0.7, -1.2)], [(2.2, 9.2), (-0.7, -1.2), (0.7, 1.2)], [(-2.2, -9.2), (5.2, 1.2), (0.7, 1.2)], [(-2.2, -9.2), (0.7, 1.2), (-0.7, -1.2)]],
    # Waves above, and down it goes.
    "Depth": [bar(-9.0 + 6 * k, 7.0 + 1.6 * (k % 2), -3.0 + 6 * k, 7.0 + 1.6 * ((k + 1) % 2)) for k in range(3)] + [bar(0, 3.6, 0, -3.8, 2.2), arrow(0, -3.4, 5.4, 4.8, down=True)],
    "Solar": band(0, 4.0, 0, 360, 20) + [bar(5.9 * math.cos(a), 5.9 * math.sin(a), 9.2 * math.cos(a), 9.2 * math.sin(a), 1.7) for a in (math.pi / 4 * k for k in range(8))],
    "Power": frame(19.0, 10.5, 1.6, (-0.8, 0)) + [bar(9.3, -2.6, 9.3, 2.6, 1.8)] + [bar(x, -2.9, x, 2.9, 2.8) for x in (-6.7, -2.8, 1.1)],
    "Armour": [[(0, 9.2), (-8.0, 6.4), (-8.0, 4.6), (0, 7.3)], [(0, 9.2), (0, 7.3), (8.0, 4.6), (8.0, 6.4)], [(-8.0, 5.0), (-8.0, -1.0), (-6.4, -1.0), (-6.4, 5.0)], [(8.0, 5.0), (6.4, 5.0), (6.4, -1.0), (8.0, -1.0)],
               [(-8.0, -1.0), (-4.6, -6.6), (-3.6, -5.2), (-6.4, -0.8)], [(8.0, -1.0), (6.4, -0.8), (3.6, -5.2), (4.6, -6.6)], [(-4.6, -6.6), (0, -9.4), (0, -7.4), (-3.6, -5.2)], [(4.6, -6.6), (3.6, -5.2), (0, -7.4), (0, -9.4)],
               bar(0, 4.0, 0, -4.0, 1.8), bar(-3.6, 0.4, 3.6, 0.4, 1.8)],
}
SIGN_AT = (0, 4.2 * M, PROUD + 0.0002)
signs = [flat("Sign" + name, shapes, SIGN_AT) for name, shapes in SIGNS.items()]
light_bar = flat("Bar", [rect(17.0, 1.7, 0.84, 3)], (0, 19.3 * M, PROUD + 0.00015))

# ---------- The arms ----------


def place(centre, eyes):
    """From the vehicle's axes, as the game has them, to the box's, as Blender has them."""
    away = (centre - eyes).normalized()
    right = Vector((0, 1, 0)).cross(away).normalized()
    up = away.cross(right)

    def point(p):
        d = p - centre
        return Vector((d.dot(right), d.dot(away), d.dot(up)))

    def way(w):
        return Vector((w.dot(right), w.dot(away), w.dot(up)))
    return point, way


ball = Vector((BALL.x, -BALL.z, BALL.y))
STALK = 0.0080


def ring_on(path, at, r, wide, mat, name, sides=24):
    """A collar around the stalk, at a share of its length."""
    i = int(at * (len(path) - 1))
    way = (path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]).normalized()
    o = lathe(name, [(STALK - 0.0004, -wide / 2), (r - 0.0008, -wide / 2), (r, -wide / 2 + 0.0008), (r, wide / 2 - 0.0008), (r - 0.0008, wide / 2), (STALK - 0.0004, wide / 2)], mat, sides=sides)
    o.data.transform(Matrix.Translation(path[i]) @ way.to_track_quat("Z", "Y").to_matrix().to_4x4())
    return o


def stalk(points, name):
    path = smooth_path(points, 7)
    section = [(STALK * math.cos(2 * math.pi * k / 14), STALK * math.sin(2 * math.pi * k / 14)) for k in range(14)]
    return path, sweep(name, path, section, dark, up=(0, 0, 1), smooth=70)


point, way = place(MOTH, MOTH_EYES)
foot, out = point(MOTH_WALL), way(MOTH_WALL_WAY)
path, rod = stalk([ball + Vector((0, 0.004, 0)), ball + Vector((0, 0.040, -0.004)), foot + out * 0.105 + (ball - foot) * 0.16, foot + out * 0.030], "rod")
turn = Matrix.Translation(foot) @ out.to_track_quat("Z", "Y").to_matrix().to_4x4()
flange = lathe("flange", [(0.0255, -0.0015), (0.0255, 0.0030), (0.0243, 0.0044), (0.0165, 0.0052), (0.0130, 0.0085), (0.0118, 0.0200), (0.0110, 0.0330), (0.0078, 0.0345)], shell, sides=32)
flange.data.transform(turn)
moth = [rod, flange, ring_on(path, 0.10, 0.0112, 0.0100, steel, "ring1"), ring_on(path, 0.52, 0.0118, 0.0180, orange, "ring2")]
for k in range(4):
    a = math.radians(45 + 90 * k)
    b = cylinder("footbolt", 0.0027, 0.0022, steel, bevel=0.0005, sides=6, segments=1, smooth=30, at=(0.0205 * math.cos(a), 0.0205 * math.sin(a), 0.0054))
    bpy.context.view_layer.update()  # Without this it counts as lying at the origin.
    b.data.transform(turn @ b.matrix_world)
    b.matrix_world = Matrix.Identity(4)
    moth.append(b)
moth_end = foot

point, way = place(PRAWN, PRAWN_EYES)
grip, along = point(PRAWN_FRAME), way(PRAWN_FRAME_WAY)
ahead = way(Vector((0, 0, 1)))
ahead = (ahead - along * ahead.dot(along)).normalized()
side = ahead.cross(along)  # Not the other way round: that would be a mirror, and turn all faces inside out.
turn = Matrix.Translation(grip) @ Matrix((side, ahead, along)).transposed().to_4x4()
path, rod = stalk([ball + Vector((0, 0.004, 0)), ball + Vector((0, 0.024, 0)), grip - ahead * 0.062, grip - ahead * 0.030], "rodp")
# Two halves around the frame, which is a flat tube of 22 x 43 mm there.
clamp = plate("clamp", round_profile([(-0.0170, -0.0320), (0.0170, -0.0320), (0.0170, 0.0265), (-0.0170, 0.0265)], 0.006, 3), 0.0420, shell, bevel=0.0018, segments=2, at=(0, 0, -0.021))
band_ = plate("band", round_profile([(-0.0180, -0.0040), (0.0180, -0.0040), (0.0180, 0.0040), (-0.0180, 0.0040)], 0.0015, 2), 0.0440, orange, bevel=0.0008, segments=1, at=(0, 0, -0.022))
hub = lathe("hub", [(0.0165, 0.0290), (0.0165, 0.0330), (0.0150, 0.0365), (0.0118, 0.0390), (0.0110, 0.0460), (0.0078, 0.0475)], shell, sides=28)
hub.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
prawn = [clamp, band_, hub]
for z in (-0.0125, 0.0125):
    for x in (-0.0178, 0.0178):
        prawn.append(cylinder("clampbolt", 0.0034, 0.0024, steel, bevel=0.0005, sides=6, segments=1, smooth=30, axis="x", at=(x, 0.0150, z)))
bpy.context.view_layer.update()  # Without this all of them count as lying at the origin.
for o in prawn:
    o.data.transform(turn @ o.matrix_world)
    o.matrix_world = Matrix.Identity(4)
prawn += [rod, ring_on(path, 0.10, 0.0112, 0.0100, steel, "ring3"), ring_on(path, 0.55, 0.0118, 0.0180, orange, "ring4")]
prawn_end = grip

# ---------- Together ----------
root = empty("Cockpit")
key_part = face(key_part)
cover = face(join("Cover", cover))
guard = face(guard)
light_bar = face(light_bar)
signs = [face(o) for o in signs]
arms = []
for name, made, end in (("MothArm", moth, moth_end), ("PrawnArm", prawn, prawn_end)):
    arm = join(name, made)
    empty(name + "End", at=end, parent=arm)
    arms.append(arm)
key_part["texels"] = 1.5
for o in bodies + [key_part, cover, guard, light_bar] + signs + arms:
    o.parent = root

baked = bodies + [key_part, cover, guard] + arms
print("HB parts", {o.name: sum(len(q.vertices) - 2 for q in o.data.polygons) for o in baked})


glow = bpy.data.materials.new("glow")
glow.use_nodes = True
b = next(n for n in glow.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
b.inputs["Emission Color"].default_value, b.inputs["Emission Strength"].default_value = (0.3, 1.0, 0.88, 1), 1.0
VIEWS = {"front": ((0.0, -0.42, 0.03), (0, 0, 0)), "side": ((0.30, -0.26, 0.16), (0, 0.03, 0)), "back": ((0.34, 0.42, 0.22), (0.05, 0.08, -0.02)), "near": ((-0.10, -0.17, 0.05), (-0.015, 0, -0.005))}


def pictures(folder, body, arm, spots, names, views, **how):
    """A whole box as the plugin puts it together."""
    for o in bodies + arms + signs + [light_bar, key_part, cover, guard]:
        o.hide_render = o not in (body, arm)
    made = []
    for (x, y), name in zip(spots, names):
        made.append(copy(key_part if name else cover, "show", at=(x, 0, y)))
        if name == "GetOut":
            made.append(copy(guard, "show", at=(x, 0, y)))
        for source in [o for o in signs if o.name == "Sign" + str(name)] + ([light_bar] if name in ("Lights", "Sonar") else []):
            c = copy(source, "show", at=(x, 0, y))
            c.data.materials.clear()
            c.data.materials.append(glow)
            made.append(c)
    for o in made:
        o.hide_render = False
    preview(folder, views, lens=50, **how)
    for o in made:
        bpy.data.objects.remove(o)


def both(folder, **how):
    pictures(folder, bodies[0], arms[0], SPOTS, ["Lights", None, "GetOut", "Sonar"], VIEWS, **how)
    pictures(folder, bodies[1], arms[1], SLIM, ["Storage", "Torpedo"], {"slim" + k: v for k, v in VIEWS.items() if k in ("front", "back")}, **how)


if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "cockpitbox")
    os.makedirs(folder, exist_ok=True)
    both(folder, baked=False, name="shape", samples=32)
else:
    folder = finish("cockpitbox", size=1024, samples=96, ao_distance=0.03, materials={"lamp": "lamp"}, objs=baked, apart=bodies + [key_part, cover, guard] + arms)
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump({"lamp": {"kind": 1, "set": "", "color": [0.30, 1.0, 0.88, 1.0]}}, f)
    both(folder)
