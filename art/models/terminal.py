"""The terminal of the ship's stores: a housing around the panel with the words, an alcove that shows the thing you chose, and
one big button that puts the bag away. Three of them hang in the ship; what holds them slides, so one model suits every wall.

The origin is the middle of the panel, which the plugin draws; the reader stands at -y. All of it hangs on Frame:

Frame                     the housing, the box of the alcove behind it, two sleeves for the feet
  Back                    its back, which hardly anybody sees
  Alcove                  the lip around the mouth and everything in it; its light is painted on and can be turned down
  Plate                   turns about the up axis; its top is what a thing stands on
  ShutterUp, ShutterDown  slide TRAVEL up and down, behind the shell
  Button                  goes PRESS in
  Ring, Glow, Slot        shine: around the button; over the mouth, in its ceiling and under the plate; under the panel
  Foot                    on the wall: its origin is the wall's face
  Middle                  the tubes between Frame and Foot: always half as far away as the wall
  Cable                   drawn for a wall that is WALL away; for a nearer one it is squeezed along y
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

OPEN = (0.834, 0.674)                  # What is seen of the panel, which is 0.84 x 0.68.
LEFT, RIGHT, TOP, LOW = -0.455, 0.715, 0.374, -0.428
FRONT, BACK = -0.014, 0.027
WALL = 0.349                           # The farthest of the three walls. The others are 0.230 and 0.158 away.
MOUTH = (0.465, 0.685, -0.120, 0.140)  # x and z of the alcove's opening.
MX, MZ = 0.575, 0.010                  # Its middle.
DEEP, OUT = 0.1455, 0.152              # Its back wall, and the back of the box around it.
AXIS, STAND, DISC = 0.0735, -0.098, 0.064  # The plate: how deep its middle lies, its top, its radius.
SHUT, TRAVEL = 0.004, 0.132            # The shutters: the middle of their thickness, and how far each one slides.
KNOB = (0.475, 0.675, -0.395, -0.285)  # The button.
PROUD, PRESS = 0.014, 0.008

reset()
SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")
# No bare metal at the edges of the first three: where they meet other parts it would only look like smears.
white = Mat("white", (0.62, 0.62, 0.59), rough=0.42, dirt=0.55, dirt_size=0.02, hammer=0.04)
dark = Mat("dark", (0.030, 0.034, 0.039), rough=0.50, dirt=0.35)
paint = Mat("paint", (0.058, 0.068, 0.078), rough=0.45, wear=0.5, wear_size=0.003, wear_color=(0.42, 0.43, 0.44), dirt=0.5, dirt_size=0.03, hammer=0.06)
blind = Mat("blind", (0.105, 0.115, 0.125), rough=0.40, dirt=0.6, dirt_size=0.008, grain=0.10)
orange = Mat("orange", (0.72, 0.165, 0.018), rough=0.46, wear=0.4, wear_size=0.002, wear_color=(0.35, 0.33, 0.31), dirt=0.5)
rubber = Mat("rubber", (0.022, 0.023, 0.025), rough=0.72, grain=0.12, dirt=0.3)
steel = Mat("steel", (0.44, 0.45, 0.47), metal=1.0, rough=0.36, grain=0.12, dirt=0.6)
fin = Mat("fin", (0.036, 0.042, 0.050), rough=0.42, wear=0.35, wear_size=0.0012, wear_color=(0.16, 0.17, 0.18), wear_metal=0.6, dirt=0.4, dirt_size=0.012)
hole = Mat("hole", (0.006, 0.006, 0.007), rough=0.8, dirt=0)
ink = Mat("ink", (0.02, 0.022, 0.025), rough=0.6, dirt=0)
stripe = Mat("stripe", (0.72, 0.165, 0.018), rough=0.5, dirt=0)
chalk = Mat("chalk", (0.90, 0.90, 0.87), rough=0.5, dirt=0)
LIT = {"slot": (0.30, 0.85, 1.0), "glow": (0.62, 0.92, 1.0), "ring": (0.85, 0.95, 1.0)}
lit = {name: Mat(name, color, dirt=0, grain=0) for name, color in LIT.items()}


# ---------- Tools ----------

def rect(x0, x1, y0, y1, r, segments=5):
    return round_profile([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], r, segments)


def around(box_, by, r, segments=5):
    """The outline of a box, so much farther out all around."""
    return rect(box_[0] - by, box_[1] + by, box_[2] - by, box_[3] + by, r, segments)


def flat(name, outline, thickness, mat, bevel=0.0, segments=2, holes=()):
    """The kit's plate, drawn a hundred times as large: it fills hollows and holes of a few millimetres."""
    grown = lambda points: [(x * 100, y * 100) for x, y in points]
    o = plate(name, grown(outline), thickness * 100, mat, bevel=bevel * 100, segments=segments, holes=[grown(h) for h in holes])
    o.data.transform(Matrix.Scale(0.01, 4))
    return o


def stand(o, front):
    """A plate that was drawn lying down, as (x, up), stands with its front this far along y."""
    o.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
    o.data.transform(Matrix.Translation((0, front - min(v.co.y for v in o.data.vertices), 0)))
    return o


def word(words, size, x, y, front, mat=ink, align="CENTER"):
    t = text("word", words, size, mat, font=SIGN, align=align)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(12), verts=bm.verts, edges=bm.edges)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(t.data)
    bm.free()
    t.location, t.rotation_euler = (x, front - 0.0002, y), (math.radians(90), 0, 0)
    return t


