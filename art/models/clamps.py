"""One arm of the clamps that hold a parked vehicle under the Cyclops's wing.

The game puts the parts together (HullClamps.cs), so every part has its own origin and all of them lie at 0 here. Axes of
the vehicle: x to its right, y to its nose, z up. Mount: on the hull, outwards is down. Tube1 to 3: slide out of each
other, their lower end is the origin. BeamMoth and BeamSuit: above the roof, the middle of the beam is the origin; the ball
at the end of the mast is BALL above it. JawMoth and JawSuit: hang from the end of the beam, for the right side (the left
one is turned round). Pad: turns on a ball at the end of a jaw, the rubber faces -x. RamBody and RamRod: the ram that
closes a jaw, from its pin on the beam towards +x, and from its pin on the jaw towards -x.

Every part has a simpler one, "Far" and its name, for whoever is further off than HullClamps shows the fine ones: the same
outline and paint, no bolts, no bevels, and dark fields where the holes are.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

# As in HullClamps.cs.
HALF = {"Moth": 1.06, "Suit": 1.38}      # From the middle of the beam to the hinge of a jaw.
LONG = {"Moth": 0.848, "Suit": 1.264}    # From there to the ball of the pad.
BALL, HORN, FACE = 0.17, 0.17, 0.095     # Ball over the beam, the ram's pin over the hinge, and the rubber before its ball.
PIN = (-0.52, 0.115)                     # The ram's other pin, from the hinge.
TUBE = 0.72

reset()
SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")
white = Mat("white", (0.60, 0.60, 0.57), rough=0.42, wear=0.6, wear_size=0.005, wear_color=(0.26, 0.27, 0.28), wear_metal=0.8, dirt=0.6, dirt_size=0.05)
orange = Mat("orange", (0.74, 0.20, 0.016), rough=0.44, wear=0.7, wear_size=0.005, wear_color=(0.24, 0.24, 0.25), wear_metal=0.9, dirt=0.6, dirt_size=0.05)
paint = Mat("paint", (0.060, 0.070, 0.080), rough=0.45, wear=0.6, wear_size=0.005, wear_color=(0.40, 0.41, 0.42), dirt=0.5, dirt_size=0.05, hammer=0.06)
steel = Mat("steel", (0.42, 0.43, 0.45), metal=1.0, rough=0.38, grain=0.15, dirt=0.7, dirt_size=0.03)
chrome = Mat("chrome", (0.56, 0.57, 0.59), metal=1.0, rough=0.20, grain=0.10, grain_size=30, dirt=0.4, dirt_size=0.02)
rubber = Mat("rubber", (0.020, 0.021, 0.023), rough=0.74, grain=0.14, dirt=0.3)
hole = Mat("hole", (0.008, 0.008, 0.009), rough=0.8, dirt=0)
ink = Mat("ink", (0.02, 0.022, 0.025), rough=0.6, dirt=0)


def upright(o, y=0.0):
    """A plate that was drawn lying down, as (x, up), now stands and lies in the middle of y."""
    o.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
    ys = [v.co.y for v in o.data.vertices]
    o.data.transform(Matrix.Translation((0, y - (min(ys) + max(ys)) / 2, 0)))
    return o


def disc(x, z, r, count=16, start=0.0, sweep_=360.0):
    return [(x + r * math.cos(math.radians(start + sweep_ * k / count)), z + r * math.sin(math.radians(start + sweep_ * k / count))) for k in range(count if sweep_ == 360 else count + 1)]


def slot(x0, x1, z, r, count=6):
    return disc(x1, z, r, count, -90, 180) + disc(x0, z, r, count, 90, 180)


def bolt(name, r, h, at, axis="y"):
    return cylinder(name, r, h, steel, bevel=r * 0.16 if r > 0.02 else 0.0, sides=6, segments=1, smooth=30, axis=axis, at=at)


def words(size, at, turn):
    """Letters with as few corners as they need from two metres away."""
    w = text("words", "KEEP CLEAR", size, ink, font=SIGN, align="CENTER")
    bm = bmesh.new()
    bm.from_mesh(w.data)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(20), verts=bm.verts, edges=bm.edges)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(w.data)
    bm.free()
    w.rotation_euler, w.location = turn, at
    return w


# ---------- On the hull ----------
base = [
    plate("flange", round_profile([(-0.24, -0.185), (0.24, -0.185), (0.24, 0.185), (-0.24, 0.185)], 0.07, 3), 0.150, paint, bevel=0.010, segments=1),
    lathe("collar", [(0.176, 0.030), (0.182, 0.058), (0.172, 0.068), (0.150, 0.066)], orange, sides=24),
    lathe("boot", [(0.157, 0.030), (0.155, 0.066), (0.139, 0.108), (0.104, 0.142), (0.100, 0.150), (0.088, 0.150)], rubber, sides=24),
]
zs = [v.co.z for v in base[0].data.vertices]
base[0].data.transform(Matrix.Translation((0, 0, 0.034 - max(zs))))
for k, (x, y) in enumerate([(-0.195, -0.14), (-0.195, 0.14), (0.195, -0.14), (0.195, 0.14), (-0.205, 0), (0.205, 0)]):
    base.append(cylinder(f"bolt{k}", 0.016, 0.018, steel, bevel=0.003, sides=6, segments=1, smooth=30, at=(x, y, 0.043), turn=(0, 0, 13 * k)))
mount = join("Mount", base)
mount.data.transform(Matrix.Rotation(math.radians(180), 4, "X"))  # Outwards is down.
mount["texels"] = 0.9

# ---------- The mast ----------
def tube(name, r, mat, gland):
    parts = [lathe("t", [(r, TUBE), (r, 0.052)], mat, sides=20),
             lathe("g", [(r - 0.001, 0.058), (r + 0.009, 0.050), (r + 0.010, 0.012), (r + 0.004, 0.001), (r - 0.017, 0.0), (r - 0.019, 0.010)], gland, sides=20)]
    if name != "Tube3":
        parts.append(lathe("wiper", [(r - 0.004, 0.0005), (r - 0.009, -0.007), (r - 0.021, -0.004)], rubber, sides=20))
    return join(name, parts)


tubes = [tube("Tube1", 0.094, white, orange), tube("Tube2", 0.073, chrome, paint), tube("Tube3", 0.052, chrome, paint)]
for t in tubes:
    t["texels"] = 0.45

# ---------- The beam ----------
def beam(kind):
    half = HALF[kind]
    a, b = half - 0.45, half - 0.20                    # Where it begins to narrow, and where it ends.
    top = [(-b, 0.030), (-a, 0.075), (-0.20, 0.075), (-0.15, 0.090), (0.15, 0.090), (0.20, 0.075), (a, 0.075), (b, 0.030)]
    low = [(b, -0.050), (a, -0.075), (-a, -0.075), (-b, -0.050)]
    outline = list(reversed(top + low))
    r = 0.034
    holes = []
    x0, x1 = 0.36, a - 0.03
    n = 1 if kind == "Moth" else 2
    step = (x1 - x0 + 0.07) / n
    for k in range(n):
        p, q = x0 + k * step, x0 + (k + 1) * step - 0.07
        for s in (-1, 1):
            u, v = sorted((s * p, s * q))
            holes.append(slot(count=4, x0=u + r if v - u > 2 * r else (u + v) / 2, x1=v - r if v - u > 2 * r else (u + v) / 2 + 0.001, z=-0.002, r=r))
    parts = [upright(plate("girder", outline, 0.150, white, bevel=0.009, segments=1, holes=holes))]
    web = upright(plate("web", [(-a, -0.05), (a, -0.05), (a, 0.05), (-a, 0.05)], 0.030, paint, bevel=0.001, segments=1))
    parts.append(web)                                  # Seen through the holes.
    for s in (-1, 1):
        ear = round_profile([(s * (b - 0.07), -0.047), (s * (half - 0.02), -0.052), (s * (half + 0.052), -0.02), (s * (half + 0.052), 0.02), (s * (half - 0.02), 0.052), (s * (b - 0.07), 0.028)][::s], 0.018, 2)
        for y in (-0.082, 0.082):
            parts.append(upright(plate(f"ear{s}{y}", ear, 0.020, paint, bevel=0.003, segments=1), y))
        for y in (-0.098, 0.098):
            parts.append(bolt(f"nut{s}{y}", 0.036, 0.016, (s * half, y, 0)))
            parts.append(bolt(f"rivet{s}{y}", 0.014, 0.012, (s * (b - 0.035), y * 0.96, -0.008)))
        for y in (-0.047, 0.047):                      # What the ram is pinned to.
            lug = round_profile([(s * (half + PIN[0] - 0.055), 0.066), (s * (half + PIN[0] + 0.055), 0.066), (s * (half + PIN[0] + 0.024), 0.140), (s * (half + PIN[0] - 0.024), 0.140)][::s], 0.014, 1)
            parts.append(upright(plate(f"lug{s}{y}", lug, 0.014, paint), y))
        parts.append(cylinder(f"lugpin{s}", 0.013, 0.122, steel, sides=6, axis="y", at=(s * (half + PIN[0]), 0, PIN[1])))
    parts += [
        lathe("cup", [(0.070, 0.080), (0.145, 0.080), (0.150, 0.086), (0.150, 0.112), (0.128, 0.128), (0.122, 0.192), (0.100, 0.197)], paint, sides=20),
        lathe("cupring", [(0.1275, 0.140), (0.1310, 0.143), (0.1290, 0.170), (0.1245, 0.173)], orange, sides=20),
        lathe("ball", [(0.104 * math.cos(a), BALL + 0.104 * math.sin(a)) for a in (0.2, 0.55, 0.9, 1.25, math.pi / 2)], chrome, sides=20),
    ]
    for s in (-1, 1):
        parts.append(words(0.066, (0, s * 0.0757, -0.026), (math.radians(90), 0, 0 if s < 0 else math.pi)))
        for x in (-0.262, 0.262):
            parts.append(lathe(f"lens{s}{x}", [(0.036, 0.0), (0.034, 0.012), (0.027, 0.008), (0.0, 0.008)], steel, sides=10, at=(x, s * 0.0745, 0), turn=(90 if s < 0 else -90, 0, 0)))
    if "parts" in ARGS:
        print("HB parts", kind, sorted(((sum(len(p.vertices) - 2 for p in q.data.polygons), q.name) for q in parts), reverse=True)[:14])
    o = join("Beam" + kind, parts)
    o["texels"] = 0.8
    return o


beams = [beam("Moth"), beam("Suit")]

# ---------- The jaws ----------
def jaw(kind):
    long = LONG[kind]
    # Up from the hinge, how far out the middle of it is, half as wide.
    line = [(HORN + 0.030, 0.0, 0.012), (HORN + 0.018, 0.0, 0.028), (HORN, 0.0, 0.034), (0.09, 0.006, 0.044), (0.0, 0.012, 0.068), (-0.12, 0.034, 0.074), (-0.30 * long - 0.05, 0.058, 0.066),
            (-0.62 * long, 0.058, 0.054), (-0.84 * long, 0.034, 0.045), (-long, 0.0, 0.042), (-long - 0.030, -0.001, 0.029), (-long - 0.041, -0.001, 0.010)]
    outline = [(x + w, z) for z, x, w in reversed(line)] + [(x - w, z) for z, x, w in line]
    holes = []
    n = 3 if kind == "Moth" else 4
    for k in range(n):
        t = 0.20 + 0.52 * k / (n - 1)
        z = -t * long - 0.02
        x = 0.056 if 0.2 < t < 0.70 else 0.046
        rr = 0.034 - 0.010 * t
        tall = 0.045 if kind == "Moth" else 0.060
        holes.append([(p, q) for p, q in disc(x, z + tall / 2, rr, 3, 0, 180) + disc(x, z - tall / 2, rr, 3, 180, 180)])
    parts = []
    for y in (-0.050, 0.050):
        parts.append(upright(plate(f"cheek{y}", outline, 0.018, orange, bevel=0.003, segments=1, holes=holes), y))
        parts.append(cylinder(f"eye{y}", 0.026, 0.012, steel, sides=10, axis="y", at=(0, y * 1.24, -long)))
        parts.append(cylinder(f"horn{y}", 0.021, 0.012, steel, sides=8, axis="y", at=(0, y * 1.24, HORN)))
    for k, (t, x) in enumerate([(0.10, 0.034), (0.33, 0.060), (0.585, 0.058), (0.82, 0.036)]):
        parts.append(cylinder(f"spacer{k}", 0.017, 0.090, paint, sides=6, axis="y", at=(x, 0, -t * long)))
    parts += [cylinder("tube", 0.038, 0.096, paint, sides=10, axis="y"),
              cylinder("hornpin", 0.013, 0.100, steel, sides=6, axis="y", at=(0, 0, HORN)),
              cylinder("ballpin", 0.014, 0.100, steel, sides=6, axis="y", at=(0, 0, -long))]
    o = join("Jaw" + kind, parts)
    o["texels"] = 0.9
    return o


jaws = [jaw("Moth"), jaw("Suit")]

# ---------- The pad ----------
ribs = [(0.0, -FACE + 0.006), (0.020, -FACE + 0.006), (0.024, -FACE)]
for r in (0.062, 0.110):
    ribs += [(r - 0.006, -FACE), (r - 0.003, -FACE + 0.009), (r + 0.003, -FACE + 0.009), (r + 0.006, -FACE)] if r < 0.1 else [(r - 0.002, -FACE), (r + 0.007, -FACE + 0.004), (r + 0.011, -FACE + 0.013), (r + 0.011, -FACE + 0.026), (r + 0.004, -FACE + 0.031)]
pad = [
    lathe("rubber", [(r, x) for r, x in ribs], rubber, sides=20, axis="x"),
    lathe("back", [(0.116, -FACE + 0.030), (0.110, -FACE + 0.041), (0.048, -FACE + 0.049), (0.034, -0.020), (0.018, -0.020)], paint, sides=20, axis="x"),
    sphere("ball", 0.034, chrome, sides=8, rings=5),
]
for o in pad[:2]:
    look_out(o)
for k in range(3):
    t = math.radians(120 * k + 90)
    pad.append(cylinder(f"b{k}", 0.012, 0.012, steel, sides=6, segments=1, smooth=30, axis="x", at=(-FACE + 0.045, 0.086 * math.cos(t), 0.086 * math.sin(t))))
pad = join("Pad", pad)
pad["texels"] = 1.1

# ---------- The ram ----------
body = join("RamBody", [
    lathe("barrel", [(0.0, 0.026), (0.030, 0.030), (0.032, 0.280), (0.036, 0.284), (0.035, 0.324), (0.016, 0.328)], white, sides=12, axis="x"),
    lathe("band", [(0.0310, 0.060), (0.0335, 0.061), (0.0335, 0.083), (0.0310, 0.084)], orange, sides=12, axis="x"),
    cylinder("eye", 0.027, 0.056, paint, sides=10, axis="y"),
    cylinder("hose", 0.010, 0.030, steel, sides=6, at=(0.295, 0, 0.046)),
])
body["texels"] = 0.9
rod = join("RamRod", [
    lathe("rod", [(0.0155, -0.300), (0.0155, -0.040), (0.021, -0.034), (0.021, -0.020)], chrome, sides=8, axis="x"),
    cylinder("eye", 0.025, 0.056, paint, sides=10, axis="y"),
])
fix_normals(rod)
rod["texels"] = 0.9

# ---------- The lamps ----------
def lamp(name, mat):
    parts = [lathe("l", [(0.0265, 0.006), (0.0225, 0.019), (0, 0.0255)], mat, sides=10, at=(x, s * 0.0745, 0), turn=(90 if s < 0 else -90, 0, 0)) for s in (-1, 1) for x in (-0.262, 0.262)]
    o = join(name, parts)
    o["skipbake"] = 1
    return o


lamps = [lamp("LampMoves", Mat("moves", (1.0, 0.5, 0.05), dirt=0, grain=0)), lamp("LampHolds", Mat("holds", (0.3, 1.0, 0.4), dirt=0, grain=0))]

# ---------- All of it again, for far away ----------
def dark_field(name, outline, y):
    """Where the fine part has a hole, as seen from the side that faces y."""
    k = len(outline)
    at = [(x, y, z) for x, z in outline]
    return from_mesh(name, at, [tuple(range(k)) if y < 0 else tuple(reversed(range(k)))], paint)


def far_beam(kind):
    half = HALF[kind]
    a, b = half - 0.45, half - 0.20
    top = [(-b, 0.030), (-a, 0.075), (-0.20, 0.075), (-0.15, 0.090), (0.15, 0.090), (0.20, 0.075), (a, 0.075), (b, 0.030)]
    parts = [upright(plate("girder", list(reversed(top + [(b, -0.050), (a, -0.075), (-a, -0.075), (-b, -0.050)])), 0.150, white))]
    x0, x1, n = 0.36, a - 0.03, 1 if kind == "Moth" else 2
    step = (x1 - x0 + 0.07) / n
    for s in (-1, 1):
        for k in range(n):
            p, q = sorted((s * (x0 + k * step), s * (x0 + (k + 1) * step - 0.07)))
            for y in (-0.079, 0.079):
                parts.append(dark_field("field", [(p, -0.002), (p + 0.018, -0.034), (q - 0.018, -0.034), (q, -0.002), (q - 0.018, 0.030), (p + 0.018, 0.030)], y))
        ear = [(s * (b - 0.07), -0.047), (s * (half - 0.02), -0.052), (s * (half + 0.052), -0.02), (s * (half + 0.052), 0.02), (s * (half - 0.02), 0.052), (s * (b - 0.07), 0.028)][::s]
        for y in (-0.082, 0.082):
            parts.append(upright(plate("ear", ear, 0.032, paint), y * 1.05))
        lug = [(s * (half + PIN[0] - 0.055), 0.066), (s * (half + PIN[0] + 0.055), 0.066), (s * (half + PIN[0] + 0.024), 0.140), (s * (half + PIN[0] - 0.024), 0.140)][::s]
        parts.append(upright(plate("lug", lug, 0.108, paint)))
    parts += [lathe("cup", [(0.070, 0.086), (0.150, 0.086), (0.150, 0.112), (0.130, 0.136)], paint, sides=10),
              lathe("cupring", [(0.130, 0.136), (0.130, 0.172), (0.120, 0.174)], orange, sides=10),
              lathe("cuptop", [(0.124, 0.172), (0.098, 0.197)], paint, sides=10),
              lathe("ball", [(0.102, 0.190), (0.066, 0.250), (0.0, 0.274)], chrome, sides=10)]
    return join("FarBeam" + kind, parts)


def far_jaw(kind):
    long = LONG[kind]
    line = [(HORN + 0.030, 0.0, 0.014), (HORN, 0.0, 0.034), (0.0, 0.012, 0.068), (-0.12, 0.034, 0.074), (-0.30 * long - 0.05, 0.058, 0.066), (-0.62 * long, 0.058, 0.054), (-long, 0.0, 0.042), (-long - 0.041, -0.001, 0.014)]
    outline = [(x + w, z) for z, x, w in reversed(line)] + [(x - w, z) for z, x, w in line]
    n = 3 if kind == "Moth" else 4
    parts = []
    for y in (-0.050, 0.050):
        parts.append(upright(plate("cheek", outline, 0.018, orange), y))
        for k in range(n):
            t = 0.20 + 0.52 * k / (n - 1)
            x, z, rr, tall = 0.056 if 0.2 < t < 0.70 else 0.046, -t * long - 0.02, 0.034 - 0.010 * t, 0.045 if kind == "Moth" else 0.060
            parts.append(dark_field("field", [(x - rr, z - tall / 2), (x, z - tall / 2 - rr), (x + rr, z - tall / 2), (x + rr, z + tall / 2), (x, z + tall / 2 + rr), (x - rr, z + tall / 2)], y * 1.26))
    parts.append(cylinder("tube", 0.038, 0.096, paint, sides=8, axis="y"))
    return join("FarJaw" + kind, parts)


far_mount = join("FarMount", [
    plate("flange", round_profile([(-0.24, -0.185), (0.24, -0.185), (0.24, 0.185), (-0.24, 0.185)], 0.07, 1), 0.150, paint, at=(0, 0, 0.034 - 0.150)),
    lathe("collar", [(0.176, 0.030), (0.182, 0.058), (0.152, 0.068)], orange, sides=12),
    lathe("boot", [(0.155, 0.064), (0.139, 0.108), (0.102, 0.148), (0.088, 0.150)], rubber, sides=12),
])
far_mount.data.transform(Matrix.Rotation(math.radians(180), 4, "X"))
far = [far_mount]
for name, r, mat, gland in (("Tube1", 0.094, white, orange), ("Tube2", 0.073, chrome, paint), ("Tube3", 0.052, chrome, paint)):
    far.append(join("Far" + name, [lathe("t", [(r, TUBE), (r, 0.054)], mat, sides=8), lathe("g", [(r, 0.056), (r + 0.010, 0.048), (r + 0.010, 0.010), (r - 0.018, 0.0)], gland, sides=8)]))
far += [far_beam("Moth"), far_beam("Suit"), far_jaw("Moth"), far_jaw("Suit")]
far_pad = [lathe("rubber", [(0.0, -FACE + 0.002), (0.108, -FACE), (0.121, -FACE + 0.013), (0.114, -FACE + 0.031)], rubber, sides=10, axis="x"),
           lathe("back", [(0.114, -FACE + 0.031), (0.048, -FACE + 0.049), (0.034, 0.0), (0.0, 0.032)], paint, sides=10, axis="x")]
for o in far_pad:
    look_out(o)
far.append(join("FarPad", far_pad))
far.append(join("FarRamBody", [lathe("barrel", [(0.0, -0.026), (0.031, -0.024), (0.032, 0.284), (0.035, 0.324), (0.0, 0.328)], white, sides=6, axis="x")]))
far.append(join("FarRamRod", [lathe("rod", [(0.0165, -0.300), (0.0165, -0.028), (0.024, -0.024), (0.0, 0.025)], chrome, sides=6, axis="x")]))
for o in far:
    o["texels"] = 0.24

baked = [mount, *tubes, *beams, *jaws, pad, body, rod, *far]

if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "clamps")
    os.makedirs(folder, exist_ok=True)
    print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "clamps-shape.blend"), compress=True)
else:
    folder = finish("clamps", size=1024, samples=96, materials={"moves": "moves", "holds": "holds"}, objs=baked, apart=baked)
    looks = {"main": {"kind": 0, "set": "main", "quality": 82, "quality_data": 75, "quality_normal": 82}, "moves": {"kind": 1, "set": "", "color": [1.0, 0.50, 0.06, 1.0]},
             "holds": {"kind": 1, "set": "", "color": [0.30, 1.0, 0.42, 1.0]}}
    json.dump(looks, open(os.path.join(folder, "looks.json"), "w"), indent=1)
