"""The wall in the Cyclops's middle room where both games begin: the folded table on its wheels, and over it a rack with two
bats, two cues, triangle, chalk and a sign.

Axes in the game: x along the wall, y up from the floor, z into the room, the origin in the middle of the thing's back edge on
the floor (FoldedTable). Here that is x, z and y. Seen from the room, +x is on the left. Everything stays within
1.53 x 0.40 m of floor. Only the brackets that hold the rack go further back, to the wall.

Nodes:
Table       rolls away when the table is taken out. Under it HalfA (front) and HalfB (back), which hang from their hinges.
Rack        the board, with RackPool (what only pool needs), Display (the middle of the sign's dark glass) and the glowing names.
KeyRoom     where the key for the surroundings is pressed: in the plane of the sign, z into the wall. Under it RoomCap, which goes in,
            with a small picture of a room, and RoomRing, the light around it.
Bat1, Bat2  axes as in bat.py, the origin in the middle of the blade.
Cue1, Cue2  axes as in cues.py, the tip at the origin, +z to the thick end.
Door        the other version, around the doorway, for a ship whose walls are full: DoorPool, DoorDisplay, DoorKeyRoom with
            DoorRoomCap and DoorRoomRing, and the empties DoorBat1, DoorBat2, DoorCue1, DoorCue2 where the bats and the cues hang.

What hangs there takes at most 13,000 triangles: bats and cues are simpler here than in the hand, and of what comes several times
(wheels, bolts, hooks, both bats) one is painted and the others take its picture (gamekit.same).
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

reset()
import gamekit
from gamekit import *

shell = Mat("shell", (0.66, 0.65, 0.61), rough=0.42, wear=0.25, wear_color=(0.34, 0.35, 0.36), wear_metal=0.5, dirt=0.4)
dark = Mat("dark", (0.075, 0.085, 0.095), rough=0.55, dirt=0.3)
recess = Mat("recess", (0.12, 0.14, 0.155), rough=0.6, hammer=0.15, dirt=0.35, dirt_size=0.03)
orange = Mat("orange", (0.78, 0.19, 0.02), rough=0.4, dirt=0.25)
tube = Mat("tube", (0.30, 0.33, 0.36), rough=0.38, wear=0.35, wear_color=(0.55, 0.56, 0.58), dirt=0.45)
bolt = Mat("bolt", (0.50, 0.51, 0.53), metal=1.0, rough=0.32, dirt=0.5, dirt_size=0.006)
blue = Mat("blue", (0.040, 0.215, 0.40), rough=0.50, grain=0.10, dirt=0.12)
edge_band = Mat("edge", (0.55, 0.57, 0.58), rough=0.4, dirt=0.3)
chip = Mat("chip", (0.10, 0.13, 0.16), rough=0.7, dirt=0.4)
line = Mat("line", (0.78, 0.80, 0.80), rough=0.5, dirt=0.1)
rubber = Mat("rubber", (0.055, 0.057, 0.062), rough=0.75, dirt=0.3)
lining = Mat("lining", (0.60, 0.16, 0.03), rough=0.8, dirt=0.3, dirt_size=0.006)
glass = Mat("glass", (0.022, 0.030, 0.036), rough=0.34, grain=0.02, dirt=0.0)
netting = Mat("netting", (0.10, 0.12, 0.13), rough=0.8, dirt=0.2)
cloth = Mat("cloth", (0.05, 0.16, 0.13), rough=0.9, dirt=0.4)
ball_white = Mat("ballwhite", (0.80, 0.79, 0.74), rough=0.45, dirt=0.2)
ball_orange = Mat("ballorange", (0.85, 0.28, 0.03), rough=0.45, dirt=0.2)
ink = Mat("signink", (0.03, 0.035, 0.04), rough=0.5, dirt=0)
sheet = Mat("sheet", (0.95, 0.75, 0.45), dirt=0, grain=0)
ring = Mat("ring", (0.3, 0.9, 1.0), dirt=0, grain=0)

FRONT = (90, 0, 180)  # Lays a flat thing onto the front: its x goes to the reader's right, its y up.


def rect(w, h, r, segments=4, at=(0, 0)):
    x, y = at
    return round_profile([(x - w / 2, y - h / 2), (x + w / 2, y - h / 2), (x + w / 2, y + h / 2), (x - w / 2, y + h / 2)], r, segments)


def front(obj, u, h, y):
    """u: to the reader's right of the middle, h: over the floor, y: into the room."""
    obj.rotation_euler = [math.radians(a) for a in FRONT]
    obj.location = (-u, y, h)
    return obj


def words(text_, size, m, u, h, y, font=BOLD):
    return front(flat_text("w", text_, size, m, font), u, h, y)


def pane(name, outline, m):
    """Something flat of which only the front is ever seen."""
    o = from_mesh(name, [(x, y, 0) for x, y in outline], [tuple(range(len(outline)))], m)
    if o.data.polygons[0].normal.z < 0:
        o.data.flip_normals()
    return o


def bolts(spots, y, size=0.0065, m=bolt):
    """Low round heads on a face that looks into the room."""
    return [same(f"bolt {size}", lathe("bolt", [(size, 0.0), (size, 0.0025), (size * 0.78, 0.004), (0.0, 0.004)], m, sides=6, axis="y", smooth=30, at=(-u, y, h)))
            for u, h in spots]


# ================================================= The folded table =================================================
LONG, BROAD = 1.370, 1.525  # Half of the table: from the net to the end, and across.
HINGE_H, HINGE_Y, APART, LEAN = 1.468, 0.200, 0.018, 5.0
table = empty("Table")