def skin(name, loops, mat, close=False, smooth=40):
    """A surface through outlines of equally many points, each [(x, up)...] at a depth y. The outlines run against the clock as
    the reader sees them. It shows its front to somebody who looks along the way in: inwards over the edge and down the hole.
    Walked the other way it is the outside of a box. close: the last outline is filled."""
    n, verts, faces = len(loops[0][0]), [], []
    for outline, y in loops:
        assert len(outline) == n
        verts += [(x, y, z) for x, z in outline]
    for i in range(len(loops) - 1):
        for k in range(n):
            m = (k + 1) % n
            faces.append((i * n + k, i * n + m, (i + 1) * n + m, (i + 1) * n + k))
    if close:
        faces.append(tuple(range((len(loops) - 1) * n, len(loops) * n)))
    return from_mesh(name, verts, faces, mat, smooth=smooth)


def lying(name, outline, z0, z1, mat, bevel=0.0, segments=1, holes=()):
    """A plate that lies, drawn as (x, y)."""
    o = flat(name, outline, z1 - z0, mat, bevel=bevel, segments=segments, holes=holes)
    o.data.transform(Matrix.Translation((0, 0, z0)))
    return o


def sheet(name, corners, mat):
    """One flat piece of light, its corners against the clock as seen from its front."""
    return from_mesh(name, corners, [tuple(range(len(corners)))], mat, smooth=None)


def child(name, objs, at=(0, 0, 0), under=None):
    """Joins parts that were built in their places to one thing whose origin is there."""
    o = join(name, objs)
    o.data.transform(Matrix.Translation(-Vector(at)))
    o.location = at
    o.parent = under
    return o


ox, oy = OPEN[0] / 2, OPEN[1] / 2
opening = rect(-ox, ox, -oy, oy, 0.010, 3)
POCKET = (0.458, 0.692, -0.258, 0.278)  # Where the shutters slide.
CAVE = (0.459, 0.691)                   # The alcove is a little wider than its mouth, so that its fins begin behind the edge.

# ---------- The housing ----------
shell = stand(plate("front", rect(LEFT, RIGHT, LOW, TOP, 0.046, 6), 0.0158, white, bevel=0.0045, segments=2,
                    holes=[rect(-ox - 0.010, ox + 0.010, -oy - 0.010, oy + 0.010, 0.018, 4), around(MOUTH, 0.004, 0.018)]), FRONT)


def seam(path, wide=0.0022, deep=0.0016, closed=False):
    """A thin joint in the white shell, as in the walls of the ship: cut in, with slanting sides."""
    path = [Vector((x, FRONT, z)) for x, z in path]
    tool = sweep("seam", path, [(-wide / 2 - 0.0004, 0.0004), (-wide / 4, -deep), (wide / 4, -deep), (wide / 2 + 0.0004, 0.0004)], ink, up=(0, -1, 0), closed=closed, smooth=None)
    before = sum(p.area for p in shell.data.polygons)
    bpy.context.view_layer.update()
    m = shell.modifiers.new("b", "BOOLEAN")
    m.object, m.operation, m.solver, m.material_mode = tool, "DIFFERENCE", "EXACT", "TRANSFER"
    apply(shell)
    bpy.data.objects.remove(tool, do_unlink=True)
    shade(shell, 40)
    assert abs(sum(p.area for p in shell.data.polygons) / before - 1) < 0.02, "the seam ate the shell"


# Around the alcove and around the button, with a step between them.
seam([(0.444, TOP + 0.01), (0.444, -0.236), (0.468, -0.260), (0.640, -0.260), (0.656, -0.244), (RIGHT + 0.01, -0.244)])
seam([(0.444, LOW - 0.01), (0.444, -0.284), (0.4675, -0.2605)])

cover = [(0.478, 0.200), (0.672, 0.200), (0.688, 0.216), (0.688, 0.316), (0.672, 0.332), (0.478, 0.332), (0.462, 0.316), (0.462, 0.216)]
seam(cover, 0.0018, 0.0014, closed=True)

parts = [
    shell,
    stand(plate("joint", rect(LEFT + 0.008, RIGHT - 0.008, LOW + 0.008, TOP - 0.008, 0.038), 0.0065, hole, holes=[around(POCKET, 0, 0.006, 2)]), 0.0015),
    stand(plate("mask", around(POCKET, 0.002, 0.006, 2), 0.0021, hole, holes=[around(MOUTH, 0.0005, 0.0145)]), 0.0061),
    # The dark edge around the panel, a little proud of the white.
    stand(plate("rim", rect(-ox - 0.011, ox + 0.011, -oy - 0.011, oy + 0.011, 0.019, 4), 0.020, dark, bevel=0.0022, segments=2, holes=[opening]), FRONT - 0.003),
    stand(plate("glass", rect(-ox - 0.004, ox + 0.004, -oy - 0.004, oy + 0.004, 0.012, 2), 0.001, hole), 0.0015),
    word("STORES", 0.031, -0.392, -0.3875, FRONT, align="LEFT"),
]
# Orange grips around the corners at the top, where one would take hold of it to turn it.
for s in (-1, 1):
    corner = [(LEFT - 0.004, 0.262), (LEFT - 0.004, TOP + 0.004), (LEFT + 0.098, TOP + 0.004), (LEFT + 0.098, TOP - 0.013), (LEFT + 0.013, TOP - 0.013), (LEFT + 0.013, 0.262)]
    far = 0 if s < 0 else LEFT + RIGHT  # Drawn near the middle: farther out the kit fills the hollow of the corner.
    turned = [(x * -s, z) for x, z in corner][::s]
    grip = stand(flat(f"corner{s}", round_profile(turned, [0.004, 0.046, 0.004, 0.003, 0.030, 0.003][::s], 5), 0.036, orange, bevel=0.003, segments=2), FRONT - 0.004)
    grip.location.x = far
    parts.append(grip)
