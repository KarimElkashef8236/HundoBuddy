using System;
using System.Collections.Generic;
using System.Linq;
using HundoBuddy;
using HundoBuddy.Art;
using HundoBuddy.Tennis;
using UnityEngine;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>The wall where both games begin, and the bats and cues: whether the models are what the code takes them for.</summary>
internal static class GamesWallTests
{
    private const float Pool = 1.4732f, Snooker = 1.4478f; // How long the cues are.

    public static void Run()
    {
        Wall();
        Doorway();
        Bats();
        Cues();
        Racks();
        Rods();
        Key("", "Display", FoldedTable.RackWords);
        Key("Door", "DoorDisplay", FoldedTable.DoorWords);
        Weight();
        Hooks();
        Rolling();
        Words();
    }

    // ---------- Reading a model ----------

    internal static ModelFile Open(string name) => ModelFile.Read(ModelStock.Load(name));

    internal static int Find(ModelFile file, string name) => Array.FindIndex(file.Nodes, node => node.Name == name);

    private static bool Has(ModelFile file, params string[] names) => names.All(name => file.Nodes.Count(node => node.Name == name) == 1);

    /// <summary>A place in a node's own axes, in the axes of one of its parents, or in the model's.</summary>
    internal static Vector3 Out(ModelFile file, int node, Vector3 place, int until = -1)
    {
        for (; node != until && node >= 0; node = file.Nodes[node].Parent)
        {
            ModelFile.Node at = file.Nodes[node];
            place = at.Place + at.Turn * Vector3.Scale(at.Size, place);
        }
        return place;
    }

    private static bool IsIn(ModelFile file, int node, int parent)
    {
        while (node >= 0 && node != parent)
        {
            node = file.Nodes[node].Parent;
        }
        return node == parent;
    }

    /// <summary>All corners of a part and of what hangs on it, in the model's axes or in its own.</summary>
    internal static List<Vector3> Corners(ModelFile file, string name, bool isOwn = false)
    {
        int root = Find(file, name);
        var all = new List<Vector3>();
        for (int i = 0; i < file.Nodes.Length; i++)
        {
            if (file.Nodes[i].Shape >= 0 && IsIn(file, i, root))
            {
                all.AddRange(file.Shapes[file.Nodes[i].Shape].Places.Select(place => Out(file, i, place, isOwn ? root : -1)));
            }
        }
        return all;
    }

    private static bool Near(float a, float b, float by) => Math.Abs(a - b) <= by;

    // ---------- The wall ----------

