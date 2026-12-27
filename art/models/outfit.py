"""Small things that the ship and the Seaglide lacked, all on one sheet of pictures. The game puts each one in its place.

WheelQuarter, WheelHub: the wheel of the dive hatch (HatchLook.cs). The origin is the middle of the game's own wheel, z is the
    axle. The quarter is there once and the game sets it four times. Its rim is as thick as the game's own and in the same
    place, because the hands that turn it are the game's.
Rail: the rail on the hull beside that hatch (ShipOutfit.cs). x runs along it and z away from the hull, from the middle of the bar.
TowEye: at the stern (ShipOutfit.cs), for whoever is towed behind the ship on a Prawn Suit's hook. The origin is on the hull in the
    middle of its plate, which faces -y; z is up.
Gauge, Lamp0 to Lamp4: the Seaglide's battery (GlideGauge.cs), around the edge of its round screen. The origin is the middle of
    that screen, so far down that it is level with the housing; y is the way ahead and z up.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

SIGN = os.path.join(hbkit.CC0, "fonts", "rajdhani", "Rajdhani-Bold.ttf")
rad = math.radians

reset()
PAINT = {"color": (0.74, 0.40, 0.022), "rough": 0.40, "dirt": 0.6, "dirt_size": 0.010, "hammer": 0.04, "hammer_size": 500}
yellow = Mat("yellow", wear=0.55, wear_color=(0.36, 0.36, 0.37), wear_metal=0.9, wear_rough=0.4, **PAINT)
whole = Mat("whole", **PAINT)               # The same paint, not worn: where one part goes into another, it would shine like an edge.
orange = Mat("orange", (0.72, 0.165, 0.018), rough=0.44, wear=0.75, wear_size=0.005, wear_color=(0.26, 0.26, 0.27), wear_metal=0.9, dirt=0.6, dirt_size=0.03)
dark = Mat("dark", (0.045, 0.048, 0.052), rough=0.50, dirt=0.4)
STEEL = {"color": (0.42, 0.43, 0.45), "metal": 1.0, "rough": 0.34, "grain": 0.12, "dirt": 0.6, "dirt_size": 0.006}
steel, shaft = Mat("steel", **STEEL), Mat("shaft", **STEEL)
grey = Mat("grey", (0.075, 0.080, 0.090), rough=0.38, wear=0.5, wear_size=0.0012, wear_color=(0.42, 0.43, 0.45), dirt=0.3, dirt_size=0.003)


def ribbed(name, height):
    """Rubber with fine grooves. height: from a material and its place to a number that goes up by one from groove to groove."""
    m = Mat(name, (0.030, 0.031, 0.033), rough=0.62, grain=0.10, wear=0.0, dirt=0.35, dirt_size=0.006)
    split = m.node("ShaderNodeSeparateXYZ")
    m.t.links.new(m.where, split.inputs[0])
    wave = m.math("SINE", m.math("MULTIPLY", height(m, *split.outputs[:3]), 2 * math.pi), 0)
    bump = m.node("ShaderNodeBump", Strength=1.0, Distance=0.0010)
    m.t.links.new(m.ramp(wave, -1.0, -0.25), bump.inputs["Height"])
    m.t.links.new(bump.outputs["Normal"], m.bsdf.inputs["Normal"])
    return m


around = ribbed("rubber", lambda m, x, y, z: m.math("MULTIPLY", m.math("ARCTAN2", y, x), 200 / (2 * math.pi)))
along = ribbed("rubber2", lambda m, x, y, z: m.math("MULTIPLY", x, 1 / 0.0095))


# ---------- Room on the sheet ----------

ROOM = {"shaft": 0.35, "label": 1.35}       # For some materials, times what the whole thing gets ("texels").
kit_unwrap = hbkit.unwrap


def unwrap(objs, size, margin=4, **more):
    """As the kit does it. But the words get more room than the rest of their thing, and what lies in the dark gets less."""
    kit_unwrap(objs, size, margin=margin, **more)
    for o in objs:
        uv = o.data.uv_layers["bake"].uv
        for p in o.data.polygons:
            k = ROOM.get(o.data.materials[p.material_index].name, 1.0)
            for i in p.loop_indices if k != 1.0 else ():
                uv[i].vector *= k
    activate(*objs)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=margin / size, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


hbkit.unwrap = unwrap


# ---------- Printed words ----------

def printed(name, ground, ink, words, wide, rough, **more):
    """A material with words on it. words: meshes of letters in x and y, metres. wide: how much of x and y the picture covers."""
    n = 1024
    page = np.zeros((n * 2, n * 2), np.float32)
    for o in words:
        o.data.calc_loop_triangles()
        at = (np.array([v.co[:2] for v in o.data.vertices]) / wide + 0.5) * n * 2
        for t in o.data.loop_triangles:
            a, b, c = at[list(t.vertices)]
            low, high = np.floor(np.minimum(np.minimum(a, b), c)).astype(int), np.ceil(np.maximum(np.maximum(a, b), c)).astype(int) + 1
            x, y = np.meshgrid(np.arange(low[0], high[0]) + 0.5, np.arange(low[1], high[1]) + 0.5)
            side = lambda p, q: (q[0] - p[0]) * (y - p[1]) - (q[1] - p[1]) * (x - p[0])
            s = np.stack([side(a, b), side(b, c), side(c, a)])
            page[low[1]:high[1], low[0]:high[0]][(s >= 0).all(0) | (s <= 0).all(0)] = 1
        bpy.data.objects.remove(o, do_unlink=True)
    page = page.reshape(n, 2, n, 2).mean((1, 3))
    picture = bpy.data.images.new(name + "_words", n, n, float_buffer=True, is_data=True)
    picture.pixels.foreach_set(np.repeat(page[..., None], 4, 2).reshape(-1))
    m = Mat(name, ground, rough=rough, grain=0.05, **{"dirt": 0.25, "dirt_size": 0.004, **more})
    tex, uv = m.node("ShaderNodeTexImage"), m.node("ShaderNodeUVMap")
    tex.image, uv.uv_map = picture, "print"
    m.t.links.new(uv.outputs[0], tex.inputs["Vector"])
    m.set_base(m.mix(m.base, ink, tex.outputs["Color"]))
    return m


def flat_uv(o, wide, up=1):
    """Where the words lie on it: seen from above, or with up=2 from the front."""
    layer = o.data.uv_layers.new(name="print")
    for loop in o.data.loops:
        v = o.data.vertices[loop.vertex_index].co
        layer.data[loop.index].uv = (v.x / wide + 0.5, v[up] / wide + 0.5)
    return o


def bent(words, size, r, middle):
    """Words around a circle, their feet to the middle. middle: where the word's own middle is, in degrees."""
    o = text("words", words, size, font=SIGN)
    for v in o.data.vertices:
        a, far = rad(middle) - v.co.x / r, r + v.co.y
        v.co = (far * math.cos(a), far * math.sin(a), 0)
    return o