def half_table(is_seen):
    """One half, hanging from the origin: the playing side faces +y, the net's edge is on top. The one at the wall is only seen
    from its ends, so it does without what is on its face."""
    back, thick = 0.020, 0.020
    face = back + thick
    board = box("board", (BROAD, thick, LONG), edge_band, at=(0, back + thick / 2 - 0.0004, 0.004 - LONG / 2))
    out = [weigh(drop_faces(board, lambda f: abs(f.normal.y) > 0.9), 0.35)]  # Both of its large faces are covered.
    x, top, low = BROAD / 2, 0.004, 0.004 - LONG
    side, mid = 0.020, 0.0018

    def field(x0, x1, z0, z1, m, k):
        o = from_mesh("field", [(x0, face, z0), (x1, face, z0), (x1, face, z1), (x0, face, z1)], [(0, 3, 2, 1)], m)
        for p in o.data.polygons:
            if p.normal.y < 0:
                p.flip()
        out.append(weigh(o, k))
    field(-x, -x + side, low, top, line, 0.35)
    field(x - side, x, low, top, line, 0.35)
    field(-x + side, x - side, low, low + side, line, 0.35)
    field(-mid, mid, low + side, top, line, 0.6)
    field(-x + side, -mid, low + side, top, blue, 0.30)
    field(mid, x - side, low + side, top, blue, 0.30)
    if not is_seen:
        for o in out:
            weigh(o, 0.1)
    out.append(weigh(from_mesh("back", [(-x, back - 0.0006, low), (x, back - 0.0006, low), (x, back - 0.0006, top), (-x, back - 0.0006, top)], [(0, 1, 2, 3)], chip), 0.15))
    # The steel frame behind the board.
    fx, f0, f1 = BROAD / 2 - 0.035, -0.045, 0.045 - LONG
    bar = rect(0.022, 0.032, 0.003, 1)
    k = 0.45 if is_seen else 0.30
    for a, b in (((-fx, f0), (-fx, f1)), ((fx, f0), (fx, f1)), ((-fx, f1), (fx, f1)), ((-fx, f0), (fx, f0)), ((-fx, -0.70), (fx, -0.70))):
        up = (0, 1, 0)
        out.append(weigh(sweep("bar", [(a[0], 0.004, a[1]), (b[0], 0.004, b[1])], bar, tube, up=up), k))
    for s in (-1, 1):  # Black corners at the end that knocks against doorways.
        out.append(same("corner", box("corner", (0.052, thick + 0.008, 0.052), rubber, bevel=0.004, segments=1, at=(s * (BROAD / 2 - 0.024), back + thick / 2, 0.028 - LONG))))
        # Hinges: a strap on the frame and a knuckle around the pin.
        for u in (0.20, 0.62) if is_seen else ():
            out.append(same("hingestrap", box("strap", (0.050, 0.005, 0.105), tube, at=(s * u, -0.0145, -0.060))))
            out.append(same("knuckle", cylinder("knuckle", 0.0105, 0.050, bolt, sides=8, axis="x", at=(s * u, 0, 0))))
    sign = words("ALTERRA", 0.034, line, 0, 0, 0)
    sign.location = (BROAD / 2 - 0.13, face + 0.0004, 0.060 - LONG)
    if is_seen:
        out.append(weigh(sign, 1.0))
    else:
        bpy.data.objects.remove(sign)
    return out


half_a = empty("HalfA", (0, HINGE_Y + APART, HINGE_H), table, (LEAN, 0, 0))
half_b = empty("HalfB", (0, HINGE_Y - APART, HINGE_H), table, (LEAN, 0, 180))
front_half = fuse("FrontHalf", half_table(True))
back_half = fuse("BackHalf", half_table(False))
front_half.parent, back_half.parent = half_a, half_b

# The frame between the halves: a cross beam on two feet with wheels, two posts, and the bar with the hinges.
frame_parts = []
POST = 0.665
square = rect(0.040, 0.040, 0.005, 1)
frame_parts.append(sweep("beam", [(-POST, HINGE_Y, 0.150), (POST, HINGE_Y, 0.150)], square, tube, up=(0, 0, 1)))
frame_parts.append(sweep("bar", [(-POST, HINGE_Y, 0.95), (POST, HINGE_Y, 0.95)], rect(0.028, 0.028, 0.004, 1), tube, up=(0, 0, 1)))
for s in (-1, 1):
    x = s * POST
    frame_parts.append(same("foot", sweep("foot", [(x, 0.070, 0.115), (x, 0.330, 0.115)], rect(0.044, 0.034, 0.005, 1), tube, up=(0, 0, 1))))
    frame_parts.append(same("post", sweep("post", [(x, HINGE_Y, 0.128), (x, HINGE_Y, 1.30)], square, tube, up=(0, 1, 0))))
    frame_parts.append(same("head", box("head", (0.036, 0.014, 0.200), tube, at=(x, HINGE_Y, 1.372))))
    for y in (0.070, 0.330):
        way = 1 if y > 0.2 else -1
        frame_parts.append(same("plug", box("plug", (0.046, 0.006, 0.036), rubber, at=(x, y + way * 0.002, 0.115))))
        wy = y - way * 0.030
        frame_parts.append(same("swivel", cylinder("swivel", 0.019, 0.010, bolt, sides=12, at=(x, wy, 0.093))))
        for d in (-1, 1):  # The wheel hangs in a fork.
            frame_parts.append(same("wheelfork", plate("fork", round_profile([(-0.016, 0.046), (0.016, 0.046), (0.010, -0.010), (-0.010, -0.010)], 0.006, 1), 0.003, bolt, at=(x + d * 0.0165 - 0.0015, wy, 0.043), turn=(90, 0, 90))))
        frame_parts.append(same("wheel", lathe("wheel", [(0.019, -0.0125), (0.036, -0.0125), (0.043, 0.0), (0.036, 0.0125), (0.019, 0.0125)], rubber, sides=14, axis="x", at=(x, wy, 0.043))))
        frame_parts.append(same("hub", cylinder("hub", 0.020, 0.028, shell, sides=10, axis="x", at=(x, wy, 0.043))))
        if way > 0:
            frame_parts.append(same("brake", box("brake", (0.026, 0.030, 0.007), orange, at=(x, wy + 0.036, 0.083), turn=(-18, 0, 0))))
    # The lock that keeps the halves up: a slotted stay on each end, with an orange handle.
    for way in (-1, 1):
        frame_parts.append(sweep("stay", [(x + s * 0.026, HINGE_Y, 0.90), (x + s * 0.026, HINGE_Y + way * 0.062, 0.66)], rect(0.006, 0.020, 0.002, 1), bolt, up=(0, 1, 0)))
    frame_parts.append(same("lock", cylinder("lock", 0.017, 0.022, orange, sides=12, axis="x", at=(x + s * 0.036, HINGE_Y, 0.90))))
    frame_parts.append(same("locklever", box("lever", (0.010, 0.020, 0.085), orange, at=(x + s * 0.044, HINGE_Y, 0.865))))
