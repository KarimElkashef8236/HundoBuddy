using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddyTests.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

internal static class HomeComfortsTests
{
    public static void Run()
    {
        HatchReach();
        HatchTurning();
        Models();
        Glow();
        Bunks();
        BunkMemory();
        GoodNights();
        Evenings();
    }

    // ---------- The dive hatch ----------

    // Not a field: the test runner would need Unity to load this class, before it has told the runtime where Unity is.
    private static Vector3 Wheel => new(-0.05f, -5.62f, -21.32f);

    private static Vector3 Around(Vector3 middle, float radius, float degrees, float y) =>
        new(middle.x + radius * (float)Math.Sin(degrees * Math.PI / 180), y, middle.z + radius * (float)Math.Cos(degrees * Math.PI / 180));

    private static void HatchReach()
    {
        float Reach(Vector3 palm) => HatchSpot.Reach(palm, Wheel, eyes: -4.40f);
        Check("hatch: a hand on the rim has it", Reach(Around(Wheel, HatchTurn.Rim, 40f, -5.6f)) < 0.001f);
        Check("hatch: so has a hand that hangs above it", Reach(Around(Wheel, 0.2f, 200f, -5f)) == 0f);
        Check("hatch: not one further off, or at the height of your head",
            Reach(Around(Wheel, 0.7f, 0f, -5.5f)) == float.MaxValue && Reach(Around(Wheel, 0.1f, 0f, -4.6f)) == float.MaxValue);
    }

    /// <summary>Moves one hand in a circle and returns what it felt.</summary>
    private static List<HatchTurn.Feel> Circle(HatchTurn turn, int hand, Vector3 middle, float radius, float from, float to, float step = 3f)
    {
        var felt = new List<HatchTurn.Feel>();
        int steps = (int)Math.Ceiling(Math.Abs(to - from) / step);
        for (int i = 1; i <= steps; i++)
        {
            felt.Add(turn.Move(hand, Around(middle, radius, from + (to - from) * i / steps, -5.2f)));
        }
        return felt;
    }

