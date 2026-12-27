"""For the games room: things whose light is worked out in Blender.

Large things (walls, floor, tables) carry pictures that repeat ("tiles", crisp from near) and over them, with a second set
of coordinates, one soft picture of the light that falls on them. What moves (balls, cues, bats) is baked as usual with
hbkit.finish and gets its light from sky(): what a shiny thing mirrors, and how much light comes from which side.

A script: reset(), materials with tiled(), shapes, then
    map_tiles(objs); unwrap_light(objs, size); lamps on; paint_light(objs, folder, "room-pool", ...); write_looks(folder); export(...)
Objects with ["light"] = "room-*" take that picture; the star stands for the name of the room's light in the game.
"""
import json, math, os

import bpy, bmesh
import numpy as np
from mathutils import Matrix, Vector

import hbkit
from hbkit import Mat, activate, find_texture, simple_faces

TILES, LOOKS = {}, {}


def tiled(name, source, metres, grain="u", mirrors=0.04, rim=0.2, sharpest=7.0, shine=1.0, tint=None, kind=0, bumps=1.0, hollows=0.6, **how):
    """A material made of a free texture that repeats every so many metres. how: see tile() in pack.py (size, tint, bright, rough...).

    grain: along which axis of the picture the wood runs ("u" or "v"). mirrors 0.25 with rim 0.55 is lacquer; metal has its own colour."""
    how = dict(how)
    how["from"], how["bumps"] = source, bumps
    if tint is not None:
        how["tint"] = list(tint)
    TILES[name] = how
    LOOKS[name] = {"kind": kind, "set": name, "mirrors": mirrors, "rim": rim, "sharpest": sharpest, "shine": shine, "hollows": hollows, "quality_data": 93}
    m = Mat(name, texture=source, uv=True, scale=how.get("crop", 1.0), rough=0.5, bump=0.5 * bumps, dirt=0, grain=0)
    as_packed(m, source, how)
    m.metres, m.grain = metres, grain
    return m


def as_packed(m, source, how):
    """Gives the material in Blender the colour that pack.py will make of it, so that previews and bounced light are right."""
    path = find_texture(source)["color"]
    image = bpy.data.images.load(path, check_existing=False)
    image.scale(64, 64)
    px = np.empty(64 * 64 * 4, np.float32)
    image.pixels.foreach_get(px)
    bpy.data.images.remove(image)
    px = px.reshape(-1, 4)[:, :3]
    mean = np.where(px <= 0.04045, px / 12.92, ((px + 0.055) / 1.055) ** 2.4).mean()
    base = m.base
    if how.get("grey"):
        grey = m.node("ShaderNodeRGBToBW")
        m.t.links.new(base, grey.inputs[0])
        base = m.mix(base, grey.outputs[0], float(how["grey"]))
    share = how["bright"] / max(1e-4, mean) if how.get("bright") else 1.0
    times = m.node("ShaderNodeVectorMath")
    times.operation = "MULTIPLY"
    times.inputs[1].default_value = [share * t for t in how.get("tint", (1, 1, 1))]
    m.t.links.new(base, times.inputs[0])
    m.set_base(times.outputs[0])
    if isinstance(how.get("rough"), list):
        m.t.links.new(m.ramp(m.rough, 0.2, 0.8), m.bsdf.inputs["Roughness"])
        low, high = how["rough"]
        m.rough = m.blend(low, high, m.ramp(m.rough, 0.2, 0.8))
        m.t.links.new(m.rough, m.bsdf.inputs["Roughness"])


def plain(name, color, metal=0.0, rough=0.5, mirrors=0.04, rim=0.2, sharpest=7.0, glow=None, shine=1.0):
    """One colour without any picture of its own. In the game it is a picture of 4 x 4 pixels."""
    m = Mat(name, color, metal=metal, rough=rough, dirt=0, grain=0, glow=glow)
    m.metres, m.grain = 1.0, "u"
    m.flat_look = (color, metal, rough, glow)
    LOOKS[name] = {"kind": 0, "set": name, "mirrors": mirrors, "rim": rim, "sharpest": sharpest, "shine": shine, "hollows": 0, "shrink_data": 1, "shrink_glow": 1, "flat": True}
    return m


