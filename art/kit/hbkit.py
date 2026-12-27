"""The modelling kit of HundoBuddy, for Blender without a window:

    blender -b --factory-startup -P art/models/<name>.py -- [quick]

A model script builds its parts with the helpers here, gives them materials made by Mat, and ends with finish(). That
unwraps all parts into one picture, bakes colour, metal, roughness, hollows and bumps into it, and writes everything to
<work>/<name>/ (model.json, mesh.bin, png files). art/kit/pack.py turns that into the one small file the plugin reads.

Axes: build in Blender's own (x right, y away from the reader, z up), in metres. The export turns them into Unity's
(x right, y up, z away). So what faces the reader in a front view faces -z in the game.
"""
import json, math, os, struct, sys

import bpy, bmesh
import numpy as np
from mathutils import Matrix, Quaternion, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.environ.get("HB_WORK") or os.path.join(HERE, "..", "work")
CC0 = os.environ.get("HB_CC0") or os.path.join(HERE, "..", "cc0")
ARGS = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
QUICK = "quick" in ARGS       # Small pictures and few samples, for a first look.


# ---------- Scene ----------

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.render.engine = "CYCLES"
    prefs = bpy.context.preferences.addons["cycles"].preferences
    for kind in ("OPTIX", "CUDA"):
        try:
            prefs.compute_device_type = kind
            prefs.get_devices()
            for d in prefs.devices:
                d.use = d.type == kind
            if any(d.use for d in prefs.devices):
                scene.cycles.device = "GPU"
                break
        except Exception:
            pass
    scene.unit_settings.system = "METRIC"
    scene.view_settings.view_transform = "Standard"
    return scene


def link(obj, parent=None):
    if obj.name not in bpy.context.scene.collection.objects:
        bpy.context.scene.collection.objects.link(obj)
    if parent is not None:
        obj.parent = parent
    return obj


def empty(name, at=(0, 0, 0), parent=None, turn=(0, 0, 0)):
    """A joint: something to turn or to hang things on. turn in degrees."""
    e = bpy.data.objects.new(name, None)
    e.empty_display_size = 0.02
    e.location = at
    e.rotation_euler = [math.radians(a) for a in turn]
    return link(e, parent)


def activate(*objs):
    if bpy.context.object and bpy.context.object.mode != "OBJECT":
        bpy.ops.object.mode_set(mode="OBJECT")
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]


# ---------- Shapes. Each returns an object whose mesh is in its own axes; move it with place= and turn= (degrees). ----------

def from_mesh(name, verts, faces, mat=None, at=(0, 0, 0), turn=(0, 0, 0), parent=None, smooth=40):
    me = bpy.data.meshes.new(name)
    me.from_pydata([tuple(v) for v in verts], [], [tuple(f) for f in faces])
    me.validate()
    me.update()
    return _done(bpy.data.objects.new(name, me), mat, at, turn, parent, smooth)


def from_bmesh(name, bm, mat=None, at=(0, 0, 0), turn=(0, 0, 0), parent=None, smooth=40):
    me = bpy.data.meshes.new(name)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    return _done(bpy.data.objects.new(name, me), mat, at, turn, parent, smooth)


def _done(obj, mat, at, turn, parent, smooth):
    link(obj, parent)
    obj.location = at
    obj.rotation_euler = [math.radians(a) for a in turn]
    if mat is not None:
        obj.data.materials.append(mat.material if isinstance(mat, Mat) else mat)
    if smooth is not None:
        shade(obj, smooth)
    return obj


def shade(obj, angle=40):
    """Smooth, with hard edges where the faces meet at more than so many degrees."""
    me = obj.data
    me.polygons.foreach_set("use_smooth", [True] * len(me.polygons))
    me.set_sharp_from_angle(angle=math.radians(angle))
    return obj


def box(name, size, mat=None, bevel=0.0, segments=2, **more):
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=size, verts=bm.verts)
    if bevel > 0:
        bmesh.ops.bevel(bm, geom=list(bm.edges), offset=bevel, segments=segments, profile=0.5, affect="EDGES", clamp_overlap=True)
    return from_bmesh(name, bm, mat, **more)


def lathe(name, profile, mat=None, sides=32, axis="z", closed=False, **more):
    """profile: [(radius, height)...] from the bottom up, turned around an axis. A radius of 0 closes the end."""
    n = len(profile)
    verts, faces, rows = [], [], []
    for r, h in profile:
        if r <= 1e-7:
            rows.append([len(verts)])
            verts.append((0, 0, h))
        else:
            rows.append(list(range(len(verts), len(verts) + sides)))
            verts += [(r * math.cos(2 * math.pi * k / sides), r * math.sin(2 * math.pi * k / sides), h) for k in range(sides)]
    pairs = [(i, i + 1) for i in range(n - 1)] + ([(n - 1, 0)] if closed else [])
    for i, j in pairs:
        a, b = rows[i], rows[j]
        for k in range(sides):
            m = (k + 1) % sides
            if len(a) == 1 and len(b) == 1:
                continue
            if len(a) == 1:
                faces.append((a[0], b[m], b[k]))
            elif len(b) == 1:
                faces.append((a[k], a[m], b[0]))
            else:
                faces.append((a[k], a[m], b[m], b[k]))
    turn = {"z": None, "x": Matrix.Rotation(math.radians(90), 4, "Y"), "y": Matrix.Rotation(math.radians(-90), 4, "X")}[axis]
    if turn is not None:
        verts = [tuple(turn @ Vector(v)) for v in verts]
    obj = from_mesh(name, verts, faces, mat, **more)
    fix_normals(obj)
    return obj


