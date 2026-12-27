"""What belongs to the balls: racks, chalk and rests. The balls themselves are only painted (ballpaint.py, run that first);
the game makes the spheres.

Nodes (Blender's axes; the game has y and z the other way round):
RackPool, RackEnglish, RackSnooker, RackDiamond: the origin is on the cloth under the middle of the front ball, the rows
of balls run towards +y. The three triangles hold 15 balls of 57.15, 50.8 and 52.5 mm, the diamond nine of 57.15 mm.
Chalk: a cube of 22 mm around the origin, its hollow side up.
Rest, Spider: the origin is the bottom of the groove that the cue lies in, the shaft runs along -y. The cross stands 36 mm
below the origin, and 52 mm when it is turned by a quarter; the spider 80 mm. The spider has three grooves: at x = -30, 0
and 30 mm, the origin is the middle one. A cue of 12 mm in a groove clears the brass behind it from one degree on.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from hbkit import *
import hbkit
import ballpaint

SHAPE = "shape" in ARGS
FOLDER = os.path.join(hbkit.WORK, "balls")
GAP, CLEAR = 0.00005, 0.0002  # Air between the balls in a rack (tables.json), and between them and the rack.
HIGH, COVER = 0.0354, 0.014   # The rack's height for pool balls, and how far the brass reaches along each side.

scene = reset()
wood = Mat("wood", texture="Wood026", scale=3.4, tint=(0.62, 0.40, 0.33), rough=0.30, bump=0.07, dirt=0.35, dirt_size=0.006, grain=0.05)
ash = Mat("ash", (0.62, 0.40, 0.205), rough=0.30, dirt=0.2, grain=0.03)
dark = Mat("dark", texture="rosewood_veneer1", scale=3.0, tint=(0.40, 0.30, 0.27), rough=0.28, bump=0.05, dirt=0.2, grain=0.05)
# Not quite metal: over a green cloth pure brass mirrors so much green that its upright sides look like olive paint.
brass = Mat("brass", (0.72, 0.340, 0.085), metal=0.60, rough=0.25, grain=0, wear=0.30, wear_color=(0.90, 0.56, 0.21), wear_metal=0.85, wear_rough=0.16, dirt=0.85, dirt_size=0.0035)
rubber = Mat("rubber", (0.018, 0.018, 0.020), rough=0.75, dirt=0.2)
chalk = Mat("chalk", texture="Plaster003", scale=18.0, tint=(0.045, 0.19, 0.47), rough=0.95, bump=1.0, blend=0.3, dirt=0.4, dirt_size=0.004, grain=0)


def streaks(m, scale, detail=3.0, shift=0.0):
    """Noise that is drawn out along some axes: scale is how many grains there are to a metre along x, y and z."""
    where, move = m.node("ShaderNodeTexCoord"), m.node("ShaderNodeMapping")
    move.inputs["Scale"].default_value, move.inputs["Location"].default_value = scale, (shift, shift, shift)
    m.t.links.new(where.outputs["Object"], move.inputs["Vector"])
    noise = m.node("ShaderNodeTexNoise", Scale=1.0, Detail=detail)
    m.t.links.new(move.outputs["Vector"], noise.inputs["Vector"])
    return noise.outputs[0]


def shaft_grain(m):
    """Ash that was split along its grain: straight streaks, some fifty times as long as wide, and fine dark pores. The shaft lies along x."""
    wide, thin, pores = streaks(m, (2.5, 190, 190), 2.0), streaks(m, (7.0, 620, 620), 2.0, 3.7), streaks(m, (16.0, 1500, 1500), 1.0, 8.1)
    base = m.mix(m.base, (0.455, 0.255, 0.108), m.math("MULTIPLY", m.ramp(wide, 0.40, 0.66), 0.75))
    base = m.mix(base, (0.70, 0.485, 0.275), m.math("MULTIPLY", m.ramp(thin, 0.52, 0.70), 0.60))
    base = m.mix(base, (0.29, 0.140, 0.055), m.math("MULTIPLY", m.ramp(pores, 0.60, 0.74), 0.55))
    m.set_base(base)


def used_metal(m):
    """Brass that hands have polished: fine strokes that run level around it, some shinier than others, and large soft stains."""
    strokes, stains = streaks(m, (38, 38, 1150), 3.0), streaks(m, (55, 55, 75), 3.0, 5.0)
    m.set_base(m.mix(m.base, (0.40, 0.205, 0.060), m.math("MULTIPLY", m.ramp(stains, 0.44, 0.74), 0.55)))
    rough = m.math("ADD", m.rough, m.math("MULTIPLY", m.math("SUBTRACT", strokes, 0.5), 0.34))
    m.rough = m.math("ADD", rough, m.math("MULTIPLY", m.ramp(stains, 0.44, 0.74), 0.09))
    m.t.links.new(m.rough, m.bsdf.inputs["Roughness"])


shaft_grain(ash)
used_metal(brass)


def paper(name, picture):
    """Printed paper with blue dust on it, more towards the open side of the chalk (up)."""
    m = Mat(name, (0.01, 0.03, 0.09), rough=0.55, dirt=0, grain=0.05)
    print_, _ = m.picture(os.path.join(FOLDER, picture), uv="print")
    m.t.nodes[-2].extension = "EXTEND"
    where = m.node("ShaderNodeTexCoord")
    apart = m.node("ShaderNodeSeparateXYZ")
    m.t.links.new(where.outputs["Object"], apart.inputs[0])
    smear = m.node("ShaderNodeTexNoise", Scale=420.0, Detail=6.0, Roughness=0.7)
    m.t.links.new(where.outputs["Object"], smear.inputs["Vector"])
    height = m.ramp(apart.outputs["Z"], -0.016, 0.0125)
    dust = m.math("MULTIPLY", m.ramp(m.math("ADD", smear.outputs[0], m.math("MULTIPLY", height, 0.22)), 0.56, 0.86), 0.85)
    m.set_base(m.mix(print_, (0.055, 0.20, 0.46), dust))
    return m


# ---------- Racks ----------

def rail(name, stations, profile, mats, inlay=()):
    """An outline (out, up) pulled along stations: (point, way out), both in x and y. inlay: edges of the outline of the second material."""
    n = len(profile)
    verts = [(p[0] + w[0] * o, p[1] + w[1] * o, z) for p, w, cut in stations for o, z in (cut or profile)]
    faces = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(stations) - 1) for k in range(n)]
    obj = from_mesh(name, verts, faces, None, smooth=None)
    for m in mats:
        obj.data.materials.append(m.material)
    for i, p in enumerate(obj.data.polygons):
        p.material_index = 1 if i % n in inlay else 0
    fix_normals(obj)
    shade(obj, 38)
    return obj


def outline(high, more=0.0):
    """The cross-section of a rack: upright inside, where the balls touch it, round on top, with a foot outside. more: how much the brass is thicker."""
    h, e = high, more
    return [(0, 0.0012), (0, h - 0.0040), (0.0005, h - 0.0018 + e * 0.6), (0.0020, h - 0.0004 + e), (0.0043, h + e), (0.0077, h + e), (0.0100 + e * 0.4, h - 0.0005 + e),
            (0.0114 + e, h - 0.0020 + e * 0.6), (0.0119 + e, h - 0.0044), (0.0121 + e, 0.52 * h), (0.0121 + e + (0 if e else 0.0004), 0.515 * h),
            (0.0121 + e + (0 if e else 0.0004), 0.435 * h), (0.0121 + e, 0.43 * h), (0.0123 + e, 0.29 * h), (0.0130 + e, 0.20 * h), (0.0134 + e, 0.12 * h),
            (0.0132 + e, 0.0016), (0.0120 + e, 0.0003), (0.0012, 0.0003)]


INLAY = (9, 10, 11)


def grooved(high, more):
    """The brass around a corner has no inlay. Instead two lines are turned into it, one below the rounded top and one over the foot."""
    p = [q for i, q in enumerate(outline(high, more)) if i not in (9, 10, 11, 12, 13)]
    k = next(i for i, q in enumerate(p) if q[1] < high - 0.0043 and q[0] > 0.01)  # The upper end of the outer side.
    (x0, z0), (x1, z1) = p[k], p[k + 1]
    at = lambda z: x0 + (x1 - x0) * (z - z0) / (z1 - z0)
    cut = [(at(z + d) - deep, z + d) for z in (high - 0.0090, 0.0088) for d, deep in ((0.00065, 0), (0, 0.0006), (-0.00065, 0))]
    return p[:k + 1] + cut + p[k + 1:]


def side(name, long, high):
    """One wooden side, along x, its inside at y = 0 and its outside towards -y."""
    half = long / 2 - COVER + 0.002
    return rail(name, [((-half, 0), (0, -1), None), ((half, 0), (0, -1), None)], outline(high), (wood, brass), INLAY)


def corner(name, turn, ball, high):
    """The brass around one corner, around the middle of the ball that lies in it. The corner points to -y; turn: how far the rack turns there."""
    r, a, steps = ball / 2 + CLEAR, math.radians(turn) / 2, max(6, round(turn / 12))
    full, thin = grooved(high, 0.0009), grooved(high, 0.0001)
    first, last = (-math.sin(a), -math.cos(a)), (math.sin(a), -math.cos(a))
    along = lambda w, way, s: (r * w[0] + way[0] * s, r * w[1] + way[1] * s)
    into, off = (-math.cos(a), math.sin(a)), (math.cos(a), math.sin(a))
    stations = [(along(first, into, s), first, cut) for s, cut in ((COVER, thin), (COVER - 0.0007, None), (0.0, None))]
    for k in range(1, steps):
        b = -a + 2 * a * k / steps
        w = (math.sin(b), -math.cos(b))
        stations.append(((r * w[0], r * w[1]), w, None))
    stations += [(along(last, off, s), last, cut) for s, cut in ((0.0, None), (COVER - 0.0007, None), (COVER, thin))]
    parts = [rail(name, stations, full, (brass, brass))]
    for k, (w, way) in enumerate(((first, into), (last, off))):
        p = along(w, way, COVER * 0.52)
        head = lathe(f"{name}s{k}", [(0.0030, -0.0006), (0.0029, 0.0003), (0.0026, 0.0005), (0, 0.0006)], brass, sides=12, smooth=30)
        cut = box(f"{name}c{k}", (0.0075, 0.0007, 0.0008), brass, at=(0, 0, 0.0006), turn=(0, 0, 35 + 70 * k))
        boolean(head, cut)
        out = 0.01355
        head.rotation_mode = "QUATERNION"
        head.rotation_quaternion = Vector((w[0], w[1], 0.056)).to_track_quat("Z", "Y")  # The side leans a little.
        head.location = (p[0] + w[0] * out, p[1] + w[1] * out, 0.478 * high)  # On the line of the inlay.
        parts.append(head)
    return one(name, parts)


def one(name, parts):
    """Blender's own way of joining, which keeps coordinates and shading. The parts' places go into the mesh."""
    bpy.context.view_layer.update()
    activate(*parts)
    if len(parts) > 1:
        bpy.ops.object.join()
    o = bpy.context.view_layer.objects.active
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    o.name = name
    return o


SIZES = {"RackPool": (0.05715, HIGH, 3), "RackDiamond": (0.05715, HIGH, 4)}


def rack_places(ball, corners):
    """Where the balls in the corners lie, and how far the rack turns there. Counter-clockwise from the front one."""
    d = ball + GAP
    if corners == 3:
        return [((0, 0), 120), ((2 * d, 2 * math.sqrt(3) * d), 120), ((-2 * d, 2 * math.sqrt(3) * d), 120)]
    return [((0, 0), 120), ((d, math.sqrt(3) * d), 60), ((0, 2 * math.sqrt(3) * d), 120), ((-d, math.sqrt(3) * d), 60)]


def rack_parts(ball, high, corners):
    """The different parts of one rack: a side, and each kind of corner."""
    places = rack_places(ball, corners)
    long = math.dist(places[0][0], places[1][0])
    made = {"side": side("side", long, high)}
    for turn in {t for _, t in places}:
        made[turn] = corner(f"corner{turn}", turn, ball, high)
    return made


def rack(name, ball, high, corners, parts):
    places, out = rack_places(ball, corners), []
    middle = Vector((sum(p[0] for p, _ in places), sum(p[1] for p, _ in places))) / len(places)
    for i, (p, turn) in enumerate(places):
        q = places[(i + 1) % len(places)][0]
        away = Vector(p) - middle
        out.append(copy(parts[turn], f"{name}c{i}", at=(p[0], p[1], 0), turn=(0, 0, math.degrees(math.atan2(away.y, away.x)) + 90)))
        way = Vector(q) - Vector(p)
        w = Vector((way.y, -way.x)).normalized() * (ball / 2 + CLEAR)
        m = (Vector(p) + Vector(q)) / 2 + w
        out.append(copy(parts["side"], f"{name}s{i}", at=(m.x, m.y, 0), turn=(0, 0, math.degrees(math.atan2(way.y, way.x)))))
    return one(name, out)


# ---------- Rests ----------
SHAFT, BUTT = 1.524, 0.30


def shaft():
    """Along x: ash, a dark butt behind a brass ring, a rubber foot. The head's sleeve covers its first centimetres."""
    r = lambda x: 0.0066 + 0.0064 * x / SHAFT  # Slim in front: a cue in the groove lies nearly level over it.
    end = SHAFT
    a = end - BUTT
    parts = [
        lathe("pale", [(r(0.05), 0.05), (r(a), a)], ash, sides=20, axis="x"),
        lathe("ring", [(r(a), a - 0.0002), (r(a) + 0.0005, a), (r(a) + 0.0005, a + 0.009), (r(a), a + 0.0092)], brass, sides=20, axis="x"),
        lathe("butt", [(r(a), a + 0.009), (r(end), end - 0.022)], dark, sides=20, axis="x"),
        lathe("ring2", [(r(end), end - 0.0222), (r(end) + 0.0005, end - 0.022), (r(end) + 0.0005, end - 0.017), (r(end), end - 0.0168)], brass, sides=20, axis="x"),
        lathe("foot", [(r(end), end - 0.017), (r(end) + 0.0003, end - 0.016), (r(end) + 0.0003, end - 0.003), (r(end) - 0.0025, end - 0.0003), (0, end)], rubber, sides=20, axis="x"),
    ]
    return one("shaft", parts)


