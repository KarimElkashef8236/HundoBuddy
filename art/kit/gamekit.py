"""Bats and cues, which several models have: the ones in your hand (bat.py, cues.py) and the ones on the wall (gameswall.py).

Import it after hbkit's reset(): it makes the materials when a builder first asks for them. All shapes are in Blender's axes:
a bat's tip is at +z and its red side at +y, a cue lies along +y with the front of its tip at the origin.
"""
import json, math, os

import bpy, bmesh
import numpy as np
from mathutils import Matrix, Vector

import hbkit
from hbkit import (Mat, activate, bake, export, from_mesh, join, lathe, link, mesh_objects, plate, preview, round_profile, shade,
                   simple_faces, sweep, text)

FONTS = os.path.join(hbkit.CC0, "fonts")
BOLD = os.path.join(FONTS, "barlowcondensed", "BarlowCondensed-Bold.ttf")
SEMI = os.path.join(FONTS, "barlowcondensed", "BarlowCondensed-SemiBold.ttf")


# ---------- Coordinates for the grain of wood, and how closely a part is looked at ----------

def grain(obj, way):
    """A layer of coordinates in metres whose first number runs along way, on every side of the thing, for wood and cloth."""
    me, way = obj.data, Vector(way).normalized()
    layer = me.uv_layers.get("grain") or me.uv_layers.new(name="grain")
    spare = Vector((1, 0, 0)) if abs(way.x) < 0.9 else Vector((0, 1, 0))
    one = (spare - way * spare.dot(way)).normalized()
    two = way.cross(one)
    for p in me.polygons:
        across = one if abs(p.normal.dot(two)) > abs(p.normal.dot(one)) else two
        shift = 0.37 if across is two else 0.0
        for i in p.loop_indices:
            co = me.vertices[me.loops[i].vertex_index].co
            layer.uv[i].vector = (co.dot(way), co.dot(across) + shift)
    return obj


def weigh(obj, factor):
    """How many times as many points of the picture as usual this part gets."""
    me = obj.data
    layer = me.attributes.get("texels") or me.attributes.new("texels", "FLOAT", "FACE")
    layer.data.foreach_set("value", [float(factor)] * len(me.polygons))
    return obj


def weigh_hidden(obj, way, factor=0.05, within=0.95):
    """Faces that look this way lie on something else and are never seen: they get next to nothing of the picture."""
    way = Vector(way)
    layer = obj.data.attributes["texels"]
    for p in obj.data.polygons:
        if p.normal.dot(way) > within:
            layer.data[p.index].value = factor
    return obj


# ---------- Things that are the same share one place in the picture ----------
#
# Four wheels, all bolts, both bats on the wall: one of each is painted and the others take its picture, and a round thing is
# painted along a half or a quarter of its girth only. So the same number of points shows everything two to four times as sharp.

SHARED = {}  # What was painted -> its number. A face has the number of what it shows in "share", and 1 in "copy" if it isn't painted.


def numbers(obj, name, values=None):
    """A whole number for each face, 0 at first."""
    me = obj.data
    held = me.attributes.get(name) or me.attributes.new(name, "INT", "FACE")
    if values is not None:
        held.data.foreach_set("value", np.asarray(values, np.int32))
    out = np.zeros(len(me.polygons), np.int32)
    held.data.foreach_get("value", out)
    return out


def same(key, obj):
    """The first thing with a key is painted. All later ones have to be made in the same way and get its picture."""
    simple_faces(obj)
    count = len(obj.data.polygons)
    is_copy = key in SHARED
    number, faces = SHARED.setdefault(key, (len(SHARED) + 1, count))
    if count != faces:
        raise SystemExit(f"{key} has {count} faces, but the first one had {faces}")
    numbers(obj, "share", [number] * count)
    numbers(obj, "copy", [int(is_copy)] * count)
    return obj


def take_pictures(objs, aside):
    """Lays every copy onto the thing that was painted, or aside from the picture while that is being painted."""
    painted = {}
    for turn in (0, 1):
        for o in objs:
            me = o.data
            share, copy = numbers(o, "share"), numbers(o, "copy")
            starts, totals = np.empty(len(me.polygons), np.int32), np.empty(len(me.polygons), np.int32)
            me.polygons.foreach_get("loop_start", starts)
            me.polygons.foreach_get("loop_total", totals)
            uv = np.empty(len(me.loops) * 2, np.float32)
            me.uv_layers["bake"].uv.foreach_get("vector", uv)
            uv = uv.reshape(-1, 2)
            for number in np.unique(share[(share > 0) & (copy == turn)]):
                loops = np.concatenate([np.arange(starts[f], starts[f] + totals[f]) for f in np.flatnonzero((share == number) & (copy == turn))])
                if turn == 0:
                    painted[number] = uv[loops].copy()
                    continue
                times, left = divmod(len(loops), len(painted[number]))
                assert left == 0, f"{o.name}: a copy isn't like what was painted"
                uv[loops] = np.tile(painted[number], (times, 1)) + (10.0 if aside else 0.0)
            me.uv_layers["bake"].uv.foreach_set("vector", uv.reshape(-1))


def drop_faces(obj, is_hidden):
    """Takes away faces that nobody can ever see."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    for f in bm.faces:
        f.normal_update()
    bmesh.ops.delete(bm, geom=[f for f in bm.faces if is_hidden(f)], context="FACES")
    bm.to_mesh(obj.data)
    bm.free()
    return obj


def fuse(name, objs, parent=None):
    """hbkit's join, which keeps the layers of grain, weigh and same."""
    for o in objs:
        for layer_ in ("grain", "round"):
            if o.data.uv_layers.get(layer_) is None:
                o.data.uv_layers.new(name=layer_)
        if o.data.attributes.get("texels") is None:
            weigh(o, 1.0)
        for layer_ in ("share", "copy", "unrolled"):
            numbers(o, layer_)
    bpy.context.view_layer.update()
    base = parent.matrix_world.inverted() if parent else Matrix.Identity(4)
    for o in objs:
        o.data = o.data.copy() if o.data.users > 1 else o.data
        move = base @ o.matrix_world
        o.data.transform(move)
        if move.determinant() < 0:
            o.data.flip_normals()
        o.parent = None
        o.matrix_world = Matrix.Identity(4)
    activate(*objs)
    if len(objs) > 1:
        bpy.ops.object.join()
    made = objs[0]
    made.name = made.data.name = name
    made.parent = parent
    made.matrix_basis = Matrix.Identity(4)
    return made