    private static void Wall()
    {
        ModelFile file = Open(FoldedTable.Model);
        Check("the wall has every part that the code asks for", Has(file, "Table", "HalfA", "HalfB", "Rack", "RackPool", "Display", "Bat1", "Bat2", "Cue1", "Cue2",
            "Door", "DoorPool", "DoorDisplay", "DoorBat1", "DoorBat2", "DoorCue1", "DoorCue2",
            "KeyRoom", "RoomCap", "RoomRing", "DoorKeyRoom", "DoorRoomCap", "DoorRoomRing"));
        const float half = FoldedTable.Width / 2f;
        List<Vector3> table = Corners(file, "Table"), rack = Corners(file, "Rack");
        Check("the folded table stays in its room", table.All(at => Math.Abs(at.x) <= half && at.z >= 0f && at.z <= FoldedTable.Depth && at.y <= FoldedTable.Height));
        Check("it stands on the floor", Near(table.Min(at => at.y), 0f, 0.003f), $"{table.Min(at => at.y)}");
        Check("the rack hangs over it", rack.Min(at => at.y) >= FoldedTable.RackLow - 0.001f && rack.Max(at => at.y) <= FoldedTable.RackTop
            && table.Max(at => at.y) < rack.Min(at => at.y));
        Check("and isn't wider or deeper", rack.All(at => Math.Abs(at.x) <= half && at.z <= FoldedTable.Depth / 2f));
        Check("its back reaches the wall", Near(rack.Min(at => at.z), -0.157f, 0.003f));
        // From the side you see what holds it there. It was a bare box once, as large as the rack.
        float deep = rack.Min(at => at.z) + 0.02f, all = rack.Max(at => at.x) - rack.Min(at => at.x);
        float[] held = rack.Where(at => at.z < deep).Select(at => at.x).OrderBy(x => x).ToArray();
        float covered = all - held.Zip(held.Skip(1), (a, b) => b - a).Where(gap => gap > 0.1f).Sum() - (all - (held[held.Length - 1] - held[0]));
        Check("it hangs there on brackets, not on a box", covered > 0.2f && covered < all / 3f && held[0] < -0.5f && held[held.Length - 1] > 0.5f, $"{covered}");
        for (int i = 1; i <= 2; i++)
        {
            List<Vector3> bat = Corners(file, "Bat" + i), cue = Corners(file, "Cue" + i);
            Check($"bat {i} hangs within the room, too", bat.Concat(cue).All(at => Math.Abs(at.x) <= half && at.z > 0f && at.z <= FoldedTable.Depth && at.y < FoldedTable.RackTop));
            Vector3 handle = Out(file, Find(file, "Bat" + i), FoldedTable.Handle);
            Check($"the handle of bat {i} is at the height of the eyes or a little over it", handle.y > 1.6f && handle.y < 1.9f, $"{handle.y}");
            // The pins that carry the blade are over it. From there down to its end nothing is close behind.
            float behind = rack.Where(at => Math.Abs(at.x - handle.x) < 0.045f && at.y < handle.y + 0.02f && at.y > handle.y - 0.055f).Select(at => at.z).DefaultIfEmpty().Max();
            Check($"a hand fits behind the handle of bat {i}", behind < handle.z - 0.07f, $"{handle.z - behind}");
            int node = Find(file, "Cue" + i);
            Vector3 tip = Out(file, node, Vector3.zero), end = Out(file, node, new Vector3(0f, 0f, Pool));
            Check($"cue {i} hangs over the table and clear of the board", tip.y > 1.57f && end.y > 1.57f && tip.z > 0.046f + 0.06f && end.z > 0.046f + 0.06f);
            Check($"cue {i} lies nearly level", Math.Abs(tip.y - end.y) < 0.03f);
            Check($"cue {i} begins at its tip", IsCue(Corners(file, "Cue" + i, isOwn: true), Pool, 0.0166f));
        }
        float Moves(string name) => (file.Nodes[Find(file, name)].Turn * (Leaning(RollAway.Ajar) * Vector3.down) - file.Nodes[Find(file, name)].Turn * Vector3.down).z;
        Check("the halves open away from each other while the table goes", Moves("HalfA") * Moves("HalfB") < 0f && Moves("HalfA") > 0.1f, $"{Moves("HalfA")} {Moves("HalfB")}");
        Vector3 one = Out(file, Find(file, "Cue1"), new Vector3(0f, 0f, 1.2f)), two = Out(file, Find(file, "Cue2"), new Vector3(0f, 0f, 1.2f));
        Check("the thick ends lie at opposite sides", one.x * two.x < 0f);
        Vector3 display = Out(file, Find(file, "Display"), Vector3.zero);
        Check("the sign's glass is in the middle, in front of the rack", Math.Abs(display.x) < 0.06f && display.z > 0.046f && display.y > 1.75f && display.y < 1.95f);
        Labels(file);
    }

    /// <summary>What hangs there is written beside the orange lines, large enough to read from the doorway.</summary>
    private static void Labels(ModelFile file)
    {
        foreach ((string word, string part, float middle) in new[] { ("BATS", "Board", 0.670f), ("CUES", "PoolRack", -0.360f) })
        {
            Vector3[] letters = Corners(file, part).Where(at => Near(at.z, 0.0465f, 0.0004f) && Math.Abs(at.x - middle) < 0.036f && Math.Abs(at.y - 1.7435f) < 0.011f).ToArray();
            float high = letters.Length == 0 ? 0f : letters.Max(at => at.y) - letters.Min(at => at.y);
            Check($"{word} is written there, 14 mm high", letters.Length > 100 && Near(high, 0.014f, 0.001f), $"{letters.Length} {high}");
        }
    }

    /// <summary>As FoldedTable turns the halves. Unity's own turning can't run here.</summary>
    private static Quaternion Leaning(float degrees) => new(Mathf.Sin(-degrees / 2f * Mathf.Deg2Rad), 0f, 0f, Mathf.Cos(-degrees / 2f * Mathf.Deg2Rad));

    private static bool IsCue(List<Vector3> corners, float length, float thick) => Near(corners.Min(at => at.z), 0f, 0.0003f) && Near(corners.Max(at => at.z), length, 0.0005f)
        && corners.All(at => at.x * at.x + at.y * at.y <= thick * thick) && corners.Where(at => at.z < 0.0002f).All(at => Math.Abs(at.x) < 0.003f && Math.Abs(at.y) < 0.003f);