for way in (1, -1):
    frame_parts.append(same("pin", cylinder("pin", 0.0058, 1.42, bolt, sides=8, axis="x", at=(0, HINGE_Y + way * APART, HINGE_H))))
for s in (-1, 1):
    for u in (0.20, 0.62):
        frame_parts.append(same("yoke", box("yoke", (0.012, 0.058, 0.022), tube, at=(s * (u + 0.034), HINGE_Y, HINGE_H))))
for o in frame_parts:
    weigh(o, 0.55)

# The bag with the net and the balls, hung over the top edge on the reader's left.
MESHES = 14
BAG_X, BAG_Y, BAG_H = 0.50, 0.302, 1.375
bag = []


def ring_at(depth):
    """The bag's outline at this depth: narrower and rounder towards the bottom."""
    t = depth / 0.30
    k = 1.0 - 0.10 * t - 0.42 * max(t - 0.72, 0) ** 1.0 * 1.6
    w, d = 0.250 * k, 0.074 * (1.0 + 0.10 * math.sin(math.pi * min(t, 1.0))) * (k ** 0.5)
    outline = [Vector(p) for p in rect(w, d, d * 0.42, 5)]
    steps = [(b - a).length for a, b in zip(outline, outline[1:] + outline[:1])]
    out, k, gone = [], 0, 0.0
    for i in range(MESHES):  # As many points as the net has meshes, evenly spread.
        goal = sum(steps) * i / MESHES
        while gone + steps[k] < goal:
            gone += steps[k]
            k += 1
        out.append(tuple(outline[k].lerp(outline[(k + 1) % len(outline)], (goal - gone) / steps[k])))
    return out


hoop = [Vector((BAG_X + x, BAG_Y + 0.040 + y, BAG_H)) for x, y in ring_at(0)]
bag.append(sweep("hoop", hoop, [(0.005 * math.cos(2 * math.pi * k / 6), 0.005 * math.sin(2 * math.pi * k / 6)) for k in range(6)], orange, closed=True, up=(0, 0, 1)))
rows = 6
count = len(hoop)
deep = [0.30 * r / rows for r in range(rows + 1)]


def bag_point(r, i, shift):
    ring = ring_at(deep[r])
    a, b = Vector(ring[int(i) % count]), Vector(ring[(int(i) + 1) % count])
    p = a.lerp(b, 0.5) if shift else a
    return Vector((BAG_X + p.x, BAG_Y + 0.040 + p.y, BAG_H - deep[r]))


strand = [(0.0011, 0.0), (-0.00055, 0.00095), (-0.00055, -0.00095)]
for i in range(count):
    for way in (0, 1):  # Two threads that zigzag down and cross each other.
        path = [bag_point(r, i - (way if r % 2 else 0), r % 2 == 1) for r in range(rows + 1)]
        bag.append(weigh(sweep("strand", path, strand, netting, up=(0, 1, 0), caps=False, smooth=180), 0.25))
floor_ring = [bag_point(rows, i, False) for i in range(count)]
floor_ring.append(Vector((BAG_X, BAG_Y + 0.040, BAG_H - 0.318)))
for way in (1, -1):  # Seen through the net from above, and from below.
    bag.append(weigh(from_mesh("bottom", [p + Vector((0, 0, 0.0003 * way)) for p in floor_ring], [(i, (i + 1) % count, count)[::way] for i in range(count)], cloth), 0.4))
for x, z, dy, m in ((-0.052, 0.250, 0.006, ball_orange), (-0.004, 0.262, -0.008, ball_white), (0.046, 0.252, 0.008, ball_white), (-0.026, 0.212, -0.004, ball_white), (0.024, 0.214, 0.006, ball_orange)):
    bag.append(weigh(sphere("ball", 0.020, m, sides=10, rings=6, at=(BAG_X + x, BAG_Y + 0.040 + dy, BAG_H - z)), 0.7))
# The net, rolled up around its two posts, looks out on top.
bag.append(weigh(lathe("roll", [(0.0, -0.085), (0.021, -0.085), (0.023, -0.078), (0.023, 0.078), (0.021, 0.085), (0.0, 0.085)], cloth, sides=12, axis="x", at=(BAG_X, BAG_Y + 0.040, BAG_H - 0.024)), 0.7))
for dx in (-0.045, 0.045):
    bag.append(lathe("band", [(0.0232, -0.010), (0.0245, -0.008), (0.0245, 0.008), (0.0232, 0.010)], line, sides=12, axis="x", at=(BAG_X + dx, BAG_Y + 0.040, BAG_H - 0.024)))
for dx in (-0.016, 0.018):
    bag.append(cylinder("netpost", 0.0060, 0.225, tube, sides=10, axis="x", at=(BAG_X + dx, BAG_Y + 0.040 + (0.026 if dx > 0 else -0.026), BAG_H - 0.018)))
