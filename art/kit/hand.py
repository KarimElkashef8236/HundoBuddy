"""A right hand in a glove, worked out from its bones, for art/models/gloves.py. Only numpy.

Axes as in the game: x to the thumb, y out of the palm, z along the fingers, 0 on the palm, in millimetres here.
The skin is one net of 28 columns around the hand that parts into four fingers of 10 sides, with the thumb set into a hole at
the side. Every pose has the same corners in the same order, so all of them share one unwrapping and one sheet of pictures.

rest() makes the flat hand that is painted. posed(pose) bends it: at a joint the outer side goes round in an arc, and on the
inner side both halves meet in a crease, instead of going through each other. fit() finds a pose whose fingers touch a thing.
"""
import math

import numpy as np

SIDES = 10
AROUND = np.radians(np.arange(SIDES) * 36.0)  # 0: towards the thumb, 90: the palm's side, 270: the back.


def unit(v):
    v = np.asarray(v, float)
    return v / np.linalg.norm(v, axis=-1, keepdims=True)


def frame(along, pad):
    """The axes of a bone as columns: to its side, out of its pad, along it."""
    d = unit(along)
    n = np.asarray(pad, float)
    n = unit(n - d * (n @ d))
    return np.stack([np.cross(n, d), n, d], 1)


def turned(axis, degrees):
    a, (x, y, z) = math.radians(degrees), unit(axis)
    k = np.array([[0, -z, y], [z, 0, -x], [-y, x, 0]])
    return np.eye(3) + math.sin(a) * k + (1 - math.cos(a)) * k @ k


def part_of(turn, share):
    """Part of a turning about the same axis. share: one number for each point."""
    angle = math.acos(np.clip((np.trace(turn) - 1) / 2, -1, 1))
    share = np.asarray(share, float)
    if angle < 1e-6:
        return np.repeat(np.eye(3)[None], share.size, 0)
    k = (turn - turn.T) / (2 * math.sin(angle))
    a = (share * angle).reshape(-1, 1, 1)
    return np.eye(3)[None] + np.sin(a) * k[None] + (1 - np.cos(a)) * (k @ k)[None]


def smooth(x, a, b):
    t = np.clip((np.asarray(x, float) - a) / (b - a), 0, 1)
    return t * t * (3 - 2 * t)


# ---------- Bones ----------

class Bone:
    """A finger. at: its knuckle. long: its three bones, the last one to the end of the tip. round: how thick it is, by the way along."""

    def __init__(self, at, way, pad, long, round_, k=(5.5, 5.5, 4.6)):
        self.at, self.long, self.rest = np.array(at, float), np.array(long, float), frame(way, pad)
        self.first, self.second, self.end = long[0], long[0] + long[1], sum(long)
        self.round, self.k = round_, k

    def thick(self, h):
        x, y = zip(*self.round)
        return np.interp(h, x, y)


def finger(at, spread, long, base):
    a = math.radians(spread)
    b, c, d = long[0], long[0] + long[1], sum(long)
    r = lambda s: base * s
    bone = Bone(at, (math.sin(a), 0, math.cos(a)), (0, 1, 0), long,
                [(-20, r(1.16)), (0, r(1.15)), (9, r(1.10)), (18, r(1.03)), (b * 0.70, r(0.965)), (b - 5, r(0.985)), (b, r(1.0)), (b + 5, r(0.975)), ((b + c) / 2, r(0.915)),
                 (c - 4, r(0.905)), (c, r(0.915)), (c + 4, r(0.895)), (d - 7, r(0.875)), (d, r(0.87))])
    bone.spread = spread
    return bone


FINGERS = [finger((28.0, -13.5, 20.0), 5, (43.0, 25.0, 22.5), 9.5), finger((8.6, -14.2, 23.5), 0.5, (46.5, 29.0, 23.5), 9.7),
           finger((-11.0, -13.2, 18.5), -4.5, (43.0, 27.0, 23.5), 9.2), finger((-29.0, -11.0, 9.0), -11, (34.5, 20.0, 21.0), 8.3)]
THUMB = Bone((17.0, -13.0, -41.0), (0.62, 0.26, 0.74), (-0.60, 0.75, 0.24), (46.0, 33.0, 30.0),
             [(0, 14.5), (20, 14.0), (32, 12.4), (40, 11.4), (46, 11.3), (52, 10.9), (64, 10.2), (74, 10.3), (79, 10.4), (84, 10.2), (100, 9.9), (109, 9.6)], (6, 6, 5.5))