    /// <summary>Half of how wide the opening is at a height over the floor, measured in the ship from its middle.</summary>
    private static float Opening(float high)
    {
        float[] heights = { 0f, 0.1f, 0.3f, 0.9f, 1.2f, 1.6f, 1.85f, 2f, 2.1f, 9f }, halves = { 0.94f, 0.92f, 0.88f, 0.75f, 0.69f, 0.60f, 0.54f, 0.47f, 0.36f, 0f };
        int i = 1;
        while (high > heights[i])
        {
            i++;
        }
        return Mathf.Lerp(halves[i - 1], halves[i], (high - heights[i - 1]) / (heights[i] - heights[i - 1]));
    }

    private static void Doorway()
    {
        ModelFile file = Open(FoldedTable.Model);
        List<Vector3> fixedParts = Corners(file, "Door");
        Check("nothing at the doorway reaches into it", fixedParts.All(at => at.y > 2.27f || Math.Abs(at.x) > Opening(at.y)));
        Check("the sign over it is over every head", fixedParts.Where(at => Math.Abs(at.x) < 0.4f).Min(at => at.y) > 2.27f);
        for (int i = 1; i <= 2; i++)
        {
            foreach (string name in new[] { "Bat", "Cue" })
            {
                int hook = Find(file, "Door" + name + i);
                List<Vector3> thing = Corners(file, name + i, isOwn: true).Select(at => Out(file, hook, at)).ToList();
                Check($"{name} {i} at the doorway leaves it open", thing.All(at => Math.Abs(at.x) > Opening(at.y) && Math.Abs(at.x) < 1.12f && at.z < 0.02f && at.z > -0.10f));
                Check($"{name} {i} is in reach there", thing.Min(at => at.y) > 0.4f && thing.Max(at => at.y) < 2.0f);
            }
        }
        Vector3 tip = Out(file, Find(file, "DoorCue1"), Vector3.zero), end = Out(file, Find(file, "DoorCue1"), new Vector3(0f, 0f, Pool));
        Check("a cue stands there with its tip up", tip.y > end.y + 1.3f);
    }

    // ---------- What you hold ----------

    private static readonly string[] Kinds = { "AllRound", "Spinny", "Slow", "Pimples", "Anti" };

    private static void Bats()
    {
        ModelFile file = Open("bat");
        Check("the bat has every part", Has(file, "Blade", "Handle", "Stripe", "RubberRed", "RubberBlack") && Has(file, Kinds.Select(kind => "Red" + kind).ToArray())
            && Has(file, Kinds.Select(kind => "Black" + kind).ToArray()));
        List<Vector3> blade = Corners(file, "Blade"), handle = Corners(file, "Handle");
        Vector2[] edge = TennisShapes.BladeEdge();
        Check("its blade is as large as the one that the game counts with", edge.All(at => blade.Min(b => new Vector2(b.x - at.x, b.y - at.y).magnitude) < 0.005f)
            && Near(blade.Max(at => at.x), TennisShapes.BladeWide / 2f, 0.0008f) && Near(blade.Min(at => at.x), -TennisShapes.BladeWide / 2f, 0.0008f)
            && Near(blade.Max(at => at.y), edge.Max(at => at.y), 0.0008f));
        Check("the handle ends where it should", Near(handle.Min(at => at.y), -TennisShapes.HandleEnd, 0.0005f));
        Check("and is as thick as a real one", Near(handle.Max(at => at.x), 0.017f, 0.001f) && Near(handle.Max(at => at.z), 0.0125f, 0.0015f));
        foreach (string kind in Kinds)
        {
            List<Vector3> red = Corners(file, "Red" + kind), dark = Corners(file, "Black" + kind);
            Check($"{kind}: red on the one side, dark on the other", red.All(at => at.z > 0.0029f) && dark.All(at => at.z < -0.0029f));
            Check($"{kind}: as thick as the bat that the ball hits", Near(red.Max(at => at.z), 0.0052f, 0.0001f) && Near(dark.Min(at => at.z), -0.0052f, 0.0001f));
            Check($"{kind}: within the blade", red.Concat(dark).All(at => Math.Abs(at.x) < TennisShapes.BladeWide / 2f && at.y > -0.0645f));
        }
        int[] pimples = file.Nodes.Where(node => node.Name == "RedPimplesField").Select(node => file.Shapes[node.Shape].Places.Length).ToArray();
        Check("long pimples are really there", pimples.Length == 1 && pimples[0] > 10000);
        ModelFile.Look night = file.Looks.Single(look => look.Name == "dark"), day = file.Looks.Single(look => look.Name == "red");
        Check("the dark side is charcoal, not black", night.Color.r > 0.2f && night.Color.r < 0.4f && day.Color.r > 0.7f && day.Color.g < 0.2f);
        foreach (string part in new[] { "Handle", "Stripe", "RedAllRound", "RedSpinny", "RedSlow", "RedAnti" })
        {
            Check($"{part}: its picture is sharp from close by", Sharpness(file, part) > 3f, $"{Sharpness(file, part)}");
        }
    }

