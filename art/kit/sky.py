"""Makes the light of a room out of the six pictures that hbhall.sky() took: art/out/light-<name>.hba, read by src/Art/HallLight.cs.

    python art/kit/sky.py <folder in work> <name>

The file: "HBS1", pixels along an edge, the colour of the painted light, nine numbers a colour for the light from each side
(as the game's shader takes them), how much is left, and packed: all sizes of the six pictures, each size blurred twice as
wide as the one before, as the shader expects for things that are less and less polished.
"""
import os, struct, sys, zlib

import numpy as np

HERE = os.path.dirname(os.path.abspath(__file__))
WORK = os.environ.get("HB_WORK") or os.path.join(HERE, "..", "work")
OUT = os.environ.get("HB_OUT") or os.path.join(HERE, "..", "out")
SIDES = [((1, 0, 0), (0, 0, -1), (0, -1, 0)), ((-1, 0, 0), (0, 0, 1), (0, -1, 0)), ((0, 1, 0), (1, 0, 0), (0, 0, 1)),
         ((0, -1, 0), (1, 0, 0), (0, 0, -1)), ((0, 0, 1), (1, 0, 0), (0, -1, 0)), ((0, 0, -1), (-1, 0, 0), (0, -1, 0))]


def ways(n):
    """The direction of each pixel of the six pictures, and how much of the sphere it covers."""
    t = (np.arange(n) + 0.5) / n * 2 - 1
    u, v = np.meshgrid(t, t)
    d = np.stack([np.array(a)[None, None] + u[..., None] * np.array(r)[None, None] + v[..., None] * np.array(w)[None, None] for a, r, w in SIDES]).astype(np.float32)
    far = np.sqrt((d * d).sum(-1, keepdims=True))
    return (d / far).reshape(-1, 3), (4.0 / (n * n) / far[..., 0] ** 3).reshape(-1)


def half(a):
    n = a.shape[1] // 2
    return a.reshape(6, n, 2, n, 2, 3).mean((2, 4))


def shapes(d):
    x, y, z = d[:, 0], d[:, 1], d[:, 2]
    return np.stack([np.ones_like(x), y, z, x, x * y, y * z, 3 * z * z - 1, x * z, x * x - y * y], 1).astype(np.float64)


def soft_light(sides):
    """The nine numbers for the light that chalk gets from each side.

    The usual way to work them out swings below zero opposite a strong lamp, and the shader would turn that into light.
    Taking the finer numbers back costs a third of the light from above. So: the nine numbers that come closest to the truth
    and are nowhere below a little (Hildreth's way of solving it, one side after the other)."""
    way, share = ways(sides.shape[1])
    light = sides.reshape(-1, 3).astype(np.float64)
    to, weight = ways(12)
    true = np.stack([(np.maximum(way @ n, 0) * share) @ light for n in to]) / np.pi
    form = shapes(to)
    turned = np.linalg.inv(form.T @ (form * weight[:, None]))
    made = []
    for c in range(3):
        numbers = turned @ (form.T @ (weight * true[:, c]))
        least = 0.012 * true[:, c].max()
        steps = form @ turned
        size = (steps * form).sum(1)
        push = np.zeros(len(to))
        for _ in range(400):
            gap = least - form @ numbers
            if gap.max() < 1e-4 * true[:, c].max():
                break
            for i in np.flatnonzero((gap > 0) | (push > 0)):
                more = max(-push[i], (least - form[i] @ numbers) / size[i])
                push[i] += more
                numbers += steps[i] * more
        made.append(numbers)
    now = form @ np.array(made).T
    print(f"light from the sides: darkest {now.min(0).round(3)} (true {true.min(0).round(3)}), brightest {now.max(0).round(3)} (true {true.max(0).round(3)}), off by {np.sqrt(((now - true) ** 2).mean()):.3f}")
    return list(np.array(made).T)


def main(folder, name):
    z = np.load(os.path.join(WORK, folder, f"light-{name}.npz"))
    sharp, tint = z["sides"].astype(np.float32), z["tint"]
    edge = sharp.shape[1]
    small = [sharp]
    while small[-1].shape[1] > 1:
        small.append(half(small[-1]))
    sizes = [sharp]
    for k in range(1, len(small)):
        n = edge >> k
        source = small[min(max(0, k - 2), len(small) - 5)]  # Fine enough for the width of this blur.
        to, _ = ways(n)
        way, share = ways(source.shape[1])
        light, power = source.reshape(-1, 3), 2.0 ** (8 - k)
        made = np.empty((len(to), 3), np.float32)
        for i in range(0, len(to), 512):
            w = np.maximum(to[i:i + 512] @ way.T, 0) ** power * share[None]
            made[i:i + 512] = (w @ light) / w.sum(1, keepdims=True)
        sizes.append(made.reshape(6, n, n, 3))
    around = soft_light(small[max(0, len(small) - 6)])
    raw = np.concatenate([a.reshape(-1, 3) for a in sizes])
    top = np.maximum(raw.max(1), 1e-9)
    power = np.clip(np.ceil(np.log2(top)), -60, 60)
    v = np.clip(np.round(raw / 2.0 ** power[:, None] * 255), 0, 255).astype(np.uint8)  # red = byte * 2^(e - 136), e = power + 128
    planes = np.concatenate([v[:, 0], v[:, 1], v[:, 2], (power + 128).astype(np.uint8)])
    back = v * 2.0 ** (power[:, None] - 8)
    print(f"{name}: brightest {raw.max():.1f}, error {np.abs(back * 256 / 255 - raw).max() / raw.max():.4f}, from above {around[0] + around[1]}, from below {around[0] - around[1]}")
    pack = zlib.compressobj(9, zlib.DEFLATED, -15)
    body = pack.compress(planes.tobytes()) + pack.flush()
    path = os.path.join(OUT, f"light-{name}.hba")
    os.makedirs(OUT, exist_ok=True)
    with open(path, "wb") as f:
        f.write(b"HBS1" + struct.pack("<i", edge) + struct.pack("<3f", *tint) + struct.pack("<27f", *np.array(around).reshape(-1)) + struct.pack("<i", len(body)) + body)
    print(f"{path}: {os.path.getsize(path) // 1024} KB")


main(sys.argv[1], sys.argv[2])