def cylinder(name, radius, height, mat=None, bevel=0.0, sides=32, segments=2, axis="z", **more):
    """Standing on its middle: from -height/2 to height/2."""
    h = height / 2
    p = [(0, -h)]
    if bevel > 0:
        p += [(radius - bevel + bevel * math.sin(a), -h + bevel - bevel * math.cos(a)) for a in [math.pi / 2 * i / segments for i in range(segments + 1)]]
        p += [(radius - bevel + bevel * math.cos(a), h - bevel + bevel * math.sin(a)) for a in [math.pi / 2 * i / segments for i in range(segments + 1)]]
    else:
        p += [(radius, -h), (radius, h)]
    p += [(0, h)]
    return lathe(name, p, mat, sides=sides, axis=axis, **more)


def sphere(name, radius, mat=None, sides=32, rings=16, **more):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=sides, v_segments=rings, radius=radius)
    return from_bmesh(name, bm, mat, **{"smooth": 180, **more})


def round_profile(points, radius, segments=4, closed=True):
    """A 2D outline with its corners rounded. radius: one number, or one for each corner."""
    out, n = [], len(points)
    for i, p in enumerate(points):
        r = radius[i] if isinstance(radius, (list, tuple)) else radius
        if (not closed and i in (0, n - 1)) or r <= 0:
            out.append(tuple(p))
            continue
        p, a, b = Vector(p), Vector(points[i - 1]), Vector(points[(i + 1) % n])
        u, v = (a - p), (b - p)
        half = u.angle(v) / 2
        cut = min(r / math.tan(half), u.length * 0.49, v.length * 0.49)
        s, e = p + u.normalized() * cut, p + v.normalized() * cut
        real = cut * math.tan(half)
        c = p + (u.normalized() + v.normalized()).normalized() * (real / math.sin(half))
        a0, a1 = math.atan2(s.y - c.y, s.x - c.x), math.atan2(e.y - c.y, e.x - c.x)
        d = (a1 - a0 + math.pi) % (2 * math.pi) - math.pi
        out += [(c.x + real * math.cos(a0 + d * k / segments), c.y + real * math.sin(a0 + d * k / segments)) for k in range(segments + 1)]
    return out


def plate(name, outline, thickness, mat=None, bevel=0.0, segments=2, holes=(), **more):
    """A flat outline in x and y with a thickness in z, from 0 up. holes: outlines cut out of it."""
    bm = bmesh.new()

    def loop(points):
        vs = [bm.verts.new((x, y, 0)) for x, y in points]
        return [bm.edges.new((vs[i], vs[(i + 1) % len(vs)])) for i in range(len(vs))]

    edges = loop(outline)
    for h in holes:
        edges += loop(h)
    made = bmesh.ops.triangle_fill(bm, use_beauty=True, use_dissolve=False, edges=edges)
    faces = [f for f in made["geom"] if isinstance(f, bmesh.types.BMFace)]
    bmesh.ops.recalc_face_normals(bm, faces=faces)
    ext = bmesh.ops.extrude_face_region(bm, geom=faces)
    bmesh.ops.translate(bm, vec=(0, 0, thickness), verts=[v for v in ext["geom"] if isinstance(v, bmesh.types.BMVert)])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(0.5), verts=bm.verts, edges=bm.edges)
    if bevel > 0:
        rim = [e for e in bm.edges if len(e.link_faces) == 2 and e.calc_face_angle(0) > math.radians(50)
               and abs(e.verts[0].co.z - e.verts[1].co.z) < 1e-6]
        bmesh.ops.bevel(bm, geom=rim, offset=bevel, segments=segments, profile=0.5, affect="EDGES", clamp_overlap=True)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    return from_bmesh(name, bm, mat, **more)


def smooth_path(points, per=8, closed=False):
    """A smooth curve through points (Catmull and Rom)."""
    p = [Vector(q) for q in points]
    n, out = len(p), []
    for i in range(n if closed else n - 1):
        a = p[(i - 1) % n] if closed or i > 0 else p[0] * 2 - p[1]
        b, c = p[i], p[(i + 1) % n]
        d = p[(i + 2) % n] if closed or i < n - 2 else p[-1] * 2 - p[-2]
        for k in range(per):
            t = k / per
            out.append(0.5 * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * t * t + (3 * b - a - 3 * c + d) * t ** 3))
    return out if closed else out + [p[-1]]


def sweep(name, path, section, mat=None, closed=False, up=(0, 0, 1), scale=None, caps=True, **more):
    """Pulls a 2D outline along a path. section: [(across, up)...], or a radius for a round tube. scale: one factor for each point."""
    path = [Vector(p) for p in path]
    if isinstance(section, (int, float)):
        section = [(section * math.cos(2 * math.pi * k / 12), section * math.sin(2 * math.pi * k / 12)) for k in range(12)]
    n, m = len(path), len(section)
    verts, faces, normal = [], [], None
    for i, p in enumerate(path):
        before = path[i - 1] if (i > 0 or closed) else p
        after = path[(i + 1) % n] if (i < n - 1 or closed) else p
        way = (after - before).normalized()
        if normal is None:
            normal = Vector(up)
            if abs(normal.dot(way)) > 0.95:
                normal = Vector((1, 0, 0)) if abs(way.x) < 0.9 else Vector((0, 1, 0))
        normal = (normal - way * normal.dot(way)).normalized()
        side = way.cross(normal)
        k = scale[i] if scale is not None else 1.0
        verts += [p + side * (x * k) + normal * (y * k) for x, y in section]
    for i in range(n if closed else n - 1):
        a, b = i * m, ((i + 1) % n) * m
        faces += [(a + k, a + (k + 1) % m, b + (k + 1) % m, b + k) for k in range(m)]
    if caps and not closed:
        faces += [tuple(reversed(range(m))), tuple(range((n - 1) * m, n * m))]
    obj = from_mesh(name, verts, faces, mat, **more)
    fix_normals(obj)
    return obj


