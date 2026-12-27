"""The diver's glove in the hall, seen from 40 cm: grey suit cloth with ribs over the joints, dark rubber pads on palm and fingertips,
a pale guard over the back and the knuckles, and a closed cuff with a ring in the player's colour.

Axes in the game: y out of the palm, z along the fingers, x towards the thumb, 0 on the palm: a right hand. The left one is the
same with x turned round, which the plugin does. Nodes, one for each pose (art/kit/grips.py says what each is made for):
Open, Closed, Points, Palm, Bat, Pen, Bridge, Fist, Rail, Edge, High, Thin      the skin of that hand
OpenCuff, ClosedCuff ...                                its cuff. All share one shape. Look "ring" takes the player's colour
All skins have the same corners and triangles in the same order: the plugin mixes them (src/Hall/GloveSkin.cs).

The hand comes from art/kit/hand.py. It is painted once, lying flat, straight onto the picture: every pixel knows where on the
hand it is, so seams and pads run around the fingers as they do on a real glove.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

reset()
import gamekit
import grips
import hand
from hand import FINGERS, THUMB, WRIST, smooth

SIZE = 1024
FOLDER = os.path.join(hbkit.WORK, "gloves")
os.makedirs(FOLDER, exist_ok=True)
swap = lambda v: np.asarray(v, float)[..., [0, 2, 1]]  # The game's axes and Blender's.

# As a screen shows them.
CLOTH, CLOTH_DARK = (0.40, 0.475, 0.53), (0.30, 0.365, 0.42)
RUBBER, GUARD, PIPING, THREAD = (0.155, 0.17, 0.19), (0.64, 0.685, 0.71), (0.56, 0.70, 0.745), (0.66, 0.74, 0.77)
RING = (0.10, 0.62, 0.70)

# ---------- Shapes ----------

SKIN = hand.rest()


def skin_object(name, places, mat):
    return from_mesh(name, (swap(places) * 0.001).tolist(), [tuple(reversed(f)) for f in SKIN.faces], mat, smooth=180)


# The cuff, about the wrist's joint: how wide, how far behind it (both in mm), and what it is made of up to there.
CUFF = [(26.0, -3.6, "gasket"), (29.2, -3.8, "gasket"), (29.8, 3.0, "gasket"), (31.8, 5.0, "shell"), (32.8, 7.5, "shell"), (32.8, 13.4, "shell"),
        (32.0, 14.6, "gasket"), (33.4, 15.6, "ring"), (33.9, 16.8, "ring"), (33.9, 23.2, "ring"), (33.4, 24.4, "ring"), (31.9, 25.2, "gasket"), (31.5, 30.4, "shell"),
        (30.2, 31.6, "shell"), (28.2, 31.4, "shell"), (26.8, 26.8, "lid"), (15.6, 25.4, "lid"), (14.4, 27.6, "ring"), (12.6, 28.0, "ring"), (12.0, 27.2, "knob"), (0.0, 27.4, "knob")]
CUFF_SIDES, CUFF_FLAT = 24, 0.82


def cuff_object(mats):
    parts = {}
    n, verts, rows = CUFF_SIDES, [], []
    for r, back, _ in CUFF:
        rows.append([len(verts) + k for k in range(n if r else 1)])
        a = [2 * math.pi * (k + 0.5) / n for k in range(n if r else 1)]
        round_ = CUFF_FLAT + (1 - CUFF_FLAT) * float(smooth(-r, -20, -12))  # The knob in its middle is round.
        verts += [(r * math.cos(t) * 0.001, -back * 0.001, r * math.sin(t) * round_ * 0.001) for t in a]
    faces, kinds, names = [], [], list(mats)
    for (a, b), (_, _, kind) in zip(zip(rows, rows[1:]), CUFF[1:]):
        for k in range(n):
            j = (k + 1) % n
            faces.append((a[k], a[j], b[j], b[k]) if len(b) > 1 else (a[k], a[j], b[0]))
            kinds.append(names.index(kind))
    o = from_mesh("Cuff", verts, faces, None, smooth=38)
    o.data.materials.clear()
    for m in mats.values():
        o.data.materials.append(m.material)
    o.data.polygons.foreach_set("material_index", kinds)
    fix_normals(o)
    return o


# ---------- The coordinates on the picture ----------

def seams(o):
    """Each finger is cut open along its side and off the hand, and the hand along its outer edge."""
    cut = set()
    of = {}
    for f, part in zip(SKIN.faces, SKIN.of):
        for a, b in zip(f, f[1:] + f[:1]):
            of.setdefault(frozenset((a, b)), set()).add(part)
    cut |= {e for e, parts in of.items() if len(parts) > 1}
    edge = [SKIN.palm_rows[r][14] for r in range(len(SKIN.palm_rows))]
    cut |= {frozenset(e) for e in zip(edge, edge[1:])}
    for part, bone in enumerate(FINGERS + [THUMB]):
        mine = sorted({n for f, q in zip(SKIN.faces, SKIN.of) if q == part for n in f})
        for e, parts in of.items():
            a, b = tuple(e)
            if parts == {part}:
                pa, pb = ((SKIN.v[n] - bone.at) @ bone.rest for n in (a, b))
                along = abs(pa[2] - pb[2]) > 1.2
                side = lambda p: math.degrees(math.atan2(p[1], p[0])) % 360
                want = 180.0 if part < 4 else 0.0
                near = lambda p: abs((side(p) - want + 180) % 360 - 180) < 17
                if along and near(pa) and near(pb):
                    cut.add(e)
    for e in o.data.edges:
        e.use_seam = frozenset(e.vertices) in cut


def lay_out(skin, cuff):
    for o in (skin, cuff):
        o.data.uv_layers.new(name="bake")
    seams(skin)
    activate(skin)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.unwrap(method="ANGLE_BASED", margin=0.0)
    bpy.ops.object.mode_set(mode="OBJECT")
    unroll(cuff)
    activate(skin, cuff)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=5 / SIZE, shape_method="CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")


def unroll(o):
    """The cuff's outside as a strip, and its end seen from behind."""
    layer, me = o.data.uv_layers["bake"], o.data
    way, last = [0.0], None
    for (r, b, _), (s, c, _) in zip(CUFF, CUFF[1:]):
        way.append(way[-1] + math.hypot(s - r, c - b) * 0.001)
    first_flat = next(i for i, c in enumerate(CUFF) if c[2] == "lid")
    row_of = lambda v: min(v // CUFF_SIDES, len(CUFF) - 1)
    for p in me.polygons:
        rows = [row_of(me.loops[k].vertex_index) for k in p.loop_indices]
        ks = [me.loops[k].vertex_index % CUFF_SIDES for k in p.loop_indices]
        around = max(ks) == CUFF_SIDES - 1 and 0 in ks
        for loop, r, k in zip(p.loop_indices, rows, ks):
            co = me.vertices[me.loops[loop].vertex_index].co
            if min(rows) >= first_flat - 1:
                far = way[r] - way[first_flat - 1]
                size = 0.0285 - far
                v = np.array([co.x, co.z / CUFF_FLAT])
                v = v / max(np.linalg.norm(v), 1e-6) * max(size, 0) if r < len(CUFF) - 1 else np.zeros(2)
                layer.uv[loop].vector = (v[0], v[1] + 1.0)
            else:
                k = CUFF_SIDES if around and k == 0 else k
                layer.uv[loop].vector = (k / CUFF_SIDES * 2 * math.pi * 0.0285, way[r])


# ---------- Painting ----------

def pixels(o, size):
    """For every pixel that the skin covers: its face, and place, normal, tangent and way across, all lying flat, in the game's axes and mm."""
    me = o.data
    me.uv_layers.active = me.uv_layers["bake"]
    me.calc_loop_triangles()
    me.calc_tangents(uvmap="bake")
    get = lambda things, what, n, kind=np.float32: (lambda a: (things.foreach_get(what, a), a)[1])(np.empty(len(things) * n, kind)).reshape(len(things), n)
    co, uv = get(me.vertices, "co", 3), get(me.uv_layers["bake"].uv, "vector", 2)
    vi, normal, tangent, sign = get(me.loops, "vertex_index", 1, np.int32)[:, 0], get(me.loops, "normal", 3), get(me.loops, "tangent", 3), get(me.loops, "bitangent_sign", 1)
    tris, face = get(me.loop_triangles, "loops", 3, np.int32), get(me.loop_triangles, "polygon_index", 1, np.int32)[:, 0]
    bent = np.cross(normal, tangent) * sign
    found = np.full(size * size, -1, np.int32)
    share = np.zeros((size * size, 3), np.float32)
    for t, loops in enumerate(tris):
        a, b, c = uv[loops] * size - 0.5
        low, high = np.maximum(np.floor(np.min([a, b, c], 0)).astype(int) - 1, 0), np.minimum(np.ceil(np.max([a, b, c], 0)).astype(int) + 1, size - 1)
        x, y = np.meshgrid(np.arange(low[0], high[0] + 1), np.arange(low[1], high[1] + 1))
        det = (b[0] - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (b[1] - a[1])
        if abs(det) < 1e-9:
            continue
        u = ((x - a[0]) * (c[1] - a[1]) - (c[0] - a[0]) * (y - a[1])) / det
        v = ((b[0] - a[0]) * (y - a[1]) - (x - a[0]) * (b[1] - a[1])) / det
        slack = 1.5 / math.sqrt(abs(det)) + 1e-4  # A pixel over the edge, so that no line shows between two faces.
        worst = np.minimum(np.minimum(u, v), 1 - u - v)
        at = (y * size + x)[worst > -slack]
        u, v, worst = u[worst > -slack], v[worst > -slack], worst[worst > -slack]
        before = np.where(found[at] >= 0, share[at].min(1), -9)
        better = worst > before
        at, u, v = at[better], u[better], v[better]
        found[at] = t
        share[at] = np.stack([1 - u - v, u, v], 1)
    at = np.nonzero(found >= 0)[0]
    loops, w = tris[found[at]], share[at][:, :, None]
    mix = lambda a: (a[loops] * w).sum(1)
    one = lambda a: a / np.maximum(np.linalg.norm(a, axis=1, keepdims=True), 1e-9)
    return at, face[found[at]], swap(mix(co[vi])) * 1000, one(swap(mix(normal))), one(swap(mix(tangent))), one(swap(mix(bent)))


def tile_at(x, y, wide, high, round_):
    """How far outside of a rounded box a point is, in mm."""
    a, b = np.abs(x) - (wide - round_), np.abs(y) - (high - round_)
    return np.hypot(np.maximum(a, 0), np.maximum(b, 0)) + np.minimum(np.maximum(a, b), 0) - round_


def oval(x, z, at, wide, high, turn=0.0):
    c, s = math.cos(math.radians(turn)), math.sin(math.radians(turn))
    x, z = x - at[0], z - at[1]
    x, z = x * c + z * s, z * c - x * s
    return (np.sqrt((x / wide) ** 2 + (z / high) ** 2 + 1e-9) - 1) * min(wide, high)


def raised(d, step, soft):
    """A pad that stands out by so much, from how far one is outside of it. Its edge is round."""
    return step * smooth(-d, -soft * 0.15, soft)


def honeycomb(x, y, pitch):
    """0 in the grooves between six-sided tiles, 1 on them."""
    a, b = np.array([1.0, 0.0]), np.array([0.5, math.sqrt(3) / 2])
    p = np.stack([x, y], -1) / pitch
    best = None
    for shift in ((0.0, 0.0), (0.5, math.sqrt(3) / 2)):
        q = np.stack([p[..., 0] - shift[0], (p[..., 1] - shift[1]) / math.sqrt(3)], -1)
        q = q - np.round(q)
        q[..., 1] *= math.sqrt(3)
        d = np.maximum(np.maximum(np.abs(q @ a), np.abs(q @ b)), np.abs(q @ np.array([0.5, -math.sqrt(3) / 2])))
        best = d if best is None else np.minimum(best, d)
    return smooth(0.5 - best, 0.04, 0.12)


class Paint:
    """What covers what. Each layer brings its height in mm, and where it is, its colour and how rough it is."""

    def __init__(self, count):
        self.high = np.zeros(count)
        self.color = np.zeros((count, 3))
        self.rough = np.zeros(count)

    def coat(self, where, color, rough):
        where = np.clip(where, 0, 1)
        self.color += (np.asarray(color) - self.color) * where[:, None]
        self.rough += (rough - self.rough) * where


def surface(part, p, normal):
    """The glove itself, for points of the flat hand: its height, colour and roughness."""
    out = Paint(len(p))
    x, y, z = p.T
    out.coat(np.ones(len(p)), CLOTH, 0.80)
    on_hand = part >= 4  # The hand and the root of the thumb.
    pads, guard, ribs, line = np.full(len(p), 99.0), np.full(len(p), 99.0), np.zeros(len(p)), np.full(len(p), 99.0)
    grid = np.zeros((len(p), 2))
    stitch, smooth_tip = np.full(len(p), 99.0), np.ones(len(p))
    run = np.zeros(len(p))
    # ----- Fingers and thumb -----
    for i, bone in enumerate(FINGERS + [THUMB]):
        local = (p - bone.at) @ bone.rest
        u, v, h = local.T
        mine = part == i
        if i == 4:
            mine = mine & (h > 30)
        a = np.degrees(np.arctan2(v, u))
        r = np.interp(h, *zip(*bone.round))
        palm, back = np.radians(a - 90) * r, np.radians((a + 90 + 180) % 360 - 180) * r  # mm around from the middle of the pad, and of the back.
        lay = lambda what, d: np.where(mine, np.minimum(what, d), what)
        first, second, end = bone.first, bone.second, bone.end
        # Pads: one on each bone, the last one goes around the tip.
        half = 1.02 * r
        if i < 3:
            pads = lay(pads, tile_at(palm, h - (first * 0.5 + 9.5), half, first * 0.5 - 15.0, 3.0))
        if i == 4:
            pads = lay(pads, tile_at(palm, h - (first + second) / 2, half, (second - first) / 2 - 5.2, 3.0))
        if i < 4:
            pads = lay(pads, tile_at(palm, h - (first + second) / 2, half * 0.96, (second - first) / 2 - 4.6, 3.0))
        cap = end - 17.5 + 5.0 * smooth(np.abs(back), 0.0, 1.5 * r) - h  # Reaches farther back on the palm's side.
        pads = lay(pads, cap)
        grid[mine] = np.stack([palm, h], 1)[mine]
        smooth_tip = np.where(mine, smooth(end - h, 6.5, 8.5), smooth_tip)  # Where all its lines meet it has no pattern.
        # Guards on the backs of the first two bones.
        if i < 3:  # The little one has no room for it.
            guard = lay(guard, tile_at(back, h - (first * 0.5 + 9.0), 6.2 * r / 9.5, first * 0.5 - 16.5, 3.2))
        guard = lay(guard, tile_at(back, h - (first + second) / 2, 5.6 * r / 9.5, (second - first) / 2 - 6.6, 2.8))
        # Ribs over the joints.
        for joint, count, step in ((first, 5, 2.5), (second, 3, 2.3)):
            wide = count * step / 2
            inside = smooth(-np.abs(h - joint), -wide - 0.3, -wide + 0.5) * smooth(-np.abs(back), -1.42 * r, -1.02 * r)
            ribs = np.where(mine, np.maximum(ribs, inside * (0.5 + 0.5 * np.cos((h - joint) / step * 2 * math.pi))), ribs)
        # The seam that joins palm and back, on both sides.
        for side in (0.0, 180.0):
            d = np.radians((a - side + 180) % 360 - 180) * r * (1 if side == 0 else -1) + 1.4
            line = lay(line, np.where(h < end - 14, np.abs(d), 99.0))
            stitch = lay(stitch, np.where((h < end - 15) & (h > 4), np.abs(d - 2.3), 99.0))
        run = np.where(mine, h, run)
    # ----- The hand -----
    palm_side = on_hand & (normal[:, 1] > -0.1) & ((part == 5) | (((p - THUMB.at) @ THUMB.rest)[:, 2] <= 30))
    lay = lambda what, d: np.where(palm_side, np.minimum(what, d), what)
    knuckle = 9.5 + 0.0 * x + np.interp(x, [-40, -29, -11, 8, 28, 40], [-2.0, 0.5, 8.5, 12.5, 10.0, 8.0]) - 8.0
    bar = np.full(len(p), 99.0)
    for f, wide in zip(FINGERS, (9.0, 8.7, 8.4, 7.4)):
        bar = np.minimum(bar, tile_at(x - f.at[0] - 0.4, z - f.at[2] - 0.5, wide, 8.2, 3.4))
    pads = lay(pads, np.where(y > -11, bar, 99.0))
    pads = lay(pads, np.where(y > -9, oval(x, z, (17.0, -25.5), 9.6, 18.5, -10), 99.0))
    pads = lay(pads, np.where(y > -11, oval(x, z, (-23.5, -23.0), 9.5, 20.0, 5), 99.0))
    grid[palm_side] = p[palm_side][:, [0, 2]]
    crease = np.minimum(np.abs(oval(x, z, (17.0, -25.5), 13.4, 22.5, -10)), np.abs(z - (-1.0 + 0.16 * x + 0.004 * x * x)))
    crease = np.where(palm_side & (y > -8), crease, 99.0)
    back_side = on_hand & (normal[:, 1] < -0.15) & (part == 5)
    lay = lambda what, d: np.where(back_side, np.minimum(what, d), what)
    # The plate on the back: wide at the knuckles, narrow at the wrist, with three grooves like gills.
    t = np.clip((z + 40) / 46, 0, 1)
    plate = np.maximum(np.maximum(np.abs(x - 0.5) - (12.5 + 12.5 * t), -(z + 39.0)), z - (3.0 + np.interp(x, [-29, -11, 8, 28], [-7.0, 1.5, 6.0, 3.0]))) * 0.92
    gills = np.full(len(p), 99.0)
    for k in range(3):
        zc = -27.0 + 9.0 * k
        gills = np.minimum(gills, np.maximum(np.abs(z - zc - 0.28 * np.abs(x - 0.5)) - 1.0, np.abs(x - 0.5) - (8.0 + 2.6 * k)))
    guard = lay(guard, plate)
    for f, wide in zip(FINGERS, (7.6, 7.8, 7.4, 6.6)):
        guard = lay(guard, oval(x, z, (f.at[0], f.at[2] + 0.5), wide, 8.8))
    # The outer edge of the hand and the seam towards the thumb.
    on_edge = on_hand & (part == 5)
    edge = np.where(on_edge, np.abs(y + 13.0 + 2.0 * smooth(z, -40, 20)), 99.0)
    line = np.where((part == 5) & (np.abs(x) > 18) & (z < 24), np.minimum(line, edge), line)
    stitch = np.where((part == 5) & (np.abs(x) > 18) & (z < 20), np.minimum(stitch, np.abs(y + 16.2 + 2.0 * smooth(z, -40, 20))), stitch)
    run = np.where(on_hand & (part == 5), z, run)
    wrist = np.where(on_hand, smooth(-z, 41.5, 43.0), 0.0)

    # ----- What it is made of -----
    hem = smooth(1.15 - line, 0.0, 0.5)  # Piping.
    ends = np.minimum(pads, guard)
    out.coat(0.55 * smooth(3.0 - ends, 0.0, 3.0), CLOTH_DARK, 0.84)  # The cloth lies in the shade beside a pad.
    out.high -= 0.35 * smooth(1.4 - np.abs(ends - 0.9), 0.0, 1.4) * smooth(ends, 0.0, 0.6)
    out.high -= 0.40 * smooth(0.9 - crease, 0.0, 0.9)
    out.coat(0.6 * smooth(1.0 - crease, 0.0, 0.7), CLOTH_DARK, 0.84)
    out.coat(smooth(ribs, 0.02, 0.30) * 0.85, RUBBER, 0.62)
    out.coat(smooth(ribs, 0.55, 0.95) * 0.55, CLOTH_DARK, 0.58)
    out.high += 0.62 * ribs
    cover = smooth(-pads, -0.10, 0.25)
    tiles = honeycomb(grid[:, 0], grid[:, 1], 3.1) * smooth(-pads, 1.0, 1.6) * smooth_tip
    out.coat(cover, RUBBER, 0.60)
    out.coat(cover * tiles * 0.75, tuple(c * 1.26 for c in RUBBER), 0.50)
    out.high = np.where(pads < 0.3, np.maximum(out.high * (1 - cover), 0) + raised(pads, 0.60, 0.9), out.high) + 0.26 * tiles * cover
    dashes = smooth(0.42 - stitch, 0.0, 0.18) * smooth(np.abs((run / 3.0) % 1.0 - 0.5), 0.12, 0.20) * (1 - cover) * (1 - smooth(-guard, -0.6, 0.0))
    out.coat(dashes, THREAD, 0.70)
    out.high += 0.16 * dashes - 0.12 * smooth(0.9 - stitch, 0.0, 0.5) * (1 - dashes) * (1 - cover)
    hem = hem * (1 - cover)
    out.coat(hem, PIPING, 0.55)
    out.high += 0.42 * np.sqrt(np.clip(1 - (line / 1.15) ** 2, 0, 1)) * (1 - cover) * (line < 1.15)
    plate = smooth(-guard, -0.05, 0.20)
    out.coat(plate, GUARD, 0.44)
    out.high = np.where(guard < 0.2, out.high * (1 - plate) + raised(guard, 1.05, 1.5), out.high)
    slot = smooth(-gills, -0.1, 0.35) * plate
    out.coat(slot, RUBBER, 0.6)
    out.high -= 0.85 * slot
    rim = smooth(-guard, 1.9, 2.1) * smooth(guard, -2.9, -2.6) * (part == 5) * (z < 4)  # A fine line inside the edge of the plate.
    out.coat(0.35 * rim, CLOTH, 0.5)
    out.high -= 0.14 * rim
    out.coat(wrist, RUBBER, 0.6)
    out.high = out.high * (1 - wrist) + wrist * (0.7 * (0.5 + 0.5 * np.cos(z * 2 * math.pi / 3.4)))
    return out


def ribbed_lid(cuff, done, size):
    """Twelve ribs on the end of the cuff, which is what the player sees most of his own gloves."""
    at, face, p, normal, tangent, across = pixels(cuff, size)
    names = [m.name for m in cuff.data.materials]
    lid = np.array([names[f.material_index] == "lid" for f in cuff.data.polygons])[face]
    at, p, normal, tangent, across = at[lid], p[lid], normal[lid], tangent[lid], across[lid]

    def high(q):
        x, y = q[:, 0], q[:, 1] / CUFF_FLAT
        r, a = np.hypot(x, y), np.arctan2(y, x)
        off = np.abs((a / (2 * math.pi) * 12) % 1 - 0.5) / 12 * 2 * math.pi * r  # mm beside the middle of a rib.
        return smooth(1.7 - off, 0.0, 0.8) * smooth(r, 16.8, 17.8) * smooth(-r, -25.6, -24.6)

    up, step = high(p), 0.2
    slope = lambda way: 0.55 * (high(p + way * step) - high(p - way * step)) / (2 * step)
    n = np.stack([-slope(tangent), -slope(across), np.ones(len(p))], 1)
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    flat = {kind: a.reshape(-1, 3) for kind, a in done.items()}
    flat["normal"][at] = n * 0.5 + 0.5
    flat["base"][at] *= (1 + 1.6 * up)[:, None]


def paint(o, done, size, over=2):
    """Writes the glove over what was baked for it. over: how many times finer it is worked out."""
    big = size * over
    at, face, p, normal, tangent, across = pixels(o, big)
    part = np.array(SKIN.of)[face]
    out = surface(part, p, normal)
    step = 0.16
    slope = lambda way: (surface(part, p + way * step, normal).high - surface(part, p - way * step, normal).high) / (2 * step)
    n = np.stack([-slope(tangent), -slope(across), np.ones(len(p))], 1)
    n[:, :2] *= 0.95
    n /= np.linalg.norm(n, axis=1, keepdims=True)
    hollow = np.clip(1.0 + 0.55 * (out.high - 0.25), 0.55, 1.0)
    cloud = 1.0 + 0.05 * np.sin(p[:, 0] * 0.21 + 1.3 * np.sin(p[:, 2] * 0.13)) * np.sin(p[:, 2] * 0.17 + 0.6 + p[:, 1] * 0.1)
    linear = lambda c: np.where(c <= 0.04045, c / 12.92, ((c + 0.055) / 1.055) ** 2.4)
    sheets = {"base": linear(np.clip(out.color * cloud[:, None], 0, 1)), "rough": np.repeat(out.rough[:, None], 3, 1), "metal": np.zeros((len(p), 3)), "normal": n * 0.5 + 0.5, "hollow": np.repeat(hollow[:, None], 3, 1)}
    used = np.zeros(big * big)
    used[at] = 1
    small = lambda a: a.reshape(size, over, size, over, -1).mean((1, 3))
    share = small(used)
    mine = share[..., 0] > 0
    for kind, values in sheets.items():
        full = np.zeros((big * big, 3))
        full[at] = values
        full = small(full) / np.maximum(share, 1e-6)
        if kind == "hollow":
            done["ao"] = np.where(mine[..., None], done["ao"] * full, done["ao"])
        else:
            done[kind] = np.where(mine[..., None], full, done[kind])
    return done


# ---------- Together ----------

def materials():
    return {"gasket": Mat("gasket", (0.022, 0.026, 0.031), texture="Rubber004", tint=(0.55, 0.62, 0.70), rough=0.55, scale=14.0, bump=0.25, dirt=0.3, dirt_size=0.003, grain=0.05),
            "shell": Mat("shell", (0.060, 0.080, 0.098), rough=0.42, grain=0.06, dirt=0.35, dirt_size=0.004, wear=0.25, wear_color=(0.18, 0.21, 0.23), wear_metal=0.0, wear_rough=0.5, wear_size=0.0012),
            "ring": Mat("ring", (0.80, 0.80, 0.80), rough=0.30, grain=0.04, dirt=0.25, dirt_size=0.003),
            "lid": Mat("lid", (0.030, 0.036, 0.044), rough=0.60, grain=0.06, dirt=0.4, dirt_size=0.004),
            "knob": Mat("knob", (0.060, 0.074, 0.086), rough=0.45, grain=0.06, dirt=0.3, dirt_size=0.003)}


LOOKS = {"main": {"kind": 0, "set": "main", "quality": 78, "quality_data": 64, "quality_normal": 64, "shrink_data": 2, "mirrors": 0.045, "rim": 0.2, "sharpest": 6.0},
         "ring": {"kind": 0, "set": "main", "color": [*RING, 1.0], "mirrors": 0.045, "rim": 0.2, "sharpest": 6.0}}
MATERIALS = {"ring": "ring"}


def build():
    mats = materials()
    cloth = Mat("cloth", (0.2, 0.2, 0.2), rough=0.8, dirt=0, grain=0)
    skin = skin_object("Skin", SKIN.v, cloth.material)
    cuff = cuff_object(mats)
    cuff.location = tuple(swap(WRIST) * 0.001)
    lay_out(skin, cuff)
    return skin, cuff


def cut_alike(o):
    """Every square is cut the same way in all poses. Blender would choose anew for each, and then their triangles don't match."""
    bm = bmesh.new()
    bm.from_mesh(o.data)
    bmesh.ops.triangulate(bm, faces=bm.faces[:], quad_method="FIXED")
    bm.to_mesh(o.data)
    bm.free()


def posed(skin, cuff):
    """One hand for each pose, with the coordinates of the flat one."""
    made = []
    uv = np.empty(len(skin.data.loops) * 2, np.float32)
    skin.data.uv_layers["bake"].uv.foreach_get("vector", uv)
    for name, pose in grips.load().items():
        o = skin_object(name, SKIN.opened(pose.skin(SKIN)), skin.data.materials[0])
        assert len(o.data.loops) * 2 == len(uv)
        o.data.uv_layers.new(name="bake").uv.foreach_set("vector", uv)
        cut_alike(o)
        c = cuff if not made else cuff.copy()
        c.name, c.parent = name + "Cuff", o
        # From the game's axes to Blender's: both ways round.
        s = np.array([[1.0, 0, 0], [0, 0, 1], [0, 1, 0]])
        turn = s @ (pose.turn @ pose.cuffs()) @ s
        c.matrix_local = Matrix.Translation(Vector(swap(pose.out(WRIST[None])[0]) * 0.001)) @ Matrix(turn.tolist()).to_4x4()
        if c is not cuff:
            link(c, o)
        made.append(o)
    bpy.data.objects.remove(skin, do_unlink=True)
    return made


if __name__ == "__main__":
    skin, cuff = build()
    if "shape" in ARGS:
        for o in posed(skin, cuff):
            print("HB", o.name, sum(len(p.vertices) - 2 for p in o.data.polygons), "+", sum(len(p.vertices) - 2 for p in cuff.data.polygons))
        bpy.ops.wm.save_as_mainfile(filepath=os.path.join(FOLDER, "shape.blend"), compress=True)
        sys.exit()
    done = hbkit.bake([skin, cuff], FOLDER, "main", SIZE, 48, ao_distance=0.012)
    size = done["base"].shape[0]
    done = paint(skin, {k: v.copy() for k, v in done.items()}, size)
    ribbed_lid(cuff, done, size)
    bare = np.ones(size * size, bool)  # What the bake put around the parts has the colour of the flat grey hand. fill_gaps does it better.
    for o in (skin, cuff):
        bare[pixels(o, size)[0]] = False
    done["base"][bare.reshape(size, size)] = 0
    for kind, px in done.items():
        np.save(os.path.join(FOLDER, f"main_{kind}.npy"), (np.clip(px, 0, 1) * 65535 + 0.5).astype(np.uint16))
    gamekit.fill_gaps(FOLDER)
    posed(skin, cuff)
    export("gloves", FOLDER, MATERIALS)
    with open(os.path.join(FOLDER, "looks.json"), "w") as f:
        json.dump(LOOKS, f, indent=1)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(FOLDER, "gloves.blend"), compress=True)
