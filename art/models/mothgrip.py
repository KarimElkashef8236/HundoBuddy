"""The two grips on the Seamoth's yoke. A rubber sleeve around the rim with a hollow for each finger, a clamp below it, and
above it a head with a trigger for the index finger, a rest for the thumb and a round lamp that faces the driver.

The right trigger is the lights and the left one the chosen module, as the game has them; the lamps say so.

The origin and the axes are those of the yoke's own bone, steering_wheel. Its rim was measured there: a round tube, 36 mm
across, whose middle runs along RIM. The hollows lie where the game's own hand has its fingers when it holds a bar of
40 mm there (HandBar), and SeamothGrips.Bar says where that is.

Nodes: Sleeve is all that never moves. TriggerR and TriggerL turn around x. LampLights, LampSonar, LampShock, LampTorpedo
and LampNone are the signs in the lamps, RingR and RingL the thin rings of light under the heads.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

# The middle of the rim on the right: height along the yoke, then to the side and ahead.
RIM = [(0.020, 0.2080, 0.0515), (0.010, 0.2135, 0.0497), (0.000, 0.2183, 0.0482), (-0.010, 0.2282, 0.0460), (-0.020, 0.2370, 0.0438), (-0.030, 0.2415, 0.0415),
       (-0.040, 0.2435, 0.0393), (-0.050, 0.2440, 0.0370), (-0.060, 0.2440, 0.0348), (-0.070, 0.2440, 0.0325), (-0.080, 0.2440, 0.0302), (-0.090, 0.2440, 0.0280),
       (-0.100, 0.2440, 0.0257), (-0.110, 0.2436, 0.0234), (-0.120, 0.2420, 0.0212), (-0.130, 0.2384, 0.0190), (-0.140, 0.2326, 0.0167), (-0.150, 0.2231, 0.0145),
       (-0.160, 0.2115, 0.0122), (-0.170, 0.1980, 0.0100)]
TUBE = 0.0180
AROUND = 40

reset()
FONT = os.path.join(hbkit.CC0, "fonts", "barlowcondensed", "BarlowCondensed-SemiBold.ttf")
rubber = Mat("rubber", (0.030, 0.031, 0.033), rough=0.62, grain=0.10, grain_size=160, hammer=0.10, hammer_size=900, dirt=0.35, dirt_size=0.004)
shell = Mat("shell", (0.40, 0.42, 0.43), rough=0.40, wear=0.30, wear_color=(0.20, 0.21, 0.22), wear_metal=0.0, wear_rough=0.6, hammer=0.05, hammer_size=700, dirt=0.55, dirt_size=0.006)
dark = Mat("dark", (0.045, 0.048, 0.052), rough=0.48, wear=0.35, wear_color=(0.30, 0.31, 0.32), wear_metal=0.6, dirt=0.35, dirt_size=0.004)
orange = Mat("orange", (0.72, 0.17, 0.020), rough=0.40, wear=0.40, wear_color=(0.34, 0.34, 0.35), wear_metal=0.9, dirt=0.45, dirt_size=0.004)
steel = Mat("steel", (0.42, 0.43, 0.45), metal=1.0, rough=0.34, grain=0.12, dirt=0.6, dirt_size=0.003)
glass = Mat("glass", (0.008, 0.010, 0.012), rough=0.10, grain=0.03, dirt=0.0)
ink = Mat("ink", (0.62, 0.64, 0.64), rough=0.5, dirt=0.0)
LAMP = Mat("lamp", (0.3, 1.0, 0.9), dirt=0, grain=0)
RING = Mat("ring", (0.3, 1.0, 0.9), dirt=0, grain=0)


def middle(y):
    """The middle of the rim at this height along the yoke, in Blender's axes, and the way along it."""
    for k in range(len(RIM) - 1):
        if y >= RIM[k + 1][0] or k == len(RIM) - 2:
            break
    q = [Vector((x, z, h)) for h, x, z in RIM]
    a, b, c, d = q[max(k - 1, 0)], q[k], q[k + 1], q[min(k + 2, len(q) - 1)]
    t = (y - b.z) / (c.z - b.z)
    p = 0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3)
    w = 0.5 * ((c - a) + 2 * (2 * a - 5 * b + 4 * c - d) * t + 3 * (3 * b - a - 3 * c + d) * t * t)
    return p, -w.normalized()  # Up along the rim.


def frame(y):
    p, way = middle(y)
    out = Vector((1, 0, 0))
    out = (out - way * out.dot(way)).normalized()
    return p, way, out, way.cross(out)  # The last one points ahead, away from the driver.