def sleeve(at, back):
    """Brass between the head and the shaft, along -y from the head's back. So slim that a cue in the groove of the cross clears it at one degree."""
    p = [(0.0050, 0), (0.0061, 0.0006), (0.0061, 0.0032), (0.0053, 0.0044), (0.0057, 0.0240), (0.0066, 0.0468), (0.0072, 0.0476), (0.0072, 0.0522), (0.0066, 0.0533),
         (0.0071, 0.0544), (0.0071, 0.0594), (0.0066, 0.0600)]
    o = lathe("sleeve", p, brass, sides=18)
    o.rotation_euler = (math.radians(90), 0, 0)  # Its own up becomes -y.
    o.location = (at[0], back, at[1])
    return o


def cast_head(name, outline_at, curve):
    """A cast plate that stands upright, drawn in x (across) and z (up), its middle at y = 0, with sides that are round all over.

    outline_at: gives the outline so far inside itself. curve: how far inside, and how far from the middle there, from the edge to the flat of the face."""
    import mathutils
    rings = [(d, -y) for d, y in reversed(curve)] + list(curve)
    n = len(outline_at(0.0))
    verts = [(x, y, z) for d, y in rings for x, z in outline_at(d)]
    faces = [(i * n + k, i * n + (k + 1) % n, (i + 1) * n + (k + 1) % n, (i + 1) * n + k) for i in range(len(rings) - 1) for k in range(n)]
    lid = mathutils.geometry.tessellate_polygon([[Vector((x, z, 0)) for x, z in outline_at(curve[-1][0])]])
    faces += [tuple(f) for f in lid] + [tuple(k + (len(rings) - 1) * n for k in f) for f in lid]
    o = from_mesh(name, verts, faces, brass, smooth=None)
    fix_normals(o)
    shade(o, 60)
    return weighted(o)


