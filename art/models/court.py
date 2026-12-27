"""What stands around the table for table tennis: the frame of a score board with the two rods it hangs on, and the lectern that
carries the panel beside the player.

Blender: x to the right, y away from whoever reads it, z up. Every part has its own origin and is put in its place by the game
(src/Tennis/TennisFrame.cs, TennisLectern.cs):
Board     Frame   the middle of the written sheet, in its plane (1300 x 500 mm)
          Eyes    both, what holds the pins of the frame. They hang upright while the frame leans
          Rods    both, one metre long, from there upwards: the game stretches them
          Roses   what holds them at a ceiling: the origin lies in the ceiling, between the two
Lectern   Tray    the middle of the written sheet, in its plane (340 x 260 mm)
          Below   the same origin: the frame of the strip with one or two buttons below it
          Fork    the pin that the tray turns on, upright
          Tube    one metre long, upwards: the game stretches it
          Foot    on the floor, its origin in the floor's plane. It goes 14 mm deeper, because the ship's floor does

One sheet of pictures ("court") for all of it, and one picture of the light that falls on it, taken where the parts stand in the
games room.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit
from hbhall import *
import hbhall

FLOOR, ROOM = -0.76, (5.6, 7.4, 2.9)
TINT = (1.0, 0.95, 0.88)
SHAPE = "shape" in ARGS
FOLDER = os.path.join(hbkit.WORK, "court")
os.makedirs(FOLDER, exist_ok=True)
scene = reset()

body = Mat("body", (0.022, 0.026, 0.030), rough=0.46, grain=0.03, grain_size=60, dirt=0.20, dirt_size=0.012)
glass = Mat("glass", (0.006, 0.008, 0.010), rough=0.16, grain=0, dirt=0)
steel = Mat("steel", (0.40, 0.41, 0.42), metal=0.9, rough=0.30, grain=0.03, grain_size=60, dirt=0.30, dirt_size=0.010)
rubber = Mat("rubber", (0.014, 0.015, 0.016), rough=0.74, grain=0, dirt=0)
orange = Mat("orange", (0.74, 0.155, 0.015), rough=0.38, grain=0, dirt=0.25, dirt_size=0.006)


# ---------- A rim around a written sheet ----------

CORNER = 3  # Steps round each corner.


def outline(x0, x1, z0, z1, radii):
    """Counterclockwise as the reader sees it, from the lower left. The same number of points for every size."""
    out = []
    for (x, z), (sx, sz), r, start in zip(((x0, z0), (x1, z0), (x1, z1), (x0, z1)), ((1, 1), (-1, 1), (-1, -1), (1, -1)), radii, (180, 270, 0, 90)):
        for k in range(CORNER + 1):
            a = math.radians(start + 90 * k / CORNER)
            out.append((x + sx * r + r * math.cos(a), z + sz * r + r * math.sin(a)))
    return out


def rimmed(name, inner, outer, section, radii, mat, inside, floor):
    """A flat tray: section goes from the opening (0) to the outside (1) with a depth for each step; behind it is closed.

    inside: what the sheet lies on, floor: how far behind the sheet."""
    n, verts, faces = 4 * (CORNER + 1), [], []
    for share, depth in section:
        at = [a + (b - a) * share for a, b in zip(inner, outer)]
        turn = [0.0012 + (r - 0.0012) * share for r in radii]
        verts += [(x, depth, z) for x, z in outline(*at, turn)]
    for i in range(len(section) - 1):
        faces += [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for k in range(n)]
    last = (len(section) - 1) * n
    faces.append(tuple(range(last, last + n)))
    rim = from_mesh(name, verts, faces, mat, smooth=38)
    x0, x1, z0, z1 = inner
    pane = from_mesh(name + "pane", [(x0, floor, z0), (x1, floor, z0), (x1, floor, z1), (x0, floor, z1)], [(0, 1, 2, 3)], inside)
    fix = bmesh.new()
    fix.from_mesh(rim.data)
    bmesh.ops.recalc_face_normals(fix, faces=fix.faces)
    if next(f for f in fix.faces if len(f.verts) == n).normal.y < 0:  # The back has to look back.
        bmesh.ops.reverse_faces(fix, faces=fix.faces)
    fix.to_mesh(rim.data)
    fix.free()
    return [rim, pane]


def cap(name, at, radius, high, turn=(90, 0, 0), sides=8, hollow=False):
    """The head of a screw that looks at the reader (turn 90), back (-90) or up (0)."""
    top = [(0, high * 0.45), (radius * 0.50, high * 0.45), (radius * 0.50, high)] if hollow else [(0, high)]
    return lathe(name, [(radius, 0), (radius, high * 0.6), (radius * 0.78, high)] + top[::-1], steel, sides=sides, at=at, turn=turn, smooth=30)


def one(name, parts, parent, at=(0, 0, 0), turn=(0, 0, 0)):
    """The parts become one, in the axes they were built in, and get the place that the light is painted in."""
    bpy.context.view_layer.update()
    activate(*parts)
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.name = o.data.name = name
    o.parent, o.location, o.rotation_euler = parent, at, [math.radians(a) for a in turn]
    return o


# ---------- The score board ----------

WIDE, HIGH, LEAN, UP, ALONG = 1.300, 0.500, 12.0, 1.62, 2.55  # TennisBoardLayout, TennisBoard.
PIN = (0.42, 0.010, 0.283)                                     # TennisFrame.Pin


def board():
    hx, hz, gap, rim = WIDE / 2, HIGH / 2, 0.0006, 0.018
    inner = (-hx - gap, hx + gap, -hz - gap, hz + gap)
    outer = (-hx - rim, hx + rim, -hz - rim, hz + rim)
    section = [(0, 0.0040), (0, -0.0008), (0.24, -0.0052), (0.70, -0.0052), (1.0, 0.0002), (1.0, 0.0180), (0.72, 0.0230)]
    o = rimmed("rim", inner, outer, section, [0.012] * 4, body, glass, 0.0040)
    o[1]["texels"] = o[1]["lit"] = 0.05  # Behind the sheet.
    o[0]["texels"] = o[0]["lit"] = 0.45
    for x in (-PIN[0], PIN[0]):
        # A rail over the whole back, and the lug with the pin on top of it.
        o.append(box("rail", (0.034, 0.0060, 0.480), body, bevel=0.0018, segments=1, at=(x, 0.0255, 0)))
        o.append(box("lug", (0.030, 0.0100, 0.040), body, bevel=0.0020, segments=1, at=(x, 0.0100, hz + rim + 0.010)))
        o.append(cylinder("pin", 0.0052, 0.044, steel, bevel=0.0008, segments=1, sides=12, axis="x", at=(x, PIN[1], PIN[2])))
        for z in (-0.20, 0.20):
            o.append(cap("bolt", (x, 0.0285, z), 0.0060, 0.0030, turn=(-90, 0, 0)))
    # What the score comes in through.
    o.append(box("plug", (0.090, 0.0120, 0.034), rubber, bevel=0.0030, segments=1, at=(0, 0.0280, 0.205)))
    return o


def rods():
    o = []
    for x in (-PIN[0], PIN[0]):
        o.append(lathe("rod", [(0.0055, 0), (0.0055, 1)], body, sides=12, at=(x, 0, 0)))
    return o


def eyes():
    """Where a rod meets its pin. It isn't a part of the frame, because it would lean with it."""
    o = []
    for x in (-PIN[0], PIN[0]):
        for side in (-1, 1):
            o.append(box("cheek", (0.0040, 0.0150, 0.036), body, bevel=0.0010, segments=1, at=(x + side * 0.0185, 0, 0.0100)))
        o.append(box("yoke", (0.0410, 0.0150, 0.0060), body, bevel=0.0010, segments=1, at=(x, 0, 0.0300)))
        o.append(lathe("nut", [(0, 0.0330), (0.0090, 0.0330), (0.0090, 0.0420), (0.0075, 0.0440), (0, 0.0440)], steel, sides=6, at=(x, 0, 0), smooth=30))
    return o


