using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using UnityEngine;

namespace HundoBuddyTests;

/// <summary>The video player's screen: its picture is right way up, and its arm reaches where it should and touches nothing.</summary>
internal static class ScreenArmTests
{
    private const float AerialTip = 1.019f; // Of the radio, which stands below the screen.

    public static void Run()
    {
        byte[] packed = ModelStock.Load(ScreenArm.Model);
        ModelFile file = ModelFile.Read(packed);
        Screen(file, packed.Length);
        Joints(file);
        Poses(file);
        Walls(file);
    }

    private static void Check(string what, bool ok, string more = "") => Program.Check("video screen: " + what, ok, more);

    internal static ModelFile.Node Node(ModelFile file, string name) => file.Nodes.Single(node => node.Name == name);

    internal static ModelFile.Shape Shape(ModelFile file, string name) => file.Shapes[Node(file, name).Shape];

    private static string Parent(ModelFile file, string name) => Node(file, name).Parent < 0 ? "" : file.Nodes[Node(file, name).Parent].Name;

    private static void Screen(ModelFile file, int packed)
    {
        // Both holders share one yoke, so what a player sees at once is less than this.
        int triangles = file.Nodes.Where(node => node.Shape >= 0).Sum(node => file.Shapes[node.Shape].Parts.Sum(part => part.Length)) / 3;
        Check("no more than 8000 triangles and 500 KB", triangles is > 1000 and <= 8000 && packed <= 500 * 1024, $"{triangles}, {packed / 1024} KB");

        ModelFile.Shape sheet = Shape(file, "Picture");
        int[] corners = sheet.Parts.Single();
        Check("the picture is one flat sheet of 16 to 9", corners.Length == 6 && sheet.Places.Length == 4 && Mathf.Abs(sheet.Size.x - ScreenArm.Wide) < 1e-4f
            && Mathf.Abs(sheet.Size.y - ScreenArm.High) < 1e-4f && sheet.Size.z < 1e-4f
            && Mathf.Abs(sheet.Size.x / sheet.Size.y - 16f / 9f) < 1e-3f, sheet.Size.ToString("0.0000"));
        Vector3 middle = Node(file, "Picture").Place + sheet.Low + sheet.Size * 0.5f;
        Check("and its middle is straight before the grip", (middle - new Vector3(0f, 0f, -ScreenArm.Before)).magnitude < 1e-4f, middle.ToString("0.0000"));
        float off = 0f;
        for (int i = 0; i < sheet.Places.Length; i++)
        {
            // A reader is at negative z and has x to the right.
            Vector2 wanted = new((sheet.Places[i].x - sheet.Low.x) / sheet.Size.x, (sheet.Places[i].y - sheet.Low.y) / sheet.Size.y);
            off = Mathf.Max(off, (sheet.Uvs[i] - wanted).magnitude);
        }
        Check("a film on it is the right way up and not mirrored", off < 1e-3f, off.ToString("0.0000"));
        // Unity draws the side from which the corners go round with the clock.
        bool isFront = true;
        for (int i = 0; i < corners.Length; i += 3)
        {
            Vector3 a = sheet.Places[corners[i]], b = sheet.Places[corners[i + 1]], c = sheet.Places[corners[i + 2]];
            isFront &= Vector3.Cross(b - a, c - a).z < 0f;
        }
        Check("it is seen from the front", isFront && sheet.Normals.All(normal => normal.z < -0.99f));

        // The case leaves the picture free, but for a millimetre at the edge.
        ModelFile.Shape shell = Shape(file, "Case");
        float most = 0f;
        for (int i = 0; i < 60; i++)
        {
            for (int k = 0; k < 34; k++)
            {
                Vector2 at = new((i + 0.5f) / 60f * (ScreenArm.Wide - 0.004f) - ScreenArm.Wide * 0.5f + 0.002f,
                    (k + 0.5f) / 34f * (ScreenArm.High - 0.004f) - ScreenArm.High * 0.5f + 0.002f);
                if (Covers(shell, at, -ScreenArm.Before))
                {
                    most++;
                }
            }
        }
        Check("nothing of the case is before the picture", most == 0f, $"{most} of 2040 places");
        ModelFile.Shape back = Shape(file, "Behind");
        float gap = back.Low.z + ScreenArm.Before;
        Check("whoever hides the picture sees a dark back and not through the case", gap is > 0.0005f and < 0.002f && back.Size.x >= ScreenArm.Wide && back.Size.y >= ScreenArm.High, gap.ToString("0.0000"));
        Check("the lamp and the bars at its sides are parts of the screen", new[] { "Case", "Picture", "Behind", "Lamp", "GripLeft", "GripRight" }.All(name => Parent(file, name) == "Screen")
            && Node(file, "Lamp").Shape >= 0 && Node(file, "GripLeft").Place.x < -0.27f && Node(file, "GripRight").Place.x > 0.27f);
        foreach (string name in new[] { "GripLeft", "GripRight" })
        {
            Vector3 bar = Node(file, name).Place;
            float[] away = shell.Places.Where(place => Mathf.Abs(place.y) < 0.045f && Mathf.Abs(place.x - bar.x) < 0.02f)
                .Select(place => new Vector2(place.x - bar.x, place.z - bar.z).magnitude).ToArray();
            Check($"{name}: there is a bar for a fist, 14 to 20 mm thick",
                away.Length > 10 && away.Max() is > 0.007f and < 0.010f, away.Length + " " + (away.Length > 0 ? away.Max() : 0f));
        }
    }

