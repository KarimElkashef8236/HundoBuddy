"""What pool and snooker are played with: cues in the player's and in the friend's colours, two rests, chalk.

Axes in the game: a cue lies along +z with the front of its tip at the origin, so it is held at +z and strikes towards -z. A rest
lies the same way: the middle of its head at the origin, its shaft along +z, up is +y. The small empties on it are where the cue
lies in its grooves and where its feet are. The chalk stands on y = 0 with its hollow up. The triangle and the diamond that the
balls lie in are in balls.py.

Each cue is a butt with its shaft as a child: CuePool, CueBreak, CueJump, CueSnooker, and the same with Friend behind it. The
two shafts of a kind are the same, and all cues for pool have the same one: only what is screwed on behind it differs. The cue for
the break is all black, the one for jumps ends with a short handle. Measures: tables.json of the pool design.

A cue is seen from 25 cm, where the headset shows 5 to 6 points in a millimetre. One picture for all of them has almost two there, because
round things are painted along a sector only (gamekit.ring_mesh) and what two of them share is painted once.
"""
import math, os, sys
sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "kit"))
from hbkit import *
import hbkit

reset()
import gamekit
from gamekit import *

ASIDE = 0.12  # For the pictures only: the things lie side by side in them.
JUMP_LONG = 1.02  # 40 inches, as short as the rules allow. TablePlan.LengthOf has it too.


# ---------- Cues ----------
def joint(end):
    """Behind the shaft: the steel of every cue, which is painted once, and a ring. The rings of these two lie flush in the wood."""
    r = pool_radius
    return [(mat("steel"), ringed(r, 0.7369, 0.7520, shut=-1), 1.2), (mat("accent" + end), tapered(r, 0.7520, 0.7600), 1.4)]


def break_cue(name, friend=False, half="butt", sides=40):
    """The butt of the cue for the break: black lacquer where the other one has its points, with three bands in it."""
    end, r = "friend" if friend else "", pool_radius
    accent, black, parts = mat("accent" + end), mat("cap"), joint(end)
    start = 0.7600
    for wide in (0.0240, 0.0140, 0.0070):  # Closer and closer, like something that gets faster.
        parts += [(black, tapered(r, start, start + 0.0300), 1.3), (accent, tapered(r, start + 0.0300, start + 0.0300 + wide), 1.3)]
        start += 0.0300 + wide
    parts += [(black, tapered(r, start, 1.0465), 1.3), (accent, tapered(r, 1.0465, 1.0525, 0.0002), 1.4)]
    thread = [(r(1.0525) - 0.0002, 1.0525), (r(1.0535) + 0.0005, 1.0540)] + tapered(r, 1.0545, 1.3515, 0.0006) + [(r(1.3520) + 0.0005, 1.3520), (r(1.3535) - 0.0002, 1.3535)]
    parts += [
        (mat("linen" + end), thread, 1.5),
        (accent, tapered(r, 1.3535, 1.3595, 0.0003), 1.4),
        (black, [(r(1.3595) + 0.0003, 1.3595), (r(1.445), 1.4510), (0.0146, 1.4570), (0.0126, 1.4585)], 1.3),
        (mat("bumper"), [(0.0126, 1.4585), (0.0130, 1.4600), (0.0128, 1.4680), (0.0118, 1.4715), (0.0095, 1.4732), (0.0050, 1.4732), (0.0045, 1.4690), (0.0, 1.4690)], 1.3),
    ]
    return turned(name, parts, sides)


def jump_cue(name, friend=False, half="butt", sides=40):
    """The short handle of the cue for jumps: the player's wood, a soft grip with grooves, and a rubber end.
    One mustn't take it for the long one, not even from the corner of one's eye."""
    end, r = "friend" if friend else "", pool_radius
    wood_, parts = mat("bluewood" if friend else "rose"), joint(end)
    accent, first, last, count = mat("accent" + end), 0.8060, 0.9730, 5
    parts += [(wood_, tapered(r, 0.7600, 0.8000), 1.5), (accent, tapered(r, 0.8000, first), 1.4)]
    step, grip = (last - first) / count, [(r(first) - 0.0002, first)]
    for k in range(count):
        a, b = first + step * k, first + step * (k + 1)
        grip += [(r(a) + 0.0005, a + 0.0018), (r(b) + 0.0005, b - 0.0018), (r(b) - 0.0005, b)]  # Flat enough to be smooth.
    parts += [
        (mat("bumper"), grip, 1.2),
        (accent, tapered(r, last, last + 0.0060), 1.4),
        (wood_, tapered(r, last + 0.0060, 1.0050), 1.5),
        (mat("bumper"), [(r(1.005), 1.0050), (0.0121, 1.0060), (0.0119, 1.0155), (0.0105, 1.0190), (0.0080, JUMP_LONG), (0.0, JUMP_LONG)], 1.3),
    ]
    return turned(name, parts, sides, longest=0.20)