def small_screw(name, radius, x, z):
    """The kit's screw with fewer corners."""
    head = cylinder(name, radius, 0.0030, steel, bevel=radius * 0.2, sides=14, segments=1, at=(x, FRONT - 0.0008, z), turn=(90, 0, 0))
    cut = lathe("cut", [(0, -0.003), (radius * 0.5, -0.003), (radius * 0.5, 0.003), (0, 0.003)], steel, sides=6, smooth=None, at=(x, FRONT - 0.0008 - 0.0025, z), turn=(90, 0, 0))
    return boolean(head, cut)


for k, (x, z) in enumerate([(LEFT + 0.024, LOW + 0.022), (0.423, LOW + 0.022)]):
    parts.append(screw(f"screw{k}", 0.0075, 0.004, steel, at=(x, FRONT - 0.001, z), turn=(90, 0, 0)))
parts += [small_screw(f"small{x}{z}", 0.0052, x, z) for x in (0.4770, 0.6730) for z in (0.2150, 0.3170)]
# The slot for the light under the panel, with a visor over it, and a row of holes for the air.
sx = 0.115
parts.append(stand(flat("slot", rect(-sx, sx, -0.397, -0.378, 0.0092, 5), 0.006, dark, bevel=0.0015, segments=1, holes=[rect(-sx + 0.005, sx - 0.005, -0.3925, -0.3825, 0.0048, 4)]), FRONT - 0.004))
parts.append(stand(flat("slotback", rect(-sx + 0.004, sx - 0.004, -0.394, -0.381, 0.005, 2), 0.0008, hole), FRONT - 0.0008))


def vents(x0, count, low, high):
    for k in range(count):
        x = x0 + 0.022 * k
        lean = (high - low) * 0.30
        parts.append(stand(plate(f"vent{x}", [(x - 0.0035, low), (x + 0.0035, low), (x + 0.0035 + lean, high), (x - 0.0035 + lean, high)], 0.0008, hole), FRONT - 0.0007))


vents(0.205, 9, -0.401, -0.374)
# Over the alcove the cover of the upper shutter, with the triangle that marks doors aboard. Under it: this is where a hand goes in.
tri = lambda size: [(MX + size * math.sin(a), 0.271 - size * math.cos(a)) for a in (0, 2 * math.pi / 3, 4 * math.pi / 3)]
parts.append(stand(flat("triangle", round_profile(tri(0.0300), 0.0022, 2), 0.0004, stripe, holes=[round_profile(tri(0.0205), 0.0010, 1)]), FRONT - 0.0003))
HAND = [(10, 0), (30, 0), (35.5, 13), (35.5, 36), (30, 36), (30, 23), (28.4, 23), (28.4, 43), (22, 43), (22, 23), (20.4, 23), (20.4, 46), (14, 46), (14, 23), (12.4, 23), (12.4, 41), (6, 41), (6, 18.5), (1.5, 25), (-4, 21), (4.5, 7)]
ROUND = [4, 4, 5, 2.7, 2.7, 0.7, 0.7, 3.1, 3.1, 0.7, 0.7, 3.1, 3.1, 0.7, 0.7, 3.1, 3.1, 1, 2.8, 2.8, 5]
hand = [(MX + (x - 16.5) * 0.00098, -0.2235 + y * 0.00098) for x, y in round_profile(HAND, ROUND, 2)]
parts.append(stand(flat("hand", hand, 0.0004, ink), FRONT - 0.0003))
for s in (-1, 1):
    x = MX + s * 0.046
    chevron = [(x - 0.013, -0.2060), (x, -0.1930), (x + 0.013, -0.2060), (x + 0.013, -0.1985), (x, -0.1855), (x - 0.013, -0.1985)]
    parts.append(stand(flat(f"chevron{s}", chevron, 0.0004, stripe), FRONT - 0.0003))
# A rubber edge under the lip.
parts.append(box("edge", (0.86, 0.034, 0.007), rubber, bevel=0.003, segments=2, at=((LEFT + RIGHT) / 2, 0.004, LOW - 0.002)))

# The box of the alcove, as one sees it from beside and from behind.
r = 0.024
hull = [(around((0.452, 0.698, -0.130, 0.150), -by, r - by * 0.6), y) for by, y in ((0, 0.020), (0, OUT - 0.010), (0.003, OUT - 0.003), (0.010, OUT))]
parts.append(skin("hull", [(o[::-1], y) for o, y in hull], paint, close=True))
for z in (-0.075, 0.095):
    for x in (0.4510, 0.6990):
        parts.append(box(f"strap{x}{z}", (0.006, OUT - 0.050, 0.018), white, bevel=0.0018, segments=1, at=(x, OUT / 2 + 0.004, z)))

# The dark collar around the button.
knob_hole = around(KNOB, 0.0055, 0.0235, 8)
parts.append(stand(flat("collar", around(KNOB, 0.0125, 0.0305, 8), 0.009, dark, bevel=0.0028, segments=2, holes=[knob_hole]), FRONT - 0.008))
parts.append(stand(flat("collarback", around(KNOB, 0.008, 0.026), 0.001, hole), FRONT - 0.0012))