    // Whether a triangle of it is nearer to the reader than this plane at x, y.
    private static bool Covers(ModelFile.Shape shape, Vector2 at, float plane)
    {
        foreach (int[] part in shape.Parts)
        {
            for (int i = 0; i < part.Length; i += 3)
            {
                Vector3 a = shape.Places[part[i]], b = shape.Places[part[i + 1]], c = shape.Places[part[i + 2]];
                float all = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
                if (Mathf.Abs(all) < 1e-12f)
                {
                    continue;
                }
                float u = ((at.x - a.x) * (c.y - a.y) - (c.x - a.x) * (at.y - a.y)) / all;
                float v = ((b.x - a.x) * (at.y - a.y) - (at.x - a.x) * (b.y - a.y)) / all;
                if (u >= 0f && v >= 0f && u + v <= 1f && a.z + (b.z - a.z) * u + (c.z - a.z) * v < plane - 1e-5f)
                {
                    return true;
                }
            }
        }
        return false;
    }

    private static void Joints(ModelFile file)
    {
        (string, string)[] tree = { ("Arm", ""), ("Drop", "Arm"), ("Link1", "Arm"), ("Link2", "Link1"), ("Head", "Link2"), ("ArmHolds", "Head"),
            ("Wall", ""), ("Bracket", "Wall"), ("Turn", "Wall"), ("WallHolds", "Turn"), ("Screen", "") };
        string wrong = string.Join(" ", tree.Where(one => file.Nodes.Count(node => node.Name == one.Item1) != 1 || Parent(file, one.Item1) != one.Item2)
            .Select(one => one.Item1));
        Check("every joint hangs on the one before it", wrong == "", wrong);
        Check("and none is turned or made larger to begin with, and the three roots are where they are put",
            file.Nodes.All(node => Mathf.Abs(Mathf.Abs(node.Turn.w) - 1f) < 1e-5f && (node.Size - Vector3.one).magnitude < 1e-4f
                && (node.Parent >= 0 || node.Place.magnitude < 1e-5f)));
        Vector3 one = Node(file, "Link1").Place, two = Node(file, "Link2").Place, head = Node(file, "Head").Place;
        Check("both halves are as long as the sums say", Mathf.Abs(two.z + ScreenArm.Link) < 1e-4f && Mathf.Abs(head.z + ScreenArm.Link) < 1e-4f
            && Mathf.Abs(one.z) < 1e-4f
            && Mathf.Abs(one.x) + Mathf.Abs(two.x) + Mathf.Abs(head.x) < 1e-4f, $"{two.z} {head.z}");
        Check("and the grip as far below the ceiling", Mathf.Abs(one.y + two.y + head.y + ScreenArm.Drop) < 1e-4f
            && Node(file, "ArmHolds").Place.magnitude < 1e-5f, (one.y + two.y + head.y).ToString());
        Vector3 turn = Node(file, "Turn").Place;
        Check("the wall's grip is as far out as the sums say",
            (turn - new Vector3(0f, 0f, -ScreenArm.Out)).magnitude < 1e-4f && Node(file, "WallHolds").Place.magnitude < 1e-5f, turn.ToString("0.0000"));
        // The two halves can fold over each other: they lie on different levels, with the coil between them.
        ModelFile.Shape upper = Shape(file, "Link1"), lower = Shape(file, "Link2");
        float under = upper.Places.Where(place => place.z > -ScreenArm.Link + 0.04f).Min(place => place.y) + one.y;
        float over = lower.Places.Where(place => place.z < -0.04f).Max(place => place.y) + one.y + two.y;
        Check("one half passes over the other", under > over + 0.02f, $"{under:0.000} above {over:0.000}");
    }