for dx in (-0.085, 0.085):  # Straps over the edge of the table.
    bag.append(sweep("strap", smooth_path([(BAG_X + dx, BAG_Y + 0.004, BAG_H - 0.004), (BAG_X + dx, 0.268, 1.430), (BAG_X + dx, 0.2585, HINGE_H + 0.000), (BAG_X + dx, 0.246, HINGE_H + 0.0085), (BAG_X + dx, 0.226, HINGE_H + 0.0075)], 3),
                     [(-0.011, -0.0011), (0.011, -0.0011), (0.011, 0.0011), (-0.011, 0.0011)], netting, up=(0, 1, 0)))
frame_node = fuse("Frame", frame_parts + bag, table)

# ===================================================== The rack =====================================================
rack = empty("Rack")
pool = empty("RackPool", parent=rack)
LOW, TOP, BOARD_Y = 1.552, 2.052, 0.046
MIDDLE = (LOW + TOP) / 2
W = 1.500
HOLE_L, HOLE_R = (-0.525, 1.8925, 0.400, 0.270), (0.525, 1.8925, 0.400, 0.270)  # u, h, wide, high.
SIGN_H = 1.893


def board(name, w, h, holes, thick=0.046, r=0.055):
    return plate(name, rect(w, h, r, 6), thick, shell, bevel=0.007, segments=2, holes=[rect(a, b, 0.030, 4, at=at) for at, a, b in holes])


parts = [front(board("board", W, TOP - LOW, [((u, h - MIDDLE), w, hh) for u, h, w, hh in (HOLE_L, HOLE_R)]), 0, MIDDLE, 0.0)]
for u, h, w, hh in (HOLE_L, HOLE_R):
    parts.append(weigh(front(pane("floor", rect(w + 0.02, hh + 0.02, 0.035, 2), recess), u, h, 0.012), 0.6))


def bracket(u):
    """Holds the rack to the wall: a plate with two bolts on a rubber pad, and two arms of steel, folded in at their lower edge."""
    mid, out = MIDDLE - 0.010, []
    out.append(front(plate("pad", rect(0.156, 0.316, 0.016, 2), 0.006, rubber), u, mid, WALL))
    out.append(front(plate("wallplate", rect(0.146, 0.306, 0.012, 2), 0.006, tube, bevel=0.0018, segments=1), u, mid, WALL + 0.006))
    for s in (-1, 1):  # An arm: high at the wall, lower at the rack, with an opening that makes it lighter.
        outline = round_profile([(WALL + 0.010, -0.130), (TRAY, -0.085), (TRAY, 0.120), (WALL + 0.010, 0.140)], 0.008, 1)
        hole = round_profile([(WALL + 0.034, -0.082), (TRAY - 0.024, -0.052), (TRAY - 0.024, 0.076), (WALL + 0.034, 0.090)], 0.014, 1)
        out.append(plate("arm", outline, 0.004, tube, holes=[hole], at=(-u + s * 0.042 - 0.002, 0, mid), turn=(90, 0, 90)))
        out.append(box("fold", (0.022, 0.112, 0.004), tube, at=(-u + s * 0.033, (WALL + TRAY) / 2 + 0.004, mid - 0.107), turn=(21, 0, 0)))
    for s in (-1, 1):
        out.append(lathe("wallbolt", [(0.0085, 0.0), (0.0085, 0.006), (0.0068, 0.008), (0.0, 0.008)], bolt, sides=6, axis="y", smooth=30, at=(-u + s * 0.058, WALL + 0.012, mid + s * 0.125)))
    return out


# Behind the board a shallow tray with the wires of the sign, and brackets from there to the wall, or into it where the wall leans.
WALL, TRAY = -0.157, -0.028
tray = front(plate("tray", rect(W - 0.075, TOP - LOW - 0.075, 0.040, 3), 0.030, dark, bevel=0.007, segments=2), 0, MIDDLE, TRAY)
parts.append(weigh(drop_faces(tray, lambda f: f.normal.z > 0.9), 0.3))
for u in (-0.545, 0.545):
    parts += [weigh(same(f"bracket {k}", o), 0.7) for k, o in enumerate(bracket(u))]
wire = smooth_path([(-0.655, TRAY + 0.006, 1.655), (-0.660, TRAY - 0.030, 1.648), (-0.672, -0.085, 1.612), (-0.680, -0.125, 1.618), (-0.682, WALL, 1.630)], 2)
parts.append(weigh(sweep("wire", wire, [(0.0055 * math.cos(math.pi * k / 3), 0.0055 * math.sin(math.pi * k / 3)) for k in range(6)], rubber, up=(1, 0, 0), smooth=70), 0.5))
parts.append(lathe("gland", [(0.017, 0.0), (0.016, 0.005), (0.006, 0.012)], bolt, sides=10, axis="y", at=(-0.682, WALL, 1.630)))
# Screws, an orange line, and what hangs there in small words in front of it.
parts += bolts([(s * (W / 2 - 0.030), h) for s in (-1, 1) for h in (LOW + 0.030, TOP - 0.030)], BOARD_Y)
STRIPE_H = 1.7435
for u0, u1 in ((-0.638, -0.330), (0.392, 0.700)):
    parts.append(front(pane("stripe", rect(u1 - u0, 0.006, 0.0025, 1), orange), (u0 + u1) / 2, STRIPE_H, BOARD_Y + 0.0005))