def smooth_over(objs):
    """Shades parts that touch each other as if they were one: where they share a corner they get the same direction there."""
    sums = {}
    key = lambda co: tuple(round(c * 1e6) for c in co)
    for o in objs:
        for p in o.data.polygons:
            for i in p.vertices:
                k = key(o.data.vertices[i].co)
                sums[k] = sums.get(k, Vector((0, 0, 0))) + p.normal * p.area
    for o in objs:
        o.data.normals_split_custom_set_from_vertices([tuple(sums[key(v.co)].normalized()) for v in o.data.vertices])


# ---------- Finishing, with parts that share the picture of others ----------

def unwrap(objs, size, margin=4, most=math.inf, grid=1, angle=66):
    """hbkit's unwrap, with weigh's factors, with round things rolled out flat, and without what is only a copy."""
    def choose(wanted):
        """Selects some of the faces and opens them all for editing."""
        activate(*objs)
        for o in objs:
            o.data.vertices.foreach_set("select", np.zeros(len(o.data.vertices), bool))
            o.data.edges.foreach_set("select", np.zeros(len(o.data.edges), bool))
            o.data.polygons.foreach_set("select", wanted(o))
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_mode(type="FACE")
        bpy.ops.uv.select_all(action="SELECT")

    def uvs(o, name):
        held = np.empty(len(o.data.loops) * 2, np.float32)
        o.data.uv_layers[name].uv.foreach_get("vector", held)
        return held.reshape(-1, 2)

    def is_flat(o):
        return (numbers(o, "copy") == 0) & (numbers(o, "unrolled") == 0)

    for o in objs:
        o.data.uv_layers.active = o.data.uv_layers.get("bake") or o.data.uv_layers.new(name="bake")
    choose(is_flat)
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=0.0, area_weight=0.0, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode="OBJECT")
    on_picture = in_metres = 0.0
    for o in objs:  # How large a metre came out.
        uv, wanted = uvs(o, "bake"), is_flat(o)
        for p in o.data.polygons:
            if wanted[p.index]:
                c = uv[p.loop_start:p.loop_start + p.loop_total]
                on_picture += abs(np.sum(c[:, 0] * np.roll(c[:, 1], -1) - np.roll(c[:, 0], -1) * c[:, 1])) / 2
                in_metres += p.area
    scale = math.sqrt(in_metres / on_picture) if on_picture > 0 else 1.0
    for o in objs:
        me = o.data
        each = np.ones(len(me.polygons), np.float32)
        if me.attributes.get("texels") is not None:
            me.attributes["texels"].data.foreach_get("value", each)
        counts = np.empty(len(me.polygons), np.int32)
        me.polygons.foreach_get("loop_total", counts)
        uv = uvs(o, "bake") * scale
        if me.uv_layers.get("round") is not None:
            uv = np.where(np.repeat(numbers(o, "unrolled") == 1, counts)[:, None], uvs(o, "round"), uv)
        me.uv_layers["bake"].uv.foreach_set("vector", (uv * np.repeat(each, counts)[:, None]).reshape(-1))
    lay_out_pieces(objs, size, margin, most, grid)
    take_pictures(objs, True)


def pieces_of(o):
    """The connected pieces of a thing's picture, as lists of corners. What is only a copy isn't among them."""
    me = o.data
    uv, corner = np.empty(len(me.loops) * 2, np.float32), np.empty(len(me.loops), np.int32)
    me.uv_layers["bake"].uv.foreach_get("vector", uv)
    me.loops.foreach_get("vertex_index", corner)
    uv, copy, above = uv.reshape(-1, 2), numbers(o, "copy"), {}

    def top(k):
        while above.setdefault(k, k) != k:
            above[k] = k = above[above[k]]
        return k

    keys = [(int(v), round(float(a) * 1e6), round(float(b) * 1e6)) for v, (a, b) in zip(corner, uv)]
    for p in me.polygons:
        if not copy[p.index]:
            for i in list(p.loop_indices)[1:]:
                above[top(keys[i])] = top(keys[p.loop_start])
    out = {}
    for p in me.polygons:
        if not copy[p.index]:
            out.setdefault(top(keys[p.loop_start]), []).extend(p.loop_indices)
    return uv, [np.array(loops) for loops in out.values()]


def lay_out_pieces(objs, size, margin, most, grid, least=6):
    """Puts all pieces onto the square, as large as they fit. Most of ours are long strips, with which Blender's own way of doing
    it leaves half of the picture empty: here each goes to the lowest place that is left, the tallest first.
    most: points in a millimetre. What is seen from a metre away needs no more, and every point makes the file larger.
    least: no piece gets narrower than so many points. One that falls between the points would take its neighbours' colours.
    grid: each has whole squares of so many points for itself. A JPEG keeps one colour wave for each, so two pieces in one of them
    would stain each other. It costs sharpness, so what is held in the hand goes without and has a finer JPEG."""
    held, pieces = [], []
    for o in objs:
        uv, found = pieces_of(o)
        held.append(uv)
        for loops in found:
            p = uv[loops].astype(np.float64)
            best = None
            for degrees in range(0, 90, 3):  # Turned so that the box around it is the smallest.
                c, s = math.cos(math.radians(degrees)), math.sin(math.radians(degrees))
                q = p @ np.array(((c, -s), (s, c)))
                low, wide = q.min(0), np.ptp(q, axis=0)
                if best is None or wide[0] * wide[1] < best[0] * 0.98:
                    best = (wide[0] * wide[1], q - low, wide)
            q, wide = best[1:]
            if wide[0] < wide[1]:
                q, wide = np.stack([wide[1] - q[:, 1], q[:, 0]], axis=1), wide[::-1]
            pieces.append((uv, loops, q, wide))
    pieces.sort(key=lambda piece: (-piece[3][0], -piece[3][1]))

    def place(scale):
        """Where each goes, or None if they don't all fit. Along the lower edge of the free room, step by step."""
        line, out = [(0.0, 0.0, float(size))], []  # x, height, width
        for _, _, _, wide in pieces:
            best = None
            for turned, (w, h) in enumerate(((wide[0], wide[1]), (wide[1], wide[0]))):
                w, h = (math.ceil((max(side * scale, least) + margin) / grid) * grid for side in (w, h))
                for k, (x, _, _) in enumerate(line):
                    if x + w > size:
                        break
                    high, left, j = 0.0, w, k
                    while left > 1e-9:
                        high = max(high, line[j][1])
                        left -= line[j][2]
                        j += 1
                    if high + h <= size and (best is None or (high + h, x) < best[0]):
                        best = ((high + h, x), x, high, w, h, turned)
            if best is None:
                return None
            _, x, high, w, h, turned = best
            out.append((x, high, turned))
            kept = []
            for a, y, wide_ in line:
                b = a + wide_
                if a < x:
                    kept.append((a, y, min(b, x) - a))
                if b > x + w:
                    kept.append((max(a, x + w), y, b - max(a, x + w)))
            line = sorted(kept + [(x, high + h, w)])
        return out

    low, high, spots = 0.0, min(size / max(piece[3][0] for piece in pieces), most * 1000), None
    for _ in range(12):
        middle = (low + high) / 2
        tried = place(middle)
        low, high, spots = (middle, high, tried) if tried else (low, middle, spots)
    if spots is None:
        raise SystemExit("the pieces don't fit onto the picture")
    for (uv, loops, q, wide), (x, y, turned) in zip(pieces, spots):
        q = q * np.maximum(low, least / np.maximum(wide, 1e-9))
        if turned:
            q = np.stack([q[:, 1].max() - q[:, 1], q[:, 0]], axis=1)
        uv[loops] = (q + (x + margin / 2, y + margin / 2)) / size
    for o, uv in zip(objs, held):
        o.data.uv_layers["bake"].uv.foreach_set("vector", uv.reshape(-1))
    print(f"HB {len(pieces)} pieces, {low / 1000:.2f} points in a millimetre where the factor is 1")