    internal static Vector3 Turned(Vector3 p, float turn)
    {
        float s = Mathf.Sin(turn * Mathf.Deg2Rad), c = Mathf.Cos(turn * Mathf.Deg2Rad);
        return new Vector3(p.x * c + p.z * s, p.y, p.z * c - p.x * s); // About y, as Unity does it.
    }

    internal static Vector3 Tilted(Vector3 p, float down)
    {
        float s = Mathf.Sin(-down * Mathf.Deg2Rad), c = Mathf.Cos(-down * Mathf.Deg2Rad);
        return new Vector3(p.x, p.y * c - p.z * s, p.y * s + p.z * c); // About x.
    }

    /// <summary>All points of one part, in the ship, going through the model's own joints. "": the middle of the picture.</summary>
    internal static IEnumerable<Vector3> Placed(ModelFile file, string part, ArmPose pose)
    {
        Vector3 Joint(string name) => Node(file, name).Place;
        Vector3 Up(Vector3 p, string joint, float turn) => Joint(joint) + Turned(p, turn);
        foreach (Vector3 place in part == "" ? new[] { new Vector3(0f, 0f, -ScreenArm.Before) }
            : part.StartsWith("Grip") ? new[] { Joint(part) } : Shape(file, part).Places)
        {
            Vector3 p = place;
            bool isOnScreen = part is "" or "Case" or "Picture" or "GripLeft" or "GripRight";
            if (isOnScreen)
            {
                p = Joint("ArmHolds") + Tilted(p, pose.Down);
            }
            if (isOnScreen || part == "Head")
            {
                p = Up(p, "Head", pose.Pan);
            }
            if (part is not "Drop" and not "Link1")
            {
                p = Up(p, "Link2", pose.Elbow);
            }
            if (part != "Drop")
            {
                p = Up(p, "Link1", pose.Shoulder);
            }
            yield return ScreenArm.Ceiling + Turned(p, ScreenArm.Facing);
        }
    }

    internal static bool IsAllowed(ArmPose pose) => pose.Shoulder is >= ScreenArm.ShoulderLow and <= ScreenArm.ShoulderHigh
        && pose.Elbow is >= ScreenArm.ElbowLow - 0.01f and <= ScreenArm.ElbowHigh + 0.01f
        && Mathf.Abs(pose.Pan) <= ScreenArm.PanMost && pose.Down is >= ScreenArm.DownLow and <= ScreenArm.DownHigh;