WRIST = np.array([0.0, -15.5, -55.0])


def ring_of(bone, h, scale=1.0, around=AROUND):
    """The points around a finger at a place along it, in its own axes. The pad of the tip is full, and the nail's side flat."""
    r = bone.thick(h) * scale
    tip = smooth(h, bone.second + 1, bone.second + 9)
    c, s = np.cos(around), np.sin(around)
    x = r * c * (1.0 + 0.03 * tip)
    y = np.where(s > 0, r * s * (1.0 + 0.05 * tip), r * s * (0.93 - 0.10 * tip))
    return np.stack([x, y, np.full(len(around), float(h))], 1)


class Skin:
    """The net: places in the flat hand, faces, and for every corner what moves it."""

    def __init__(self):
        self.v, self.faces, self.owners, self.rows, self.grip = [], [], [], [], []
        self.of, self.tips = [], []  # Which part of the hand each face belongs to: 0 to 3 fingers, 4 thumb, 5 palm.

    def corner(self, at, owners=()):
        """owners: [(finger 0 to 3 or 4 for the thumb, share)]; none: the palm."""
        self.v.append(np.asarray(at, float))
        self.owners.append(list(owners))
        return len(self.v) - 1

    def band(self, a, b, part, closed=True, skip=()):
        n = len(a)
        for i in range(n if closed else n - 1):
            if i not in skip:
                j = (i + 1) % n
                self.faces.append((a[i], a[j], b[j], b[i]))
                self.of.append(part)

    def opened(self, places):
        """Bent far enough, the skin folds through itself in a crease, and a triangle looks into the hand. Its corners move
        towards their neighbours until it looks out again: mostly by less than 2 mm, and never the tips."""
        near = [set() for _ in places]
        for f in self.faces:
            for a, b in zip(f, (*f[1:], f[0])):
                near[a].add(b)
                near[b].add(a)
        near = [np.array(sorted(n)) for n in near]
        # Both ways to cut each square, because Blender chooses.
        tris = np.array([t for f in self.faces for t in ((f[0], f[1], f[2]), (f[0], f[2], f[3]), (f[1], f[2], f[3]), (f[1], f[3], f[0]))])
        out = places.copy()
        for _ in range(120):
            a, b, c = out[tris[:, 0]], out[tris[:, 1]], out[tris[:, 2]]
            side = np.cross(b - a, c - a)
            normal = np.zeros_like(out)
            for i in range(3):
                np.add.at(normal, tris[:, i], side)
            normal /= np.maximum(np.linalg.norm(normal, axis=1), 1e-9)[:, None]
            side /= np.maximum(np.linalg.norm(side, axis=1), 1e-9)[:, None]
            folded = np.unique(tris[(side * normal[tris].sum(1)).sum(1) <= 0.02])
            if not len(folded):
                break
            out[folded] += (np.array([out[near[n]].mean(0) for n in folded]) - out[folded]) * 0.1
        return out


