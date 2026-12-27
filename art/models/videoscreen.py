"""The screen on which the ship's video player shows its picture, and the two things that it hangs on: a swing arm at the helm
and a bracket for a wall.

Three roots, which the game takes apart (ModelStock.Make with "part"):

Screen: the origin is where the holder grips it, around which it tilts. The reader looks from Blender's -y. Picture is a plain
sheet of 0.48 x 0.27 m, 105 mm before the origin, whose own UVs run from 0,0 at the lower left to 1,1 at the upper right; Behind is
the dark back of the case behind it. Lamp is the standby lamp. GripLeft and GripRight are the middles of the upright bars at its sides.

Arm: hangs from the window's frame; the origin is the face of its flange, at the ceiling. Link1, Link2 and Head turn about the
upright axis, ArmHolds is where Screen belongs and tilts about x. With every angle at 0 the arm is stretched out towards the
reader and the screen looks at them. The links are on different levels, so that they can fold over each other.

Wall: the origin is on the wall, as high as the middle of the picture. Turn turns about the upright axis, WallHolds tilts.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

PICTURE = (0.480, 0.270)
BEFORE = 0.105                 # From the origin of Screen to the picture.
WIDE, HIGH, LOWER = 512.0, 322.0, -10.0  # The case in millimetres, and how far its middle is below the picture's.
BACK = 0.067                   # From the origin to the back of the case.
GRIP_X, GRIP_Y = 0.294, -0.086
LINK = 0.42                    # Of each half of the arm.
DROP = 0.858                   # From the ceiling down to ArmHolds.
LOW, HIGHER = 0.072, 0.200     # How far Link2 and Link1 are above ArmHolds.
OUT = 0.120                    # From the wall to the axis of Turn.

reset()
FONT = os.path.join(hbkit.CC0, "fonts", "barlowcondensed", "BarlowCondensed-SemiBold.ttf")
white = Mat("white", (0.62, 0.62, 0.59), rough=0.40, wear=0.35, wear_size=0.0015, wear_color=(0.26, 0.27, 0.28), wear_metal=0.7, dirt=0.5, hammer=0.05)
dark = Mat("dark", (0.030, 0.034, 0.039), rough=0.52, wear=0.25, wear_color=(0.22, 0.23, 0.24), dirt=0.35, hammer=0.22, hammer_size=900)
paint = Mat("paint", (0.055, 0.066, 0.076), rough=0.45, wear=0.5, wear_color=(0.45, 0.46, 0.47), dirt=0.45, hammer=0.08)
orange = Mat("orange", (0.72, 0.165, 0.018), rough=0.48, dirt=0.45)
rubber = Mat("rubber", (0.022, 0.023, 0.025), rough=0.70, grain=0.12, dirt=0.3)
brass = Mat("brass", (0.80, 0.52, 0.20), metal=1.0, rough=0.26, grain=0.16, grain_size=35, wear=0.25, wear_color=(0.95, 0.72, 0.36), wear_rough=0.15, dirt=0.65, dirt_size=0.010)
steel = Mat("steel", (0.44, 0.45, 0.47), metal=1.0, rough=0.36, grain=0.12, dirt=0.6)
print_ = Mat("print", (0.55, 0.57, 0.55), rough=0.5, dirt=0)
ink = Mat("ink", (0.014, 0.015, 0.017), rough=0.45, dirt=0)
slat = Mat("slat", (0.052, 0.057, 0.063), rough=0.46, dirt=0.45, dirt_size=0.006)
hole = Mat("hole", (0.006, 0.006, 0.007), rough=0.8, dirt=0)
SHEET = Mat("picture", (0.010, 0.012, 0.014), dirt=0, grain=0)
LAMP = Mat("lamp", (1.0, 0.45, 0.10), dirt=0, grain=0)


# ---------- Small helpers ----------

def outline(w, h, r, inset=0.0, steps=4, x=0.0, y=0.0):
    """A rounded oblong in metres from millimetres, from the right side on, against the clock."""
    w, h, r = w / 2 - inset, h / 2 - inset, max(r - inset, 0.05)
    out = []
    for cx, cy, a in ((w - r, h - r, 0), (r - w, h - r, 90), (r - w, r - h, 180), (w - r, r - h, 270)):
        out += [((x + cx + r * math.cos(math.radians(a + 90 * k / steps))) / 1000, (y + cy + r * math.sin(math.radians(a + 90 * k / steps))) / 1000) for k in range(steps + 1)]
    return out


def skin(name, rings, mat, first=False, last=False, smooth=35):
    """Closed rings of points (x, y, z), each joined to the next."""
    n = len(rings[0])
    faces = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(rings) - 1) for k in range(n)]
    if first:
        faces.append(tuple(reversed(range(n))))
    if last:
        faces.append(tuple(range((len(rings) - 1) * n, len(rings) * n)))
    return from_mesh(name, [p for r in rings for p in r], faces, mat, smooth=smooth)


def loft(name, w, h, r, levels, mat, x=0.0, y=0.0, first=False, last=False, steps=4, smooth=35):
    """An oblong that grows towards the reader. levels: (before the origin in metres, inset in millimetres)."""
    return skin(name, [[(px, -d, pz) for px, pz in outline(w, h, r, inset, steps, x, y)] for d, inset in levels], mat, first, last, smooth)


def ring(r, sides):
    return [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides)) for k in range(sides)]


def word(name, words, size, mat, at, turn):
    t = text(name, words, size, mat, font=FONT if os.path.exists(FONT) else None)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(24), verts=bm.verts, edges=bm.edges)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(t.data)
    bm.free()
    t.location, t.rotation_euler = at, [math.radians(a) for a in turn]
    return t


def bolts(count, radius, size, at, way=1, start=0.5):
    """Six-sided heads in a circle, on a flat place that looks up (way 1) or down (-1)."""
    out = []
    for k in range(count):
        a = 2 * math.pi * (k + start) / count
        out.append(cylinder("bolt", size, size * 0.9, steel, sides=6, smooth=30,
                            at=(at[0] + radius * math.cos(a), at[1] + radius * math.sin(a), at[2] + way * size * 0.4), turn=(0, 0, 17 * k)))
    return out


# ---------- The screen ----------
screen = empty("Screen")
F = BEFORE + 0.0035            # Where the dark front is.
case = [
    loft("shell", WIDE, HIGH, 17, [(BACK, 8), (BACK + 0.0020, 2.5), (BACK + 0.0080, 0), (F + 0.0005, 0), (F + 0.0032, 1.2), (F + 0.0040, 3.6), (F + 0.0036, 6.8), (F, 7.4)], white, y=LOWER, first=True),
    skin("front", [[(px, -F, pz) for px, pz in outline(WIDE, HIGH, 17, 7.2, 4, 0, LOWER)], [(px, -F, pz) for px, pz in outline(486, 276, 5)]], dark),
    skin("reveal", [[(px, -d, pz) for px, pz in outline(486, 276, 5)] for d in (F, BEFORE + 0.0003)] + [[(px, -(BEFORE + 0.0003), pz) for px, pz in outline(478, 268, 2)]], hole),
]
rim = outline(484, 274, 4.5, 0, 3)
case.append(sweep("trim", [(x, -F, z) for x, z in rim], [(-0.0022, -0.0006), (-0.0004, 0.0016), (0.0017, -0.0006)], brass, closed=True, up=(0, -1, 0), smooth=50))
# Guards around the corners, like the radio's.
for sx in (-1, 1):
    for sy in (-1, 1):
        w, h, r, reach = WIDE / 2 + 1.6, HIGH / 2 + 1.6, 18.6, 30.0
        around = [(w, h - reach)] + [(w - r + r * math.cos(a), h - r + r * math.sin(a)) for a in [math.pi / 2 * k / 4 for k in range(5)]] + [(w - reach, h)]
        rings = []
        for px, py in around:
            # The normal of the outline there, by which the guard's edge lies on the front and on the back.
            inwards = Vector((min(px, w - r) - px, min(py, h - r) - py))
            inwards = inwards.normalized() if inwards.length > 1e-6 else Vector((-1, -1)).normalized()
            row = [(5.6, BACK + 0.0006), (0.6, BACK + 0.0040), (0, BACK + 0.0100), (0, F + 0.0015), (1.6, F + 0.0048), (6.6, F + 0.0050), (6.8, F + 0.0034)]
            rings.append([(sx * (px + inwards.x * i) / 1000, -d, (LOWER + sy * (py + inwards.y * i)) / 1000) for i, d in row])
        n = len(rings[0])
        faces = [(i * n + k, i * n + k + 1, (i + 1) * n + k + 1, (i + 1) * n + k) for i in range(len(rings) - 1) for k in range(n - 1)]
        guard = from_mesh("guard", [p for row in rings for p in row], faces, orange, smooth=40)
        case.append(look_out(guard, way=(sx, 0, sy)))
# The chin: a name, and the socket of the lamp.
LAMP_AT = (0.2245, -(F + 0.0002), -0.1530)
case.append(word("name", "CYCLOPS  VIDEO", 0.0130, print_, (0, -(F + 0.0004), -0.1533), (90, 0, 0)))
socket = lathe("lampring", [(0.0078, 0.0), (0.0072, 0.0022), (0.0054, 0.0020), (0.0050, 0.0004), (0, 0.0004)], brass, sides=10)
socket.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
socket.location = LAMP_AT
case.append(socket)
for x, z in ((-0.2425, 0.1345), (0.2425, 0.1345), (-0.2425, -0.1545), (0.2425, -0.1545)):
    s = lathe("frontscrew", [(0.0036, 0.0), (0.0029, 0.0011), (0, 0.0013)], brass, sides=7)
    s.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
    s.location = (x, -F, z)
    case.append(s)

# The back: a housing with vents below, the plate that the holder grips in the middle.
HOUSE = (392.0, 104.0, -103.0)  # Its width and height, and its middle below the picture's, in millimetres.
B = 0.044                       # From the origin to the back of the housing.
case.append(loft("house", HOUSE[0], HOUSE[1], 12, [(B, 3.5), (B + 0.0012, 1.2), (B + 0.0040, 0), (BACK + 0.001, 0)], paint, y=HOUSE[2], first=True))
for side in (-1, 1):
    x = side * 112.0
    case.append(loft("ventrim", 132, 72, 6, [(B - 0.0004, 4.6), (B - 0.0016, 4.0), (B - 0.0016, 1.0), (B + 0.0010, 0)], dark, x=x, y=HOUSE[2], steps=2))
    case.append(loft("ventfloor", 123, 63, 3, [(B - 0.0004, 0)], hole, x=x, y=HOUSE[2], first=True, steps=1))
    for k in range(6):
        case.append(box("slat", (0.1235, 0.0050, 0.0046), slat, at=(x / 1000, -(B - 0.0010), (HOUSE[2] - 25.5 + 10.2 * k) / 1000), turn=(28, 0, 0)))
case.append(loft("gripplate", 82, 82, 8, [(BACK - 0.0060, 1.6), (BACK - 0.0045, 0), (BACK + 0.0010, 0)], paint, first=True, steps=2))
for sx in (-1, 1):
    for sz in (-1, 1):
        b = cylinder("platebolt", 0.0050, 0.0040, steel, sides=6, smooth=30)
        b.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
        b.location = (sx * 0.0315, -(BACK - 0.0078), sz * 0.0315)
        case.append(b)
neck = lathe("neck", [(0.0235, 0.0), (0.0220, 0.0030), (0.0145, 0.0100), (0.0120, 0.0600)], paint, sides=14)
neck.data.transform(Matrix.Rotation(math.radians(-90), 4, "X"))
neck.location = (0, -(BACK - 0.0060), 0)
case.append(neck)
case.append(cylinder("barrel", 0.0150, 0.0690, brass, sides=16, axis="x"))
# The cable: out of the housing, in a loop to the plate, and from there inside the holder.
cable = smooth_path([(-0.018, -B, -0.1050), (-0.018, -B + 0.014, -0.1050), (-0.017, -B + 0.026, -0.0960), (-0.013, -B + 0.030, -0.0780), (-0.010, -B + 0.022, -0.0580), (-0.009, -B + 0.004, -0.0440), (-0.009, -B - 0.020, -0.0340)], 2)
case.append(sweep("cable", cable, ring(0.0043, 6), rubber, up=(1, 0, 0), smooth=70))
gland = lathe("gland", [(0.0100, 0.0), (0.0096, 0.0046), (0.0076, 0.0056), (0.0068, 0.0130), (0.0043, 0.0148)], brass, sides=10)
gland.data.transform(Matrix.Rotation(math.radians(-90), 4, "X"))
gland.location = (-0.018, -B, -0.1050)
case.append(gland)

# Bars at the sides to pull it by.
for side in (-1, 1):
    x0, bend, half = 0.2540, 0.018, 0.066
    path = [Vector((side * x0, GRIP_Y, -half))]
    for up in (-1, 1):
        turn = [Vector((side * (GRIP_X - bend + bend * math.sin(a)), GRIP_Y, up * (half - bend + bend * math.cos(a)))) for a in [math.radians(90 * k / 3) for k in range(4)]]
        path += turn if up < 0 else turn[::-1]
    path.append(Vector((side * x0, GRIP_Y, half)))
    case.append(sweep("bar", path, ring(0.0070, 8), paint, up=(0, 1, 0), smooth=70))
    case.append(lathe("sleeve", [(0.0066, -0.0430), (0.0090, -0.0415), (0.0090, 0.0415), (0.0066, 0.0430)], rubber, sides=10, smooth=50, at=(side * GRIP_X, GRIP_Y, 0)))
    for up in (-1, 1):
        foot = lathe("foot", [(0.0130, -0.0010), (0.0126, 0.0034), (0.0090, 0.0050), (0.0066, 0.0080)], brass, sides=10)
        foot.data.transform(Matrix.Rotation(math.radians(90 * side), 4, "Y"))
        foot.location = (side * WIDE / 2000, GRIP_Y, up * half)
        case.append(foot)
case = join("Case", case)
case.parent = screen
picture = from_mesh("Picture", [(x * PICTURE[0] / 2, -BEFORE, z * PICTURE[1] / 2) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [(0, 1, 2, 3)], SHEET, parent=screen)
picture["skipbake"] = 1
own = picture.data.uv_layers.new(name="tile")
for loop in picture.data.loops:
    at = picture.data.vertices[loop.vertex_index].co
    own.data[loop.index].uv = (at.x / PICTURE[0] + 0.5, at.z / PICTURE[1] + 0.5)
# Somebody may hide the picture: then one looks at this and not through the case.
behind = from_mesh("Behind", [(x * 0.242, -(BEFORE - 0.0010), z * 0.137) for x, z in ((-1, -1), (1, -1), (1, 1), (-1, 1))], [(0, 1, 2, 3)], SHEET, parent=screen)
behind["skipbake"] = 1
lamp = lathe("Lamp", [(0.0049, 0.0), (0.0044, 0.0018), (0.0026, 0.0030), (0, 0.0034)], LAMP, sides=9, smooth=70)
lamp.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
lamp.location, lamp.parent = LAMP_AT, screen
lamp["skipbake"] = 1
for name, side in (("GripLeft", -1), ("GripRight", 1)):
    empty(name, at=(side * GRIP_X, GRIP_Y, 0), parent=screen)


# ---------- What grips the screen: the same on the arm and on the wall. Its origin is on the upright axis, where the screen tilts ----------

def yoke(name, parent, at):
    side, top = 0.0385, 0.0400
    strap = round_profile([(-0.0030, -0.0130), (0.0030, -0.0130), (0.0030, 0.0130), (-0.0030, 0.0130)], 0.0010, 1)
    path = [Vector((-side, 0, -0.004)), Vector((-side, 0, top - 0.012))] + [Vector((-side + 0.012 * (1 - math.cos(a)), 0, top - 0.012 * (1 - math.sin(a)))) for a in [math.pi / 2 * k / 2 for k in range(1, 3)]]
    path += [Vector((-p.x, p.y, p.z)) for p in reversed(path)]
    parts = [sweep("strap", path, strap, white, up=(0, -1, 0), smooth=35),
             lathe("disc", [(0.0125, top - 0.0035), (0.0230, top + 0.0025), (0.0240, top + 0.0070), (0.0225, top + 0.0095)], brass, sides=16)]
    for s in (-1, 1):
        ear = lathe("ear", [(0, -0.0032), (0.0168, -0.0032), (0.0175, 0), (0.0168, 0.0032), (0.0090, 0.0036)], white, sides=14, axis="x")
        knob = [(0.0105, 0.0028), (0.0156, 0.0052), (0.0160, 0.0150), (0.0140, 0.0172), (0, 0.0178)]
        n, verts, faces = 14, [], []
        for r, h in knob[:-1]:  # A star that fingers find hold on.
            verts += [(h, (r - (0.0024 if r > 0.015 and k % 2 == 0 else 0)) * math.cos(2 * math.pi * k / n), (r - (0.0024 if r > 0.015 and k % 2 == 0 else 0)) * math.sin(2 * math.pi * k / n)) for k in range(n)]
        for i in range(len(knob) - 2):
            faces += [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for k in range(n)]
        faces.append(tuple(range((len(knob) - 2) * n, (len(knob) - 1) * n)))
        star = from_mesh("star", verts, faces, rubber, smooth=40)
        look_out(star)
        coin = lathe("coin", [(0.0095, 0.0172), (0.0088, 0.0186), (0, 0.0190)], brass, sides=12, axis="x")
        for o in (ear, star, coin):
            if s < 0:
                o.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
                o.data.flip_normals()
            o.location = (s * side, 0, 0)
            parts.append(o)
    o = join(name, parts)
    o.location, o.parent = at, parent
    return o


def hub(name, middle, radius, half, at=(0, 0), cap=0):
    """The round end of a link. cap: a brass lid on its upper (1) or lower (-1) side."""
    x, y = at
    out = [lathe(name, [(0, middle - half), (radius - 0.002, middle - half), (radius, middle - half + 0.002), (radius, middle + half - 0.002), (radius - 0.002, middle + half), (0, middle + half)], paint, sides=16, at=(x, y, 0))]
    if cap:
        lid = lathe("lid", [(radius - 0.005, 0.0), (radius - 0.007, 0.0028), (0, 0.0042)], brass, sides=16)
        if cap < 0:
            lid.data.transform(Matrix.Scale(-1, 4, (0, 0, 1)))
            lid.data.flip_normals()
        lid.location = (x, y, middle + cap * half)
        out.append(lid)
    return out


def beam(y0, y1, w0, w1, h0, h1, mat=white):
    """The straight part of a link, along the reader's axis, thinner towards its end."""
    share = [(y0, 0.86), (y0 - 0.004, 1.0), (y1 + 0.004, 1.0), (y1, 0.86)]
    rings = []
    for y, k in share:
        t = (y - y0) / (y1 - y0)
        w, h = (w0 + (w1 - w0) * t) * k, (h0 + (h1 - h0) * t) * k
        rings.append([(px, y, pz) for px, pz in outline(w * 1000, h * 1000, 9, 0, 2)])
    return skin("beam", rings, mat, first=True, last=True, smooth=40)