def text(name, words, size, mat=None, font=None, depth=0.0, align="CENTER", bevel=0.0, **more):
    """Letters as a mesh in x and y, facing +z."""
    cu = bpy.data.curves.new(name, "FONT")
    cu.body, cu.size, cu.extrude, cu.align_x, cu.align_y, cu.bevel_depth = words, size, depth, align, "CENTER", bevel
    cu.resolution_u = 2
    if font:
        cu.font = bpy.data.fonts.load(font, check_existing=True)
    tmp = link(bpy.data.objects.new(name + "_t", cu))
    me = bpy.data.meshes.new_from_object(tmp.evaluated_get(bpy.context.evaluated_depsgraph_get()))
    bpy.data.objects.remove(tmp)
    me.name = name
    me.materials.clear()
    return _done(bpy.data.objects.new(name, me), mat, more.get("at", (0, 0, 0)), more.get("turn", (0, 0, 0)), more.get("parent"), more.get("smooth", 40))


def screw(name, radius, height, mat=None, slot="hex", **more):
    """A small bolt head standing on z = 0."""
    head = cylinder(name, radius, height, mat, bevel=radius * 0.18, sides=20, **more)
    if slot == "hex":
        cut = lathe(name + "_c", [(0, -height), (radius * 0.5, -height), (radius * 0.5, height), (0, height)], mat, sides=6, smooth=None)
        bpy.context.view_layer.update()  # Until then Blender doesn't know where the head is, and the hole would be made somewhere else.
        cut.matrix_world = head.matrix_world @ Matrix.Translation((0, 0, height * 0.75))
        boolean(head, cut)
    return head


# ---------- Changing shapes ----------

def fix_normals(obj):
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(obj.data)
    bm.free()


def look_out(obj, way=None):
    """An open shape has no inside that fix_normals could find: it may leave it inside out, and the game draws nothing of a face from
    behind. This turns all faces if they look into the shape, taken as if its open ends were closed; with way, if they look away from
    there (its own axes)."""
    me, total = obj.data, 0.0
    if way is not None:
        total = sum(p.area * p.normal.dot(Vector(way)) for p in me.polygons)
    else:
        bm = bmesh.new()
        bm.from_mesh(me)
        after, seen = {loop.vert: loop.link_loop_next.vert for f in bm.faces for loop in f.loops if loop.edge.is_boundary}, set()
        for f in bm.faces:
            total += f.calc_area() * f.normal.dot(f.calc_center_median())
        for start in after:
            ring_, v = [], start
            while v is not None and v not in seen:
                seen.add(v)
                ring_.append(v.co)
                v = after.get(v)
            middle = sum(ring_, Vector()) / max(1, len(ring_))
            for a, b in zip(ring_, ring_[1:] + ring_[:1]):  # The lid lies on the other side of the edge, so it runs the other way.
                total += b.cross(a).dot(middle) / 2
        bm.free()
    if total < 0:
        me.flip_normals()
    return obj


def apply(obj):
    """Bakes its modifiers into the mesh."""
    deps = bpy.context.evaluated_depsgraph_get()
    deps.update()
    me = bpy.data.meshes.new_from_object(obj.evaluated_get(deps), preserve_all_data_layers=True, depsgraph=deps)
    obj.modifiers.clear()
    old, obj.data = obj.data, me
    me.name = old.name
    return obj


def boolean(obj, tool, how="DIFFERENCE", keep=False):
    bpy.context.view_layer.update()
    m = obj.modifiers.new("b", "BOOLEAN")
    m.object, m.operation, m.solver = tool, how, "EXACT"
    apply(obj)
    if not keep:
        bpy.data.objects.remove(tool, do_unlink=True)
    shade(obj, 40)
    return obj


def bevel(obj, width, segments=2, angle=35):
    m = obj.modifiers.new("bevel", "BEVEL")
    m.width, m.segments, m.limit_method, m.angle_limit = width, segments, "ANGLE", math.radians(angle)
    m.use_clamp_overlap = True
    m.harden_normals = False
    apply(obj)
    shade(obj, 50)
    return obj


def subdivide(obj, levels=1):
    m = obj.modifiers.new("s", "SUBSURF")
    m.levels = m.render_levels = levels
    return shade(apply(obj), 60)


def weighted(obj):
    """Big faces decide the shading, so that flat faces beside a rounded edge stay flat."""
    m = obj.modifiers.new("w", "WEIGHTED_NORMAL")
    m.keep_sharp, m.weight = True, 60
    return apply(obj)


def join(name, objs):
    """One mesh out of several, in the axes of the first one's parent. For parts that never move against each other."""
    bpy.context.view_layer.update()
    first = objs[0]
    parent = first.parent
    base = parent.matrix_world.inverted() if parent else Matrix.Identity(4)
    bm, mats = bmesh.new(), []
    sharp = []
    for o in objs:
        me = o.data.copy()
        me.transform(base @ o.matrix_world)
        if (base @ o.matrix_world).determinant() < 0:
            me.flip_normals()
        slots = [s for s in o.data.materials] or [None]
        lookup = []
        for s in slots:
            if s not in mats:
                mats.append(s)
            lookup.append(mats.index(s))
        for p in me.polygons:
            p.material_index = lookup[min(p.material_index, len(lookup) - 1)]
        bm.from_mesh(me)
        bpy.data.meshes.remove(me)
    out = bpy.data.meshes.new(name)
    bm.to_mesh(out)
    bm.free()
    for s in mats:
        out.materials.append(s)
    for o in objs:
        bpy.data.objects.remove(o, do_unlink=True)
    return link(bpy.data.objects.new(name, out), parent)


