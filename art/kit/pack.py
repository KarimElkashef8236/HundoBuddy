"""Turns what a model script wrote (<work>/<name>/) into art/out/<name>.hba, the one file the plugin reads (src/Art/ArtFile.cs).

    python art/kit/pack.py <name> [name...]

The file: "HBA2", the length of the packed head, the head (deflate), then the pictures as they are (JPEG).
Pictures of a look: <set>.c colour (sRGB), <set>.d data (red: metal, green: roughness, blue: hollows), <set>.n bumps (x and y).
<set>.g glow, <light>.l light that is painted on with the second coordinates, <light>.o how open each place is (one for all moods).
Sets that repeat ("tiles") are made here from the free textures as <work>/<name>/tiles.json says.
How a look is set up beyond that comes from <work>/<name>/looks.json or the defaults below. Needs numpy and Pillow.
"""
import io, json, os, struct, sys, zlib

import numpy as np
from PIL import Image, ImageFile

ImageFile.MAXBLOCK = 1 << 24  # Grainy pictures need more room than it takes by itself.

CC0 = os.environ.get("HB_CC0") or ""
HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.environ.get("HB_WORK") or os.path.join(HERE, "..", "work")
OUT = os.environ.get("HB_OUT") or os.path.join(HERE, "..", "out")

# kind: 0 lit by the place it stands in, 1 shines by itself (glow), 2 glass, 3 its picture is the finished light, 4 shade over what lies under it
# keep: packed although no part of the model wears it (the game asks for it by name)
# light: the picture of light on it (a star in it stands for the name of the room's light); mirrors, rim, sharpest: see ModelFile.Look
DEFAULTS = {"main": {"kind": 0, "set": "main"}, "light": {"kind": 1, "set": "", "color": [1.0, 0.50, 0.06, 0.55]}}


def srgb(x):
    x = np.clip(x, 0, 1)
    return np.where(x <= 0.0031308, x * 12.92, 1.055 * np.power(x, 1 / 2.4) - 0.055)


def load(folder, name):
    path = os.path.join(folder, name + ".npy")
    return np.load(path).astype(np.float32) / 65535 if os.path.exists(path) else None


def shrink(a, factor):
    if factor <= 1:
        return a
    h, w = a.shape[0] // factor, a.shape[1] // factor
    return a.reshape(h, factor, w, factor, a.shape[2]).mean((1, 3))


def jpeg(a, quality, sharp):
    # Blender's first row is the lowest one, a JPEG's is the highest.
    img = Image.fromarray((np.clip(a[::-1], 0, 1) * 255 + 0.5).astype(np.uint8), "RGB")
    out = io.BytesIO()
    img.save(out, "JPEG", quality=quality, subsampling=0 if sharp else 2, optimize=True)
    return out.getvalue(), img.size


def pictures(folder, name, how):
    """One set of baked pictures -> {suffix: (bytes, size)}."""
    q = how.get("quality", 88)
    base, metal, rough, ao, normal, glow = (load(folder, f"{name}_{k}") for k in ("base", "metal", "rough", "ao", "normal", "glow"))
    made = {}
    if base is not None:
        made[name + ".c"] = jpeg(srgb(shrink(base, how.get("shrink", 1))), q, False)
    if rough is not None:
        ones = np.ones(rough.shape[:2], np.float32)
        data = np.stack([metal[..., 0] if metal is not None else ones * 0, rough[..., 0], ao[..., 0] if ao is not None else ones], axis=2)
        made[name + ".d"] = jpeg(shrink(data, how.get("shrink_data", 2)), how.get("quality_data", q - 4), True)
    if normal is not None and not how.get("flat"):
        n = shrink(normal, how.get("shrink_normal", how.get("shrink", 1)))
        v = n * 2 - 1
        v /= np.maximum(np.sqrt((v * v).sum(2, keepdims=True)), 1e-6)
        # Red and green hold x and y. Blue is left in the middle, so that the JPEG spends its bits on the two that count.
        n = np.stack([v[..., 0] * 0.5 + 0.5, v[..., 1] * 0.5 + 0.5, np.full(v.shape[:2], 0.5, np.float32)], axis=2)
        made[name + ".n"] = jpeg(n, how.get("quality_normal", 90), True)
    if glow is not None:
        made[name + ".g"] = jpeg(srgb(shrink(glow, how.get("shrink_glow", 2))), q, False)
    return made