def fill_gaps(folder, name="main"):
    """Fills the black between the parts of the pictures with the colours next to it. From far away the graphics card mixes
    neighbours, which would draw dark seams, and hard edges make the file larger."""
    pictures = {kind: np.load(path) for kind in ("base", "metal", "rough", "ao", "normal") if os.path.exists(path := os.path.join(folder, f"{name}_{kind}.npy"))}
    there = (pictures["base"].max(axis=2) > 0).astype(np.float32)[..., None]

    def spread(a, w):
        """a: colours times how much of each point is there, w. What isn't there gets the nearest colour, never a mixture with one
        from further away, or a narrow strip would have half of its neighbour in it."""
        if a.shape[0] <= 4:
            return a / np.maximum(w, 1e-6)
        half = lambda x: (x[::2, ::2] + x[1::2, ::2] + x[::2, 1::2] + x[1::2, 1::2]) / 4
        coarse = spread(half(a), half(w)).repeat(2, axis=0).repeat(2, axis=1)
        return np.where(w > 0, a / np.maximum(w, 1e-6), coarse)

    for kind, a in pictures.items():
        full = spread(a.astype(np.float32) * there, there)
        np.save(os.path.join(folder, f"{name}_{kind}.npy"), np.where(there > 0, a, np.clip(full + 0.5, 0, 65535)).astype(a.dtype))


def finish(name, objs, size=2048, samples=64, apart=(), after=None, looks=None, materials=None, ao_distance=0.15, margin=8, most=math.inf, grid=1):
    """hbkit's finish. apart: things that must not shade the others. after: called between the pictures and the export, to add
    parts that take theirs from others. looks: what goes to looks.json."""
    folder = os.path.join(hbkit.WORK, name)
    os.makedirs(folder, exist_ok=True)
    for o in mesh_objects():
        simple_faces(o)
    unwrap(objs, size, margin, most, grid)
    hidden = [o for o in mesh_objects() if o not in objs and not o.get("shades")]
    for o in hidden:
        o.hide_render = True
    homes = [(o, o.matrix_basis.copy()) for o in apart]
    for k, o in enumerate(apart):
        o.matrix_basis = Matrix.Translation((10.0 * (k + 1), 0, 0)) @ o.matrix_basis
    bpy.context.view_layer.update()
    bake(objs, folder, "main", size, samples, ao_distance=ao_distance)
    fill_gaps(folder)
    take_pictures(objs, False)
    for o, home in homes:
        o.matrix_basis = home
    for o in hidden:
        o.hide_render = False
    if after:
        after()
    bpy.context.view_layer.update()
    export(name, folder, materials or {})
    with open(os.path.join(folder, "looks.json"), "w") as f:
        json.dump(looks or {}, f, indent=1)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, name + ".blend"), compress=True)
    return folder


# ---------- Materials ----------

MADE = {}


def mat(name):
    """One of the materials below, made when it is first asked for."""
    if name not in MADE:
        MADE[name] = RECIPES[name]()
    return MADE[name]


def wood(name, texture, tint, rough=0.42, scale=2.0, bump=0.12, **more):
    return Mat(name, texture=texture, tint=tint, rough=rough, scale=scale, bump=bump, uv=True, **{"grain": 0.04, "dirt": 0.3, "dirt_size": 0.006, **more})


def layer(m, texture, scale, tint):
    """A second picture in a material, along the grain as well. Gives its colour."""
    maps = hbkit.find_texture(texture)
    move = m.node("ShaderNodeMapping")
    move.inputs["Scale"].default_value = (scale, scale, scale)
    m.t.links.new(m.where, move.inputs["Vector"])
    pic = m.node("ShaderNodeTexImage")
    pic.image = bpy.data.images.load(maps["color"], check_existing=True)
    m.t.links.new(move.outputs["Vector"], pic.inputs["Vector"])
    return m.mix(pic.outputs["Color"], tint, 1.0, "MULTIPLY")


def places(m):
    """x, y, z of the thing's own axes inside a material."""
    coord = m.node("ShaderNodeTexCoord")
    parts = m.node("ShaderNodeSeparateXYZ")
    m.t.links.new(coord.outputs["Object"], parts.inputs[0])
    return parts.outputs


def points(name, under, over, line, first, last, count=4, veneer=0.055, rough=0.22):
    """The spliced part of a cue: points of one wood (over) that run into another one (under), with a thin line around them."""
    m = wood(name, under[0], under[1], rough=rough, scale=under[2])
    x, y, z = places(m)
    share = m.math("DIVIDE", m.math("ADD", m.math("ARCTAN2", x, z), math.pi), 2 * math.pi / count)
    off = m.math("ABSOLUTE", m.math("SUBTRACT", m.math("FRACT", share, 0.0), 0.5), 0.0)  # 0 in the middle of a point, 0.5 between two.
    wide = m.math("MULTIPLY", m.math("DIVIDE", m.math("SUBTRACT", y, first), last - first), 0.5 + veneer)
    outer = m.math("LESS_THAN", off, wide)
    inner = m.math("LESS_THAN", off, m.math("SUBTRACT", wide, veneer))
    base = m.mix(m.base, line, outer)
    m.set_base(m.mix(base, layer(m, over[0], over[2], over[1]), inner))
    return m