def roses():
    o = []
    for x in (-PIN[0], PIN[0]):
        o.append(lathe("rose", [(0, -0.0100), (0.0120, -0.0100), (0.0280, -0.0055), (0.0300, -0.0035), (0.0300, 0.0020)], body, sides=16, at=(x, 0, 0)))
        o.append(lathe("ball", [(0, -0.0185), (0.0060, -0.0170), (0.0098, -0.0125), (0.0105, -0.0080)], steel, sides=10, at=(x, 0, 0)))
    return o


# ---------- The lectern ----------

JOINT = (0.0, 0.048, -0.020)  # TennisLectern.Joint
SHEET, STRIP = (0.170, 0.130), (-0.184, -0.144)  # Half the panel, and where the strip below it lies: TennisPanelLayout.
SIDE, SEAM = 0.182, -0.1370
DEPTHS = [(0, 0.0032), (0, -0.0008), (0.26, -0.0040), (0.66, -0.0040), (1.0, -0.0002), (1.0, 0.0110), (0.60, 0.0170)]


def tray():
    gap = 0.0006
    x, z = SHEET[0] + gap, SHEET[1] + gap
    o = rimmed("tray", (-x, x, -z, z), (-SIDE, SIDE, SEAM + 0.0004, 0.142), DEPTHS, [0.0030, 0.0030, 0.014, 0.014], body, glass, 0.0032)
    o[1]["texels"] = o[1]["lit"] = 0.25
    for sx in (-1, 1):
        for z in (-0.112, 0.112):
            o.append(cap("screw", (sx * 0.1763, -0.0036, z), 0.0021, 0.0010))
    o.append(box("bracket", (0.090, 0.0060, 0.090), body, bevel=0.0020, segments=1, at=(0, 0.0195, JOINT[2])))
    for sx in (-1, 1):
        for z in (-0.034, 0.034):
            o.append(cap("bolt", (sx * 0.036, 0.0222, JOINT[2] + z), 0.0045, 0.0026, turn=(-90, 0, 0), sides=10, hollow=True))
        ear = plate("ear", round_profile([(-0.016, 0.0), (0.016, 0.0), (0.011, 0.037), (-0.011, 0.037)], [0, 0, 0.010, 0.010], segments=4), 0.0060, body, bevel=0.0010, segments=1)
        # Drawn flat with its height along y: that becomes the depth behind the tray, its width goes down and its thickness across.
        # Not up: that would be a mirror, and turn it inside out.
        ear.matrix_world = Matrix(((0, 0, 1, sx * 0.0175 - 0.0030), (0, 1, 0, 0.0215), (-1, 0, 0, JOINT[2]), (0, 0, 0, 1)))
        o.append(ear)
    o.append(cylinder("axle", 0.0050, 0.052, steel, sides=12, axis="x", at=JOINT))
    o.append(lathe("grip", [(0, 0), (0.0100, 0), (0.0140, 0.0030), (0.0140, 0.0130), (0.0120, 0.0155), (0, 0.0160)], orange, sides=10, axis="x", at=(0.0225, JOINT[1], JOINT[2]), smooth=30))
    return o