def from_screen(x):
    return np.where(x <= 0.04045, x / 12.92, np.power((x + 0.055) / 1.055, 2.4))


def tile(folder, name, how):
    """One set of pictures that repeats, made from a free texture and written as <name>_base and so on, as if it came from a bake.

    how: from (folder in the textures), size (pixels), crop (share of its width that is used), tint (times, linear), grey (share of
    colour taken out), even (large patches taken out, so that it doesn't show how it repeats), contrast, bright (mean brightness,
    linear), metal (0 to 1), rough (a factor, or [lowest, highest]), bumps (strength of the relief), mix (width of the soft edges),
    rough_fine (for lacquer: only streaks along the picture's width and narrower than so many pixels are left in the roughness),
    pores ([how many, how dark]: thin short lines along the picture's width, as in mahogany)."""
    source = os.path.join(CC0, "textures", how["from"])
    files = {f.lower(): os.path.join(source, f) for f in os.listdir(source)}
    size = how.get("size", 512)

    def find(*words):
        for w in words:
            for f, p in sorted(files.items()):
                if w in f and f.endswith((".jpg", ".png", ".jpeg", ".webp", ".tif")):
                    return p
        return None

    def sized(a, wide, tall, way=Image.LANCZOS):
        return np.stack([np.asarray(Image.fromarray(a[..., i].astype(np.float32)).resize((wide, tall), way)) for i in range(a.shape[2])], axis=2)

    def read(path, grey=False):
        img = Image.open(path)
        img = img.convert("I") if img.mode.startswith("I") else img.convert("L" if grey else "RGB")
        a = np.asarray(img).astype(np.float32)
        a = a / (65535.0 if a.max() > 255 else 255.0)
        a = a[..., None] if a.ndim == 2 else a
        part = how.get("crop", 1.0)
        a = a[: int(a.shape[0] * part), : int(a.shape[1] * part)]
        return np.clip(sized(a, size, size), 0, 1)[::-1]

    def repeats(a):
        """A part of a picture doesn't repeat by itself: at its edges it is mixed with its own middle."""
        if how.get("crop", 1.0) >= 1.0 and not how.get("mix"):
            return a
        w = max(2, int(size * how.get("mix", 0.12)))
        for axis in (0, 1):
            from_edge = np.minimum(np.arange(size) + 0.5, size - np.arange(size) - 0.5)
            f = np.clip(from_edge / w, 0, 1)
            f = (f * f * (3 - 2 * f)).reshape((-1, 1, 1) if axis == 0 else (1, -1, 1))
            a = a * f + np.roll(a, size // 2, axis=axis) * (1 - f)
        return a

    def put(kind, a):
        np.save(os.path.join(folder, f"{name}_{kind}.npy"), (np.clip(a, 0, 1) * 65535 + 0.5).astype(np.uint16))

    base = repeats(from_screen(read(find("color", "diff", "albedo", "col"))))
    if how.get("grey"):
        base = base * (1 - how["grey"]) + base.mean(2, keepdims=True) * how["grey"]
    if how.get("even"):
        small = base.reshape(8, size // 8, 8, size // 8, 3).mean((1, 3))
        wide = sized(np.tile(small, (3, 3, 1)), size * 3, size * 3, Image.BICUBIC)[size:2 * size, size:2 * size]
        base = base * (1 + how["even"] * (base.mean((0, 1)) / np.maximum(wide, 1e-4) - 1))
    if how.get("contrast"):
        base = base.mean((0, 1)) + (base - base.mean((0, 1))) * how["contrast"]
    base = np.clip(base, 0, None)
    if how.get("pores"):
        dice, dark = np.random.default_rng(7), np.zeros((size, size), np.float32)
        for y, x, long, deep in zip(dice.integers(0, size, how["pores"][0]), dice.integers(0, size, how["pores"][0]),
                dice.integers(8, 21, how["pores"][0]), dice.uniform(0.35, 1.0, how["pores"][0])):
            at, k = (x + np.arange(long)) % size, (np.arange(long) + 0.5) / long
            dark[y, at] = np.maximum(dark[y, at], deep * np.minimum(1, 4 * k * (1 - k) * 1.6))
        base = base * (1 - how["pores"][1] * dark[..., None])
    if how.get("bright"):
        base = base * how["bright"] / max(1e-4, base.mean())
    put("base", base * np.array(how.get("tint", [1, 1, 1]), np.float32))
    path, want = find("rough"), how.get("rough", 1.0)
    rough = repeats(read(path, True)) if path else np.full((size, size, 1), 0.6, np.float32)
    if how.get("rough_fine"):
        def smooth(a, wide, axis):
            way = np.exp(-0.5 * (np.arange(-3 * wide, 3 * wide + 1) / wide) ** 2)
            return sum(np.roll(a, k - 3 * wide, axis) * w for k, w in enumerate(way / way.sum()))
        rough = smooth(rough, 8, 1)
        rough = rough - smooth(rough, int(how["rough_fine"]), 0)
    if isinstance(want, list):
        lowest, highest = np.percentile(rough, 2), np.percentile(rough, 98)
        rough = want[0] + (want[1] - want[0]) * np.clip((rough - lowest) / max(1e-3, highest - lowest), 0, 1)
    else:
        rough = rough * want
    put("rough", rough.repeat(3, 2))
    path = find("metal")
    metal = repeats(read(path, True)) if path and "metal" not in how else np.full((size, size, 1), how.get("metal", 0.0), np.float32)
    put("metal", metal.repeat(3, 2))
    path = find("_ao", "ambientocc", "occlusion")
    put("ao", (repeats(read(path, True)) if path else np.ones((size, size, 1), np.float32)).repeat(3, 2))
    path, bumps = find("normalgl", "nor_gl", "normal"), how.get("bumps", 1.0)
    if path and bumps > 0:
        n = repeats(read(path)) * 2 - 1
        n[..., :2] *= bumps
        n[..., 2] = np.maximum(n[..., 2], 0.05)
        n /= np.sqrt((n * n).sum(2, keepdims=True))
        put("normal", n * 0.5 + 0.5)


def grey_jpeg(a, quality):
    out = io.BytesIO()
    Image.fromarray((np.clip(a, 0, 1) * 255 + 0.5).astype(np.uint8)[::-1]).save(out, "JPEG", quality=quality, optimize=True)
    return out.getvalue(), (a.shape[1], a.shape[0])


def calmed(a, turns=3, share=0.10):
    """Takes the grain out of a picture of light: each pixel moves to the middle of its like neighbours, so edges stay."""
    for _ in range(turns):
        limit, total, weight = share * a + 0.003, np.zeros_like(a), np.zeros_like(a)
        for y in (-1, 0, 1):
            for x in (-1, 0, 1):
                n = np.roll(np.roll(a, y, 0), x, 1)
                w = np.exp(-((n - a) / limit) ** 2)
                total += n * w
                weight += w
        a = total / weight
    return a


def filled(a):
    """Places that no face uses (or only one that nobody can see) take the colour of what lies around them. Left black, they would
    creep into the edges of the faces beside them, in the packed picture and in its smaller sizes."""
    steps, there = [], (a.max(-1, keepdims=True) > 0).astype(np.float32)
    a = a.astype(np.float32) * there
    while a.shape[0] > 1:
        steps.append((a, there))
        n = a.shape[0] // 2
        share = there.reshape(n, 2, n, 2, 1).sum((1, 3))
        a = a.reshape(n, 2, n, 2, -1).sum((1, 3)) / np.maximum(share, 1)
        there = (share > 0).astype(np.float32)
    for finer, was in reversed(steps):
        a = finer + (1 - was) * a.repeat(2, 0).repeat(2, 1)
    return a


def light_pictures(folder, light, names, how, made):
    """<name>_light holds how much light falls on a place, and how open the place is. The first is stored for each mood as <name>.l,
    the second once for all of them and at half the size as <light without its star>.o. Both as a screen shows them: that keeps the dark parts smooth."""
    open_places = []
    for name in names:
        a = filled(load(folder, name + "_light"))
        made[name + ".l"] = grey_jpeg(srgb(shrink(calmed(a[..., :1]), how.get("shrink_light", 1)))[..., 0], how.get("quality_light", 90))
        open_places.append(a[..., 1:2])
    once = calmed(np.mean(open_places, axis=0))
    made[light.replace("*", "") + ".o"] = grey_jpeg(srgb(shrink(once, how.get("shrink_light", 1) * 2))[..., 0], 86)


class Out:
    def __init__(self):
        self.b = bytearray()

    def u8(self, v): self.b += struct.pack("<B", v)
    def u16(self, v): self.b += struct.pack("<H", v)
    def u32(self, v): self.b += struct.pack("<I", v)
    def i16(self, v): self.b += struct.pack("<h", v)
    def f(self, *v): self.b += struct.pack(f"<{len(v)}f", *v)

    def text(self, s):
        raw = s.encode("utf-8")
        self.u8(len(raw))
        self.b += raw


def octahedral(n, step=1):
    """A direction in two numbers of 16 bits. step: only multiples of it, which packs better. 128 is still a quarter of a degree."""
    n = n / np.maximum(np.abs(n).sum(1, keepdims=True), 1e-9)
    x, y, z = n[:, 0], n[:, 1], n[:, 2]
    fold = z < 0
    ox = np.where(fold, (1 - np.abs(y)) * np.where(x >= 0, 1, -1), x)
    oy = np.where(fold, (1 - np.abs(x)) * np.where(y >= 0, 1, -1), y)
    return np.clip(np.round(np.stack([ox, oy], 1) * 32767 / step) * step, -32767, 32767).astype(np.int16)


def square(n, t):
    """Tangents square to the normals. Corners of faces without any size on the picture have none: any direction will do."""
    n = n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-9)
    t = t - n * (t * n).sum(1, keepdims=True)
    length = np.linalg.norm(t, axis=1, keepdims=True)
    axis = np.where(np.abs(n[:, :1]) < 0.7, [[1.0, 0, 0]], [[0, 1.0, 0]])
    other = np.cross(n, axis)
    other /= np.maximum(np.linalg.norm(other, axis=1, keepdims=True), 1e-9)
    return n, np.where(length > 1e-3, t / np.maximum(length, 1e-9), other)


def columns(a):
    """Column by column, each as the step from the one before: that packs far better."""
    out = b""
    for k in range(a.shape[1]):
        c = a[:, k].astype(np.int64)
        d = np.diff(c, prepend=0) & 0xFFFF
        d = d.astype(np.uint16)
        out += (d & 255).astype(np.uint8).tobytes() + (d >> 8).astype(np.uint8).tobytes()
    return out


def sort_for_cache(corners, parts):
    """Corners in the order in which the triangles use them."""
    order, seen = [], np.full(len(corners), -1, np.int64)
    for p in parts:
        for i in p:
            if seen[i] < 0:
                seen[i] = len(order)
                order.append(i)
    return corners[np.array(order, np.int64)], [seen[p] for p in parts]


def pack(name):
    folder = os.path.join(WORK, name)
    model = json.load(open(os.path.join(folder, "model.json")))
    blob = open(os.path.join(folder, "mesh.bin"), "rb").read()
    looks = dict(DEFAULTS)
    path = os.path.join(folder, "looks.json")
    if os.path.exists(path):
        looks.update(json.load(open(path)))
    path = os.path.join(folder, "tiles.json")
    if os.path.exists(path):
        for key, how in json.load(open(path)).items():
            tile(folder, key, how)
    used = []
    for n in model["nodes"]:
        for look in n["looks"]:
            if look not in used:
                used.append(look)
    used += [look for look, how in looks.items() if how.get("keep") and look not in used]
    sets, made = {}, {}
    for look in used:
        word, _, light = look.partition("@")
        how = dict(looks.get(look) or looks.get(word) or {"kind": 0, "set": word})
        if light:
            how["light"] = light
        looks[look] = how
        if how.get("set") and how["set"] not in sets:
            sets[how["set"]] = pictures(folder, how["set"], how)
            made.update(sets[how["set"]])

    for look in used:
        light = looks[look].get("light", "")
        lights = [light] if light and "*" not in light else []
        if "*" in light:
            start, end = light.split("*")
            lights = [f[: -len("_light.npy")] for f in sorted(os.listdir(folder)) if f.startswith(start) and f.endswith(end + "_light.npy")]
        if light and light.replace("*", "") + ".o" not in made:
            light_pictures(folder, light, lights, looks[look], made)

    h, body = Out(), bytearray()
    h.u8(len(made))
    for key, (data, (w, ht)) in made.items():
        h.text(key)
        h.u16(w)
        h.u16(ht)
        h.u32(len(body))
        h.u32(len(data))
        body += data
    h.u8(len(used))
    for look in used:
        how = looks[look]
        h.text(look)
        h.u8(how.get("kind", 0))
        h.text(how.get("set") or "")
        h.f(*how.get("color", [1, 1, 1, 1]))
        h.f(how.get("shine", 1.0), how.get("bumps", 1.0), how.get("glow", 1.0), how.get("hollows", 0.6))
        h.u8(1 if how.get("cutout") else 0)
        h.text(how.get("light", ""))
        h.f(how.get("mirrors", 0.04), how.get("rim", 0.2), how.get("sharpest", 6.5))
    h.u16(len(model["meshes"]))
    before = None
    for m in model["meshes"]:
        lit = 12 + (4 if m["tinted"] else 0) if m.get("lit") else 0  # Where its second coordinates begin.
        wide = 12 + (4 if m["tinted"] else 0) + (2 if lit else 0)
        c = np.frombuffer(blob, np.float32, m["corners"] * wide, m["at"]).reshape(-1, wide)
        parts = [np.frombuffer(blob, np.uint32, p["count"], p["at"]) for p in m["parts"]]
        c, parts = sort_for_cache(c, parts)
        low, high = c[:, :3].min(0), c[:, :3].max(0)
        span = np.maximum(high - low, 1e-6)
        ulow, uhigh = c[:, 10:12].min(0), c[:, 10:12].max(0)
        uspan = np.maximum(uhigh - ulow, 1e-6)
        mine = (ulow.tobytes(), uspan.tobytes(), c[:, 10:12].tobytes(), [p.tobytes() for p in parts])
        alike = not lit and mine == before  # The same thing in another pose: its picture and its triangles are those of the shape before it.
        before = mine
        h.text(m["name"])
        h.u32(len(c))
        h.u8((1 if m["tinted"] else 0) | (2 if len(c) > 65535 else 0) | (4 if lit else 0) | (8 if alike else 0))
        h.f(*low, *span, *ulow, *uspan)
        lights = b""
        if lit:
            llow, lhigh = c[:, lit:lit + 2].min(0), c[:, lit:lit + 2].max(0)
            lspan = np.maximum(lhigh - llow, 1e-6)
            h.f(*llow, *lspan)
            lights = columns(np.round((c[:, lit:lit + 2] - llow) / lspan * 65535).astype(np.uint16))
        place = np.round((c[:, :3] - low) / span * 65535).astype(np.uint16)
        uv = np.round((c[:, 10:12] - ulow) / uspan * 65535).astype(np.uint16)
        normal, tangent = square(c[:, 3:6].astype(np.float64), c[:, 6:9].astype(np.float64))
        h.b += columns(place) + (b"" if alike else columns(uv)) + lights + columns(octahedral(normal, 128 if alike else 1)) + columns(octahedral(tangent, 128 if alike else 1))
        h.b += (c[:, 9] > 0).astype(np.uint8).tobytes()
        if m["tinted"]:
            h.b += np.clip(np.round(c[:, 12:16] * 255), 0, 255).astype(np.uint8).T.tobytes()
        if alike:
            continue
        h.u8(len(parts))
        for p in parts:
            h.u32(len(p))
            d = np.diff(p.astype(np.int64), prepend=0).astype(np.int32).view(np.uint32)
            z = ((d << 1) ^ np.where(d >> 31, 0xFFFFFFFF, 0).astype(np.uint32)).astype(np.uint32)
            h.b += b"".join(((z >> s) & 255).astype(np.uint8).tobytes() for s in (0, 8, 16, 24))
    h.u16(len(model["nodes"]))
    for n in model["nodes"]:
        h.text(n["name"])
        h.i16(n["parent"])
        h.f(*n["at"], *n["turn"], *n["size"])
        h.i16(n["mesh"])
        h.u8(len(n["looks"]))
        for look in n["looks"]:
            h.u8(used.index(look))
    z = zlib.compressobj(9, zlib.DEFLATED, -15)
    head = z.compress(bytes(h.b)) + z.flush()
    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(OUT, name + ".hba"), "wb") as f:
        f.write(b"HBA2" + struct.pack("<II", len(head), len(h.b)) + head + bytes(body))
    print(f"{name}: {os.path.getsize(os.path.join(OUT, name + '.hba')) // 1024} KB (shapes {len(head) // 1024}, "
          + ", ".join(f"{k} {len(v[0]) // 1024}" for k, v in made.items()) + f"), {model['triangles']} triangles")


for name in sys.argv[1:]:
    pack(name)