# The cross. Its arms lean ARMS degrees out of the upright, so that it stands low one way and high the other way.
ARMS, TIP, ARM, SOFT = 55.0, 0.0050, 0.0043, 0.0062


def groove(angle):
    """How high the bottom of the groove between two arms lies over the middle; angle: half of the way between them."""
    return (ARM + SOFT) / math.sin(math.radians(angle)) - SOFT


REACH = (0.036 - TIP - groove(ARMS)) / math.cos(math.radians(ARMS))
TURNED = REACH * math.sin(math.radians(ARMS)) + TIP + groove(90 - ARMS)


def cross_outline(inside=0.0):
    out, tip, soft = [], TIP - inside, SOFT + inside
    ways = [90 - ARMS, 90 + ARMS, 270 - ARMS, 270 + ARMS]  # Of the arms, counter-clockwise from +x.
    for i, w in enumerate(ways):
        a = math.radians(w)
        for k in range(9):  # Round the tip, which is a little thicker than the arm.
            b = a - math.radians(100) + math.radians(200) * k / 8
            out.append((REACH * math.cos(a) + tip * math.cos(b), REACH * math.sin(a) + tip * math.sin(b)))
        after = ways[(i + 1) % 4] + (360 if i == 3 else 0)
        half = (after - w) / 2
        m, low = math.radians(w + half), groove(half) + SOFT
        cx, cy = low * math.cos(m), low * math.sin(m)
        turn = 180 - 2 * half  # The round bottom of the groove.
        for k in range(7):
            b = m + math.pi + math.radians(turn / 2 - turn * k / 6)
            out.append((cx + soft * math.cos(b), cy + soft * math.sin(b)))
    return out


