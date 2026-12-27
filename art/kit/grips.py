"""The poses of the glove, for art/models/gloves.py. Only numpy, in millimetres and the game's axes.

Each hand has the zero and the axes of the shape in code that it stands in for (src/Tennis/TennisShapes.Hands.cs, and for the
pool Bridge() and CueFist() in TennisShapes.Bridge.cs). The free ones are written down as angles. Those that hold a thing are
found: every finger closes until it lies on it.
"""
import json, math, os, sys

import numpy as np

from hand import FINGERS, THUMB, WRIST, Pose, fit, ready, rest, turned, unit

TIP = np.array([25.0, 4.0, 102.0])  # Where the finger that points ends: it presses buttons.
BALL = (np.array([0.0, 35.0, 0.0]), 20.0)  # The ball over the open hand, and its radius.


# ---------- Things: how far a point is from their skin ----------

def rounded(p, half, soft):
    q = np.abs(p) - (np.asarray(half) - soft)
    return np.linalg.norm(np.maximum(q, 0), axis=-1) + np.minimum(q.max(-1), 0) - soft


def bat(p):
    """x across, y to the tip, z out of the red side. The handle of gamekit.bat_handle, and the blade with its rubbers."""
    p = np.asarray(p, float)
    handle = rounded(p - (0, -113, 0), (14.4, 51, 11.7), 7.0)
    x, y = p[..., 0] / 75.0, (p[..., 1] - 6) / np.where(p[..., 1] > 6, 73.0, 85.0)
    flat = (np.sqrt(x * x + y * y + 1e-9) - 1) * 74.0
    deep = np.abs(p[..., 2]) - np.where(p[..., 1] > -64, 5.2, 3.2)
    blade = np.minimum(np.maximum(flat, deep), 0) + np.hypot(np.maximum(flat, 0), np.maximum(deep, 0))
    return np.minimum(handle, blade)


def cue(radius):
    return lambda p: np.hypot(np.asarray(p, float)[..., 0], np.asarray(p, float)[..., 1]) - radius


# ---------- What a grip should be ----------

def touch(pose, thing, wanted, clear=0.15):
    """How far each part of a finger is from where it should be. wanted: {finger: (from where on it lies on the thing, how much that counts)}."""
    part, way, middle, thick = pose.bones()
    away = thing(middle) - thick - clear
    count = np.zeros(len(part))
    for i, (start, much) in wanted.items():
        count[(part == i) & (way >= start)] = much
    return list(6.0 * np.minimum(0, away)) + list(count * away)  # Never inside.


def natural(pose):
    """The last joint follows the middle one, no joint bends back, and the fingers stay beside each other."""
    out = []
    for s, a, b, c in pose.fingers:
        out += [0.08 * (c - 0.62 * b), 0.6 * min(0.0, a + 8), 0.5 * min(0.0, b - 2), 0.4 * min(0.0, c + 2), 0.8 * max(0.0, a - 90), 0.8 * max(0.0, b - 104), 0.8 * max(0.0, c - 60)]
    for (_, a, b, _), (_, c, d, _) in zip(pose.fingers[1:], pose.fingers[2:]):  # Neighbours do nearly the same.
        out += [0.05 * (a - c), 0.06 * (b - d)]
    middle, last = pose.thumb[2:]
    return out + [0.6 * min(0.0, middle + 6), 0.6 * max(0.0, middle - 55), 0.6 * min(0.0, last + 14), 0.6 * max(0.0, last - 70), 0.03 * (last - middle)]


PAIRS = [(0, 1), (1, 2), (2, 3), (0, 4), (1, 4), (2, 4), (3, 4)]


def apart(pose):
    """Fingers don't go through each other, nor the thumb through them."""
    part, way, middle, thick = pose.bones()
    out = []
    for i, j in PAIRS:
        a, b = (part == i) & (way > 0.55), (part == j) & (way > 0.55)
        d = np.linalg.norm(middle[a][:, None] - middle[b][None], axis=2) - 0.95 * (thick[a][:, None] + thick[b][None])
        out.append(2.0 * min(0.0, d.min()))
    return out