def map_tiles(objs):
    """Coordinates of the repeating pictures, taken from the place of each face, so that they run on over neighbouring parts.

    An object's ["grain"] ("x", "y" or "z") says which of its own axes the wood runs along; otherwise it is the longest one.
    More than one letter: one for each of its materials."""
    for o in objs:
        me = o.data
        layer = me.uv_layers.get("tile") or me.uv_layers.new(name="tile")
        size = np.array(o.dimensions)
        ways = [{"x": 0, "y": 1, "z": 2}[c] for c in o.get("grain", "")] or [int(size.argmax())]
        shift = np.array(o.get("shift", (0.0, 0.0)))
        w = o.matrix_world
        scale = np.array(w.to_scale())
        for p in me.polygons:
            m = me.materials[p.material_index] if me.materials else None
            how = hbkit.ALL.get(m.name) if m else None
            metres, grain = getattr(how, "metres", 1.0), getattr(how, "grain", "u")
            n = np.abs(np.array(p.normal))
            flat = int(n.argmax())
            axes = [a for a in (0, 1, 2) if a != flat]
            along = ways[min(p.material_index, len(ways) - 1)]
            if along in axes and axes[0] != along:
                axes.reverse()
            for k in p.loop_indices:
                c = np.array(me.vertices[me.loops[k].vertex_index].co) * scale
                a, b = c[axes[0]] / metres + shift[0], c[axes[1]] / metres + shift[1]
                layer.uv[k].vector = (a, b) if grain == "u" else (b, a)
        me.uv_layers.active = layer