def copy(obj, name, at=None, turn=None, parent="same"):
    o = obj.copy()
    o.data = obj.data.copy()
    o.name = name
    link(o)
    o.parent = obj.parent if parent == "same" else parent
    if at is not None:
        o.location = at
    if turn is not None:
        o.rotation_euler = [math.radians(a) for a in turn]
    return o


# ---------- Materials ----------

class Mat:
    """A material whose colour, metal and roughness can be baked one by one.

    color: linear rgb, or a picture ("Wood01" in the folder of free textures). wear: how much bare metal shows at the edges.
    dirt: how dark the hollows are. grain: strength of fine noise in the roughness. bump: strength of the picture's relief.
    """

    def __init__(self, name, color=(0.5, 0.5, 0.5), metal=0.0, rough=0.5, wear=0.0, wear_color=(0.6, 0.6, 0.62), wear_metal=1.0,
                 wear_rough=0.35, wear_size=0.0025, dirt=0.35, dirt_size=0.02, grain=0.08, grain_size=60.0, texture=None, scale=1.0,
                 tint=None, bump=0.6, hammer=0.0, hammer_size=300.0, glow=None, uv=False, blend=0.2, coat=0.0):
        self.name = name
        m = self.material = bpy.data.materials.new(name)
        m.use_nodes = True
        self.t = t = m.node_tree
        t.nodes.clear()
        n = self.node
        self.out = n("ShaderNodeOutputMaterial")
        self.bsdf = n("ShaderNodeBsdfPrincipled")
        self.flat = n("ShaderNodeEmission")
        coord = n("ShaderNodeTexCoord")
        self.where = coord.outputs["UV"] if uv else coord.outputs["Object"]
        noise = n("ShaderNodeTexNoise", Scale=grain_size, Detail=4.0)
        t.links.new(coord.outputs["Object"], noise.inputs["Vector"])
        relief = None

        if texture:
            maps = find_texture(texture)
            move = n("ShaderNodeMapping")
            move.inputs["Scale"].default_value = (scale, scale, scale)
            t.links.new(self.where, move.inputs["Vector"])

            def pic(kind, data):
                node = n("ShaderNodeTexImage")
                node.image = bpy.data.images.load(maps[kind], check_existing=True)
                node.image.colorspace_settings.name = "Non-Color" if data else "sRGB"
                if not uv:
                    node.projection, node.projection_blend = "BOX", blend
                t.links.new(move.outputs["Vector"], node.inputs["Vector"])
                return node.outputs["Color"]

            base = pic("color", False)
            if tint is not None:
                base = self.mix(base, tint, 1.0, "MULTIPLY")
            roughness = self.math("MULTIPLY", pic("rough", True), rough * 2) if "rough" in maps else self.value(rough)
            if "normal" in maps and bump > 0:
                nm = n("ShaderNodeNormalMap", Strength=bump)
                t.links.new(pic("normal", True), nm.inputs["Color"])
                relief = nm.outputs["Normal"] if uv else None
            if relief is None and "height" in maps and bump > 0:
                b = n("ShaderNodeBump", Strength=bump, Distance=0.002)
                t.links.new(pic("height", True), b.inputs["Height"])
                relief = b.outputs["Normal"]
            elif relief is None and "normal" in maps and bump > 0:
                b = n("ShaderNodeBump", Strength=bump, Distance=0.0006)
                t.links.new(pic("color", False), b.inputs["Height"])
                relief = b.outputs["Normal"]
        else:
            base = self.color(color)
            roughness = self.value(rough)
        if grain > 0:
            swing = self.math("MULTIPLY", self.math("SUBTRACT", noise.outputs["Fac"] if "Fac" in noise.outputs else noise.outputs[0], 0.5), grain * 2)
            roughness = self.math("ADD", roughness, swing)
        if hammer > 0:
            small = n("ShaderNodeTexNoise", Scale=hammer_size, Detail=2.0)
            t.links.new(coord.outputs["Object"], small.inputs["Vector"])
            b = n("ShaderNodeBump", Strength=hammer, Distance=0.0006)
            t.links.new(small.outputs[0], b.inputs["Height"])
            if relief is not None:
                t.links.new(relief, b.inputs["Normal"])
            relief = b.outputs["Normal"]
        metalness = self.value(metal)
        if wear > 0:
            edge = n("ShaderNodeAmbientOcclusion", Distance=wear_size)
            edge.inside, edge.only_local, edge.samples = True, True, 16
            broken = n("ShaderNodeTexNoise", Scale=45.0, Detail=6.0)
            t.links.new(coord.outputs["Object"], broken.inputs["Vector"])
            bare = self.math("SUBTRACT", 1.0, edge.outputs["AO"])
            bare = self.math("MULTIPLY", bare, self.ramp(broken.outputs[0], 0.62 - 0.35 * wear, 0.72 - 0.25 * wear))
            bare = self.ramp(bare, 0.18, 0.42)
            base = self.mix(base, wear_color, bare)
            metalness = self.blend(metalness, wear_metal, bare)
            roughness = self.blend(roughness, wear_rough, bare)
        if dirt > 0:
            hollow = n("ShaderNodeAmbientOcclusion", Distance=dirt_size)
            hollow.samples = 16
            dark = self.math("MULTIPLY", self.ramp(self.math("SUBTRACT", 1.0, hollow.outputs["AO"]), 0.25, 0.9), dirt)
            base = self.mix(base, (0.03, 0.028, 0.025), dark)
            roughness = self.blend(roughness, 0.85, dark)
        self.base, self.metal, self.rough, self.glow = base, metalness, roughness, glow
        t.links.new(base, self.bsdf.inputs["Base Color"])
        t.links.new(metalness, self.bsdf.inputs["Metallic"])
        t.links.new(roughness, self.bsdf.inputs["Roughness"])
        if relief is not None:
            t.links.new(relief, self.bsdf.inputs["Normal"])
        if coat > 0:
            self.bsdf.inputs["Coat Weight"].default_value = coat
        if glow:
            self.bsdf.inputs["Emission Color"].default_value = (*glow, 1)
            self.bsdf.inputs["Emission Strength"].default_value = 1.0
        self.show("bsdf")
        ALL[m.name] = self

    # Small steps for building node trees.
    def node(self, kind, **values):
        node = self.t.nodes.new(kind)
        for k, v in values.items():
            node.inputs[k].default_value = v
        return node

    def value(self, v):
        node = self.node("ShaderNodeValue")
        node.outputs[0].default_value = v
        return node.outputs[0]

    def color(self, c):
        node = self.node("ShaderNodeRGB")
        node.outputs[0].default_value = (*c, 1)
        return node.outputs[0]

    def put(self, socket, v):
        if isinstance(v, (int, float)):
            socket.default_value = v
        elif isinstance(v, (tuple, list)):
            socket.default_value = (*v, 1)
        else:
            self.t.links.new(v, socket)

    def math(self, how, a, b):
        node = self.node("ShaderNodeMath")
        node.operation = how
        self.put(node.inputs[0], a)
        self.put(node.inputs[1], b)
        return node.outputs[0]

    def mix(self, a, b, share, how="MIX"):
        node = self.t.nodes.new("ShaderNodeMix")
        node.data_type, node.blend_type = "RGBA", how
        self.put([s for s in node.inputs if s.name == "Factor" and s.enabled][0], share)
        self.put([s for s in node.inputs if s.name == "A" and s.type == "RGBA"][0], a)
        self.put([s for s in node.inputs if s.name == "B" and s.type == "RGBA"][0], b)
        return [s for s in node.outputs if s.type == "RGBA"][0]

    def blend(self, a, b, share):
        """Between two numbers."""
        return self.math("ADD", self.math("MULTIPLY", a, self.math("SUBTRACT", 1.0, share)), self.math("MULTIPLY", b, share))

    def ramp(self, v, low, high):
        node = self.node("ShaderNodeMapRange")
        node.interpolation_type = "SMOOTHSTEP"
        node.inputs["From Min"].default_value, node.inputs["From Max"].default_value = low, high
        self.put(node.inputs["Value"], v)
        return node.outputs[0]

    def picture(self, path, uv=None, data=False, linear=True):
        """A picture of your own over the mesh's uv layer (for dials, signs, prints). Returns its colour and its alpha."""
        node = self.node("ShaderNodeTexImage")
        node.image = bpy.data.images.load(path, check_existing=True)
        node.image.colorspace_settings.name = "Non-Color" if data else "sRGB"
        node.extension = "CLIP"
        at = self.node("ShaderNodeUVMap")
        if uv:
            at.uv_map = uv
        self.t.links.new(at.outputs[0], node.inputs["Vector"])
        return node.outputs["Color"], node.outputs["Alpha"]

    def set_base(self, socket):
        self.base = socket
        self.t.links.new(socket, self.bsdf.inputs["Base Color"])

    def show(self, what):
        """What the surface shows: the finished look, or one channel of it as plain light, for baking."""
        if what == "bsdf":
            self.t.links.new(self.bsdf.outputs[0], self.out.inputs["Surface"])
            return
        source = {"base": self.base, "metal": self.metal, "rough": self.rough}.get(what)
        if what == "glow":
            self.put(self.flat.inputs["Color"], getattr(self, "glow_socket", None) or (self.glow or (0, 0, 0)))
        else:
            self.t.links.new(source, self.flat.inputs["Color"])
        self.t.links.new(self.flat.outputs[0], self.out.inputs["Surface"])