def linen(name, dark, fleck, rough=0.62):
    """Thread wound around the grip, dark with light flecks in it."""
    m = Mat(name, dark, rough=rough, uv=True, grain=0.05, dirt=0.2)
    x, y, z = places(m)
    turn = m.math("MULTIPLY", m.math("ARCTAN2", x, z), 1 / (2 * math.pi))
    thread = m.math("ADD", m.math("MULTIPLY", y, 1 / 0.0017), m.math("MULTIPLY", turn, 4.0))  # Four threads, so that every quarter is the same.
    mixed = m.node("ShaderNodeCombineXYZ")
    m.put(mixed.inputs[0], m.math("FLOOR", thread, 0.0))
    m.put(mixed.inputs[1], m.math("MULTIPLY", turn, 70.0))
    noise = m.node("ShaderNodeTexNoise", Scale=1.0, Detail=1.0)
    m.t.links.new(mixed.outputs[0], noise.inputs["Vector"])
    m.set_base(m.mix(m.base, fleck, m.math("MULTIPLY", m.ramp(noise.outputs[0], 0.50, 0.72), 0.75)))
    b = m.node("ShaderNodeBump", Strength=0.55, Distance=0.0004)
    m.t.links.new(m.math("ABSOLUTE", m.math("SUBTRACT", m.math("FRACT", thread, 0.0), 0.5), 0.0), b.inputs["Height"])
    b.invert = True
    m.t.links.new(b.outputs["Normal"], m.bsdf.inputs["Normal"])
    return m


def chalked(name, color):
    """Leather with blue chalk on its front."""
    m = Mat(name, color, rough=0.8, grain=0.1, hammer=0.25, hammer_size=900, dirt=0.1)
    y = places(m)[1]
    m.set_base(m.mix((0.09, 0.27, 0.52), m.base, m.ramp(y, 0.0012, 0.0036)))
    return m


MAPLE = ("white_maple_veneer", (0.93, 0.80, 0.58), 2.2)
ASH = ("white_maple_veneer", (0.86, 0.66, 0.38), 1.4)
ROSE = ("rosewood_veneer1", (1.0, 0.85, 0.80), 3.0)
EBONY = ("Wood051", (0.42, 0.38, 0.38), 3.0)

RECIPES = {
    # Bats
    "ply": lambda: wood("ply", "Wood094", (1.0, 0.92, 0.78), rough=0.5, scale=3.0),
    "handle": lambda: wood("handle", "Wood094", (1.0, 0.80, 0.55), rough=0.36, scale=3.0, bump=0.2),
    "handledark": lambda: wood("handledark", "rosewood_veneer1", (1.0, 0.95, 0.9), rough=0.34, scale=4.0, bump=0.2),
    "tape": lambda: Mat("tape", (0.70, 0.69, 0.64), rough=0.5, grain=0.06, dirt=0.15, dirt_size=0.003),
    "tapeline": lambda: Mat("tapeline", (0.75, 0.16, 0.02), rough=0.5, dirt=0.1),
    "stripe": lambda: Mat("stripe", (0.80, 0.80, 0.80), rough=0.3, dirt=0.2, dirt_size=0.004),
    "stripeblue": lambda: Mat("stripeblue", (0.03, 0.20, 0.42), rough=0.3, dirt=0.2),
    "stripeorange": lambda: Mat("stripeorange", (0.70, 0.17, 0.02), rough=0.3, dirt=0.2),
    "lens": lambda: Mat("lens", (0.62, 0.62, 0.60), metal=1.0, rough=0.28, dirt=0.4, dirt_size=0.002),
    "ink": lambda: Mat("ink", (0.02, 0.022, 0.026), rough=0.4, dirt=0),
    "redrubber": lambda: Mat("redrubber", (0.46, 0.014, 0.012), rough=0.40, grain=0.08, dirt=0.15, dirt_size=0.003),
    "darkrubber": lambda: Mat("darkrubber", (0.050, 0.055, 0.063), rough=0.40, grain=0.08, dirt=0.1, dirt_size=0.003),
    "sponge": lambda: Mat("sponge", (0.80, 0.48, 0.07), rough=0.9, grain=0.02, dirt=0.15, dirt_size=0.002),
    # Cues
    "leather": lambda: chalked("leather", (0.22, 0.12, 0.06)),
    "ivory": lambda: Mat("ivory", (0.80, 0.77, 0.68), rough=0.22, grain=0.03, dirt=0.25, dirt_size=0.004),
    "pad": lambda: Mat("pad", (0.03, 0.03, 0.035), rough=0.4, dirt=0),
    "maple": lambda: wood("maple", *MAPLE[:2], rough=0.30, scale=MAPLE[2], bump=0.3),
    "ash": lambda: wood("ash", *ASH[:2], rough=0.32, scale=ASH[2], bump=0.25),
    "steel": lambda: Mat("steel", (0.56, 0.57, 0.58), metal=1.0, rough=0.22, grain=0.06, dirt=0.5, dirt_size=0.003),
    "brass": lambda: Mat("brass", (0.80, 0.53, 0.21), metal=1.0, rough=0.24, grain=0.10, dirt=0.55, dirt_size=0.004),
    "poolpoints": lambda: points("poolpoints", MAPLE, ROSE, (0.75, 0.20, 0.03), 0.775, 1.045),
    "poolpointsfriend": lambda: points("poolpointsfriend", MAPLE, ("white_maple_veneer", (0.035, 0.16, 0.34), 2.2), (0.85, 0.83, 0.75), 0.775, 1.045),
    "rose": lambda: wood("rose", *ROSE[:2], rough=0.22, scale=ROSE[2]),
    "bluewood": lambda: wood("bluewood", "white_maple_veneer", (0.035, 0.16, 0.34), rough=0.22, scale=2.2),
    "linen": lambda: linen("linen", (0.045, 0.045, 0.05), (0.42, 0.40, 0.36)),
    "linenfriend": lambda: linen("linenfriend", (0.55, 0.54, 0.50), (0.06, 0.16, 0.28)),
    "snookerpoints": lambda: points("snookerpoints", ASH, EBONY, (0.62, 0.10, 0.03), 1.075, 1.235),
    "snookerpointsfriend": lambda: points("snookerpointsfriend", ASH, EBONY, (0.05, 0.30, 0.50), 1.075, 1.235),
    "cap": lambda: Mat("cap", (0.035, 0.036, 0.040), rough=0.2, grain=0.03, dirt=0.1),
    "bumper": lambda: Mat("bumper", (0.040, 0.041, 0.045), rough=0.75, grain=0.1, dirt=0.3),
    "accent": lambda: Mat("accent", (0.75, 0.20, 0.03), rough=0.25, dirt=0.1),
    "accentfriend": lambda: Mat("accentfriend", (0.10, 0.42, 0.62), rough=0.25, dirt=0.1),
}