def link_parts(length, w, h, band, words=None):
    """All of a link but its hubs: beam, ferrules, an orange band, and the cable with its clips. The link's middle is at height 0."""
    parts = [beam(-0.022, -length + 0.022, w[0], w[1], h[0], h[1])]
    for y in (-0.030, -length + 0.030):
        t = -y / length
        ww, hh = (w[0] + (w[1] - w[0]) * t + 0.0035) * 1000, (h[0] + (h[1] - h[0]) * t + 0.0035) * 1000
        parts.append(skin("ferrule", [[(px, y + d, pz) for px, pz in outline(ww, hh, 10, i, 2)] for d, i in ((0.014, 1.6), (0.0125, 0), (-0.0125, 0), (-0.014, 1.6))], paint, smooth=40))
    t = -band / length
    ww, hh = (w[0] + (w[1] - w[0]) * t + 0.0016) * 1000, (h[0] + (h[1] - h[0]) * t + 0.0016) * 1000
    parts.append(skin("band", [[(px, band + d, pz) for px, pz in outline(ww, hh, 9.5, i, 2)] for d, i in ((0.0160, 0.7), (0.0155, 0), (-0.0155, 0), (-0.0160, 0.7))], orange, smooth=40))
    x = w[0] / 2 + 0.0030
    run = [(x - 0.006, -0.012, -0.004), (x + 0.001, -0.050, -0.004), (x, -0.070, -0.004), (x - 0.002, -length / 2, -0.004), (x - 0.0035, -length + 0.070, -0.004), (x - 0.003, -length + 0.050, -0.004), (x - 0.010, -length + 0.012, -0.004)]
    parts.append(sweep("run", run, ring(0.0040, 6), rubber, up=(0, 0, 1), smooth=70))
    for y in (-0.130, -length + 0.130):
        parts.append(box("clip", (0.0110, 0.0110, 0.0150), brass, at=(x - 0.0015 + 0.0035 * (y + 0.130) / length, y, -0.004)))
    if words:
        parts.append(word("words", words, 0.0165, ink, (-(w[0] + (w[1] - w[0]) * 0.5) / 2 - 0.0004, -length / 2 - 0.010, 0), (90, 0, -90)))
    return parts