def below():
    gap = 0.0006
    x = SHEET[0] + gap
    o = rimmed("strip", (-x, x, STRIP[0] - gap, STRIP[1] + gap), (-SIDE, SIDE, -0.196, SEAM - 0.0004), DEPTHS, [0.014, 0.014, 0.0030, 0.0030], body, glass, 0.0032)
    o[1]["texels"] = o[1]["lit"] = 0.25
    for sx in (-1, 1):
        o.append(cap("screw", (sx * 0.1763, -0.0036, -0.164), 0.0021, 0.0010))
        # What holds it to the tray, behind both.
        o.append(box("strap", (0.022, 0.0040, 0.062), body, bevel=0.0012, segments=1, at=(sx * 0.120, 0.0186, -0.142)))
        o.append(cap("bolt", (sx * 0.120, 0.0202, -0.160), 0.0040, 0.0022, turn=(-90, 0, 0)))
        o.append(cap("bolt2", (sx * 0.120, 0.0202, -0.124), 0.0040, 0.0022, turn=(-90, 0, 0)))
    return o


TUBE, NECK = 0.0135, 0.058  # How far below the pin the tube begins: TennisLectern.Neck


def fork():
    return [
        lathe("neck", [(0, -NECK - 0.012), (TUBE - 0.0012, -NECK - 0.012), (TUBE - 0.0012, -NECK), (TUBE + 0.0022, -NECK), (TUBE + 0.0022, -NECK + 0.016), (TUBE, -NECK + 0.020), (0.0110, -0.0240), (0.0110, -0.004)],
              body, sides=16),
        lathe("hub", [(0, -0.0140), (0.0120, -0.0140), (0.0130, -0.0130), (0.0130, 0.0130), (0.0120, 0.0140), (0, 0.0140)], steel, sides=16, axis="x"),
    ]