    private static void Poses(ModelFile file)
    {
        Vector3 pilot = ScreenArm.Places[0].Eyes;
        foreach ((string name, Vector3 picture, Vector3 eyes) in ScreenArm.Places)
        {
            ArmPose pose = ScreenArm.Towards(picture, eyes);
            Vector3 at = ScreenArm.PictureAt(pose), model = Placed(file, "", pose).Single();
            Check($"{name}: the arm reaches it, and the model does the same as the sums", IsAllowed(pose)
                && new Vector2(at.x - picture.x, at.z - picture.z).magnitude < 1e-3f && (at - model).magnitude < 1e-3f,
                $"{at.ToString("0.000")} {model.ToString("0.000")}");
            Vector3 look = ScreenArm.Way(ScreenArm.Facing + pose.Shoulder + pose.Elbow + pose.Pan), way = eyes - at;
            way.y = 0f;
            Check($"{name}: it looks at whoever it is for", Vector3.Dot(look, way.normalized) > 0.9999f);
            // Everything the pilot reads ends 58 degrees left of the bow: the speed keys, the ring that shows the ship, the camera screens.
            float ahead = Placed(file, "Case", pose).Min(p => Mathf.Atan2(p.x - pilot.x, pilot.z - p.z) * Mathf.Rad2Deg);
            Check($"{name}: from the wheel it is beside everything that the pilot reads", ahead > 60f, ahead.ToString("0.0"));
            float near = Placed(file, "Case", pose).Min(p => (p - pilot).magnitude);
            Check($"{name}: it is no closer than half a metre to the pilot's eyes", near > 0.5f, near.ToString("0.00"));
        }

        // Wherever somebody pulls it to.
        System.Random dice = new(20);
        int outside = 0, missed = 0, elsewhere = 0, asked = 0;
        float lowest = 9f;
        for (int i = 0; i < 3000; i++)
        {
            Vector3 wanted = new((float)dice.NextDouble() * 2.2f - 0.1f, 0f, -24.3f + (float)dice.NextDouble() * 2.4f);
            Vector3 eyes = new((float)dice.NextDouble() * 3f - 1.5f, 0.6f + (float)dice.NextDouble() * 0.9f, -25f + (float)dice.NextDouble() * 5f);
            ArmPose pose = ScreenArm.Towards(wanted, eyes);
            Vector3 at = ScreenArm.PictureAt(pose);
            bool isNumber = !float.IsNaN(at.x + at.y + at.z + pose.Pan);
            outside += isNumber && IsAllowed(pose) ? 0 : 1;
            elsewhere += (at - Placed(file, "", pose).Single()).magnitude < 1e-3f ? 0 : 1;
            bool isInside = pose.Shoulder is > ScreenArm.ShoulderLow and < ScreenArm.ShoulderHigh
                && pose.Elbow is > ScreenArm.ElbowLow + 0.01f and < ScreenArm.ElbowHigh - 0.01f;
            if (isInside && new Vector2(eyes.x - wanted.x, eyes.z - wanted.z).magnitude > ScreenArm.Nearest)
            {
                asked++;
                missed += new Vector2(at.x - wanted.x, at.z - wanted.z).magnitude < 2e-3f || Mathf.Abs(pose.Pan) >= ScreenArm.PanMost - 1e-3f ? 0 : 1;
            }
            if (i % 30 == 0)
            {
                lowest = Mathf.Min(lowest, new[] { "Case", "Head", "Link1", "Link2", "Drop" }.Min(part => Placed(file, part, pose).Min(p => p.y)));
            }
        }
        Check("the joints stay within what they allow, whatever is asked for", outside == 0, outside.ToString());
        Check("and go exactly there where they can", missed == 0 && asked > 300, $"{missed} of {asked}");
        Check("the model's joints and the sums agree everywhere", elsewhere == 0, elsewhere.ToString());
        Check("nothing of it ever comes down to the radio's aerial", lowest > AerialTip + 0.02f, lowest.ToString("0.000"));
        float lever = LeverRules.Pivot.y + LeverRules.Arm + 0.05f; // With the hand on its knob.
        Check("or to a hand on the speed lever", lowest > lever, $"{lowest:0.000} {lever:0.000}");
        ArmPose straight = ScreenArm.Towards(new Vector3(-0.05f, 0f, -23.66f), new Vector3(-0.05f, 1.09f, -23.66f));
        Check("a picture at the very eyes gives an answer as well", IsAllowed(straight) && !float.IsNaN(ScreenArm.PictureAt(straight).x));

        // Where the arm can't get to the place, the picture still looks at the eyes, unless the joint is at its end.
        int past = 0, wrong = 0;
        for (int i = 0; i < 2000; i++)
        {
            Vector3 wanted = new((float)dice.NextDouble() * 5f - 2.5f, 0f, -26f + (float)dice.NextDouble() * 6f);
            Vector3 eyes = new((float)dice.NextDouble() * 3f - 1.5f, 1.2f, -25f + (float)dice.NextDouble() * 5f);
            ArmPose pose = ScreenArm.Towards(wanted, eyes);
            Vector3 way = eyes - ScreenArm.PictureAt(pose);
            way.y = 0f;
            if (Mathf.Abs(pose.Pan) >= ScreenArm.PanMost - 1e-3f || way.magnitude < 0.2f)
            {
                continue;
            }
            past++;
            wrong += Vector3.Dot(ScreenArm.Way(ScreenArm.Facing + pose.Shoulder + pose.Elbow + pose.Pan), way.normalized) > 0.9999f ? 0 : 1;
        }
        Check("a picture that the arm can't bring to its place still looks at the eyes", past > 500 && wrong == 0, $"{wrong} of {past}");
    }