    private static void Cues()
    {
        ModelFile file = Open("cues");
        string[] cues = { "CuePool", "CuePoolFriend", "CueSnooker", "CueSnookerFriend" };
        Check("the cues are there, and what goes with them", Has(file, cues) && Has(file, "RestCross", "RestSpider", "Chalk", "CrossLow", "CrossHigh",
            "CrossLowFoot", "CrossHighFoot", "SpiderLeft", "SpiderMiddle", "SpiderRight", "SpiderFoot"));
        foreach (string name in cues)
        {
            bool isPool = name.StartsWith("CuePool");
            List<Vector3> own = Corners(file, name, isOwn: true);
            Check($"{name} lies along z with its tip at the origin", IsCue(own, isPool ? Pool : Snooker, isPool ? 0.0163f : 0.0148f));
            float tip = 2f * own.Where(at => at.z < 0.0045f).Max(at => at.x), wanted = isPool ? 0.013f : 0.0095f;
            Check($"its tip is {wanted * 1000f} mm wide", Near(tip, wanted, 0.0002f), $"{tip}");
            // Between two corners the outline goes inside of the circle by so much. Less than a tenth of a millimetre nobody sees.
            List<Vector3> thickEnd = own.Where(at => at.z > 1.3f && at.z < 1.44f).ToList();
            int around = thickEnd.Select(at => Math.Round(Math.Atan2(at.x, at.y), 3)).Distinct().Count();
            float inside = thickEnd.Max(at => new Vector2(at.x, at.y).magnitude) * (1f - Mathf.Cos(Mathf.PI / around));
            Check("it is round", inside < 0.0001f, $"{around} {inside}");
        }
        foreach (string name in new[] { "RestCross", "RestSpider" })
        {
            Check($"{name} has a long shaft behind its head", Near(Corners(file, name, isOwn: true).Max(at => at.z), 1.524f, 0.001f));
        }
        float Over(string groove, string foot) => Math.Abs(Out(file, Find(file, groove), Vector3.zero).y - Out(file, Find(file, foot), Vector3.zero).y);
        Check("the rests hold a cue as high as they should", Near(Over("CrossLow", "CrossLowFoot"), 0.036f, 0.0001f) && Near(Over("CrossHigh", "CrossHighFoot"), 0.052f, 0.0001f)
            && Near(Over("SpiderMiddle", "SpiderFoot"), 0.080f, 0.0001f));
        List<Vector3> cross = Corners(file, "RestCross", isOwn: true), spider = Corners(file, "RestSpider", isOwn: true);
        Check("and stand on their feet", Near(cross.Min(at => at.y), Out(file, Find(file, "CrossLowFoot"), Vector3.zero).y, 0.001f)
            && Near(cross.Max(at => at.y), Out(file, Find(file, "CrossHighFoot"), Vector3.zero).y, 0.001f) && Near(spider.Min(at => at.y), Out(file, Find(file, "SpiderFoot"), Vector3.zero).y, 0.001f));
        List<Vector3> chalk = Corners(file, "Chalk", isOwn: true);
        Check("the chalk is a cube of 22 mm that stands on the table", Near(chalk.Min(at => at.y), 0f, 0.0001f) && Near(chalk.Max(at => at.y), 0.022f, 0.0002f));
        Check("the cues that you hold are sharp from close by", cues.All(name => Sharpness(file, name) > 2.4f) && cues.All(name => Sharpness(file, name + "Shaft") > 1.4f),
            string.Join(" ", cues.Select(name => Sharpness(file, name))));
    }