def rest():
    low = -groove(ARMS)  # The middle of the cross.
    head = cast_head("cross", lambda d: [(x, z + low) for x, z in cross_outline(d)], [(0, 0.0012), (0.0006, 0.0031), (0.0019, 0.0046), (0.0035, 0.0052)])
    boss = lathe("boss", [(0.0056, 0), (0.0055, 0.0008), (0.0049, 0.0014), (0.0034, 0.0014), (0.0029, 0.0009), (0, 0.0009)], brass, sides=16)
    boss.rotation_euler, boss.location = (math.radians(-90), 0, 0), (0, 0.0050, low)
    return [head, boss, sleeve((0, low), -0.0047)], low


CROWN = 0.0800  # The spider's grooves over the cloth.


def spider_outline():
    """An arch that stands over a ball. Its crown is one soft wave with three grooves 30 mm apart."""
    r, bump, end, lean = 0.0068, 0.0095, 0.0070, math.radians(20)
    up = math.acos(0.015 / (r + bump))  # Where a groove goes over into the hill beside it.
    hill, last = CROWN + r - (r + bump) * math.sin(up), (0.030 + (r + end) * math.cos(lean), CROWN + r - (r + end) * math.sin(lean))
    arc = lambda x, z, radius, a, b, n: [(x + radius * math.cos(a + (b - a) * k / n), z + radius * math.sin(a + (b - a) * k / n)) for k in range(n + 1)]
    side = smooth_path([(0.0502, 0.0), (0.0494, 0.010), (0.0468, 0.026), (0.0462, 0.042), (0.0474, 0.060), (last[0] + end, last[1])], 2)
    p = [(v.x, v.y) for v in side[:-1]]
    p += arc(*last, end, 0, math.pi - lean, 8)
    for x in (0.030, 0.0, -0.030):
        p += arc(x, CROWN + r, r, -(lean if x > 0 else up), -math.pi + (lean if x < 0 else up), 6)[1:-1]
        p += arc(x - 0.015, hill, bump, up, math.pi - up, 5) if x > -0.030 else []
    p += [(-x, z) for x, z in reversed(p[:len(side) + 8])]
    inner = [(-0.0350 * math.cos(b), 0.026 + 0.036 * math.sin(b)) for b in [math.pi * k / 14 for k in range(15)]]
    return p + [(-0.0350, 0.0)] + inner + [(0.0350, 0.0)]