# ---------- The bat ----------

WIDE, HIGH, HANDLE_END = 0.150, 0.158, 0.164  # TennisShapes
RUBBER_FROM, WOOD, FACE = -0.064, 0.0030, 0.0052


def blade_edge(count=72, inset=0.0, floor=None):
    """The outline of the blade (x, z), as TennisShapes.BladeEdge has it. floor: cut off below this height."""
    mid, out = 0.006, []
    for i in range(count):
        a = 2 * math.pi * i / count
        x, y = math.sin(a), math.cos(a)
        full, high = (2.12, HIGH / 2 - mid) if y >= 0 else (1.86, HIGH / 2 + mid)
        size = (abs(x) ** full + abs(y) ** full) ** (-1 / full)
        out.append(Vector((x * size * (WIDE / 2 - inset), mid + y * size * (high - inset))))
    if floor is None:
        return [tuple(p) for p in out]
    cut = []
    for i, a in enumerate(out):
        b = out[(i + 1) % count]
        if a.y >= floor:
            cut.append(tuple(a))
        if (a.y >= floor) != (b.y >= floor):
            cut.append(tuple(a.lerp(b, (floor - a.y) / (b.y - a.y))))
    return cut


def upright(obj, y=0.0):
    """A plate lying in x and y is put up: its outline into x and z, its top facing +y, its back at this y."""
    obj.data.transform(Matrix(((-1, 0, 0, 0), (0, 0, 1, y), (0, 1, 0, 0), (0, 0, 0, 1))))
    obj.data.update()
    return obj


def flat_text(name, words, size, m, font=SEMI):
    """Letters without a thickness, facing +z."""
    t = text(name, words, size, m, font=font)
    bm = bmesh.new()
    bm.from_mesh(t.data)
    for f in bm.faces:
        f.normal_update()
        if f.normal.z < 0:
            f.normal_flip()
    bm.to_mesh(t.data)
    bm.free()
    return t


def bat_blade(count=72):
    """The wood and the light tape around its edge."""
    body = upright(plate("blade", blade_edge(count, 0.0002), 2 * WOOD, mat("ply"), bevel=0.0005, segments=1), -WOOD)
    bm = bmesh.new()
    bm.from_mesh(body.data)
    bmesh.ops.bisect_plane(bm, geom=[*bm.verts, *bm.edges, *bm.faces], plane_co=(0, 0, RUBBER_FROM + 0.0065), plane_no=(0, 0, 1))
    bm.to_mesh(body.data)
    bm.free()
    grain(body, (0, 0, 1))
    weigh(body, 1.0)
    for p in body.data.polygons:  # Under the rubbers.
        if p.center.z > RUBBER_FROM + 0.0065 and abs(p.normal.y) > 0.9:
            body.data.attributes["texels"].data[p.index].value = 0.08
    # The tape goes around the edge and a little over both faces, so that a light line runs around the rubber from the front, too.
    edge, inner = [[(x * k, z * k) for x, z in blade_edge(count, inset)] for inset, k in ((0.0, 1.002), (0.0025, 1.0))]
    start = next(i for i in range(count) if edge[i][1] < RUBBER_FROM + 0.004 <= edge[(i + 1) % count][1])
    order = [(start + 1 + k) % count for k in range(sum(z >= RUBBER_FROM + 0.004 for _, z in edge))]
    out = []
    for name, profile in (("tape", [(inner, -0.0032), (edge, -0.0032), (edge, -0.0009)]), ("tapeline", [(edge, -0.0009), (edge, 0.0009)]),
                          ("tape", [(edge, 0.0009), (edge, 0.0032), (inner, 0.0032)])):
        n = len(profile)
        verts = [(ring[i][0], y, ring[i][1]) for i in order for ring, y in profile]
        band = from_mesh("tape", verts, [(n * k + j, n * k + n + j, n * k + n + j + 1, n * k + j + 1) for k in range(len(order) - 1) for j in range(n - 1)], mat(name), smooth=60)
        far, across = [0.0], [0.0]
        for a, b in zip(order, order[1:]):
            far.append(far[-1] + math.dist(edge[a], edge[b]))
        for (a, y), (b, z) in zip(profile, profile[1:]):
            across.append(across[-1] + math.hypot(math.dist(a[0], b[0]), z - y))
        flat = band.data.uv_layers.new(name="round")  # Rolled out: as a ring it would take a whole blade's room in the picture.
        for p in band.data.polygons:
            piece = p.index // (n - 1) // 16
            for i in p.loop_indices:
                k, j = divmod(band.data.loops[i].vertex_index, n)
                flat.uv[i].vector = (far[k] + piece, across[j])
        numbers(band, "unrolled", [1] * len(band.data.polygons))
        if sum(p.normal.x * p.center.x + p.normal.z * p.center.z for p in band.data.polygons) < 0:
            band.data.flip_normals()
        out.append(weigh(band, 1.4))
    return [body] + out


def hanging_blade(count=28):
    """The blade of a bat on a wall: only what looks out from under the rubbers, and the tape in one piece without its thin line."""
    edge, inner = blade_edge(count, 0.0002), blade_edge(count, 0.0025)
    low, neck = RUBBER_FROM + 0.004, []
    for a, b in zip(edge, edge[1:] + edge[:1]):
        if a[1] < low:
            neck.append(a)
        if (a[1] < low) != (b[1] < low):
            neck.append((a[0] + (b[0] - a[0]) * (low - a[1]) / (b[1] - a[1]), low))
    body = upright(plate("blade", neck, 2 * WOOD, mat("ply")), -WOOD)
    drop_faces(body, lambda f: f.normal.z > 0.9)
    grain(body, (0, 0, 1))
    start = next(i for i in range(count) if edge[i][1] < low <= edge[(i + 1) % count][1])
    order = [(start + 1 + k) % count for k in range(sum(z >= low for _, z in edge))]
    rows = [(inner, -0.0032), (edge, -0.0032), (edge, 0.0032), (inner, 0.0032)]
    verts = [(ring[i][0], y, ring[i][1]) for i in order for ring, y in rows]
    tape = from_mesh("tape", verts, [(4 * k + j, 4 * k + 4 + j, 4 * k + 5 + j, 4 * k + j + 1) for k in range(len(order) - 1) for j in range(3)], mat("tape"), smooth=60)
    if sum(p.normal.x * p.center.x + p.normal.z * p.center.z for p in tape.data.polygons) < 0:
        tape.data.flip_normals()
    return [weigh(body, 1.0), weigh(tape, 0.35)]


