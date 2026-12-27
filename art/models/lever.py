"""The speed lever beside the Cyclops's wheel: an engine telegraph, as on an old steamer. A column on the floor, a drum on
top with the five orders on it, and a lever that swings over it.

On the side that faces the pilot is a round dial with the same
orders and a pointer, geared up so that the words have room there.

The origin is the pivot (LeverRules.Pivot). Its foot stands on the ledge beside the walkway, whose edge is right under the
drum, so the column stands a little to the pilot's side and bends over. The lever's grip is made for a fist: see LeverLook.Grip. The reader looks from behind (Blender's -y), the bow is
ahead (+y). At angle 0 the lever stands upright on "slow". Nodes: Lever and Light
(the lit order on the drum) turn by the angle, Pointer and DialLight by GEAR times as much, all around x.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

FLOOR, ARM, APART = -0.922, 0.24, 23.0
ASIDE = 0.0630  # Where the column stands: the middle of the ledge.
GEAR = 1.75  # LeverLook.Gear
RIM, WIDE, SLOT = 0.112, 0.176, 0.022
WORDS = ["ASTERN", "STOP", "SLOW", "STANDARD", "FLANK"]

reset()
FONT = os.path.join(hbkit.CC0, "fonts", "barlowcondensed", "BarlowCondensed-SemiBold.ttf")
paint = Mat("paint", (0.055, 0.075, 0.09), rough=0.42, wear=0.55, wear_color=(0.5, 0.5, 0.5), hammer=0.10, dirt=0.5)
white = Mat("white", (0.62, 0.63, 0.61), rough=0.38, wear=0.35, wear_color=(0.3, 0.31, 0.32), wear_metal=0.6, dirt=0.45)
orange = Mat("orange", (0.75, 0.16, 0.02), rough=0.4, dirt=0.35)
brass = Mat("brass", (0.80, 0.52, 0.20), metal=1.0, rough=0.24, grain=0.16, grain_size=35, wear=0.25, wear_color=(0.95, 0.72, 0.36), wear_rough=0.15, dirt=0.75, dirt_size=0.012)
steel = Mat("steel", (0.42, 0.43, 0.45), metal=1.0, rough=0.34, grain=0.12, dirt=0.6)
enamel = Mat("enamel", (0.80, 0.74, 0.58), rough=0.18, grain=0.04, dirt=0.55, dirt_size=0.008)
ink = Mat("ink", (0.012, 0.012, 0.014), rough=0.35, dirt=0)
red = Mat("red", (0.36, 0.012, 0.010), rough=0.16, grain=0.05, dirt=0.25, coat=0.6)
black = Mat("black", (0.015, 0.016, 0.018), rough=0.55, dirt=0.2)

root = empty("Telegraph")


def bolts(count, radius, z, size, mat, start=0.0, parent=root):
    out = []
    for k in range(count):
        a = 2 * math.pi * (k + start) / count
        out.append(cylinder(f"bolt{k}", size, size * 0.9, mat, bevel=size * 0.2, sides=6, segments=1, smooth=30, at=(radius * math.cos(a), radius * math.sin(a), z + size * 0.45), turn=(0, 0, math.degrees(a) + 15 * k)))
    return out


# ---------- Column ----------
base = plate("base", round_profile([(-0.060, -0.088), (0.060, -0.088), (0.060, 0.088), (-0.060, 0.088)], 0.022, 6), 0.013, paint, bevel=0.0035, segments=2, at=(ASIDE, 0, FLOOR))
neck = smooth_path([(ASIDE, 0, FLOOR + 0.30), (ASIDE, 0, FLOOR + 0.42), (ASIDE, 0, FLOOR + 0.50), (ASIDE * 0.86, 0, FLOOR + 0.565), (ASIDE * 0.50, 0, FLOOR + 0.615), (ASIDE * 0.14, 0, FLOOR + 0.660), (0, 0, FLOOR + 0.700), (0, 0, FLOOR + 0.722)], 6)
neck = [p for p in neck if p[2] >= FLOOR + 0.495]
column = [
    base,
    lathe("foot", [(0, 0.013), (0.055, 0.013), (0.0565, 0.0145), (0.0565, 0.0185), (0.0535, 0.0215), (0.0500, 0.030), (0.0465, 0.046), (0.0445, 0.070), (0.0440, 0.10)], paint, sides=40, at=(ASIDE, 0, FLOOR)),
    lathe("ring1", [(0.0440, 0.10), (0.0490, 0.102), (0.0515, 0.108), (0.0515, 0.116), (0.0490, 0.122), (0.0435, 0.124)], brass, sides=40, at=(ASIDE, 0, FLOOR)),
    lathe("shaft", [(0.0420, 0.122), (0.0395, 0.485)], white, sides=32, at=(ASIDE, 0, FLOOR)),
    lathe("band", [(0.0402, 0.36), (0.0416, 0.3605), (0.0422, 0.3615), (0.0418, 0.4185), (0.0412, 0.4195), (0.0398, 0.42)], orange, sides=32, at=(ASIDE, 0, FLOOR)),
    lathe("ring3", [(0.0390, 0.478), (0.0440, 0.480), (0.0465, 0.486), (0.0465, 0.494), (0.0440, 0.500), (0.0385, 0.502)], brass, sides=40, at=(ASIDE, 0, FLOOR)),
    sweep("neck", neck, 0.0385, paint, up=(0, 1, 0), scale=[1.0 + 0.10 * k / (len(neck) - 1) for k in range(len(neck))], smooth=70),
    lathe("ring2", [(0.040, 0.690), (0.046, 0.692), (0.049, 0.697), (0.049, 0.703), (0.052, 0.712), (0.057, 0.718), (0.058, 0.724), (0.058, 0.730), (0, 0.730)], brass, sides=40, at=(0, 0, FLOOR)),
]
for sx in (-1, 1):
    for sy in (-1, 1):
        column.append(cylinder(f"bolt{sx}{sy}", 0.0075, 0.0068, steel, bevel=0.0015, sides=6, segments=1, smooth=30, at=(ASIDE + sx * 0.043, sy * 0.071, FLOOR + 0.0164), turn=(0, 0, 20 * sx + 9 * sy)))

# ---------- Housing under the drum ----------
half = WIDE / 2
low = FLOOR + 0.727
outline = round_profile([(-0.062, low), (0.062, low), (0.088, -0.075), (0.088, -0.02), (-0.088, -0.02), (-0.088, -0.075)], [0.012, 0.012, 0.02, 0.004, 0.004, 0.02], 4)
house = plate("house", outline, WIDE - 0.030, paint, bevel=0.004, segments=2)
house.rotation_euler = (math.radians(90), 0, math.radians(90))
house.location = (-(WIDE - 0.030) / 2, 0, 0)
column.append(house)

# ---------- Drum: brass cheeks, the enamel scale between them, a slot in the middle for the lever ----------
first, last = -math.radians(66), math.radians(66)


def arc(a0, a1, steps, r):
    """Points over the top of the drum, from the reader's side (-y) to the bow."""
    return [(r * math.sin(a0 + (a1 - a0) * k / steps), r * math.cos(a0 + (a1 - a0) * k / steps)) for k in range(steps + 1)]