def inset(points, by):
    """An outline (counter-clockwise) moved so far into itself."""
    out = []
    for i, p in enumerate(points):
        a, b = Vector(p) - Vector(points[i - 1]), Vector(points[(i + 1) % len(points)]) - Vector(p)
        u, v = Vector((-a.y, a.x)).normalized(), Vector((-b.y, b.x)).normalized()
        m = (u + v).normalized()
        q = Vector(p) + m * (by / max(0.5, m.dot(u)))
        out.append((q.x, q.y))
    return out


def spider():
    p = [(x, z - CROWN) for x, z in spider_outline()]
    head = cast_head("arch", lambda d: inset(p, d), [(0, 0.0010), (0.0007, 0.0029), (0.0020, 0.0043), (0.0040, 0.0050)])
    parts = [head]
    for s in (-1, 1):
        parts.append(box(f"pad{s}", (0.0180, 0.0300, 0.0070), brass, bevel=0.0030, segments=3, at=(s * 0.0425, 0, 0.0035 - CROWN)))
    parts.append(sleeve((0, 0.0702 - CROWN), -0.0045))
    return parts, 0.0702 - CROWN


# ---------- Chalk ----------

def chalk_cube():
    s, up = 0.022, 0.0112
    block = box("block", (s, s, 2 * up), chalk, bevel=0.0012, segments=2)
    ball = sphere("hollow", 0.0125, chalk, sides=32, rings=20, at=(0.0004, -0.0003, up + 0.0125 - 0.0042))
    boolean(block, ball)
    bm = bmesh.new()  # What the paper hides isn't needed.
    bm.from_mesh(block.data)
    bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:], plane_co=(0, 0, 0.0060), plane_no=(0, 0, 1), clear_inner=True)
    bm.to_mesh(block.data)
    bm.free()
    shade(block, 45)
    # The paper: four sides and the one below, a little thicker than the chalk, open on top.
    h, wide, low, high, sides = s / 2 + 0.00018, s, -up - 0.00015, 0.0094, []
    ring = round_profile([(-h, -h), (h, -h), (h, h), (-h, h)], 0.0013, 3)
    n = len(ring)
    verts = [(x * k, y * k, z) for z, k in ((low, 0.955), (low + 0.0006, 1.0), (high, 1.0), (high + 0.0001, 0.984)) for x, y in ring]
    faces = [(j * n + i, j * n + (i + 1) % n, (j + 1) * n + (i + 1) % n, (j + 1) * n + i) for j in range(3) for i in range(n)]
    wrap = from_mesh("wrap", verts, faces, smooth=None)
    wrap.data.materials.append(paper("print", "chalk-side.png").material)
    wrap.data.materials.append(paper("print2", "chalk-below.png").material)
    layer = wrap.data.uv_layers.new(name="print")
    fix_normals(wrap)
    for p in wrap.data.polygons:
        c = p.center
        a = math.atan2(c.y, c.x)
        q = round(a / (math.pi / 2))
        for k in p.loop_indices:
            v = wrap.data.vertices[wrap.data.loops[k].vertex_index].co
            x = v.x * math.cos(-q * math.pi / 2) - v.y * math.sin(-q * math.pi / 2), v.x * math.sin(-q * math.pi / 2) + v.y * math.cos(-q * math.pi / 2)
            layer.uv[k].vector = (x[1] / (2 * h) + 0.5, (v.z - low) / (high - low))
    shade(wrap, 50)
    base = from_mesh("base", [(x * 0.955, y * 0.955, low) for x, y in ring], [tuple(reversed(range(n)))], smooth=None)
    base.data.materials.append(bpy.data.materials["print2"])
    layer = base.data.uv_layers.new(name="print")
    for k, l in enumerate(base.data.loops):
        v = base.data.vertices[l.vertex_index].co
        layer.uv[k].vector = (v.x / (2 * h) + 0.5, v.y / (2 * h) + 0.5)
    return one("chalk", [wrap, base, block])


