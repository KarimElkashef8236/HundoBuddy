"""An enamel mug, over the head of a friend who took the headset off.

The origin is the middle of the mug; z is up and the handle at +x. It shines a little by itself, so that it is seen in the
dark as well as the flat cup was. Steam: two wisps over the coffee, whose lower end is the origin. They are see-through: the
look "steam" is laid over what is behind it (kind 4), as much as the alpha of the corners' own colour ("tint") says.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

R, H = 0.046, 0.094                 # Outside, without the rim and the handle.
B = -H / 2

reset()
white = Mat("white", (0.70, 0.69, 0.64), rough=0.16, wear=0.0, dirt=0.25, dirt_size=0.02, glow=(0.17, 0.165, 0.145))
blue = Mat("blue", (0.012, 0.045, 0.170), rough=0.16, wear=0.0, dirt=0.2, glow=(0.004, 0.014, 0.050))
coffee = Mat("coffee", (0.030, 0.012, 0.005), rough=0.10, dirt=0, glow=(0.010, 0.004, 0.0015))
iron = Mat("iron", (0.020, 0.020, 0.023), rough=0.55, dirt=0, glow=(0.003, 0.003, 0.0035))
for m in (white, blue, coffee, iron):
    shine = m.node("ShaderNodeRGB")
    shine.outputs[0].default_value = (*m.glow, 1)
    m.glow_socket = shine.outputs[0]

r = R - 0.0016
body = lathe("body", [(0.0, B + 0.003), (R - 0.009, B + 0.003), (R - 0.008, B), (R - 0.004, B + 0.0008), (R - 0.0008, B + 0.005), (R, B + 0.012), (R, H / 2 - 0.004)], white, sides=40, smooth=50)
inside = lathe("inside", [(r, H / 2 - 0.004), (r, H / 2 - 0.019)], white, sides=40)
for p in inside.data.polygons:      # Seen from within.
    if p.normal.x * p.center.x + p.normal.y * p.center.y > 0:
        p.flip()
rim = lathe("rim", [(r, H / 2 - 0.0042), (r - 0.0006, H / 2 - 0.0012), (R - 0.0005, H / 2 + 0.0008), (R + 0.0018, H / 2 - 0.0008), (R + 0.0022, H / 2 - 0.0034), (R, H / 2 - 0.0050)], blue, sides=40)
drink = lathe("drink", [(r + 0.0002, H / 2 - 0.0180), (r - 0.0020, H / 2 - 0.0186), (0.0, H / 2 - 0.0186)], coffee, sides=40)
fix_normals(drink)
for p in drink.data.polygons:
    if p.normal.z < 0:
        p.flip()
path = smooth_path([(R - 0.002, 0, 0.027), (R + 0.013, 0, 0.030), (R + 0.027, 0, 0.018), (R + 0.027, 0, -0.004), (R + 0.015, 0, -0.022), (R - 0.002, 0, -0.027)], per=5)
# 12 mm across the mug, where a finger lies in it, and 4 mm thick.
band = round_profile([(-0.0020, -0.0060), (0.0020, -0.0060), (0.0020, 0.0060), (-0.0020, 0.0060)], 0.0016, 2)
handle = sweep("handle", path, band, blue, up=(0, 1, 0))


def chip(name, around, up, size, shape):
    """Where the enamel came off: a patch of bare iron on the outside. shape: how far its corners are from the middle."""
    n = len(shape)
    verts = [(size * f * math.cos(2 * math.pi * k / n), size * f * math.sin(2 * math.pi * k / n)) for k, f in enumerate(shape)]
    at = lambda x, z: ((R + 0.00025) * math.cos(around + x / R), (R + 0.00025) * math.sin(around + x / R), up + z)
    o = from_mesh(name, [at(0, 0)] + [at(x, z) for x, z in verts], [(0, 1 + k, 1 + (k + 1) % n) for k in range(n)], iron)
    fix_normals(o)
    for p in o.data.polygons:
        if p.normal.x * p.center.x + p.normal.y * p.center.y < 0:
            p.flip()
    return o


chips = [chip("chip1", -1.9, H / 2 - 0.0095, 0.0050, (1.2, 0.7, 0.9, 1.1, 0.8, 0.5, 0.9, 0.7, 0.6)), chip("chip2", 1.1, B + 0.0165, 0.0042, (0.8, 1.2, 0.6, 1.0, 0.7, 1.1, 0.5)),
         chip("chip3", 2.6, 0.012, 0.0026, (1.0, 0.7, 1.1, 0.6, 0.9, 0.8)), chip("chip4", -1.72, H / 2 - 0.0170, 0.0018, (1.0, 0.8, 1.0, 0.7, 1.1))]
mug = join("Mug", [body, inside, rim, drink, handle, *chips])


STEPS, SIDES = 14, 6


def wisp(side):
    """Rises beside the other one and sways the same way, so the two never cross. A soft edge: a thin one inside a wide one."""
    tall = 0.064 if side > 0 else 0.054
    points = [(side * 0.0160 + 0.0050 * math.sin(k / STEPS * 5.2 + 0.4 * side) * (0.25 + k / STEPS), 0.0045 * math.sin(k / STEPS * 4.0 + 1.0) * k / STEPS, tall * k / STEPS) for k in range(STEPS + 1)]
    width = [0.55 + 0.75 * k / STEPS for k in range(STEPS + 1)]
    layers = []
    for r, alpha in ((0.0050, 0.050), (0.0032, 0.060), (0.0016, 0.050)):
        o = sweep(f"wisp{side}", points, [(r * math.cos(2 * math.pi * k / SIDES), r * math.sin(2 * math.pi * k / SIDES)) for k in range(SIDES)], steam_look, scale=width, caps=False)
        fade = o.data.color_attributes.new("tint", "FLOAT_COLOR", "POINT")
        for v in range(len(o.data.vertices)):
            t = (v // SIDES) / STEPS                  # Nothing at both ends, most a third of the way up.
            fade.data[v].color = (1, 1, 1, alpha * min(1, t / 0.30) ** 1.3 * min(1, (1 - t) / 0.60) ** 1.2)
        layers.append(o)
    return layers


steam_look = Mat("steam", (1, 1, 1), dirt=0, grain=0)
steam = join("Steam", wisp(1) + wisp(-1))
steam.location = (0, 0, H / 2 - 0.012)
steam["skipbake"] = 1

print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
if "shape" not in sys.argv:
    finish("mug", size=512, samples=96, glow=True, materials={"steam": "steam"}, objs=[mug])
