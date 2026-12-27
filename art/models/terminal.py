"""The housing of the list of what is in the lockers, on the wall of the lower deck.

The origin is the middle of the panel with the words, which LockerList.cs draws; the reader stands at -y. Frame: the housing
around it, flat enough for a wall 3 cm behind the panel. Arms: hold it where the wall is 35 cm behind it instead. Slot: the
light under the panel. The opening just covers the thin blue line around the panel.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

OPEN = (0.834, 0.674)               # What is seen of the panel, which is 0.84 x 0.68.
LEFT, TOP, LOW = 0.455, 0.374, -0.428  # The housing. It has a lip under the panel.
FRONT, BACK = -0.014, 0.027
WALL = 0.346                        # On the far side of the corridor.

reset()
SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")
white = Mat("white", (0.62, 0.62, 0.59), rough=0.42, wear=0.45, wear_size=0.0022, wear_color=(0.27, 0.28, 0.29), wear_metal=0.7, dirt=0.55, dirt_size=0.02, hammer=0.04)
dark = Mat("dark", (0.030, 0.034, 0.039), rough=0.50, wear=0.25, wear_color=(0.22, 0.23, 0.24), dirt=0.35)
paint = Mat("paint", (0.058, 0.068, 0.078), rough=0.45, wear=0.5, wear_size=0.003, wear_color=(0.42, 0.43, 0.44), dirt=0.5, dirt_size=0.03, hammer=0.06)
orange = Mat("orange", (0.72, 0.165, 0.018), rough=0.46, wear=0.4, wear_size=0.002, wear_color=(0.35, 0.33, 0.31), dirt=0.5)
rubber = Mat("rubber", (0.022, 0.023, 0.025), rough=0.72, grain=0.12, dirt=0.3)
steel = Mat("steel", (0.44, 0.45, 0.47), metal=1.0, rough=0.36, grain=0.12, dirt=0.6)
hole = Mat("hole", (0.006, 0.006, 0.007), rough=0.8, dirt=0)
ink = Mat("ink", (0.02, 0.022, 0.025), rough=0.6, dirt=0)


def rect(x0, x1, y0, y1, r, segments=5):
    return round_profile([(x0, y0), (x1, y0), (x1, y1), (x0, y1)], r, segments)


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


ox, oy = OPEN[0] / 2, OPEN[1] / 2
opening = rect(-ox, ox, -oy, oy, 0.010, 3)
parts = [
    # A tray at the back, a dark joint, and the frame in front of it.
    stand(plate("tray", rect(-LEFT + 0.004, LEFT - 0.004, LOW + 0.004, TOP - 0.004, 0.042), BACK - 0.0065, white, bevel=0.005, segments=2), 0.0065),
    stand(plate("joint", rect(-LEFT + 0.008, LEFT - 0.008, LOW + 0.008, TOP - 0.008, 0.038), 0.005, hole), 0.0025),
    stand(plate("front", rect(-LEFT, LEFT, LOW, TOP, 0.046, 6), 0.0165, white, bevel=0.0045, segments=2, holes=[rect(-ox - 0.010, ox + 0.010, -oy - 0.010, oy + 0.010, 0.018, 4)]), FRONT),
    # The dark edge around the panel, a little proud of the white.
    stand(plate("rim", rect(-ox - 0.011, ox + 0.011, -oy - 0.011, oy + 0.011, 0.019, 4), 0.020, dark, bevel=0.0022, segments=2, holes=[opening]), FRONT - 0.003),
    stand(plate("glass", rect(-ox - 0.004, ox + 0.004, -oy - 0.004, oy + 0.004, 0.012, 2), 0.001, hole), 0.0015),
    word("STORES", 0.031, -0.392, -0.3875, FRONT, align="LEFT"),
]
# Orange grips around the corners at the top, where one would take hold of it to turn it.
for s in (-1, 1):
    corner = [(s * (LEFT + 0.004), 0.262), (s * (LEFT + 0.004), TOP + 0.004), (s * 0.357, TOP + 0.004), (s * 0.357, TOP - 0.013), (s * (LEFT - 0.013), TOP - 0.013), (s * (LEFT - 0.013), 0.262)][::s]
    parts.append(stand(flat(f"corner{s}", round_profile(corner, [0.004, 0.046, 0.004, 0.003, 0.030, 0.003][::s], 5), 0.036, orange, bevel=0.003, segments=2), FRONT - 0.004))
    parts.append(screw(f"screw{s}", 0.0075, 0.004, steel, at=(s * (LEFT - 0.024), FRONT - 0.001, LOW + 0.022), turn=(90, 0, 0)))
# The slot for the light, with a visor over it, and a row of holes for the air.
sx = 0.115
parts.append(stand(flat("slot", rect(-sx, sx, -0.397, -0.378, 0.0092, 5), 0.006, dark, bevel=0.0015, segments=1, holes=[rect(-sx + 0.005, sx - 0.005, -0.3925, -0.3825, 0.0048, 4)]), FRONT - 0.004))
parts.append(stand(flat("slotback", rect(-sx + 0.004, sx - 0.004, -0.394, -0.381, 0.005, 2), 0.0008, hole), FRONT - 0.0008))
for k in range(9):
    x = 0.215 + 0.022 * k
    parts.append(stand(plate(f"vent{k}", [(x - 0.0035, -0.401), (x + 0.0035, -0.401), (x + 0.0115, -0.374), (x + 0.0045, -0.374)], 0.0008, hole), FRONT - 0.0007))
# A rubber edge under the lip.
parts.append(box("edge", (0.60, 0.034, 0.007), rubber, bevel=0.003, segments=2, at=(0, 0.004, LOW - 0.002)))
frame = join("Frame", parts)

# ---------- Two arms to the far wall ----------
arms = []
for s in (-1, 1):
    x, z = s * 0.27, 0.10
    arms += [
        stand(plate(f"shoe{s}", rect(x - 0.060, x + 0.060, z - 0.085, z + 0.085, 0.022, 4), 0.010, paint, bevel=0.003, segments=1), BACK - 0.001),
        stand(plate(f"foot{s}", rect(x - 0.075, x + 0.075, z - 0.105, z + 0.105, 0.028, 4), 0.014, paint, bevel=0.004, segments=1), WALL - 0.013),
        box(f"arm{s}", (0.050, WALL - BACK - 0.015, 0.050), white, bevel=0.007, segments=2, at=(x, (WALL + BACK) / 2, z + 0.040)),
        box(f"band{s}", (0.054, 0.030, 0.054), orange, bevel=0.004, segments=1, at=(x, BACK + 0.075, z + 0.040)),
    ]
    # A strut below, from the foot on the wall up to the end of the arm.
    a, b = Vector((x, WALL - 0.012, z - 0.070)), Vector((x, BACK + 0.060, z + 0.026))
    arms.append(sweep(f"strut{s}", [a, b], [(-0.013, -0.008), (0.013, -0.008), (0.013, 0.008), (-0.013, 0.008)], paint, up=(0, 0, 1)))
    for px in (-0.055, 0.055):
        for pz in (-0.082, 0.082):
            arms.append(cylinder(f"bolt{s}{px}{pz}", 0.0085, 0.007, steel, bevel=0.0012, sides=6, segments=1, smooth=30, axis="y", at=(x + px, WALL - 0.015, z + pz)))
# The cable, with a little slack.
arms.append(sweep("cable", smooth_path([(0.10, BACK - 0.002, 0.02), (0.10, 0.09, 0.012), (0.085, 0.19, -0.045), (0.06, 0.29, -0.02), (0.05, WALL, 0.03)], per=5), 0.0085, rubber))
for y, x, z in ((BACK + 0.007, 0.10, 0.02), (WALL - 0.008, 0.05, 0.03)):
    arms.append(cylinder(f"gland{y}", 0.019, 0.016, paint, bevel=0.003, sides=12, segments=1, axis="y", at=(x, y, z)))
arms = join("Arms", arms)
arms["texels"] = 0.6

light = stand(flat("Slot", rect(-sx + 0.006, sx - 0.006, -0.3917, -0.3833, 0.004, 3), 0.0006, Mat("slot", (0.2, 0.8, 1.0), dirt=0, grain=0)), FRONT - 0.0018)
light["skipbake"] = 1

print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
if "shape" not in sys.argv:
    finish("terminal", size=1024, samples=96, materials={"slot": "slot"}, objs=[frame, arms])