# ---------- Put together: every kind of part is baked once and used again where it looks the same ----------
pool = rack_parts(0.05715, HIGH, 3)
diamond = rack_parts(0.05715, HIGH, 4)
rest_parts, rest_at = rest()
spider_parts, spider_at = spider()
masters = {"side": pool["side"], "corner": pool[120], "corner60": diamond[60], "shaft": shaft(), "cross": one("cross", rest_parts), "spider": one("spider", spider_parts), "cube": chalk_cube()}
for key in (120, "side"):
    bpy.data.objects.remove(diamond.pop(key))
for word, o in masters.items():
    o.name = "m-" + word
    simple_faces(o)
FINER = {"side": 1.25, "corner": 1.5, "corner60": 1.5, "shaft": 2.1, "cross": 1.5, "spider": 1.35, "cube": 3.4}
if not SHAPE:
    os.makedirs(FOLDER, exist_ok=True)
    squeeze = Matrix.Diagonal((0.15, 1, 1, 1))  # Along its length the shaft needs less of the picture.
    masters["shaft"].data.transform(squeeze)
    unwrap(list(masters.values()), 1024, margin=3, bigger={"m-" + k: v for k, v in FINER.items()})
    masters["shaft"].data.transform(squeeze.inverted())
    homes = {o: o.location.copy() for o in masters.values()}
    for k, o in enumerate(masters.values()):
        o.location.z = 3.0 * k  # Out of each other's shade.
    bake(list(masters.values()), FOLDER, "main", 1024, 96, ao_distance=0.03)
    fill_gaps(FOLDER, "main")
    for o, home in homes.items():
        o.location = home


def coordinates(to, source):
    """The same shape in another size takes over the places on the picture."""
    if "bake" not in source.data.uv_layers:
        return to
    simple_faces(to)
    assert [len(p.vertices) for p in to.data.polygons] == [len(p.vertices) for p in source.data.polygons], (to.name, source.name)
    px = np.empty(len(source.data.loops) * 2, np.float32)
    source.data.uv_layers["bake"].uv.foreach_get("vector", px)
    (to.data.uv_layers.get("bake") or to.data.uv_layers.new(name="bake")).uv.foreach_set("vector", px)
    return to


