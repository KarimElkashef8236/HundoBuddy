"""Small things: figures for the maps, the "look here" pin, lumps of foam, and the fronts of the two machines in wall lockers.

Figures, pin and foam have no pictures. The game draws them in one plain colour that knows no light, so their shade is worked
out here and lies in their corners. They look to +y and stand along z.
  Cyclops, Seamoth   1 long, around their own origin. Prawn, Standing: 1 high. Swimming: 1 long, lying in the water.
  Pin                1 high, its tip is the origin. It looks the same from the front and from behind.
  Foam1 to Foam3     a radius of about 1.
Burner and Water are screwed to the door of the game's small wall locker: x is to the left of who stands before it, y towards
them and z up; the origin is the middle of the locker, on the door's face. Embers glow, and Level grows from its foot.
"""
import json, math, os, random, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit
from mathutils.bvhtree import BVHTree

reset()
SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")

# ---------- Shapes without pictures ----------

TONE = {}   # How bright each kind of part is, times the colour the game gives the figure.


def tone(name, *rgb):
    TONE[name] = rgb if len(rgb) == 3 else rgb * 3
    m = bpy.data.materials.new(name)
    return m


hull, dim, pane = tone("hull", 1.0), tone("dim", 0.55), tone("pane", 0.16)


def loft(rings, mat, ends=(True, True), smooth=50):
    """Rings of equally many points, one after the other, with a skin around them. A ring may be a single point."""
    bm = bmesh.new()
    made = [[bm.verts.new(p) for p in ring] for ring in rings]
    for a, b in zip(made, made[1:]):
        n = max(len(a), len(b))
        for i in range(n):
            j = (i + 1) % n
            corners = [a[i % len(a)], a[j % len(a)], b[j % len(b)], b[i % len(b)]]
            bm.faces.new(list(dict.fromkeys(corners)))
    for ring, wanted in ((made[0], ends[0]), (made[-1], ends[1])):
        if wanted and len(ring) > 2:
            bm.faces.new(ring)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return from_bmesh("part", bm, mat, smooth=smooth)


def oval(at, wide, high, sides, turn=0.0):
    """A ring around the y axis."""
    x, y, z = at
    return [(x + wide * math.cos(turn + 2 * math.pi * k / sides), y, z + high * math.sin(turn + 2 * math.pi * k / sides)) for k in range(sides)]


def limb(points, radii, mat, sides=6, flat=1.0, up=(1, 0, 0), point=0.0):
    """A round limb through some points. flat: how thick it is against how wide. point: closes its end with a tip this far out."""
    points = [Vector(p) for p in points]
    rings = []
    for i, p in enumerate(points):
        along = (points[min(i + 1, len(points) - 1)] - points[max(i - 1, 0)]).normalized()
        side = (Vector(up) - along * along.dot(Vector(up))).normalized()
        other = along.cross(side)
        r = radii[i]
        rings.append([p + side * r * math.cos(2 * math.pi * k / sides) + other * r * flat * math.sin(2 * math.pi * k / sides) for k in range(sides)])
    if point:
        rings.append([points[-1] + (points[-1] - points[-2]).normalized() * point])
    return loft(rings, mat)


def ball(at, size, mat, sides=8, rings=5, squash=(1, 1, 1)):
    made = [[(at[0], at[1], at[2] - size * squash[2])]]
    for i in range(1, rings):
        a = -math.pi / 2 + math.pi * i / rings
        made.append([(at[0] + size * squash[0] * math.cos(a) * math.cos(2 * math.pi * k / sides), at[1] + size * squash[1] * math.cos(a) * math.sin(2 * math.pi * k / sides),
                      at[2] + size * squash[2] * math.sin(a)) for k in range(sides)])
    return loft(made + [[(at[0], at[1], at[2] + size * squash[2])]], mat)


def mirrored(o):
    c = copy(o, o.name + "m")
    c.data.transform(Matrix.Diagonal((-1, 1, 1, 1)))
    c.data.flip_normals()
    return c


def grown(o, by, shift=(0, 0, 0)):
    o.data.transform(Matrix.Scale(by, 4) @ Matrix.Translation(shift))
    return o


def shaded(o, low=0.42, hollow=0.75, reach=0.35, cold=0.0, key=(0.25, 0.45, 0.85), tones=True):
    """Lays light from above and the shade of its own hollows into the corners. low: how bright its underside is."""
    me = o.data
    me.calc_loop_triangles()
    tree = BVHTree.FromPolygons([v.co for v in me.vertices], [tuple(t.vertices) for t in me.loop_triangles])
    dice, key = random.Random(3), Vector(key).normalized()
    ways = []
    while len(ways) < 128:
        v = Vector([dice.uniform(-1, 1) for _ in range(3)])
        if 0.1 < v.length < 1:
            ways.append(v.normalized())
    layer = me.color_attributes.new("tint", "FLOAT_COLOR", "CORNER")
    known = {}
    for p in me.polygons:
        name = me.materials[p.material_index].name if len(me.materials) else "hull"
        own = TONE.get(name, (1, 1, 1)) if tones else (1, 1, 1)
        for k in p.loop_indices:
            n = me.loops[k].normal.copy()
            at = me.vertices[me.loops[k].vertex_index].co
            mark = (me.loops[k].vertex_index, tuple(round(c, 2) for c in n))
            if mark not in known:
                start, seen, all_ = at + n * 0.012 + p.normal * 0.004, 0.0, 0.0
                for w in ways:
                    c = w.dot(n)
                    if c > 0.05:
                        all_ += c
                        hit = tree.ray_cast(start, w, reach)
                        seen += c * (1.0 if hit[0] is None else (hit[3] / reach) ** 1.5)
                open_ = seen / all_
                light = low + (1 - low) * (0.66 * (0.5 + 0.5 * n.z) + 0.34 * max(0.0, n.dot(key))) / 0.94
                known[mark] = min(1.0, light) * (1 - hollow * (1 - open_)), open_
            light, open_ = known[mark]
            layer.data[k].color = (*(light * c * (1 - cold * (1 - light) * w) for c, w in zip(own, (1.0, 0.55, 0.0))), 1.0)
    return o


def count(o):
    return sum(len(p.vertices) - 2 for p in o.data.polygons)