# A white frame around the mouth that rises out of the shell.
M = lambda by: around(MOUTH, by, 0.014 + by, 7)
parts += [
    skin("bezel", [(M(0.0200), -0.0139), (M(0.0175), -0.0158), (M(0.0145), -0.0166), (M(0.0095), -0.0168), (M(0.0078), -0.0160), (M(0.0072), -0.0140)], white, smooth=60),
    skin("bezelgap", [(M(0.0076), -0.0142), (M(0.0058), -0.0142)], hole),
]
# The visor over it, with a light under its edge.
nose = [(-0.0130, 0.1790), (-0.0170, 0.1785), (-0.0262, 0.1680), (-0.0285, 0.1630), (-0.0285, 0.1585), (-0.0270, 0.1565), (-0.0180, 0.1475), (-0.0130, 0.1465)]
rows = []
for x, k in ((0.4640, 0.35), (0.4655, 0.72), (0.4700, 0.93), (0.4770, 1.0), (0.6730, 1.0), (0.6800, 0.93), (0.6845, 0.72), (0.6860, 0.35)):
    rows.append([(x, -0.013 + (y + 0.013) * k, 0.1465 + (z - 0.1465) * (0.80 + 0.20 * k)) for y, z in nose])
n = len(nose)
brow = from_mesh("brow", [p for row in rows for p in row], [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(rows) - 1) for k in range(n)]
                 + [tuple(range(n)), tuple(range((len(rows) - 1) * n, len(rows) * n))], white, smooth=50)
fix_normals(brow)
parts.append(brow)

# Two sleeves behind it, in which its feet slide.
SX, SZ, SLEEVE = 0.270, 0.140, 0.142
for s in (-1, 1):
    x = s * SX
    parts += [
        stand(plate(f"shoe{s}", rect(x - 0.060, x + 0.060, SZ - 0.105, SZ + 0.065, 0.022, 4), 0.010, paint, bevel=0.003, segments=1), BACK - 0.001),
        box(f"sleeve{s}", (0.050, SLEEVE - BACK, 0.050), white, bevel=0.006, segments=2, at=(x, (SLEEVE + BACK) / 2, SZ)),
        box(f"band{s}", (0.055, 0.020, 0.055), orange, bevel=0.004, segments=1, at=(x, SLEEVE - 0.012, SZ)),
    ]
    web = [(BACK + 0.004, SZ - 0.024), (BACK + 0.004, SZ - 0.092), (BACK + 0.016, SZ - 0.092), (SLEEVE - 0.030, SZ - 0.034), (SLEEVE - 0.030, SZ - 0.024)]
    o = flat(f"web{s}", web, 0.012, paint, bevel=0.0025, segments=1)  # Drawn as (y, up), and stood up along y.
    o.data.transform(Matrix(((0, 0, 1, x - 0.006), (1, 0, 0, 0), (0, 1, 0, 0), (0, 0, 0, 1))))
    parts.append(o)
    for px in (-0.047, 0.047):
        for pz in (-0.092, 0.052):
            parts.append(cylinder(f"nut{s}{px}{pz}", 0.0065, 0.006, steel, bevel=0.0010, sides=6, segments=1, smooth=30, axis="y", at=(x + px, BACK + 0.011, SZ + pz)))
CX, CZ = 0.100, 0.020                  # Where the cable comes out.
parts.append(cylinder("gland", 0.019, 0.016, paint, bevel=0.003, sides=12, segments=1, axis="y", at=(CX, BACK + 0.007, CZ)))
if "count" in ARGS:
    print("HB parts", sorted(((sum(len(p.vertices) - 2 for p in o.data.polygons), o.name) for o in parts), reverse=True)[:40])
frame = join("Frame", parts)
back = child("Back", [stand(plate("tray", rect(LEFT + 0.004, RIGHT - 0.004, LOW + 0.004, TOP - 0.004, 0.042), BACK - 0.0080, white, bevel=0.005, segments=2,
                                  holes=[rect(0.4555, 0.6945, -0.1265, 0.1465, 0.018, 4)]), 0.0080)], under=frame)
back["texels"] = 0.5

# ---------- The alcove ----------
inside = [
    # The lip: orange, round, and down into the hole as far as the shutters.
    skin("lip", [(M(0.0062), -0.0140), (M(0.0062), -0.0172), (M(0.0054), -0.0188), (M(0.0036), -0.0197), (M(0.0018), -0.0194), (M(0.0005), -0.0180), (M(0.0), -0.0160), (M(0.0), 0.0016)], orange, smooth=60),
]
# The wall with its fins, drawn from above: down the one side, around the back and up the other.
curve = 0.045
way = [(CAVE[0], 0.0080), (CAVE[0], DEEP - curve)]
way += [(CAVE[0] + curve - curve * math.cos(a), DEEP - curve + curve * math.sin(a)) for a in [math.pi / 2 * k / 10 for k in range(1, 11)]]
way += [(2 * MX - x, y) for x, y in reversed(way)]
long = [0.0]
for a, b in zip(way, way[1:]):
    long.append(long[-1] + math.dist(a, b))


def along(t):
    """A place on that line, and the way into the room there."""
    i = max(0, min(len(way) - 2, sum(1 for s in long if s <= t) - 1))
    a, b = Vector(way[i]), Vector(way[i + 1])
    d = (b - a).normalized()
    return a + d * (t - long[i]), Vector((d.y, -d.x))


FINS, DEPTH = 31, 0.0052
pitch, wall = long[-1] / FINS, []
for k in range(FINS):
    middle = (k + 0.5) * pitch
    for t, up in ((-0.0036, 0), (-0.0030, DEPTH - 0.0011), (-0.0019, DEPTH), (0.0019, DEPTH), (0.0030, DEPTH - 0.0011), (0.0036, 0)):
        p, n_ = along(middle + t)
        wall.append(p + n_ * up)