for side in (-1, 1):
    x = side * half
    cheek = [(0, -0.0095), (RIM + 0.004, -0.0095), (RIM + 0.0075, -0.006), (RIM + 0.0075, 0.004), (RIM + 0.005, 0.0075), (RIM - 0.006, 0.0085),
             (RIM - 0.010, 0.0055), (0.060, 0.0045), (0.056, 0.0075), (0.036, 0.0085), (0.032, 0.013), (0.027, 0.0165), (0, 0.0175)]
    if side > 0:  # A shallow bowl for the dial.
        cheek = [(0, -0.0095), (RIM + 0.004, -0.0095), (RIM + 0.0075, -0.006), (RIM + 0.0075, 0.006), (RIM + 0.005, 0.0095), (RIM - 0.002, 0.0105), (RIM - 0.006, 0.0080), (RIM - 0.0065, 0.0030), (0, 0.0030)]
    c = lathe(f"cheek{side}", cheek, brass, sides=56, axis="x", at=(x, 0, 0))
    if side < 0:
        c.data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
        c.data.flip_normals()
        fix_normals(c)
    column.append(c)
    if side < 0:
        column += [cylinder(f"cs{side}{k}", 0.0042, 0.004, steel, bevel=0.001, sides=10, segments=1, axis="x",
                        at=(x + side * 0.0058, 0.082 * math.cos(math.radians(60 * k + 30)), 0.082 * math.sin(math.radians(60 * k + 30)))) for k in range(6)]
    # The scale: a curved plate on this side of the slot.
    a, b = (SLOT / 2, half - 0.008) if side > 0 else (-half + 0.008, -SLOT / 2)
    n = 44
    pts = arc(first, last, n, RIM - 0.004)
    column.append(from_mesh(f"scale{side}", [(xx, y, z) for y, z in pts for xx in (a, b)], [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(n)], enamel, smooth=60))
    # Brass rails beside the slot.
    xx = side * (SLOT / 2 + 0.0015)
    rail = [(xx, y, z) for y, z in arc(first, last, 30, RIM - 0.0035)]
    column.append(sweep(f"rail{side}", rail, [(-0.0025, -0.004), (0.0025, -0.004), (0.0025, 0.0022), (0.0012, 0.0032), (-0.0012, 0.0032), (-0.0025, 0.0022)], brass, up=(0, -1, 0.2)))