cues = {}
baked = []
for kind, build in (("Pool", pool_cue), ("Snooker", snooker_cue), ("Break", break_cue), ("Jump", jump_cue)):
    for friend in (False, True):
        name = "Cue" + kind + ("Friend" if friend else "")
        butt = build(name, friend=friend, half="butt")
        baked.append(butt)
        same = "CuePool" if kind in ("Break", "Jump") else "Cue" + kind
        if same in cues:
            shaft = link(bpy.data.objects.new(name + "Shaft", cues[same][1].data), butt)
        else:
            shaft = build(name + "Shaft", half="shaft")
            shaft.parent = butt
            baked.append(shaft)
        cues[name] = (butt, shaft)

# ---------- Rests ----------
SHAFT = 1.524


def rest_shaft(name, start):
    """From the socket behind the head to the end."""
    r = lambda y: 0.008 + 0.005 * y / SHAFT
    return turned(name, [
        (mat("brass"), [(0.0, start), (0.0078, start), (0.0092, start + 0.0014), (0.0092, start + 0.030), (0.0098, start + 0.032), (0.0098, start + 0.036), (0.0086, start + 0.038)], 1.2),
        (mat("maple"), [(r(start + 0.038), start + 0.038), (r(1.470), 1.470)], 0.7),
        (mat("accent"), ringed(r, 1.470, 1.474), 1.0),
        (mat("cap"), [(r(1.474), 1.474), (r(1.51), 1.514), (0.0118, 1.5200), (0.0098, 1.5235), (0.0, 1.524)], 0.9),
    ], 28, 0.62)


LOW, HIGH = 0.036, 0.052  # The grooves over the cloth, with the short or with the long arms down.
DEEP = 0.0065  # From the middle of the cross up to where the cue lies.
parts = [rest_shaft("RestCross", 0.004)]
for side in (-1, 1):
    for up, reach in ((1, HIGH - DEEP), (-1, LOW - DEEP)):
        reach -= 0.0042
        path = smooth_path([(0, 0, 0), (side * 0.008, 0, up * 0.0075), (side * 0.020, 0, up * reach * 0.58), (side * 0.0305, 0, up * reach)], 3)
        n = len(path)
        section = round_profile([(-0.0050, -0.0046), (0.0050, -0.0046), (0.0050, 0.0046), (-0.0050, 0.0046)], 0.003, 2)
        parts.append(sweep("arm", path, section, mat("brass"), up=(0, 1, 0), scale=[1.0 - 0.12 * k / (n - 1) for k in range(n)], smooth=60))
        parts.append(sphere("knob", 0.0046, mat("brass"), sides=14, rings=8, at=(side * 0.0305, 0, up * reach)))
parts.append(cylinder("hub", 0.0095, 0.0125, mat("brass"), bevel=0.002, sides=28, axis="y"))
cross = fuse("RestCross", parts)
# Turned over, the long arms are down. So the groove is on the other side of the middle then.
empty("CrossLow", (0, 0, DEEP), cross)
empty("CrossHigh", (0, 0, -DEEP), cross)
empty("CrossLowFoot", (0, 0, DEEP - LOW), cross)
empty("CrossHighFoot", (0, 0, HIGH - DEEP), cross)

GROOVE, SPACE, SOCKET = 0.080, 0.030, 0.0705


def spider_outline():
    """The arch over a ball, seen from the front, with three grooves on top."""
    notch = 0.0062
    right = [(0.0500, 0.004), (0.0500, 0.012), (0.0445, 0.050), (0.0430, 0.0905), (SPACE + notch + 0.0012, 0.0905)]
    for x in (SPACE, 0.0, -SPACE):
        right += [(x + notch * math.cos(a), GROOVE + notch + 0.0010 - notch * math.sin(a)) for a in [math.pi * k / 8 for k in range(9)]]
        right += [(x - notch - 0.0012, 0.0905)] if x == -SPACE else [(x - notch - 0.0012, 0.0890), (x - SPACE + notch + 0.0012, 0.0890)]
    right += [(-0.0430, 0.0905), (-0.0445, 0.050), (-0.0500, 0.012), (-0.0500, 0.004)]
    inner = [(-0.0405, 0.004), (-0.0370, 0.024)]
    inner += [(-0.0360 * math.cos(a), 0.030 + 0.0325 * math.sin(a)) for a in [math.pi * k / 14 for k in range(15)]]
    return right + inner + [(0.0370, 0.024), (0.0405, 0.004)]


arch = upright(plate("arch", spider_outline(), 0.010, mat("brass"), bevel=0.0016, segments=2), -0.005)
parts = [rest_shaft("RestSpider", 0.004), arch]
arch.location = (0, 0, -SOCKET)
for side in (-1, 1):
    parts.append(box("foot", (0.0125, 0.0125, 0.0070), mat("bumper"), bevel=0.0018, at=(side * 0.0453, 0, 0.0035 - SOCKET)))