def on_rim(y, angle, r):
    """A place around the rim. angle: 0 outside, where the palm lies, 90 ahead, 180 inside, 270 at the driver's side."""
    p, way, out, ahead = frame(y)
    a = math.radians(angle)
    return p + (out * math.cos(a) + ahead * math.sin(a)) * r


def wrap(name, rows, mat, around=AROUND, start=0.0, end=360.0, smooth=50):
    """A skin around the rim. rows: (height, radius), from below. The radius may be a function of the angle."""
    whole = end - start >= 359.9
    n = around if whole else around + 1
    verts, faces = [], []
    for y, r in rows:
        for k in range(n):
            a = start + (end - start) * k / around
            verts.append(on_rim(y, a, r(a) if callable(r) else r))
    for i in range(len(rows) - 1):
        for k in range(around):
            m = (k + 1) % n
            faces.append((i * n + k, i * n + m, (i + 1) * n + m, (i + 1) * n + k))
    o = from_mesh(name, verts, faces, mat, smooth=smooth)
    uv = o.data.uv_layers.new(name="skin").data
    for p in o.data.polygons:
        ks = [o.data.loops[l].vertex_index % n for l in p.loop_indices]
        seam = max(ks) - min(ks) > 2
        for l, k in zip(p.loop_indices, ks):
            i = o.data.loops[l].vertex_index // n
            uv[l].uv = ((k + (n if seam and k == 0 else 0)) / around, rows[i][0] / (2 * math.pi * 0.0203))
    return o


def bump(x, width):
    return math.exp(-(x / width) ** 2)


# ---------- The sleeve ----------
# Where the skin rises between two fingers, by the angle around the rim: measured on the hand.
RIDGES = [((40, -0.0735), (90, -0.0772), (120, -0.0785), (200, -0.0790)), ((40, -0.0935), (90, -0.0985), (120, -0.0985), (200, -0.0960)),
          ((40, -0.1150), (90, -0.1187), (120, -0.1172), (200, -0.1100))]
LOW, HIGH = -0.1465, -0.0500


def between(points, x):
    if x <= points[0][0]:
        return points[0][1]
    for (a, u), (b, v) in zip(points, points[1:]):
        if x <= b:
            return u + (v - u) * (x - a) / (b - a)
    return points[-1][1]


def ease(x):
    x = min(max(x, 0.0), 1.0)
    return x * x * (3 - 2 * x)


def skin_at(y):
    def radius(angle):
        a = (angle + 90) % 360 - 90  # From -90 at the driver's side over 0 in the palm to 270.
        fingers = ease((a - 25) / 35) * ease((225 - a) / 45)
        r = 0.0199 + 0.0004 * bump(((a + 180) % 360) - 180, 50) * bump(y + 0.095, 0.03)
        for ridge in RIDGES:
            r += 0.0027 * fingers * bump(y - between(ridge, a), 0.0036)
        r += 0.0016 * ease((-0.134 - y) / 0.010) + 0.0010 * ease((y + 0.058) / 0.006) * (1 - fingers)
        return r
    return radius


steps = 28
rows = [(LOW, TUBE - 0.0004), (LOW, 0.0208)] + [(LOW + 0.0012 + (HIGH - LOW - 0.0024) * k / steps, skin_at(LOW + 0.0012 + (HIGH - LOW - 0.0024) * k / steps)) for k in range(steps + 1)]
rows += [(HIGH, 0.0200), (HIGH, TUBE - 0.0004)]
sleeve = wrap("sleeve", rows, rubber, around=28)

# Small diamonds in the rubber where the palm and the ball of the thumb lie, as a relief in the picture.
knurl = rubber
skin = knurl.node("ShaderNodeUVMap")
skin.uv_map = "skin"
uvs = knurl.node("ShaderNodeSeparateXYZ")
knurl.t.links.new(skin.outputs[0], uvs.inputs[0])
u, v = uvs.outputs[0], uvs.outputs[1]


def lines(x):
    return knurl.math("ABSOLUTE", knurl.math("SUBTRACT", knurl.math("FRACT", x, 0.0), 0.5), 0.0)