def rest():
    skin = Skin()
    place = lambda f, local: f.at + local @ f.rest.T
    # The columns: 0 the thumb's side, 1 to 13 the palm, 14 the outer side, 15 to 27 the back. Each has one or two fingers and its place on them.
    columns = [[(0, 0)]]
    for i in range(4):
        columns += [[(i, 1)] if i == 0 else [(i - 1, 4), (i, 1)], [(i, 2)], [(i, 3)]]
    columns += [[(3, 4)], [(3, 5)], [(3, 6)]]
    for i in (3, 2, 1, 0):
        columns += [[(i, 7)], [(i, 8)], [(i, 9)] if i == 0 else [(i, 9), (i - 1, 6)]]
    assert len(columns) == 28

    def knuckles(h, valley_palm, valley_back):
        """A row across all four fingers. valley: how deep it goes in between, 1 is not at all."""
        out = []
        for c, those in enumerate(columns):
            points = []
            for i, k in those:
                local = ring_of(FINGERS[i], h)[k]
                if len(those) == 2 or c in (1, 13, 15, 27):
                    r = FINGERS[i].thick(h)
                    local[1] = r * valley_palm if local[1] > 0 else -0.93 * r * valley_back
                    if len(those) == 1:
                        local[0] *= 0.93
                points.append(place(FINGERS[i], local))
            out.append(np.mean(points, 0))
        return np.array(out)

    near = knuckles(-10.0, 0.93, 0.84)
    # Around the wrist.
    turn = np.array([0.0] + list(np.linspace(20, 160, 13)) + [180.0] + list(np.linspace(200, 340, 13)))
    c, s = np.cos(np.radians(turn)), np.sin(np.radians(turn))
    oval = lambda wide, deep, z: np.stack([wide * np.sign(c) * np.abs(c) ** 0.9, WRIST[1] + deep * np.sign(s) * np.abs(s) ** 0.9, np.full(28, z)], 1)
    start = oval(27.5, 19.0, -53.0)

    def bulge(p):
        """The balls of the thumb and of the little finger, and the hollow between them."""
        x, z, palm = p[:, 0], p[:, 2], smooth(p[:, 1], -14, -4)
        hill = 10.5 * np.exp(-((x - 21) / 15) ** 2 - ((z + 24) / 21) ** 2) + 7.0 * np.exp(-((x + 24) / 13) ** 2 - ((z + 22) / 26) ** 2)
        hill -= 2.6 * np.exp(-((x + 1) / 9) ** 2 - ((z + 6) / 20) ** 2)
        side = 2.5 * np.exp(-((z + 20) / 22) ** 2) * smooth(-x, 24, 34)
        back = (1 - palm) * 1.6 * np.exp(-((x - 2) / 26) ** 2 - ((z + 14) / 24) ** 2)
        return p + np.stack([-side, palm * hill - back, np.zeros(len(x))], 1)

    rows = []

    def row(points, owners=None):
        rows.append([skin.corner(points[c], owners[c] if owners else ()) for c in range(28)])
        return rows[-1]

    row(oval(24.0, 18.0, -68.0))
    row(start)
    for share in (0.10, 0.31, 0.52, 0.75):  # The third to the last of these and the edge of the hole for the thumb.
        soft = smooth(share, 0, 1) * 0.5 + share * 0.5
        p = start + (near - start) * np.array([soft, soft, share])
        row(bulge(p))
    mine = [[(i, 1.0 / len(those)) for i, _ in those] for those in columns]
    row(near, mine)
    row(knuckles(0.0, 0.84, 0.74), mine)
    row(knuckles(9.0, 0.72, 0.62), mine)
    # The web. Between two fingers it runs from the back over a middle point to the palm.
    web = knuckles(18.0, 0.60, 0.52)
    for c, those in enumerate(columns):
        if len(those) == 2:
            web[c] = np.mean([place(FINGERS[i], np.array([ring_of(FINGERS[i], 18)[k][0], 5.4 if c < 14 else -5.6, 18.5 if c < 14 else 14.5])) for i, k in those], 0)
    web_row = row(web, mine)
    middles = [skin.corner(np.mean([place(FINGERS[i], np.array([ring_of(FINGERS[i], 20)[5][0], -0.3, 20.5])), place(FINGERS[i + 1], np.array([ring_of(FINGERS[i + 1], 20)[0][0], -0.3, 20.5]))], 0),
                           [(i, 0.5), (i + 1, 0.5)]) for i in range(3)]
    hole = {(2, 27), (2, 0), (3, 27), (3, 0), (4, 27), (4, 0)}  # Row, column.
    for r in range(len(rows) - 1):
        skin.band(rows[r], rows[r + 1], 5, skip=[c for k, c in hole if k == r])

    # The fingers.
    for i, f in enumerate(FINGERS):
        base = []
        for k in range(SIDES):
            if k == 0:
                base.append(web_row[0] if i == 0 else middles[i - 1])
            elif k == 5:
                base.append(web_row[14] if i == 3 else middles[i])
            else:
                base.append(web_row[next(c for c, those in enumerate(columns) if (i, k) in those)])
        rings(skin, f, i, base, [f.first * 0.66, f.first - f.k[1], f.first, f.first + f.k[1], f.second - f.k[2], f.second, f.second + f.k[2]])

    # The thumb, from the hole.
    r0, r1, r2, r3 = rows[2], rows[3], rows[4], rows[5]
    edge = [r0[27], r0[0], r0[1], r1[1], r2[1], r3[1], r3[0], r3[27], r2[27], r1[27]]
    at = (np.array([skin.v[e] for e in edge]) - THUMB.at) @ THUMB.rest
    middle = at.mean(0)
    seen = np.unwrap(np.arctan2(at[:, 1] - middle[1], at[:, 0] - middle[0]))
    if seen[-1] < seen[0]:
        edge, at, seen = edge[::-1], at[::-1], np.unwrap(seen[::-1])
    best = min(range(SIDES), key=lambda n: np.sum(1 - np.cos(np.roll(seen, -n) - AROUND)))
    edge, at = edge[best:] + edge[:best], np.roll(at, -best, 0)
    for e in edge:
        skin.owners[e] = [(4, 1.0)]
    first = edge
    web = np.clip(-np.cos(AROUND), 0, 1) ** 2  # The skin that spans to the first finger.
    for mix, h, wide, more in ((0.52, 33.0, 1.06, 5.0), (0.10, 40.5, 1.08, 4.0)):
        root = mix * at + (1 - mix) * ring_of(THUMB, h, wide)
        root[:, 0] -= more * web
        ring = [skin.corner(place(THUMB, p), [(4, 1.0)]) for p in root]
        skin.band(first, ring, 4)
        first = ring
    rings(skin, THUMB, 4, first, [THUMB.first, THUMB.first + THUMB.k[1], THUMB.second - THUMB.k[2], THUMB.second, THUMB.second + THUMB.k[2]])
    skin.edge = edge
    skin.v = np.array(skin.v)
    # Around the root of the thumb nothing but smoothing gives a soft fold. How much each corner takes part, and its neighbours.
    count = len(skin.v)
    near = [set() for _ in range(count)]
    for f in skin.faces:
        for a, b in zip(f, f[1:] + f[:1]):
            near[a].add(b)
            near[b].add(a)
    soft = np.zeros(count)
    inner = [n for n in range(count) if skin.owners[n] == [(4, 1.0)] and n not in edge][:2 * SIDES]
    soft[inner[:SIDES]], soft[inner[SIDES:]], soft[edge] = 0.6, 0.22, 0.55
    for r in range(1, 7):
        for c in (25, 26, 2, 3):
            soft[rows[r][c]] = max(soft[rows[r][c]], 0.30 if c in (26, 2) else 0.12)
    soft[rows[6][27]] = soft[rows[6][0]] = soft[rows[6][1]] = 0.3
    skin.soft = [(n, np.array(sorted(near[n])), soft[n]) for n in range(count) if soft[n] > 0]
    skin.palm_rows, skin.columns = rows, columns
    return skin


