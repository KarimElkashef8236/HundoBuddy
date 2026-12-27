"""The table tennis bat in your hand, seen from 30 cm: layered wood, a light tape around the edge, a flared handle, and five
kinds of rubber for each side.

Axes in the game: z out of the red side, y to the tip, the origin in the middle of the blade, as in TennisShapes. Nodes:
Blade      the wood and its tape
Handle     two shaped halves with a small lens. Under it Stripe, white so that a colour can be put over it (look "stripe")
RubberRed  one child for each kind: RedAllRound, RedSpinny, RedSlow, RedPimples, RedAnti. Show one of them.
RubberBlack  the same behind it: BlackAllRound and so on. The dark side is charcoal and has a rim that is lighter than itself.

A kind's sheet is only painted once, in grey. Its look puts the red or the dark over it. The smooth ones repeat a small picture
(29 mm across), so that the pimples under the sheet stay sharp from 25 cm: one picture for the whole sheet would have to be six
times as wide.
"""
import json, math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
import numpy as np
from hbkit import *
import hbkit

reset()
import gamekit
from gamekit import *

# In the look, so as the game wants them: as a screen shows them.
RED, DARK = (0.84, 0.135, 0.125), (0.27, 0.285, 0.31)
SHEET = 0.80  # The grey under both.


def sheet_mat(name, tone=1.0, rough=0.5):
    """The top of a rubber. What the smooth ones look like is in sheet_pictures."""
    c = SHEET * tone
    return Mat(name, (c, c, c), rough=rough, grain=0.05, grain_size=90, dirt=0)


APART, ACROSS, DOWN, POINTS = 0.0021, 14, 8, 256  # The pimples under a sheet, and so many in one of its pictures.
TILE = (ACROSS * APART, DOWN * APART * math.sqrt(3))


def sheet_pictures(folder, name, rough, tone=1.0, dots=0.0, press=0.0, speck=0.0, soft=0.0):
    """The small picture that a smooth sheet repeats. dots: how clearly the pimples under it show, press: how far they are pressed
    through it, speck: dust and wear in its shine, soft: a cloudy tone."""
    u, v = np.meshgrid((np.arange(POINTS) + 0.5) / POINTS * ACROSS, (np.arange(POINTS) + 0.5) / POINTS * DOWN)
    near = np.full(u.shape, 9.0)
    for shift in (0.0, 0.5):  # Every second row is set off by half.
        a, b = (u + shift) % 1 - 0.5, ((v + shift) % 1 - 0.5) * math.sqrt(3)
        near = np.minimum(near, np.hypot(a, b))
    step = np.clip((near - 0.22) / 0.16, 0, 1)
    dot = 1 - step * step * (3 - 2 * step)
    noise, luck = [], np.random.default_rng(len(name))
    for size in (1.2, 9.0):  # Fine and cloudy. Made of waves that fit in, so that it repeats.
        far = np.hypot(*np.meshgrid(np.fft.fftfreq(POINTS), np.fft.fftfreq(POINTS)))
        waves = np.fft.ifft2(np.fft.fft2(luck.standard_normal(u.shape)) * np.exp(-(far * size * math.pi) ** 2)).real
        noise.append(waves / waves.std())
    fine, cloud = noise
    base = SHEET * tone * (1 - 0.22 * dots * dot) * (1 + 0.012 * fine + soft * 0.05 * cloud)
    shine = rough + 0.05 * dots * dot + speck * (0.5 * fine + cloud) * 0.5
    high = press * dot + 0.03 * fine * (0.4 + soft)
    dx, dy = (np.roll(high, -1, 1) - np.roll(high, 1, 1)) / 2, (np.roll(high, -1, 0) - np.roll(high, 1, 0)) / 2
    normal = np.stack([-dx, -dy, np.ones_like(dx)], axis=2)
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)
    for kind, a in (("base", base), ("rough", shine), ("metal", np.zeros_like(base)), ("ao", np.ones_like(base))):
        np.save(os.path.join(folder, f"{name}_{kind}.npy"), (np.clip(a[..., None].repeat(3, 2), 0, 1) * 65535 + 0.5).astype(np.uint16))
    np.save(os.path.join(folder, f"{name}_normal.npy"), (np.clip(normal * 0.5 + 0.5, 0, 1) * 65535 + 0.5).astype(np.uint16))