ALL = {}


def find_texture(name):
    """The pictures of one free texture: color, rough, normal, height."""
    folder = name if os.path.isdir(name) else os.path.join(CC0, "textures", name)
    found = {}
    for f in sorted(os.listdir(folder)):
        low = f.lower()
        if not low.endswith((".jpg", ".png", ".jpeg")):
            continue
        for kind, words in {"color": ("color", "diff", "albedo", "basecolor", "col_"), "rough": ("rough",), "normal": ("normalgl", "nor_gl", "normal"),
                            "height": ("displacement", "disp", "height"), "metal": ("metal",), "ao": ("ambientocclusion", "_ao")}.items():
            if any(w in low for w in words) and "normaldx" not in low and "nor_dx" not in low:
                found.setdefault(kind, os.path.join(folder, f))
                break
    if "color" not in found:
        raise SystemExit(f"no colour picture in {folder}")
    return found


# ---------- Unwrapping ----------

def simple_faces(obj):
    """Only faces of three or four corners, cut now, so that what is baked and what the game draws are cut the same way."""
    bm = bmesh.new()
    bm.from_mesh(obj.data)
    big = [f for f in bm.faces if len(f.verts) > 4]
    if big:
        bmesh.ops.triangulate(bm, faces=big)
        bm.to_mesh(obj.data)
    bm.free()


def mesh_objects():
    return [o for o in bpy.context.scene.objects if o.type == "MESH" and not o.get("skip")]