wall = [Vector(way[0])] + wall + [Vector(way[-1])]
FLOOR, SKY = -0.1220, 0.1410
nw = len(wall)
fins = from_mesh("fins", [(p.x, p.y, z) for z in (FLOOR, SKY) for p in wall], [(k, k + 1, nw + k + 1, nw + k) for k in range(nw - 1)], fin, smooth=35)
inside.append(fins)
# Its floor and its ceiling.
ring_ = [(p.x, p.y) for p in [Vector(q) for q in way]]
floor = from_mesh("floor", [(x, y, FLOOR) for x, y in ring_], [tuple(reversed(range(len(ring_))))], rubber)
ceiling = from_mesh("ceiling", [(x, y, SKY) for x, y in ring_], [tuple(range(len(ring_)))], fin)
look_out(floor, (0, 0, 1))
look_out(ceiling, (0, 0, -1))
inside += [floor, ceiling]
# The rubber mat has ribs on both sides of the plate.
BASE = DISC + 0.0065
for k in range(15):
    y = 0.0135 + 0.0086 * k
    gap = math.sqrt(max(0.0, (BASE + 0.004) ** 2 - (y - AXIS) ** 2))
    side = curve - math.sqrt(max(0.0, curve ** 2 - max(0.0, y + 0.003 - (DEEP - curve)) ** 2))
    a, b = CAVE[0] + side + 0.0075, MX - max(gap, 0.0)
    for s in (-1, 1):
        if b - a > 0.006:
            x0, x1 = (a, b) if s < 0 else (2 * MX - b, 2 * MX - a)
            foot_, head = [(x0, -0.0025), (x1, -0.0025), (x1, 0.0025), (x0, 0.0025)], [(x0 + 0.0008, -0.0014), (x1 - 0.0008, -0.0014), (x1 - 0.0008, 0.0014), (x0 + 0.0008, 0.0014)]
            inside.append(from_mesh(f"rib{k}{s}", [(x, y + d, FLOOR) for x, d in foot_] + [(x, y + d, FLOOR + 0.0026) for x, d in head], [(4, 5, 6, 7)] + [(i, (i + 1) % 4, 4 + (i + 1) % 4, 4 + i) for i in range(4)], rubber, smooth=None))
# The bearing that the plate turns on, with marks like those of an instrument.
# In front it is cut off flat, for there the lower shutter goes down.
NEAR = 0.0072


def cut_flat(o):
    """Takes away what lies in front of NEAR and closes the cut down to the floor."""
    o.data.transform(Matrix.Translation(o.location))
    o.location = (0, 0, 0)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    made = bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, NEAR, 0), plane_no=(0, -1, 0), clear_outer=True)
    line = sorted((v for v in made["geom_cut"] if isinstance(v, bmesh.types.BMVert)), key=lambda v: (round(v.co.x, 6), v.co.z if v.co.x < MX else -v.co.z))
    face = bm.faces.new(line)
    face.normal_update()
    if face.normal.y > 0:
        face.normal_flip()
    bm.to_mesh(o.data)
    bm.free()
    return o


inside.append(cut_flat(lathe("bearing", [(BASE + 0.0030, FLOOR), (BASE + 0.0030, -0.1190), (BASE + 0.0022, -0.1182), (DISC + 0.0040, -0.1182), (DISC + 0.0034, -0.1192), (DISC + 0.0004, -0.1192), (DISC - 0.0002, -0.1172), (DISC - 0.0060, -0.1172), (DISC - 0.0060, -0.1090), (DISC - 0.0140, -0.1090)], steel, sides=44, at=(MX, AXIS, 0))))
for k in range(36):
    a, big = 2 * math.pi * k / 36, k % 3 == 0
    r0, r1, w = BASE - (0.0018 if big else 0.0006), BASE + 0.0016, 0.0006 if big else 0.0004
    c, s_ = math.cos(a), math.sin(a)
    if AXIS + s_ * r1 < NEAR + 0.0010:
        continue
    inside.append(sheet(f"mark{k}", [(MX + c * q - s_ * h, AXIS + s_ * q + c * h, -0.1180) for q, h in ((r0, -w), (r1, -w), (r1, w), (r0, w))], ink))
# A frame for the light in the ceiling, behind the upper edge of the mouth.
LAMP = (MX - 0.088, MX + 0.088, 0.0125, 0.0275)
inside.append(lying("lampframe", rect(LAMP[0] - 0.005, LAMP[1] + 0.005, LAMP[2] - 0.0035, LAMP[3] + 0.0035, 0.004, 2), SKY - 0.0035, SKY + 0.001, dark, bevel=0.0010, segments=1, holes=[rect(*LAMP, 0.002, 2)]))
alcove = child("Alcove", inside, under=frame)

# ---------- The plate that turns ----------
disc = [lathe("disc", [(0.0, STAND - 0.0100), (DISC - 0.0060, STAND - 0.0100), (DISC - 0.0012, STAND - 0.0088), (DISC, STAND - 0.0070), (DISC, STAND - 0.0028), (DISC - 0.0016, STAND - 0.0010), (DISC - 0.0075, STAND - 0.0004), (DISC - 0.0085, STAND - 0.0016), (0.0, STAND - 0.0016)],
              steel, sides=48, at=(MX, AXIS, 0))]
for k in range(4):                     # Rubber on top, in four quarters, so that one sees it turn.
    a0, r0, r1 = math.pi / 2 * k, 0.0100, DISC - 0.0098
    arc = lambda q, a, b, n: [(q * math.cos(a + (b - a) * i / n), q * math.sin(a + (b - a) * i / n)) for i in range(n + 1)]
    g0, g1 = 0.0011 / r0, 0.0011 / r1
    pad = lying(f"pad{k}", [(x + MX, y + AXIS) for x, y in arc(r1, a0 + g1, a0 + math.pi / 2 - g1, 10) + arc(r0, a0 + math.pi / 2 - g0, a0 + g0, 3)], STAND - 0.0020, STAND, rubber, bevel=0.0007, segments=1)
    disc.append(pad)