def hanging_rubber(m, count=28):
    """A rubber of that bat, on the +y side: the sheet and its edge."""
    o = upright(plate("sheet", blade_edge(count, 0.0017, RUBBER_FROM), FACE - WOOD, m), WOOD)
    return weigh(drop_faces(o, lambda f: f.normal.y < -0.9), 0.6)


def bat_rubber(m, sponge, count=72, soft=0.0012, top=FACE):
    """One plain rubber on the +y side: the sponge, so thick, and the sheet on it."""
    a = upright(plate("sponge", blade_edge(count, 0.0020, RUBBER_FROM), soft + 0.0001, sponge), WOOD)
    b = upright(plate("sheet", blade_edge(count, 0.0017, RUBBER_FROM), top - WOOD - soft, m, bevel=0.0003 if top == FACE else 0.0001, segments=1), WOOD + soft)
    drop_faces(a, lambda f: abs(f.normal.y) > 0.9)
    drop_faces(b, lambda f: f.normal.y < -0.9)
    return [weigh(a, 0.5), weigh(b, 1.0)]


def bat_handle(stripe, around=5, rings=10):
    """The handle: two shaped halves of several woods on the tongue of the blade, a stripe, and a small lens. Gives the wood
    and the stripe apart."""
    shares = [1.0, 0.99, 0.955, 0.88, 0.72, 0.50, 0.30] if around >= 5 else [1.0, 0.97, 0.80, 0.30]
    half = [(f, (1 - f ** 3) ** (1 / 3)) for f in shares] + [(0.0, 1.0)]
    ring = half + [(-f, h) for f, h in reversed(half[:-1])]
    ring = ring + [(f, -h) for f, h in reversed(ring[1:-1])]
    top = -0.062
    # From the blade down: share of the length, half as wide, half as deep.
    shape = [(0.0, 0.0126, 0.0032), (0.006, 0.0136, 0.0060), (0.025, 0.0143, 0.0088), (0.06, 0.0144, 0.0104), (0.16, 0.0141, 0.0112),
             (0.40, 0.0140, 0.0115), (0.62, 0.0146, 0.0116), (0.82, 0.0160, 0.0118), (0.94, 0.0169, 0.0119), (0.978, 0.0169, 0.0118), (0.994, 0.0162, 0.0111), (1.0, 0.0148, 0.0098)]
    if rings < 10:
        shape = [shape[k] for k in (0, 2, 4, 6, 8, 11)]
    n = len(ring)
    verts = [(f * w, h * d, top + (-HANDLE_END - top) * s) for s, w, d in shape for f, h in ring]
    wood_faces, dark_faces, tongue, bands = [], [], [], []
    for r in range(len(shape) - 1):
        for i in range(n):
            j = (i + 1) % n
            face = (r * n + i, r * n + j, (r + 1) * n + j, (r + 1) * n + i)
            f = abs(ring[i][0] + ring[j][0]) / 2
            (bands if f < 0.30 else wood_faces if f < 0.72 else tongue if f > 0.985 else dark_faces).append(face)
    cap = [tuple((len(shape) - 1) * n + i for i in range(n))]
    out = []
    for name, faces, m in (("c", cap, "handle"), ("w", wood_faces, "handle"), ("d", dark_faces, "handledark"), ("t", tongue, "ply")):
        out.append(from_mesh("handle" + name, verts, faces, mat(m), smooth=50))
    band = from_mesh("stripe", verts, bands, stripe, smooth=50)
    for o in out + [band]:
        bm = bmesh.new()
        bm.from_mesh(o.data)
        bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
        for f in bm.faces:  # Outwards from the middle of the handle. At the neck some look nearly up, and the end looks down.
            f.normal_update()
            mid = f.calc_center_median()
            if f.normal.dot(Vector((mid.x, mid.y, 0)) if abs(f.normal.z) < 0.9 else Vector((0, 0, mid.z - top + 0.05))) < 0:
                f.normal_flip()
        bm.to_mesh(o.data)
        bm.free()
        grain(o, (0, 0, 1))
        weigh(o, 1.3)
    smooth_over(out[1:] + [band])
    if around >= 5:
        for side in (1, -1):
            lens = lathe("lens", [(0.0, 0.0010), (0.0040, 0.0009), (0.0052, 0.0006), (0.0054, 0.0)], mat("lens"), sides=24, axis="y", at=(0, 0.0117, -0.1490))
            if side < 0:
                lens.data.transform(Matrix.Rotation(math.pi, 4, "Z"))
                lens.location = (0, -0.0117, -0.1490)
            out.append(weigh(lens, 1.3))
    return out, band


# ---------- The cues ----------

def turned(name, parts, sides, weight=1.0, longest=0.24, stretch=1.0):
    """A long round thing along +y made of parts: [(material, [(radius, y)...], how closely it is looked at)...]. Long ones are cut,
    so that they fit into a picture. The cuts can't be seen."""
    pieces = []
    for m, profile, close in parts:
        rows = [profile[0]]
        for a, b in zip(profile, profile[1:]):
            steps = max(1, math.ceil((b[1] - a[1]) / longest))
            rows += [(a[0] + (b[0] - a[0]) * k / steps, a[1] + (b[1] - a[1]) * k / steps) for k in range(1, steps + 1)]
        runs, run = [], [rows[0]]
        for a, b in zip(rows, rows[1:]):
            if b[1] - run[0][1] > longest * 1.001 and len(run) > 1:
                runs.append(run)
                run = [a]
            run.append(b)
        runs.append(run)
        for run in runs:
            pieces.append(ring_mesh(name, run, m, sides, close * weight))
    return fuse(name, pieces)