# Dark inside of the slot, and the closing bars at both ends of the scale.
pts = arc(first, last, 24, RIM - 0.022)
column.append(from_mesh("slotfloor", [(xx, y, z) for y, z in pts for xx in (-SLOT / 2 - 0.004, SLOT / 2 + 0.004)], [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(24)], black, smooth=60))
for side in (-1, 1):
    pa, pb = arc(first, last, 24, RIM - 0.022), arc(first, last, 24, RIM - 0.004)
    xx = side * SLOT / 2
    column.append(from_mesh(f"slotwall{side}", [(xx, y, z) for y, z in pa] + [(xx, y, z) for y, z in pb], [(i, i + 1, 26 + i, 25 + i)[::-side] for i in range(24)], black, smooth=60))  # Both look into the slot.
for a in (first, last):
    y, z = (RIM - 0.006) * math.sin(a), (RIM - 0.006) * math.cos(a)
    column.append(box("end", (WIDE - 0.014, 0.012, 0.016), brass, bevel=0.003, at=(0, y, z), turn=(-math.degrees(a), 0, 0)))
skirt = arc(math.radians(-112), first, 10, RIM - 0.008), arc(last, math.radians(112), 10, RIM - 0.008)
for k, pts in enumerate(skirt):
    column.append(from_mesh(f"skirt{k}", [(xx, y, z) for y, z in pts for xx in (-half + 0.006, half - 0.006)], [(2 * i, 2 * i + 1, 2 * i + 3, 2 * i + 2) for i in range(10)], paint, smooth=60))

# ---------- The words and the lines between them ----------
marks = []


def on_drum(obj, angle, x, lift=0.0005, tall=0.0):
    """Lays a flat thing (x right, y up) onto the drum at this angle, bent with it. The top of the letters points to the bow."""
    r = RIM - 0.004 + lift
    me = obj.data
    for v in me.vertices:
        a = math.radians(angle) + v.co.y / r
        v.co = Vector((x + v.co.x, (r + v.co.z) * math.sin(a), (r + v.co.z) * math.cos(a)))
    me.update()
    return obj


mid = (SLOT / 2 + 0.003 + half - 0.012) / 2
for i, word in enumerate(WORDS):
    angle = (i - 2) * APART
    for side in (-1, 1):
        t = text(f"w{i}{side}", word, {4: 0.0215, 5: 0.0210, 6: 0.0200, 8: 0.0148}[len(word)], ink, font=FONT if os.path.exists(FONT) else None, depth=0.0)
        fix_normals(t)
        bm = bmesh.new()
        bm.from_mesh(t.data)
        for f in bm.faces:
            if f.normal.z < 0:
                f.normal_flip()
        bm.to_mesh(t.data)
        bm.free()
        marks.append(on_drum(t, angle, side * mid))
for i in range(6):
    angle = (i - 2.5) * APART
    for side in (-1, 1):
        n = 2
        line = from_mesh(f"l{i}{side}", [(-0.031, -0.0007, 0), (0.031, -0.0007, 0), (0.031, 0.0007, 0), (-0.031, 0.0007, 0)], [(0, 1, 2, 3)], ink if i not in (1,) else red)
        marks.append(on_drum(line, angle, side * mid))
column += marks

# ---------- The dial on the pilot's side: bow to the right, as they see it ----------
FACE, WORDS_AT = half + 0.0036, 0.0845


def on_dial(obj, angle, r, lift=0.0004):
    """Lays a flat thing (x along the rim, y outwards) onto the dial at this angle from the top, bent with the rim."""
    for v in obj.data.vertices:
        a = math.radians(angle) + v.co.x / r
        out = r + v.co.y
        v.co = Vector((FACE + lift + v.co.z, out * math.sin(a), out * math.cos(a)))
    obj.data.update()
    return obj


