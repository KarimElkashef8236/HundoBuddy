"""What snooker tables mirror: the games room as it is in gamesroom.py, with the long lamp of these tables over the middle, but without any table.

The cloth is left out on purpose. The game mirrors the surroundings as if they were far away, so a bright cloth in them would shine on the outer side
of rails and plates, which really look at a dark carpet. For the other tables the room's own light-pool does the same.

    blender -b ... -P snookersky.py      then: python art/kit/sky.py pooltables snooker
"""
import os, sys
PLACE = os.path.dirname(os.path.abspath(__file__))
__file__ = os.path.join(PLACE, "gamesroom.py")
source = open(__file__, encoding="utf8").read()
exec(compile(source[:source.index('\nif "shape" in ARGS:')], __file__, "exec"))  # Builds the room and stops before it bakes anything.

CLOTH, LAMP, LONG = 0.8164, 1.05, (1.36, 0.37)  # As in pooltables.py: height of the cloth, of the lamp over it, half the lamp's size.
tint = mood("pool")
for o in [o for o in LAMP_OBJECTS if o.data.type == "AREA"]:
    LAMP_OBJECTS.remove(o)
    bpy.data.objects.remove(o)
wide, deep = 2 * (LONG[0] - 0.026) / 6, LONG[1] - 0.026
for k in range(6):  # Its twelve milky panes, evenly bright, with dark bars between.
    for side in (-1, 1):
        lamp("RECTANGLE", (side * deep / 2, (k - 2.5) * wide, CLOTH + LAMP + 0.052), 9.0, deep - 0.014, WARM, size_y=wide - 0.014)
scene.cycles.max_bounces = 8
at = (0, 0, CLOTH + 0.004)
white = probe(at, tint) / 0.9
folder = os.path.join(hbkit.WORK, "pooltables")
sky(folder, "snooker", (0, 0, CLOTH + 0.19), tint, edge=64, white=white, samples=512)
print(f"HB snooker: white {white:.2f}")