def tube():
    return [lathe("tube", [(TUBE, 0), (TUBE, 1)], steel, sides=16)]


SLEEVE = 0.440  # TennisLectern.Sleeve


def foot():
    o = [
        # A heavy plate that nobody trips over, on a rubber ring.
        lathe("disc", [(0.0, 0.0165), (0.0300, 0.0165), (0.1180, 0.0120), (0.1290, 0.0100), (0.1330, 0.0060), (0.1330, 0.0020)], body, sides=36),
        lathe("ring", [(0.1330, 0.0020), (0.1315, 0.0008), (0.1300, -0.0140)], rubber, sides=36),
        lathe("weld", [(0.0300, 0.0162), (0.0300, 0.0200), (0.0270, 0.0240), (0.0195, 0.0310), (0.0180, 0.0380)], body, sides=16),
        lathe("sleeve", [(0.0180, 0.0380), (0.0180, SLEEVE - 0.030)], body, sides=16),
        # The clamp that holds the tube at its height.
        lathe("clamp", [(0.0180, SLEEVE - 0.030), (0.0225, SLEEVE - 0.027), (0.0225, SLEEVE - 0.004), (0.0205, SLEEVE), (TUBE + 0.0006, SLEEVE), (TUBE + 0.0006, SLEEVE - 0.006)], rubber, sides=16),
        lathe("mark", [(0.0180, 0.0560), (0.0190, 0.0566), (0.0190, 0.0634), (0.0180, 0.0640)], orange, sides=16),
        cylinder("bolt", 0.0045, 0.018, steel, sides=10, axis="x", at=(0.0290, 0, SLEEVE - 0.015)),
        box("lever", (0.0070, 0.0600, 0.0130), orange, bevel=0.0030, segments=1, at=(0.0385, 0.0180, SLEEVE - 0.015), turn=(12, 0, 0)),
    ]
    for k in range(4):
        a = math.radians(45 + 90 * k)
        o.append(cap("bolt", (0.052 * math.cos(a), 0.052 * math.sin(a), 0.0150), 0.0055, 0.0034, turn=(0, 0, 0), sides=10, hollow=True))
    return o


# ---------- In their places: the board over B's end, the lectern on A's left ----------

board_root, lectern_root = empty("Board"), empty("Lectern")
lean = math.radians(LEAN)
pin = (0.0, ALONG + PIN[1] * math.cos(lean) - PIN[2] * math.sin(lean), UP + PIN[2] * math.cos(lean) + PIN[1] * math.sin(lean))
top = ROOM[2] + FLOOR
frame = one("Frame", board(), board_root, (0, ALONG, UP), (LEAN, 0, 0))
rod = one("Rods", rods(), board_root, (0, pin[1], pin[2] + 0.040))
rod.scale.z = top - pin[2] - 0.040
eye = one("Eyes", eyes(), board_root, pin)
rose = one("Roses", roses(), board_root, (0, pin[1], top))