def tip_of(pose, i, h=None):
    """Where the end of a finger is, or another place along it."""
    bone = (FINGERS + [THUMB])[i]
    p = (bone.at + bone.rest @ np.array([0, 0, bone.end if h is None else h]))[None]
    return pose.out(pose.finger(i, p) if i < 4 else pose.thumbs(p, np.ones(1)))[0]


PALM = np.array([(28, -0.5, 16), (8, -0.8, 18), (-11, -0.5, 13), (-29, 0.5, 5), (18, 3.5, -8), (0, -2.5, -4), (-20, 3.0, -8), (19, 6.5, -24), (0, 0, -24), (-22, 5.0, -24), (10, 2, -40), (-12, 2, -40)], float)


def palm(pose, thing, near=(), clear=0.2):
    """The palm stays outside of the thing. near: which of its places lie on it."""
    p = pose.out(pose.cupped(PALM, PALM[:, 0]))
    d = thing(p) - clear
    return [5.0 * min(0.0, x) for x in d] + [0.6 * d[k] for k in near]


def every(*fingers, which=(0, 1, 2, 3), stiff=(0.35, 0.03, 0.03, 0.03)):
    return [("finger", (i, k), stiff[k]) for i in which for k in range(4)]


THUMBS = [("thumb", k, 0.03) for k in range(5)]


def placing(shift, turn):
    return [("shift", k, shift) for k in range(3)] + [("turn", k, turn) for k in range(3)]


def found(name, start, wish, free, tries=8):
    """The best of several tries. start() makes the pose that they begin from, each a little beside it."""
    chance, best = np.random.default_rng(1), None
    for n in range(tries):
        pose = ready(start())
        if n:
            for f in pose.fingers:
                f[1:] = np.array(f[1:]) + chance.normal(0, 14, 3)
            pose.shift = pose.shift + chance.normal(0, 4, 3)
        miss = fit(pose, wish, free, steps=60)
        if best is None or miss < best[0]:
            best = miss, pose
    print("HB", name, "misses by", round(best[0], 1))
    return best[1]


# ---------- The free hand ----------

def relaxed():
    return Pose([(5, 9, 13, 7), (0.5, 11, 17, 9), (-4.5, 14, 20, 11), (-10.5, 17, 22, 12)], ((0.66, 0.36, 0.68), (-0.55, 0.75, 0.1), 8, 12), cup=5, wrist=(-3, 0))


def closed():
    """Around the ball, which it holds with the ends of thumb and fingers."""
    start = lambda: Pose([(3, 48, 58, 32), (0, 50, 60, 34), (-2, 54, 60, 34), (-5, 60, 58, 32)], ((0.30, 0.70, 0.62), (-0.90, 0.20, 0.20), 16, 24), cup=14, wrist=(-3, 0))
    ball = lambda p: np.linalg.norm(np.asarray(p, float) - BALL[0], axis=-1) - BALL[1]
    wanted = {0: (2.6, 0.5), 1: (2.6, 0.5), 2: (2.6, 0.5), 4: (2.6, 0.8)}
    even = lambda q: [0.12 * (q.fingers[0][k] - q.fingers[1][k]) for k in (1, 2)]
    return found("closed", start, lambda q: touch(q, ball, wanted, 0.3) + natural(q) + apart(q) + even(q), every() + THUMBS, tries=6)


def points():
    pose = ready(Pose([(3, 9, 6, 3), (0, 78, 90, 50), (-1, 82, 92, 52), (-2, 84, 90, 52)], ((0.30, 0.62, 0.72), (-0.85, 0.05, 0.30), 34, 40), cup=10, wrist=(-3, 0)))
    others = lambda q: [0.7 * x for x in apart(q)[3:]]
    fit(pose, lambda q: list(8 * (tip_of(q, 0) - TIP)) + others(q), [("finger", (0, 0), 0.01), ("finger", (0, 1), 0.01), ("finger", (0, 2), 0.02), ("finger", (0, 3), 0.05), ("shift", 2, 0.05)]
        + [("thumb", k, 0.05) for k in range(5)], steps=60)
    return pose


def flat():
    """Under the ball, which lies in it: it is 15 mm over the zero of the hand, so this one is higher than the others, and hollow."""
    pose = ready(Pose([(4, 22, 8, 4), (0.5, 21, 8, 4), (-3.5, 22, 9, 5), (-8, 25, 12, 7)], ((0.60, 0.50, 0.64), (-0.6, 0.7, 0.1), 6, 6), cup=16, wrist=(-8, 0), shift=(0, 15.8, -8)))
    return pose