WORD = 0.0256  # So its capitals are 14 mm high.
parts.append(weigh(words("BATS", WORD, ink, -0.670, STRIPE_H, BOARD_Y + 0.0005, BOLD), 1.2))
# The sign: a frame that stands out, a dark glass, two small pictures beside the names, and at its right end the key for the room.
SIGN_Y = BOARD_Y + 0.012
KEY_U, KEY_H, KEY = 0.2525, SIGN_H - 0.043, 0.060
frame_out = rect(0.610, 0.276, 0.026, 4)
parts.append(front(plate("sign", frame_out, 0.013, shell, bevel=0.004, segments=1, holes=[rect(0.486, 0.150, 0.012, 3, at=(-0.040, -0.043)), rect(KEY + 0.006, KEY + 0.006, 0.010, 3, at=(KEY_U, -0.043))]),
                   0, SIGN_H, SIGN_Y - 0.013))
parts.append(front(pane("glass", rect(0.492, 0.156, 0.012, 2), glass), -0.040, SIGN_H - 0.043, SIGN_Y - 0.0055))
parts.append(front(pane("well", rect(KEY + 0.010, KEY + 0.010, 0.010, 1), dark), KEY_U, KEY_H, SIGN_Y - 0.0095))
parts.append(front(plate("name", rect(0.566, 0.064, 0.012, 3), 0.0025, dark), 0, SIGN_H + 0.082, SIGN_Y - 0.0004))
NAME_Y = SIGN_Y + 0.0021
parts += bolts([(s * 0.294, SIGN_H + z) for s in (-1, 1) for z in (0.127, -0.127)], SIGN_Y, 0.0038)


def fork(u, h, y0, reach, m=bolt):
    """Holds a bat by its neck: the blade lies on two round pins, the handle hangs between them."""
    out = [front(plate("base", rect(0.074, 0.030, 0.012, 2), 0.006, shell, bevel=0.0018, segments=1), u, h, y0)]
    for s in (-1, 1):
        x = -u + s * 0.0270
        out.append(sweep("pin", [(x, y0 + 0.004, h), (x, y0 + reach, h), (x, y0 + reach + 0.006, h + 0.009)], [(0.0045 * math.cos(math.pi * k / 4), 0.0045 * math.sin(math.pi * k / 4)) for k in range(8)], m, up=(0, 0, 1)))
        out.append(lathe("sleeve", [(0.0046, 0.0), (0.0066, 0.001), (0.0066, 0.023), (0.0046, 0.024)], rubber, sides=8, axis="y", at=(x, y0 + reach - 0.030, h)))
    return [same(f"batfork {k}", o) for k, o in enumerate(out)]


# The bats. Where the pins touch the blade its edge is this far below its middle.
PIN = 0.0270
edge = blade_edge(720)
under = min(z for x, z in edge if abs(abs(x) - PIN) < 0.0006)
BAT_H, BAT_Y, BAT_U = 1.925, 0.100, (-0.620, -0.430)
for u in BAT_U:
    parts += fork(u, BAT_H + under - 0.0066, 0.012, BAT_Y - 0.012 - 0.003)
rack_node = fuse("Board", parts, rack)


def cradle(u, seats, y0, axis_y):
    """An arm with open hooks for the cues, lined with rubber. seats: how high the lowest point of each cue is."""
    out = []
    low, high = min(seats) - 0.034, max(seats) + 0.040
    out.append(same("rail", front(plate("rail", rect(0.030, high - low, 0.010, 2), 0.008, shell, bevel=0.002, segments=1), u, (low + high) / 2, y0)))
    out += bolts([(u, low + 0.010), (u, high - 0.010)], y0 + 0.008, 0.0042)
    for h in seats:
        path = [(y0 + 0.006, h - 0.0060), (axis_y - 0.034, h - 0.0060)]
        path += [(axis_y + 0.0215 * math.sin(a), h + 0.0170 - 0.0225 * math.cos(a)) for a in [math.radians(-28 + 100 * k / 4) for k in range(5)]]
        path.append((axis_y + 0.0235, h + 0.021))
        pts = [Vector((-u, y, z)) for y, z in path]
        out.append(same("hook", sweep("hook", pts, round_profile([(-0.011, -0.0035), (0.011, -0.0035), (0.011, 0.0035), (-0.011, 0.0035)], 0.002, 1), tube, up=(0, 0, 1))))
        inner = [Vector((-u, axis_y + 0.0180 * math.sin(a), h + 0.0170 - 0.0182 * math.cos(a))) for a in [math.radians(-55 + 125 * k / 6) for k in range(7)]]
        out.append(same("hooklining", sweep("lining", inner, [(-0.0095, -0.0012), (0.0095, -0.0012), (0.0095, 0.0012), (-0.0095, 0.0012)], lining, up=(0, 0, 1))))
    return out


SEATS, HOLD, CUE_Y = (1.592, 1.681), 0.43, 0.126
parts = cradle(-HOLD, SEATS, BOARD_Y, CUE_Y) + cradle(HOLD, SEATS, BOARD_Y, CUE_Y)
# The triangle hangs on a peg, the chalk lies on a small shelf inside it.
RACK_U, RACK_TOP = 0.525, 2.022
tri = triangle("triangle", mat("rose"), segments=4, around=1)
grain(tri, (1, 0.35, 0))
# It lies in x and y with its first ball at the origin: put up, that corner on top.
tri.data.transform(Matrix(((1, 0, 0, 0), (0, 0, 1, 0), (0, -1, 0, -(0.0286 + 0.012)), (0, 0, 0, 1))))
tri.location = (-RACK_U, 0.030, RACK_TOP)
parts.append(tri)
parts.append(cylinder("peg", 0.006, 0.060, bolt, sides=10, axis="y", at=(-RACK_U, 0.041, RACK_TOP - 0.0185)))
parts.append(lathe("pegend", [(0.0, 0.006), (0.0085, 0.005), (0.0095, 0.002), (0.0095, -0.002), (0.006, -0.004)], orange, sides=10, axis="y", at=(-RACK_U, 0.073, RACK_TOP - 0.0185)))
parts.append(box("shelf", (0.082, 0.046, 0.007), shell, bevel=0.002, segments=1, at=(-RACK_U, 0.034, 1.836)))
chalk_blue, chalk_paper = Mat("chalk", (0.10, 0.34, 0.62), rough=0.9, dirt=0.2), Mat("paper", (0.03, 0.10, 0.23), rough=0.6, dirt=0.2)
for k, dx in enumerate((-0.019, 0.017)):
    parts.append(box("chalk", (0.022, 0.022, 0.0075), chalk_blue, bevel=0.001, segments=1, at=(-RACK_U + dx, 0.036, 1.836 + 0.0035 + 0.0182), turn=(0, 0, 8 - 21 * k)))
    parts.append(box("paper", (0.0224, 0.0224, 0.0150), chalk_paper, at=(-RACK_U + dx, 0.036, 1.836 + 0.0035 + 0.0075), turn=(0, 0, 8 - 21 * k)))