def cyclops():
    """The long ship with its glass nose, the sail on its back, the keel below and a fin on either side. In metres, bow to +y."""
    n, turn = 10, math.pi / 10
    body = [(22.6, 3.65), (8, 3.8), (-4, 3.6), (-12, 2.75), (-20.5, 2.0)]
    parts = [
        loft([[(0, 26.1, 0.7)], oval((0, 25.1, 0.7), 1.9, 1.9, n, turn), oval((0, 22.6, 0.7), 3.35, 3.35, n, turn)], pane, ends=(False, True)),
        loft([oval((0, y, 0.7), r, r, n, turn) for y, r in body], hull),
        loft([oval((0, y, 0.7), r, r, n, turn) for y, r in ((-20.0, 2.8), (-23.4, 2.8))], dim),
        loft([oval((0, y, 0.7), r, r, 8, turn) for y, r in ((-23.3, 2.2), (-26.6, 2.3))], hull),
        # Sail and keel: from the front to the back, each ring from the root over the edge and down again.
        loft([[(0, 22.0, 4.2)], [(-1.9, 9, 3.7), (-1.0, 8, 5.8), (1.0, 8, 5.8), (1.9, 9, 3.7)], [(-2.1, 2, 3.7), (-1.0, 3, 7.2), (1.0, 3, 7.2), (2.1, 2, 3.7)],
              [(-0.4, -3.0, 3.7), (-0.4, -0.2, 7.2), (0.4, -0.2, 7.2), (0.4, -3.0, 3.7)]], hull, smooth=35),
        loft([[(-2.6, 22.5, -1.0), (-1.4, 23.2, -7.0), (1.4, 23.2, -7.0), (2.6, 22.5, -1.0)], [(-2.7, 2, -1.0), (-1.5, 2, -7.0), (1.5, 2, -7.0), (2.7, 2, -1.0)],
              [(-0.7, -17, -0.6), (-0.5, -16, -1.9), (0.5, -16, -1.9), (0.7, -17, -0.6)]], hull, smooth=35),
        loft([[(-0.35, -11, 3.0), (0, -11, 3.3), (0.35, -11, 3.0)], [(-0.35, -27.5, 2.6), (0, -28.6, 4.2), (0.35, -27.5, 2.6)]], hull, smooth=20),
    ]
    fin = loft([[(2.9, 20.5, 0.0), (6.3, 17.5, 0.35), (5.4, 2, 0.35), (2.2, -12, 0.2)], [(2.9, 20.5, 1.4), (6.3, 17.5, 1.05), (5.4, 2, 1.05), (2.2, -12, 1.1)]], hull, smooth=20)
    return grown(join("Cyclops", parts + [fin, mirrored(fin)]), 1 / 54.0)


def seamoth():
    """A round pod with a glass nose, between two thick half rings. In metres."""
    n, up = 10, -0.22
    parts = [
        loft([oval((0, y, up), r, r, n) for y, r in ((-1.74, 0.45), (-0.97, 0.80), (-0.1, 0.99), (0.55, 0.96))], hull, ends=(False, False)),
        loft([oval((0, y, up), r, r, n) for y, r in ((0.55, 0.96), (1.10, 0.74), (1.40, 0.40))] + [[(0, 1.50, up)]], pane, ends=(False, False)),
        loft([oval((0, -1.74, up), 0.45, 0.45, n), [(0, -1.45, up)]], pane, ends=(False, False)),
    ]
    rings = []
    for k in range(8):
        a = -math.pi / 2 + math.pi * k / 7
        x, y = 1.82 * math.cos(a), 0.62 + 1.64 * math.sin(a)
        inner = lambda f, z: (0.40 + max(0.0, x - 0.40) * f, 0.62 + (y - 0.62) * f, z)
        rings.append([(0.40, 0.62 + (y - 0.62) * 0.8, -0.90), inner(0.80, -0.90), inner(1.0, -0.56), inner(0.80, -0.22), (0.40, 0.62 + (y - 0.62) * 0.8, -0.22)])
    fin = loft(rings, hull, smooth=60)
    return grown(join("Seamoth", parts + [fin, mirrored(fin)]), 1 / 4.03)


def prawn():
    """The walking suit: a wide collar over a bulging cabin, stout legs, and two arms with claws. In metres."""
    n = 8
    legs = [
        limb([(0.50, 0.05, -0.15), (0.50, 0.32, -0.75), (0.50, 0.20, -1.30)], [0.27, 0.30, 0.17], hull, sides=5),
        limb([(0.50, 0.20, -1.20), (0.50, 0.04, -1.70), (0.50, 0.12, -2.25)], [0.19, 0.25, 0.15], hull, sides=5),
        loft([[(0.32, 0.66, -2.49), (0.68, 0.66, -2.49), (0.60, 0.50, -2.28), (0.40, 0.50, -2.28)], [(0.32, -0.44, -2.49), (0.68, -0.44, -2.49), (0.60, -0.26, -2.28), (0.40, -0.26, -2.28)]], dim, smooth=20),
        limb([(0.90, -0.10, 1.15), (1.10, 0.05, 0.45), (1.05, 0.75, 0.15)], [0.23, 0.21, 0.19], hull, sides=5),
        limb([(1.04, 0.70, 0.16), (0.86, 1.22, 0.24)], [0.22, 0.16], dim, sides=3, point=0.34),
        limb([(1.06, 0.70, 0.14), (1.24, 1.22, 0.12)], [0.22, 0.14], dim, sides=3, point=0.30),
    ]
    collar = lambda r, z, squash=0.92: [(r * math.cos(2 * math.pi * k / 10), -0.22 + r * squash * math.sin(2 * math.pi * k / 10), z) for k in range(10)]
    parts = legs + [mirrored(o) for o in legs] + [
        loft([collar(0.85, 1.05), collar(1.28, 1.36), collar(1.08, 1.74), collar(0.60, 1.90)], hull, smooth=45),
        # The cabin, as rings that lie: wide at the top, bulging to the front, narrow at the hips.
        loft([[(w * math.cos(2 * math.pi * k / n), y + d * math.sin(2 * math.pi * k / n), z) for k in range(n)]
              for z, y, w, d in ((1.70, 0.45, 0.46, 0.55), (1.00, 0.55, 0.60, 0.70), (0.35, 0.50, 0.54, 0.64), (-0.25, 0.25, 0.34, 0.34))], pane, smooth=70),
        limb([(0, -0.25, 1.2), (0, -0.30, 0.5), (0, -0.05, -0.1), (0, 0.10, -0.45)], [0.62, 0.56, 0.42, 0.30], hull, sides=7, flat=0.75),
    ]
    return grown(join("Prawn", parts), 1 / 4.51)