racks = {}
for name, (ball, high, corners) in SIZES.items():
    parts = rack_parts(ball, high, corners)
    for key, o in parts.items():
        coordinates(o, masters[{"side": "side", 120: "corner", 60: "corner60"}[key]])
    racks[name] = rack(name, ball, high, corners, parts)
    for o in parts.values():
        bpy.data.objects.remove(o)
for name, head, z in (("Rest", "cross", rest_at), ("Spider", "spider", spider_at)):
    s = copy(masters["shaft"], name + "s", at=(0, 0, z), turn=(0, 0, -90))
    racks[name] = one(name, [masters[head], s])
racks["Chalk"] = one("Chalk", [masters["cube"]])
for key in ("side", "corner", "corner60", "shaft"):
    bpy.data.objects.remove(masters[key])
for name, across in (("RackEnglish", 0.0508), ("RackSnooker", 0.0525)):  # The same shape, smaller: all of a rack goes with its balls.
    racks[name] = racks["RackPool"].copy()
    racks[name].name = name
    racks[name].scale = [across / 0.05715] * 3
    link(racks[name])
print(f"HB cross: arms {REACH * 1000:.1f} mm, middle {rest_at * 1000:.2f} mm, turned {TURNED * 1000:.1f} mm")

if not SHAPE:
    looks = {"wood": "wood", "ash": "wood", "dark": "wood", "*": "main"}
    json.dump({
        "main": {"kind": 0, "set": "main", "mirrors": 0.05, "quality": 69, "quality_data": 62, "quality_normal": 78, "shrink_normal": 2},
        "wood": {"kind": 0, "set": "main", "mirrors": 0.12, "rim": 0.4, "quality": 69, "quality_data": 62, "quality_normal": 78, "shrink_normal": 2},
        "balls": {"kind": 0, "set": "balls", "mirrors": 0.25, "rim": 0.55, "sharpest": 8, "hollows": 0, "flat": True, "shrink_data": 1, "quality": 70, "keep": True},
    }, open(os.path.join(FOLDER, "looks.json"), "w"), indent=1)
    export("balls", FOLDER, looks)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(FOLDER, "balls.blend"), compress=True)


# ---------- To look at ----------

def ball(name, cell, radius, at, turn, mat):
    """A ball just as the game has to make it (ballpaint.ball), in Unity's axes and then turned into Blender's."""
    places, uvs, faces = ballpaint.ball(cell)
    verts = [(x * radius, z * radius, y * radius) for x, y, z in places]  # Blender's y is Unity's z: a mirror, so the faces run the other way round.
    o = from_mesh(name, verts, [(a, c, b) for a, b, c in faces if len({verts[a], verts[b], verts[c]}) == 3], mat, at=at, smooth=None)
    o.rotation_mode = "QUATERNION"
    o.rotation_quaternion = turn
    layer = o.data.uv_layers.new(name="ball")
    for k, l in enumerate(o.data.loops):
        layer.uv[k].vector = uvs[l.vertex_index]
    o.data.polygons.foreach_set("use_smooth", [True] * len(o.data.polygons))
    o.data.normals_split_custom_set([Vector(verts[l.vertex_index]).normalized() for l in o.data.loops])
    o["skip"] = 1
    return o