# ---------- The arm ----------
arm = empty("Arm")
shoulder = -DROP + HIGHER      # The middle of Link1.
low = shoulder + 0.0225
drop = [
    lathe("flange", [(0, 0.006), (0.0760, 0.006), (0.0760, -0.0065), (0.0740, -0.0085), (0.0440, -0.0100), (0.0330, -0.0160), (0.0262, -0.0500)], paint, sides=20),
    lathe("ceilring", [(0.0255, -0.0480), (0.0300, -0.0500), (0.0300, -0.0600), (0.0205, -0.0630)], brass, sides=20),
    lathe("pole", [(0.0210, -0.0600), (0.0210, low + 0.0560)], white, sides=16, smooth=60),
    lathe("poleband", [(0.0205, -0.2460), (0.0224, -0.2466), (0.0224, -0.2854), (0.0205, -0.2860)], orange, sides=16),
    lathe("lowring", [(0.0205, low + 0.0660), (0.0282, low + 0.0635), (0.0282, low + 0.0535), (0.0255, low + 0.0515)], brass, sides=20),
    lathe("socket", [(0.0262, low + 0.0530), (0.0318, low + 0.0140), (0.0325, low + 0.0055), (0.0310, low + 0.0035), (0, low + 0.0035)], paint, sides=20),
] + bolts(4, 0.0600, 0.0068, (0, 0, -0.0090), -1)
drop = join("Drop", drop)
drop.parent = arm