one = lines(knurl.math("ADD", knurl.math("MULTIPLY", u, 34.0), knurl.math("MULTIPLY", v, 24.0)))
two = lines(knurl.math("SUBTRACT", knurl.math("MULTIPLY", u, 34.0), knurl.math("MULTIPLY", v, 24.0)))
height = knurl.math("MINIMUM", knurl.ramp(one, 0.06, 0.20), knurl.ramp(two, 0.06, 0.20))
# u is 0 in the middle of the palm. The field ends in a clean edge.
aside = knurl.math("ABSOLUTE", knurl.math("SUBTRACT", knurl.math("FRACT", knurl.math("ADD", u, 0.62), 0.0), 0.5), 0.0)
field = knurl.math("MULTIPLY", knurl.math("LESS_THAN", aside, 0.215), knurl.math("MULTIPLY", knurl.math("LESS_THAN", v, -0.0640 / 0.12755), knurl.math("GREATER_THAN", v, -0.1330 / 0.12755)))
relief = knurl.math("ADD", knurl.math("MULTIPLY", height, field), knurl.math("SUBTRACT", 1.0, field))
knurl.set_base(knurl.mix((0.012, 0.012, 0.013), knurl.base, knurl.ramp(relief, -0.6, 0.8)))
b = knurl.node("ShaderNodeBump", Strength=1.0, Distance=0.0009)
knurl.t.links.new(relief, b.inputs["Height"])
old = knurl.bsdf.inputs["Normal"].links
if old:
    knurl.t.links.new(old[0].from_socket, b.inputs["Normal"])
knurl.t.links.new(b.outputs["Normal"], knurl.bsdf.inputs["Normal"])

parts = [sleeve]

# ---------- The clamp under it ----------
parts.append(wrap("clamp", [(-0.1580, TUBE - 0.0004), (-0.1580, 0.0207), (-0.1572, 0.0217), (-0.1482, 0.0217), (-0.1474, 0.0207), (-0.1474, TUBE - 0.0004)], orange, start=262, end=602, around=26))
p, way, out, ahead = frame(-0.1527)
for k, angle in enumerate((257, 247)):
    a = math.radians(angle)
    d = out * math.cos(a) + ahead * math.sin(a)
    side = way.cross(d)
    lug = box(f"lug{k}", (0.0036, 0.0085, 0.0092), orange, bevel=0.0011, segments=2)
    lug.matrix_world = Matrix.Translation(p + d * 0.0232) @ Matrix((side, d, way)).transposed().to_4x4()
    parts.append(lug)
    if k == 1:
        bolt = cylinder("clampbolt", 0.0026, 0.0024, steel, bevel=0.0005, sides=6, segments=1, smooth=30)
        bolt.matrix_world = Matrix.Translation(p + d * 0.0238 - side * 0.0028) @ Matrix((d, way, -side)).transposed().to_4x4()
        parts.append(bolt)

# ---------- The head ----------
FACING = Vector((-0.351, -0.891, 0.285)).normalized()  # From the lamp to the driver's eyes.
LENS = on_rim(-0.0290, 236, 0.0215) + FACING * 0.0035
UP = (Vector((0, 0, 1)) - FACING * FACING.z).normalized()
TO_LENS = Matrix.Translation(LENS) @ Matrix((UP.cross(FACING), UP, FACING)).transposed().to_4x4()


def head_at(y):
    """The shell over the rim: thin where the thumb lies, fuller ahead, where the trigger hangs."""
    def radius(angle):
        a = (angle + 90) % 360 - 90
        r = 0.0222 + 0.0012 * ease((y + 0.050) / 0.006)
        r -= 0.0014 * bump(a + 25, 45) * ease((y + 0.034) / 0.016)
        r += 0.0050 * bump(a - 92, 38) * ease((y + 0.052) / 0.004) * ease((-0.012 - y) / 0.026)
        return r
    return radius


def closed_skin(name, low, high, steps, mat):
    o = wrap(name, [(low + (high - low) * k / steps, head_at(low + (high - low) * k / steps)) for k in range(steps + 1)], mat, around=48)
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(o.data)
    bm.free()
    return o


