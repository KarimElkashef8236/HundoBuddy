"""Who plays when no friend is there: the ball machine behind the far end of the table, and the small drone that is the computer.

Axes in the game: z is where the machine throws and where the drone looks, y is up. Nodes:
Machine          its zero is where a ball starts, right in the muzzle. The floor is 1.01 m below
  MachineStand   its zero is on the floor, so it can be raised onto a carpet. Under it MachineShade, black and more or less clear
  MachineFork    turns around y at that place, MachineHead in it nods around x: so the ball starts in the muzzle however it aims
    MachineWheelTop, MachineWheelLow   one shape, they turn around x. MachineLamp and MachineHalo: white, the plugin colours them
    MachineBalls1 to 5   four balls each, the lowest first. MachineGlass  the clear hopper: its corners have the colours
Drone            its zero is the middle of the body
  DronePodLeft, DronePodRight   the thrusters, turning around x. Each has a DroneGlow
  EyeLeft, EyeRight             empties in the middle of the body: turn them, and the eyes glide over the glass. Under each EyeOpen,
                                EyeHappy and EyeSad: show one. The right ones are the left ones mirrored
  DroneShoulder                 where the arm begins
DroneTube, DroneRod   each half of the arm is a rod in a tube. Both lie along z: the tube from its zero ahead, the rod from its zero back
DroneHand        holds a handle by its end: zero is that end, y runs up the handle. Four DroneFinger lie around it (x is outwards, zero on
                 the handle), so it fits thick and thin ones: a bat, or a cue
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

reset()
import gamekit

FLOOR = -1.01
SIZE = 128  # Of the picture.
# Every material is one column of the one small picture, and down the column it lies deeper in the shade. A corner of a shape only
# says which column it wears and how much shade is around it. So the edges between two colours are sharp however near one comes,
# and the picture takes next to nothing. Linear colour, metal, how rough.
COLUMNS = {"shell": ((0.64, 0.675, 0.70), 0.0, 0.36), "grey": ((0.135, 0.165, 0.195), 0.0, 0.45), "dark": ((0.026, 0.030, 0.036), 0.0, 0.50), "rubber": ((0.017, 0.018, 0.020), 0.0, 0.78),
           "orange": ((0.83, 0.21, 0.016), 0.0, 0.40), "steel": ((0.42, 0.44, 0.47), 1.0, 0.34), "glass": ((0.005, 0.0075, 0.011), 0.0, 0.13)}
shell, grey, dark, rubber, orange, steel, glass = (Mat(name, *look, grain=0, dirt=0) for name, look in COLUMNS.items())
plain, ball_mat = bpy.data.materials.new("plain"), bpy.data.materials.new("ball")
plain.use_nodes = ball_mat.use_nodes = True
baked, movers = [], []


def rows(name, sections, parts, ends, mats, smooth=40):
    """A skin over closed outlines of the same count. parts: which of mats each step between two of them wears, and ends: both its lids."""
    n = len(sections[0])
    verts = [v for s in sections for v in s]
    faces, kinds = [], []
    for r in range(len(sections) - 1):
        for k in range(n):
            j = (k + 1) % n
            faces.append((r * n + k, r * n + j, (r + 1) * n + j, (r + 1) * n + k))
            kinds.append(parts[r])
    faces += [tuple(range(n)), tuple((len(sections) - 1) * n + k for k in range(n))]
    kinds += [ends[0], ends[1]]
    o = from_mesh(name, verts, faces, None, smooth=smooth)
    for m in mats:
        o.data.materials.append(m.material if isinstance(m, Mat) else m)
    o.data.polygons.foreach_set("material_index", kinds)
    fix_normals(o)
    return o


def ringed(name, profile, sides=32, axis="z", at=(0, 0, 0), smooth=40):
    """A lathe whose steps have materials of their own. profile: (radius, height, material of the step up to here)."""
    mats = list(dict.fromkeys(m for _, _, m in profile))
    o = lathe(name, [(r, h) for r, h, _ in profile], None, sides=sides, axis=axis, at=at, smooth=smooth)
    o.data.materials.clear()
    for m in mats:
        o.data.materials.append(m.material)
    # Faces come in rings, those at the axis as well.
    kinds, at_ = [], 0
    for (r, _, _), (s, _, m) in zip(profile, profile[1:]):
        if r <= 1e-7 and s <= 1e-7:
            continue
        kinds += [mats.index(m)] * sides
    o.data.polygons.foreach_set("material_index", kinds)
    return o


def tinted(name, verts, faces, tints, parent, middle):
    """A shape that shines by itself, with a colour and an alpha for each corner. It is seen from outside, away from its middle."""
    out = 0.0
    for f in faces:
        a, b, c = (Vector(verts[k]) for k in f[:3])
        out += (b - a).cross(c - a).dot((a + b + c) / 3 - Vector(middle))
    faces = faces if out > 0 else [tuple(reversed(f)) for f in faces]
    o = from_mesh(name, verts, faces, plain, parent=parent, smooth=None)
    layer = o.data.color_attributes.new(name="tint", type="FLOAT_COLOR", domain="POINT")
    layer.data.foreach_set("color", [c for t in tints for c in t])
    return o


def square(w, h, power, n):
    out = []
    for k in range(n):
        a = 2 * math.pi * (k + 0.5) / n
        c, s = math.cos(a), math.sin(a)
        size = (abs(c) ** power + abs(s) ** power) ** (-1 / power)
        out.append((w * c * size, h * s * size))
    return out


# ---------- The ball machine ----------

machine = empty("Machine")
foot = ringed("foot", [(0.0, 0.0, rubber), (0.206, 0.0, rubber), (0.214, 0.007, rubber), (0.209, 0.019, rubber), (0.203, 0.031, shell), (0.188, 0.043, shell), (0.080, 0.060, shell), (0.052, 0.084, shell),
                       (0.045, 0.087, grey), (0.044, 0.106, grey), (0.030, 0.110, grey), (0.030, 0.480, dark)], 44)
sleeve = ringed("sleeve", [(0.030, 0.470, grey), (0.043, 0.476, grey), (0.043, 0.530, shell), (0.0435, 0.531, orange), (0.0435, 0.541, orange), (0.043, 0.542, shell), (0.041, 0.560, shell),
                           (0.022, 0.565, dark), (0.0215, 0.780, steel), (0.040, 0.785, grey), (0.040, 0.818, grey), (0.0, 0.818, grey)], 16)
knob = ringed("knob", [(0.0, -0.034, orange), (0.014, -0.034, orange), (0.016, -0.029, orange), (0.016, -0.018, orange), (0.008, -0.014, dark), (0.008, 0.0, dark)], 10, axis="y", at=(0.0, 0.041, 0.507))  # Its screw begins in the sleeve.
knob.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
power = box("power", (0.118, 0.078, 0.190), shell, bevel=0.014, segments=2, at=(0, -0.062, 0.285))
power_front = [box("panel", (0.004, 0.050, 0.120), dark, at=(s * 0.0585, -0.062, 0.290)) for s in (-1, 1)]
strap = [box("strap", (0.074, 0.090, 0.014), grey, at=(0, -0.012, z)) for z in (0.225, 0.345)]
stand = gamekit.fuse("MachineStand", [foot, sleeve, knob, power, *power_front, *strap], machine)
stand.location = (0, 0, FLOOR)
baked.append(stand)

# The shade that it throws on the floor: the same from everywhere around it, darkest where the foot begins.
verts, faces, tints = [], [], []
AROUND = 24
dim = [(0.150, 0.62), (0.214, 0.62), (0.232, 0.45), (0.258, 0.29), (0.295, 0.16), (0.345, 0.06), (0.420, 0.0)]
for r, alpha in dim:
    verts += [(r * math.cos(2 * math.pi * k / AROUND), r * math.sin(2 * math.pi * k / AROUND), 0.003) for k in range(AROUND)]
    tints += [(0.0, 0.0, 0.0, alpha)] * AROUND
faces = [(r * AROUND + k, r * AROUND + (k + 1) % AROUND, (r + 1) * AROUND + (k + 1) % AROUND, (r + 1) * AROUND + k) for r in range(len(dim) - 1) for k in range(AROUND)]
tinted("MachineShade", verts, faces, tints, stand, (0, 0, -1))

fork = empty("MachineFork", parent=machine)
path = smooth_path([(-0.089, 0, 0.006), (-0.089, 0, -0.055), (-0.083, 0, -0.118), (-0.050, 0, -0.160), (0, 0, -0.171), (0.050, 0, -0.160), (0.083, 0, -0.118), (0.089, 0, -0.055), (0.089, 0, 0.006)], 5)
arm = sweep("arm", path, round_profile([(-0.0065, -0.017), (0.0065, -0.017), (0.0065, 0.017), (-0.0065, 0.017)], 0.005, 1), shell, up=(0, 1, 0), smooth=50)
hub = ringed("hub", [(0.0, -0.196, grey), (0.036, -0.194, grey), (0.036, -0.176, grey), (0.030, -0.166, grey), (0.0, -0.1655, grey)], 24)
caps = []
for s in (-1, 1):
    cap = ringed("cap", [(0.0, -0.010, grey), (0.0240, -0.009, grey), (0.0245, 0.009, grey), (0.0215, 0.012, grey), (0.0150, 0.012, grey), (0.0140, 0.0138, orange), (0.0, 0.0140, orange)], 16, axis="x", at=(s * 0.089, 0, 0))
    if s < 0:
        cap.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
    caps.append(cap)
fork_mesh = gamekit.fuse("MachineArms", [arm, hub, *caps], fork)
baked.append(fork_mesh)

head = empty("MachineHead", parent=fork)
barrel = ringed("barrel", [(0.041, -0.095, grey), (0.041, -0.022, grey), (0.0425, -0.020, orange), (0.0425, -0.013, orange), (0.041, -0.012, grey), (0.0472, -0.005, rubber), (0.0465, 0.006, rubber),
                           (0.040, 0.0115, rubber), (0.0320, 0.0090, rubber), (0.0290, 0.000, rubber), (0.0285, -0.080, dark), (0.0, -0.082, dark)], 24, axis="y")
pins = [cylinder("pin", 0.013, 0.042, steel, sides=8, axis="x", at=(s * 0.061, -0.0, 0)) for s in (-1, 1)]
OUT = 44
body_rows = [(-0.094, 0.110, 0.112, 1), (-0.090, 0.121, 0.123, 0), (-0.098, 0.1290, 0.1310, 0), (-0.205, 0.1350, 0.1360, 0), (-0.207, 0.1325, 0.1335, 1), (-0.212, 0.1345, 0.1355, 1),
             (-0.300, 0.1290, 0.1300, 0), (-0.302, 0.1300, 0.1310, 2), (-0.322, 0.1270, 0.1280, 2), (-0.375, 0.1080, 0.1090, 0), (-0.400, 0.0800, 0.0810, 0)]
body = rows("body", [[(x, y, z) for x, z in square(w, h, 3.2, OUT)] for y, w, h, _ in body_rows], [p for *_, p in body_rows[1:]], (1, 0), mats=[shell, dark, orange], smooth=35)
inner = ringed("inner", [(0.070, -0.099, grey), (0.067, -0.092, grey), (0.042, -0.092, grey)], 24, axis="y")
brackets = []
for up in (-1, 1):
    for s in (-1, 1):
        brackets.append(box("bracket", (0.006, 0.064, 0.026), grey, at=(s * 0.0235, -0.076, up * 0.081)))
    brackets.append(cylinder("axle", 0.0070, 0.060, steel, sides=8, axis="x", at=(0, -0.062, up * 0.081)))
vents = [box("vent", (0.006, 0.008, 0.060), dark, at=(s * 0.1325, y, -0.005)) for s in (-1, 1) for y in (-0.235, -0.253, -0.271)]
neck = ringed("neck", [(0.108, 0.108, grey), (0.108, 0.140, grey), (0.114, 0.146, shell), (0.114, 0.160, shell), (0.111, 0.163, shell), (0.103, 0.163, shell), (0.101, 0.150, dark), (0.0, 0.142, dark)], 30, at=(0, -0.222, 0))
lid = ringed("lid", [(0.103, 0.258, shell), (0.114, 0.260, shell), (0.114, 0.272, shell), (0.110, 0.277, shell), (0.040, 0.289, shell), (0.031, 0.291, grey), (0.029, 0.301, orange), (0.022, 0.305, orange), (0.0, 0.306, orange)], 30, at=(0, -0.222, 0))
posts = [cylinder("post", 0.0042, 0.104, steel, sides=6, at=(0.1075 * math.cos(a), -0.222 + 0.1075 * math.sin(a), 0.211)) for a in (math.radians(d) for d in (45, 135, 225, 315))]
head_mesh = gamekit.fuse("MachineBody", [barrel, *pins, body, inner, *brackets, *vents, neck, lid, *posts], head)
baked.append(head_mesh)

tyre = ringed("tyre", [(0.0, -0.0120, steel), (0.017, -0.0115, steel), (0.018, -0.0095, orange), (0.034, -0.0095, orange), (0.036, -0.0125, rubber), (0.049, -0.0125, rubber), (0.0525, -0.0085, rubber), (0.0525, 0.0085, rubber),
                       (0.049, 0.0125, rubber), (0.036, 0.0125, rubber), (0.034, 0.0095, orange), (0.018, 0.0095, orange), (0.017, 0.0115, steel), (0.0, 0.0120, steel)], 20, axis="x", smooth=35)
marks = [box("mark", (0.0170, 0.0060, 0.0030), grey, at=(0, 0.0520 * math.cos(a), 0.0520 * math.sin(a)), turn=(math.degrees(a) - 90, 0, 0)) for a in (2 * math.pi * k / 5 for k in range(5))]
wheel = gamekit.fuse("MachineWheelTop", [tyre, *marks], head)
wheel.location = (0, -0.062, 0.081)
low = link(bpy.data.objects.new("MachineWheelLow", wheel.data), head)
low.location = (0, -0.062, -0.081)
baked.append(wheel)
movers.append(wheel)

# The lamp: a bow over the muzzle, and the light that it throws onto the plate.
LAMP, FROM, TO, STEPS = 0.096, 28, 152, 18
verts, faces, tints = [], [], []
around = [math.radians(FROM + (TO - FROM) * k / STEPS) for k in range(STEPS + 1)]
for k, a in enumerate(around):
    slim = min(1.0, 0.45 + 0.55 * min(k, STEPS - k) / 1.5)
    for t in range(6):
        b = math.pi * t / 5
        r = LAMP + 0.0085 * slim * math.cos(b)
        verts.append((r * math.cos(a), -0.0995 + 0.0085 * slim * math.sin(b), r * math.sin(a)))
        light = 0.72 + 0.28 * math.sin(b)
        tints.append((light, light, light, 1.0))
faces = [(k * 6 + t, (k + 1) * 6 + t, (k + 1) * 6 + t + 1, k * 6 + t + 1) for k in range(STEPS) for t in range(5)] + [tuple(range(6)), tuple(STEPS * 6 + t for t in range(6))]
tinted("MachineLamp", verts, faces, tints, head, (0, -0.25, 0))
verts, faces, tints = [], [], []
wide = [(-0.036, 0.0), (-0.018, 0.16), (0.0, 0.42), (0.018, 0.16), (0.050, 0.0)]
for k in range(-3, STEPS + 4):
    a = math.radians(FROM + (TO - FROM) * k / STEPS)
    share = max(0.0, 1.0 - max(0, -k, k - STEPS) / 3)
    for far, alpha in wide:
        r = LAMP + far
        verts.append((r * math.cos(a), -0.0885, r * math.sin(a)))
        tints.append((1.0, 1.0, 1.0, alpha * share))
n = len(wide)
faces = [(k * n + t, (k + 1) * n + t, (k + 1) * n + t + 1, k * n + t + 1) for k in range(STEPS + 6) for t in range(n - 1)]
tinted("MachineHalo", verts, faces, tints, head, (0, -0.25, 0))

# Twenty balls in the hopper: a ring of twelve on its floor and eight on them. Each four are the same shape, turned.
bm = bmesh.new()
for k, (nudge, up) in enumerate(((0.0, 0.0), (3.0, 0.0015), (-2.0, 0.0), (1.5, 0.001))):
    a = math.radians(90 * k + nudge)
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=0.020, matrix=Matrix.Translation((0.0790 * math.cos(a), 0.0790 * math.sin(a), up)) @ Matrix.Rotation(a, 4, "Z"))
four = from_bmesh("MachineBalls1", bm, ball_mat, parent=head, smooth=180)
for group, (turn, high) in enumerate(((0, 0.0), (30, 0.0005), (60, 0.0), (15, 0.0345), (52, 0.0350))):
    o = four if group == 0 else link(bpy.data.objects.new(f"MachineBalls{group + 1}", four.data), head)
    o.location, o.rotation_euler = (0, -0.222, 0.1695 + high), (0, 0, math.radians(turn + 5))

# The clear wall. It is only ever seen from the front, so what shines on it is painted: brighter towards its sides, two streaks.
verts, faces, tints = [], [], []
SIDES = 30
levels = [(0.160, 0.1055, 0.30), (0.166, 0.1060, 0.10), (0.210, 0.1062, 0.05), (0.252, 0.1060, 0.10), (0.259, 0.1055, 0.30)]
for h, r, edge in levels:
    for k in range(SIDES):
        a = 2 * math.pi * k / SIDES
        side = abs(math.cos(a))
        streak = lambda at, wide: math.exp(-(((math.degrees(a) - at + 180) % 360 - 180) / wide) ** 2)
        alpha = 0.05 + edge + 0.42 * side ** 5 + 0.34 * streak(128, 7) + 0.16 * streak(52, 5)
        light = 0.62 + 0.38 * min(1.0, streak(128, 9) + streak(52, 7) + 0.4 * side ** 6)
        verts.append((r * math.cos(a), r * math.sin(a) - 0.222, h))
        tints.append((light * 0.88, light * 0.97, light, min(alpha, 0.75)))
faces = [(r * SIDES + k, r * SIDES + (k + 1) % SIDES, (r + 1) * SIDES + (k + 1) % SIDES, (r + 1) * SIDES + k) for r in range(len(levels) - 1) for k in range(SIDES)]
tinted("MachineGlass", verts, faces, tints, head, (0, -0.222, 0.21))

# ---------- The drone ----------

WIDE, HIGH = 0.104, 0.093


def skin(az, el, out=0.0):
    """A place on its body, or a little over it. Angles in degrees: to the right, and up."""
    a, e = math.radians(az), math.radians(el)
    p = Vector((WIDE * math.cos(e) * math.sin(a), WIDE * math.cos(e) * math.cos(a), HIGH * math.sin(e)))
    n = Vector((p.x / WIDE ** 2, p.y / WIDE ** 2, p.z / HIGH ** 2)).normalized()
    return p + n * out


drone = empty("Drone")
SPAN = 2.0  # The pictures only: both stand side by side in them.
profile, last = [(0.0, -0.098, dark), (0.030, -0.098, dark), (0.034, -0.095, dark), (0.036, -0.0855, dark)], None
for el, m in [(-64, grey), (-54, grey), (-45, grey), (-36, grey), (-27, grey), (-17.5, grey), (-8.2, grey)]:
    q = skin(90, el)
    profile.append((q.x, q.z, m))
q = skin(90, -7.8, -0.0022)
profile.append((q.x, q.z, dark))
q = skin(90, -4.2, -0.0022)
profile.append((q.x, q.z, dark))
for el, m in [(-3.8, shell), (5, shell), (14, shell), (23, shell), (32, shell), (41, shell), (50, shell), (59.5, shell), (69, shell)]:
    q = skin(90, el)
    profile.append((q.x, q.z, m))
q = skin(90, 69.6, -0.0015)
profile += [(q.x, q.z, dark), (0.030, 0.0862, dark), (0.0285, 0.0885, orange), (0.024, 0.0915, orange), (0.0, 0.0935, orange)]
hull = ringed("hull", profile, 44, smooth=35)
# The dark glass in front of its eyes.
N, RINGS = 30, [(0.0, 0.0036), (0.40, 0.0036), (0.80, 0.0033), (0.96, 0.0022), (1.02, -0.0012)]
OVER, ACROSS, UP = 5.0, 45.0, 25.0
face = square(1.0, 1.0, 2.9, N)
verts, faces = [tuple(skin(0, OVER, RINGS[0][1]))], []
for share, out in RINGS[1:]:
    verts += [tuple(skin(ACROSS * u * share, OVER + UP * v * share, out)) for u, v in face]
faces = [(0, 1 + k, 1 + (k + 1) % N) for k in range(N)] + [(1 + r * N + k, 1 + (r + 1) * N + k, 1 + (r + 1) * N + (k + 1) % N, 1 + r * N + (k + 1) % N) for r in range(len(RINGS) - 2) for k in range(N)]
visor = from_mesh("visor", verts, faces, glass, smooth=180)
fix_normals(visor)
rim = sweep("rim", [skin(ACROSS * u * 1.035, OVER + UP * v * 1.05, 0.0002) for u, v in face], [(0.0034 * math.cos(a), 0.0034 * math.sin(a)) for a in (2 * math.pi * k / 5 for k in range(5))], grey, closed=True, smooth=180)
stubs = [ringed("stub", [(0.017, 0.092, grey), (0.017, 0.100, grey), (0.011, 0.103, dark), (0.011, 0.122, dark)], 10, axis="x") for _ in range(2)]
stubs[1].data.transform(Matrix.Rotation(math.pi, 4, "Z"))
mast = ringed("mast", [(0.0060, 0.0, dark), (0.0050, 0.007, dark), (0.0018, 0.008, steel), (0.0016, 0.040, steel), (0.0055, 0.043, orange), (0.0055, 0.0485, orange), (0.0, 0.052, orange)], 8, at=(-0.045, -0.040, 0.066))
socket = ringed("socket", [(0.025, -0.012, grey), (0.025, -0.001, grey), (0.022, 0.002, grey), (0.018, 0.002, dark), (0.0, -0.004, dark)], 14)
socket.rotation_euler = (math.radians(-140), 0, 0)
SHOULDER = Vector((0, 0.058, -0.075))
socket.location = SHOULDER - Vector((0, 0.0045, -0.0055))
hull = gamekit.fuse("DroneBody", [hull, visor, rim, *stubs, mast, socket], drone)
baked.append(hull)
empty("DroneShoulder", tuple(SHOULDER), drone)

pod = ringed("DronePodLeft", [(0.0, -0.030, dark), (0.0205, -0.030, dark), (0.0225, -0.036, grey), (0.0270, -0.020, grey), (0.0288, -0.003, shell), (0.0288, 0.0140, shell), (0.0278, 0.0205, orange),
                              (0.0235, 0.0320, shell), (0.0205, 0.0335, shell), (0.0190, 0.0290, dark), (0.0070, 0.0260, dark), (0.0065, 0.0300, grey), (0.0, 0.0325, grey)], 20)
link(pod, drone)
pod.location = (-0.142, 0, 0)
baked.append(pod)
movers.append(pod)
right = link(bpy.data.objects.new("DronePodRight", pod.data), drone)
right.location = (0.142, 0, 0)
verts, faces, tints = [], [], []
steps = [(0.0195, -0.0315, 0.95), (0.0190, -0.044, 0.30), (0.0160, -0.066, 0.08), (0.0110, -0.094, 0.0)]
for r, h, alpha in steps:
    verts += [(r * math.cos(2 * math.pi * k / 12), r * math.sin(2 * math.pi * k / 12), h) for k in range(12)]
    tints += [(1.0, 1.0, 1.0, alpha)] * 12
verts.append((0, 0, -0.0312))
tints.append((1.0, 1.0, 1.0, 0.9))
faces = [(r * 12 + k, r * 12 + (k + 1) % 12, (r + 1) * 12 + (k + 1) % 12, (r + 1) * 12 + k) for r in range(3) for k in range(12)] + [(48, (k + 1) % 12, k) for k in range(12)]
glow = tinted("DroneGlow", verts, faces, tints, pod, (0, 0, -0.05))
glow_right = link(bpy.data.objects.new("DroneGlowRight", glow.data), right)


def stroke(name, line, half, parent, soft=0.0045):
    """A thick soft line on the glass, in mm to the right and up: what its eyes are drawn with. half: half as thick at each point."""
    verts, faces, tints = [], [], []
    line = [Vector(p) for p in line]
    for k, p in enumerate(line):
        way = (line[min(k + 1, len(line) - 1)] - line[max(k - 1, 0)]).normalized()
        side = Vector((-way.y, way.x))
        for far, alpha, light in ((-1, 0.0, 0), (-0.999, 0.55, 0), (-0.8, 1.0, 0.10), (0.0, 1.0, 0.45), (0.8, 1.0, 0.10), (0.999, 0.55, 0), (1, 0.0, 0)):
            wide = half[k] * far + (math.copysign(soft * 1000 * min(1.0, half[k] / max(half)), far) if abs(far) == 1 else 0.0)
            q = p + side * wide
            az, el = math.degrees(q.x / 1000 / WIDE), math.degrees(q.y / 1000 / WIDE)
            verts.append(tuple(skin(az, el, 0.0048)))
            shade_ = 0.86 + 0.14 * (light > 0.05)
            tints.append((shade_ * (0.72 + light), shade_, 1.0, alpha * (0.42 if alpha < 1 else 1.0)))
    faces = [(k * 7 + t, (k + 1) * 7 + t, (k + 1) * 7 + t + 1, k * 7 + t + 1) for k in range(len(line) - 1) for t in range(6)]
    return tinted(name, verts, faces, tints, parent, (0, 0, 0))


def capsule(length, half, turn=0.0, caps=4):
    """A line with round ends, and how thick it is."""
    line, wide = [], []
    for k in range(caps + 1):
        a = math.pi / 2 * k / caps
        line.append(-length / 2 - half * math.cos(a))
        wide.append(max(half * math.sin(a), 0.15))
    line, wide = line + [-v for v in reversed(line)], wide + list(reversed(wide))
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    return [(v * c, v * s) for v in line], wide


APART = 15.5
for side, sign in (("Left", -1), ("Right", 1)):
    eye = empty("Eye" + side, parent=drone)
    eye.rotation_euler = (math.radians(OVER), 0, math.radians(-sign * APART))
    if side == "Left":
        drawn = [stroke("EyeOpen", *capsule(11.5, 9.4, 90), eye)]
        bow = [(12.0 * math.cos(math.radians(a)), 12.0 * math.sin(math.radians(a)) - 5.0) for a in range(168, 11, -13)]
        drawn.append(stroke("EyeHappy", bow, [3.8 * min(1.0, 0.35 + 0.65 * min(k, len(bow) - 1 - k) / 1.5) for k in range(len(bow))], eye))
        drawn.append(stroke("EyeSad", *capsule(10.0, 6.8, 24), eye))
    else:
        for o in drawn:
            twin = link(bpy.data.objects.new(o.name + "Right", o.data), eye)
            twin.scale = (-1, 1, 1)

tube = ringed("DroneTube", [(0.0, -0.0160, dark), (0.0115, -0.0115, dark), (0.0162, 0.0, dark), (0.0115, 0.0115, dark), (0.0110, 0.0190, shell), (0.0104, 0.1240, shell), (0.0122, 0.1250, orange), (0.0122, 0.1340, orange),
                            (0.0112, 0.1350, grey), (0.0108, 0.1500, grey), (0.0066, 0.1500, dark)], 14, axis="y", smooth=50)
rod = ringed("DroneRod", [(0.0066, -0.1500, steel), (0.0066, -0.0120, steel), (0.0090, -0.0110, grey), (0.0090, 0.0, grey)], 10, axis="y")
grip = ringed("DroneHand", [(0.0, -0.0560, dark), (0.0115, -0.0515, dark), (0.0162, -0.0400, dark), (0.0120, -0.0295, dark), (0.0200, -0.0265, shell), (0.0250, -0.0190, shell), (0.0250, -0.0090, shell), (0.0255, -0.0085, orange),
                            (0.0255, -0.0050, orange), (0.0240, -0.0036, grey), (0.0170, -0.0010, rubber), (0.0, -0.0004, rubber)], 20, smooth=50)
shape = round_profile([(0.0, -0.0050), (0.0085, -0.0050), (0.0075, 0.0300), (0.0048, 0.0360), (0.0, 0.0360)], [0.0, 0.0010, 0.004, 0.0022, 0.0015], 1)
finger = plate("finger", shape, 0.0125, grey)
finger.data.transform(Matrix.Rotation(math.radians(90), 4, "X") @ Matrix.Translation((0, 0, -0.00625)))
pad = box("pad", (0.0016, 0.0098, 0.0290), rubber, at=(0.0002, 0, 0.0170))
finger = gamekit.fuse("DroneFinger", [finger, pad])
for o in (tube, rod, grip, finger):
    baked.append(o)
    movers.append(o)

machine.location, drone.location = (0, 0, 0), (SPAN, 0, 0)
for k, o in enumerate((tube, rod, grip, finger)):
    o.location = (SPAN + 0.4 + 0.1 * k, 0, 0)
LOOKS = {"main": {"kind": 0, "set": "main", "quality": 92, "quality_data": 92, "shrink": 1, "shrink_data": 1, "flat": True, "mirrors": 0.045, "rim": 0.2, "sharpest": 7.0},
         "ball": {"kind": 0, "set": "", "color": [0.97, 0.98, 1.0, 1.0], "shine": 0.0}, "plain": {"kind": 1, "set": "", "color": [1.0, 1.0, 1.0, 1.0]}}
REACH, DEEPEST, RAYS = 0.09, 0.15, 72


def shades(objs):
    """How open each corner lies: of the rays that leave it, those that meet nothing, and a part of those that only do so farther off."""
    from mathutils.bvhtree import BVHTree
    verts, faces = [], []
    for o in objs:
        base = len(verts)
        verts += [o.matrix_world @ v.co for v in o.data.vertices]
        faces += [tuple(base + i for i in p.vertices) for p in o.data.polygons]
    tree = BVHTree.FromPolygons(verts, faces)
    k = np.arange(RAYS) + 0.5
    turn, out = k * math.pi * (3 - math.sqrt(5)), np.sqrt(1 - k / RAYS)  # Evenly over the half sphere, more of them near its middle.
    ways = np.stack([np.cos(turn) * np.sqrt(k / RAYS), np.sin(turn) * np.sqrt(k / RAYS), out], 1)
    for o in objs:
        me, spin, known = o.data, o.matrix_world.to_3x3().normalized(), {}
        columns = [list(COLUMNS).index(m.name) for m in me.materials]
        layer = me.uv_layers.new(name="bake")
        for p in me.polygons:
            for loop in p.loop_indices:
                way = (spin @ me.loops[loop].normal).normalized()
                at = o.matrix_world @ me.vertices[me.loops[loop].vertex_index].co
                key = tuple(round(c * 1e5) for c in at) + tuple(round(c * 50) for c in way)
                if key not in known:
                    across = way.orthogonal().normalized()
                    up, start, hidden = way.cross(across), at + way * 0.0006, 0.0
                    for x, y, z in ways:
                        _, _, _, far = tree.ray_cast(start, across * x + up * y + way * z, REACH)
                        hidden += 0.0 if far is None else 1 - far / REACH
                    known[key] = round(max(DEEPEST, 1 - 1.15 * hidden / RAYS) * 40) / 40
                layer.uv[loop].vector = ((columns[p.material_index] + 0.5) / 8, 0.02 + 0.96 * known[key])


def picture(folder):
    """The columns. Row v is for places that are open to that share."""
    share = np.clip((((np.arange(SIZE) + 0.5) / SIZE) - 0.02) / 0.96, 0, 1)[:, None, None].repeat(SIZE, 1)
    wide = SIZE // 8
    base, metal, rough = np.zeros((SIZE, SIZE, 3)), np.zeros((SIZE, SIZE, 3)), np.ones((SIZE, SIZE, 3)) * 0.5
    for k, (color, is_metal, how) in enumerate(COLUMNS.values()):
        part = slice(k * wide, SIZE if k == len(COLUMNS) - 1 else (k + 1) * wide)
        dirt = 0.30 * np.clip(1 - share[:, part], 0, 1)
        base[:, part] = np.array(color) * (1 - dirt) + np.array((0.030, 0.028, 0.025)) * dirt
        metal[:, part], rough[:, part] = is_metal, how + (0.85 - how) * dirt
    for kind, a in (("base", base), ("metal", metal), ("rough", rough), ("ao", share.repeat(3, 2))):
        np.save(os.path.join(folder, f"main_{kind}.npy"), (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))


if __name__ == "__main__":
    folder = os.path.join(hbkit.WORK, "trainers")
    os.makedirs(folder, exist_ok=True)
    for o in mesh_objects():
        simple_faces(o)
    for k, o in enumerate(movers):  # What moves leaves no shade on what it moves over.
        o["home"] = tuple(o.location)
        o.location = (0, 10.0 * (k + 1), 0)
    bpy.context.view_layer.update()
    shades(baked)
    for o in movers:
        o.location = o["home"]
    for o in (machine, drone, tube, rod, grip, finger):
        o.location = (0, 0, 0)
    bpy.context.view_layer.update()
    picture(folder)
    export("trainers", folder, {"ball": "ball", "plain": "plain"})
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump(LOOKS, f, indent=1)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "trainers.blend"), compress=True)