parts = hub("hub1", 0, 0.0300, 0.0215, cap=-1) + hub("hub2", 0, 0.0270, 0.0205, at=(0, -LINK), cap=1) + link_parts(LINK, (0.038, 0.034), (0.036, 0.032), -0.330, "MIND  YOUR  HEAD")
parts.append(lathe("washer", [(0.0240, 0.0210), (0.0240, 0.0265)], brass, sides=18))
# The pin at the elbow, with the cable wound around it, which gives way when the arm folds.
gap = HIGHER - LOW
parts.append(lathe("pin", [(0.0110, -0.020), (0.0110, -gap + 0.018)], steel, sides=10, at=(0, -LINK, 0)))
parts.append(lathe("pincollar", [(0.0100, -0.0275), (0.0236, -0.0262), (0.0240, -0.0200)], brass, sides=18, at=(0, -LINK, 0)))
turns, per = 4, 8
coil = []
for k in range(turns * per + 1):
    a = 2 * math.pi * k / per
    coil.append((0.0165 * math.cos(a), -LINK + 0.0165 * math.sin(a), -0.0320 - (gap - 0.0640) * k / (turns * per)))
parts.append(sweep("coil", coil, ring(0.0050, 5), rubber, up=(0, 0, 1), smooth=80))
link1 = join("Link1", parts)
link1.location, link1.parent = (0, 0, shoulder), arm