FIGURED = {"rose", "bluewood", "maple", "ash"}  # In these woods one would see twice the same. Of two halves only one is ever in sight.


def ring_mesh(name, rows, m, sides, close):
    """One round part. Only a sector of it is painted, and that as if it were cut open and rolled out flat.
    The corners go round so that the faces look away from the axis: the game draws nothing of a face from behind."""
    verts, faces, uvs, flat = [], [], [], []
    mean = max(sum(r for r, _ in rows) / len(rows), 0.004)
    along = [0.0]
    for a, b in zip(rows, rows[1:]):
        along.append(along[-1] + math.dist(a, b))
    sectors = 2 if m.name in FIGURED else 4
    assert sides % 4 == 0
    for r, y in rows:
        verts += [(r * math.sin(2 * math.pi * k / sides), y, r * math.cos(2 * math.pi * k / sides)) for k in range(sides)]
    for k in range(sides):  # Sector after sector.
        for i in range(len(rows) - 1):
            j = (k + 1) % sides
            corners = ((i, k, k), (i, j, k + 1), (i + 1, j, k + 1), (i + 1, k, k))
            if rows[i][0] < 1e-6:
                corners = (corners[0], corners[2], corners[3])
            elif rows[i + 1][0] < 1e-6:
                corners = corners[:3]
            faces.append([row * sides + at for row, at, _ in corners])
            # From outside the angle runs against the picture's height. The minus keeps the picture from being a mirrored one.
            uvs += [(rows[row][1], -2 * math.pi * mean * around / sides) for row, _, around in corners]
            flat += [(along[row], -2 * math.pi * mean * around / sides) for row, _, around in corners]
    me = bpy.data.meshes.new(name)
    me.from_pydata(verts, [], faces)
    for layer_, spots in (("grain", uvs), ("round", flat)):
        held = me.uv_layers.new(name=layer_)
        for i, uv in enumerate(spots):
            held.uv[i].vector = uv
    me.materials.append(m.material)
    o = link(bpy.data.objects.new(name, me))
    count = len(faces) // sectors
    key = (m.name, tuple((round(r, 7), round(y, 7)) for r, y in rows), sides, round(close, 4))
    is_copy = key in SHARED
    number, _ = SHARED.setdefault(key, (len(SHARED) + 1, count))
    numbers(o, "share", [number] * len(faces))
    numbers(o, "copy", [int(is_copy or f >= count) for f in range(len(faces))])
    numbers(o, "unrolled", [1] * len(faces))
    bm = bmesh.new()
    bm.from_mesh(me)
    for v in [v for v in bm.verts if abs(v.co.x) + abs(v.co.z) < 1e-7]:
        v.co.x = v.co.z = 0.0
    ends = [v for v in bm.verts if v.co.x == 0.0 and v.co.z == 0.0]
    bmesh.ops.remove_doubles(bm, verts=ends, dist=1e-6)
    bm.to_mesh(me)
    bm.free()
    shade(o, 35)
    return weigh(o, close)


POOL_LONG, SNOOKER_LONG = 1.4732, 1.4478


def pool_radius(y):
    """The taper of the pool cue (tables.json)."""
    rows = [(0, 0.0065), (0.33, 0.0065), (0.7366, 0.0107), (POOL_LONG, 0.0158)]
    for (a, ra), (b, rb) in zip(rows, rows[1:]):
        if y <= b:
            return ra + (rb - ra) * (y - a) / (b - a)
    return rows[-1][1]


def snooker_radius(y):
    return 0.00475 + (0.0145 - 0.00475) * y / SNOOKER_LONG


def tapered(radius, a, b, extra=0.0, marks=()):
    return [(radius(y) + extra, y) for y in sorted({a, b, *[m for m in marks if a < m < b]})]


def ringed(radius, a, b, proud=0.0003, round_off=0.0005, shut=0):
    """A ring that stands out a little, with its edges broken. shut: closed at its end (1) or its start (-1), where a gap follows."""
    out = [(radius(a) - 0.0001, a), (radius(a) + proud, a + round_off), (radius(b) + proud, b - round_off), (radius(b) - 0.0001, b)]
    return out + [(radius(b) - 0.004, b)] if shut > 0 else [(radius(a) - 0.004, a)] + out if shut < 0 else out


def meeting(parts):
    """The parts of a turned thing, each of which begins as thick as the one before it ends. Or one looks into the thicker one there."""
    parts = [(m, list(profile), close) for m, profile, close in parts]
    for (_, a, _), (_, b, _) in zip(parts, parts[1:]):
        r = max(a[-1][0], b[0][0])
        a[-1], b[0] = (r, a[-1][1]), (r, b[0][1])
    return parts


def dome(radius, ball, count=6):
    """The rounded front of a tip, from its middle to its edge."""
    out = []
    for k in range(count + 1):
        r = radius * k / count
        out.append((r, ball - math.sqrt(ball * ball - r * r)))
    return out


def pool_cue(name, friend=False, sides=40, half=None):
    """Maple shaft, steel joint, spliced forearm, wound grip, rubber bumper. half: only its "shaft" or its "butt"."""
    end, r = "friend" if friend else "", pool_radius
    inlay, body, accent, thread = mat("poolpoints" + end), mat("bluewood" if friend else "rose"), mat("accent" + end), mat("linen" + end)
    tip = dome(0.0064, 0.0106)
    parts = [
        (mat("leather"), tip + [(0.0065, tip[-1][1] + 0.0004), (0.0065, 0.0060)], 1.6),
        (mat("ivory"), [(0.0065, 0.0060), (0.0065, 0.0310)], 1.2),
        (mat("pad"), [(0.0065, 0.0310), (0.0065, 0.0322)], 1.0),
        (mat("maple"), tapered(r, 0.0322, 0.7120, 0.0, (0.33,)), 0.8),
        (mat("pad"), ringed(r, 0.7120, 0.7160), 1.2),
        (mat("steel"), ringed(r, 0.7160, 0.7363, shut=1), 1.2),
        (mat("steel"), ringed(r, 0.7369, 0.7520, shut=-1), 1.2),
        (accent, ringed(r, 0.7520, 0.7550), 1.4),
        (mat("cap"), ringed(r, 0.7550, 0.7600), 1.2),
        (inlay, tapered(r, 0.7600, 1.0440), 1.3),
        (mat("steel"), ringed(r, 1.0440, 1.0465), 1.4),
        (accent, ringed(r, 1.0465, 1.0500), 1.4),
        (mat("steel"), ringed(r, 1.0500, 1.0525), 1.4),
        (thread, [(r(1.0525) - 0.0002, 1.0525), (r(1.0535) + 0.0005, 1.0540)] + tapered(r, 1.0545, 1.3515, 0.0006) + [(r(1.3520) + 0.0005, 1.3520), (r(1.3535) - 0.0002, 1.3535)], 1.5),
        (mat("steel"), ringed(r, 1.3535, 1.3560), 1.4),
        (accent, ringed(r, 1.3560, 1.3595), 1.4),
        (mat("steel"), ringed(r, 1.3595, 1.3620), 1.4),
        (body, tapered(r, 1.3620, 1.4180), 1.5),
        (accent, ringed(r, 1.4180, 1.4210), 1.4),
        (mat("cap"), [(r(1.421), 1.4210), (r(1.445), 1.4500), (0.0154, 1.4545), (0.0143, 1.4575), (0.0126, 1.4585)], 1.3),
        (mat("bumper"), [(0.0126, 1.4585), (0.0130, 1.4600), (0.0128, 1.4680), (0.0118, 1.4715), (0.0095, 1.4732), (0.0050, 1.4732), (0.0045, 1.4690), (0.0, 1.4690)], 1.3),
    ]
    return turned(name, halved(parts, half, 0.7366), sides)