def arrow(r, a, b, thick, head):
    """A bent arrow from the angle a to b."""
    s = 1 if b > a else -1
    stop = b - s * math.degrees(head / r)
    row = [(rad(a + (stop - a) * k / 16)) for k in range(17)]
    verts = [((r + d) * math.cos(t), (r + d) * math.sin(t), 0) for t in row for d in (-thick, thick)]
    faces = [(2 * k, 2 * k + 1, 2 * k + 3, 2 * k + 2) for k in range(16)]
    n = len(verts)
    verts += [((r - 2.6 * thick) * math.cos(rad(stop)), (r - 2.6 * thick) * math.sin(rad(stop)), 0),
              ((r + 2.6 * thick) * math.cos(rad(stop)), (r + 2.6 * thick) * math.sin(rad(stop)), 0), (r * math.cos(rad(b)), r * math.sin(rad(b)), 0)]
    return from_mesh("arrow", verts, faces + [(n, n + 1, n + 2)])


def bolt(r, h, at, axis="z"):
    """Six sides and a top. What it stands on hides the rest."""
    o = lathe("bolt", [(r, -0.001), (r, h * 0.8), (r * 0.86, h), (0, h)], steel, sides=6, smooth=20)
    if axis == "y":
        o.data.transform(Matrix.Rotation(rad(90), 4, "X"))
    o.location = at
    return o


