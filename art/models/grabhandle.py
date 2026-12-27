"""The yellow grab handle on the outside of the Seamoth and the Prawn Suit, for a friend who is carried along.

The origin is the middle of the bar, x runs along it and z away from the hull (y in the game). The feet stand 55 mm below the
middle of the bar and go a few millimetres further down, into the hull, because that is never quite flat. Where the handles are
bolted on comes from HandleRules.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

APART = 0.095  # From the middle to either foot. That leaves 160 mm for the glove.
TUBE, RUBBER = 0.0130, 0.0150
ROUND, WIDE = 24, 32  # Sides of the bar and what is around it, and of the feet. A rider has it 45 cm from the eyes for the whole ride.
ELBOW = 8             # Steps in each bend.
CLEAR, DEEPER = 0.055, 0.005

reset()
yellow = Mat("yellow", (0.74, 0.40, 0.022), rough=0.42, wear=0.55, wear_color=(0.36, 0.36, 0.37), wear_metal=0.9, wear_rough=0.4, dirt=0.6, dirt_size=0.006, hammer=0.05, hammer_size=600)
# Without wear: pale patches on black rubber look like spilled paint.
rubber = Mat("rubber", (0.030, 0.031, 0.033), rough=0.62, grain=0.10, wear=0.0, dirt=0.4, dirt_size=0.004)
dark = Mat("dark", (0.045, 0.048, 0.052), rough=0.55, dirt=0.4)
steel = Mat("steel", (0.42, 0.43, 0.45), metal=1.0, rough=0.34, grain=0.12, dirt=0.6, dirt_size=0.004)


def ring(r, sides):
    return [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides)) for k in range(sides)]


def handle(name):
    foot, bend = -CLEAR, 0.030
    path = [Vector((-APART, 0, foot))]
    for side in (-1, 1):
        turn = [Vector((side * (APART - bend + bend * math.sin(a)), 0, -bend + bend * math.cos(a))) for a in (math.radians(90 - 90 * k / ELBOW) for k in range(ELBOW + 1))]
        path += turn if side < 0 else turn[::-1]
    path.append(Vector((APART, 0, foot)))
    parts = [sweep("tube", path, ring(TUBE, ROUND), yellow, up=(0, 1, 0), smooth=70)]
    # The rubber: low rings that a glove doesn't slip on, thicker at both ends.
    rows = [(TUBE - 0.0005, -0.0600), (0.0174, -0.0594), (0.0174, -0.0560), (RUBBER, -0.0535)]
    for k in range(7):
        x = -0.0450 + 0.0150 * k
        rows += [(RUBBER, x - 0.0022), (RUBBER - 0.0014, x), (RUBBER, x + 0.0022)]
    rows += [(r, -x) for r, x in rows[:4][::-1]]
    sleeve = lathe("sleeve", rows, rubber, sides=ROUND, smooth=40)
    sleeve.data.transform(Matrix.Rotation(math.radians(90), 4, "Y"))
    parts.append(sleeve)
    for side in (-1, 1):
        x = side * APART
        parts.append(lathe("collar", [(TUBE - 0.0005, foot + 0.0220), (0.0160, foot + 0.0200), (0.0180, foot + 0.0060)], yellow, sides=ROUND, smooth=40, at=(x, 0, 0)))
        parts.append(lathe("plate", [(0.0282, foot - DEEPER), (0.0282, foot + 0.0042), (0.0268, foot + 0.0056), (0.0170, foot + 0.0066)], yellow, sides=WIDE, smooth=35, at=(x, 0, 0)))
        parts.append(lathe("seal", [(0.0300, foot - DEEPER), (0.0300, foot + 0.0010), (0.0280, foot + 0.0014)], dark, sides=WIDE, smooth=35, at=(x, 0, 0)))
        for k in range(3):
            a = math.radians(90 + 120 * k if side > 0 else -90 + 120 * k)
            parts.append(cylinder("bolt", 0.0036, 0.0030, steel, bevel=0.0006, sides=6, segments=1, smooth=30, at=(x + 0.0226 * math.cos(a), 0.0226 * math.sin(a), foot + 0.0070)))
    return join(name, parts)


root = empty("Handle")
bar = handle("Bar")
bar.parent = root
print("HB parts", {"Bar": sum(len(q.vertices) - 2 for q in bar.data.polygons)})
VIEWS = {"front": ((0.16, -0.34, 0.20), (0, 0, -0.02)), "near": ((-0.12, -0.13, 0.10), (-0.04, 0, -0.01))}

if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "grabhandle")
    os.makedirs(folder, exist_ok=True)
    preview(folder, VIEWS, baked=False, name="shape", samples=32, lens=50)
else:
    folder = finish("grabhandle", size=512, samples=96, ao_distance=0.05)
    preview(folder, VIEWS, lens=50)