PANEL, TURN, TILT = (-0.95, -1.75, 0.05), math.degrees(math.atan2(-0.95, 0.39)), 40.0  # TennisPanelLayout.Stand
turned = Matrix.Rotation(math.radians(-TURN), 4, "Z")
joint = Vector(PANEL) + turned @ Matrix.Rotation(math.radians(-TILT), 4, "X") @ Vector(JOINT)
trays = [one("Tray", tray(), lectern_root, PANEL, (-TILT, 0, -TURN)), one("Below", below(), lectern_root, PANEL, (-TILT, 0, -TURN))]
fork_ = one("Fork", fork(), lectern_root, joint, (0, 0, -TURN))
foot_ = one("Foot", foot(), lectern_root, (joint.x, joint.y, FLOOR), (0, 0, -TURN))
tube_ = one("Tube", tube(), lectern_root, (joint.x, joint.y, FLOOR + SLEEVE - 0.05), (0, 0, -TURN))
tube_.scale.z = joint.z - NECK - (FLOOR + SLEEVE - 0.05)
parts = [frame, rod, eye, rose, *trays, fork_, foot_, tube_]
bpy.context.view_layer.update()
print("HB joint", [round(v, 4) for v in joint], "pin", [round(v, 4) for v in pin])
for o in parts:
    print("HB", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons), "triangles")


# ---------- The stand-in for the games room, with its lamps ----------

def stand_in():
    """As in tennistable.py, so that both stand in the same light."""
    def wall(name, size, at, color, rough=0.5):
        o = box(name, size, Mat(name, color, rough=rough, dirt=0, grain=0), at=(at[0], at[1], at[2] + FLOOR))
        o["skip"] = 1

    x, y, z = ROOM
    walnut, sea = (0.050, 0.028, 0.018), (0.020, 0.055, 0.060)
    wall("floor", (x, y, 0.02), (0, 0, -0.01), (0.105, 0.066, 0.042), 0.4)
    wall("carpet", (3.4, 5.2, 0.002), (0, 0, 0.0005), (0.018, 0.048, 0.058), 0.95)
    wall("ceiling", (x, y, 0.02), (0, 0, z + 0.01), (0.16, 0.15, 0.135))
    wall("table", (1.525, 2.74, 0.025), (0, 0, 0.7475), (0.0055, 0.066, 0.128))
    for s in (-1, 1):
        wall(f"sidelow{s}", (0.02, y, 1.1), (s * (x / 2 + 0.01), 0, 0.55), walnut)
        wall(f"sidehigh{s}", (0.02, y, z - 1.1), (s * (x / 2 + 0.01), 0, 1.1 + (z - 1.1) / 2), sea)
        wall(f"endlow{s}", (x, 0.02, 1.1), (0, s * (y / 2 + 0.01), 0.55), walnut)
        wall(f"endhigh{s}", (x, 0.02, z - 1.1), (0, s * (y / 2 + 0.01), 1.1 + (z - 1.1) / 2), sea)
    glow = bpy.data.materials.new("panel")
    glow.use_nodes = True
    t = glow.node_tree
    t.nodes.clear()
    e, end = t.nodes.new("ShaderNodeEmission"), t.nodes.new("ShaderNodeOutputMaterial")
    e.inputs["Color"].default_value, e.inputs["Strength"].default_value = (*TINT, 1), 20.0
    t.links.new(e.outputs[0], end.inputs["Surface"])
    for sx in (-1, 1):
        for k, along in enumerate((-2.96, -1.48, 1.48, 2.96)):
            d = lathe(f"lamp{sx}{k}", [(0, -0.012), (0.25, -0.012)], None, sides=48, at=(sx * 1.35, along, z + FLOOR), smooth=None)
            d.data.materials.append(glow)
            d["skip"] = 1