# ---------- The bat ----------

HAND_ON_BAT = np.array([[0.0, 0, 1], [1, 0, 0], [0, 1, 0]])  # The thumb to the tip, the palm to the red side, the fingers across.


def shakehand():
    """The thumb on the red side, the first finger along the lower edge of the black one, the others around the handle."""
    turn = turned((0, 0, 1), 24) @ turned((0, 1, 0), -4) @ HAND_ON_BAT
    start = lambda: Pose([(8, 4, 12, 6), (0, 55, 62, 34), (-1, 60, 62, 36), (-2, 62, 60, 36)], ((0.62, 0.62, 0.40), (-0.55, 0.55, -0.4), 10, 14), cup=10, wrist=(4, -6), turn=turn, shift=(-8, -114, -13))
    ends = lambda q: [1.2 * (tip_of(q, 0)[0] - 57), 1.2 * (tip_of(q, 0)[1] + 29), tip_of(q, 4)[0] + 14, tip_of(q, 4)[1] + 50]
    wanted = {0: (1.4, 1.0), 1: (0.5, 0.8), 2: (0.5, 0.8), 3: (0.5, 0.8), 4: (1.6, 1.0)}
    wish = lambda q: touch(q, bat, wanted) + palm(q, bat, near=(1, 2, 4)) + natural(q) + apart(q) + ends(q)
    return found("shakehand", start, wish, every() + THUMBS + placing(0.05, 0.05) + [("cup", None, 0.1)])


def flared(p):
    """The bat again, with a handle that gets wider towards its end: there the web of the hand lies on it."""
    p = np.array(p, float)
    p[..., 0] -= np.clip(p[..., 0] / 14.4, -1, 1) * np.interp(-p[..., 1], (125, 160), (0, 2.6))
    return bat(p)


def penhold():
    """In the axes of a bat that is held like a pen. Its handle comes out of the hand between thumb and first finger. These two go
    round it from either side, and their ends meet on its neck, on the red side. The other three are curled behind the black one."""
    aslant, sinks, rolls = math.radians(61), 23, 17  # The fingers from the bat's own way to its edge, then behind the blade, and the thumb's side to the red one.
    fingers, out = np.array([-math.sin(aslant), math.cos(aslant), 0]), np.array([0, 0, 1.0])
    to_thumb = np.cross(out, fingers)
    turn = turned(to_thumb, sinks) @ turned(fingers, rolls) @ np.stack([to_thumb, out, fingers], 1)
    start = lambda: Pose([(7, 60, 35, 45), (0, 24, 60, 44), (-1, 30, 60, 44), (-2, 42, 60, 44)], ((0.55, 0.72, 0.43), (-0.70, 0.45, -0.2), 40, 15), cup=8, wrist=(-13, -13), turn=turn, shift=(14, -104, -14) - turn @ (34, -4, -12))
    skin = rest()
    parts = [np.array([n for n, o in enumerate(skin.owners) if o and o[0][0] == i]) for i in range(5)]
    web = np.array([n for n, p in enumerate(skin.v) if (not skin.owners[n] or n in skin.edge) and p[0] > 14 and -42 < p[2] < 18])
    held = {0: (0.4, 0.8), 1: (2.3, 0.7), 2: (2.3, 0.6), 3: (2.3, 0.5), 4: (1.0, 0.9)}

    def wish(q):
        away = flared(q.skin(skin))
        lies = [0.35 * np.sort(away[web])[:6], 0.30 * np.sort(away[parts[0]])[:14], 0.30 * np.sort(away[parts[4]])[:22], 1.2 * np.minimum(0, away - 0.4)]
        first, *others, thumb = (tip_of(q, i) for i in range(5))
        ends = [0.35 * (first[0] + 6), 0.35 * (first[1] + 84), 0.5 * min(0, first[2] - 14), 0.35 * (thumb[0] - 6), 0.35 * (thumb[1] + 74), 0.5 * min(0, thumb[2] - 14)]
        behind = [0.5 * max(0.0, p[2] + 9) for p in others] + [0.5 * max(0.0, p[1] + 36) for p in others]
        alike = [0.10 * (q.fingers[i][k] - q.fingers[i + 1][k]) for i in (1, 2) for k in (1, 2, 3)] + [0.10 * (q.fingers[i][2] - 60) for i in (1, 2, 3)]
        arm = np.array((0.07, 0.07, 0.06)) * (q.out(WRIST[None])[0] - (84, -120, -22))  # Where the fist around the controller has its wrist, see FriendGrip.
        return np.concatenate([*lies, touch(q, bat, held), palm(q, bat), natural(q), apart(q), ends, behind, alike, arm])

    return found("penhold", start, wish, every() + THUMBS + placing(0.02, 0.05) + [("cup", None, 0.1)], tries=4)