head = closed_skin("head", -0.0488, -0.0010, 24, shell)
socket = lathe("socket", [(0, -0.020), (0.0125, -0.020), (0.0152, -0.006), (0.0152, 0.0002), (0, 0.0002)], shell, sides=40)
socket.data.transform(TO_LENS)
PIVOT = on_rim(-0.0440, 90, 0.0262)
cheeks = cylinder("cheeks", 0.0068, 0.0230, shell, bevel=0.0015, sides=24, segments=1, axis="x", at=PIVOT)
brow = box("brow", (0.0230, 0.0130, 0.0130), shell, bevel=0.003, at=PIVOT + Vector((0, -0.0040, 0.0060)))
blend = join("head", [head, socket, cheeks, brow])
m = blend.modifiers.new("melt", "REMESH")
m.mode, m.voxel_size, m.use_smooth_shade = "VOXEL", 0.0008, True
m = blend.modifiers.new("soft", "CORRECTIVE_SMOOTH")
m.iterations, m.use_only_smooth, m.smooth_type = 14, True, "SIMPLE"
m = blend.modifiers.new("less", "DECIMATE")
m.ratio = 0.022
apply(blend)
# The way of the rim through it.
bore = wrap("bore", [(-0.060 + 0.070 * k / 7, TUBE + 0.0002) for k in range(8)], dark, around=20)
bm = bmesh.new()
bm.from_mesh(bore.data)
bmesh.ops.holes_fill(bm, edges=[e for e in bm.edges if e.is_boundary])
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
bm.to_mesh(bore.data)
bm.free()
boolean(blend, bore)
well = lathe("well", [(0, -0.0022), (0.0122, -0.0022), (0.0126, 0.010), (0, 0.010)], dark, sides=40)
well.data.transform(TO_LENS)
boolean(blend, well)
boolean(blend, box("slot", (0.0158, 0.0240, 0.0250), dark, at=PIVOT + Vector((0, 0.0035, -0.0060))))
blend.data.materials.clear()
blend.data.materials.append(shell.material)
for q in blend.data.polygons:
    q.material_index = 0
shade(blend, 40)
parts.append(blend)

# Two screws hold its halves together. A dark ring closes it at the top, and the lamp gets its bezel and its glass.
for angle, y in ((52, -0.0300), (128, -0.0300)):
    p, way, out, ahead = frame(y)
    a = math.radians(angle)
    d = out * math.cos(a) + ahead * math.sin(a)
    bolt = cylinder("bolt", 0.0024, 0.0016, steel, bevel=0.0004, sides=12, segments=1)
    bolt.data.transform(Matrix.Translation(on_rim(y, angle, head_at(y)(angle) - 0.0006)) @ d.to_track_quat("Z", "Y").to_matrix().to_4x4() @ bolt.matrix_world)
    bolt.matrix_world = Matrix.Identity(4)
    parts.append(bolt)
parts.append(wrap("cap", [(-0.0014, TUBE - 0.0004), (-0.0014, 0.0212), (-0.0004, 0.0218), (0.0014, 0.0218), (0.0024, 0.0208), (0.0024, TUBE - 0.0004)], dark, around=28))
bezel = lathe("bezel", [(0.0098, -0.0020), (0.0098, 0.0006), (0.0104, 0.0014), (0.0122, 0.0014), (0.0129, 0.0007), (0.0129, -0.0020)], dark, sides=28)
pane = lathe("pane", [(0.0100, -0.0006), (0.0060, -0.0001), (0, 0.0001)], glass, sides=24)
for o in (bezel, pane):
    o.data.transform(TO_LENS)
    parts.append(o)

# The rest for the thumb: a rubber inlay with three ribs, on the outside towards the driver.
REST = (-0.0265, -0.0030)


def rest_at(k):
    y = REST[0] + (REST[1] - REST[0]) * k / 18
    rib = 0.0007 * (0.5 - 0.5 * math.cos(2 * math.pi * (k - 2) / 3.5)) if 2 <= k <= 16 else 0.0

    def radius(a):
        inside = ease(min(a - 290, 374 - a) / 9.0) * ease(min(k, 18 - k) / 1.6)
        return head_at(y)(a) - 0.0016 + (0.0024 + rib) * inside
    return radius


parts.append(wrap("rest", [(REST[0] + (REST[1] - REST[0]) * k / 18, rest_at(k)) for k in range(19)], rubber, start=290, end=374, around=8, smooth=70))

# ---------- The trigger, hanging from the front of the head ----------
trigger_parts = []
blade = [(0.0012, 0.0010), (0.0014, -0.0030), (0.0012, -0.0100), (0.0004, -0.0180), (0.0008, -0.0260), (0.0036, -0.0326)]  # Ahead of the pivot, and up.
section = round_profile([(-0.0068, -0.0021), (0.0068, -0.0021), (0.0068, 0.0021), (-0.0068, 0.0021)], [0.0012, 0.0012, 0.0019, 0.0019], 2)
path = smooth_path([PIVOT + Vector((0, a, h)) for a, h in blade], 3)
trigger_parts.append(sweep("blade", path, section, orange, up=(0, 1, 0), scale=[1.0 if k < 11 else 1.0 - 0.10 * (k - 11) / 4 for k in range(len(path))], smooth=50))
trigger_parts.append(cylinder("axle", 0.0034, 0.0150, dark, bevel=0.0007, sides=12, segments=1, axis="x", at=PIVOT + Vector((0, 0.0002, 0.0010))))
trigger_mesh = join("Blade", trigger_parts)
trigger = empty("TriggerR", at=PIVOT)
trigger_mesh.data.transform(Matrix.Translation(-PIVOT))
trigger_mesh.parent = trigger