disc.append(lying("index", [(MX + x, AXIS + y) for x, y in ((-0.0024, -DISC + 0.0016), (0.0024, -DISC + 0.0016), (0.0, -DISC + 0.0068))], STAND - 0.0016, STAND - 0.0003, stripe))
turning = child("Plate", disc, at=(MX, AXIS, STAND), under=frame)

# ---------- Two shutters ----------
SLATS, HIGH = 7, 0.0190
shutters = []
for s, name in ((1, "ShutterUp"), (-1, "ShutterDown")):
    # Its section from the edge in the middle outwards: slats that overlap like tiles, in front of a thin sheet.
    line = [(0.0014, 0.0), (-0.0016, 0.0), (-0.0016, 0.0060), (-0.0008, 0.0070)]
    for k in range(SLATS):
        a = k * HIGH
        line += [(-0.0002, a + 0.0074 if k == 0 else a + 0.0010), (-0.0014, a + (0.0086 if k == 0 else 0.0022)), (-0.0010, a + HIGH - 0.0012), (0.0002, a + HIGH)]
    line += [(0.0014, SLATS * HIGH)]
    line = [(SHUT + y, MZ + s * z) for y, z in line]
    x0, x1, m_ = MX - 0.113, MX + 0.113, len(line)
    o = from_mesh(name.lower(), [(x, y, z) for x in (x0, x1) for y, z in line], [(k, (k + 1) % m_, m_ + (k + 1) % m_, m_ + k) for k in range(m_)] + [tuple(range(m_)), tuple(range(m_, 2 * m_))], blind, smooth=25)
    simple_faces(o)
    fix_normals(o)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.y > 0.9], context="FACES")  # Its back looks into the alcove, where nobody is.
    bm.to_mesh(o.data)
    bm.free()
    both = [o]
    arrow = [(MX - 0.0070, MZ + s * 0.0125), (MX + 0.0070, MZ + s * 0.0125), (MX, MZ + s * 0.0200)][::s]
    both.append(stand(flat("arrow", arrow, 0.0004, stripe), SHUT - 0.0018))
    shutters.append(child(name, both, at=(MX, SHUT, MZ + s * SLATS * HIGH / 2), under=frame))

# ---------- The button ----------
top = FRONT - PROUD
KX, KZ = (KNOB[0] + KNOB[1]) / 2, (KNOB[2] + KNOB[3]) / 2
K = lambda by: around(KNOB, -by, 0.018 - by * 0.5, 8)
knob = [skin("knob", [(K(0.0), -0.0125), (K(0.0), top + 0.0050), (K(0.0006), top + 0.0030), (K(0.0020), top + 0.0012), (K(0.0045), top + 0.0002), (K(0.0070), top), (K(0.0098), top + 0.0004)], orange, close=True, smooth=60),
        word("PUT ALL", 0.0465, KX, KZ + 0.0205, top + 0.0004, chalk), word("AWAY", 0.0465, KX, KZ - 0.0225, top + 0.0004, chalk)]
knob = child("Button", knob, at=(KX, top, KZ), under=frame)

# ---------- What shines ----------
light_ring = child("Ring", [skin("ring", [(around(KNOB, 0.0052, 0.0232, 8), FRONT - 0.0030), (around(KNOB, 0.0008, 0.0188, 8), FRONT - 0.0030)], lit["ring"])], under=frame)
gy, gz = (-0.0270 - 0.0180) / 2, (0.1565 + 0.1475) / 2
slant = Vector((0, -0.0090, -0.0090)).normalized()
half = Vector((0, -0.0040, 0.0040))
bar = [Vector((x, gy, gz)) + slant * 0.0004 + half * k for x, k in ((MX - 0.090, -1), (MX + 0.090, -1), (MX + 0.090, 1), (MX - 0.090, 1))]
z = SKY - 0.0022
lamp = sheet("lamp", [(LAMP[0], LAMP[2], z), (LAMP[0], LAMP[3], z), (LAMP[1], LAMP[3], z), (LAMP[1], LAMP[2], z)], lit["glow"])
look_out(lamp, (0, 0, -1))
halo = lathe("halo", [(DISC + 0.0034, -0.1190), (DISC + 0.0006, -0.1190)], lit["glow"], sides=48, at=(MX, AXIS, 0))
look_out(halo, (0, 0, 1))
glow = child("Glow", [sheet("bar", bar, lit["glow"]), lamp, halo], under=frame)
slot = child("Slot", [stand(flat("slotlight", rect(-sx + 0.006, sx - 0.006, -0.3917, -0.3833, 0.004, 3), 0.0006, lit["slot"]), FRONT - 0.0018)], under=frame)
for o in (light_ring, glow, slot):
    o["skipbake"] = 1

# ---------- What holds it on the wall ----------
feet, middles = [], []
for s in (-1, 1):
    x = s * SX
    feet += [
        stand(plate(f"foot{s}", rect(x - 0.075, x + 0.075, SZ - 0.105, SZ + 0.105, 0.028, 3), 0.014, paint, bevel=0.004, segments=1), WALL - 0.014),
        box(f"tube{s}", (0.034, 0.115, 0.034), white, bevel=0.004, segments=1, at=(x, WALL - 0.0135 - 0.0575, SZ)),
        box(f"boss{s}", (0.056, 0.010, 0.056), paint, bevel=0.004, segments=1, at=(x, WALL - 0.018, SZ)),
    ]
    for px in (-0.055, 0.055):
        for pz in (-0.082, 0.082):
            feet.append(cylinder(f"bolt{s}{px}{pz}", 0.0085, 0.007, steel, bevel=0.0012, sides=6, segments=1, smooth=30, axis="y", at=(x + px, WALL - 0.0165, SZ + pz)))
    middles += [box(f"middle{s}", (0.042, 0.115, 0.042), paint, bevel=0.005, segments=1, at=(x, WALL / 2 + 0.0065, SZ)),
                box(f"hoop{s}", (0.046, 0.012, 0.046), steel, bevel=0.003, segments=1, at=(x, WALL / 2 + 0.0065 + 0.0505, SZ))]