    /// <summary>How many points of its colours lie on a millimetre of it, on average.</summary>
    private static float Sharpness(ModelFile file, string name)
    {
        double area = 0, points = 0;
        ModelFile.Node node = file.Nodes[Find(file, name)];
        ModelFile.Shape shape = file.Shapes[node.Shape];
        for (int part = 0; part < shape.Parts.Length; part++)
        {
            ModelFile.Picture colours = file.Find(file.Looks[node.Looks[part]].Set + ".c");
            int[] corners = shape.Parts[part];
            for (int i = 0; colours != null && i < corners.Length; i += 3)
            {
                Vector3 a = shape.Places[corners[i]], b = shape.Places[corners[i + 1]] - a, c = shape.Places[corners[i + 2]] - a;
                Vector2 u = shape.Uvs[corners[i]], v = shape.Uvs[corners[i + 1]] - u, w = shape.Uvs[corners[i + 2]] - u;
                double large = Vector3.Cross(b, c).magnitude * 1e6; // Square millimetres.
                area += large;
                points += large > 1e-6 ? large * Math.Sqrt(Math.Abs(v.x * w.y - v.y * w.x) * colours.Width * colours.Height / large) : 0;
            }
        }
        return (float)(points / area);
    }

    // ---------- The key for the surroundings ----------

    /// <param name="which">Which of the two signs: the beginning of all its names.</param>
    private static void Key(string which, string glass, float wordsWide)
    {
        ModelFile file = Open(FoldedTable.Model);
        string sign = which.Length == 0 ? "the rack" : "the doorway";
        int plane = Find(file, which + "KeyRoom"), cap = Find(file, which + "RoomCap"), ring = Find(file, which + "RoomRing"), picture = Find(file, which + "RoomPicture");
        Check($"{sign} has a key for the surroundings", file.Nodes[cap].Parent == plane && file.Nodes[ring].Parent == plane && file.Nodes[picture].Parent == cap);
        Quaternion turn = file.Nodes[plane].Turn;
        Check("it goes into the wall and stands upright", (turn * Vector3.forward).z < -0.999f && (turn * Vector3.up).y > 0.999f);
        List<Vector3> body = file.Shapes[file.Nodes[cap].Shape].Places.Select(at => Out(file, cap, at, plane)).ToList();
        Check("a finger is through it when it is all the way in", Near(body.Min(at => at.z), -RadioFace.KeyStandsOut, 0.0002f), $"{body.Min(at => at.z)}");
        float half = RoomKey.Size * HelmPadLayout.UnitSize / 2f, wide = body.Max(at => at.x) - body.Min(at => at.x);
        Check("what a finger presses is what it sees", wide > 0.055f && body.All(at => Math.Abs(at.x) < half && Math.Abs(at.y) < half) && half < wide / 2f + 0.005f);
        List<Vector3> drawn = file.Shapes[file.Nodes[picture].Shape].Places.Select(at => Out(file, picture, at, plane)).ToList();
        Check("there is a small picture on it", drawn.All(at => at.z < -RadioFace.KeyStandsOut && at.z > -RadioFace.KeyStandsOut - 0.001f && Math.Abs(at.x) < wide / 2f && Math.Abs(at.y) < wide / 2f)
            && drawn.Max(at => at.x) - drawn.Min(at => at.x) > wide / 2f);
        ModelFile.Look light = file.Looks[file.Nodes[ring].Looks[0]], shine = file.Looks[file.Nodes[picture].Looks[0]];
        Check("the picture shines, and so does the light around it", light.Kind == LookKind.Shines && shine.Kind == LookKind.Shines && light.Color.b > 0.8f && light.Color.r < 0.5f);
        List<Vector3> around = file.Shapes[file.Nodes[ring].Shape].Places.Select(at => Out(file, ring, at, plane)).ToList();
        Check("that light lies around it", around.All(at => Math.Max(Math.Abs(at.x), Math.Abs(at.y)) > wide / 2f - 0.0045f) && around.Max(at => at.x) < wide / 2f + 0.01f);
        // The words are as wide as the glass has room for, and end before the key.
        Vector3 key = Out(file, plane, Vector3.zero), middle = Out(file, Find(file, glass), Vector3.zero);
        Check($"the words on the sign of {sign} leave the key free", middle.x - wordsWide / 2000f > key.x + half + 0.01f && middle.x + wordsWide / 2000f < 0.30f && wordsWide > 440f,
            $"{middle.x - wordsWide / 2000f - key.x - half}");
        Check("the key is beside them", Near(key.y, middle.y, 0.02f) && Near(key.z, middle.z, 0.01f));
    }