def sponge_mat(name, color):
    return Mat(name, color, rough=0.9, grain=0.02, dirt=0)


# name: words on it, its sheet, the colour of the sponge
KINDS = {
    "AllRound": ("ALL ROUND", sheet_mat("allround"), (0.85, 0.50, 0.06)),
    "Spinny": ("SPIN", sheet_mat("spinny"), (0.05, 0.30, 0.62)),
    "Slow": ("SLOW", sheet_mat("slow"), (0.20, 0.55, 0.28)),
    "Pimples": ("LONG PIMPLES", sheet_mat("pimples"), (0.78, 0.36, 0.36)),
    "Anti": ("ANTI", sheet_mat("anti"), (0.34, 0.35, 0.38)),
}
# The smooth ones: tacky ones shine, slow ones hardly do, and anti is dull.
SMOOTH = {
    "AllRound": dict(rough=0.42, dots=0.55, press=0.35, speck=0.03),
    "Spinny": dict(rough=0.20, tone=0.95, dots=0.25, press=0.18, speck=0.03),
    "Slow": dict(rough=0.62, tone=1.08, dots=0.30, press=0.22, speck=0.04, soft=0.15),
    "Anti": dict(rough=0.86, tone=1.15, dots=0.10, press=0.05, speck=0.03, soft=0.25),
}
WORDS = Mat("words", (1.0, 1.0, 1.0), rough=0.35, grain=0, dirt=0)

# ---------- Wood ----------
blade = fuse("Blade", bat_blade(96))
wooden, band = bat_handle(mat("stripe"))
handle = fuse("Handle", wooden)
stripe = fuse("Stripe", [band])
stripe.parent = handle

# ---------- Rubbers, all on the red side at first ----------
SPACE, PIP, HEIGHT = 0.0035, 0.00092, 0.0014
BOTTOM = FACE - HEIGHT


def pimple(at, sides=6):
    """One pimple: a small cone."""
    x, z = at
    rows = [(PIP * 1.14, BOTTOM - 0.0001), (PIP * 0.78, FACE)]
    verts = [(x + r * math.sin(2 * math.pi * k / sides), y, z + r * math.cos(2 * math.pi * k / sides)) for r, y in rows for k in range(sides)]
    faces = [(r * sides + k, (r + 1) * sides + k, (r + 1) * sides + (k + 1) % sides, r * sides + (k + 1) % sides) for r in range(1) for k in range(sides)]
    return verts, [tuple(reversed(f)) for f in faces] + [tuple(range(sides, 2 * sides))]


def field():
    """Where the pimples stand: in rows, clear of the edge and of the printed strip."""
    edge = blade_edge(96, 0.0022, RUBBER_FROM + 0.0085)
    out, row, n = [], 0, len(edge)
    z = RUBBER_FROM + 0.0098
    while z < 0.09:
        cross = sorted(a[0] + (b[0] - a[0]) * (z - a[1]) / (b[1] - a[1]) for a, b in zip(edge, edge[1:] + edge[:1]) if (a[1] < z) != (b[1] < z))
        if len(cross) >= 2:
            half = (cross[-1] - cross[0]) / 2
            k = math.floor((half - PIP) / SPACE - (0.5 if row % 2 else 0.0))
            out += [((i + (0.5 if row % 2 else 0.0)) * SPACE, z) for i in range(-k - (1 if row % 2 else 0), k + 1)]
        z += SPACE * math.sqrt(3) / 2
        row += 1
    return out