if "ring" not in ARGS:
    stand_in()

eye_at = {
    "reader": ((0.0, -2.14, 0.85), (0.0, 2.5, 1.45), 30), "board": ((0.30, 0.9, 1.35), (0.25, 2.55, 1.70), 30), "pin": ((0.62, 2.05, 1.95), (0.42, 2.52, 1.92), 40),
    "back": ((0.5, 3.45, 1.55), (0.1, 2.55, 1.68), 24), "player": ((0.0, -2.14, 0.85), (-0.95, -1.75, 0.0), 24), "whole": ((0.35, -2.75, 0.55), (-0.90, -1.72, -0.32), 26),
    "tray": ((-0.62, -1.95, 0.42), (-0.95, -1.75, 0.04), 40), "joint": ((-1.40, -1.45, 0.02), (-0.96, -1.75, -0.02), 45), "foot": ((-0.45, -2.2, -0.2), (-0.96, -1.75, -0.62), 40),
}
want = [a[5:].split(",") for a in ARGS if a.startswith("view=")]


def pictures(name, exposure=0.0):
    for word, (at, to, lens) in eye_at.items():
        if not want or word in want[0]:
            look(FOLDER, {word: (at, to)}, size=(1300, 850), name=name, lens=lens, samples=96, exposure=exposure)


if SHAPE:
    pictures("shape", 1.0)
    sys.exit()

# ---------- The sheet of pictures, and the light ----------

SIZE, LIT = 1024, 512
for o in parts:
    simple_faces(o)
unwrap(parts, SIZE, margin=4)
bake(parts, FOLDER, "main", SIZE, samples=32, ao_distance=0.05)
hbkit.fill_gaps(FOLDER, "main")

level = probe((0, 0.35, 0.004), TINT, samples=1024)
print(f"HB paper on the table: {level:.3f}")
unwrap_light(parts, LIT, margin=3)
paint_light(parts, FOLDER, "court", LIT, white=level / 0.9 * 1.5, tint=TINT, samples=4096, open_distance=0.10, grow=3)


def without_specks(a, turns=2):
    """A pixel that has hardly a neighbour like it is a mistake of the light, and gets the middle one of its neighbours."""
    for _ in range(turns):
        near = np.stack([np.roll(np.roll(a, y, 0), x, 1) for y in (-1, 0, 1) for x in (-1, 0, 1) if x or y])
        like = (np.abs(near - a) < 0.15 * a + 0.01).sum(0)
        a = np.where(like < 2, np.median(near, axis=0), a)
    return a


path = os.path.join(FOLDER, "court_light.npy")
a = np.load(path).astype(np.float32) / 65535
a[..., 0] = without_specks(a[..., 0])
a[..., 0] *= 1.5  # As on the table: a little brighter than white under the lamps, bent softly back below 1.
a[..., 0] = np.where(a[..., 0] < 0.8, a[..., 0], 1 - 0.2 * np.exp(-np.maximum(a[..., 0] - 0.8, 0) / 0.2))
a[..., 0] = quiet(a[..., 0], 5, share=0.15)
a[..., 1] *= np.clip(0.25 + 1.5 * a[..., 0], 0, 1)  # Where the lamps don't shine there is little to mirror.
np.save(path, (a.clip(0, 1) * 65535 + 0.5).astype(np.uint16))
for o in parts:
    o["light"] = "court"
json.dump({"court": {"kind": 0, "set": "main", "mirrors": 0.05, "rim": 0.25, "sharpest": 7.0, "hollows": 0.5, "quality": 78, "quality_data": 56, "quality_normal": 74,
                     "shrink": 2, "shrink_normal": 2, "shrink_data": 2, "quality_light": 72}}, open(os.path.join(FOLDER, "looks.json"), "w"), indent=1)
export("court", FOLDER, {"*": "court"})
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(FOLDER, "court.blend"), compress=True)