    private static void Words()
    {
        var sign = new SignWords { Usual = "Take a bat to play" };
        bool isUsual = sign.At(10f) == "Take a bat to play";
        sign.Tell("Room: games room", 10f, 2f);
        sign.Usual = "Your friend has the table switched off"; // It is written anew every second.
        Check("the sign shows the room that you have chosen for two seconds", isUsual && sign.At(10f) == "Room: games room" && sign.At(11.9f) == "Room: games room");
        Check("and then what it always says", sign.At(12.1f) == "Your friend has the table switched off");
        sign.Tell("Room: dark hall", 13f, 2f);
        sign.Tell("Room: Cyclops", 14f, 2f);
        Check("pressed again, it shows the next one for as long", sign.At(15.9f) == "Room: Cyclops" && sign.At(16.1f) == "Your friend has the table switched off");
    }

    // ---------- How much it is ----------

    private static void Weight()
    {
        int Kilobytes(string name) => (ModelStock.Load(name).Length + 1023) / 1024;
        Check("the wall is no larger than it has to be", Kilobytes(FoldedTable.Model) <= 500, $"{Kilobytes(FoldedTable.Model)} KB");
        Check("nor are the cues", Kilobytes("cues") <= 478, $"{Kilobytes("cues")} KB");
        Check("nor the bat", Kilobytes("bat") <= 350, $"{Kilobytes("bat")} KB");
        ModelFile file = Open(FoldedTable.Model);
        int Triangles(string name) => Enumerable.Range(0, file.Nodes.Length).Where(i => file.Nodes[i].Shape >= 0 && IsIn(file, i, Find(file, name)))
            .Sum(i => file.Shapes[file.Nodes[i].Shape].Parts.Sum(part => part.Length / 3));
        int things = new[] { "Bat1", "Bat2", "Cue1", "Cue2" }.Sum(Triangles), wall = Triangles("Table") + Triangles("Rack") + things, door = Triangles("Door") + things;
        Check("what hangs there takes at most 13,000 triangles", wall <= 13000 && door <= 13000 && wall > 8000, $"{wall} {door}");
    }

    // ---------- Which one is taken ----------