# ---------- The cue ----------

THIN, THICK, CLOTH = 6.4, 13.6, 45.0  # Half as thick as a cue over the bridge and in the fist, and how far the cloth is under the cue.


def on_cloth(p):
    return np.minimum(cue(THIN)(p), np.asarray(p, float)[..., 1] + CLOTH)


def bridge():
    """The open bridge. z to the cue's tip, y up, the cue's middle at 0 and the cloth 45 mm under it. The ends of the fingers and the
    ball of the hand lie on the cloth, and the cue in the groove between the first knuckle and the thumb, which stands up beside it."""
    turn = turned((0, 1, 0), -8) @ turned((1, 0, 0), -14) @ np.diag([-1.0, -1, 1])
    start = lambda: Pose([(8, 22, 26, 12), (1, 24, 28, 14), (-8, 24, 28, 14), (-18, 22, 26, 14)], ((0.42, 0.10, 0.90), (-0.85, 0.35, 0.3), -8, -18), cup=6, wrist=(-12, 0), turn=turn, shift=(44, -34, -20))

    def wish(q):
        part, way, middle, thick = q.bones()
        low, near = middle[:, 1] + CLOTH - thick, cue(THIN)(middle) - thick
        ends = [1.5 * low[(part == i) & (way > 2.6)][-1] for i in range(4)]
        # The cuff lies on the cloth as well. It is thicker than the wrist, so the ball of the hand is a little higher. And it is beside the cue.
        middles = q.out(WRIST[None])[0] - np.outer((0.0, 16.0, 31.0), q.turn @ q.cuffs() @ (0, 0, 1))
        cuff = [1.5 * min(0.0, y + CLOTH - 28.8) for y in middles[:, 1]] + [1.5 * min(0.0, x - 39) for x in middles[:, 0]] + [0.6 * (middles[0, 1] + CLOTH - 29)]
        heel = [0.2 * (q.out(q.cupped(PALM, PALM[:, 0]))[k][1] + CLOTH - 1) for k in (9, 11)]
        first, thumb = (part == 0) & (way < 0.9), (part == 4) & (way > 1.8)
        a, b = np.argmin(near[first]), np.argmin(near[thumb])
        groove = [1.5 * near[first][a], 1.5 * near[thumb][b], 0.5 * (middle[first][a][1] + 10), 0.5 * (middle[thumb][b][1] + 8), 0.5 * (middle[first][a][2] - 2), 0.4 * (middle[thumb][b][2] - 4), 3 * max(0, middle[thumb][b][0])]
        return touch(q, on_cloth, {}) + palm(q, on_cloth) + natural(q) + apart(q) + ends + heel + cuff + groove

    free = [("finger", (i, k), (0.15, 0.03, 0.03, 0.06)[k]) for i in range(4) for k in range(4)]
    return found("bridge", start, wish, free + THUMBS + placing(0.03, 0.05) + [("cup", None, 0.1)])