def rings(skin, bone, part, base, ways):
    """A finger's rings from one that is there already to its closed tip."""
    last = base
    ends = [(bone.end - 7.6, 1.0), (bone.end - 3.6, 0.84), (bone.end - 0.95, 0.47)]
    for h, scale in [(w, 1.0) for w in ways] + ends:
        ring = [skin.corner(bone.at + bone.rest @ p, [(part, 1.0)]) for p in ring_of(bone, h, scale)]
        skin.band(last, ring, part)
        last = ring
    tip = skin.corner(bone.at + bone.rest @ np.array([0, 0.3, bone.end]), [(part, 1.0)])
    skin.tips.append(tip)
    for k in range(0, SIDES, 2):  # Five squares close it.
        skin.faces.append((last[k], last[k + 1], last[(k + 2) % SIDES], tip))
        skin.of.append(part)


# ---------- Bending ----------

def bend(v, h, h0, joint, degrees, k):
    """One joint. v out of the pad and h along the finger as they are, h0 as it was in the flat hand."""
    a = math.radians(degrees)
    if abs(a) < 1e-5:
        return v, h
    rel, rel0 = h - joint, h0 - joint
    near = np.abs(rel0) < 2.6 * k
    crease = np.maximum(v * math.copysign(1, a), 0) * math.tan(min(abs(a), 2.3) / 2) * 0.93
    middle = np.abs(rel0) < 0.25 * k
    keep = lambda x: np.where(near & ~middle, np.where(x > crease, x, crease + 0.12 * (x - crease)), x)
    rel = np.where(rel0 < 0, -keep(-rel), keep(rel))
    v = np.where(middle & (v * a > 0), v * (1 + 0.85 * (1 / math.cos(min(abs(a), 2.3) / 2) - 1)), v)
    t = a * smooth(rel0, -k * 1.02, k * 1.02)
    c, s = np.cos(t), np.sin(t)
    return v * c + rel * s, joint + rel * c - v * s