# ---------- Signs and rings of light ----------
def flat(name, shapes, mat=LAMP, lift=0.0006):
    """Flat outlines in x and y as one sheet in front of the lamp's glass."""
    bm = bmesh.new()
    for outline in shapes:
        bm.faces.new([bm.verts.new((x, y, lift)) for x, y in outline])
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    o = from_bmesh(name, bm, mat, smooth=None)
    o["skipbake"] = 1
    return o


def arc_band(r0, r1, a0, a1, steps=14, at=(0, 0)):
    """The pieces of a bent band, in degrees from x."""
    out = []
    for k in range(steps):
        a, b = (math.radians(a0 + (a1 - a0) * (k + j) / steps) for j in (0, 1))
        out.append([(at[0] + r * math.cos(t), at[1] + r * math.sin(t)) for r, t in ((r0, a), (r1, a), (r1, b), (r0, b))])
    return out


def bar(x0, y0, x1, y1, w):
    d = Vector((x1 - x0, y1 - y0)).normalized() * w / 2
    return [(x0 - d.y, y0 + d.x), (x0 + d.y, y0 - d.x), (x1 + d.y, y1 - d.x), (x1 - d.y, y1 + d.x)]


M = 0.001
T = 1.25 * M
lamp_sign = [bar(1.0 * M, -5.2 * M, 1.0 * M, 5.2 * M, T)]
lamp_sign += [[(1.0 * M + 5.4 * M * math.cos(a) * k, 5.2 * M * math.sin(a) * k) for a, k in ((t0, 1.0), (t1, 1.0), (t1, 0.77), (t0, 0.77))]
              for t0, t1 in ((math.radians(-90 + 180 * i / 14), math.radians(-90 + 180 * (i + 1) / 14)) for i in range(14))]
lamp_sign += [bar(-0.9 * M, h * M, -6.6 * M, h * M, T) for h in (4.2, 1.4, -1.4, -4.2)]
sonar_sign = arc_band(0, 1.5 * M, 0, 360, 16, (0, -4.2 * M))
for r in (4.2, 7.0, 9.8):
    sonar_sign += arc_band((r - 0.62) * M, (r + 0.62) * M, 48, 132, 12, (0, -4.6 * M))
shock_sign = [[(1.6 * M, 6.8 * M), (-3.9 * M, -0.9 * M), (-0.5 * M, -0.9 * M)], [(1.6 * M, 6.8 * M), (-0.5 * M, -0.9 * M), (0.5 * M, 0.9 * M)],
              [(-1.6 * M, -6.8 * M), (3.9 * M, 0.9 * M), (0.5 * M, 0.9 * M)], [(-1.6 * M, -6.8 * M), (0.5 * M, 0.9 * M), (-0.5 * M, -0.9 * M)]]
nose = [(1.9 * M * math.cos(math.radians(t)), 3.4 * M + 3.2 * M * math.sin(math.radians(t))) for t in range(0, 181, 18)]
torpedo_sign = [nose + [(-1.9 * M, -3.4 * M), (1.9 * M, -3.4 * M)], [(-2.4 * M, -1.6 * M), (-4.6 * M, -4.4 * M), (-4.6 * M, -6.4 * M), (-2.4 * M, -4.6 * M)],
                [(2.4 * M, -1.6 * M), (2.4 * M, -4.6 * M), (4.6 * M, -6.4 * M), (4.6 * M, -4.4 * M)], [(-1.5 * M, -4.2 * M), (1.5 * M, -4.2 * M), (0.9 * M, -6.4 * M), (-0.9 * M, -6.4 * M)]]
none_sign = [bar(-3.2 * M, 0, 3.2 * M, 0, T)]


def light_ring(name):
    o = wrap(name, [(-0.0499, 0.0210), (-0.0499, 0.0219), (-0.0489, 0.0219), (-0.0489, 0.0210)], RING, around=28)
    o["skipbake"] = 1
    return o