def hanging_cue(name, friend=False, sides=16):
    """The same cue on a wall: without the thin rings, and no edges broken."""
    end, r = "friend" if friend else "", pool_radius
    accent = mat("accent" + end)
    return turned(name, meeting([
        (mat("leather"), [(0.0, 0.0), (0.0052, 0.0016), (0.0065, 0.0026), (0.0065, 0.0060)], 1.6),
        (mat("ivory"), [(0.0065, 0.0060), (0.0065, 0.0322)], 1.2),
        (mat("maple"), tapered(r, 0.0322, 0.7160, 0.0, (0.33,)), 0.8),
        (mat("steel"), tapered(r, 0.7160, 0.7600, 0.0002), 1.2),
        (mat("poolpoints" + end), tapered(r, 0.7600, 1.0465), 1.3),
        (accent, tapered(r, 1.0465, 1.0525, 0.0003), 1.4),
        (mat("linen" + end), tapered(r, 1.0525, 1.3535, 0.0005), 1.3),
        (accent, tapered(r, 1.3535, 1.3620, 0.0003), 1.4),
        (mat("bluewood" if friend else "rose"), tapered(r, 1.3620, 1.4180), 1.5),
        (accent, tapered(r, 1.4180, 1.4210, 0.0003), 1.4),
        (mat("cap"), [(r(1.421), 1.4210), (r(1.445), 1.4500), (0.0135, 1.4580)], 1.3),
        (mat("bumper"), [(0.0130, 1.4580), (0.0128, 1.4680), (0.0095, 1.4732), (0.0, 1.4732)], 1.3),
    ]), sides, longest=0.40)


def halved(parts, half, joint):
    return [p for p in parts if half is None or (p[1][0][1] < joint) == (half == "shaft")]


def snooker_cue(name, friend=False, sides=40, half=None):
    """Ash to the joint near the hand, brass ferrule, ebony butt with four points, a brass plate at its end."""
    end, r = "friend" if friend else "", snooker_radius
    tip = dome(0.0046, 0.0075)
    parts = [
        (mat("leather"), tip + [(0.00475, tip[-1][1] + 0.0003), (0.00478, 0.0050)], 1.8),
        (mat("brass"), [(0.00478, 0.0050), (0.00482, 0.0150)], 1.6),
        (mat("ash"), tapered(r, 0.0150, 1.0290), 0.8),
        (mat("brass"), ringed(r, 1.0290, 1.0411, 0.0002, shut=1), 1.3),
        (mat("brass"), ringed(r, 1.0417, 1.0520, 0.0002, shut=-1), 1.3),
        (mat("snookerpoints" + end), tapered(r, 1.0520, 1.4400), 1.5),
        (mat("brass"), [(r(1.44), 1.4400), (0.0145, 1.4442), (0.0138, 1.4462), (0.0122, 1.4474), (0.0, 1.4478)], 1.4),
    ]
    made = turned(name, halved(parts, half, 1.0414), sides)
    for v in made.data.vertices:  # The flat side at the thick end, by which you feel how you hold it.
        deep = 0.0022 * min(max((v.co.y - 1.340) / 0.030, 0.0), 1.0)
        v.co.z = min(v.co.z, snooker_radius(v.co.y) - deep)
    made.data.update()
    return made


def balls_outline(centres, offset, segments=6):
    """The rounded outline around balls whose outer ones stand at centres (counter-clockwise), offset away from them."""
    out, n = [], len(centres)
    for i in range(n):
        p, a, b = Vector(centres[i]), Vector(centres[i - 1]), Vector(centres[(i + 1) % n])
        u, v = (p - a).normalized(), (b - p).normalized()
        a0, a1 = math.atan2(-u.x, u.y), math.atan2(-v.x, v.y)
        turn = (a1 - a0) % (2 * math.pi)
        out += [(p.x + offset * math.cos(a0 + turn * k / segments), p.y + offset * math.sin(a0 + turn * k / segments)) for k in range(segments + 1)]
    return out


def frame(name, centres, m, inner=0.0286, wall=0.012, high=0.0354, segments=6, around=None):
    """A triangle or diamond that lies around the balls: a round-edged bar along their outline. It stands on z = 0."""
    path = [Vector((x, y, high / 2)) for x, y in balls_outline(centres, inner + wall / 2, segments)]
    clean = [p for i, p in enumerate(path) if (p - path[i - 1]).length > 1e-5]
    bar = round_profile([(-wall / 2, -high / 2), (wall / 2, -high / 2), (wall / 2, high / 2), (-wall / 2, high / 2)], 0.0045, around or 3)
    return sweep(name, clean, bar, m, closed=True, up=(0, 0, 1), smooth=50)


BALL = 0.05715
ROW = BALL * math.sqrt(3) / 2


def triangle(name, m, segments=6, around=None):
    """The first ball stands at the origin, the others behind it in +y."""
    return frame(name, [(0, 0), (2 * BALL, 4 * ROW), (-2 * BALL, 4 * ROW)], m, segments=segments, around=around)


def diamond(name, m, segments=6):
    return frame(name, [(0, 0), (BALL, 2 * ROW), (0, 4 * ROW), (-BALL, 2 * ROW)], m, segments=segments)