parts = hub("hub3", 0, 0.0270, 0.0205) + hub("hub4", 0, 0.0250, 0.0195, at=(0, -LINK), cap=1) + link_parts(LINK, (0.034, 0.030), (0.032, 0.029), -0.090)
parts.append(lathe("elbowring", [(0.0240, 0.0200), (0.0236, 0.0262), (0.0100, 0.0275)], brass, sides=18))
link2 = join("Link2", parts)
link2.location, link2.parent = (0, -LINK, -gap), link1

head = yoke("Head", link2, (0, -LINK, -LOW))
empty("ArmHolds", parent=head)

# ---------- The bracket on the wall ----------
wall = empty("Wall")
board = plate("board", round_profile([(-0.066, -0.110), (0.066, -0.110), (0.066, 0.110), (-0.066, 0.110)], 0.016, 3), 0.012, paint, bevel=0.0028, segments=1)
inner = plate("inner", round_profile([(-0.047, -0.091), (0.047, -0.091), (0.047, 0.091), (-0.047, 0.091)], 0.010, 2), 0.004, white, bevel=0.0012, segments=1, at=(0, 0, 0.0115))
fixed = [board, inner]
for sx in (-1, 1):
    for sz in (-1, 1):
        fixed.append(cylinder("wallbolt", 0.0062, 0.0058, steel, sides=6, smooth=30, at=(sx * 0.0560, sz * 0.0990, 0.0143), turn=(0, 0, 21 * sx + 8 * sz)))