def fist(name="fist", thick=THICK, fingers=((3, 40, 60, 34), (0, 46, 62, 34), (-2, 50, 62, 34), (-4, 54, 60, 34)), thumb=((0.45, 0.75, 0.48), (-0.70, 0.45, -0.3), 14, 24), shift=(-16, 28, 0)):
    """Around the butt of a cue, the arm above it: the cue's tip to -z, y up, the middle of the fist at 0. The right hand, so its palm is on the side of -x."""
    turn = turned((0, 0, 1), 0) @ np.array([[0.0, 1, 0], [0, 0, -1], [-1, 0, 0]]) if thick == THICK else load()["Fist"].turn
    start = lambda: Pose(fingers, thumb, cup=8, wrist=(-4, 0), turn=turn, shift=shift)
    butt = cue(thick)
    wanted = {0: (0.6, 0.8), 1: (0.6, 0.8), 2: (0.6, 0.8), 3: (0.6, 0.8), 4: (1.8, 1.0)}
    ends = lambda q: [0.6 * (tip_of(q, 4)[2] + 52), 0.5 * (tip_of(q, 4)[1] - 4)]
    wish = lambda q: touch(q, butt, wanted) + palm(q, butt, near=(0, 1, 2)) + natural(q) + apart(q) + ends(q)
    return found(name, start, wish, every() + THUMBS + placing(0.04, 0.08))


def cues(slopes):
    """All cues that come down so steeply, through the groove, at once: how far a point is from the nearest of them."""
    ways = [np.array([0, -s, 1.0]) / math.hypot(1, s) for s in slopes]

    def away(p):
        p, out = np.asarray(p, float), []
        for d in ways:
            a = p @ d
            out.append(np.linalg.norm(p - a[..., None] * d, axis=-1) - THIN - np.maximum(0, -a) * 0.0055)
        return np.min(out, 0)
    return away


def higher_bridge(name, cloth, slopes, start, web=(-10, -8, 2, 4), wood=None):
    """A bridge that isn't flat on the cloth. cloth: how far that is under the cue. slopes: of the cues that must fit into it.
    wood: (from which z on backwards the frame lies under the hand, how high that is over the cloth). start: near what was found
    before, or it takes many tries. web: how high and how far to the front the first finger and the thumb hold the cue.

    It is mixed with Bridge and the others for every height in between, so its thumb has to look the same way as theirs."""
    lying, kept = cues(slopes), load()["Bridge"]
    thumbs = [kept.turn @ unit(kept.thumb[k]) for k in (0, 1)]

    def ground(p):
        p = np.asarray(p, float)
        y = p[..., 1] + cloth
        return np.where(p[..., 2] < wood[0], y - wood[1], y) if wood else y

    thing = lambda p: np.minimum(lying(p), ground(p))

    def wish(q):
        part, way, middle, thick = q.bones()
        low, near = middle[:, 1] + cloth - thick, lying(middle) - thick
        ends = [1.5 * low[(part == i) & (way > 2.6)][-1] for i in range(4)]
        back = q.turn @ q.cuffs() @ (0, 0, 1)
        middles = q.out(WRIST[None])[0] - np.outer((0.0, 16.0, 31.0), back)
        high = 28.8 * math.sqrt(max(0.0, 1 - back[1] ** 2))
        cuff = [1.5 * min(0.0, x - 41) for x in middles[:, 0]] + [1.5 * min(0.0, y - high) for y in ground(middles)] + [0.25 * max(0.0, abs(q.wrist[0]) - 35)]
        first, thumb = (part == 0) & (way < 0.9), (part == 4) & (way > 1.8)
        a, b = np.argmin(near[first]), np.argmin(near[thumb])
        groove = [1.5 * near[first][a], 1.5 * near[thumb][b], 0.5 * (middle[first][a][1] - web[0]), 0.5 * (middle[thumb][b][1] - web[1]),
                  0.5 * (middle[first][a][2] - web[2]), 0.4 * (middle[thumb][b][2] - web[3]), 3 * max(0, middle[thumb][b][0])]
        alike = [(1.0, 2.0)[k] * x for k in (0, 1) for x in q.turn @ unit(q.thumb[k]) - thumbs[k]]
        f = q.fingers
        beside = [0.35 * max(0.0, x) for x in (f[0][0] - 10, -2 - f[0][0], f[2][0] + 2, -9 - f[2][0])] + [0.2 * f[1][0]]
        beside += [0.1 * (f[1][k] - 0.5 * (f[0][k] + f[2][k])) for k in (1, 2, 3)]
        return touch(q, thing, {}) + palm(q, thing) + natural(q) + apart(q) + ends + cuff + groove + alike + beside

    free = [("finger", (i, k), (0.15, 0.03, 0.03, 0.06)[k]) for i in range(4) for k in range(4)]
    return found(name, start, wish, free + THUMBS + placing(0.03, 0.05) + [("cup", None, 0.1), ("wrist", 0, 0.05)], tries=3)