reds, pips = {}, None
for kind, (words, sheet, sponge) in KINDS.items():
    under = sponge_mat("sponge" + kind, sponge)
    top = BOTTOM if kind == "Pimples" else FACE
    parts = bat_rubber(sheet, under, 96, 0.0004 if kind == "Pimples" else 0.0012, top)
    label = flat_text("label", words, 0.0052, WORDS, BOLD)
    label.data.transform(Matrix.Translation((0, 0.0042 + RUBBER_FROM, 0)))
    upright(label, top + 0.00005)
    parts.append(weigh(label, 0.5))
    weigh(parts[1], 0.35 if kind == "Pimples" else 0.1)
    reds[kind] = fuse("Red" + kind, parts)

# One pimple is painted, among its neighbours, and all the others take its picture.
places_of = field()
middle = min(places_of, key=lambda p: p[0] ** 2 + p[1] ** 2)
one = from_mesh("One", *pimple(middle), KINDS["Pimples"][1], smooth=65)
weigh(one, 3.0)
rest = []
for at in places_of:
    if at != middle:
        rest.append(pimple(at))


def many(name, those, material):
    verts, faces = [], []
    for v, f in those:
        faces += [tuple(i + len(verts) for i in face) for face in f]
        verts += v
    return from_mesh(name, verts, faces, material, smooth=65)


crowd = many("Crowd", rest, KINDS["Pimples"][1])
crowd["shades"] = 1

root_red, root_dark = empty("RubberRed"), empty("RubberBlack")
stuff = {"redsheet": Mat("redsheet", (0.5, 0.01, 0.01)), "darksheet": Mat("darksheet", (0.05, 0.05, 0.06))}
SHEETS = {m.material.name for _, m, _ in KINDS.values()}
SMOOTH_SHEETS = {KINDS[kind][1].material.name: kind for kind in SMOOTH}
for kind in SMOOTH:
    stuff["redsheet" + kind], stuff["darksheet" + kind] = Mat("redsheet" + kind, (0.5, 0.01, 0.01)), Mat("darksheet" + kind, (0.05, 0.05, 0.06))


def repeat_sheet(me, sheet):
    """The picture of a smooth sheet lies flat on it, as often as it takes."""
    layer = me.uv_layers.new(name="tile")
    source = me.uv_layers["bake"]
    for p in me.polygons:
        is_sheet = me.materials[p.material_index].name == sheet
        side = max(range(3), key=lambda k: abs(p.normal[k]))
        for i in p.loop_indices:
            x, y, z = me.vertices[me.loops[i].vertex_index].co
            at = (x, z) if side == 1 else (z, y) if side == 0 else (x, y)
            layer.uv[i].vector = (at[0] / TILE[0], at[1] / TILE[1]) if is_sheet else source.uv[i].vector


def spread():
    """After the painting: the pimples get the picture of the one, and every rubber a dark twin on the other side."""
    source = one.data.uv_layers["bake"]
    each = [tuple(source.uv[i].vector) for i in range(len(one.data.loops))]
    all_of_them = many("RedPimplesField", [pimple(at) for at in places_of], KINDS["Pimples"][1])
    simple_faces(all_of_them)
    assert len(all_of_them.data.loops) == len(each) * len(places_of)
    layer = all_of_them.data.uv_layers.new(name="bake")
    for i in range(len(all_of_them.data.loops)):
        layer.uv[i].vector = each[i % len(each)]
    all_of_them.parent = reds["Pimples"]
    for o in (one, crowd):
        bpy.data.objects.remove(o, do_unlink=True)
    for kind in SMOOTH:
        repeat_sheet(reds[kind].data, KINDS[kind][1].material.name)
    for o in list(reds.values()) + [all_of_them]:
        dark = o.copy()
        dark.data = o.data.copy()
        dark.name = dark.data.name = o.name.replace("Red", "Black")
        link(dark)
        for thing, colour in ((o, "redsheet"), (dark, "darksheet")):
            for k, m in enumerate(thing.data.materials):
                if m.name in SMOOTH_SHEETS:
                    thing.data.materials[k] = stuff[colour + SMOOTH_SHEETS[m.name]].material
                elif m.name in SHEETS:
                    thing.data.materials[k] = stuff[colour].material
                elif m.name == "words":
                    thing.data.materials[k] = WORDS_DARK.material if colour == "darksheet" else WORDS_RED.material
        if o is all_of_them:
            dark.parent = bpy.data.objects["BlackPimples"]
        else:
            o.parent, dark.parent = root_red, root_dark
    root_dark.rotation_euler = (0, 0, math.pi)