def person(name, chest, hip, head, arms, legs, fins, tank, stout=1.0):
    """A diver out of a few limbs, a little stouter than a real one, so that they can still be told when they are small."""
    chest, hip, head = Vector(chest), Vector(hip), Vector(head)
    along = (chest - hip).normalized()
    parts = [
        limb([hip - along * 0.10, hip + along * 0.04, hip + along * 0.24, chest, chest + along * 0.12], [0.13, 0.175, 0.155, 0.225, 0.09], hull, sides=8, flat=0.62),
        ball(head, 0.135, hull, sides=8, rings=6),
        limb([Vector(tank[0]), Vector(tank[1])], [0.085, 0.085], dim, sides=6, point=0.05),
    ]
    # The mask, a dark pane before the face.
    x, y, z = head
    parts.append(loft([[(x + s * w, y + d, z + 0.015 + u * h) for s, u in ((-1, -1), (1, -1), (1, 1), (-1, 1))] for d, w, h in ((0.055, 0.118, 0.070), (0.150, 0.080, 0.048))], pane, ends=(False, True), smooth=20))
    for points, radii in ((arms, (0.045, 0.082, 0.066, 0.052)), (legs, (0.060, 0.108, 0.086, 0.062))):
        first = Vector(points[0]) - (Vector(points[1]) - Vector(points[0])).normalized() * 0.055     # A round shoulder.
        one = limb([first, *points], [k * stout for k in radii], hull, sides=5, point=0.03)
        parts += [one, mirrored(one)]
    fin = loft([[Vector(p) for p in ring] for ring in fins], dim, smooth=20)
    parts += [fin, mirrored(fin)]
    return join(name, parts)


def standing():
    o = person("Standing", chest=(0, 0, 1.36), hip=(0, 0, 0.92), head=(0, 0.01, 1.67), tank=[(0, -0.20, 1.02), (0, -0.20, 1.42)],
               arms=[(0.225, 0, 1.40), (0.32, 0.0, 1.13), (0.35, 0.10, 0.86)], legs=[(0.11, 0, 0.90), (0.14, 0.02, 0.48), (0.16, -0.02, 0.10)],
               fins=[[(0.09, -0.10, 0.0), (0.23, -0.10, 0.0), (0.21, -0.10, 0.13), (0.11, -0.10, 0.13)], [(0.08, 0.21, 0.0), (0.27, 0.21, 0.0), (0.26, 0.21, 0.05), (0.09, 0.21, 0.05)]])
    return grown(o, 1 / 1.80, (0, 0, -0.90))


def swimming():
    o = person("Swimming", chest=(0, 0.42, 0.03), hip=(0, -0.02, 0.0), head=(0, 0.74, 0.08), tank=[(0, 0.02, 0.19), (0, 0.44, 0.22)],
               arms=[(0.22, 0.44, 0.02), (0.40, 0.64, -0.05), (0.26, 0.98, -0.02)], legs=[(0.10, -0.02, 0.0), (0.14, -0.44, 0.03), (0.17, -0.80, 0.0)],
               fins=[[(0.12, -0.78, 0.035), (0.22, -0.78, 0.035), (0.22, -0.78, -0.035), (0.12, -0.78, -0.035)], [(0.09, -1.22, -0.005), (0.36, -1.22, -0.005), (0.36, -1.22, -0.035), (0.09, -1.22, -0.035)]], stout=1.25)
    return grown(o, 1 / 2.20, (0, 0.12, 0))


def pin():
    """A drop with a round hole. Its middle is light and its edge dark, so that it stands out before any ground."""
    face, edge, side = tone("face", 1.0), tone("edge", 0.45), tone("side", 0.24)
    n, up, r, hole, deep = 18, 0.66, 0.34, 0.135, 0.085

    def drop(r, tip):
        """Round at the top; from where the straight sides touch the circle they run to the tip."""
        far, points = up - tip, []
        touch = math.asin(r / far)          # How far below the middle the sides leave the circle.
        for k in range(n - 1):
            a = -touch + (math.pi + 2 * touch) * k / (n - 2)
            points.append((r * math.cos(a), up + r * math.sin(a)))
        return points + [(0, tip)]

    def ring(points, y):
        return [(x, y, z) for x, z in points]

    outer, inner = drop(r, 0.0), drop(r - 0.055, 0.105)
    middle = [math.atan2(z - up, x) for x, z in inner]
    round_ = [(hole * math.cos(a), up + hole * math.sin(a)) for a in middle]
    parts = []
    for s in (1, -1):
        parts.append(loft([ring(round_, s * deep), ring(inner, s * deep)], face, ends=(False, False), smooth=10))
        parts.append(loft([ring(inner, s * deep), ring(outer, s * deep * 0.45)], edge, ends=(False, False), smooth=10))
    parts.append(loft([ring(outer, deep * 0.45), ring(outer, -deep * 0.45)], side, ends=(False, False), smooth=80))
    parts.append(loft([ring(round_, deep), ring(round_, -deep)], side, ends=(False, False), smooth=80))
    o = join("Pin", parts)
    axis = Vector((0, 0, up))
    for p in o.data.polygons:                           # Each part was closed for itself, so which side is out is told here.
        mat = o.data.materials[p.material_index].name
        c = p.center
        out = Vector((0, 1 if c.y > 0 else -1, 0)) if mat in ("face", "edge") else Vector((c.x, 0, c.z - up))
        if mat == "side" and (c - axis - Vector((0, c.y, 0))).length < hole * 1.05:
            out = -out
        if p.normal.dot(out) < 0:
            p.flip()
    return o