def hand_down(yaw, tilt):
    """The palm down, the fingers to the tip of the cue, turned a little about both ways across."""
    return turned((0, 1, 0), yaw) @ turned((1, 0, 0), tilt) @ np.diag([-1.0, -1, 1])


def rail_bridge():
    """On the frame of the table, which is only 25 mm under the cue: the hand lies flat beside it, the wrist bent up."""
    start = lambda: Pose([(-1, 13, 1, -2), (0, -1, 19, 18), (-9, 6, 8, 2), (-13, 11, -2, -4)], ((0.32, 0.26, 0.91), (-0.81, 0.59, 0.05), -2, -22), cup=5.5, wrist=(-35, 0), turn=hand_down(-7, 3), shift=(52.5, -8.3, -38.4))
    return higher_bridge("rail", 25.0, (0.0, 0.4), start, web=(-7, -15, 0, 0))


def edge_bridge():
    """The fingers on the cloth and the wrist over the cushion and the frame behind it."""
    start = lambda: Pose([(10, 33, 3, 3), (0, 14, 28, 16), (-2, 12, 31, 25), (-19, 16, 25, 16)], ((0.27, 0.34, 0.90), (-0.76, 0.65, -0.08), -7, -15), cup=11, wrist=(-28, 0), turn=hand_down(-7, 10), shift=(52.6, -2.1, -32.9))
    return higher_bridge("edge", 56.0, (0.0, 0.4), start, wood=(-45, 48))


def high_bridge():
    """On the ends of the fingers, for a cue that comes over another ball or steeply from above. There is room for a frame under its wrist, too."""
    start = lambda: Pose([(7, 70, 23, 13), (0.5, 54, 27, 16), (-8, 53, 29, 20), (-19, 64, 26, 15)], ((0.51, 0.12, 0.85), (-0.67, 0.70, 0.24), -7, -10), cup=14.6, wrist=(-35, 0), turn=hand_down(2, -8.5), shift=(41.8, -28.7, -21.1))
    return higher_bridge("high", 95.0, (0.0, 0.6, 1.3), start, wood=(-20, 48))


def thin_fist():
    """The fist nearer to the tip, where a cue is only 15 mm thick."""
    return fist("thin", 7.5, [(3, 73, 98, 48), (-1, 74, 100, 60), (-3, 58, 98, 58), (-4, 29, 76, 56)], ((0.77, 0.53, 0.35), (-0.63, 0.15, 0.76), 40, 70), (-23, 3.3, -20.8))


ALL = {"Open": relaxed, "Closed": closed, "Points": points, "Palm": flat, "Bat": shakehand, "Pen": penhold, "Bridge": bridge, "Fist": fist,
       "Rail": rail_bridge, "Edge": edge_bridge, "High": high_bridge, "Thin": thin_fist}


# ---------- Kept in a file, because looking for them takes a while: python art/kit/grips.py [names] ----------

KEPT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "grips.json")


def load():
    with open(KEPT) as f:
        return {name: Pose(p["fingers"], (np.array(p["thumb"][0]), np.array(p["thumb"][1]), *p["thumb"][2]), p["cup"], p["wrist"], p["turn"], p["shift"]) for name, p in json.load(f).items()}


def save(names):
    kept = json.load(open(KEPT)) if os.path.exists(KEPT) else {}
    short = lambda a: np.round(np.asarray(a, float), 4).tolist()
    for name in names:
        p = ALL[name]()
        kept[name] = {"fingers": short(p.fingers), "thumb": [short(p.thumb[0]), short(p.thumb[1]), short(p.thumb[2:])], "cup": round(float(p.cup), 3), "wrist": short(p.wrist),
                      "turn": short(p.turn), "shift": short(p.shift)}
    with open(KEPT, "w", newline="\n") as f:
        f.write("{\n" + ",\n".join(f'"{name}": {json.dumps(kept[name])}' for name in ALL if name in kept) + "\n}\n")


if __name__ == "__main__":
    save(sys.argv[1:] or ALL)