parts.append(weigh(words("CUES", WORD, ink, 0.360, STRIPE_H, BOARD_Y + 0.0005, BOLD), 1.2))
pool_node = fuse("PoolRack", parts, pool)

empty("Display", (0.040, SIGN_Y - 0.0042, SIGN_H - 0.043), rack)

# The key for the surroundings, once for the rack and once for the sign over the doorway. Its own y points into the wall.
STANDS_OUT = 0.004  # RadioFace.KeyStandsOut


def room_key(front_name, place, parent):
    at = empty(front_name + "KeyRoom", place, parent, (0, 0, 180))
    if not front_name:
        cap = box("RoomCap", (KEY, 0.012, KEY), dark, bevel=0.0022, segments=2)
        cap.data.transform(Matrix.Translation((0, 0.006 - STANDS_OUT, 0)))
        drop_faces(cap, lambda f: f.normal.y > 0.9)
        fuse("RoomCap", [cap])
        # The picture: a room, as you look into it, with a lamp in it.
        picture, y = [], -STANDS_OUT - 0.0004
        big, small, thick = [(-0.021, -0.016), (0.021, -0.016), (0.021, 0.016), (-0.021, 0.016)], [(-0.010, -0.006), (0.010, -0.006), (0.010, 0.008), (-0.010, 0.008)], 0.0009
        for a, b in [*zip(big, big[1:] + big[:1]), *zip(small, small[1:] + small[:1]), *zip(big, small)]:
            a, b = Vector(a), Vector(b)
            way = (b - a).normalized() * thick
            side = Vector((-way.y, way.x))
            a, b = a - way, b + way
            picture.append([a - side, b - side, b + side, a + side])
        picture.append([Vector((0.004 * math.cos(math.pi * k / 4), 0.0115 + 0.0016 * math.sin(math.pi * k / 4))) for k in range(8)])
        verts, faces = [], []
        for quad in picture:
            faces.append(tuple(range(len(verts), len(verts) + len(quad))))
            verts += [(p.x, y, p.y) for p in quad]
        drawn = from_mesh("RoomPicture", verts, faces, sheet)
        # The light around it lies on the sign.
        rim, inner = rect(KEY + 0.014, KEY + 0.014, 0.013, 3), rect(KEY + 0.007, KEY + 0.007, 0.0105, 3)
        n = len(rim)
        light = from_mesh("RoomRing", [(x, -0.0005, z) for x, z in rim + inner], [(k, (k + 1) % n, n + (k + 1) % n, n + k) for k in range(n)], ring)
        for o in (drawn, light):
            for p in o.data.polygons:
                if p.normal.y > 0:
                    p.flip()
            o["skipbake"] = 1
        KEYS.update(RoomCap=cap, RoomPicture=drawn, RoomRing=light)
    made = {}
    for name, first in KEYS.items():
        o = first if not front_name else link(bpy.data.objects.new(front_name + name, first.data))
        if front_name and first.get("skipbake"):
            o["skipbake"] = 1
        made[name] = o
        o.parent = made["RoomCap"] if name == "RoomPicture" else at
    return made["RoomCap"]


KEYS = {}
room_cap = room_key("", (-KEY_U, SIGN_Y, KEY_H), rack)

# ================================================= Bats and cues on it ==============================================
bat_mats = {"r": mat("redrubber"), "d": mat("darkrubber")}


def wall_bat(name, stripe, place, turned_round):
    back_side = hanging_rubber(bat_mats["d"])
    back_side.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
    wooden, band = bat_handle(mat(stripe), around=3, rings=6)
    parts = [same(f"bat {k}", o) for k, o in enumerate([*hanging_blade(), hanging_rubber(bat_mats["r"]), back_side, *wooden])] + [band]
    o = fuse(name, parts)
    o.location = place
    o.rotation_euler = (0, 0, math.pi if turned_round else 0)
    return o


bats = [wall_bat("Bat1", "stripeblue", (-BAT_U[0], BAT_Y, BAT_H), False), wall_bat("Bat2", "stripeorange", (-BAT_U[1], BAT_Y, BAT_H), True)]
cues = []
for k, seat in enumerate(SEATS):
    way = 1 if k == 0 else -1  # Where the thick end points: the first to the reader's left (+x), the second to the right.
    cue = hanging_cue(f"Cue{k + 1}", friend=k == 1)
    at = POOL_LONG / 2
    thin, thick = pool_radius(at - HOLD), pool_radius(at + HOLD) + 0.0006
    slope = math.atan2(thick - thin, 2 * HOLD)
    middle = Vector((0, CUE_Y, seat + (thin + thick) / 2 + 0.0002))
    along = Vector((way * math.cos(slope), 0, math.sin(slope)))
    side = Vector((0, 0, 1)).cross(along).normalized() * -1  # So that the cue's own z points up.
    m = Matrix((tuple(along.cross(Vector((0, 0, 1))).normalized()), tuple(along), tuple(along.cross(Vector((0, 0, 1))).normalized().cross(along)))).transposed().to_4x4()
    m.translation = middle - along * at
    cue.matrix_world = m
    cues.append(cue)