def moved(bone, p, spread, angles, roll=0.0, at=None, axes=None):
    """Points of a finger. angles: knuckle, middle joint, last joint. at, axes: the bone's own place, if it isn't the one at rest."""
    local = (p - bone.at) @ bone.rest
    u, v, h0 = local.T
    h = h0.copy()
    if roll:
        t = np.radians(roll) * smooth(h0, 2, 22)
        u, v = u * np.cos(t) - v * np.sin(t), u * np.sin(t) + v * np.cos(t)
    v, h = bend(v, h, h0, bone.second, angles[2], bone.k[2])
    v, h = bend(v, h, h0, bone.first, angles[1], bone.k[1])
    if len(angles) == 3 and at is None:
        v, h = bend(v, h, h0, 0.0, angles[0], 9.0)
        t = np.radians(spread - bone.spread) * smooth(h0, -9, 9)  # Towards the thumb.
        u, h = u * np.cos(t) + h * np.sin(t), h * np.cos(t) - u * np.sin(t)
        return bone.at + np.stack([u, v, h], 1) @ bone.rest.T
    return at + np.stack([u, v, h], 1) @ axes.T


class Pose:
    """fingers: for each (sideways, knuckle, middle joint, last joint) in degrees, from the first to the little one.
    thumb: (way of its first bone, way of its pad, middle joint, last joint). cup: how far the outer edge of the hand comes round.
    wrist: how far the cuff is bent (to the palm, to the thumb). place: turning and shift from the hand's axes to those of the thing."""

    def __init__(self, fingers, thumb, cup=0.0, wrist=(0.0, 0.0), turn=None, shift=(0, 0, 0), rolls=(0, 0, 0, 0)):
        self.fingers, self.thumb, self.cup, self.wrist, self.rolls = [list(f) for f in fingers], thumb, cup, wrist, list(rolls)
        self.turn, self.shift = np.eye(3) if turn is None else np.asarray(turn, float), np.asarray(shift, float)

    def out(self, p):
        return p @ self.turn.T + self.shift

    def cupped(self, p, x):
        t = np.radians(self.cup) * np.clip((FINGERS[1].at[0] - x) / 38.0, 0, 1.2) * smooth(p[:, 2], -50, 0)
        y, dx = p[:, 1] - FINGERS[1].at[1], p[:, 0] - FINGERS[1].at[0]
        return np.stack([FINGERS[1].at[0] + dx * np.cos(t) + y * np.sin(t), FINGERS[1].at[1] - dx * np.sin(t) + y * np.cos(t), p[:, 2]], 1)

    def finger(self, i, p):
        f = FINGERS[i]
        done = moved(f, p, self.fingers[i][0], self.fingers[i][1:], self.rolls[i])
        return self.cupped(done, np.full(len(p), f.at[0]))

    def thumbs(self, p, share):
        way, pad, middle, last = self.thumb
        turn = frame(way, pad) @ THUMB.rest.T
        bent = moved(THUMB, p, 0, (0, middle, last), at=THUMB.at, axes=THUMB.rest)
        return THUMB.at + np.einsum("nij,nj->ni", part_of(turn, share), bent - THUMB.at)

    def cuffs(self):
        """How the cuff is turned about the wrist."""
        return turned((1, 0, 0), self.wrist[0]) @ turned((0, 1, 0), self.wrist[1])

    def skin(self, skin):
        out = np.zeros_like(skin.v)
        palm = np.array([not o for o in skin.owners])
        p = skin.v
        root = THUMB.at + THUMB.rest @ np.array([0, 0, 16.0])
        pull = 0.45 * np.exp(-(np.linalg.norm(p - root, axis=1) / 24.0) ** 2)
        out[palm] = self.cupped(self.thumbs(p[palm], pull[palm]), p[palm][:, 0])
        for i in range(4):
            those = [(n, w) for n, o in enumerate(skin.owners) for k, w in o if k == i]
            n, w = np.array([a for a, _ in those]), np.array([b for _, b in those])
            out[n] += self.finger(i, p[n]) * w[:, None]
        mine = np.array([n for n, o in enumerate(skin.owners) if o and o[0][0] == 4])
        h = ((p[mine] - THUMB.at) @ THUMB.rest)[:, 2]
        share = np.where(np.isin(mine, skin.edge), pull[mine], np.clip(smooth(h, 0, 34), 0.5, 1))
        out[mine] = self.thumbs(p[mine], share)
        for _ in range(4):
            out[[n for n, _, _ in skin.soft]] = np.array([out[n] * (1 - w) + out[k].mean(0) * w for n, k, w in skin.soft])
        # The wrist goes with the cuff.
        w = smooth(-p[:, 2], 42, 66)
        out = WRIST + np.einsum("nij,nj->ni", part_of(self.cuffs(), w), out - WRIST)
        return self.out(out)

    def bones(self):
        """Balls along the bones: part (0 to 3, thumb 4), how far along (0 to 3), middles, radii."""
        middles = []
        for i, (bone, h, p) in enumerate(BALLS):
            middles.append(self.finger(i, p) if i < 4 else self.thumbs(p, np.ones(len(p))))
        return BALL_PART, BALL_WAY, self.out(np.concatenate(middles)), BALL_THICK