def unwrap(objs, size, margin=4, bigger=None, angle=66):
    """All parts into one square, seen as large as they are. bigger: {name: factor} for parts that are looked at closely."""
    activate(*objs)
    for o in objs:
        for layer in list(o.data.uv_layers):
            if layer.name == "bake":
                o.data.uv_layers.remove(layer)
        layer = o.data.uv_layers.new(name="bake")
        o.data.uv_layers.active = layer
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.smart_project(angle_limit=math.radians(angle), island_margin=0.0, area_weight=0.0, correct_aspect=False, scale_to_bounds=False)
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.average_islands_scale()
    bpy.ops.object.mode_set(mode="OBJECT")
    for o in objs:
        k = (bigger or {}).get(o.name, 1.0) * float(o.get("texels", 1.0))
        if k != 1.0:
            uv = np.empty(len(o.data.loops) * 2, np.float32)
            o.data.uv_layers["bake"].uv.foreach_get("vector", uv)
            o.data.uv_layers["bake"].uv.foreach_set("vector", uv * k)
    activate(*objs)
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.uv.select_all(action="SELECT")
    bpy.ops.uv.pack_islands(rotate=True, rotate_method="ANY", scale=True, margin_method="FRACTION", margin=margin / size, shape_method="CONCAVE" if not QUICK else "AABB")
    bpy.ops.object.mode_set(mode="OBJECT")


# ---------- Baking ----------