# =============================================== The version at the doorway =========================================
door = empty("Door")
door_pool = empty("DoorPool", parent=door)
DOOR_Y, PLATE_H = -0.100, 2.395
DOOR_KEY_U, DOOR_KEY_H = 0.258, PLATE_H - 0.036
parts = [front(plate("plate", rect(0.640, 0.200, 0.030, 4), 0.030, shell, bevel=0.006, segments=2, holes=[rect(0.506, 0.104, 0.012, 3, at=(-0.042, -0.030)), rect(KEY + 0.006, KEY + 0.006, 0.010, 3, at=(DOOR_KEY_U, -0.036))]), 0, PLATE_H, DOOR_Y),
         front(pane("glass", rect(0.516, 0.114, 0.012, 2), glass), -0.042, PLATE_H - 0.030, DOOR_Y + 0.022),
         front(pane("well", rect(KEY + 0.010, KEY + 0.010, 0.010, 1), dark), DOOR_KEY_U, DOOR_KEY_H, DOOR_Y + 0.0205),
         front(plate("name", rect(0.590, 0.050, 0.012, 3), 0.0025, dark), 0, PLATE_H + 0.060, DOOR_Y + 0.0294)]
parts.append(weigh(front(plate("box", rect(0.560, 0.140, 0.020, 3), 0.072, dark, bevel=0.006, segments=2), 0, PLATE_H, DOOR_Y - 0.071), 0.4))
empty("DoorDisplay", (0.042, DOOR_Y + 0.0232, PLATE_H - 0.030), door)
room_key("Door", (-DOOR_KEY_U, DOOR_Y + 0.030, DOOR_KEY_H), door)
# The frame of the doorway leans. Its face is 0.15 wide, and its middle goes from (0.96, 0.30) to (0.675, 1.60), measured in the
# ship from the middle of the opening. The bats hang a little further out: they are as wide as the frame.
lean = lambda h: 0.960 - (h - 0.30) * (0.285 / 1.30)
DOOR_BATS = [(-lean(h) - 0.014, h) for h in (1.62, 1.28)]
for u, h in DOOR_BATS:
    parts += fork(u, h + under - 0.0066, DOOR_Y, 0.060)
door_node = fuse("DoorSign", parts, door)
for k, (u, h) in enumerate(DOOR_BATS):
    empty(f"DoorBat{k + 1}", (-u, DOOR_Y + 0.063, h), door, (0, 0, 180 * k))
low, high = 0.500, 1.905
foot, head = Vector((-lean(low), 0, low)), Vector((-lean(high), 0, high))
along = (foot - head).normalized()  # From the tip, which is on top, to the thick end.
across = Vector((0, 1, 0)).cross(along).normalized()
parts = []
for k in range(2):
    off = across * (0.036 if k else -0.036)
    centre = (foot + head) / 2 + off
    tip = centre - along * (POOL_LONG / 2)
    m = Matrix((tuple(across), tuple(along), tuple(across.cross(along)))).transposed().to_4x4()
    m.translation = tip + Vector((0, DOOR_Y + 0.062, 0))
    if m.determinant() < 0:
        raise SystemExit("the cue would be mirrored")
    e = empty(f"DoorCue{k + 1}", parent=door)
    e.matrix_local = m
    for at in (0.30, 1.12):  # Two clips of spring steel for each cue, open to the room.
        r = pool_radius(at) + 0.0012
        c = m @ Vector((0, at, 0))
        arc = [(r * math.sin(a), r * math.cos(a)) for a in [math.radians(35 + 290 * j / 11) for j in range(12)]]
        frame_ = m.to_3x3()
        out_way = Vector((0, 1, 0))
        path = [c + across * s + out_way * t for s, t in arc]
        parts.append(sweep("clip", path, [(-0.009, -0.0011), (0.009, -0.0011), (0.009, 0.0011), (-0.009, 0.0011)], bolt, up=tuple(out_way)))
        stem = c - out_way * r
        parts.append(cylinder("stem", 0.006, 0.062 - r, bolt, sides=10, axis="y", at=(c.x, DOOR_Y + (0.062 - r) / 2, c.z)))
        parts.append(same("clipfoot", cylinder("foot", 0.016, 0.006, shell, bevel=0.002, sides=16, segments=1, axis="y", at=(c.x, DOOR_Y + 0.003, c.z))))
door_pool_node = fuse("DoorClips", parts, door_pool)

# ================================================ The glowing names =================================================


def icon_bat(u, h, y, k):
    outline = [(x * k, z * k) for x, z in blade_edge(28)]
    grip = [(-0.013 * k, -0.075 * k), (-0.016 * k, -0.150 * k), (0.016 * k, -0.150 * k), (0.013 * k, -0.075 * k)]
    a = from_mesh("i", [(x, z, 0) for x, z in outline], [tuple(reversed(range(28)))], sheet)
    b = from_mesh("i", [(x, z, 0) for x, z in grip], [(0, 1, 2, 3)], sheet)
    c = from_mesh("i", [(0.105 * k + 0.030 * k * math.cos(2 * math.pi * i / 16), -0.060 * k + 0.030 * k * math.sin(2 * math.pi * i / 16), 0) for i in range(16)], [tuple(range(16))], sheet)
    out = []
    for o in (a, b, c):
        for p in o.data.polygons:
            if p.normal.z < 0:
                p.flip()
        turn = Matrix.Rotation(math.radians(-24), 4, "Z") if o is not c else Matrix.Identity(4)
        o.data.transform(turn)
        out.append(front(o, u, h + 0.030 * k, y))
    return out