BALLS = []
for _f in FINGERS + [THUMB]:
    _h = np.concatenate([np.linspace(4 if _f is not THUMB else 30, _f.first, 4), np.linspace(_f.first, _f.second, 4)[1:], np.linspace(_f.second, _f.end - _f.thick(_f.end - 5), 4)[1:]])
    BALLS.append((_f, _h, _f.at + _h[:, None] * _f.rest[:, 2]))
BALL_PART = np.repeat(np.arange(5), 10)
BALL_WAY = np.concatenate([np.interp(h, [0, f.first, f.second, f.end], [0, 1, 2, 3]) for f, h, _ in BALLS])
BALL_THICK = np.concatenate([f.thick(h) for f, h, _ in BALLS])


# ---------- Finding a grip ----------

def fit(pose, wish, free, steps=40, ease=0.02):
    """Least squares: moves the numbers named in free ([(name, index or None, how stiff)]) until wish(pose) is as small as it gets."""
    def get():
        return np.array([value(pose, name, k) for name, k, _ in free])

    def put(x):
        for (name, k, _), v in zip(free, x):
            store(pose, name, k, float(v))

    start = get()
    stiff = np.array([s for _, _, s in free])

    def far(x):
        put(x)
        return np.concatenate([np.asarray(wish(pose), float), (x - start) * stiff])

    x, damp = start.copy(), ease
    now = far(x)
    for _ in range(steps):
        jac = np.stack([(far(x + np.eye(len(x))[k] * 0.05) - now) / 0.05 for k in range(len(x))], 1)
        for _ in range(6):
            step = np.linalg.solve(jac.T @ jac + damp * np.diag(np.maximum(np.diag(jac.T @ jac), 1e-4)), -jac.T @ now)
            then = far(x + step)
            if then @ then < now @ now:
                done = now @ now - then @ then < 1e-5
                x, now, damp = x + step, then, damp * 0.4
                break
            damp *= 4
        else:
            break
        if done:
            break
    put(x)
    return float(now @ now)


def value(pose, name, k):
    if name == "finger":
        return pose.fingers[k[0]][k[1]]
    if name == "roll":
        return pose.rolls[k]
    if name == "shift":
        return pose.shift[k]
    if name == "cup":
        return pose.cup
    if name == "wrist":
        return pose.wrist[k]
    return pose.free.setdefault((name, k), 0.0)


def store(pose, name, k, v):
    if name == "finger":
        pose.fingers[k[0]][k[1]] = v
    elif name == "roll":
        pose.rolls[k] = v
    elif name == "shift":
        pose.shift = pose.shift.copy()
        pose.shift[k] = v
    elif name == "cup":
        pose.cup = v
    elif name == "wrist":
        pose.wrist = [v if i == k else w for i, w in enumerate(pose.wrist)]
    else:  # Turned a little from where it started: the hand about an axis of the thing, or the thumb.
        pose.free[(name, k)] = v
        if name == "turn":
            pose.turn = turned((1, 0, 0), pose.free.get(("turn", 0), 0)) @ turned((0, 1, 0), pose.free.get(("turn", 1), 0)) @ turned((0, 0, 1), pose.free.get(("turn", 2), 0)) @ pose.turn0
        else:
            t = pose.thumb0
            a = turned((1, 0, 0), pose.free.get(("thumb", 0), 0)) @ turned((0, 1, 0), pose.free.get(("thumb", 1), 0)) @ turned(t[0], pose.free.get(("thumb", 2), 0))
            pose.thumb = (a @ unit(t[0]), a @ unit(t[1]), t[2] + pose.free.get(("thumb", 3), 0), t[3] + pose.free.get(("thumb", 4), 0))


def ready(pose):
    """Remembers where turning starts, for fit()."""
    pose.free, pose.turn0, pose.thumb0 = {}, pose.turn.copy(), pose.thumb
    return pose