parts.append(cylinder("hub", 0.0100, 0.0125, mat("brass"), bevel=0.002, sides=28, axis="y"))
spider = fuse("RestSpider", parts)
for word, x in (("Left", -SPACE), ("Middle", 0.0), ("Right", SPACE)):
    empty("Spider" + word, (x, 0, GROOVE - SOCKET), spider)
empty("SpiderFoot", (0, 0, -SOCKET), spider)

# ---------- Chalk ----------
SIZE = 0.022
CHALK = Mat("chalk", texture="Plaster003", tint=(0.10, 0.34, 0.62), rough=0.95, scale=14, bump=0.5, dirt=0.25, dirt_size=0.004)
LABEL = Mat("label", (0.025, 0.085, 0.20), rough=0.55, dirt=0.15)
cube = box("cube", (SIZE, SIZE, SIZE), CHALK, bevel=0.0009, segments=2, at=(0, 0, SIZE / 2))
ball = (0.0095 ** 2 + 0.004 ** 2) / 0.008
boolean(cube, sphere("hollow", ball, CHALK, sides=32, rings=28, at=(0.0004, -0.0003, SIZE - 0.004 + ball)))
wrap = round_profile([(-SIZE / 2, -SIZE / 2), (SIZE / 2, -SIZE / 2), (SIZE / 2, SIZE / 2), (-SIZE / 2, SIZE / 2)], 0.0010, 3)
paper = from_mesh("paper", [(x * k, y * k, z) for k, z in ((0.98, 0.0004), (1.012, 0.0004), (1.012, 0.0160), (0.998, 0.0160)) for x, y in wrap],
                  [(j * len(wrap) + i, j * len(wrap) + (i + 1) % len(wrap), (j + 1) * len(wrap) + (i + 1) % len(wrap), (j + 1) * len(wrap) + i) for j in range(3) for i in range(len(wrap))], LABEL)
look_out(paper)
parts = [cube, paper]
for k in range(4):
    for words, size, z, m, font in (("CHALK", 0.0072, 0.0112, "tape", BOLD), ("ALTERRA", 0.0040, 0.0038, "tape", SEMI))[: 2 - k % 2]:
        t = flat_text("t", words, size, mat(m), font)
        t.matrix_world = Matrix.Rotation(math.pi / 2 * k, 4, "Z") @ Matrix.Translation((0, -SIZE / 2 * 1.012 - 0.00006, z)) @ Matrix.Rotation(math.radians(90), 4, "X")
        parts.append(t)
    line = from_mesh("line", [(-0.0100, 0, 0.0070), (0.0100, 0, 0.0070), (0.0100, 0, 0.0075), (-0.0100, 0, 0.0075)], [(0, 1, 2, 3)], mat("accent"))
    line.matrix_world = Matrix.Rotation(math.pi / 2 * k, 4, "Z") @ Matrix.Translation((0, -SIZE / 2 * 1.012 - 0.00006, 0))
    parts.append(line)
chalk = fuse("Chalk", [weigh(p, 1.5) for p in parts])

baked += [cross, spider, chalk]


def lay_out():
    """Side by side, for the pictures."""
    for k, name in enumerate(("CuePool", "CuePoolFriend", "CueSnooker", "CueSnookerFriend", "RestCross", "RestSpider", "CueBreak", "CueBreakFriend", "CueJump",
                              "CueJumpFriend")):
        bpy.data.objects[name].location = (ASIDE * k, 0, 0.0705 if name.startswith("Rest") else 0.02)
    bpy.data.objects["Chalk"].location = (-0.12, 0.50, 0)


VIEWS = {"tips": ((-0.10, -0.28, 0.26), (0.27, 0.05, 0.01)), "butts": ((0.02, 1.62, 0.34), (0.20, 1.22, 0.0)), "joints": ((0.05, 0.55, 0.22), (0.17, 0.80, 0.0)),
         "eye": ((0.0, 1.52, 0.18), (0.0, 0.2, 0.0)), "rests": ((0.36, -0.20, 0.20), (0.53, 0.04, 0.03)),
         "handles": ((0.98, 1.22, 0.30), (0.98, 0.90, 0.0)), "breaks": ((0.70, 1.30, 0.40), (0.80, 0.95, 0.0)), "ends": ((0.88, 1.62, 0.22), (0.84, 1.36, 0.0)),
         "chalk": ((-0.10, 0.42, 0.075), (-0.12, 0.50, 0.010)), "all": ((-0.7, -0.75, 1.3), (0.1, 0.72, 0.0))}
if "shape" in ARGS:
    folder = os.path.join(hbkit.WORK, "cues")
    os.makedirs(folder, exist_ok=True)
    lay_out()
    preview(folder, VIEWS, baked=False, name="shape", floor=0.0)
else:
    folder = finish("cues", baked, size=1024, samples=96, apart=baked, looks={"main": {"kind": 0, "set": "main", "quality": 92, "quality_normal": 85}}, margin=8)
    lay_out()
    preview(folder, VIEWS, floor=0.0)