    private static void HatchTurning()
    {
        foreach (float way in new[] { 1f, -1f })
        {
            var turn = new HatchTurn();
            turn.Start(0f);
            turn.Take(1, Around(Wheel, HatchTurn.Rim, 30f, -5.2f));
            List<HatchTurn.Feel> felt = Circle(turn, 1, Wheel, HatchTurn.Rim, 30f, 30f + way * 180f);
            int open = felt.IndexOf(HatchTurn.Feel.Open);
            int clicks = felt.Take(open).Count(f => f == HatchTurn.Feel.Click);
            Check($"hatch: about a hundred degrees {(way > 0 ? "clockwise" : "the other way")} open it, with clicks on the way",
                open * 3 is > 80 and < 110 && clicks is >= 5 and <= 6, $"{open * 3}, {clicks} clicks");
        }

        // Wherever the middle of the circle is, and however large. That is up to the hand.
        foreach (float radius in new[] { 0.1f, 0.15f, 0.2f, 0.3f })
        {
            float worst = 0f;
            for (float from = 0f; from < 360f; from += 30f)
            {
                var own = new HatchTurn();
                own.Start(0f);
                Vector3 middle = Wheel + new Vector3(0.21f, 0.6f, -0.13f);
                own.Take(0, Around(middle, radius, from, -5.2f));
                int open = Circle(own, 0, middle, radius, from, from + 180f).IndexOf(HatchTurn.Feel.Open);
                worst = Math.Max(worst, open < 0 ? 999f : open * 3f);
            }
            Check($"hatch: a circle of {radius} m anywhere above it", worst < 140f, $"{worst:F0} degrees at most");
        }

        var half = new HatchTurn();
        half.Start(0f);
        half.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f));
        bool early = Circle(half, 0, Wheel, HatchTurn.Rim, 0f, 65f).Contains(HatchTurn.Feel.Open);
        half.LetGo(0);
        float kept = half.Turned;
        half.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f));
        bool second = Circle(half, 0, Wheel, HatchTurn.Rim, 0f, 65f).Contains(HatchTurn.Feel.Open);
        Check("hatch: one hand can do it in two goes", !early && kept is > 40f and < 65f && second, $"{kept:F1}");

        var back = new HatchTurn();
        back.Start(0f);
        back.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f));
        Circle(back, 0, Wheel, HatchTurn.Rim, 0f, 80f);
        float there = back.Turned;
        Circle(back, 0, Wheel, HatchTurn.Rim, 80f, 10f);
        Check("hatch: turning back turns it back", there is > 55f and < 80f && Math.Abs(back.Turned) < 25f, $"{there:F1}, then {back.Turned:F1}");

        var both = new HatchTurn();
        both.Start(0f);
        both.Take(0, Around(Wheel, HatchTurn.Rim, 0f, -5.2f));
        both.Take(1, Around(Wheel, HatchTurn.Rim, 180f, -5.2f));
        for (int i = 1; i <= 20; i++)
        {
            both.Move(0, Around(Wheel, HatchTurn.Rim, i * 3f, -5.2f));
            both.Move(1, Around(Wheel, HatchTurn.Rim, 180f + i * 3f, -5.2f));
        }
        Check("hatch: two hands turn it as far as they move, not twice", both.Turned is > 35f and < 60f, $"{both.Turned:F1}");

        Vector3 start = Wheel + new Vector3(0.02f, 0.5f, 0.01f);
        var still = new HatchTurn();
        still.Start(0f);
        still.Take(1, start);
        for (int i = 0; i < 400; i++)
        {
            still.Move(1, start + new Vector3((i % 3 - 1) * 0.004f, 0f, (i % 5 - 2) * 0.003f));
        }
        Check("hatch: a trembling hand doesn't open it", Math.Abs(still.Turned) < 5f, $"{still.Turned:F1}");

        // An arm that swings on a slightly bent way, or pulls at the hatch as at a door.
        var swings = new HatchTurn();
        swings.Start(0f);
        swings.Take(1, start);
        for (int i = 0; i < 1440; i++)
        {
            float along = 0.3f * (float)Math.Sin(i / 72.0 * 5.0);
            swings.Move(1, start + new Vector3(along * along * 0.8f, 0.2f * along, along));
        }
        Check("hatch: nor does one that swings back and forth", swings.Furthest < HatchTurn.Needed * 0.8f, $"{swings.Furthest:F0}");
        // The stick turns you by 45 degrees at once, and the way your arm has gone with you.
        var snap = new HatchTurn();
        snap.Start(0f);
        snap.Take(1, start);
        for (int i = 1; i <= 30; i++)
        {
            snap.Move(1, start + new Vector3(0f, 0f, i * 0.01f));
        }
        for (int turns = 1; turns <= 8; turns++)
        {
            snap.Move(1, Around(start, 0.3f, turns * 45f, start.y));
        }
        Check("hatch: turning around with the stick doesn't open it", Math.Abs(snap.Turned) < 5f, $"{snap.Turned:F1}");
        Check("hatch: a hand without hold moves nothing", new HatchTurn().Move(0, start) == HatchTurn.Feel.Nothing);
    }

    // ---------- The models at home ----------

    private static void Models()
    {
        Housing();
        Alcove();
        Screws();
        BunkFrame();
        Mug();
        Hung();
    }

    /// <summary>What hangs on the ship or on nothing has to be told what its bed or its friend is in.</summary>
    private static void Hung()
    {
        List<string> tick = WiringTests.Calls(WiringTests.Of(typeof(OwnBunk), "Tick")).Select(one => one.Name).ToList();
        int isHidden = tick.IndexOf("Hides");
        Check("bunks: the name plate is hidden with its bed, before a finger can touch it", isHidden > tick.IndexOf("Dress") && isHidden < tick.LastIndexOf("Show")
            && tick.Count(name => name == "Show") == 2 && tick.LastIndexOf("Show") < tick.LastIndexOf("Tick"), string.Join(" ", tick));
        List<string> show = WiringTests.Calls(WiringTests.Of(typeof(HeadsetSign), "Show")).Select(one => one.Name).ToList();
        Check("mug: the light of the friend's ship falls on it", show.IndexOf("Send") > show.IndexOf("LitByPlace")
            && WiringTests.Calls(WiringTests.Of(typeof(HeadsetOff), "AroundOf")).Any(one => one.Name == "SubRootOf")
            && WiringTests.Calls(WiringTests.Of(typeof(HeadsetOff), "Received")).Any(one => one.Name == "AroundOf"), string.Join(" ", show));
    }

    private static void Mug()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(HeadsetSign.Model));
        ModelFile.Shape mug = ShapeOf(file, "Mug");
        // The handle stands out to the side: 12 mm wide where a finger lies in it, not a wire.
        Vector3[] handle = mug.Places.Where(place => place.x > mug.Low.x + mug.Size.x - 0.008f).ToArray();
        float wide = handle.Max(place => place.z) - handle.Min(place => place.z);
        Check("mug: a finger fits on its handle", wide is > 0.0115f and < 0.0125f, $"{wide * 1000f:F1} mm wide");
        ModelFile.Node steam = file.Nodes.Single(node => node.Name == "Steam");
        ModelFile.Shape wisps = file.Shapes[steam.Shape];
        Check("mug: its steam is see-through", steam.Looks.All(look => file.Looks[look].Kind == LookKind.Shade) && wisps.Tints != null);
        // Six walls of a wisp lie behind each other, so each may only be a little there.
        int most = wisps.Tints.Max(tint => tint.a), loud = 0;
        for (int i = 0; i < wisps.Places.Length; i++)
        {
            float up = wisps.Places[i].y / wisps.Size.y;
            loud = up < 0.01f || up > 0.99f ? Math.Max(loud, wisps.Tints[i].a) : loud;
        }
        Check("mug: and fades away at both ends", loud == 0 && most is > 5 and < 26, $"{most} of 255");
        Check("mug: the two wisps rise beside each other", wisps.Places.All(place => Math.Abs(place.x) > 0.002f)
            && wisps.Places.Any(place => place.x > 0f) && wisps.Places.Any(place => place.x < 0f));
        float low = HeadsetSign.MugUp + mug.Low.y / HeadsetSign.Unit; // The words are 40 units high, around 0.
        Check("headset off: the mug stands clear of the words", low is > 24f and < 60f, low.ToString("F0"));
        Check("headset off: it is about as large as a mug", mug.Size.y is > 0.08f and < 0.12f && mug.Size.x is > 0.1f and < 0.14f);
        Check("headset off: it turns around its own middle", Mathf.Abs(mug.Low.y + mug.Size.y * 0.5f) < 0.002f && Mathf.Abs(mug.Low.z + mug.Size.z * 0.5f) < 0.001f);
    }

    private static ModelFile.Shape ShapeOf(ModelFile file, string name) => file.Shapes[file.Nodes.Single(node => node.Name == name).Shape];

    private static void Housing()
    {
        const float Unit = 0.0004f, FeetX = 0.270f, Farthest = 0.349f;
        ModelFile file = ModelFile.Read(ModelStock.Load(StoreTerminal.Model));
        ModelFile.Shape frame = ShapeOf(file, "Frame");
        Vector3 low = frame.Low - TerminalRules.HalfMiddle, high = frame.Low + frame.Size - TerminalRules.HalfMiddle, half = TerminalRules.Half;
        Check("lockers: the room that is looked for is as large as the housing", low.x > -half.x - 0.005f && low.y > -half.y && low.z > -half.z && high.x < half.x + 0.005f
            && high.y < half.y && high.z < half.z && low.x < -half.x + 0.02f && low.y < -half.y + 0.02f && high.x > half.x - 0.02f && high.y > half.y - 0.02f,
            $"{low} {high}");
        Check("lockers: the housing keeps to its share of the graphics card", file.Shapes.Sum(shape => shape.Parts.Sum(part => part.Length)) / 3 <= 12000
            && file.Data.Length <= 700 * 1024, $"{file.Shapes.Sum(shape => shape.Parts.Sum(part => part.Length)) / 3} triangles, {file.Data.Length / 1024} KB");

        // Its feet slide into each other. On every wall they stand on it, hold on to each other, and don't come out through the panel.
        ModelFile.Node foot = file.Nodes.Single(node => node.Name == "Foot"), middle = file.Nodes.Single(node => node.Name == "Middle"), cable = file.Nodes.Single(node => node.Name == "Cable");
        ModelFile.Shape feet = ShapeOf(file, "Foot"), between = ShapeOf(file, "Middle"), wire = ShapeOf(file, "Cable");
        float back = ShapeOf(file, "Back").Low.z + ShapeOf(file, "Back").Size.z;
        float sleeve = frame.Places.Where(at => Math.Abs(Math.Abs(at.x) - FeetX) < 0.02f && at.y is > 0.11f and < 0.17f).Max(at => at.z);
        Check("lockers: as it comes, its feet are on the farthest wall", Mathf.Abs(foot.Place.z - Farthest) < 1e-4f && Mathf.Abs(middle.Place.z - Farthest / 2f) < 1e-4f
            && Mathf.Abs(cable.Place.z - back) < 1e-3f, $"{foot.Place.z:F4} {middle.Place.z:F4} {cable.Place.z:F4}");
        foreach (float wall in TerminalRules.Places.SelectMany(places => places).Select(place => place.Gap).Distinct())
        {
            float footEnd = wall + feet.Low.z, middleLow = wall / 2f + between.Low.z, middleEnd = middleLow + between.Size.z;
            float wireEnd = cable.Place.z + (wire.Low.z + wire.Size.z) * (wall - cable.Place.z) / (Farthest - cable.Place.z);
            Check($"lockers: its feet reach a wall {wall * 100f:F1} cm away", Mathf.Abs(feet.Low.z + feet.Size.z) < 1e-4f && footEnd < middleEnd - 0.01f && middleLow < sleeve - 0.01f
                && footEnd > back && middleLow > back && sleeve < wall && middleEnd < wall && wireEnd - wall is > 0f and < 0.01f,
                $"foot from {footEnd:F3}, middle {middleLow:F3} to {middleEnd:F3}, sleeve to {sleeve:F3}, wire to {wireEnd:F3}");
        }

        // The words have to be seen: nothing of the housing may be in front of the panel, but for its rim over the blue line.
        float over = 0f;
        foreach (int[] part in frame.Parts)
        {
            for (int i = 0; i < part.Length; i += 3)
            {
                Vector3 a = frame.Places[part[i]], b = frame.Places[part[i + 1]], c = frame.Places[part[i + 2]];
                if (Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > 0.43f)
                {
                    continue; // The side with the alcove. A long triangle there would have its middle nowhere near the panel, but be counted.
                }
                foreach (Vector3 at in new[] { a, b, c, (a + b) / 2f, (b + c) / 2f, (c + a) / 2f, (a + b + c) / 3f })
                {
                    if (at.z < 0f)
                    {
                        over = Mathf.Max(over, Mathf.Min(1050f * Unit - Mathf.Abs(at.x), 850f * Unit - Mathf.Abs(at.y)));
                    }
                }
            }
        }
        Check("lockers: nothing of it covers a button, which start 10 mm from the edge", over < 0.009f, $"{over * 1000f:F1} mm");
    }

    /// <summary>The things of the alcove move: nothing may be in their way, and the panel's code counts on where they are.</summary>
    private static void Alcove()
    {
        const float Travel = 0.132f, Press = 0.008f;
        ModelFile file = ModelFile.Read(ModelStock.Load(StoreTerminal.Model));
        var places = new Dictionary<string, Vector3>
        {
            ["Frame"] = Vector3.zero, ["Back"] = Vector3.zero, ["Alcove"] = Vector3.zero, ["Glow"] = Vector3.zero, ["Ring"] = Vector3.zero, ["Slot"] = Vector3.zero,
            ["Plate"] = new(0.575f, -0.098f, 0.0735f), ["Button"] = new(0.575f, -0.340f, -0.028f), ["ShutterUp"] = new(0.575f, 0.0765f, 0.004f),
            ["ShutterDown"] = new(0.575f, -0.0565f, 0.004f), ["Foot"] = new(0f, 0f, 0.349f), ["Middle"] = new(0f, 0f, 0.1745f), ["Cable"] = new(0f, 0f, 0.027f),
        };
        string[] wrong = file.Nodes.Where(node => !places.TryGetValue(node.Name, out Vector3 at) || (node.Place - at).magnitude > 1e-4f
            || (node.Size - Vector3.one).magnitude > 1e-4f || Mathf.Abs(node.Turn.w) < 0.99999f || (node.Parent < 0) != (node.Name == "Frame")).Select(node => node.Name).ToArray();
        Check("store alcove: every part is there, turns and slides around the right point", wrong.Length == 0 && file.Nodes.Length == places.Count, string.Join(" ", wrong));
        foreach (string shining in new[] { "Ring", "Glow", "Slot" })
        {
            Check($"store alcove: {shining} shines by itself, in a colour of its own", file.Nodes.Single(node => node.Name == shining).Looks is { Length: 1 } looks
                && file.Looks[looks[0]].Kind == LookKind.Shines && file.Nodes.Count(node => Array.IndexOf(node.Looks, looks[0]) >= 0) == 1);
        }
        int[] own = file.Nodes.Single(node => node.Name == "Alcove").Looks;
        Check("store alcove: its painted light can be dimmed without the housing", own.Length == 1 && file.Nodes.Where(node => Array.IndexOf(node.Looks, own[0]) >= 0).Select(node => node.Name)
            .OrderBy(name => name, StringComparer.Ordinal).SequenceEqual(new[] { "Alcove", "Button", "Plate", "ShutterDown", "ShutterUp" }));

        // The way of the shutters, both together: from the upper edge of the one that is up to the lower edge of the one that is down.
        ModelFile.Shape up = ShapeOf(file, "ShutterUp"), down = ShapeOf(file, "ShutterDown");
        Vector3 upAt = places["ShutterUp"], downAt = places["ShutterDown"];
        float seam = upAt.y + up.Low.y - (downAt.y + down.Low.y + down.Size.y);
        Check("store alcove: closed, the shutters meet in the middle", Mathf.Abs(seam) < 0.0005f, $"{seam * 1000f:F2} mm");
        Vector3 low = downAt + down.Low - new Vector3(0f, Travel, 0f), high = upAt + up.Low + up.Size + new Vector3(0f, Travel, 0f);
        string[] still = { "Frame", "Back", "Alcove", "Plate", "Glow", "Ring", "Slot" };
        string inTheWay = string.Join(" ", still.Where(name => IsIn(file, name, low + Vector3.one * 0.0002f, high - Vector3.one * 0.0002f)));
        Check("store alcove: nothing is in the way of the shutters", inTheWay.Length == 0, inTheWay);
        Check("store alcove: open, they are out of the mouth", upAt.y + up.Low.y + Travel > 0.140f && downAt.y + down.Low.y + down.Size.y - Travel < -0.120f);
        Check("store alcove: closed, they cover it", Mathf.Min(-0.120f - (downAt.y + down.Low.y), upAt.y + up.Low.y + up.Size.y - 0.140f) > 0.002f
            && upAt.x + up.Low.x < 0.464f && upAt.x + up.Low.x + up.Size.x > 0.686f);

        // Something 13 cm wide and 17 cm high may turn on the plate.
        ModelFile.Shape plate = ShapeOf(file, "Plate");
        Vector3 on = places["Plate"];
        Check("store alcove: things stand on the plate's own zero, in its middle", Mathf.Abs(plate.Low.y + plate.Size.y) < 1e-4f && Mathf.Abs(plate.Low.x + plate.Size.x / 2f) < 1e-3f
            && Mathf.Abs(plate.Low.z + plate.Size.z / 2f) < 1e-3f);
        string touched = string.Join(" ", new[] { "Frame", "Back", "Alcove", "Glow" }.Where(name => IsNear(file, name, on + new Vector3(0f, 0.001f, 0f), 0.065f, 0.170f)));
        Check("store alcove: a thing of 13 x 17 cm turns there without touching anything", touched.Length == 0 && on.z - 0.065f > upAt.z + up.Low.z + up.Size.z + 0.001f, touched);

        ModelFile.Shape button = ShapeOf(file, "Button");
        Check("store alcove: the button's zero is its front, and it can be pressed", Mathf.Abs(button.Low.z) < 1e-4f && button.Size.z > Press && button.Size.x is > 0.19f and < 0.21f);

        // The same with everything open, for the usual test of all models sees it closed.
        foreach (ModelFile.Node node in file.Nodes)
        {
            node.Place += new Vector3(0f, node.Name == "ShutterUp" ? Travel : node.Name == "ShutterDown" ? -Travel : 0f, node.Name == "Button" ? Press : 0f);
        }
        string[] open = ArtTests.BacksOf(StoreTerminal.Model, file);
        Check("store alcove: open and pressed, nothing is inside out", open.Length == 0, string.Join("; ", open));
    }

    // Whether a part comes into an upright box. Each triangle is cut off at the six sides, and what is left lies in it.
    private static bool IsIn(ModelFile file, string name, Vector3 low, Vector3 high) => Triangles(file, name).Any(triangle =>
    {
        List<Vector3> left = triangle.ToList();
        for (int side = 0; side < 6 && left.Count > 0; side++)
        {
            int axis = side / 2;
            float sign = side % 2 == 0 ? 1f : -1f, limit = side % 2 == 0 ? low[axis] : high[axis];
            var cut = new List<Vector3>();
            for (int i = 0; i < left.Count; i++)
            {
                Vector3 a = left[i], b = left[(i + 1) % left.Count];
                float da = sign * (a[axis] - limit), db = sign * (b[axis] - limit);
                if (da >= 0f)
                {
                    cut.Add(a);
                }
                if (da * db < 0f)
                {
                    cut.Add(a + (b - a) * (da / (da - db)));
                }
            }
            left = cut;
        }
        return left.Count > 0;
    });

    // Whether a part comes into an upright cylinder that stands on this point. Looks at places 4 mm apart.
    private static bool IsNear(ModelFile file, string name, Vector3 foot, float radius, float high) => Triangles(file, name).Any(t =>
    {
        int steps = 1 + (int)(Mathf.Max((t[1] - t[0]).magnitude, Mathf.Max((t[2] - t[0]).magnitude, (t[2] - t[1]).magnitude)) / 0.004f);
        for (int i = 0; i <= steps; i++)
        {
            for (int j = 0; j <= steps - i; j++)
            {
                Vector3 at = t[0] + (t[1] - t[0]) * (i / (float)steps) + (t[2] - t[0]) * (j / (float)steps) - foot;
                if (at.y > 0f && at.y < high && at.x * at.x + at.z * at.z < radius * radius)
                {
                    return true;
                }
            }
        }
        return false;
    });

    private static IEnumerable<Vector3[]> Triangles(ModelFile file, string name)
    {
        ModelFile.Node node = file.Nodes.Single(one => one.Name == name);
        ModelFile.Shape shape = file.Shapes[node.Shape];
        return shape.Parts.SelectMany(part => Enumerable.Range(0, part.Length / 3)
            .Select(i => new[] { shape.Places[part[i * 3]] + node.Place, shape.Places[part[i * 3 + 1]] + node.Place, shape.Places[part[i * 3 + 2]] + node.Place }));
    }

    /// <summary>The kit once cut the hexagon holes of its screws somewhere else, so that the heads were smooth.</summary>
    private static void Screws()
    {
        // A head, its radius, and which way it looks. In a smooth one nothing lies between its middle and its round edge.
        foreach ((string model, Vector3 head, float radius) in new[]
        {
            (StoreTerminal.Model, new Vector3(-0.431f, -0.404f, -0.0165f), 0.0072f), (StoreTerminal.Model, new Vector3(0.429f, -0.404f, -0.0165f), 0.0072f),
            (OwnBunk.Model, new Vector3(-0.2565f, 0.0023f, -0.0067f), 0.0052f), (OwnBunk.Model, new Vector3(0.2565f, 0.0023f, -0.0067f), 0.0052f),
        })
        {
            ModelFile.Shape frame = ShapeOf(ModelFile.Read(ModelStock.Load(model)), "Frame");
            int hole = frame.Places.Select(at => at - head).Where(at => Math.Abs(at.z) < 0.004f && new Vector2(at.x, at.y).magnitude > radius * 0.3f
                && new Vector2(at.x, at.y).magnitude < radius * 0.6f).Select(at => (Math.Round(at.x, 4), Math.Round(at.y, 4), Math.Round(at.z, 4))).Distinct().Count();
            Check($"the screw of {model} at {head.x:F2} has its hexagon hole", hole >= 6, $"{hole} corners");
        }
    }

    /// <summary>All beds have the same headboard: flat, 84.5 cm above the bed's own zero.</summary>
    private static void BunkFrame()
    {
        ModelFile file = ModelFile.Read(ModelStock.Load(OwnBunk.Model));
        ModelFile.Shape frame = ShapeOf(file, "Frame");
        float foot = 0.96f + frame.Low.y;
        Check("bunk: the plate stands on the headboard", foot is > 0.841f and < 0.8455f, foot.ToString("F4"));
        Check("bunk: two plates on a wide bed don't touch", frame.Low.x > -0.5f && frame.Low.x + frame.Size.x < 0.5f && frame.Size.x < 1.0f, frame.Size.x.ToString("F2"));
        // The game's own pillows: their tops are 32 cm under the plate and 20 to 71 cm in front of it. In a wide bed the
        // middle of one is 11 cm to the side, in a narrow one straight in front.
        ModelFile.Node lamp = file.Nodes.Single(node => node.Name == "Shines");
        Vector3 way = lamp.Turn * new Vector3(0f, 0f, 1f);
        float worst = 0f, far = 0f;
        foreach (float side in new[] { -0.113f, 0f, 0.113f })
        {
            Vector3 pillow = new Vector3(side, -0.32f, -0.455f) - lamp.Place;
            worst = Mathf.Max(worst, Mathf.Acos(Vector3.Dot(way, pillow.normalized)) * Mathf.Rad2Deg);
            far = Mathf.Max(far, pillow.magnitude);
        }
        Check("bunk: its lamp hangs over the pillow, not beside the bed", lamp.Place.z < -0.15f && lamp.Place.y > 0.15f && Math.Abs(lamp.Place.x) < 0.25f, lamp.Place.ToString("F3"));
        Check("bunk: and shines on the middle of every bed's pillow", worst < 20f && far < 0.9f, $"{worst:F0} degrees off, {far:F2} m away");
        // Whoever stands beside the bed or at its foot reads the name past the lamp.
        float clear = 1f;
        foreach (Vector3 eyes in new[] { new Vector3(0.93f, 0.66f, -0.75f), new Vector3(-0.93f, 0.66f, -0.75f), new Vector3(0f, 0.66f, -0.75f), new Vector3(0.3f, 0.66f, -1.6f), new Vector3(-0.3f, 0.66f, -1.6f) })
        {
            for (int i = 0; i < 25; i++)
            {
                Vector3 letter = new(-0.14f + 0.07f * (i % 5), -0.04f + 0.02f * (i / 5), 0f), sight = (letter - eyes).normalized;
                clear = Mathf.Min(clear, Vector3.Cross(sight, lamp.Place - eyes).magnitude);
            }
        }
        Check("bunk: nobody who stands there has the lamp in front of the name", clear > 0.031f, $"{clear * 1000f:F0} mm past its middle");
        Check("bunk: it lights the pillow over your own bunk, and only at night", BunkRules.Shines(true, false) && !BunkRules.Shines(true, true) && !BunkRules.Shines(false, false));
        Check("bunk: its lamp is on or off", file.Nodes.Count(node => node.Name is "LampOn" or "LampOff") == 2
            && (ShapeOf(file, "LampOn").Low - ShapeOf(file, "LampOff").Low).magnitude < 0.001f);
    }

    private static void Glow()
    {
        var used = new HashSet<int>(LockerBox.Sides);
        Check("lockers: the box that lights up has six whole sides", LockerBox.Sides.Length == 36 && used.Count == 8
            && Enumerable.Range(0, 12).All(t => LockerBox.Sides.Skip(t * 3).Take(3).Distinct().Count() == 3));
        bool along = Enumerable.Range(0, 12).All(e =>
        {
            Vector3 d = LockerBox.Corners[LockerBox.Edges[e * 2]] - LockerBox.Corners[LockerBox.Edges[e * 2 + 1]];
            return Math.Abs(Math.Abs(d.x) + Math.Abs(d.y) + Math.Abs(d.z) - 1f) < 1e-6f;
        });
        Check("lockers: and twelve edges", LockerBox.Edges.Length == 24 && along);
        bool flat = Enumerable.Range(0, 6).All(side =>
        {
            Vector3[] corners = LockerBox.Sides.Skip(side * 6).Take(6).Select(i => LockerBox.Corners[i]).ToArray();
            return corners.All(c => c.x == corners[0].x) || corners.All(c => c.y == corners[0].y) || corners.All(c => c.z == corners[0].z);
        });
        Check("lockers: each side is flat", flat);
    }

    // ---------- Bunks ----------

    private static void Bunks()
    {
        Guid bed = Guid.NewGuid();
        Check("bunk: the second one in a wide bed has an id of its own, and leads back to the bed",
            BunkRules.Key(bed, 1) != bed && BunkRules.Key(BunkRules.Key(bed, 1), 1) == bed && BunkRules.Key(bed, 0) == bed);
        Check("bunk: the later claim counts", BunkRules.Wins(200f, 9, 100f, 1) && !BunkRules.Wins(100f, 1, 200f, 9));
        Check("bunk: at the same moment, exactly one of two gets it",
            BunkRules.Wins(100.2f, 1, 99.9f, 2) && !BunkRules.Wins(99.9f, 2, 100.2f, 1));

        bool mine = BunkRules.TryRead(BunkRules.Write(1234.4f, ""), out BunkRules.Claim a);
        bool theirs = BunkRules.TryRead(BunkRules.Write(77f, "Ann B"), out BunkRules.Claim b);
        Check("bunk: what is remembered comes back", mine && a.IsMine && a.Since == 1234f && theirs && !b.IsMine && b.Owner == "Ann B" && b.Since == 77f);
        Check("bunk: something broken is nobody's", !BunkRules.TryRead(null, out _) && !BunkRules.TryRead("x Ann", out _) && !BunkRules.TryRead("NaN", out _));

        Check("bunk: a free one says how to take it", BunkRules.Plate(null, false, false, false).StartsWith("Free bunk\n"));
        Check("bunk: a friend's one says nothing about taking it", BunkRules.Plate("Ann", false, true, false) == "Ann's bunk");
        Check("bunk: giving up and taking over ask again", BunkRules.Plate("Me", true, false, true).Contains("give it up")
            && BunkRules.Plate("Ann", false, false, true).Contains("take it over") && BunkRules.Plate("", true, false, false).StartsWith("Your bunk\n"));

        Check("bunk: beside a bed on either deck one can stand", ShipPlaces.IsOnDeck(new Vector3(1.2f, 0.75f, 4f)) && ShipPlaces.IsOnDeck(new Vector3(0.4f, -4.45f, 5f)));
        Check("bunk: but not in the wall or in the vehicle bay", !ShipPlaces.IsOnDeck(new Vector3(3.6f, 0.75f, 4f)) && !ShipPlaces.IsOnDeck(new Vector3(0f, -4.45f, -6f)));
    }

    private static void BunkMemory()
    {
        var memory = new HomeMemory();
        Guid mine = Guid.NewGuid(), hers = Guid.NewGuid();
        memory.Bunks.Put(mine, BunkRules.Write(500f, ""));
        memory.Bunks.Put(hers, BunkRules.Write(400f, "A \"b\" \\ c"));
        memory.Lockers.Put(mine, "Metal");
        HomeMemory read = HomeMemory.Read(memory.Write());
        Check("bunk: they are kept with the rest of what is remembered", read.Bunks.Count == 2 && read.Lockers.Get(mine) == "Metal"
            && BunkRules.TryRead(read.Bunks.Get(mine), out BunkRules.Claim a) && a.IsMine
            && BunkRules.TryRead(read.Bunks.Get(hers), out BunkRules.Claim b) && b.Owner == "A \"b\" \\ c");
        Check("bunk: a file from before there were any can still be read", HomeMemory.Read("{ \"places\": [], \"lockers\": [] }").Bunks.Count == 0);
    }

    // ---------- Good night ----------

    private static void GoodNights()
    {
        var crew = new List<ushort> { 7, 3 };
        var ready = new Dictionary<ushort, float> { [7] = 100f };
        Check("good night: only when everyone said so", !GoodNight.AllReady(crew, ready, 101f));
        ready[3] = 99f;
        Check("good night: all did", GoodNight.AllReady(crew, ready, 101f));
        Check("good night: not when one of them fell silent", !GoodNight.AllReady(crew, ready, 108.5f));
        Check("good night: never alone", !GoodNight.AllReady(new List<ushort>(), ready, 101f));
        Check("good night: one who isn't aboard doesn't count", GoodNight.Someone(new List<ushort> { 4 }, ready, 101f) == null
            && GoodNight.Someone(crew, ready, 101f) == 7);
        Check("good night: the lowest number says it", GoodNight.Lowest(crew) == 3);
        PeerCheck.Heard(901, new ModVersion(0, 5, 0), true);
        PeerCheck.Heard(902, ModVersion.Mine, true);
        PeerCheck.Heard(903, new ModVersion(1, 0, 0), true);
        PeerCheck.Heard(904, new ModVersion(1, 0, 0), false);
        var first = new ModVersion(0, 7, 0);
        Check("good night: nobody waits for a friend whose HundoBuddy is too old, or who has none", !PeerCheck.Knows(901, first)
            && PeerCheck.Knows(902, first) && PeerCheck.Knows(903, first) && !PeerCheck.Knows(904, first) && !PeerCheck.Knows(905, first));
        PeerCheck.Clear();
        Check("good night: its light isn't on the switch", Enumerable.Range(0, 4).All(m => MoodLook.Next(m) < 4) && MoodLook.Known(MoodLook.Dimmed) == 0
            && MoodLook.Of(MoodLook.Dimmed).Light < MoodLook.All.Min(look => look.Light));
        Check("welcome: the warm light is the one on the switch", MoodLook.All[MoodLook.Evening].Hint.Contains("evening"));
    }

    private static void Evenings()
    {
        Check("evening: the sums", EveningWords.Sums(125, 3400, 2) == "Tonight: 2 h 5 min, 3.4 km sailed, 2 fires put out.");
        Check("evening: without what there was none of", EveningWords.Sums(48, 20, 0) == "Tonight: 48 min." && EveningWords.Time(180) == "3 h" && EveningWords.Time(1) == "just a moment");
        var shown = Enumerable.Range(1, 9).Select(i => new LogBook.Entry(i * 100, 3, Deed.Fires, i, "", "", new[] { "Ann" })).ToList();
        List<LogBook.Entry> tonight = EveningWords.Since(shown, 600);
        Check("evening: only what happened since you began", string.Join(",", tonight.Select(e => e.Value)) == "6,7,8,9");
        Check("evening: at most the newest five", string.Join(",", EveningWords.Since(shown, 0).Select(e => e.Value)) == "5,6,7,8,9");
        string page = EveningWords.Page("Tonight: 48 min.", tonight);
        Check("evening: the page has a line for each", page.Split('\n').Count(line => line.StartsWith("- ")) == 4 && page.StartsWith("Tonight: 48 min.\n"));
        Check("evening: a quiet one says so", EveningWords.Page("x", new List<LogBook.Entry>()).Contains("quiet"));
    }
}