WORDS_RED, WORDS_DARK = Mat("wordsred", (1, 0.5, 0.45)), Mat("wordsdark", (0.6, 0.62, 0.65))


def tinted(color, **more):
    return {"kind": 0, "set": "main", "color": [*color, 1.0], "quality": 90, "quality_normal": 85, **more}


LOOKS = {"main": tinted((1, 1, 1)), "red": tinted(RED), "dark": tinted(DARK), "wordsred": tinted((1.0, 0.62, 0.58)), "wordsdark": tinted((0.66, 0.69, 0.73)),
         "stripe": tinted((0.16, 0.45, 0.66))}
MATERIALS = {"redsheet": "red", "darksheet": "dark", "wordsred": "wordsred", "wordsdark": "wordsdark", "stripe": "stripe"}
for kind in SMOOTH:
    for word, color in (("red", RED), ("dark", DARK)):
        LOOKS[word + kind] = tinted(color, set="sheet" + kind, quality=88, quality_normal=84)
        MATERIALS[word + "sheet" + kind] = word + kind


def share_shapes(folder):
    """The dark twins are the red ones over again. The file holds their shape once, and each has its own looks."""
    path = os.path.join(folder, "model.json")
    with open(path) as f:
        model = json.load(f)
    at = {n["name"]: n for n in model["nodes"]}
    for name, node in at.items():
        if name.startswith("Black"):
            red = at["Red" + name[5:]]
            assert [look.replace("red", "dark") for look in red["looks"]] == node["looks"], name
            assert model["meshes"][red["mesh"]]["corners"] == model["meshes"][node["mesh"]]["corners"], name
            node["mesh"] = red["mesh"]
    used = sorted({n["mesh"] for n in model["nodes"] if n["mesh"] >= 0})
    for n in model["nodes"]:
        n["mesh"] = used.index(n["mesh"]) if n["mesh"] >= 0 else -1
    model["meshes"] = [model["meshes"][k] for k in used]
    model["triangles"] = sum(p["count"] for m in model["meshes"] for p in m["parts"]) // 3
    with open(path, "w") as f:
        json.dump(model, f, indent=1)


def show(kind):
    for k in KINDS:
        for side in ("Red", "Black"):
            for part in ("", "Field"):
                o = bpy.data.objects.get(side + k + part)
                if o:
                    o.hide_render = k != kind


VIEWS = {"red": ((-0.09, 0.30, 0.05), (0, 0, -0.03)), "dark": ((-0.10, -0.29, 0.06), (0, 0, -0.03)), "edge": ((0.17, 0.09, 0.06), (0.05, 0, 0.0)),
         "neck": ((-0.05, 0.13, -0.03), (0.0, 0, -0.075)), "handle": ((-0.12, 0.14, -0.16), (0, 0, -0.12))}


if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "bat")
    os.makedirs(folder, exist_ok=True)
    for o in (*reds.values(), one):
        o.data.uv_layers.new(name="bake")
    spread()
    for kind in KINDS:
        show(kind)
        views = VIEWS if kind in ("AllRound", "Pimples") else {k: VIEWS[k] for k in ("red", "dark")}
        preview(folder, {f"{kind}-{k}": v for k, v in views.items()}, baked=False, name="shape", lens=42)
        for o in [o for o in bpy.context.scene.objects if o.type in ("LIGHT", "CAMERA")]:
            bpy.data.objects.remove(o, do_unlink=True)
else:  # Without pictures: only the packed file has the sheets as the game shows them.
    folder = gamekit.finish("bat", [blade, handle, stripe, one, *reds.values()], size=1024, samples=96, apart=[*list(reds.values())[:3], reds["Anti"], handle], after=spread,
                            looks=LOOKS, materials=MATERIALS, ao_distance=0.02)
    share_shapes(folder)
    for kind, how in SMOOTH.items():
        sheet_pictures(folder, "sheet" + kind, **how)