def icon_ball(u, h, y, r):
    """A ball with an 8 in a round window."""
    verts, faces, n = [], [], 28
    for a, b in ((0.52, 1.0),):
        for i in range(n):
            c, s = math.cos(2 * math.pi * i / n), math.sin(2 * math.pi * i / n)
            verts += [(a * r * c, a * r * s, 0), (b * r * c, b * r * s, 0)]
        faces += [(2 * i, 2 * i + 1, 2 * ((i + 1) % n) + 1, 2 * ((i + 1) % n)) for i in range(n)]
    return [front(from_mesh("i", verts, faces, sheet), u, h, y), words("8", r * 1.05, sheet, u, h, y)]


def names(node, h, y, k, tennis_u, pool_u, tennis_parent, pool_parent):
    a = [words("TABLE TENNIS", 0.044 * k, sheet, tennis_u, h, y)] + icon_bat(tennis_u - 0.146 * k, h, y, 0.17 * k)
    b = [words("POOL", 0.044 * k, sheet, pool_u, h, y)] + icon_ball(pool_u - 0.066 * k, h, y, 0.0155 * k)
    return [fuse(node + "Tennis", a, tennis_parent), fuse(node + "Pool", b, pool_parent)]


glow = names("Name", SIGN_H + 0.081, NAME_Y + 0.0006, 1.0, -0.070, 0.190, rack, pool)
glow += names("DoorName", PLATE_H + 0.0592, DOOR_Y + 0.0294 + 0.0029, 0.92, -0.070, 0.190, door, door_pool)
for o in glow:
    o["skipbake"] = 1

baked = [front_half, back_half, frame_node, rack_node, pool_node, door_node, door_pool_node, room_cap, *bats, *cues]
k_of = {front_half: 1.0, back_half: 0.5, frame_node: 1.0, rack_node: 1.0, pool_node: 1.0, door_node: 0.6, door_pool_node: 0.5, room_cap: 1.5, bats[0]: 1.9, bats[1]: 1.9, cues[0]: 1.3, cues[1]: 1.3}
for o, k in k_of.items():
    for v in o.data.attributes["texels"].data:
        v.value *= k
for o in (rack_node, pool_node, door_node, door_pool_node):  # Nobody sees these from behind.
    weigh_hidden(o, (0, -1, 0), 0.1, 0.5)

VIEWS = {"all": ((0.35, 2.3, 1.56), (0, 0, 1.13)), "rack": ((0.0, 1.05, 1.56), (0, 0, 1.80)), "left": ((1.35, 1.15, 1.5), (0.3, 0.1, 1.5)), "right": ((-0.75, 0.75, 1.62), (-0.45, 0, 1.80)),
         "bats": ((0.55, 0.62, 1.60), (0.52, 0.05, 1.84)), "side": ((1.75, 0.55, 1.0), (0.5, 0.2, 0.75)), "wheels": ((1.35, 1.0, 0.45), (0.55, 0.2, 0.25)), "bag": ((0.75, 0.95, 1.45), (0.5, 0.3, 1.25))}
DOOR_VIEWS = {"door": ((0.0, 2.6, 1.56), (0, 0, 1.40)), "doorcues": ((-0.35, 0.9, 1.5), (-0.8, 0, 1.35)), "doorbats": ((0.45, 0.75, 1.55), (0.72, 0, 1.42)), "doorsign": ((0.0, 1.2, 1.7), (0, 0, 2.36))}
SHINE = [1.0, 0.80, 0.52, 1.0]


def show_door(on):
    for top in (table, rack):
        for o in [top, *top.children_recursive]:
            o.hide_render = on
    for o in [door, *door.children_recursive]:
        o.hide_render = not on
    for k in range(2):
        for o, name in ((bats[k], f"DoorBat{k + 1}"), (cues[k], f"DoorCue{k + 1}")):
            HOME.setdefault(o, o.matrix_world.copy())
            bpy.context.view_layer.update()
            o.matrix_world = bpy.data.objects[name].matrix_world.copy() if on else HOME[o]


HOME = {}


def pictures(folder, stage, baked_too):
    lamp = bpy.data.materials.new("lamp")
    lamp.use_nodes = True
    b = next(n for n in lamp.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    b.inputs["Emission Color"].default_value = (1.0, 0.62, 0.25, 1)
    b.inputs["Emission Strength"].default_value = 1.6
    for on, views in ((False, VIEWS), (True, DOOR_VIEWS)):
        show_door(on)
        preview(folder, views, baked=baked_too and not on, name=stage, lens=28)
        for o in glow:
            o.data.materials[0] = lamp
        for o in [o for o in bpy.context.scene.objects if o.type in ("LIGHT", "CAMERA")]:
            bpy.data.objects.remove(o, do_unlink=True)


if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "gameswall")
    os.makedirs(folder, exist_ok=True)
    tris = sum(len(p.vertices) - 2 for o in mesh_objects() for p in o.data.polygons)
    for o in mesh_objects():
        print("HB", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons))
    print("HB triangles", tris)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "shape.blend"), compress=True)
    pictures(folder, "shape", False)
else:
    looks = {"main": {"kind": 0, "set": "main", "quality": 78, "shrink_normal": 2, "shrink_data": 2, "quality_data": 64, "quality_normal": 80},
             "light": {"kind": 1, "set": "", "color": SHINE}, "ring": {"kind": 1, "set": "", "color": [0.35, 0.85, 1.0, 1.0]}}
    folder = finish("gameswall", baked, size=2048, samples=96, apart=[table, pool, room_cap, *bats, *cues, door], looks=looks, materials={"sheet": "light", "ring": "ring"}, ao_distance=0.10, most=0.62, grid=16)
    pictures(folder, "view", True)