fixed.append(lathe("collar", [(0.0330, 0.0150), (0.0320, 0.0195), (0.0245, 0.0220), (0.0190, 0.0275)], brass, sides=18, at=(0, 0, 0)))
fixed.append(lathe("stub", [(0.0195, 0.0200), (0.0185, OUT - 0.010)], white, sides=16, smooth=60))
fixed.append(lathe("stubband", [(0.0188, 0.0480), (0.0206, 0.0484), (0.0202, 0.0636), (0.0184, 0.0640)], orange, sides=16))
for o in fixed:
    # From lying on the ground to standing on the wall: up becomes towards the reader.
    o.data.transform(Matrix.Rotation(math.radians(90), 4, "X") @ o.matrix_basis)
    o.matrix_basis = Matrix.Translation((0, 0, LOW if o.name.startswith(("collar", "stub")) else 0.036))
fixed += hub("wallhub", LOW, 0.0270, 0.0215, at=(0, -OUT), cap=1)
mount = join("Bracket", fixed)
mount.parent = wall
turn = head.copy()  # The same shape twice, stored once.
link(turn).name = "Turn"
turn.parent, turn.location = wall, (0, -OUT, 0)
empty("WallHolds", parent=turn)

baked = [case, drop, link1, link2, head, mount]
case["texels"] = 1.0
drop["texels"], link1["texels"], link2["texels"], mount["texels"] = 0.6, 0.75, 0.8, 0.8
count = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"}
print("HB triangles", sum(count.values()), count)