    private static void Hooks()
    {
        const ushort ann = 3, ben = 7;
        var nobody = new List<ushort>();
        int Second(ushort friend) => 1;
        int Nowhere(ushort friend) => -1;
        var hooks = new WallHooks();
        hooks.Follow(false, nobody, -1, Nowhere);
        Check("both bats hang there while nobody plays", hooks.Hangs(0) && hooks.Hangs(1));
        hooks.Follow(true, nobody, 1, Nowhere);
        Check("the bat that you take is the one that goes", hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(true, nobody, 0, Nowhere);
        Check("and it stays that one", hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(true, new List<ushort> { ann }, 1, Second);
        Check("a friend can only have the other one", !hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(false, new List<ushort> { ann }, 1, Second);
        Check("yours comes back to its own place", !hooks.Hangs(0) && hooks.Hangs(1));
        hooks.Follow(false, nobody, 1, Second);
        Check("and your friend's to his", hooks.Hangs(0) && hooks.Hangs(1));
        hooks.Follow(false, new List<ushort> { ann }, -1, Second);
        Check("the bat that a friend takes is the one that goes, too", hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(true, new List<ushort> { ann }, 1, Second);
        Check("two who take the same one in the same moment have both", !hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(true, nobody, 1, Second);
        Check("your friend has left the session: his is back", hooks.Hangs(1) && !hooks.Hangs(0));
        hooks.Clear();
        hooks.Follow(false, new List<ushort> { ann, ben }, -1, Nowhere);
        Check("two friends play: both are gone, though nobody saw which hand took what", !hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(false, new List<ushort> { ben }, -1, Nowhere);
        Check("the first one stops: the first bat is back", hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(true, new List<ushort> { ben }, 1, Nowhere);
        Check("one that isn't there can't be taken", !hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Follow(true, new List<ushort> { ann, ben }, 0, Nowhere);
        Check("a third player changes nothing", !hooks.Hangs(0) && !hooks.Hangs(1));
        hooks.Clear();
        Check("in another session everything hangs there again", hooks.Hangs(0) && hooks.Hangs(1));
        for (int from = 0; from < 2; from++) // In whatever order they come and go, as many are gone as somebody holds.
        {
            var chance = new System.Random(from);
            bool isRight = true, isMine = false;
            var there = new List<ushort>();
            for (int i = 0; i < 2000; i++)
            {
                ushort who = (ushort)(chance.Next(2) == 0 ? ann : ben);
                if (chance.Next(2) == 0 && there.Count + (isMine ? 1 : 0) < 2 && !there.Contains(who))
                {
                    there.Add(who);
                }
                else if (chance.Next(2) == 0)
                {
                    there.Remove(who);
                }
                else
                {
                    isMine = there.Count < 2 && !isMine;
                }
                int pick = chance.Next(-1, 2);
                hooks.Follow(isMine, there, pick, friend => pick);
                isRight &= (hooks.Hangs(0) ? 0 : 1) + (hooks.Hangs(1) ? 0 : 1) == there.Count + (isMine ? 1 : 0);
            }
            Check("as many are gone as there are players", isRight);
        }
    }

    // ---------- The folded table rolls away ----------

    /// <summary>
    /// How far a place at one of the walls is from the ship itself, in metres. The ship was measured there every quarter of a
    /// metre: the wall behind, the ship's side next to the walls at the door, and the floor, which rises from there on.
    /// </summary>
    private static float RoomAround(byte spot, Vector3 at)
    {
        if (spot == 2)
        {
            return at.z - Mathf.Max(-0.095f - 0.25f * at.y, -0.155f + 0.06f * at.y); // It bulges.
        }
        float toDoor = spot == 0 ? at.x : -at.x, side = toDoor + (spot == 0 ? 1.34f : 1.24f), floor = at.y + 0.01f - Mathf.Max(0f, (at.z - 0.91f) * 0.53f);
        return Mathf.Min(Mathf.Min(side, floor), at.z + (toDoor > 0.72f ? 0.08f : 0.143f));
    }

    private static void Rolling()
    {
        ModelFile file = Open(FoldedTable.Model);
        int table = Find(file, "Table"), front = Find(file, "HalfA"), back = Find(file, "HalfB");
        var frame = new List<Vector3>();
        for (int i = 0; i < file.Nodes.Length; i++)
        {
            if (file.Nodes[i].Shape >= 0 && IsIn(file, i, table) && !IsIn(file, i, front) && !IsIn(file, i, back))
            {
                frame.AddRange(file.Shapes[file.Nodes[i].Shape].Places.Select(at => Out(file, i, at)));
            }
        }
        List<Vector3> halfA = Corners(file, "HalfA", isOwn: true), halfB = Corners(file, "HalfB", isOwn: true);
        // As FoldedTable.Tick puts it.
        IEnumerable<Vector3> Now(RollAway roll) => frame.Concat(halfA.Select(at => Out(file, front, Leaning(roll.Lean(isBehind: false)) * at)))
            .Concat(halfB.Select(at => Out(file, back, Leaning(roll.Lean(isBehind: true)) * at))).Select(at => at + roll.Place);
        const float step = 1f / 30f;
        const float body = 0.25f; // Half of how thick somebody is, with the arms.
        for (byte spot = 0; spot < TennisPlace.NoRoom; spot++)
        {
            Check($"wall {spot} has a way to roll", TennisPlace.Ways[spot].Length > 0);
            foreach (Vector3 way in TennisPlace.Ways[spot])
            {
                var roll = new RollAway(isGone: false);
                roll.Choose(way);
                Quaternion turn = StandSums.Turn(TennisPlace.Turns[spot]);
                float seconds = 0f, least = float.MaxValue, far = 0f;
                string trouble = null;
                Vector3 before = roll.Place;
                while (roll.Gone < 1f && seconds < 5f)
                {
                    roll.Step(isOut: true, step, isInWay: false);
                    seconds += step;
                    if ((roll.Place - before).magnitude > 0.15f)
                    {
                        trouble ??= $"jumps at {seconds}";
                    }
                    before = roll.Place;
                    foreach (Vector3 own in Now(roll))
                    {
                        Vector3 at = TennisPlace.Spots[spot] + turn * own;
                        least = Mathf.Min(least, RoomAround(spot, own));
                        // Where the players stand at their ends, and the table between them.
                        if (Math.Abs(at.z + 1.43f) < 1.2f && at.x > -2.17f - body && at.x < 2.07f + body)
                        {
                            trouble ??= $"in the way at {at.x} {at.z}, {seconds} s";
                        }
                    }
                    far = Mathf.Max(far, roll.Place.magnitude);
                }
                Check($"wall {spot}: the folded table is gone in less than a second", seconds <= 1f, $"{seconds}");
                Check($"wall {spot}: it rolls off and isn't in anybody's way", trouble == null && far > 0.4f, $"{trouble} {far}");
                Check($"wall {spot}: none of it goes into the ship's walls or its floor", least > 0f, $"{least}");
                float opened = roll.Lean(isBehind: false);
                var home = new List<Vector3>();
                while (roll.Gone > 0f && home.Count < 100)
                {
                    roll.Step(isOut: false, step, isInWay: false);
                    home.Add(roll.Place);
                }
                Check($"wall {spot}: it opens, and comes back the same way", opened > 5f && home.Count * step <= 1f && home[1].magnitude > 0.3f
                    && home.Zip(home.Skip(1), (a, b) => b.magnitude <= a.magnitude).All(isNearer => isNearer) && roll.Place == Vector3.zero && roll.Lean(isBehind: false) == 0f);
            }
        }
        var blocked = new RollAway(isGone: true);
        Check("somebody plays already when you come: there is no folded table", blocked.Gone == 1f && !blocked.Step(true, step, false));
        blocked.Choose(new Vector3(0f, 0f, 1f));
        blocked.Step(isOut: false, step, isInWay: false);
        blocked.Choose(new Vector3(0.5f, 0f, 0f));
        Check("it never changes its way while it rolls", blocked.Way.z == 1f && !blocked.IsAtRest);
        blocked.Step(isOut: false, step, isInWay: true);
        Check("it doesn't roll through you: it is back at the wall at once", blocked.Gone == 0f && blocked.Place == Vector3.zero);
        // After a match you stand again where you took the bat, a step in front of it.
        Vector3 inRoom = new(0f, 0f, 0.45f), aside = new(-0.5f, 0f, 0f), you = new(0.4f, 1.7f, 0.75f);
        Check("whoever takes a bat stands in its way", RollAway.IsInWay(you, inRoom) && RollAway.IsInWay(you, aside));
        Check("somebody two steps back only where it comes to him", RollAway.IsInWay(you + 0.4f * Vector3.forward, inRoom) && !RollAway.IsInWay(you + 0.4f * Vector3.forward, aside));
        Check("and somebody at the table never", !RollAway.IsInWay(new Vector3(0f, 1.7f, 8f), inRoom) && !RollAway.IsInWay(new Vector3(2f, 1.7f, 0.5f), inRoom));
    }

    /// <summary>The balls of a rack touch each other. The bar must leave each of them its room, and not much more.</summary>
    private static void Racks()
    {
        ModelFile file = Open("balls");
        foreach ((string name, float ball, bool isDiamond) in new[] { ("RackPool", 0.05715f, false), ("RackEnglish", 0.0508f, false), ("RackSnooker", 0.0525f, false), ("RackDiamond", 0.05715f, true) })
        {
            var balls = new List<Vector2>();
            for (int i = 0; i < 5; i++)
            {
                int many = !isDiamond || i < 3 ? i : 4 - i;
                balls.AddRange(Enumerable.Range(0, many + 1).Select(k => new Vector2((k - many / 2f) * ball, i * ball * Mathf.Sqrt(3f) / 2f)));
            }
            Vector3 size = file.Nodes[Find(file, name)].Size; // The three triangles are one shape.
            float free = Corners(file, name, isOwn: true).Min(at => balls.Min(b => (new Vector2(at.x * size.x, at.z * size.z) - b).magnitude)) - ball / 2f;
            Check($"{name}: its {balls.Count} balls fit into it", free > -0.0002f && free < 0.002f, $"{free}");
        }
    }

    // ---------- Reaching for a cue ----------

    private static void Rods()
    {
        Vector3 tip = new(1f, 2f, 3f), way = Vector3.forward;
        float From(Vector3 place) => FoldedTable.DistanceToRod(place, tip, way, FoldedTable.CueFrom, FoldedTable.CueTo);
        Check("a cue can be taken in its middle", Near(From(tip + new Vector3(0.03f, 0.04f, 0.7f)), 0.05f, 0.0001f));
        Check("and near its thick end", Near(From(tip + new Vector3(0f, 0.05f, 1.4f)), 0.05f, 0.0001f));
        Check("beyond its ends it is as far as the end is", Near(From(tip + new Vector3(0f, 0f, 1.95f)), 0.5f, 0.0001f) && Near(From(tip - new Vector3(0f, 0f, 0.42f)), 0.5f, 0.0001f));
    }
}