def foam(name, seed, most=390):
    """A soft heap of froth: many bubbles melted into one skin."""
    dice = random.Random(seed)
    data = bpy.data.metaballs.new("m")
    data.resolution, data.threshold = 0.09, 0.5
    o = link(bpy.data.objects.new("m", data))
    spots = [((0, 0, -0.05), 0.98)]
    for k in range(13):
        a, tilt = k * 2.39996 + dice.uniform(-0.3, 0.3), math.asin(-0.70 + 1.62 * (k + 0.5) / 13)
        far = 0.66 + dice.uniform(-0.04, 0.08)
        spots.append(((far * math.cos(tilt) * math.cos(a), far * math.cos(tilt) * math.sin(a), far * 0.86 * math.sin(tilt)), dice.uniform(0.38, 0.62)))
    for at, size in spots:
        e = data.elements.new()
        e.co, e.radius = at, size
    bpy.context.view_layer.update()
    me = bpy.data.meshes.new_from_object(o.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(o, do_unlink=True)
    made = link(bpy.data.objects.new(name, me))
    fine = count(made)
    m = made.modifiers.new("d", "DECIMATE")
    m.ratio = most / fine
    m.use_collapse_triangulate = True
    apply(made)
    far = max(v.co.length for v in made.data.vertices)
    made.data.transform(Matrix.Scale(1.0 / far, 4))
    made.data.materials.clear()
    made.data.materials.append(hull)
    return shade(made, 180)


FLAT = {"Cyclops": dict(low=0.24, hollow=0.85, reach=0.12), "Seamoth": dict(low=0.24, hollow=0.85, reach=0.35), "Prawn": dict(low=0.24, hollow=0.85, reach=0.25),
        "Standing": dict(low=0.28, hollow=0.85, reach=0.18), "Swimming": dict(low=0.28, hollow=0.85, reach=0.18), "Pin": dict(low=0.86, hollow=0.0),
        "Foam1": dict(low=0.48, hollow=0.80, reach=0.55, cold=0.30)}
figures = [cyclops(), seamoth(), prawn(), standing(), swimming(), pin(), foam("Foam1", 2), foam("Foam2", 9), foam("Foam3", 23)]
for o in figures:
    how = FLAT.get(o.name) or FLAT["Foam1"]
    simple_faces(o)
    shaded(o, **how)
    o["skipbake"] = 1
    print("HB figure", o.name, count(o), "triangles", [round(v, 2) for v in o.dimensions])


# ---------- Their pictures ----------

def plain(name, color):
    """What the game's plain look makes of them: its colour times that of the corners, and no light at all."""
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    t = m.node_tree
    t.nodes.clear()
    out, glow = t.nodes.new("ShaderNodeOutputMaterial"), t.nodes.new("ShaderNodeEmission")
    a, mix = t.nodes.new("ShaderNodeVertexColor"), t.nodes.new("ShaderNodeMix")
    a.layer_name, mix.data_type, mix.blend_type = "tint", "RGBA", "MULTIPLY"
    mix.inputs[0].default_value = 1.0
    mix.inputs[7].default_value = (*color, 1)
    t.links.new(a.outputs[0], mix.inputs[6])
    t.links.new(mix.outputs[2], glow.inputs[0])
    t.links.new(glow.outputs[0], out.inputs[0])
    return m


def picture(folder, word, at, target, lens):
    preview(folder, {word: (at, target)}, size=(1600, 1000), baked=False, samples=8, lens=lens, name="view")
    scene = bpy.context.scene
    scene.view_settings.view_transform = "Standard"     # As the game shows a colour that knows no light.
    bg = next(n for n in scene.world.node_tree.nodes if n.type == "BACKGROUND")
    bg.inputs["Color"].default_value = (0.010, 0.030, 0.045, 1)
    bg.inputs["Strength"].default_value = 1.0
    bpy.ops.render.render(write_still=True)


def figure_pictures(folder):
    for o in figures:
        o.hide_render = True
    amber, cyan, green, white = plain("amber", (1, 0.62, 0.12)), plain("cyan", (0.1, 0.85, 1.0)), plain("green", (0.35, 1.0, 0.3)), plain("white", (0.9, 0.9, 0.9))
    look = {"Cyclops": cyan, "Seamoth": amber, "Prawn": amber, "Standing": green, "Swimming": green, "Pin": cyan}
    shown = []

    def put(name, at, size, turn, mat=None):
        o = copy(bpy.data.objects[name], "show", at=at, turn=(0, 0, turn), parent=None)
        o.scale = (size,) * 3
        o.data.materials.clear()
        o.data.materials.append(mat or look.get(name, white))
        for p in o.data.polygons:
            p.material_index = 0
        o.hide_render = False
        shown.append(o)

    put("Cyclops", (-1.0, 1.0, 1.0), 2.4, 235)
    put("Cyclops", (1.5, 1.0, 1.05), 2.4, 60)
    for k, (name, turn) in enumerate((("Seamoth", 215), ("Seamoth", 20), ("Prawn", 205), ("Prawn", 60), ("Standing", 205), ("Swimming", 235))):
        put(name, (-2.2 + k * 0.92, 0, 0), 0.85, turn)
    for k, turn in enumerate((0, 35)):
        put("Pin", (0.95 + k * 0.6, -0.8, -1.35), 0.7, turn)
    for k in range(3):
        put(f"Foam{k + 1}", (-2.0 + k * 0.95, -0.8, -1.0), 0.42, 20)
    picture(folder, "figures", (0.05, -6.0, 2.2), (0.05, 0, 0.0), 38)
    for o in shown:
        bpy.data.objects.remove(o, do_unlink=True)
    shown.clear()
    # As large as they are in the hologram and on the map, from half a metre away.
    for k, (name, size) in enumerate((("Seamoth", 0.07), ("Prawn", 0.075), ("Standing", 0.08), ("Swimming", 0.028), ("Seamoth", 0.018), ("Prawn", 0.02), ("Pin", 0.022), ("Cyclops", 0.054))):
        for row, turn in enumerate((215, 60, 300)):
            put(name, (-0.22 + k * 0.062, 0, 0.07 - row * 0.09), size, turn)
    picture(folder, "tiny", (0, -0.5, 0.22), (0, 0, -0.02), 34)
    for o in shown:
        bpy.data.objects.remove(o, do_unlink=True)


# ---------- The two machines ----------

def shining(name, color, glow, **more):
    m = Mat(name, color, glow=glow, **more)
    light = m.node("ShaderNodeRGB")
    light.outputs[0].default_value = (*glow, 1)
    m.glow_socket = light.outputs[0]
    return m


BLACK = (0, 0, 0)
white = shining("white", (0.58, 0.58, 0.55), BLACK, rough=0.42, wear=0.18, wear_size=0.0018, wear_color=(0.30, 0.31, 0.32), wear_metal=0.6, dirt=0.6, dirt_size=0.02, grain=0.03)
clean = shining("clean", (0.58, 0.58, 0.55), BLACK, rough=0.42, dirt=0.5, dirt_size=0.006, grain=0.03)     # For thin plates, which wear would lay bare.
iron = shining("iron", (0.030, 0.031, 0.034), BLACK, rough=0.62, wear=0.25, wear_size=0.0015, wear_color=(0.16, 0.16, 0.17), wear_metal=1.0, dirt=0.4, grain=0.08)
steel = shining("steel", (0.42, 0.42, 0.41), BLACK, metal=1.0, rough=0.36, dirt=0.5, dirt_size=0.015, grain=0.05)
brass = shining("brass", (0.62, 0.40, 0.14), BLACK, metal=1.0, rough=0.30, dirt=0.7, dirt_size=0.008, grain=0.05)
rubber = shining("rubber", (0.020, 0.021, 0.023), BLACK, rough=0.75, dirt=0.3)
orange = shining("orange", (0.78, 0.22, 0.02), BLACK, rough=0.38, dirt=0.4, grain=0.02)
blue = shining("blue", (0.03, 0.26, 0.52), BLACK, rough=0.38, dirt=0.4, grain=0.02)
ink = shining("ink", (0.030, 0.033, 0.036), BLACK, rough=0.6, dirt=0, grain=0)
clear = shining("clear", (0.105, 0.150, 0.165), (0.002, 0.004, 0.005), rough=0.07, dirt=0.25, dirt_size=0.012, grain=0)          # Empty glass, as it looks from outside.
water = shining("water", (0.020, 0.200, 0.300), (0.004, 0.085, 0.130), rough=0.06, dirt=0, grain=0)


def embers():
    """Coals: dark crusts and light from the cracks between them. Some have gone cold."""
    m = Mat("embers", (0.024, 0.020, 0.018), rough=0.9, dirt=0.0, grain=0.2, glow=(1, 0.3, 0.05))
    at, bend, cells, ramp = m.node("ShaderNodeTexCoord"), m.node("ShaderNodeTexNoise"), m.node("ShaderNodeTexVoronoi"), m.node("ShaderNodeValToRGB")
    bend.inputs["Scale"].default_value = 34.0
    m.t.links.new(at.outputs["Object"], bend.inputs["Vector"])
    cells.feature, cells.inputs["Scale"].default_value = "DISTANCE_TO_EDGE", 46.0
    m.t.links.new(m.mix(at.outputs["Object"], bend.outputs["Color"], 0.022), cells.inputs["Vector"])
    for k, (place, color) in enumerate(((0.0, (1.0, 0.50, 0.09, 1)), (0.05, (0.80, 0.13, 0.008, 1)), (0.15, (0.13, 0.010, 0.0005, 1)), (0.34, (0.012, 0.001, 0.0, 1)))):
        e = ramp.color_ramp.elements[k] if k < 2 else ramp.color_ramp.elements.new(place)
        e.position, e.color = place, color
    m.t.links.new(cells.outputs["Distance"], ramp.inputs[0])
    m.glow_socket = m.mix((0.030, 0.003, 0.0002), ramp.outputs[0], m.ramp(bend.outputs[0], 0.36, 0.60))
    return m


def back():
    """The wall behind the coals, lit by them from below."""
    m = Mat("back", (0.016, 0.014, 0.013), rough=0.9, dirt=0, grain=0.1, glow=(1, 0.3, 0.05))
    at, split, ramp = m.node("ShaderNodeTexCoord"), m.node("ShaderNodeSeparateXYZ"), m.node("ShaderNodeValToRGB")
    m.t.links.new(at.outputs["Object"], split.inputs[0])
    fit = m.node("ShaderNodeMapRange")
    fit.inputs["From Min"].default_value, fit.inputs["From Max"].default_value = FIRE[1] - 0.05, FIRE[1] + 0.12
    m.t.links.new(split.outputs["Z"], fit.inputs["Value"])
    ramp.color_ramp.elements[0].color, ramp.color_ramp.elements[1].color = (0.30, 0.050, 0.004, 1), (0.012, 0.0012, 0.0, 1)
    m.t.links.new(fit.outputs[0], ramp.inputs[0])
    m.glow_socket = ramp.outputs[0]
    return m


FIRE, PIPE = (0.0, -0.455), 0.306       # The middle of the window, and the strip beside the label where pipe and tube go up.


def rect(x0, x1, z0, z1, r, segments=4):
    return round_profile([(x0, z0), (x1, z0), (x1, z1), (x0, z1)], r, segments)


def front(name, outline, thick, mat, bevel=0.0, segments=1, holes=(), out=0.0):
    """A plate on the door, drawn as (x, z). out: how far from the door its back is. Drawn larger, as the kit fills small holes."""
    grow = lambda points: [(x * 100, z * 100) for x, z in points]
    o = plate(name, grow(outline), thick * 100, mat, bevel=bevel * 100, segments=segments, holes=[grow(h) for h in holes])
    o.data.transform(Matrix.Scale(0.01, 4))
    o.data.transform(Matrix(((1, 0, 0, 0), (0, 0, 1, out), (0, 1, 0, 0), (0, 0, 0, 1))))
    o.data.flip_normals()       # That was a mirror.
    return seen(o)


def seen(o):
    """Without what only the door sees."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if f.normal.y < -0.7 and f.calc_center_median().y < 0.02], context="FACES")
    bm.to_mesh(o.data)
    bm.free()
    return o


def round_(name, profile, mat, at, sides=40, closed=False):
    """Turned around an axis that points at you. profile: (radius, out)."""
    o = lathe(name, profile, mat, sides=sides, closed=closed)
    o.data.transform(Matrix(((1, 0, 0, at[0]), (0, 0, 1, 0), (0, -1, 0, at[1]), (0, 0, 0, 1))))
    return seen(o)


def bolt(x, z, out, r=0.0055, mat=None):
    return round_("bolt", [(r, out), (r * 0.94, out + 0.0032), (0, out + 0.0044)], mat or steel, (x, z), sides=8)


def word(words, size, x, z, out, mat=ink):
    t = text("word", words, size, mat, font=SIGN)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(14), verts=bm.verts, edges=bm.edges)
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(t.data)
    bm.free()
    t.data.transform(Matrix(((-1, 0, 0, x), (0, 0, 1, out), (0, 1, 0, z), (0, 0, 0, 1))))
    for p in t.data.polygons:
        if p.normal.y < 0:
            p.flip()
    return t


def pipe(points, r, mat, sides=14, per=6):
    path = [Vector(p) for p in smooth_path(points, per=per)]
    k = 1
    while k < len(path) - 1:        # Straight pieces need no rings in between.
        if (path[k] - path[k - 1]).angle(path[k + 1] - path[k]) < math.radians(1.2):
            del path[k]
        else:
            k += 1
    return sweep("pipe", path, [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides)) for k in range(sides)], mat, up=(0, 1, 0))


def collar(x, z, r, high, out, mat, sides=16, end=0):
    """A ring around something that stands along z. Only its outside: what it holds fills it. Where that ends within it, the ring is
    closed: end=1 above, -1 below."""
    low, up = 0.0 if end < 0 else r - 0.006, 0.0 if end > 0 else r - 0.006
    o = lathe("collar", [(low, -high / 2), (r - 0.0008, -high / 2), (r, 0.0), (r - 0.0008, high / 2), (up, high / 2)], mat, sides=sides)
    o.data.transform(Matrix.Translation((x, out, z)))
    return o


def clamp(z, out, r):
    """Holds the pipe to the door: a band around it and two ears with bolts."""
    return [collar(PIPE, z, r + 0.0025, 0.016, out, iron, sides=16), front("ears", rect(PIPE - r - 0.020, PIPE + r + 0.020, z - 0.010, z + 0.010, 0.005, 2), 0.006, iron, bevel=0.0012),
            bolt(PIPE - r - 0.011, z, 0.006, 0.0045), bolt(PIPE + r + 0.011, z, 0.006, 0.0045)]


def burner():
    x, z = FIRE
    parts = [
        # The housing: a white shell, a dark seam, and the iron ring that holds the pane.
        round_("shell", [(0.178, 0.0), (0.178, 0.016), (0.172, 0.026), (0.150, 0.040), (0.143, 0.042)], white, FIRE, sides=40),
        round_("seam", [(0.143, 0.042), (0.137, 0.037)], rubber, FIRE, sides=40),
        round_("ring", [(0.138, 0.036), (0.138, 0.048), (0.134, 0.052), (0.116, 0.052), (0.112, 0.048), (0.110, 0.003)], iron, FIRE, sides=40),
        front("foot", rect(-0.070, 0.070, z - 0.205, z - 0.160, 0.012, 3), 0.024, white, bevel=0.005, segments=2),
        word("HOT", 0.0200, 0.0, z - 0.1925, 0.0242),
    ]
    for k in range(8):
        a = math.radians(22.5 + 45 * k)
        parts.append(bolt(x + 0.125 * math.cos(a), z + 0.125 * math.sin(a), 0.052))
    for k in (-1, 0, 1):    # The bars before the fire, a little bent outwards.
        half = math.sqrt(0.113 ** 2 - (0.046 * k) ** 2)
        path = [(x + 0.046 * k, 0.040 + 0.010 * (1 - (t / 4) ** 2), z + half * t / 4) for t in (-4, -2, 0, 2, 4)]
        parts.append(sweep("bar", path, [(0.0045 * math.cos(math.pi * i / 3), 0.0045 * math.sin(math.pi * i / 3)) for i in range(6)], iron, up=(1, 0, 0)))
    # The damper: a small orange wheel on the shell.
    a = math.radians(-32)
    at = (x - 0.196 * math.cos(a), z + 0.196 * math.sin(a))
    parts += [round_("hub", [(0.012, 0.0), (0.012, 0.022), (0.009, 0.024), (0, 0.024)], iron, at, sides=14),
              round_("wheel", round_profile([(0.024, 0.018), (0.024, 0.030), (0.0135, 0.030), (0.0135, 0.018)], 0.004, 1), orange, at, sides=18, closed=True)]
    # The flue: out of the shell, round the corner and up beside the label, with a small hat.
    out = 0.034
    parts.append(limb([(0.110, 0.012, z + 0.081), (0.176, 0.026, z + 0.116), (0.184, 0.0275, z + 0.1195)], [0.0310, 0.0310, 0.0270], white, sides=20, up=(0, 1, 0)))
    parts.append(pipe([(0.160, 0.024, z + 0.107), (0.190, 0.029, z + 0.122), (0.245, out, z + 0.140), (0.288, out, z + 0.168), (PIPE, out, z + 0.230), (PIPE, out, 0.0), (PIPE, out, 0.30), (PIPE, out, 0.575)], 0.0235, steel, per=4))
    parts += [collar(PIPE, 0.180, 0.0265, 0.012, out, iron), collar(PIPE, z + 0.250, 0.0265, 0.012, out, iron)]
    for up in (0.02, 0.42):
        parts += clamp(up, out, 0.0235)
    hat = lathe("hat", [(0.0, 0.040), (0.012, 0.039), (0.036, 0.022), (0.037, 0.018), (0.0, 0.018)], iron, sides=20)
    hat.data.transform(Matrix.Translation((PIPE, 0.040, 0.590)))
    parts += [hat, collar(PIPE, 0.597, 0.017, 0.040, out, rubber, sides=14), collar(PIPE, 0.572, 0.0265, 0.010, out, iron)]
    return join("Burner", parts)


def fire(holder):
    """What glows: a heap of coals behind the bars and the wall behind it."""
    r, dice = 0.1115, random.Random(8)
    bm = bmesh.new()
    n, m = 26, 10
    bumps = [(dice.uniform(-r, r), dice.uniform(0.012, 0.022), dice.uniform(0.008, 0.018)) for _ in range(9)]
    top = lambda x: -0.022 + 0.018 * math.cos(x / r * 1.5) + max([0.0] + [h * math.sqrt(max(0.0, 1 - ((x - a) / w) ** 2)) for a, w, h in bumps])
    lumps = [(dice.uniform(-r, r), dice.uniform(-r, 0.01), dice.uniform(0.014, 0.024), dice.uniform(0.008, 0.017)) for _ in range(40)]
    rows = []
    for j in range(m + 1):
        row = []
        for i in range(n + 1):
            x = -r + 2 * r * i / n
            low = -math.sqrt(max(0.0, r * r - x * x))
            high = min(top(x), -low)
            z = low + (high - low) * j / m
            near = min(1.0, 5 * (1 - math.hypot(x, z) / r))      # At the iron ring it lies behind the ring.
            y = 0.010 + 0.014 * (1 - j / m) + near * max([0.0] + [h * math.sqrt(max(0.0, 1 - ((x - a) ** 2 + (z - b) ** 2) / s ** 2)) for a, b, s, h in lumps])
            row.append(bm.verts.new((x, y if j < m else 0.006, z)))
        rows.append(row)
    for a, b in zip(rows, rows[1:]):
        for i in range(n):
            bm.faces.new((a[i], a[i + 1], b[i + 1], b[i]))
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
    coals = from_bmesh("coals", bm, embers(), smooth=60)
    for p in coals.data.polygons:
        if p.normal.y < 0:
            p.flip()
    coals.data.transform(Matrix.Translation((FIRE[0], 0, FIRE[1])))
    wall = round_("wall", [(0.1115, 0.004), (0.0, 0.004)], back(), FIRE, sides=32)
    o = join("Embers", [coals, wall])
    o.parent = holder
    return o


FOOT, FULL = -0.515, 1.060      # Where the water begins in its tube, and how high it stands when a bottle is ready.


def water_maker():
    out = 0.034
    tube, r = cylinder("tube", 0.0215, FULL + 0.03, clear, sides=20, at=(PIPE, out, FOOT + FULL / 2)), 0.0215
    parts = [tube]
    for z, high in ((FOOT - 0.010, 0.036), (FOOT + FULL + 0.012, 0.036)):
        parts += [collar(PIPE, z, 0.0285, high, out, white, end=-1 if z < 0 else 1), collar(PIPE, z + (0.022 if z < 0 else -0.022), 0.0262, 0.008, out, rubber)]
    parts += clamp(FOOT - 0.010, out, 0.0285) + clamp(FOOT + FULL + 0.012, out, 0.0285)
    parts += [cylinder("valve", 0.007, 0.018, brass, bevel=0.0015, sides=10, segments=1, at=(PIPE, out, FOOT + FULL + 0.038)), collar(PIPE, FOOT + FULL + 0.050, 0.011, 0.008, out, brass, sides=12, end=1)]
    # The scale: a white strip with a mark for every tenth, long ones where a salt or a bottle comes out.
    parts.append(front("scale", rect(0.2535, 0.2790, FOOT + 0.012, FOOT + FULL - 0.006 + 0.020, 0.005, 3), 0.0025, clean, bevel=0.0008))
    for k in range(1, 11):
        long_ = 0.0150 if k % 5 == 0 else 0.0080
        parts.append(front("mark", [(0.2775 - long_, FOOT + FULL * k / 10 - 0.0012), (0.2775, FOOT + FULL * k / 10 - 0.0012), (0.2775, FOOT + FULL * k / 10 + 0.0012), (0.2775 - long_, FOOT + FULL * k / 10 + 0.0012)], 0.0004, blue if k % 5 == 0 else ink, out=0.0024))
    # The filter below: a white box with a dark face, two rows of slots and the word.
    x, z = 0.030, -0.395
    parts += [
        front("box", rect(x - 0.150, x + 0.150, z - 0.088, z + 0.088, 0.032, 5), 0.044, white, bevel=0.009, segments=3),
        front("face", rect(x - 0.128, x + 0.128, z - 0.066, z + 0.066, 0.018, 4), 0.0015, rubber, out=0.0436),
        front("inset", rect(x - 0.1245, x + 0.1245, z - 0.0625, z + 0.0625, 0.015, 4), 0.0030, clean, bevel=0.0010, out=0.0436),
        word("WATER", 0.030, x + 0.058, z + 0.022, 0.0467),
    ]
    for k in range(5):
        parts.append(front("slit", rect(x + 0.012, x + 0.104, z - 0.010 - k * 0.0095, z - 0.0055 - k * 0.0095, 0.0022, 1), 0.0006, rubber, out=0.0464))
    # From the tube into the box.
    parts.append(pipe([(PIPE, out, FOOT - 0.020), (PIPE, out, FOOT - 0.050), (PIPE - 0.022, out, FOOT - 0.076), (PIPE - 0.075, out, FOOT - 0.080), (0.170, out, FOOT - 0.072), (0.132, 0.030, FOOT - 0.040), (0.120, 0.024, z - 0.080)], 0.0105, steel, sides=8, per=4))
    # The tap: comes out of the box towards you and bends down, with a blue wheel on top.
    t = x - 0.070
    parts += [
        round_("flange", [(0.026, 0.045), (0.026, 0.051), (0.023, 0.053), (0.0, 0.053)], brass, (t, z + 0.004), sides=20),
        pipe([(t, 0.050, z + 0.004), (t, 0.074, z + 0.004), (t, 0.094, z + 0.001), (t, 0.104, z - 0.014), (t, 0.105, z - 0.040)], 0.0095, brass, sides=10, per=3),
        cylinder("mouth", 0.0125, 0.012, brass, bevel=0.002, sides=14, segments=1, at=(t, 0.105, z - 0.042)),
        cylinder("stem", 0.0052, 0.034, steel, sides=10, at=(t, 0.078, z + 0.024)),
        cylinder("nut", 0.0125, 0.016, brass, bevel=0.002, sides=6, segments=1, at=(t, 0.078, z + 0.008)),
    ]
    wheel = lathe("wheel", round_profile([(0.024, -0.0045), (0.024, 0.0045), (0.0165, 0.0045), (0.0165, -0.0045)], 0.0035, 1), blue, sides=18, closed=True)
    wheel.location = (t, 0.078, z + 0.040)
    parts.append(wheel)
    for turn in (0, 90):
        spoke = box("spoke", (0.038, 0.0050, 0.0040), blue)
        spoke.location, spoke.rotation_euler = (t, 0.078, z + 0.040), (0, 0, math.radians(turn + 45))
        parts.append(spoke)
    # A tray for the drops.
    low = z - 0.232
    parts += [
        front("apron", rect(t - 0.066, t + 0.066, low - 0.004, low + 0.046, 0.010, 3), 0.008, white, bevel=0.002),
        flat("rim", rect(t - 0.062, t + 0.062, 0.004, 0.142, 0.022, 4), 0.018, white, low, bevel=0.003, holes=[rect(t - 0.055, t + 0.055, 0.012, 0.135, 0.016, 3)]),
        flat("grid", rect(t - 0.057, t + 0.057, 0.010, 0.137, 0.017, 3), 0.004, rubber, low + 0.006),
    ]
    for k in range(7):
        parts.append(flat("rib", rect(t - 0.052, t + 0.052, 0.022 + k * 0.0155, 0.0275 + k * 0.0155, 0.0022, 1), 0.0035, steel, low + 0.0085))
    return join("Water", parts)


def flat(name, outline, thick, mat, up, bevel=0.0, holes=()):
    """A plate that lies, drawn as (x, y)."""
    grow = lambda points: [(x * 100, y * 100) for x, y in points]
    o = plate(name, grow(outline), thick * 100, mat, bevel=bevel * 100, segments=1, holes=[grow(h) for h in holes])
    o.data.transform(Matrix.Translation((0, 0, up)) @ Matrix.Scale(0.01, 4))
    return o


def level(holder):
    """The water in the tube, one high; the game stretches it. Its upper end is lighter, as water is where it meets the glass."""
    rim = shining("rim", (0.10, 0.42, 0.52), (0.030, 0.230, 0.310), rough=0.06, dirt=0, grain=0)
    o = join("Level", [lathe("column", [(0.0222, 0.0), (0.0222, 0.996)], water, sides=20), lathe("rim", [(0.0222, 0.996), (0.0222, 1.0), (0.0, 1.0)], rim, sides=20)])
    o.location = (PIPE, 0.034, FOOT)
    o.parent = holder
    return o


def fill(folder):
    """What no face uses takes the colours around it. It packs far smaller, and nothing black creeps in at the edges."""
    there = np.load(os.path.join(folder, "main_base.npy")).max(2, keepdims=True) > 0
    for kind in ("base", "metal", "rough", "ao", "glow"):
        path = os.path.join(folder, f"main_{kind}.npy")
        a, share, steps = np.load(path).astype(np.float32) * there, there.astype(np.float32), []
        while a.shape[0] > 1:
            steps.append((a, share > 0))
            n = a.shape[0] // 2
            a, share = a.reshape(n, 2, n, 2, -1).sum((1, 3)), share.reshape(n, 2, n, 2, 1).sum((1, 3))
            a, share = a / np.maximum(share, 1), (share > 0).astype(np.float32)
        for finer, used in reversed(steps):
            a = np.where(used, finer, a.repeat(2, 0).repeat(2, 1))
        np.save(path, a.astype(np.uint16))


def machine_pictures(folder, baked, name):
    door = Mat("door", (0.16, 0.20, 0.25), rough=0.5)
    screen = Mat("screen", (0.004, 0.004, 0.005), rough=0.3, dirt=0)
    for o in figures:
        o.hide_render = True
    stand = []
    for x in (-0.5, 0.5):       # The door they are screwed to, with its label and the handle.
        for o in (plate("door", rect(x - 0.365, x + 0.383, -0.69, 0.70, 0.03), 0.02, door), plate("screen", rect(x - 0.257, x + 0.246, -0.070, 0.130, 0.015), 0.021, screen), plate("handle", rect(x - 0.365, x - 0.310, -0.05, 0.15, 0.010), 0.0205, screen)):
            o.data.transform(Matrix(((1, 0, 0, 0), (0, 0, 1, -0.02), (0, 1, 0, 0), (0, 0, 0, 1))))
            o.data.flip_normals()
            stand.append(o)
    burn.location, wet.location = (0.5, 0, 0), (-0.5, 0, 0)
    column.scale = (1, 1, FULL * 0.62)
    if not baked:
        for m in ALL.values():
            m.show("bsdf")
    views = {"machines": ((0.0, 2.05, 0.25), (0, 0, 0)), "burner": ((0.75, 0.62, -0.28), (0.55, 0, -0.43)), "water": ((-0.66, 0.66, -0.25), (-0.42, 0, -0.42))}
    for word, view in views.items():
        preview(folder, {word: view}, baked=baked, name=name, samples=48, lens=33, light=0.0, size=(1200, 1000))
        for k, (at, power) in enumerate((((1.2, 2.2, 1.6), 45), ((-1.8, 1.6, 0.4), 14))):
            l = bpy.data.lights.new("l", "AREA")
            l.energy, l.size = power, 0.8
            lo = link(bpy.data.objects.new("l", l))
            look_at(lo, at, (0, 0, 0))
        bg = next(n for n in bpy.context.scene.world.node_tree.nodes if n.type == "BACKGROUND")
        bg.inputs["Strength"].default_value = 0.35
        bpy.ops.render.render(write_still=True)
        for o in [o for o in bpy.context.scene.objects if o.type in ("LIGHT", "CAMERA")]:
            bpy.data.objects.remove(o, do_unlink=True)


folder = os.path.join(hbkit.WORK, "smallparts")
os.makedirs(folder, exist_ok=True)
if "figures" in sys.argv:
    figure_pictures(folder)
else:
    burn, wet = burner(), water_maker()
    coals, column = fire(burn), level(wet)
    for o in (burn, wet, coals, column):
        print("HB machine", o.name, count(o), "triangles", [round(v, 3) for v in o.dimensions])
    if "shape" in sys.argv:
        machine_pictures(folder, False, "shape")
    else:
        column.scale = (1, 1, FULL)
        coals["texels"], burn["texels"], wet["texels"] = 1.5, 1.0, 1.0
        finish("smallparts", size=512, samples=96, ao_distance=0.05, glow=True, objs=[burn, wet, coals, column], apart=[wet, column], materials={"embers": "embers", "back": "embers", **{name: "figure" for name in TONE}})
        fill(folder)
        with open(os.path.join(folder, "looks.json"), "w") as f:
            json.dump({"main": {"kind": 0, "set": "main", "quality": 86, "quality_data": 74, "flat": True, "shrink_glow": 1},
                       "embers": {"kind": 0, "set": "main"}, "figure": {"kind": 1, "set": "", "color": [1, 1, 1, 1]}}, f)
        machine_pictures(folder, True, "view")
