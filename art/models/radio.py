"""The ship's radio at the helm: a rugged set in a yoke, like the ones in every small ship's wheelhouse.

The origin is where the yoke and the set turn (RadioSet.At). The reader sits at Blender's -y. Nodes: Yoke turns around the
upright axis, Set in it around x; both follow the reader. Front is the plane on which the words are and which a fingertip
goes through to press; Key* are the keys, which go in along y; Ring* the light around each of them; KnobVolume and KnobTune
turn around y; Lamp is lit while something plays. StandFloor holds it on the beam beside the walkway, StandRail on the
yellow handrail, for whoever steers on a monitor. Places on the front are in millimetres here and in RadioFace.cs: x to the
right, y up, from the middle.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

W, H = 372.0, 290.0
FRONT, PRESS = -0.036, 4.0      # Where the dark front is, and how far before it the words and the fingertips' plane are.
WINDOW = (-116.0, 100.0, -46.0, 126.0)
ROWS, ROW_X, KEY_X, KEY_Y = [58.5, 29.0, -0.5, -30.0], -149.0, 62.0, -94.0
KNOB_X, KNOB_Y = 138.0, -94.0
FLOOR = (-0.055, 0.0, -1.5705)  # The middle of the beam's top from the origin: x, ahead, up.
SMALL = 0.86                    # RadioSet: how large it is on the handrail.
RAIL = (-0.006 / SMALL, -0.085 / SMALL, -0.41 / SMALL)

reset()
FONT = os.path.join(hbkit.CC0, "fonts", "barlowcondensed", "BarlowCondensed-SemiBold.ttf")
SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")
white = Mat("white", (0.62, 0.62, 0.59), rough=0.40, wear=0.35, wear_size=0.0015, wear_color=(0.26, 0.27, 0.28), wear_metal=0.7, dirt=0.5, hammer=0.05)
dark = Mat("dark", (0.030, 0.034, 0.039), rough=0.52, wear=0.25, wear_color=(0.22, 0.23, 0.24), dirt=0.35, hammer=0.22, hammer_size=900)
paint = Mat("paint", (0.055, 0.066, 0.076), rough=0.45, wear=0.5, wear_color=(0.45, 0.46, 0.47), dirt=0.45, hammer=0.08)
orange = Mat("orange", (0.72, 0.165, 0.018), rough=0.48, dirt=0.45)
rubber = Mat("rubber", (0.022, 0.023, 0.025), rough=0.70, grain=0.12, dirt=0.3)
key = Mat("key", (0.50, 0.505, 0.49), rough=0.42, wear=0.3, wear_color=(0.66, 0.66, 0.64), wear_metal=0.0, wear_rough=0.3, dirt=0.45, dirt_size=0.004)
hot = Mat("hot", (0.80, 0.21, 0.02), rough=0.38, wear=0.3, wear_color=(0.9, 0.42, 0.14), wear_metal=0.0, wear_rough=0.3, dirt=0.4, dirt_size=0.004)
steel = Mat("steel", (0.44, 0.45, 0.47), metal=1.0, rough=0.36, grain=0.12, dirt=0.6)
cap = Mat("cap", (0.40, 0.41, 0.43), metal=1.0, rough=0.33, grain=0.10, grain_size=220, dirt=0.5, dirt_size=0.006)
ink = Mat("ink", (0.014, 0.015, 0.017), rough=0.45, dirt=0)
print_ = Mat("print", (0.55, 0.58, 0.58), rough=0.5, dirt=0, glow=(0.030, 0.036, 0.038))
mark = Mat("mark", (0.85, 0.27, 0.03), rough=0.4, dirt=0, glow=(0.30, 0.075, 0.006))
slat = Mat("slat", (0.052, 0.057, 0.063), rough=0.46, dirt=0.45, dirt_size=0.006)
hole = Mat("hole", (0.006, 0.006, 0.007), rough=0.8, dirt=0)
glass = Mat("glass", (0.004, 0.016, 0.022), rough=0.42, grain=0.03, dirt=0)
frame = Mat("frame", (0.020, 0.022, 0.025), rough=0.36, dirt=0.25)


def shine(mat, low, high):
    """Light from behind the glass: strongest in the middle, weaker at the rim. low and high: linear colours."""
    t = mat.t
    at = mat.node("ShaderNodeTexCoord").outputs["Object"]
    parts = mat.node("ShaderNodeSeparateXYZ")
    t.links.new(at, parts.inputs[0])
    x0, x1, y0, y1 = [v / 1000 for v in WINDOW]
    dx = mat.math("DIVIDE", mat.math("ABSOLUTE", mat.math("SUBTRACT", parts.outputs["X"], (x0 + x1) / 2), 0), (x1 - x0) / 2)
    dz = mat.math("DIVIDE", mat.math("ABSOLUTE", mat.math("SUBTRACT", parts.outputs["Z"], (y0 + y1) / 2), 0), (y1 - y0) / 2)
    edge = mat.math("MAXIMUM", dx, dz)
    mat.glow_socket = mat.mix(high, low, mat.ramp(edge, 0.35, 1.0))


for m in (white, dark, paint, orange, rubber, key, hot, steel, cap, ink, print_, mark, slat, hole, frame):
    plain = m.node("ShaderNodeRGB")  # Every surface needs a node for its own light, or the kit bakes how rough it is instead.
    plain.outputs[0].default_value = (*(m.glow or (0, 0, 0)), 1)
    m.glow_socket = plain.outputs[0]
shine(glass, (0.0015, 0.012, 0.017), (0.0035, 0.040, 0.054))


# ---------- Small helpers: everything on the front is given in millimetres ----------

def on(x, y, d=0.0):
    """x to the right, y up, d towards the reader from the dark front."""
    return (x / 1000, FRONT - d / 1000, y / 1000)


UP = (90, 0, 0)


def outline(w, h, r, inset=0.0, steps=5):
    w, h, r = w / 2 - inset, h / 2 - inset, max(r - inset, 0.05)
    out = []
    for cx, cy, a in ((w - r, h - r, 0), (r - w, h - r, 90), (r - w, r - h, 180), (w - r, r - h, 270)):
        out += [(cx + r * math.cos(math.radians(a + 90 * k / steps)), cy + r * math.sin(math.radians(a + 90 * k / steps))) for k in range(steps + 1)]
    return out


def loft(name, w, h, r, levels, mat, x=0.0, y=0.0, first=False, last=True, steps=5, smooth=35):
    """A rounded oblong that grows towards the reader. levels: (d, inset)..., closed at the last and, if wanted, at the first."""
    verts, faces, n = [], [], 4 * (steps + 1)
    for d, inset in levels:
        verts += [((px) / 1000, -d / 1000, (py) / 1000) for px, py in outline(w, h, r, inset, steps)]
    for i in range(len(levels) - 1):
        faces += [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for k in range(n)]
    if first:
        faces.append(tuple(reversed(range(n))))
    if last:
        faces.append(tuple(range((len(levels) - 1) * n, len(levels) * n)))
    return from_mesh(name, verts, faces, mat, at=on(x, y), smooth=smooth)


def flat(name, shape, mat, x, y, d, turn=0.0):
    """A print: a flat outline in millimetres, lying on the front."""
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    return from_mesh(name, [((px * c - py * s) / 1000, 0, (px * s + py * c) / 1000) for px, py in shape], [tuple(range(len(shape)))], mat, at=on(x, y, d))


def bar(w, h):
    return [(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)]


def word(name, words, size, mat, x, y, d, font=FONT, align="CENTER"):
    t = text(name, words, size / 1000, mat, font=font if os.path.exists(font) else None, align=align)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(4 if size > 9 else 14), verts=bm.verts, edges=bm.edges)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(t.data)
    bm.free()
    t.location, t.rotation_euler = on(x, y, d), (math.radians(90), 0, 0)
    return t


def fluted(name, profile, count, deep, mat, sides, **more):
    """A lathe whose rim has flutes. profile: (radius, height, how much of the flutes)."""
    verts, faces = [], []
    for r, h, share in profile:
        for k in range(sides):
            a = 2 * math.pi * k / sides
            wave = 0.5 - 0.5 * math.cos(a * count)
            rr = r - deep * share * wave
            verts.append((rr * math.cos(a), rr * math.sin(a), h))
    for i in range(len(profile) - 1):
        faces += [(i * sides + k, i * sides + (k + 1) % sides, (i + 1) * sides + (k + 1) % sides, (i + 1) * sides + k) for k in range(sides)]
    faces.append(tuple(range((len(profile) - 1) * sides, len(profile) * sides)))
    o = from_mesh(name, verts, faces, mat, **{"smooth": 45, **more})
    fix_normals(o)
    return o


root = empty("Radio")
yoke = empty("Yoke", parent=root)
case = empty("Set", parent=yoke)
front = empty("Front", at=on(0, 0, PRESS), parent=case)

# ---------- The case ----------
shell = [
    loft("shell", W, H, 30, [(-82, 15), (-81.2, 9), (-78, 4), (-73, 1), (-66, 0), (-9, 0), (-7.2, 1.2)], white, first=True, last=False),
    loft("gasket", W, H, 30, [(-9.5, 1.6), (-3.0, 1.6)], rubber, last=False),
]
for k in range(5):
    shell.append(box(f"vent{k}", (0.150, 0.0042, 0.0008), hole, bevel=0.0003, segments=1, at=(0, -0.012 + 0.0095 * k, H / 2000 + 0.0001)))
for s in (-1, 1):
    shell.append(lathe(f"boss{s}", [(0.0255, -0.001), (0.0255, 0.0012), (0.0245, 0.0022), (0, 0.0022)], paint, sides=20, axis="x", at=(s * W / 2000, 0, 0)))
    if s < 0:
        shell[-1].data.transform(Matrix.Scale(-1, 4, (1, 0, 0)))
        shell[-1].data.flip_normals()
for sx in (-1, 1):
    for sy in (-1, 1):
        shell.append(cylinder(f"foot{sx}{sy}", 0.009, 0.006, rubber, bevel=0.0015, sides=12, segments=1, axis="y", at=(sx * 0.13, 0.048, sy * 0.095)))
shell.append(box("type", (0.085, 0.0012, 0.045), steel, bevel=0.0004, segments=1, at=(0, 0.0465, 0.02)))
# A short aerial of rubber at the back.
shell += [
    fluted("nut", [(0.0098, 0, 0), (0.0104, 0.0010, 1), (0.0104, 0.0090, 1), (0.0092, 0.0102, 0), (0.0080, 0.0104, 0)], 9, 0.0010, steel, 27, at=(0.135, 0.022, H / 2000 - 0.0005)),
    lathe("whip", [(0.0084, 0.0095), (0.0084, 0.0120), (0.0076, 0.0140), (0.0070, 0.0380), (0.0058, 0.0420), (0.0046, 0.1200), (0.0058, 0.1230), (0.0060, 0.1290), (0.0044, 0.1330), (0, 0.1340)], rubber, sides=14,
          at=(0.135, 0.022, H / 2000 - 0.0005)),
    lathe("whipband", [(0.0077, 0.0200), (0.0081, 0.0205), (0.0079, 0.0285), (0.0075, 0.0290)], orange, sides=14, at=(0.135, 0.022, H / 2000 - 0.0005)),
]
shell = join("Shell", shell)
shell.parent = case
shell["texels"] = 0.42

face = [
    loft("rim", W, H, 30, [(-3.4, 0), (6.0, 0), (8.2, 0.9), (9.0, 2.8), (9.0, 7.6), (8.0, 9.4), (-1.0, 10.0)], white, last=False),
    loft("panel", W, H, 30, [(-0.8, 9.6), (0, 9.6)], dark),
]
# Orange rubber over the four corners.
hw, hh, r = W / 2, H / 2, 30.0
for i, (cx, cy) in enumerate(((hw - r, hh - r), (r - hw, hh - r), (r - hw, r - hh), (hw - r, r - hh))):
    a0 = 90 * i
    ways = [(cx + r * math.cos(math.radians(a0 + 90 * k / 6)), cy + r * math.sin(math.radians(a0 + 90 * k / 6))) for k in range(7)]
    t0, t1 = math.radians(a0 + 90), math.radians(a0 + 180)
    ways = [(ways[0][0] - 9 * math.cos(t0), ways[0][1] - 9 * math.sin(t0))] + ways + [(ways[-1][0] + 9 * math.cos(t1), ways[-1][1] + 9 * math.sin(t1))]
    section = [(0.2, -16), (2.2, -15), (2.6, -12), (2.6, 6.8), (1.4, 9.4), (-1.6, 10.6), (-6.6, 10.6), (-7.8, 9.6), (-7.8, 8.4), (-2.4, 8.4), (-0.6, 6.0)]
    face.append(sweep(f"guard{i}", [on(px, py) for px, py in ways], [(p / 1000, q / 1000) for p, q in section], orange, up=(0, -1, 0), smooth=40))
for sx in (-1, 1):
    for sy in (-1, 1):
        x, y = sx * 169.5, sy * 128.5
        face.append(lathe(f"screw{sx}{sy}", [(0.0030, 0), (0.0030, 0.0008), (0.0024, 0.0013), (0, 0.0013)], steel, sides=14, at=on(x, y), turn=UP))
        face.append(flat(f"slot{sx}{sy}", bar(4.0, 0.8), hole, x, y, 1.45, turn=25 * sx + 40 * sy))

# ---------- The window ----------
x0, x1, y0, y1 = WINDOW
mx, my, ww, wh = (x0 + x1) / 2, (y0 + y1) / 2, x1 - x0, y1 - y0
face += [
    loft("frame", ww + 9, wh + 9, 9, [(-0.5, 0), (3.6, 0), (4.4, 0.8), (4.4, 3.4), (3.4, 4.5), (0.0, 4.7)], frame, mx, my, last=False),
    loft("glass", ww + 9, wh + 9, 9, [(1.6, 4.2), (2.4, 4.2)], glass, mx, my),
]
# The scale along the top of it: one long line in each tenth. The needle is drawn by the game (RadioFace.Scale).
for k in range(41):
    tall = 6.0 if k % 10 == 0 else 4.2 if k % 5 == 0 else 2.4
    face.append(flat(f"tick{k}", bar(0.7, tall), print_, x0 + 9 + (ww - 18) * k / 40, y1 - 5.0 - tall / 2, 2.65))

# ---------- The loudspeaker ----------
gx, gw = 140.0, 58.0
face += [
    loft("mouth", gw, wh + 9, 9, [(-0.5, 0), (1.6, 0), (2.4, 0.8), (2.4, 2.4), (1.6, 3.2), (-0.4, 3.4)], frame, gx, my, last=False),
    loft("throat", gw, wh + 9, 9, [(0.1, 3.0), (0.2, 3.0)], hole, gx, my),
]
count = 17
for k in range(count):
    y = my + (k - (count - 1) / 2) * 10.0
    wide = gw - 6.4 - (9 if k in (0, count - 1) else 0)
    # Slanted, with a round upper edge. The ends are under the frame.
    section = [(-2.6, -0.2), (-2.6, 0.6), (1.6, 2.0), (2.5, 1.7), (2.9, 0.9), (2.9, -0.2)]
    face.append(sweep(f"slat{k}", [on(gx - wide / 2, y), on(gx + wide / 2, y)], [(-q / 1000, d / 1000) for q, d in section], slat, up=(0, -1, 0), caps=False, smooth=60))
face.append(sweep("spine", [on(gx, my - wh / 2), on(gx, my + wh / 2)], [(-0.002, 0.0), (-0.0016, 0.0014), (0.0016, 0.0014), (0.002, 0.0)], slat, up=(0, -1, 0), caps=False))

# ---------- Prints ----------
for side, words in ((-1, "VOLUME"), (1, "TUNE")):
    face.append(word(words.lower(), words, 8.4, print_, side * KNOB_X, KNOB_Y + 38.0, 0.35, SIGN))
RING = 30.0
for k in range(11):  # The volume's scale.
    a = math.radians(225 - 27 * k)
    long = 5.0 if k in (0, 5, 10) else 3.4
    rr = RING + 1.0
    face.append(flat(f"vol{k}", bar(0.9 if long < 5 else 1.2, long), print_ if k < 9 else mark, -KNOB_X + rr * math.cos(a), KNOB_Y + rr * math.sin(a), 0.35, turn=math.degrees(a) - 90))
for sign, a in (("-", 243), ("+", 297)):
    x, y = -KNOB_X + 31.0 * math.cos(math.radians(a)), KNOB_Y + 31.0 * math.sin(math.radians(a))
    face.append(flat("sign" + sign, bar(4.4, 1.0), print_, x, y, 0.35))
    if sign == "+":
        face.append(flat("sign+2", bar(1.0, 4.4), print_, x, y, 0.36))
for k in range(30):  # The other one turns without an end.
    a = math.radians(12 * k)
    long = 3.6 if k % 5 == 0 else 1.8
    face.append(flat(f"tune{k}", bar(0.7, long), print_, KNOB_X + (RING + 0.4) * math.cos(a), KNOB_Y + (RING + 0.4) * math.sin(a), 0.35, turn=math.degrees(a) - 90))
face.append(word("maker", "ALTERRA   MARINE RADIO   MR-2", 6.6, print_, 0, -126.5, 0.35, SIGN))
face.append(word("air", "ON AIR", 8.0, print_, 5.0, -58.5, 0.35, SIGN, align="LEFT"))
face.append(lathe("socket", [(0.0052, 0), (0.0052, 0.0016), (0.0044, 0.0022), (0.0036, 0.0016), (0.0036, 0.0004), (0, 0.0002)], steel, sides=20, at=on(-3.0, -58.5), turn=UP))
face.append(lathe("lens", [(0.0034, 0.0004), (0.0030, 0.0020), (0.0016, 0.0028), (0, 0.0030)], glass, sides=16, at=on(-3.0, -58.5), turn=UP))
face = join("Face", face)
face.parent = case
face["texels"] = 1.25

lamp = lathe("Lamp", [(0.0037, 0.0006), (0.0033, 0.0023), (0.0018, 0.0032), (0, 0.0034)], Mat("lamp", (0.3, 1.0, 0.4), dirt=0, grain=0), sides=16, at=on(-3.0, -58.5), turn=UP, parent=case)
lamp["skipbake"] = 1

# ---------- Keys, each with a light around it ----------
LIGHT = Mat("ring", (0.3, 0.9, 1.0), dirt=0, grain=0)
moving = [face, shell]


def make_key(name, x, y, w, h, mat, prints):
    parts = [loft("k", w, h, 5.5, [(-4.5, 0), (5.8, 0), (7.3, 0.6), (8.0, 1.9), (7.5, 5.4)], mat, steps=3, smooth=50)]
    parts += prints
    k = join("Key" + name, parts)
    home = on(x, y)
    k.data.transform(Matrix.Translation((0, -FRONT, 0)))
    k.location = home
    k.parent = case
    k["texels"] = 1.5
    ring = loft("Ring" + name, w, h, 5.5, [(0.45, -2.6), (0.45, -0.7)], LIGHT, x, y, last=False, steps=3)
    ring.parent = case
    ring["skipbake"] = 1
    moving.append(k)
    return k


TOP = 7.75
for i, y in enumerate(ROWS):
    tri = flat("t", [(-3.6, -4.2), (4.2, 0), (-3.6, 4.2)], ink, 4.0, 0, TOP)
    dash = flat("d", bar(12, 1.5), ink, -7.5, 0, TOP)
    make_key(f"Row{i}", ROW_X, y, 42, 24.5, key, [tri, dash])


def label(words, y=-10.0):
    return word("w", words, 11.5, ink, 0, y, TOP, SIGN)


make_key("Play", -KEY_X, KEY_Y, 54, 42, hot, [flat("p", [(-4.6, -5.6), (5.2, 0), (-4.6, 5.6)], ink, -8.0, 6.4, TOP), flat("s", bar(9.2, 9.2), ink, 8.4, 6.4, TOP), label("PLAY / STOP")])
make_key("Next", 0, KEY_Y, 54, 42, key, [flat("p", [(-4.6, -5.6), (4.4, 0), (-4.6, 5.6)], ink, -4.6, 6.4, TOP), flat("p2", [(-4.6, -5.6), (4.4, 0), (-4.6, 5.6)], ink, 4.4, 6.4, TOP),
                                       flat("b", bar(2.0, 11.2), ink, 10.4, 6.4, TOP), label("NEXT")])
make_key("More", KEY_X, KEY_Y, 54, 42, key, [flat(f"l{k}", bar(17, 1.9), ink, 0, 10.6 - 4.3 * k, TOP) for k in range(3)] + [label("MORE")])

# ---------- Knobs ----------
def make_knob(name, x):
    parts = [
        lathe("skirt", [(0.0262, -0.001), (0.0262, 0.0022), (0.0250, 0.0036), (0.0232, 0.0042), (0.0220, 0.0060)], rubber, sides=30),
        fluted("grip", [(0.0222, 0.0050, 0.0), (0.0230, 0.0072, 1.0), (0.0222, 0.0200, 1.0), (0.0212, 0.0228, 0.7), (0.0196, 0.0244, 0.0), (0.0184, 0.0246, 0.0)], 16, 0.0018, rubber, 48),
    ]
    top = lathe("top", [(0.0186, 0.0236), (0.0186, 0.0252), (0.0180, 0.0258), (0.0168, 0.0258), (0.0162, 0.0254), (0, 0.0254)], cap, sides=30)
    if name == "Tune":  # A hollow for the tip of a finger.
        ball = sphere("ball", 0.0125, cap, sides=20, rings=16, at=(0, 0.0092, 0.0254 + 0.0098))
        boolean(top, ball)
        parts += [top, box("line", (0.0016, 0.0050, 0.0004), mark, at=(0, 0.0208, 0.0236), turn=(-20, 0, 0))]
    else:
        parts += [top, box("line", (0.0020, 0.0110, 0.0008), mark, bevel=0.0002, segments=1, at=(0, 0.0104, 0.0256)),
                  box("line2", (0.0020, 0.0008, 0.0130), mark, bevel=0.0002, segments=1, at=(0, 0.0223, 0.0145), turn=(3.6, 0, 0))]
    k = join("Knob" + name, parts)
    k.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))  # The pointer to the top, the cap to the reader.
    k.location = on(x, KNOB_Y)
    k.parent = case
    k["texels"] = 1.4
    moving.append(k)


make_knob("Volume", -KNOB_X)
make_knob("Tune", KNOB_X)

# ---------- The yoke ----------
side, low = W / 2000 + 0.0062, -0.1655
strip = [(-0.0026, -0.0175), (0.0026, -0.0175), (0.0026, 0.0175), (-0.0026, 0.0175)]
strip = round_profile(strip, 0.0012, 1)
path = [(-side, 0, 0.010), (-side, 0, low + 0.022)] + [(-side + 0.022 * (1 - math.cos(a)), 0, low + 0.022 * (1 - math.sin(a))) for a in [math.pi / 2 * k / 5 for k in range(1, 6)]]
path += [(-x, y, z) for x, y, z in reversed(path)]
holder = [sweep("strap", path, strip, white, up=(0, -1, 0), smooth=35)]
for s in (-1, 1):
    m = Matrix.Scale(s, 4, (1, 0, 0))
    ear = lathe("ear", [(0, -0.0026), (0.0195, -0.0026), (0.0205, -0.0016), (0.0205, 0.0016), (0.0195, 0.0026), (0.0100, 0.0026), (0.0100, 0.0050), (0, 0.0050)], white, sides=20, axis="x", at=(s * side, 0, 0.004))
    grip = fluted("screw", [(0.0125, 0.0045, 0), (0.0160, 0.0052, 1), (0.0172, 0.0075, 1), (0.0172, 0.0160, 1), (0.0158, 0.0185, 1), (0.0120, 0.0195, 0)], 7, 0.0030, rubber, 28)
    ringed = lathe("ringed", [(0.0126, 0.0192), (0.0126, 0.0200), (0.0116, 0.0204), (0.0098, 0.0204), (0.0092, 0.0198), (0, 0.0198)], orange, sides=16)
    turn = Matrix.Rotation(math.radians(90), 4, "Y")
    for o in (grip, ringed):
        o.data.transform(turn)
        o.location = (s * side, 0, 0.0)
    ear.location = (s * side, 0, 0.0)
    for o in (ear, grip, ringed):
        if s < 0:
            o.data.transform(m)
            o.data.flip_normals()
        holder.append(o)
holder += [
    box("pad", (0.110, 0.046, 0.0075), paint, bevel=0.0022, segments=2, at=(0, 0, low - 0.0045)),
    lathe("swivel", [(0.0235, low - 0.0265), (0.0262, low - 0.0250), (0.0262, low - 0.0130), (0.0240, low - 0.0105), (0.0240, low - 0.0070)], paint, sides=24),
    lathe("swivelring", [(0.0264, low - 0.0215), (0.0270, low - 0.0210), (0.0270, low - 0.0170), (0.0264, low - 0.0165)], orange, sides=24),
]
for sx in (-1, 1):
    holder.append(cylinder(f"padbolt{sx}", 0.0055, 0.0040, steel, bevel=0.0009, sides=6, segments=1, smooth=30, at=(sx * 0.041, 0, low + 0.0040), turn=(0, 0, 14 * sx)))
holder = join("Holder", holder)
holder.parent = yoke
holder["texels"] = 0.55

# ---------- What it stands on ----------
top = low - 0.0265


def post(name, path, thick, band, extra):
    n = len(path) - 1
    parts = [sweep("tube", path, [(thick * math.cos(2 * math.pi * k / 14), thick * math.sin(2 * math.pi * k / 14)) for k in range(14)], white, up=(0, 1, 0), smooth=70),
             lathe("collar", [(thick - 0.001, top - 0.030), (0.0225, top - 0.028), (0.0245, top - 0.024), (0.0245, top - 0.004), (0.0225, top - 0.001), (0.0100, top - 0.0005), (0.0100, top + 0.002)], paint, sides=22)]
    at, along = band
    parts.append(sweep("band", [Vector(at) + Vector(along) * d for d in (0.0, 0.0008, 0.0372, 0.038)], [((thick + 0.0014) * math.cos(2 * math.pi * k / 14), (thick + 0.0014) * math.sin(2 * math.pi * k / 14)) for k in range(14)], orange,
                       up=(0, 1, 0), scale=[0.95, 1, 1, 0.95], smooth=50))
    o = join(name, parts + extra)
    o.parent = root
    return o


fx, fy, fz = FLOOR
# The beam's upper side, across the ship, with the plate that grips it.
beam = [(-0.0630, -0.074), (-0.0630, 0.0095), (0.0060, -0.0010), (0.0600, -0.0265), (0.0690, -0.0440), (0.0690, -0.0740)]
outer = [(x + (0.0085 if x > 0.02 else -0.0085 if x < -0.02 else 0.0006), z + (0.0090 if -0.07 < x < 0.065 and z > -0.03 else 0.0)) for x, z in beam]
saddle = plate("saddle", outer + list(reversed(beam)), 0.124, paint, bevel=0.0022, segments=1)
saddle.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
saddle.location = (fx, fy + 0.062, fz)
floor_path = [(fx, 0, fz + 0.004)] + smooth_path([(fx, 0, fz + 0.99), (fx, 0, fz + 1.10), (fx * 0.86, 0, fz + 1.165), (fx * 0.42, 0, fz + 1.235), (fx * 0.06, 0, fz + 1.300), (0, 0, fz + 1.335)], 3) + [(0, 0, top - 0.004)]
extra = [saddle,
         lathe("flange", [(0.0440, -0.012), (0.0440, 0.0125), (0.0425, 0.0145), (0.0310, 0.0160), (0.0270, 0.0190), (0.0240, 0.0290), (0.0215, 0.0480), (0.0185, 0.0500)], paint, sides=18, at=(fx, fy, fz))]
for k, (x, y) in enumerate([(-0.047, -0.046), (-0.047, 0.046), (0.040, -0.046), (0.040, 0.046)]):
    extra.append(cylinder(f"b{k}", 0.0070, 0.0065, steel, bevel=0.0012, sides=6, segments=1, smooth=30, at=(fx + x, fy + y, fz + (0.0200 if x < 0 else -0.0050)), turn=(0, 0 if x < 0 else 25, 17 * k)))
stand = post("StandFloor", floor_path, 0.0185, ((fx, 0, fz + 0.62), (0, 0, 1)), extra)
stand["texels"] = 0.30

rx, ry, rz = RAIL
rail_path = [(rx, ry, rz + 0.030)] + smooth_path([(rx, ry, rz + 0.075), (rx * 0.9, ry * 0.88, rz + 0.110), (rx * 0.5, ry * 0.45, rz + 0.165), (0, ry * 0.06, rz + 0.215), (0, 0, rz + 0.240)], 3) + [(0, 0, top - 0.004)]
clamp = [lathe("sleeve", [(0.0388, -0.024), (0.0445, -0.024), (0.0470, -0.0215), (0.0470, 0.0215), (0.0445, 0.024), (0.0388, 0.024)], paint, sides=28, axis="y", closed=True, at=(rx, ry, rz)),
         lathe("neckring", [(0.0300, 0.040), (0.0300, 0.050), (0.0270, 0.056), (0.0200, 0.060)], paint, sides=28, at=(rx, ry, rz))]
for s in (-1, 1):
    clamp.append(box(f"lug{s}", (0.020, 0.040, 0.0075), paint, bevel=0.002, segments=1, at=(rx + 0.0545, ry, rz + s * 0.0062)))
clamp.append(cylinder("lugbolt", 0.0055, 0.032, steel, bevel=0.001, sides=6, segments=1, smooth=30, at=(rx + 0.0565, ry, rz)))
rail = post("StandRail", rail_path, 0.0185, ((0, 0, rz + 0.250), (0, 0, 1)), clamp)
rail["texels"] = 0.30

baked = moving + [holder, stand, rail]
if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "radio")
    os.makedirs(folder, exist_ok=True)
    rail.hide_render = lamp.hide_render = True
    for o in bpy.data.objects:
        if o.name.startswith("Ring") and o.name != "RingNext":
            o.hide_render = True
    print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
    preview(folder, {"front": ((0.0, -0.78, 0.06), (0, 0, -0.01)), "slant": ((0.42, -0.50, 0.28), (0, 0, -0.03)), "foot": ((0.6, -0.9, -0.9), (0, 0, -0.95))}, baked=False, name="shape")
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "radio-shape.blend"), compress=True)
else:
    for o in bpy.data.objects:
        if o.name.startswith("Ring"):
            o.hide_render = True
    folder = finish("radio", size=2048, samples=96, glow=True, materials={"ring": "ring", "lamp": "lamp"}, objs=baked, apart=[holder, rail, stand])