WX, WZ = 0.050, 0.030
feet.append(cylinder("wallgland", 0.019, 0.016, paint, bevel=0.003, sides=12, segments=1, axis="y", at=(WX, WALL - 0.008, WZ)))
foot = child("Foot", feet, at=(0, WALL, 0), under=frame)
middle = child("Middle", middles, at=(0, WALL / 2, 0), under=frame)
# With a little slack, and shorter at both ends than the way to the wall.
cable = child("Cable", [sweep("cable", smooth_path([(CX, BACK, CZ), (CX, 0.09, 0.012), (CX - 0.015, 0.19, -0.045), (WX + 0.010, 0.29, -0.020), (WX, WALL, WZ)], per=5), [(0.0085 * math.cos(math.pi * k / 4), 0.0085 * math.sin(math.pi * k / 4)) for k in range(8)], rubber)], at=(0, BACK, 0), under=frame)
for o, share in ((foot, 0.45), (middle, 0.45), (cable, 0.35)):
    o["texels"] = share



def drop_unseen(objs, still, points=0.007, ways=140):
    """Takes away the faces that nobody can ever see, whichever way the moving parts stand: they would cost triangles and, worse,
    room in the pictures. still: what stands in the way. A face stays when a line from any of its points gets out."""
    from mathutils.bvhtree import BVHTree
    bpy.context.view_layer.update()
    verts, faces = [], []
    for o in still:
        at = len(verts)
        verts += [o.matrix_world @ v.co for v in o.data.vertices]
        o.data.calc_loop_triangles()   # The same triangles as below. A bent face that is cut the other way would lie in front of itself.
        faces += [tuple(at + i for i in t.vertices) for t in o.data.loop_triangles]
    tree = BVHTree.FromPolygons(verts, faces)
    k = np.arange(ways) + 0.5
    up, turn = 1 - 2 * k / ways, math.pi * (1 + 5 ** 0.5) * k
    around_ = [Vector((math.sqrt(1 - u * u) * math.cos(t), math.sqrt(1 - u * u) * math.sin(t), u)) for u, t in zip(up, turn)]
    for o in objs:
        gone = []
        o.data.calc_loop_triangles()
        cuts = {}
        for t in o.data.loop_triangles:
            cuts.setdefault(t.polygon_index, []).append([o.matrix_world @ o.data.vertices[i].co for i in t.vertices])
        for p in o.data.polygons:
            n_ = (o.matrix_world.to_3x3() @ p.normal).normalized()
            out = [d for d in around_ if d.dot(n_) > 0.03]
            seen = False
            for a, b, c in cuts[p.index]:
                m = min(24, 1 + int(max((b - a).length, (c - a).length, (c - b).length) / points))
                for i in range(m):
                    for j in range(m - i):
                        u, v = (i + 1 / 3) / m, (j + 1 / 3) / m
                        at = a + (b - a) * u + (c - a) * v + n_ * 0.00006
                        if any(tree.ray_cast(at, d, 3.0)[0] is None for d in out):
                            seen = True
                            break
                    if seen:
                        break
                if seen:
                    break
            if not seen:
                gone.append(p.index)
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bm.faces.ensure_lookup_table()
        area = sum(bm.faces[i].calc_area() for i in gone)
        bmesh.ops.delete(bm, geom=[bm.faces[i] for i in gone], context="FACES")
        bm.to_mesh(o.data)
        bm.free()
        print(f"HB {o.name}: {len(gone)} faces that nobody sees are gone, {area:.2f} square metres")


drop_unseen([frame, back, alcove], [frame, back, alcove])
drop_unseen([turning], [turning, alcove])
everything = [frame, back, alcove, turning, *shutters, knob, light_ring, glow, slot, foot, middle, cable]
for o in everything:
    simple_faces(o)
    if o not in (light_ring, glow, slot):
        weighted(o)                    # Large flat faces stay flat beside their round edges.
count = {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in everything}
print("HB triangles", count, "all", sum(count.values()))
folder = os.path.join(hbkit.WORK, "terminal")
os.makedirs(folder, exist_ok=True)
if "shape" in ARGS:
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "terminal-shape.blend"), compress=True)
    sys.exit()

# ---------- Pictures ----------
# Two sets: "main" for the housing, "alcove" for what one looks at closely. Whatever moves is baked where nothing shades it.
SIZE = 2048
far = [frame, back, foot, middle, cable]
near = [alcove, turning, *shutters, knob]
lights = [light_ring, glow, slot]
unwrap(far, SIZE, margin=8)
unwrap(near, SIZE, margin=10, bigger={"Button": 1.3, "Plate": 1.2})


def away(objs, to):
    """Moves things out of the way, or back."""
    for k, o in enumerate(objs):
        o.location.x += 10.0 * (k + 1) * to
    bpy.context.view_layer.update()


for o in lights + shutters:
    o.hide_render = True
away([foot, middle, cable], 1)
bake(far, folder, "main", SIZE, 96, ao_distance=0.20)
away([foot, middle, cable], -1)
for o in shutters:
    o.hide_render = False
away([*shutters, knob], 1)
bake(near, folder, "alcove", SIZE, 96, ao_distance=0.12)