def ring(name, r0, r1, a0, a1, steps, mat, x):
    verts, faces = [], []
    for k in range(steps + 1):
        a = math.radians(a0 + (a1 - a0) * k / steps)
        verts += [(x, r0 * math.sin(a), r0 * math.cos(a)), (x, r1 * math.sin(a), r1 * math.cos(a))]
    faces = [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(steps)]
    o = from_mesh(name, verts, faces, mat)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    for f in bm.faces:
        f.normal_update()
        if f.normal.x < 0:
            f.normal_flip()
    bm.to_mesh(o.data)
    bm.free()
    return o


def face_up(t):
    fix_normals(t)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    for f in bm.faces:
        if f.normal.z < 0:
            f.normal_flip()
    bm.to_mesh(t.data)
    bm.free()
    return t


STEP = APART * GEAR
column.append(ring("dial", 0.0, RIM - 0.0062, 0, 360, 64, enamel, FACE))
column.append(ring("dialring", 0.0585, 0.0597, 0, 360, 64, ink, FACE + 0.0003))
column.append(ring("dialring2", RIM - 0.0085, RIM - 0.0077, 0, 360, 64, ink, FACE + 0.0003))
for i, word in enumerate(WORDS):
    t = face_up(text(f"d{i}", word, {4: 0.0225, 5: 0.0215, 6: 0.0205, 8: 0.0145}[len(word)], ink, font=FONT if os.path.exists(FONT) else None))
    column.append(on_dial(t, (i - 2) * STEP, WORDS_AT - 0.002))
for i in range(6):
    a = (i - 2.5) * STEP
    column.append(on_dial(from_mesh(f"dl{i}", [(-0.0007, -0.0225, 0), (0.0007, -0.0225, 0), (0.0007, 0.0225, 0), (-0.0007, 0.0225, 0)], [(0, 1, 2, 3)], red if i == 1 else ink), a, 0.0815))
for k, (words, size, r) in enumerate([("ENGINE  ORDER", 0.0125, 0.0800), ("ALTERRA  CYCLOPS", 0.0085, 0.0690)]):
    t = face_up(text(f"dn{k}", words, size, ink, font=FONT if os.path.exists(FONT) else None))
    for v in t.data.vertices:  # Along the lower rim, still upright.
        a, out = math.pi - v.co.x / r, r - v.co.y
        v.co = Vector((FACE + 0.0004, out * math.sin(a), out * math.cos(a)))
    t.data.update()
    column.append(t)
for a in (118, 242):
    column.append(cylinder(f"ds{a}", 0.0036, 0.0022, brass, bevel=0.0007, sides=14, segments=1, axis="x", at=(FACE + 0.0011, 0.0800 * math.sin(math.radians(a)), 0.0800 * math.cos(math.radians(a)))))

# A small bell under the drum, on the pilot's side, and a maker's plate on the reader's side.
column.append(lathe("bell", [(0, 0.030), (0.004, 0.030), (0.005, 0.026), (0.016, 0.022), (0.022, 0.014), (0.0245, 0.004), (0.026, 0.0), (0.024, 0.0), (0.020, 0.010), (0, 0.016)], brass, sides=28, axis="x", at=(-half + 0.012 - 0.038, 0.0, -0.128)))
column[-1].data.transform(Matrix.Rotation(math.radians(180), 4, "Z"))
column.append(cylinder("bellpost", 0.004, 0.05, steel, sides=10, axis="x", at=(-half + 0.012 - 0.03, 0, -0.128)))
column.append(box("nameplate", (0.070, 0.0025, 0.026), brass, bevel=0.0009, segments=1, at=(0, -0.0755, -0.118), turn=(-10, 0, 0)))
for k, (words, size, dz) in enumerate([("SPEED ORDERS", 0.0105, 0.005), ("CYCLOPS", 0.0085, -0.0055)]):
    t = text(f"np{k}", words, size, ink, font=FONT if os.path.exists(FONT) else None)
    t.data.transform(Matrix.Translation((0, dz, 0)))
    t.matrix_world = Matrix.Translation((0, -0.0773, -0.118)) @ Matrix.Rotation(math.radians(80), 4, "X")
    column.append(t)

body = join("Column", column)
body.parent = root

# ---------- The pointer on the dial ----------
pointer = empty("Pointer", parent=root)
needle = [(-0.0042, -0.026), (0.0042, -0.026), (0.0030, 0.030), (0.0085, 0.036), (0.0, 0.0572), (-0.0085, 0.036), (-0.0030, 0.030)]
hand = plate("needle", round_profile(needle, [0.002, 0.002, 0.001, 0.0008, 0.0004, 0.0008, 0.001], 2), 0.0016, ink, bevel=0.0004, segments=1)
hand.data.transform(Matrix(((0, 0, 1, FACE + 0.0026), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))))
hub = lathe("hub", [(0.0145, 0.0), (0.0145, 0.0035), (0.0125, 0.0050), (0.0070, 0.0062), (0.0, 0.0066)], brass, sides=28, axis="x", at=(FACE + 0.0004, 0, 0))
hands = join("Needle", [hand, hub])
hands.parent = pointer