def words(name, letters, size, r, low):
    """Letters on the lamp's bezel, bent around it. low: at the bottom, still upright."""
    t = text(name, letters, size, ink, font=FONT if os.path.exists(FONT) else None)
    for vert in t.data.vertices:
        x, y = vert.co.x, vert.co.y
        a = x / r
        k = r - y if low else r + y
        vert.co = Vector((k * math.sin(a), (-k if low else k) * math.cos(a), 0.0016))
    bm = bmesh.new()
    bm.from_mesh(t.data)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bm.to_mesh(t.data)
    bm.free()
    return t


# ---------- The left one is the right one in a mirror, but for its signs ----------
ACROSS = Matrix.Scale(-1, 4, (1, 0, 0))


def mirrored(o, name):
    c = o.copy()
    c.data = o.data.copy()
    c.name = c.data.name = name
    link(c)
    c.parent = None
    c.data.transform(ACROSS @ (Matrix.Identity(4) if o.parent else o.matrix_world))
    c.data.flip_normals()
    c.matrix_world = Matrix.Identity(4)
    return c


root = empty("Grips")
bpy.context.view_layer.update()
if "shape" in ARGS:
    print("HB parts", {o.name: sum(len(q.vertices) - 2 for q in o.data.polygons) for o in parts})
right = join("right", parts)
left = mirrored(right, "left")
FACING_L = Vector((-FACING.x, FACING.y, FACING.z))
UP_L = (Vector((0, 0, 1)) - FACING_L * FACING_L.z).normalized()
TO_LENS_L = Matrix.Translation(Vector((-LENS.x, LENS.y, LENS.z))) @ Matrix((UP_L.cross(FACING_L), UP_L, FACING_L)).transposed().to_4x4()
letters = []
for name, letter, to in (("wr", "LIGHTS", TO_LENS), ("wl", "MODULE", TO_LENS_L)):
    t = words(name, letter, 0.0034, 0.01125, True)
    t.data.transform(to)
    letters.append(t)
body = join("Sleeve", [right, left] + letters)
body.parent = root
trigger.parent = root
trigger_mesh["texels"] = 1.3
trigger_left = empty("TriggerL", at=(-PIVOT.x, PIVOT.y, PIVOT.z), parent=root)
blade_left = mirrored(trigger_mesh, "BladeL")
blade_left.parent = trigger_left
blade_left["texels"] = 1.3
signs = []
for name, shapes, to in (("LampLights", lamp_sign, TO_LENS), ("LampSonar", sonar_sign, TO_LENS_L), ("LampShock", shock_sign, TO_LENS_L), ("LampTorpedo", torpedo_sign, TO_LENS_L), ("LampNone", none_sign, TO_LENS_L)):
    o = flat(name, shapes)
    o.data.transform(to)
    o.parent = root
    signs.append(o)
ring_right = light_ring("RingR")
ring_left = mirrored(ring_right, "RingL")
ring_left["skipbake"] = 1
for o in (ring_right, ring_left):
    o.parent = root

c = on_rim(-0.075, 0, 0)
VIEWS = {"eyes": ((0.017, -0.4497, 0.1277), tuple(c)), "front": ((0.36, 0.34, 0.02), tuple(c)), "in": ((0.06, 0.06, -0.02), tuple(c)), "side": ((0.42, -0.14, 0.02), tuple(c)),
         "lens": (tuple(LENS + FACING * 0.13 + Vector((-0.02, 0, 0.01))), tuple(LENS)), "left": ((-0.017, -0.4497, 0.1277), (-c.x, c.y, c.z))}
if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "mothgrip")
    os.makedirs(folder, exist_ok=True)
    for o in signs[2:]:
        o.hide_render = True
    preview(folder, VIEWS, baked=False, name="shape", samples=32, lens=70)
    tris = sum(len(q.vertices) - 2 for o in mesh_objects() for q in o.data.polygons)
    print("HB triangles", tris, {o.name: sum(len(q.vertices) - 2 for q in o.data.polygons) for o in mesh_objects()})
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, "shape.blend"))
else:
    lights = {"lamp": "lamp", "ring": "ring"}
    folder = finish("mothgrip", size=1024, samples=96, ao_distance=0.03, materials=lights, objs=[body, trigger_mesh, blade_left], apart=[trigger, trigger_left])
    shine = {"kind": 1, "set": "", "color": [0.30, 1.0, 0.88, 1.0]}
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump({"lamp": shine, "ring": shine}, f)
    for o in signs[2:]:
        o.hide_render = True
    preview(folder, VIEWS, lens=70)