# The light of the lamps in the alcove, painted on, because the game has no lamp there. Each lamp by itself, so that how strong
# and how blue it is can still be chosen afterwards. The plate turns, so it gets the mean of what falls on it in eight positions.
size = SIZE // 4 if QUICK else SIZE
bpy.context.scene.world.use_nodes = False
bpy.context.scene.world.color = (0, 0, 0)
image = bpy.data.images.new("light", size, size, alpha=False, float_buffer=True, is_data=True)
image.generated_color = (0, 0, 0, 1)
for m in {s.material for o in near for s in o.material_slots}:
    node, uv = m.node_tree.nodes.new("ShaderNodeTexImage"), m.node_tree.nodes.new("ShaderNodeUVMap")
    node.image, uv.uv_map = image, "bake"
    m.node_tree.links.new(uv.outputs[0], node.inputs["Vector"])
    m.node_tree.nodes.active = node


def fallen(obj, samples):
    bpy.context.scene.cycles.samples = 16 if QUICK else samples
    activate(obj)
    bpy.ops.object.bake(type="DIFFUSE", pass_filter={"DIRECT", "INDIRECT"}, use_clear=True, uv_layer="bake")
    px = np.empty(size * size * 4, np.float32)
    image.pixels.foreach_get(px)
    return px.reshape(size, size, 4)[..., :3].mean(2)


def beam(at, to, long_, wide, spread):
    light = bpy.data.lights.new("beam", "AREA")
    light.shape, light.size, light.size_y, light.spread, light.energy = "RECTANGLE", long_, wide, math.radians(spread), 1.0
    o = link(bpy.data.objects.new("beam", light))
    look_at(o, at, to)
    return o


def shining(outline_, strength):
    """The ring around the plate as a real lamp, only for this."""
    o = lathe("lamp", outline_, None, sides=48, at=(MX, AXIS, 0))
    look_out(o, (0, 0, 1))
    m = bpy.data.materials.new("lamp")
    m.use_nodes = True
    e = m.node_tree.nodes.new("ShaderNodeEmission")
    e.inputs[1].default_value = strength
    m.node_tree.links.new(e.outputs[0], next(n_ for n_ in m.node_tree.nodes if n_.type == "OUTPUT_MATERIAL").inputs["Surface"])
    o.data.materials.append(m)
    return o


PLATE = 0.45                           # It lies in the middle of the light, and rubber should stay dark.
LAMPS = {
    "beam": lambda: beam((MX, 0.0215, SKY - 0.0040), (MX, 0.0900, -0.0700), 0.150, 0.012, 82),
    "halo": lambda: shining([(DISC + 0.0034, -0.1189), (DISC + 0.0006, -0.1189)], 60.0),
    "bar": lambda: beam((MX, -0.0245, 0.1500), (MX, 0.0000, 0.1200), 0.180, 0.008, 150),
}
for name, make in LAMPS.items():
    lamp_ = make()
    fell = fallen(alcove, 512)
    for k in range(8):
        turning.rotation_euler.z = math.pi / 4 * k
        fell = fell + fallen(turning, 96) * (PLATE / 8)
    turning.rotation_euler.z = 0
    bpy.data.objects.remove(lamp_, do_unlink=True)
    np.save(os.path.join(folder, f"alcove_from_{name}.npy"), fell.astype(np.float32))
    print("HB light", name, [round(float(np.percentile(fell[fell > 0], q)), 4) for q in (5, 25, 50, 75, 95, 99.5)])
away([*shutters, knob], -1)

# ---------- The end ----------
# How strong each lamp is, its colour, and how much of the light a wall gives back whatever its own colour, so that dark fins show it.
SHARES = {"beam": (0.45, (1.0, 0.97, 0.92), 0.03), "halo": (1.6, (0.20, 0.75, 1.0), 0.05), "bar": (0.07, (0.80, 0.96, 1.0), 0.0)}


def painted_light(folder, shares):
    """What the shader adds to the light of the ship."""
    base = np.load(os.path.join(folder, "alcove_base.npy")).astype(np.float32) / 65535
    total = 0
    for name, (strong, color, plus) in shares.items():
        total = total + np.load(os.path.join(folder, f"alcove_from_{name}.npy"))[..., None] * strong * np.array(color, np.float32) * (base + plus)
    np.save(os.path.join(folder, "alcove_glow.npy"), ((1 - np.exp(-total)).clip(0, 1) * 65535 + 0.5).astype(np.uint16))


painted_light(folder, SHARES)
for name in ("main", "alcove"):
    fill_gaps(folder, name)
for objs, name in ((far, "main"), (near, "alcove")):
    m = bpy.data.materials.new(name)
    for o in objs:
        o.data.materials.clear()
        o.data.materials.append(m)
        o.data.polygons.foreach_set("material_index", [0] * len(o.data.polygons))
for o in bpy.context.scene.objects:
    o.hide_render = False
export("terminal", folder, {"alcove": "alcove", "slot": "slot", "glow": "glow", "ring": "ring"})
looks = {"main": {"kind": 0, "set": "main", "quality": 80, "quality_normal": 80, "quality_data": 62, "shrink_data": 2, "shrink_normal": 2},
         "alcove": {"kind": 0, "set": "alcove", "quality": 82, "quality_normal": 80, "quality_data": 62, "shrink": 2, "shrink_data": 2, "shrink_normal": 2,
                    "shrink_glow": 4, "glow": 1.0, "hollows": 0.9},
         **{name: {"kind": 1, "set": "", "color": [*color, 1.0]} for name, color in LIT.items()}}
json.dump(looks, open(os.path.join(folder, "looks.json"), "w"), indent=1)
bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "terminal.blend"), compress=True)