def cut(o, hidden):
    """Without the faces that nobody can see. hidden: from the middle of a face and the way it faces to yes or no."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bm.normal_update()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if hidden(f.calc_center_median(), f.normal)], context="FACES")
    bm.to_mesh(o.data)
    bm.free()
    return o


def ring(r, sides, start=0.5):
    return [(r * math.cos(2 * math.pi * (k + start) / sides), r * math.sin(2 * math.pi * (k + start) / sides)) for k in range(sides)]


# ---------- The wheel of the dive hatch ----------
RIM, LOW, FULL = 0.252, -0.003, 0.0288      # The middle of the game's rim, and how thick it is on average.


def on_rim(name, stops, mat):
    """A piece of the rim. stops: (degrees, how thick)."""
    path = [Vector((RIM * math.cos(rad(a)), RIM * math.sin(rad(a)), LOW)) for a, r in stops]
    return sweep(name, path, ring(1.0, 20), mat, scale=[r for a, r in stops], caps=False, smooth=60)


quarter = [on_rim("boss", [(33.8, 0.0270)] + [(33.8 + 22.4 * k / 5, 0.0276) for k in range(1, 5)] + [(56.2, 0.0270)], whole),
           on_rim("grip", [(56, 0.0258), (56.7, FULL)] + [(56.7 + 66.6 * k / 15, FULL) for k in range(1, 16)] + [(124, 0.0258)], around)]
# The spoke: hollow above, thinner to the outside, and it comes down a little from the hub.
inner, outer = 0.052, RIM - 0.018
body = [(-0.0200, -0.0080), (0.0200, -0.0080), (0.0215, 0.0065), (0.0190, 0.0085), (0.0125, 0.0085), (0.0085, 0.0020), (-0.0085, 0.0020), (-0.0125, 0.0085), (-0.0190, 0.0085), (-0.0215, 0.0065)]
spoke = []
for far, up, k in ((inner, 0.004, 1.0), (0.105, 0.003, 0.80), (0.165, -0.001, 0.68), (0.221, -0.0026, 0.725), (outer, LOW, 0.74)):
    spoke.append([(far, x * k, up + z * (0.55 + 0.45 * k)) for x, z in body])
verts = [p for row in spoke for p in row]
n = len(body)
faces = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(4) for k in range(n)]
arm = from_mesh("spoke", verts, faces, yellow, smooth=35)
arm.data.materials.append(whole.material)
for p in arm.data.polygons[3 * n:]:         # The end that goes into the rim.
    p.material_index = 1
fix_normals(arm)
arm.data.transform(Matrix.Rotation(rad(45), 4, "Z"))
wheel = join("WheelQuarter", quarter + [arm])

LABEL = 0.0470
words = [bent("DIVE HATCH", 0.0125, 0.0305, a) for a in (90, 270)]
for a in (0, 180):
    words += [arrow(0.0345, a + 4, a + 27, 0.0012, 0.0058), arrow(0.0345, a - 4, a - 27, 0.0012, 0.0058)]
label = printed("label", (0.020, 0.021, 0.024), (0.62, 0.62, 0.58), words, 0.10, 0.40)
hub = [lathe("axle", [(0.0400, -0.0620), (0.0400, -0.0200)], shaft, sides=20, smooth=60),
       lathe("body", [(0.0400, -0.0240), (0.0600, -0.0200), (0.0655, -0.0130), (0.0655, 0.0105), (0.0610, 0.0160), (0.0510, 0.0175), (0.0495, 0.0150)], yellow, sides=40, smooth=50),
       flat_uv(lathe("label", [(0.0495, 0.0150), (0.0, 0.0150)], label, sides=40), 0.10),
       lathe("washer", [(0.0205, 0.0150), (0.0195, 0.0172), (0.0, 0.0172)], steel, sides=24, smooth=40),
       bolt(0.0135, 0.0095, (0, 0, 0.0172)),
       lathe("stud", [(0.0066, 0.0260), (0.0066, 0.0292), (0.0, 0.0306)], steel, sides=8, smooth=40)]
hub = join("WheelHub", hub)

# ---------- The rail on the hull ----------
LONG, CLEAR, DEEPER, TUBE, HOLD = 0.560, 0.078, 0.006, 0.0182, 0.0200  # From the middle to a foot, to the hull, into it, and the two radii.
bend = 0.055
path = [Vector((-LONG, 0, 0.0120 - CLEAR))]  # It ends in the collar, over the plate.
for side in (-1, 1):
    turn = [Vector((side * (LONG - bend + bend * math.sin(a)), 0, -bend + bend * math.cos(a))) for a in (rad(90 - 15 * k) for k in range(7))]
    path += turn + [Vector((x, 0, 0)) for x in (-0.406, -0.104, 0.104, 0.406)] if side < 0 else turn[::-1]
path.append(Vector((LONG, 0, 0.0120 - CLEAR)))
rail = [cut(sweep("tube", path, ring(TUBE, 16), whole, up=(0, 1, 0), caps=False, smooth=60), lambda c, n: 0.2 < abs(c.x) < 0.3)]
for x in (-0.255, 0.255):
    sleeve = lathe("sleeve", [(TUBE - 0.0008, x - 0.150), (HOLD, x - 0.1490), (HOLD, x + 0.1490), (TUBE - 0.0008, x + 0.150)], along, sides=16, smooth=60)
    sleeve.data.transform(Matrix.Rotation(rad(90), 4, "Y"))
    rail.append(sleeve)


def rect(w, h, r, segments=3):
    return round_profile([(-w / 2, -h / 2), (w / 2, -h / 2), (w / 2, h / 2), (-w / 2, h / 2)], r, segments)


for side in (-1, 1):
    x = side * LONG
    rail.append(lathe("collar", [(TUBE - 0.0010, 0.0220), (0.0215, 0.0205), (0.0235, 0.0170), (0.0290, 0.0086)], whole, sides=16, smooth=60, at=(x, 0, -CLEAR)))
    rail.append(plate("foot", rect(0.150, 0.092, 0.024), 0.0085 + DEEPER, yellow, bevel=0.0022, segments=1, at=(x, 0, -CLEAR - DEEPER)))
    rows = [[(a, b, z - CLEAR) for a, b in rect(w, h, q)] for w, h, q, z in ((0.158, 0.100, 0.028, -DEEPER), (0.158, 0.100, 0.028, 0.0008), (0.148, 0.090, 0.023, 0.0016))]
    n = len(rows[0])
    seal = from_mesh("seal", sum(rows, []), [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(2) for k in range(n)], dark, at=(x, 0, 0))
    rail.append(seal)
    for a in (-1, 1):
        for b in (-1, 1):
            rail.append(bolt(0.0080, 0.0065, (x + a * 0.054, b * 0.028, 0.0085 - CLEAR)))
rail = cut(join("Rail", rail), lambda c, n: c.z < 0.001 - CLEAR - DEEPER)

# ---------- The tow eye ----------
word = text("words", "TOW EYE", 0.046, font=SIGN)
word.data.transform(Matrix.Translation((0, -0.198, 0)))
marks = [word]
for s in (-1, 1):                          # Two arrow heads point at the ring.
    for k in range(2):
        x, d = s * (0.128 - 0.024 * k), 0.017
        marks.append(from_mesh("mark", [(x, 0.150 + d, 0), (x + s * 0.012, 0.150 + d, 0), (x + s * 0.012 - s * d, 0.150, 0), (x + s * 0.012, 0.150 - d, 0),
                                        (x, 0.150 - d, 0), (x - s * d, 0.150, 0)], [(0, 1, 2, 5), (5, 2, 3, 4)]))
sign = printed("sign", (0.58, 0.58, 0.55), (0.030, 0.032, 0.036), marks, 0.50, 0.46, wear=0.6, wear_size=0.004, wear_color=(0.26, 0.27, 0.28), wear_metal=0.8,
               dirt=0.6, dirt_size=0.05)


def standing(o, y):
    """A plate that was drawn lying down, as (x, up), stands on the hull and reaches this far out."""
    o.data.transform(Matrix.Rotation(rad(90), 4, "X"))
    o.data.transform(Matrix.Translation((0, y - min(v.co.y for v in o.data.vertices), 0)))
    return o


THICK = 0.016
tow = [flat_uv(standing(plate("plate", rect(0.320, 0.460, 0.040), THICK + DEEPER, sign, bevel=0.004, segments=1), -THICK), 0.50, up=2)]
for x in (-0.128, 0.128):
    for z in (-0.198, 0.0, 0.198):
        tow.append(bolt(0.0140, 0.0105, (x, -THICK, z), axis="y"))
# The lug: a thick plate that stands out, with a hole for the ring.
HOLE, FAR, BIG, ROUND = 0.105, 0.108, 0.125, 0.0165
lug = plate("lug", round_profile([(0.0, 0.010), (0.022, 0.010), (FAR - 0.020, HOLE - 0.052), (FAR + 0.052, HOLE - 0.052), (FAR + 0.052, HOLE + 0.052), (FAR - 0.020, HOLE + 0.052), (0.022, 0.196), (0.0, 0.196)],
                                 [0, 0, 0.03, 0.050, 0.050, 0.03, 0, 0], 3), 0.038, orange, bevel=0.0035, segments=1,
            holes=[[(FAR + 0.030 * math.cos(2 * math.pi * k / 10), HOLE + 0.030 * math.sin(2 * math.pi * k / 10)) for k in range(10)]], smooth=40)
lug.data.transform(Matrix.Translation((0, 0, -0.019)))
lug.data.transform(Matrix(((0, 0, 1, 0), (-1, 0, 0, -THICK + 0.001), (0, 1, 0, 0), (0, 0, 0, 1))))  # Out is -y, up is z.
fix_normals(lug)
tow.append(lug)
# The ring hangs in the hole and leans on the plate.
top = Vector((0, -THICK - FAR, HOLE - 0.030 + ROUND))
lean = math.asin((FAR - ROUND) / (2 * BIG))
turned = [Vector((BIG * math.sin(2 * math.pi * k / 20), 0, -BIG + BIG * math.cos(2 * math.pi * k / 20))) for k in range(20)]
loop = sweep("ring", turned, ring(ROUND, 8), orange, closed=True, up=(0, 1, 0), smooth=60)
loop.data.transform(Matrix.Rotation(lean, 4, "X"))
loop.data.transform(Matrix.Translation(top))
tow.append(loop)
tow = cut(join("TowEye", tow), lambda c, n: n.y > 0.9 and c.y > -THICK - 0.002)

# ---------- The Seaglide's gauge ----------
IN, OUT, ENDS = 0.0646, 0.0826, 45.0      # Between the dark ring of the screen and its two keys.
HIGH, FLAT = 0.0114, 0.0020               # The panel leans to the player, or it would be a thin line when the Seaglide is held up
LEAN = math.atan2(HIGH - FLAT, OUT - IN - 0.0056)  # in front of the face. Any higher, it would hide more of the screen.


def on_arc(name, stops, section, mat, smooth=30):
    """A strip around the screen. stops: degrees from the side that faces you. section: (from the middle of the screen, up)."""
    m = len(section)
    verts = [(r * math.sin(rad(a)), -r * math.cos(rad(a)), z) for a in stops for r, z in section]
    faces = [(i * m + k, i * m + k + 1, (i + 1) * m + k + 1, (i + 1) * m + k) for i in range(len(stops) - 1) for k in range(m - 1)]
    o = from_mesh(name, verts, faces, mat, smooth=smooth)
    middle = Vector((0, -(IN + OUT) / 2, -0.004))
    for p in o.data.polygons:             # Seen from outside.
        c = p.center
        across = Vector((c.x, c.y, 0)).normalized() * -middle.y
        if p.normal.dot(c - Vector((across.x, across.y, middle.z))) < 0:
            p.flip()
    return o


steps = [-ENDS + 2 * ENDS * k / 10 for k in range(11)]
gauge = [on_arc("frame", steps, [(IN, -0.004), (IN, HIGH - 0.0004), (IN + 0.0012, HIGH + 0.0006), (IN + 0.0028, HIGH)], grey),
         on_arc("frame", steps, [(OUT - 0.0028, FLAT), (OUT - 0.0012, FLAT - 0.0006), (OUT, FLAT - 0.0018), (OUT, -0.010)], grey)]
E_F = [bent("E", 0.0105, 0.0736, -130.4), bent("F", 0.0105, 0.0736, -49.6)]
for o in E_F:                             # They stand upright for whoever holds the Seaglide.
    middle = sum((v.co for v in o.data.vertices), Vector()) / len(o.data.vertices)
    away = middle.normalized()              # Drawn from above, they would come out too tall on the leaning panel.
    shorter = Matrix.Scale(math.cos(LEAN), 4, away)
    o.data.transform(Matrix.Translation(middle) @ shorter @ Matrix.Rotation(math.pi, 4, "Z") @ Matrix.Translation(-middle))
scale = printed("scale", (0.012, 0.013, 0.015), (0.60, 0.60, 0.56), E_F, 0.18, 0.24)
gauge.append(flat_uv(on_arc("panel", steps, [(IN + 0.0028, HIGH), (OUT - 0.0028, FLAT)], scale), 0.18))
for s in (-1, 1):                         # The ends.
    cap = [(IN, -0.004), (IN, HIGH - 0.0004), (IN + 0.0012, HIGH + 0.0006), (IN + 0.0028, HIGH), (OUT - 0.0028, FLAT), (OUT - 0.0012, FLAT - 0.0006),
           (OUT, FLAT - 0.0018), (OUT, -0.010)]
    a = rad(s * ENDS)
    end = from_mesh("end", [(r * math.sin(a), -r * math.cos(a), z) for r, z in cap], [tuple(range(len(cap)))], grey)
    if end.data.polygons[0].normal.dot(Vector((s * math.cos(a), math.sin(a) * s, 0))) < 0:
        end.data.polygons[0].flip()
    gauge.append(end)
gauge = join("Gauge", gauge)

LAMPS, WIDE, APART = 5, 13.0, 14.7        # Degrees.
lamps = []
for i in range(LAMPS):
    a = (i - (LAMPS - 1) / 2) * APART
    glass = Mat(f"lamp{i}", (0.05, 0.13, 0.19), dirt=0, grain=0, rough=0.2)
    rows = []
    for off, up in ((-WIDE / 2, 0), (-WIDE / 2 + 0.7, 1), (0, 1), (WIDE / 2 - 0.7, 1), (WIDE / 2, 0)):
        for r, high in ((IN + 0.0040, 0), (IN + 0.0050, up), (OUT - 0.0050, up), (OUT - 0.0040, 0)):
            t = rad(a + off)
            rows.append((r * math.sin(t), -r * math.cos(t), HIGH - (HIGH - FLAT) * (r - IN - 0.0028) / (OUT - IN - 0.0056) + 0.0011 * high))
    lamp = from_mesh(f"Lamp{i}", rows, [(4 * m + k, 4 * m + k + 1, 4 * m + k + 5, 4 * m + k + 4) for m in range(4) for k in range(3)], glass, smooth=20)
    for p in lamp.data.polygons:
        if p.normal.z < 0:
            p.flip()
    lamp["skipbake"] = 1
    lamps.append(lamp)

for o, k in ((wheel, 1.6), (hub, 1.4), (rail, 0.72), (tow, 0.50), (gauge, 2.2)):
    o["texels"] = k
print("HB triangles", {o.name: sum(len(p.vertices) - 2 for p in o.data.polygons) for o in bpy.data.objects if o.type == "MESH"})
things = [wheel, hub, rail, tow, gauge]


# ---------- Pictures ----------
def show(folder, baked):
    """The parts as the game will put them, each in its own corner."""
    for k in (1, 2, 3):
        o = copy(wheel, f"q{k}", turn=(0, 0, 90 * k))
        o["skip"] = 0
    home = {rail: (0, 3, 0), tow: (3, 0, 0), gauge: (0, -3, 0), **{l: (0, -3, 0) for l in lamps}}
    for o, at in home.items():
        o.location = at
    for l in lamps:
        l.hide_render = False
    bright = bpy.data.materials.new("bright")
    bright.use_nodes = True
    b = next(q for q in bright.node_tree.nodes if q.type == "BSDF_PRINCIPLED")
    b.inputs["Emission Color"].default_value, b.inputs["Emission Strength"].default_value = (0.05, 0.38, 0.90, 1), 1.0
    for l in lamps[:4]:
        l.data.materials[0] = bright
    for k, spot in enumerate(((0, 3, 0), (3, 0, 0), (0, -3, 0))):
        l = link(bpy.data.objects.new(f"spot{k}", bpy.data.lights.new(f"spot{k}", "AREA")))
        l.data.energy, l.data.size = 40, 1.0
        look_at(l, (spot[0] + 1.0, spot[1] - 1.2, 1.6), spot)
    preview(folder, {"wheel": ((0.02, -0.46, 0.46), (0, -0.02, 0)), "near": ((0.10, -0.26, 0.19), (0.13, -0.10, 0)), "hub": ((0, -0.13, 0.20), (0, -0.005, 0.01)),
                     "rail": ((0.55, 2.0, 0.75), (0, 3, -0.02)), "foot": ((0.75, 2.68, 0.20), (0.46, 3, -0.03)), "tow": ((3.35, -0.85, 0.22), (3, 0, -0.01)),
                     "gauge": ((0.0, -3.30, 0.26), (0, -3.045, 0)), "lamps": ((-0.09, -3.17, 0.09), (-0.03, -3.06, 0.005))}, baked=baked, name="shape" if not baked else "view", samples=48)


if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "outfit")
    os.makedirs(folder, exist_ok=True)
    show(folder, False)
else:
    folder = finish("outfit", size=1024, samples=96, ao_distance=0.06, objs=things, apart=(rail, tow, gauge), materials={f"lamp{i}": "lamp" for i in range(LAMPS)})
    # As small as it gets before the words and the ribs of the rubber suffer.
    looks = {"main": {"kind": 0, "set": "main", "quality": 62, "quality_normal": 56, "quality_data": 44, "shrink_data": 2},
             "lamp": {"kind": 1, "set": "", "color": [0.25, 0.65, 0.95, 1.0]}}
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump(looks, f)
    show(folder, True)