# ---------- Lever ----------
lever = empty("Lever", parent=root)
grip = [(0.0085, 0.1490), (0.0135, 0.1492), (0.0158, 0.1512), (0.0163, 0.1545), (0.0150, 0.1600), (0.0153, 0.1700), (0.0166, 0.1880), (0.0174, 0.2080), (0.0172, 0.2280),
        (0.0160, 0.2460), (0.0152, 0.2560), (0.0162, 0.2620), (0.0182, 0.2680), (0.0190, 0.2740), (0.0182, 0.2800), (0.0150, 0.2845), (0.0085, 0.2872)]
arm = [
    sweep("blade", [(0, 0, 0.03), (0, 0, 0.115), (0, 0, 0.138)], round_profile([(-0.0065, -0.012), (0.0065, -0.012), (0.0065, 0.012), (-0.0065, 0.012)], 0.003, 3), brass,
          up=(0, 1, 0), scale=[1.15, 1.0, 0.9]),
    lathe("collar", [(0, 0.1325), (0.0095, 0.1330), (0.0140, 0.1355), (0.0150, 0.1390), (0.0140, 0.1425), (0.0118, 0.1445), (0.0125, 0.1470), (0.0138, 0.1485), (0.0138, 0.1500), (0, 0.1505)], brass, sides=28),
    lathe("grip", grip, red, sides=36, smooth=70),
    lathe("cap", [(0.0088, 0.2862), (0.0092, 0.2880), (0.0078, 0.2896), (0.0040, 0.2906), (0, 0.2908)], brass, sides=20),
    box("pointer", (0.060, 0.0022, 0.0022), red, bevel=0.0006, segments=1, at=(0, 0, RIM + 0.0045)),
]
arm = join("Arm", arm)
arm.parent = lever
arm["texels"] = 1.3

# ---------- The light behind the order that counts: a thin sheet over one field, on both sides of the slot ----------
light = empty("Light", parent=root)
verts, faces = [], []
r = RIM - 0.004 + 0.0004
for a, b in ((SLOT / 2 + 0.0045, half - 0.0105), (-half + 0.0105, -SLOT / 2 - 0.0045)):
    n = 6
    at = len(verts)
    for k in range(n + 1):
        g = math.radians(-APART / 2 + 0.6 + (APART - 1.2) * k / n)
        verts += [(a, r * math.sin(g), r * math.cos(g)), (b, r * math.sin(g), r * math.cos(g))]
    faces += [(at + 2 * k, at + 2 * k + 1, at + 2 * k + 3, at + 2 * k + 2) for k in range(n)]
SHEET = Mat("sheet", (1, 0.75, 0.3), dirt=0, grain=0)
sheet = from_mesh("Sheet", verts, faces, SHEET, smooth=60)
sheet.parent = light
sheet["skipbake"] = 1
dial_light = empty("DialLight", parent=root)
glow = ring("DialSheet", 0.0600, RIM - 0.0088, -STEP / 2 + 0.7, STEP / 2 - 0.7, 12, SHEET, FACE + 0.0002)
glow.parent = dial_light
glow["skipbake"] = 1

if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "lever")
    os.makedirs(folder, exist_ok=True)
    preview(folder, {"all": ((-0.9, -1.5, 0.75), (0, 0, -0.42)), "head": ((-0.36, -0.42, 0.62), (0, 0, 0.04))}, baked=False, name="shape")
else:
    folder = finish("lever", size=2048, samples=96, bigger={"Arm": 1.2}, materials={"sheet": "light"}, objs=[body, arm, hands], apart=[lever, pointer])
    lever.rotation_euler = (math.radians(-APART), 0, 0)
    pointer.rotation_euler = (math.radians(-STEP), 0, 0)
    sheet.hide_render = glow.hide_render = True
    preview(folder, {"all": ((-0.9, -1.5, 0.75), (0, 0, -0.42)), "head": ((-0.36, -0.42, 0.62), (0, 0, 0.04)), "eyes": ((-0.335, -0.3, 0.77), (0.0, 0.1, 0.0)), "pilot": ((0.535, -0.27, 0.72), (0, 0, 0.0)), "side": ((0.6, 0.0, 0.1), (0, 0, 0.0))}, floor=FLOOR)