A, W = Vector((2.0, 0, 0)), Vector((-1.6, 0, 0))
VIEWS = {
    "front": ((0.0, -1.05, 0.03), (0, -0.05, -0.01)), "back": ((0.40, 0.66, 0.20), (0, -0.05, -0.01)), "side": ((-0.52, -0.62, 0.16), (-0.10, -0.08, 0)),
    "arm": (A + Vector((1.25, -1.35, -0.45)), A + Vector((0, -0.42, -0.50))), "elbow": (A + Vector((0.42, -0.62, -0.62)), A + Vector((0, -LINK, -0.74))),
    "head": (A + Vector((0.30, -1.16, -0.80)), A + Vector((0, -2 * LINK, -0.85))), "ceiling": (A + Vector((0.35, -0.45, -0.42)), A + Vector((0, 0, -0.10))),
    "wall": (W + Vector((0.32, -0.50, 0.14)), W + Vector((0, -0.05, 0.03))),
}


def show(folder, **more):
    """Pictures of all three beside each other, once everything else is done."""
    arm.location, wall.location = A, W
    picture.hide_render = lamp.hide_render = False
    preview(folder, VIEWS, size=(900, 700), **more)


if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "videoscreen")
    os.makedirs(folder, exist_ok=True)
    show(folder, baked=False, name="shape", samples=16)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "shape.blend"), compress=True)
else:
    folder = finish("videoscreen", size=1536, samples=96, ao_distance=0.10, materials={"picture": "picture", "lamp": "lamp"}, objs=baked, apart=[link1, link2, head, screen, wall])
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump({"main": {"kind": 0, "set": "main", "quality": 72, "quality_normal": 80, "shrink_normal": 2, "shrink_data": 2},
                   "picture": {"kind": 1, "set": "", "color": [0.010, 0.012, 0.014, 1.0]},
                   "lamp": {"kind": 1, "set": "", "color": [1.0, 0.45, 0.10, 1.0]}}, f, indent=1)
    show(folder)