def strip(obj, rows, across):
    """For a shape made by sweep(): lays its light out as one straight strip instead of a bent one, which would waste much room.

    rows: points of the path, across: points of the outline."""
    me = obj.data
    layer = me.uv_layers.get("strip") or me.uv_layers.new(name="strip")
    co = np.array([v.co for v in me.vertices]).reshape(rows, across, 3)
    along = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(co.mean(1), axis=0), axis=1))])
    ring = np.concatenate([co[0], co[0][:1]])
    side = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(ring, axis=0), axis=1))])
    for p in me.polygons:
        at = [me.loops[k].vertex_index for k in p.loop_indices]
        ks = [a % across for a in at]
        if len(at) > 4 or len({a // across for a in at}) != 2:
            continue  # An end.
        turn = max(ks) == across - 1 and min(ks) == 0 and across > 2
        for loop, a, k in zip(p.loop_indices, at, ks):
            layer.uv[loop].vector = (1 + along[a // across], 1 + side[across if turn and k == 0 else k])
    return obj


def drop_hidden(objs, way, limit=0.95):
    """Takes away the faces that look into a wall: nobody sees them, and they would need room in the picture of light."""
    way = Vector(way)
    for o in objs:
        turn = o.matrix_world.to_3x3().inverted().transposed()
        bm = bmesh.new()
        bm.from_mesh(o.data)
        gone = [f for f in bm.faces if (turn @ f.normal).normalized().dot(way) > limit]
        if len(gone) < len(bm.faces):
            bmesh.ops.delete(bm, geom=gone, context="FACES")
        bm.to_mesh(o.data)
        bm.free()


def unwrap_light(objs, size, margin=3, angle=66, layer="light", turns="ANY"):
    """Every face gets its own place in the picture of light. An object's ["lit"] says how finely it is seen (1 as usual).

    turns: "CARDINAL" keeps long strips straight, so that a sharp edge of light along them gets no steps."""
    for o in objs:
        simple_faces(o)
    activate(*objs)
    for o in objs:
        me = o.data
        if layer in me.uv_layers:
            me.uv_layers.remove(me.uv_layers[layer])
        me.uv_layers.active = me.uv_layers.new(name=layer)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=0.0, area_weight=0.0, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objs:
        if "strip" in o.data.uv_layers:
            straight, uv = (np.empty(len(o.data.loops) * 2, np.float32) for _ in range(2))
            o.data.uv_layers["strip"].uv.foreach_get("vector", straight)
            o.data.uv_layers[layer].uv.foreach_get("vector", uv)
            uv = np.where(np.repeat(straight.reshape(-1, 2)[:, 0] > 0.5, 2), straight, uv)
            o.data.uv_layers[layer].uv.foreach_set("vector", uv)
            o.data.uv_layers.remove(o.data.uv_layers["strip"])
    activate(*objs)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objs:
        k = float(o.get("lit", 1.0))
        if k != 1.0:
            uv = np.empty(len(o.data.loops) * 2, np.float32)
            o.data.uv_layers[layer].uv.foreach_get("vector", uv)
            o.data.uv_layers[layer].uv.foreach_set("vector", uv * k)
    activate(*objs)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, rotate_method=turns, scale=True, margin_method="FRACTION", margin=margin / size, shape_method="AABB" if hbkit.QUICK else "CONCAVE")
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objs:
        if "tile" in o.data.uv_layers:
            o.data.uv_layers.active = o.data.uv_layers["tile"]


def paint_light(objs, folder, name, size, white=1.0, tint=(1, 1, 1), samples=512, open_distance=0.35, layer="light", curve=1.0, raw=False, grow=0):
    """Works out the light that falls on the objects from everything that shines in the scene now, and writes <name>_light.

    white: how bright a white sheet of paper may get before the picture is full (what the camera would show as 1).
    tint: the colour of the lamps; the picture itself has no colour, the game gives it back (sky(tint=...)).
    curve: below 1 it lifts the dark parts, as an eye does that is used to a dim room.
    grow: so many pixels every island grows beyond its edge. Blender's own way (0) lets a dark island run over the outermost pixels of a bright one
    beside it, which shows as dark dashes along sharp edges. The rest of the gaps is filled with soft colours, which makes the file smaller.
    The second number is how open a place is: what lies deep in a corner mirrors nothing."""
    scene = bpy.context.scene
    size = size // 4 if hbkit.QUICK else size
    mats = {s.material for o in objs for s in o.material_slots if s.material}
    done = []
    for how, count in (("DIFFUSE", samples if not hbkit.QUICK else 64), ("AO", samples // 2 if not hbkit.QUICK else 32)):
        image = bpy.data.images.new(f"{name}_{how}", size, size, alpha=False, float_buffer=True, is_data=True)
        nodes = []
        for m in mats:
            node = m.node_tree.nodes.new("ShaderNodeTexImage")
            uv = m.node_tree.nodes.new("ShaderNodeUVMap")
            node.image, uv.uv_map = image, layer
            m.node_tree.links.new(uv.outputs[0], node.inputs["Vector"])
            m.node_tree.nodes.active = node
            nodes.append((m, node, uv))
        scene.cycles.samples = count
        scene.cycles.use_denoising = False
        scene.render.bake.margin, scene.render.bake.margin_type = 0 if grow else max(3, size // 170), "EXTEND"
        if how == "AO":
            (scene.world or _world()).light_settings.distance = open_distance
        activate(*objs)
        more = {"pass_filter": {"DIRECT", "INDIRECT"}} if how == "DIFFUSE" else {}
        bpy.ops.object.bake(type=how, use_clear=True, uv_layer=layer, **more)
        for m, node, uv in nodes:
            m.node_tree.nodes.remove(node)
            m.node_tree.nodes.remove(uv)
        px = np.empty(size * size * 4, np.float32)
        image.pixels.foreach_get(px)
        done.append(px.reshape(size, size, 4)[..., :3])
        bpy.data.images.remove(image)
    if grow:
        done = grown(done, grow)
    falls = (done[0] / np.array(tint, np.float32)).mean(2) / white
    if raw:
        return falls
    falls = quiet(falls)
    if curve != 1.0:
        falls = np.maximum(falls, 0) ** curve
    print(f"HB light {name}: brightest {np.percentile(falls, 99.5):.2f}, middle {np.median(falls[falls > 0]):.3f}, full {100 * (falls > 1).mean():.1f} %")
    a = np.stack([np.clip(falls, 0, 1), np.clip(done[1].mean(2), 0, 1)], axis=2)
    np.save(os.path.join(folder, name + "_light.npy"), (a * 65535 + 0.5).astype(np.uint16))
    return a


def grown(pictures, rings):
    """Lets the islands of some pictures with one layout grow evenly by so many pixels, then fills what is left between them."""
    used = np.max([p.max(2) for p in pictures], axis=0)[..., None] > 0
    for _ in range(rings):
        shifts = [(y, x) for y in (-1, 0, 1) for x in (-1, 0, 1) if y or x]
        beside = [np.roll(used, s, (0, 1)) for s in shifts]
        count = np.sum(beside, axis=0)
        pictures = [np.where(used | (count == 0), p, sum(np.roll(p, s, (0, 1)) * b for s, b in zip(shifts, beside)) / np.maximum(count, 1)) for p in pictures]
        used = used | (count > 0)
    return [hbkit.filled(p, used.astype(np.float32)) for p in pictures]


def quiet(a, turns=2, share=0.06):
    """Takes the last grain out of a picture of light without blurring edges: each pixel moves to the middle of its like neighbours.

    share: how far apart like neighbours may be, as a part of their brightness."""
    for _ in range(turns):
        near = [np.roll(np.roll(a, y, 0), x, 1) for y in (-1, 0, 1) for x in (-1, 0, 1)]
        limit = share * a + 0.002
        total, weight = np.zeros_like(a), np.zeros_like(a)
        for n in near:
            w = np.exp(-((n - a) / limit) ** 2)
            total += n * w
            weight += w
        a = total / weight
    return a


def probe(at, tint=(1, 1, 1), samples=256, normal="up"):
    """How bright a white sheet of paper is at a place: the measure for white= in paint_light."""
    sheet = hbkit.from_mesh("Probe", [(-.05, -.05, 0), (.05, -.05, 0), (.05, .05, 0), (-.05, .05, 0)], [(0, 1, 2, 3)], Mat("probe", (0.8, 0.8, 0.8), dirt=0, grain=0), at=at)
    layer = sheet.data.uv_layers.new(name="light")
    for k, uv in enumerate(((0, 0), (1, 0), (1, 1), (0, 1))):
        layer.uv[k].vector = uv
    made = paint_light([sheet], os.environ.get("TEMP", "."), "_probe", 64, samples=samples, tint=tint, raw=True)
    bpy.data.objects.remove(sheet)
    return float(np.median(made))


def melt(name, objs, parent):
    """Many parts to one, with their coordinates: fewer things to draw. After map_tiles."""
    activate(*objs)
    bpy.ops.object.parent_clear(type="CLEAR_KEEP_TRANSFORM")
    for o in objs:
        if o.data.users > 1:
            o.data = o.data.copy()
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    bpy.ops.object.join()
    made = bpy.context.view_layer.objects.active
    made.name = made.data.name = name
    made.parent = parent
    return made


def _world():
    bpy.context.scene.world = bpy.data.worlds.new("w")
    return bpy.context.scene.world


def shade_picture(plane, folder, name, size, what, lamps_on, samples=512):
    """The shadow that something leaves on what is there already: a sheet just over the floor, unwrapped 0 to 1 in "bake".

    what: the things that leave the shadow. Writes <name>_base: 0 no shadow, 1 black. The look is of kind 4."""
    import itertools
    taken = []
    for hidden in (True, False):
        for o in what:
            o.hide_render = hidden
        taken.append(paint_light([plane], folder, "_shade", size, samples=samples, layer="bake")[..., 0] + 1e-4)
    share = np.clip(1 - taken[1] / taken[0], 0, 1)
    edge = np.minimum.reduce([np.arange(share.shape[1])[None, :].repeat(share.shape[0], 0), np.arange(share.shape[0])[:, None].repeat(share.shape[1], 1),
                              np.arange(share.shape[1])[::-1][None, :].repeat(share.shape[0], 0), np.arange(share.shape[0])[::-1][:, None].repeat(share.shape[1], 1)])
    share = share * np.clip(edge / (0.06 * share.shape[0]), 0, 1)
    os.remove(os.path.join(folder, "_shade_light.npy"))
    # The picture is read as a screen shows it, but how much it covers is taken as it stands: so write what comes out as that number.
    a = np.where(share <= 0.04045, share / 12.92, ((share + 0.055) / 1.055) ** 2.4)
    np.save(os.path.join(folder, name + "_base.npy"), (np.clip(a, 0, 1)[..., None].repeat(3, 2) * 65535 + 0.5).astype(np.uint16))
    LOOKS[name] = {"kind": 4, "set": name}


def look(folder, views, size=(1100, 760), name="look", lens=20, samples=64, exposure=0.0):
    """Pictures of the scene in the light that is in it, without any other. views: {word: (from, to)}."""
    scene = bpy.context.scene
    if scene.world is None:
        _world()
    cam = hbkit.link(bpy.data.objects.new("look", bpy.data.cameras.new("look")))
    cam.data.lens, cam.data.clip_start = lens, 0.01
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y, scene.render.resolution_percentage = *size, 100
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_depth = "8"
    scene.cycles.samples, scene.cycles.use_denoising = samples, True
    old, scene.view_settings.exposure = scene.view_settings.exposure, exposure
    for word, (at, to) in views.items():
        hbkit.look_at(cam, at, to)
        scene.render.filepath = os.path.join(folder, f"{name}-{word}.png")
        bpy.ops.render.render(write_still=True)
    scene.view_settings.exposure = old
    bpy.data.objects.remove(cam)


def write_looks(folder, more=None):
    """tiles.json and looks.json for pack.py, and the small pictures of the plain colours."""
    os.makedirs(folder, exist_ok=True)
    for name, m in list(hbkit.ALL.items()):
        if hasattr(m, "flat_look"):
            color, metal, rough, glow = m.flat_look
            for kind, v in (("base", color), ("metal", [metal] * 3), ("rough", [rough] * 3)) + ((("glow", glow),) if glow else ()):
                np.save(os.path.join(folder, f"{name}_{kind}.npy"), (np.clip(np.tile(np.array(v, np.float32), (4, 4, 1)), 0, 1) * 65535 + 0.5).astype(np.uint16))
    looks = dict(LOOKS)
    looks.update(more or {})
    json.dump(looks, open(os.path.join(folder, "looks.json"), "w"), indent=1)
    json.dump(TILES, open(os.path.join(folder, "tiles.json"), "w"), indent=1)


# ---------- What shiny things mirror ----------

SIDES = [((1, 0, 0), (0, 0, -1), (0, -1, 0)), ((-1, 0, 0), (0, 0, 1), (0, -1, 0)), ((0, 1, 0), (1, 0, 0), (0, 0, 1)),
         ((0, -1, 0), (1, 0, 0), (0, 0, -1)), ((0, 0, 1), (1, 0, 0), (0, -1, 0)), ((0, 0, -1), (-1, 0, 0), (0, -1, 0))]  # Unity's axes: ahead, right, down


def sky(folder, name, at, tint, edge=128, samples=512, white=1.0, hide=(), lamps=True):
    """Takes six pictures of the surroundings from one place and writes light-<name>_sides.npy; art/kit/sky.py makes the light of it.

    white and tint: the same as for paint_light. lamps: whether they are in the pictures. They belong there for what lies under them,
    but not for things farther off, which would mirror them in the wrong place."""
    scene = bpy.context.scene
    os.makedirs(folder, exist_ok=True)
    for o in hide:
        o.hide_render = True
    lights = [(o, o.visible_camera) for o in scene.objects if o.type == "LIGHT"]
    for o, _ in lights:
        o.visible_camera = lamps  # Blender leaves them out of pictures, but a ball has to mirror them.
    cam = bpy.data.objects.new("sky", bpy.data.cameras.new("sky"))
    scene.collection.objects.link(cam)
    cam.data.angle, cam.data.clip_start = math.radians(90), 0.02
    cam.location = at
    old, scene.camera = scene.camera, cam
    big = edge * 2
    scene.render.resolution_x = scene.render.resolution_y = big
    scene.render.resolution_percentage = 100
    scene.cycles.samples, scene.cycles.use_denoising = (32 if hbkit.QUICK else samples), True
    scene.render.image_settings.file_format, scene.render.image_settings.color_depth = "OPEN_EXR", "32"
    made = []
    blender = lambda v: Vector((v[0], v[2], v[1]))
    for k, (ahead, right, down) in enumerate(SIDES):
        f, r, u = blender(ahead), blender(right), -blender(down)
        assert (f.cross(u) - r).length < 1e-6
        cam.matrix_world = Matrix.Translation(at) @ Matrix((r, u, -f)).transposed().to_4x4()
        path = os.path.join(folder, f"side{k}.exr")
        scene.render.filepath = path
        bpy.ops.render.render(write_still=True)
        image = bpy.data.images.load(path)
        px = np.empty(big * big * 4, np.float32)
        image.pixels.foreach_get(px)
        bpy.data.images.remove(image)
        os.remove(path)
        made.append(px.reshape(big, big, 4)[::-1, :, :3].reshape(edge, 2, edge, 2, 3).mean((1, 3)))  # Row 0 on top.
    np.savez(os.path.join(folder, f"light-{name}.npz"), sides=np.stack(made) / white, tint=np.array(tint, np.float32))
    bpy.data.objects.remove(cam)
    scene.camera = old
    for o, was in lights:
        o.visible_camera = was
    for o in hide:
        o.hide_render = False