def look():
    import random
    chance = random.Random(4)
    px = np.load(os.path.join(FOLDER, "balls_base.npy")).astype(np.float32) / 65535
    image = bpy.data.images.new("balls", px.shape[1], px.shape[0], float_buffer=True, is_data=False)
    image.pixels.foreach_set(np.concatenate([px, np.ones(px.shape[:2] + (1,), np.float32)], axis=2).reshape(-1))
    m = bpy.data.materials.new("ball")
    m.use_nodes = True
    t = m.node_tree
    bsdf = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")
    tex = t.nodes.new("ShaderNodeTexImage")
    tex.image = image
    t.links.new(tex.outputs[0], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.04
    bsdf.inputs["IOR"].default_value = 1.55
    cloth = Mat("cloth", texture="Fabric060", scale=9.0, tint=(0.03, 0.30, 0.17), rough=0.95, bump=0.5, dirt=0, grain=0)

    def any_turn():
        return Quaternion((chance.gauss(0, 1), chance.gauss(0, 1), chance.gauss(0, 1), chance.gauss(0, 1))).normalized()

    def facing(tilt=0.0, spin=0.0):
        """The number looks at the reader (-y), a little tilted."""
        return Quaternion((0, 0, 1), math.radians(180 + spin)) @ Quaternion((1, 0, 0), math.radians(tilt))

    r = 0.028575
    for i in range(15):
        ball(f"b{i}", str(i + 1), r, (-0.21 + 0.07 * (i % 7) if i < 14 else 0.28, 0.0 + 0.08 * (i // 7) if i < 14 else 0.0, r), facing(12, chance.uniform(-25, 25)), m)
    more = [("cue", r), ("carom-white", 0.03075), ("carom-yellow", 0.03075), ("carom-red", 0.03075), ("white", 0.02625), ("red", 0.02625), ("yellow", 0.02625), ("green", 0.02625), ("brown", 0.02625), ("blue", 0.02625),
            ("pink", 0.02625), ("black", 0.02625), ("english-red", 0.0254), ("english-yellow", 0.0254), ("8", 0.0254)]
    for i, (n, q) in enumerate(more):
        ball(f"m{i}", n, q, (-0.28 + 0.07 * (i % 8), -0.16 - 0.08 * (i // 8), q), any_turn() if n != "8" else facing(20), m)
    # The racks, one full of balls.
    place = {"RackPool": (-0.75, -0.2), "RackEnglish": (0.55, -0.25), "RackSnooker": (0.55, 0.15), "RackDiamond": (-0.45, 0.25)}
    for n, (x, y) in place.items():
        racks[n].location = (x, y, 0)
    d = 0.05715 + GAP
    order = [1, 9, 2, 10, 8, 3, 11, 4, 12, 5, 6, 13, 7, 14, 15]
    k = 0
    for row in range(5):
        for i in range(row + 1):
            ball(f"r{k}", str(order[k]), r, (-0.75 + (i - row / 2) * d, -0.2 + row * d * math.sqrt(3) / 2, r), any_turn(), m)
            k += 1
    racks["Chalk"].location = (0.1, -0.34, 0.0113)
    racks["Chalk"].rotation_euler = (0, 0, math.radians(25))
    second = copy(racks["Chalk"], "Chalk2", at=(0.14, -0.33, 0.0112), turn=(90, 0, 70))
    second["skip"] = 1
    racks["Rest"].location = (-0.2, 0.62, 0.036)
    racks["Rest"].rotation_euler = (0, 0, math.radians(205))
    racks["Spider"].location = (0.1, 0.60, 0.080)
    racks["Spider"].rotation_euler = (0, 0, math.radians(165))
    ball("under", "red", 0.02625, (0.1, 0.60, 0.02625), any_turn(), m)
    floor = box("floor", (6, 6, 0.02), cloth, at=(0, 0, -0.01))
    floor["skip"] = 1
    views = {
        "balls": ((0.02, -0.75, 0.42), (0.02, -0.04, 0.0)), "near": ((0.0, -0.22, 0.09), (0.0, 0.0, 0.028)), "small": ((0.0, -0.62, 0.30), (0.0, -0.18, 0.01)),
        "rack": ((-0.75, -0.62, 0.40), (-0.75, -0.08, 0.0)), "corner": ((-0.66, -0.36, 0.13), (-0.745, -0.215, 0.02)), "racks": ((0.25, -0.75, 0.55), (0.35, 0.1, 0.0)),
        "diamond": ((-0.30, -0.10, 0.28), (-0.43, 0.33, 0.0)), "chalk": ((0.13, -0.46, 0.075), (0.115, -0.335, 0.010)), "rests": ((-0.05, 0.98, 0.17), (-0.04, 0.60, 0.03)), "cross": ((-0.24, 0.84, 0.09), (-0.2, 0.62, 0.02)),
        "spider": ((0.16, 0.86, 0.12), (0.1, 0.60, 0.035)), "shafts": ((-0.1, 2.75, 0.55), (0.1, 1.9, 0.0)),
    }
    want = [a[5:] for a in ARGS if a.startswith("view=")]
    preview(FOLDER, {k: v for k, v in views.items() if not want or k in want[0].split(",")}, size=(1000, 650) if SHAPE else (1400, 900), samples=40, baked=not SHAPE, floor=None, lens=42, light=0.45, name="shape" if SHAPE else "view")


for o in racks.values():
    o["skip"] = 0
if "noview" not in ARGS:
    look()