def bake(objs, folder, name, size, samples=64, ao=True, ao_distance=0.25, glow=False, high=None):
    """Writes <name>_base/metal/rough/ao/normal(.png). high: {low object: [detailed objects]} to take the relief from."""
    scene = bpy.context.scene
    os.makedirs(folder, exist_ok=True)
    size = size // 4 if QUICK else size
    samples = 8 if QUICK else samples
    mats = {s.material for o in objs for s in o.material_slots if s.material}
    known = [ALL[m.name] for m in mats if m.name in ALL]
    scene.render.bake.margin = max(2, size // 256)
    scene.render.bake.margin_type = "EXTEND"
    done = {}

    def one(kind, how, count, color, **more):
        image = bpy.data.images.new(f"{name}_{kind}", size, size, alpha=False, float_buffer=True, is_data=not color)
        image.generated_color = (0.5, 0.5, 1, 1) if kind == "normal" else (0, 0, 0, 1)
        nodes = []
        for m in mats:
            node = m.node_tree.nodes.new("ShaderNodeTexImage")
            node.image = image
            uv = m.node_tree.nodes.new("ShaderNodeUVMap")
            uv.uv_map = "bake"
            m.node_tree.links.new(uv.outputs[0], node.inputs["Vector"])
            m.node_tree.nodes.active = node
            nodes.append((m, node, uv))
        scene.cycles.samples = count
        scene.cycles.use_denoising = False
        activate(*objs)
        bpy.ops.object.bake(type=how, use_clear=True, uv_layer="bake", **more)
        for m, node, uv in nodes:
            m.node_tree.nodes.remove(node)
            m.node_tree.nodes.remove(uv)
        px = np.empty(size * size * 4, np.float32)
        image.pixels.foreach_get(px)
        px = px.reshape(size, size, 4)[..., :3]
        bpy.data.images.remove(image)
        done[kind] = px
        np.save(os.path.join(folder, f"{name}_{kind}.npy"), (np.clip(px, 0, 1) * 65535 + 0.5).astype(np.uint16))

    for kind in ("base", "metal", "rough") + (("glow",) if glow else ()):
        for m in known:
            m.show(kind)
        one(kind, "EMIT", samples, kind in ("base", "glow"))
    for m in known:
        m.show("bsdf")
    one("normal", "NORMAL", max(8, samples // 2), False, normal_space="TANGENT")
    if ao:
        world = scene.world or bpy.data.worlds.new("w")
        scene.world = world
        world.light_settings.distance = ao_distance
        one("ao", "AO", samples * 2, False)
    return done


def filled(a, used):
    """Gives the pixels that are not used the colours around them. used: 1 or 0, a square whose side is a power of two, with a third axis."""
    steps = [(a * used, used)]
    while steps[-1][0].shape[0] > 1:  # Halve until all is one pixel, then fill each size from the next smaller one.
        c, w = (v.reshape(v.shape[0] // 2, 2, v.shape[1] // 2, 2, -1).mean((1, 3)) for v in steps[-1])
        steps.append((c, w))
    full = steps[-1][0] / np.maximum(steps[-1][1], 1e-6)
    for c, w in reversed(steps[:-1]):
        wide = full.repeat(2, 0).repeat(2, 1)
        wide = sum(np.roll(np.roll(wide, y, 0), x, 1) for y in (-1, 0, 1) for x in (-1, 0, 1)) / 9
        full = np.where(w > 0, c / np.maximum(w, 1e-6), wide)
    return np.where(used > 0, a, full)


def fill_gaps(folder, name):
    """filled() for all pictures of a set. The places between the islands are never seen, but black there costs a JPEG a third of its size."""
    base = np.load(os.path.join(folder, f"{name}_base.npy"))
    used = (base.max(2) > 0)[..., None].astype(np.float32)
    for kind in ("base", "metal", "rough", "ao", "normal", "glow"):
        path = os.path.join(folder, f"{name}_{kind}.npy")
        if not os.path.exists(path):
            continue
        np.save(path, filled(np.load(path).astype(np.float32), used).clip(0, 65535).astype(np.uint16))


# ---------- Export ----------

def to_unity(v):
    return (v[0], v[2], v[1])


def turn_to_unity(q):
    return (-q.x, -q.z, -q.y, q.w)


def mesh_data(obj):
    """Corners with their own place, normal, tangent and uv, and one list of triangles for each material."""
    me = obj.data
    for name in ("tile", "bake"):  # "tile": coordinates of a picture that repeats. The last one that is there counts.
        if name in me.uv_layers:
            me.uv_layers.active = me.uv_layers[name]
            break
    me.calc_loop_triangles()
    has_uv = len(me.uv_layers) > 0
    if has_uv:
        me.calc_tangents(uvmap=me.uv_layers.active.name)
    count = len(me.loops)
    co = np.empty(len(me.vertices) * 3, np.float32)
    me.vertices.foreach_get("co", co)
    co = co.reshape(-1, 3)
    vi = np.empty(count, np.int32)
    me.loops.foreach_get("vertex_index", vi)
    nor = np.empty(count * 3, np.float32)
    me.loops.foreach_get("normal", nor)
    nor = nor.reshape(-1, 3)
    tan = np.zeros((count, 3), np.float32)
    sign = np.ones(count, np.float32)
    uv = np.zeros((count, 2), np.float32)
    if has_uv:
        flat = np.empty(count * 3, np.float32)
        me.loops.foreach_get("tangent", flat)
        tan = flat.reshape(-1, 3)
        me.loops.foreach_get("bitangent_sign", sign)
        flat = np.empty(count * 2, np.float32)
        me.uv_layers.active.uv.foreach_get("vector", flat)
        uv = flat.reshape(-1, 2)
    tint = None
    if "tint" in me.color_attributes:
        a = me.color_attributes["tint"]
        flat = np.empty(len(a.data) * 4, np.float32)
        a.data.foreach_get("color", flat)
        flat = flat.reshape(-1, 4)
        tint = flat if a.domain == "CORNER" else flat[vi]
    light = None
    if "light" in me.uv_layers:  # Where the painted light lies.
        flat = np.empty(count * 2, np.float32)
        me.uv_layers["light"].uv.foreach_get("vector", flat)
        light = flat.reshape(-1, 2)
    corners = np.concatenate([co[vi][:, [0, 2, 1]], nor[:, [0, 2, 1]], tan[:, [0, 2, 1]], -sign[:, None], uv]
                             + ([tint] if tint is not None else []) + ([light] if light is not None else []), axis=1).astype(np.float32)
    steps = np.array([1e-6] * 3 + [2e-3] * 3 + [2e-2] * 3 + [1] + [1e-5] * 2 + ([4e-3] * 4 if tint is not None else [])
                     + ([1e-5] * 2 if light is not None else []))
    _, first, back = np.unique(np.round(corners / steps).astype(np.int64), axis=0, return_index=True, return_inverse=True)
    back = np.asarray(back).reshape(-1)
    tris = np.empty(len(me.loop_triangles) * 3, np.int32)
    me.loop_triangles.foreach_get("loops", tris)
    which = np.empty(len(me.loop_triangles), np.int32)
    me.loop_triangles.foreach_get("material_index", which)
    tris = back[tris].reshape(-1, 3)[:, [0, 2, 1]]  # The other way round, because the axes are mirrored.
    parts = [tris[which == i].reshape(-1).astype(np.uint32) for i in range(max(1, len(me.materials)))]
    return corners[first], parts, tint is not None, light is not None


def export(name, folder, materials):
    """materials: {name of a Blender material: name of the look in the game}. Everything not named there gets the only one, 'main'."""
    bpy.context.view_layer.update()
    os.makedirs(folder, exist_ok=True)
    nodes, meshes, blob, index, shared = [], [], bytearray(), {}, {}
    objs = [o for o in bpy.context.scene.objects if o.type in ("MESH", "EMPTY") and not o.get("skip")]

    def depth(o):
        return 0 if o.parent is None else 1 + depth(o.parent)

    objs.sort(key=lambda o: (depth(o), o.name))
    for o in objs:
        index[o.name] = len(nodes)
        place, turn, size = o.matrix_local.decompose()
        node = {"name": o.name, "parent": index[o.parent.name] if o.parent else -1, "at": to_unity(place), "turn": turn_to_unity(turn), "size": to_unity(size),
                "mesh": -1, "looks": []}
        same = (o.data.name, o.get("light")) if o.type == "MESH" else None
        if same in shared:  # Several objects with one mesh (o.copy() without a copy of the data) store it once.
            node["mesh"], node["looks"] = shared[same]
        elif o.type == "MESH":
            corners, parts, tinted, lit = mesh_data(o)
            keep = [i for i, p in enumerate(parts) if len(p)]
            looks = [materials.get(o.data.materials[i].name if len(o.data.materials) else "", materials.get("*", "main")) for i in keep]
            if o.get("light"):  # Which picture of light lies on it: looks are told apart by that, too.
                looks = [look + "@" + o["light"] for look in looks]
            merged = {}
            for i, look in zip(keep, looks):
                merged.setdefault(look, []).append(parts[i])
            node["mesh"] = len(meshes)
            node["looks"] = list(merged)
            entry = {"name": o.name, "corners": len(corners), "tinted": tinted, "lit": lit, "at": len(blob), "parts": []}
            blob += corners.tobytes()
            for look in merged:
                tri = np.concatenate(merged[look])
                entry["parts"].append({"at": len(blob), "count": len(tri)})
                blob += tri.tobytes()
            meshes.append(entry)
            shared[same] = (node["mesh"], node["looks"])
        nodes.append(node)
    tris = sum(p["count"] for m in meshes for p in m["parts"]) // 3
    with open(os.path.join(folder, "model.json"), "w") as f:
        json.dump({"name": name, "nodes": nodes, "meshes": meshes, "triangles": tris}, f, indent=1)
    with open(os.path.join(folder, "mesh.bin"), "wb") as f:
        f.write(bytes(blob))
    print(f"HB {name}: {len(nodes)} nodes, {len(meshes)} meshes, {tris} triangles, {sum(m['corners'] for m in meshes)} corners")
    return tris


def finish(name, size=1024, samples=64, bigger=None, ao_distance=0.25, glow=False, materials=None, margin=4, objs=None, angle=66, apart=()):
    """Unwrap, bake and export everything that was built. The usual end of a model script."""
    folder = os.path.join(WORK, name)
    objs = objs or mesh_objects()
    for o in mesh_objects():
        simple_faces(o)
    unwrap(objs, size, margin=margin, bigger=bigger, angle=angle)
    for o in mesh_objects():
        o.hide_render = o not in objs  # What isn't baked, such as a sheet of light, must not darken what lies under it.
    homes = [(o, o.matrix_basis.copy()) for o in apart]
    for k, o in enumerate(apart):
        o.matrix_basis = Matrix.Translation((10.0 * (k + 1), 0, 0)) @ o.matrix_basis  # Parts that move leave no shade on what they move over.
    bpy.context.view_layer.update()
    bake(objs, folder, "main", size, samples, ao_distance=ao_distance, glow=glow)
    for o, home in homes:
        o.matrix_basis = home
    bpy.context.view_layer.update()
    export(name, folder, materials or {})
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(folder, name + ".blend"), compress=True)
    return folder


# ---------- Pictures of the finished model ----------

def look_at(cam, at, target):
    cam.location = at
    cam.rotation_euler = (Vector(target) - Vector(at)).to_track_quat("-Z", "Y").to_euler()


def preview(folder, views, size=(1000, 750), hdri=None, samples=64, baked=True, light=1.0, name="view", lens=40, floor=None):
    """views: {word: (camera place, target)}. With baked the finished pictures are used, so this is what the game gets."""
    scene = bpy.context.scene
    if baked and os.path.exists(os.path.join(folder, "main_base.npy")):
        m = bpy.data.materials.new("baked")
        m.use_nodes = True
        t = m.node_tree
        bsdf = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED")

        def pic(kind, data):
            px = np.load(os.path.join(folder, f"main_{kind}.npy")).astype(np.float32) / 65535
            image = bpy.data.images.new("p_" + kind, px.shape[1], px.shape[0], float_buffer=True, is_data=data)
            image.pixels.foreach_set(np.concatenate([px, np.ones(px.shape[:2] + (1,), np.float32)], axis=2).reshape(-1))
            node = t.nodes.new("ShaderNodeTexImage")
            node.image = image
            uv = t.nodes.new("ShaderNodeUVMap")
            uv.uv_map = "bake"
            t.links.new(uv.outputs[0], node.inputs["Vector"])
            return node.outputs["Color"]

        t.links.new(pic("base", False), bsdf.inputs["Base Color"])
        t.links.new(pic("metal", True), bsdf.inputs["Metallic"])
        t.links.new(pic("rough", True), bsdf.inputs["Roughness"])
        nm = t.nodes.new("ShaderNodeNormalMap")
        nm.uv_map = "bake"
        t.links.new(pic("normal", True), nm.inputs["Color"])
        t.links.new(nm.outputs[0], bsdf.inputs["Normal"])
        if os.path.exists(os.path.join(folder, "main_glow.npy")):
            t.links.new(pic("glow", False), bsdf.inputs["Emission Color"])
            bsdf.inputs["Emission Strength"].default_value = 1.5
        for o in mesh_objects():
            if "bake" in o.data.uv_layers:
                for i in range(len(o.data.materials)):
                    o.data.materials[i] = m
    world = bpy.data.worlds.new("light")
    scene.world = world
    world.use_nodes = True
    bg = next(n for n in world.node_tree.nodes if n.type == "BACKGROUND")
    if hdri:
        env = world.node_tree.nodes.new("ShaderNodeTexEnvironment")
        env.image = bpy.data.images.load(hdri)
        world.node_tree.links.new(env.outputs[0], bg.inputs["Color"])
        bg.inputs["Strength"].default_value = light
    else:
        bg.inputs["Color"].default_value = (0.35, 0.4, 0.45, 1)
        bg.inputs["Strength"].default_value = 0.6 * light
        for k, (at, power) in enumerate([((1.5, -1.8, 2.2), 60), ((-2.0, -0.8, 1.2), 25), ((0.3, 2.0, 2.0), 40)]):
            l = bpy.data.lights.new(f"l{k}", "AREA")
            l.energy, l.size = power * light, 1.0
            lo = link(bpy.data.objects.new(f"l{k}", l))
            look_at(lo, at, (0, 0, 0))
    if floor is not None:
        bpy.ops.mesh.primitive_plane_add(size=20, location=(0, 0, floor))
        f = bpy.context.object
        f["skip"] = 1
        fm = bpy.data.materials.new("floor")
        fm.use_nodes = True
        next(n for n in fm.node_tree.nodes if n.type == "BSDF_PRINCIPLED").inputs["Base Color"].default_value = (0.18, 0.19, 0.2, 1)
        f.data.materials.append(fm)
    cam = link(bpy.data.objects.new("cam", bpy.data.cameras.new("cam")))
    cam.data.lens = lens
    cam.data.clip_start = 0.01
    scene.camera = cam
    scene.render.resolution_x, scene.render.resolution_y = size
    scene.cycles.samples = 16 if QUICK else samples
    scene.cycles.use_denoising = True
    scene.render.film_transparent = False
    scene.render.image_settings.file_format = "PNG"
    scene.view_settings.view_transform = "AgX"
    for word, (at, target) in views.items():
        look_at(cam, at, target)
        scene.render.filepath = os.path.join(folder, f"{name}-{word}.png")
        bpy.ops.render.render(write_still=True)
        print("HB picture", scene.render.filepath)