    private static void Walls(ModelFile file)
    {
        // The wall that is solid for a hand's pointer is up to 0.2 m before the one that is seen.
        const float Terminal = 0.924f; // The upper edge of the storage terminals.
        float under = ScreenArm.Walls.Min(one => one.At.y) + ScreenArm.WallRoom.y - ScreenArm.WallRoomHalf.y;
        Check("what has to be free for a screen on the wall ends above the storage terminals", under > Terminal + 0.03f, under.ToString("0.000"));
        (string Name, float Solid)[] measured = { ("Room", 0.135f), ("Bridge", 0.20f), ("Room, aft", 0.13f) };
        foreach ((string name, Vector3 at, float turned) in ScreenArm.Walls)
        {
            float solid = measured.Single(one => one.Name == name).Solid;
            Vector3[] shell = Shape(file, "Case").Places, sheet = Shape(file, "Picture").Places;
            Vector3 Put(Vector3 p, float turn, float down) =>
                at + Turned((Node(file, "Turn").Place + Turned(Tilted(p, down), turn)) * ScreenArm.WallSize, turned);
            Vector3 outwards = ScreenArm.Way(turned);
            float inWall = 9f, low = 9f, pointer = 9f, outside = 0f;
            foreach (float turn in new[] { -ScreenArm.TurnMost, 0f, ScreenArm.TurnMost })
            {
                foreach (float down in new[] { ScreenArm.WallDownLow, ScreenArm.WallDownHigh })
                {
                    inWall = Mathf.Min(inWall, shell.Min(p => Vector3.Dot(Put(p, turn, down) - at, outwards)));
                    low = Mathf.Min(low, shell.Min(p => Put(p, turn, down).y));
                    foreach (Vector3 p in shell)
                    {
                        Vector3 off = Turned(Put(p, turn, down) - at, -turned) - ScreenArm.WallRoom, half = ScreenArm.WallRoomHalf;
                        outside = Mathf.Max(outside, Mathf.Max(Mathf.Abs(off.x) - half.x, Mathf.Max(Mathf.Abs(off.y) - half.y, Mathf.Abs(off.z) - half.z)));
                    }
                }
                pointer = Mathf.Min(pointer, sheet.Min(p => Vector3.Dot(Put(p, turn, 0f) - at, outwards)) - solid);
            }
            Check($"{name}: however it is turned, it stays out of the wall and above the storage terminal",
                inWall > 0.05f && low > Terminal + 0.03f, $"{inWall:0.000} {low:0.000}");
            Check($"{name}: all of it is in the room that has to be free", outside <= 0f, outside.ToString("0.000"));
            Check($"{name}: a pointer reaches the whole picture", pointer > 0f, pointer.ToString("0.000"));
            (float left, float some) = ScreenArm.OnWall(at, turned, at + outwards * 2f + Turned(new Vector3(0.4f, -0.4f, 0f), turned));
            Vector3 look = Turned(ScreenArm.Way(left), turned);
            Vector3 way = (outwards * 2f + Turned(new Vector3(0.4f, 0f, 0f), turned)).normalized;
            Check($"{name}: it turns to whoever looks, and down to them", Vector3.Dot(look, way) > 0.9999f && some is > 10f and < 12f, $"{left} {some}");
        }
    }
}
