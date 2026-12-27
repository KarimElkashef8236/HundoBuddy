"""The name plate at the head of a bunk, with a small reading lamp.

The origin is the middle of the panel with the name, which OwnBunk.cs draws. It leans back by LEAN, but the model stands
upright: z is up, the reader is at -y. All beds have the same flat headboard, whose top is DOWN below the origin. The plate
is screwed to it. LampOn and LampOff: the glass of the lamp. It is on over your own bunk. Its neck comes up behind the plate
and bends forwards over the pillow, high enough that whoever stands there still reads the name. Shines: where its light
comes from. It goes along y, which is z in the game.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

LEAN = math.degrees(math.atan(0.35))  # OwnBunk._plateLeans.
DOWN = 0.115
OPEN = (0.492, 0.124)                 # What is seen of the panel, which is 0.50 x 0.132.

reset()
white = Mat("white", (0.62, 0.62, 0.59), rough=0.42, wear=0.4, wear_size=0.0015, wear_color=(0.27, 0.28, 0.29), wear_metal=0.7, dirt=0.5, dirt_size=0.01, hammer=0.04)
metal = Mat("metal", (0.42, 0.43, 0.45), metal=1.0, rough=0.34, grain=0.06, grain_size=300, dirt=0.18, dirt_size=0.02)
paint = Mat("paint", (0.055, 0.066, 0.076), rough=0.45, wear=0.45, wear_size=0.0012, wear_color=(0.45, 0.46, 0.47), dirt=0.4, hammer=0.06)
orange = Mat("orange", (0.72, 0.165, 0.018), rough=0.46, dirt=0.4)
steel = Mat("steel", (0.44, 0.45, 0.47), metal=1.0, rough=0.34, grain=0.12, dirt=0.5)
rubber = Mat("rubber", (0.022, 0.023, 0.025), rough=0.72, grain=0.12, dirt=0.3)
hole = Mat("hole", (0.006, 0.006, 0.007), rough=0.8, dirt=0)


def rect(w, h, r, segments=5, x=0.0, y=0.0):
    return round_profile([(x - w / 2, y - h / 2), (x + w / 2, y - h / 2), (x + w / 2, y + h / 2), (x - w / 2, y + h / 2)], r, segments)


def lean(o, front):
    """A plate that was drawn lying down, as (x, up), leans back with its front this far from the panel."""
    o.data.transform(Matrix.Rotation(math.radians(90), 4, "X"))
    o.data.transform(Matrix.Translation((0, front - min(v.co.y for v in o.data.vertices), 0)))
    o.data.transform(Matrix.Rotation(-math.radians(LEAN), 4, "X"))
    return o


def leant(x, y, z):
    return Matrix.Rotation(-math.radians(LEAN), 3, "X") @ Vector((x, y, z))


parts = [
    lean(plate("rim", rect(0.534, 0.166, 0.022, 6), 0.012, metal, bevel=0.0028, segments=2, holes=[rect(*OPEN, 0.008, 4)]), -0.0065),
    lean(plate("back", rect(0.526, 0.158, 0.020, 5), 0.012, paint, bevel=0.003, segments=2), 0.0045),
    lean(plate("glass", rect(OPEN[0] + 0.004, OPEN[1] + 0.004, 0.009, 2), 0.0008, hole), 0.0015),
]
for s in (-1, 1):
    c = leant(s * 0.2565, -0.0068, 0)
    parts.append(screw(f"screw{s}", 0.0052, 0.003, steel, at=tuple(c), turn=(90 - LEAN, 0, 0)))
# The foot on the headboard, and two arms up to the back of the plate.
parts.append(plate("foot", rect(0.40, 0.074, 0.020, 5, 0, 0.030), 0.009, white, bevel=0.003, segments=2, at=(0, 0, -DOWN)))
parts.append(plate("sole", rect(0.392, 0.066, 0.017, 3, 0, 0.030), 0.002, rubber, at=(0, 0, -DOWN - 0.0008)))
for s in (-1, 1):
    a, b = Vector((s * 0.135, 0.040, -DOWN + 0.006)), leant(s * 0.135, 0.013, -0.030)
    path = smooth_path([a, a + Vector((0, 0.002, 0.030)), (a + b) / 2 + Vector((0, 0.010, 0.010)), b], per=4)
    parts.append(sweep(f"arm{s}", path, round_profile([(-0.017, -0.005), (0.017, -0.005), (0.017, 0.005), (-0.017, 0.005)], 0.003, 1), paint, up=(0, 1, 0)))
    parts.append(cylinder(f"bolt{s}", 0.0062, 0.004, steel, bevel=0.001, sides=6, segments=1, smooth=30, at=(s * 0.170, 0.012, -DOWN + 0.0105)))

# ---------- The lamp ----------
LX = 0.180                             # Where it is fixed.
base = Vector((LX, 0.046, -DOWN + 0.009))
parts += [lathe("socket", [(0.0, 0.0), (0.016, 0.0), (0.016, 0.010), (0.012, 0.014), (0.0085, 0.022), (0.0, 0.022)], paint, sides=16, at=tuple(base)),
          lathe("ring", [(0.0155, 0.0035), (0.0172, 0.0045), (0.0172, 0.0075), (0.0155, 0.0085)], orange, sides=16, at=tuple(base))]
end = Vector((0.215, -0.190, 0.280))
neck = smooth_path([base + Vector((0, 0, 0.018)), Vector((LX + 0.002, 0.060, -0.02)), Vector((LX + 0.008, 0.070, 0.080)), Vector((LX + 0.016, 0.052, 0.200)), Vector((LX + 0.024, -0.016, 0.294)), Vector((LX + 0.031, -0.118, 0.320)), end], per=6)
parts.append(sweep("neck", neck, [(0.0050 * math.cos(math.pi * k / 5), 0.0050 * math.sin(math.pi * k / 5)) for k in range(10)], paint))
# The head looks down at the pillow: a short cone, open below. The pillow's top is 0.32 below the plate, 0.20 to 0.71 in
# front of it. In a wide bed its middle is 0.11 to one side or the other, in a narrow one right in front.
down = (Vector((0.03, -0.44, -0.32)) - end).normalized()
turn = Vector((0, 0, 1)).rotation_difference(-down).to_matrix().to_4x4()
head = [lathe("shade", [(0.0265, -0.030), (0.0285, -0.029), (0.0285, -0.022), (0.0225, 0.002), (0.0150, 0.012), (0.0, 0.0145)], white, sides=24),
        look_out(lathe("inside", [(0.0, -0.016), (0.0235, -0.021), (0.0265, -0.030)], metal, sides=24), (0, 0, -1))]
glass = []                                 # Below, and a ring around it that is seen from above as well.
for name, look, color in (("LampOn", "on", (1.0, 0.78, 0.45)), ("LampOff", "off", (0.25, 0.24, 0.21))):
    m = Mat(look, color, dirt=0, grain=0)
    ring = lathe("ring", [(0.0272, -0.0215), (0.0296, -0.0205), (0.0286, -0.0150), (0.0258, -0.0140)], m, sides=24)
    lens = lathe("lens", [(0.0, -0.0275), (0.013, -0.0262), (0.0215, -0.0225)], m, sides=24)
    fix_normals(lens)
    for p in lens.data.polygons:
        if p.normal.z > 0:
            p.flip()
    glass.append(join(name, [ring, lens]))
for o in head + glass:
    o.data.transform(turn)
    o.data.transform(Matrix.Translation(end + down * 0.004))
frame = join("Frame", parts + head)
shines = empty("Shines", at=tuple(end + down * 0.036))
shines.rotation_mode = "QUATERNION"
shines.rotation_quaternion = Vector((0, 1, 0)).rotation_difference(down)
for o in glass:
    o["skipbake"] = 1

print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
if "shape" not in sys.argv:
    folder = finish("bunkplate", size=1024, samples=96, materials={"on": "on", "off": "off"}, objs=[frame])
    looks = {"main": {"kind": 0, "set": "main", "quality": 82, "quality_normal": 80, "shrink": 2, "shrink_data": 2, "shrink_normal": 2}, "on": {"kind": 1, "set": "", "color": [1.0, 0.80, 0.50, 1.0]},
             "off": {"kind": 1, "set": "", "color": [0.10, 0.11, 0.11, 1.0]}}
    json.dump(looks, open(os.path.join(folder, "looks.json"), "w"), indent=1)
